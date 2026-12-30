// SPDX-License-Identifier: GPL-2.0-or-later
// Logical scheduler time is deliberately kept separate from final PCM edit points.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;

namespace AdventureReview {
public static class LogicalClockReview {
    static Dictionary<string,object> Obj(object v) {
        var d=v as Dictionary<string,object>;
        EvidenceReviewIO.Require(d!=null,"Invalid clock object."); return d;
    }
    static IList List(object v,int count) {
        var a=v as IList; EvidenceReviewIO.Require(a!=null && a.Count==count,"Invalid clock list."); return a;
    }
    static long[] Fields(Dictionary<string,object> p) {
        var a=List(p["fields"],6); var f=new long[6];
        for(int i=0;i<6;i++) {
            f[i]=Convert.ToInt64(a[i]); EvidenceReviewIO.Require(f[i]>=0 && f[i]<=UInt32.MaxValue,"Invalid clock field.");
        }
        return f;
    }
    static long Gcd(long a,long b) { while(b!=0) { long r=a%b; a=b; b=r; } return a; }
    static object Rational(long numerator,long denominator) {
        EvidenceReviewIO.Require(numerator>=0 && denominator>0,"Invalid logical position.");
        long g=Gcd(numerator,denominator);
        return new { Numerator=numerator/g, Denominator=denominator/g };
    }
    static object SignedRational(long numerator,long denominator) {
        EvidenceReviewIO.Require(denominator>0,"Invalid denominator.");
        long g=Gcd(Math.Abs(numerator),denominator);
        return new { Numerator=numerator/g, Denominator=denominator/g };
    }
    static double Metric(Dictionary<string,object> d,string key,double max,double min=0) {
        double v=Convert.ToDouble(d[key],System.Globalization.CultureInfo.InvariantCulture);
        EvidenceReviewIO.Require(!Double.IsNaN(v) && !Double.IsInfinity(v) && v>=min && v<=max,
            "Invalid waveform metric.");
        return v;
    }
    static object Continuity(Dictionary<string,object> d) {
        if(!d.ContainsKey("reference_rms")) return null;
        var boundaries=List(d["boundaries"],2);
        var rows=new List<object>();
        foreach(object item in boundaries) {
            var b=Obj(item); long jump=EvidenceReviewIO.N(b,"jump_peak");
            EvidenceReviewIO.Require(jump>=0 && jump<=65535,"Invalid boundary jump.");
            rows.Add(new { Observed=EvidenceReviewIO.B(b,"observed"), JumpPeak=jump,
                LocalDeltaRms=Metric(b,"local_delta_rms",65535) });
        }
        return new { ReferenceRms=Metric(d,"reference_rms",32768),
            ComparisonRms=Metric(d,"comparison_rms",32768), ResidualRms=Metric(d,"residual_rms",65535),
            CosineSimilarity=Metric(d,"cosine_similarity",1.000000001,-1.000000001),
            NativeBoundaries=rows, CanonicalBoundaryVerified=false };
    }
    static object NativeAlignment(Dictionary<string,object> data) {
        if(!data.ContainsKey("native_alignment")) return null;
        var d=Obj(data["native_alignment"]);
        long period=EvidenceReviewIO.N(d,"period_frames"), radius=EvidenceReviewIO.N(d,"search_radius"),
            shift=Convert.ToInt64(d["best_shift_frames"],System.Globalization.CultureInfo.InvariantCulture),
            marker=Convert.ToInt64(d["native_marker_shift_frames"],System.Globalization.CultureInfo.InvariantCulture),
            diff=EvidenceReviewIO.N(d,"different_channel_samples"), first=EvidenceReviewIO.N(d,"first_difference_frame"),
            peak=EvidenceReviewIO.N(d,"max_difference");
        bool ready=EvidenceReviewIO.B(d,"ready"), exact=EvidenceReviewIO.B(d,"aligned_sample_exact");
        EvidenceReviewIO.Require(period>=0 && period<=8000000 && radius==384 && shift>=-radius && shift<=radius &&
            diff>=0 && diff<=checked(period*2) && first>=0 && (period==0 || first<period) &&
            peak>=0 && peak<=65535 && exact==(ready && diff==0),"Invalid alignment evidence.");
        return new { PeriodFrames=period, SearchRadius=radius, BestShiftFrames=shift,
            NativeMarkerShiftFrames=marker, DifferentChannelSamples=diff, FirstDifferenceFrame=first,
            MaxDifference=peak, Ready=ready, AlignedSampleExact=exact, CanonicalIntroVerified=false,
            FullIsolationVerified=false, Continuity=Continuity(d), Scope="Best anchor score followed by a full sample comparison." };
    }
    static object NativeCycle(Dictionary<string,object> data) {
        if(!data.ContainsKey("native_cycle_pcm")) return null;
        var d=Obj(data["native_cycle_pcm"]);
        long period=EvidenceReviewIO.N(d,"period_frames"), stored=EvidenceReviewIO.N(d,"stored_blocks"),
             compared=EvidenceReviewIO.N(d,"compared_blocks"), missing=EvidenceReviewIO.N(d,"missing_blocks"),
             diff=EvidenceReviewIO.N(d,"different_channel_samples"), first=EvidenceReviewIO.N(d,"first_difference_frame"),
             peak=EvidenceReviewIO.N(d,"max_difference");
        bool geometry=EvidenceReviewIO.B(d,"marker_geometry_verified"), complete=EvidenceReviewIO.B(d,"complete"),
             exact=EvidenceReviewIO.B(d,"sample_exact");
        EvidenceReviewIO.Require(period>0 && period<=8000000 && period%8==0 && stored>=0 && compared>=0 &&
            stored<=period/8 && compared<=stored && missing>=0 && diff>=0 && diff<=checked(period*2) &&
            first>=0 && first<period && peak>=0 && peak<=65535 &&
            (!complete || (geometry && missing==0 && stored==period/8 && compared==period/8)) &&
            exact==(complete && diff==0),"Invalid native cycle evidence.");
        return new { PeriodFrames=period, StoredBlocks=stored, ComparedBlocks=compared, MissingBlocks=missing,
            DifferentChannelSamples=diff, FirstDifferenceFrame=first, MaxDifference=peak,
            MarkerGeometryVerified=geometry, Complete=complete, SampleExact=exact,
            CanonicalIntroVerified=false, FullIsolationVerified=false };
    }
    static object DvdStream(Dictionary<string,object> data) {
        if(!data.ContainsKey("dvd_stream")) return null;
        var d=Obj(data["dvd_stream"]);
        long calls=EvidenceReviewIO.N(d,"callbacks"), frames=EvidenceReviewIO.N(d,"frames"),
             nz=EvidenceReviewIO.N(d,"nonzero_frames");
        EvidenceReviewIO.Require(calls>=0 && frames>=0 && nz>=0 && nz<=frames,"Invalid DVD stream levels.");
        return new { Callbacks=calls, Frames=frames, NonzeroFrames=nz, Silent=nz==0 };
    }
    static object DmaLevels(Dictionary<string,object> data) {
        if(!data.ContainsKey("dma_levels")) return null;
        var d=Obj(data["dma_levels"]);
        long blocks=EvidenceReviewIO.N(d,"data_blocks"), nz=EvidenceReviewIO.N(d,"nonzero_frames"),
             first=EvidenceReviewIO.N(d,"first_nonzero"), last=EvidenceReviewIO.N(d,"last_nonzero"),
             peak=EvidenceReviewIO.N(d,"peak");
        EvidenceReviewIO.Require(blocks>0 && nz>=0 && nz<=checked(blocks*8) && first>=0 && last>=first &&
            peak>=0 && peak<=32768 && ((nz==0)==(peak==0)),"Invalid DMA levels.");
        return new { DataBlocks=blocks, NonzeroFrames=nz, FirstNonzero=first, LastNonzero=last, Peak=peak,
            SeparateStreamingVerified=false, FullIsolationVerified=false };
    }
    static Dictionary<string,object> ControlRun(string dir,bool muted) {
        var run=EvidenceReviewIO.Read(Path.Combine(dir,"run.json"));
        EvidenceReviewIO.Require(EvidenceReviewIO.N(run,"exit_code")==0 && EvidenceReviewIO.B(run,"summary_valid") &&
            !EvidenceReviewIO.B(run,"audio_written") && EvidenceReviewIO.B(run,"selected_muted")==muted,
            "A matching metadata-only selected or muted control is required.");
        return run;
    }
    public static void CompareControls(string selected,string control,string output) {
        selected=Path.GetFullPath(selected); control=Path.GetFullPath(control);
        EvidenceReviewIO.Require(!String.Equals(selected,control,StringComparison.OrdinalIgnoreCase),"Separate runs required.");
        var a=ControlRun(selected,false); var b=ControlRun(control,true);
        long selector=EvidenceReviewIO.N(a,"selector");
        EvidenceReviewIO.Require(selector==EvidenceReviewIO.N(b,"selector"),"Selector mismatch.");
        var ad=EvidenceReviewIO.Read(Path.Combine(selected,"summary.json"));
        var bd=EvidenceReviewIO.Read(Path.Combine(control,"summary.json"));
        var al=DmaLevels(ad); var bl=DmaLevels(bd);
        EvidenceReviewIO.Require(al!=null && bl!=null,"DMA levels are required.");
        var av=Obj(ad["dma_levels"]); var bv=Obj(bd["dma_levels"]);
        bool audible=EvidenceReviewIO.N(av,"nonzero_frames")>0;
        bool silent=EvidenceReviewIO.N(bv,"nonzero_frames")==0;
        var ds=DvdStream(ad); var dc=DvdStream(bd);
        bool streamSilent=ds!=null && dc!=null &&
            EvidenceReviewIO.N(Obj(ad["dvd_stream"]),"nonzero_frames")==0 &&
            EvidenceReviewIO.N(Obj(bd["dvd_stream"]),"nonzero_frames")==0;
        var report=new { Schema="adventure-dma-control-v1", Selector=selector, Selected=al, Control=bl,
            SelectedAudible=audible, ControlSilent=silent, AiDmaDependencySupported=audible && silent,
            SelectedDvdStream=ds, ControlDvdStream=dc, ObservedDvdStreamsSilent=streamSilent,
            SelectedDependentOutputSupported=audible && silent && streamSilent,
            FullIsolationVerified=false, CanonicalPcmBoundaryVerified=false, SceneVerified=false,
            SelectedSummarySha256=EvidenceReviewIO.Hash(Path.Combine(selected,"summary.json")),
            ControlSummarySha256=EvidenceReviewIO.Hash(Path.Combine(control,"summary.json")),
            Scope="AI DMA and observed DVD stream. A silent muted control supports selected-voice dependence, not complete BGM isolation." };
        EvidenceReviewIO.Write(report,output,selected,control);
    }
    static object AuxEvidence(Dictionary<string,object> data) {
        if(!data.ContainsKey("aux_content")) return null;
        var aux=Obj(data["aux_content"]); var routes=List(aux["routes"],5);
        var rows=new List<object>();
        for(int i=0;i<5;i++) {
            var r=Obj(routes[i]); EvidenceReviewIO.Require(EvidenceReviewIO.N(r,"route")==i,"Invalid AUX route.");
            long zero=EvidenceReviewIO.N(r,"zero"), same=EvidenceReviewIO.N(r,"same_address"),
                 other=EvidenceReviewIO.N(r,"other_address"), unknown=EvidenceReviewIO.N(r,"unknown");
            EvidenceReviewIO.Require(zero>=0 && same>=0 && other>=0 && unknown>=0,"Invalid AUX counts.");
            rows.Add(new { Route=i, Zero=zero, SameAddress=same, OtherAddress=other, Unknown=unknown });
        }
        long writes=EvidenceReviewIO.N(aux,"writes"), evictions=EvidenceReviewIO.N(aux,"evictions");
        EvidenceReviewIO.Require(writes>=0 && evictions>=0 && evictions<=writes,"Invalid AUX history.");
        return new { Writes=writes, Evictions=evictions, Routes=rows, CausalOwnershipVerified=false,
            FullMixVerified=false, Scope="Exact byte matches in a bounded history, not causal attribution." };
    }
    static object ThirdVisit(Dictionary<string,object> data,int track,long[] mark,long startNum,long endNum,
                             bool direct,long shift,long dmaFrames) {
        if(!direct || !data.ContainsKey("note_clock") || !data.ContainsKey("note_contributions")) return null;
        var clocks=Obj(data["note_clock"])["tracks"] as IList;
        var notes=Obj(data["note_contributions"])["tracks"] as IList;
        EvidenceReviewIO.Require(clocks!=null && notes!=null && track<clocks.Count && track<notes.Count,"Invalid voice tracks.");
        var cp=List(Obj(clocks[track])["passes"],4);
        var np=Obj(notes[track])["passes"] as IList;
        if(np==null || np.Count<3) return null;
        var logical=new long[2]; var physical=new long[2];
        for(int j=0;j<2;j++) {
            var c=Obj(cp[j+1]); var n=Obj(np[j+1]);
            if(!EvidenceReviewIO.B(c,"valid") || !EvidenceReviewIO.B(n,"observed")) return null;
            var f=Fields(c); if(f[3]!=mark[3]) return null;
            checked {
                logical[j]=PositionNumerator(f);
                physical[j]=EvidenceReviewIO.N(n,"first_contribution_frame")+shift;
                if(physical[j]<0 || physical[j]>=dmaFrames || logical[j]<0) return null;
            }
        }
        checked {
            long error=(physical[1]-physical[0])*mark[3]-(endNum-startNum);
            return new { SecondDmaFrame=physical[0], ThirdDmaFrame=physical[1],
                SameLogicalPhase=logical[1]-logical[0]==endNum-startNum,
                PhysicalIntervalErrorFrames=SignedRational(error,mark[3]),
                SamePhysicalInterval=error==0, FullMixVerified=false };
        }
    }
    static object VoiceEvidence(Dictionary<string,object> data,int track,long[] mark,long[] end,
                                long startNum,long endNum,bool direct,long shift,long dmaFrames) {
        if(!direct || !data.ContainsKey("note_clock") || !data.ContainsKey("note_contributions")) return null;
        var clocks=Obj(data["note_clock"])["tracks"] as IList;
        var notes=Obj(data["note_contributions"])["tracks"] as IList;
        EvidenceReviewIO.Require(clocks!=null && notes!=null && track<clocks.Count && track<notes.Count,"Invalid voice tracks.");
        var ct=Obj(clocks[track]); var nt=Obj(notes[track]);
        EvidenceReviewIO.Require(EvidenceReviewIO.N(ct,"track")==track && EvidenceReviewIO.N(nt,"track")==track,"Voice track mismatch.");
        var cp=List(ct["passes"],4); var np=nt["passes"] as IList;
        EvidenceReviewIO.Require(np!=null && np.Count>=2 && np.Count<=4,"Invalid voice pass count.");
        var physical=new long[2]; var logical=new long[2];
        for(int j=0;j<2;j++) {
            var c=Obj(cp[j]); var n=Obj(np[j]);
            if(!EvidenceReviewIO.B(c,"valid") || !EvidenceReviewIO.B(n,"observed")) return null;
            var f=Fields(c); if(f[3]!=mark[3]) return null;
            checked {
                logical[j]=PositionNumerator(f);
                physical[j]=EvidenceReviewIO.N(n,"first_contribution_frame")+shift;
                if(physical[j]<0 || physical[j]>=dmaFrames || logical[j]<0) return null;
            }
        }
        checked {
            long error=(physical[1]-physical[0])*mark[3]-(endNum-startNum);
            return new { FirstDmaFrame=physical[0], SecondDmaFrame=physical[1],
                FirstLatencyFrames=SignedRational(physical[0]*mark[3]-logical[0],mark[3]),
                SecondLatencyFrames=SignedRational(physical[1]*mark[3]-logical[1],mark[3]),
                SameLogicalPhase=logical[1]-logical[0]==endNum-startNum,
                PhysicalIntervalErrorFrames=SignedRational(error,mark[3]),
                SamePhysicalInterval=error==0, FullMixVerified=false };
        }
    }
    static long PositionNumerator(long[] f) {
        checked { return (f[0]*f[3]-f[2])*96; }
    }
    public static bool IsClock(string directory) {
        return EvidenceReviewIO.Read(Path.Combine(directory,"summary.json")).ContainsKey("sequence_clock");
    }
    public static void Write(string directory,string output) {
        string run=Path.Combine(directory,"run.json"), summary=Path.Combine(directory,"summary.json");
        var r=EvidenceReviewIO.Read(run);
        EvidenceReviewIO.Require(EvidenceReviewIO.N(r,"exit_code")==0 && EvidenceReviewIO.B(r,"summary_valid") &&
            !EvidenceReviewIO.B(r,"selected_muted") && !EvidenceReviewIO.B(r,"audio_written"),"A positive metadata run is required.");
        long selector=EvidenceReviewIO.N(r,"selector");
        EvidenceReviewIO.Require(selector>=1 && selector<=32,"Invalid selector.");
        var d=EvidenceReviewIO.Read(summary); var capture=Obj(d["private_capture"]);
        EvidenceReviewIO.Require(!EvidenceReviewIO.B(capture,"requested") && !EvidenceReviewIO.B(capture,"failed"),
            "Metadata-only diagnostic required.");
        var clock=Obj(d["sequence_clock"]); var tracks=clock["tracks"] as IList;
        EvidenceReviewIO.Require(tracks!=null && tracks.Count>0 && tracks.Count<=32 &&
            tracks.Count==EvidenceReviewIO.N(d,"tracks"),"Invalid clock track count.");
        var dma=Obj(d["dma_evidence"]); var delta=List(dma["dma_minus_ax_frames"],2);
        long lo=Convert.ToInt64(delta[0]), hi=Convert.ToInt64(delta[1]);
        bool direct=lo==hi && EvidenceReviewIO.N(dma,"direct")>0 &&
            EvidenceReviewIO.N(dma,"unique_content")==0 && EvidenceReviewIO.N(dma,"ambiguous")==0 &&
            EvidenceReviewIO.N(dma,"missing")==0 && EvidenceReviewIO.N(dma,"contiguous")==EvidenceReviewIO.N(dma,"direct")-1 &&
            EvidenceReviewIO.N(dma,"repeated")==0 && EvidenceReviewIO.N(dma,"backward")==0 && EvidenceReviewIO.N(dma,"forward")==0;
        var rows=new List<object>(); int matches=0, endpointMatches=0;
        for(int i=0;i<tracks.Count;i++) {
            var t=Obj(tracks[i]); EvidenceReviewIO.Require(EvidenceReviewIO.N(t,"track")==i,"Invalid track order.");
            var points=List(t["points"],3); var a=Obj(points[0]); var b=Obj(points[1]); var c=Obj(points[2]);
            if(!EvidenceReviewIO.B(a,"valid") || !EvidenceReviewIO.B(b,"valid") || !EvidenceReviewIO.B(c,"valid")) {
                rows.Add(new { Track=i, Valid=false }); continue;
            }
            long[] x=Fields(a), y=Fields(b), z=Fields(c);
            bool units=x[3]>0 && x[3]==y[3] && x[3]==z[3];
            if(!units) { rows.Add(new { Track=i, Valid=true, ConstantEndpoints=false }); continue; }
            checked {
                long start=PositionNumerator(x), end=PositionNumerator(y), resume=PositionNumerator(z);
                bool constant=x[4]==y[4] && x[4]==z[4];
                bool endpoint=y[1]>=x[1] && y[4]==z[4] && (y[0]-x[0])*x[3]-(y[2]-x[2])==(y[1]-x[1])*y[4];
                bool identity=constant && endpoint;
                bool monotonic=start>=0 && end>start && resume==end;
                bool mapped=direct && EvidenceReviewIO.N(b,"ax_frame")-y[0]*96==EvidenceReviewIO.N(a,"ax_frame")-x[0]*96 &&
                    EvidenceReviewIO.N(c,"ax_frame")-z[0]*96==EvidenceReviewIO.N(a,"ax_frame")-x[0]*96;
                if(identity && monotonic) matches++;
                if(endpoint && monotonic) endpointMatches++;
                rows.Add(new { Track=i, Valid=true, ConstantEndpoints=true, TempoConstantAtEndpoints=constant, ClockIdentity=identity,
                    EndpointTempoHypothesis=endpoint, TempoHistoryVerified=false, EndResumeSameTime=resume==end,
                    LogicalStart=Rational(start,x[3]), LogicalEnd=Rational(end,x[3]), LogicalPeriod=Rational(end-start,x[3]),
                    DmaCallbackMapping=mapped,
                    NewVoiceEvidence=VoiceEvidence(d,i,x,y,start,end,direct,lo,checked(EvidenceReviewIO.N(dma,"dma_blocks")*8)),
                    ThirdVisitEvidence=ThirdVisit(d,i,x,start,end,direct,lo,checked(EvidenceReviewIO.N(dma,"dma_blocks")*8)) });
            }
        }
        var report=new { Schema="adventure-logical-clock-review-v1", Selector=selector,
            SummarySha256=EvidenceReviewIO.Hash(summary), RunSha256=EvidenceReviewIO.Hash(run),
            DirectContiguousDma=direct, MatchingClockTracks=matches, EndpointTempoHypothesisTracks=endpointMatches, Tracks=rows,
            LogicalOnly=true, CanonicalPcmBoundaryVerified=false, FullIsolationVerified=false, SceneVerified=false,
            AuxContentEvidence=AuxEvidence(d), DmaLevels=DmaLevels(d), DvdStream=DvdStream(d), NativeCycle=NativeCycle(d), NativeAlignment=NativeAlignment(d),
            Scope="Rational scheduler times in 32 kHz frame units. Final mixed PCM boundaries require independent evidence." };
        EvidenceReviewIO.Write(report,output,directory);
    }
}
}
