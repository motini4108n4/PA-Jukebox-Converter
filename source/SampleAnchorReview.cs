// SPDX-License-Identifier: GPL-2.0-or-later
// Review native first-return metadata against an independently supplied local SMD.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace AdventureReview {
public static class SampleAnchorReview {
    static Dictionary<string,object> Obj(object v) {
        var d=v as Dictionary<string,object>;
        EvidenceReviewIO.Require(d!=null,"Invalid diagnostic object."); return d;
    }
    static IList List(object v,int max) {
        var a=v as IList;
        EvidenceReviewIO.Require(a!=null && a.Count>0 && a.Count<=max,"Invalid diagnostic list."); return a;
    }
    static byte[] Source(string path) {
        const int max=8*1024*1024;
        using(Stream s=path=="-"?Console.OpenStandardInput():File.OpenRead(path))
        using(var m=new MemoryStream()) {
            byte[] b=new byte[8192]; int n;
            while((n=s.Read(b,0,b.Length))>0) {
                EvidenceReviewIO.Require(m.Length+n<=max,"SMD exceeds the size limit."); m.Write(b,0,n);
            }
            return m.ToArray();
        }
    }
    static uint Be(byte[] b,int i) {
        EvidenceReviewIO.Require(i>=0 && i<=b.Length-4,"Truncated SMD.");
        return ((uint)b[i]<<24)|((uint)b[i+1]<<16)|((uint)b[i+2]<<8)|b[i+3];
    }
    static List<int[]> Ranges(byte[] b) {
        EvidenceReviewIO.Require(b.Length>=144 && Be(b,0)==0x736d6462,"Expected an SMD sequence.");
        var ranges=new List<int[]>(); int pos=128;
        while(pos<=b.Length-16) {
            uint size=Be(b,pos+12);
            EvidenceReviewIO.Require(size<=b.Length-pos-16,"Invalid SMD chunk.");
            if(Be(b,pos)==0x74726b20 && size>=4) ranges.Add(new[]{pos+20,pos+16+(int)size});
            pos=checked((pos+16+(int)size+3)&~3);
        }
        EvidenceReviewIO.Require(ranges.Count>0 && ranges.Count<=32,"Invalid SMD track count."); return ranges;
    }
    static bool Matches(byte[] b,long basis,Dictionary<string,object> o,int[] range) {
        long m=EvidenceReviewIO.N(o,"mark")-basis, e=EvidenceReviewIO.N(o,"end")-basis,
            r=EvidenceReviewIO.N(o,"resume")-basis;
        return EvidenceReviewIO.B(o,"matched") && m>=range[0] && m<range[1] && e>=range[0] && e<range[1]
            && r>=range[0] && r<range[1] && r==m+1 && b[(int)m]==0x99 && b[(int)e]==0x98;
    }
    public static bool IsFirst(string directory) {
        var d=EvidenceReviewIO.Read(Path.Combine(directory,"summary.json"));
        var visits=d.ContainsKey("visits")?d["visits"] as IList:null;
        return d.ContainsKey("note_contributions") && visits!=null && visits.Count==2;
    }
    public static void Write(string directory,string source,string output) {
        string summary=Path.Combine(directory,"summary.json"), run=Path.Combine(directory,"run.json");
        var r=EvidenceReviewIO.Read(run); long selector=EvidenceReviewIO.N(r,"selector");
        EvidenceReviewIO.Require(selector>=1 && selector<=32 && EvidenceReviewIO.N(r,"exit_code")==0 &&
            EvidenceReviewIO.B(r,"summary_valid") && !EvidenceReviewIO.B(r,"selected_muted") &&
            !EvidenceReviewIO.B(r,"audio_written"),"A successful positive metadata run is required.");
        var d=EvidenceReviewIO.Read(summary); var capture=Obj(d["private_capture"]);
        EvidenceReviewIO.Require(!EvidenceReviewIO.B(capture,"requested") && !EvidenceReviewIO.B(capture,"failed"),
            "Metadata-only diagnostic required.");
        var identities=EvidenceReviewIO.Read(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"resources","native-review","sequence-identities.json"));
        string key=selector.ToString(System.Globalization.CultureInfo.InvariantCulture);
        EvidenceReviewIO.Require(identities.ContainsKey(key),"Unknown selector.");
        var identity=Obj(identities[key]); byte[] b=Source(source); string hash;
        using(var sha=SHA256.Create()) hash=BitConverter.ToString(sha.ComputeHash(b)).Replace("-","").ToLowerInvariant();
        EvidenceReviewIO.Require(String.Equals(hash,(string)identity["sha256"],StringComparison.OrdinalIgnoreCase),"SMD identity mismatch.");
        var ranges=Ranges(b); var tracks=List(Obj(d["loop_targets"])["tracks"],32);
        EvidenceReviewIO.Require(tracks.Count==ranges.Count && tracks.Count==EvidenceReviewIO.N(d,"tracks"),"Track count mismatch.");
        var observations=new List<Tuple<Dictionary<string,object>,int[]>>();
        for(int i=0;i<tracks.Count;i++) {
            var t=Obj(tracks[i]); EvidenceReviewIO.Require(EvidenceReviewIO.N(t,"track")==i,"Track order mismatch.");
            var list=t["observations"] as IList;
            EvidenceReviewIO.Require(list!=null && list.Count<=3,"Invalid return observations.");
            foreach(object item in list) observations.Add(Tuple.Create(Obj(item),ranges[i]));
        }
        EvidenceReviewIO.Require(observations.Count>0,"No observed returns.");
        var first=observations[0]; long mark=EvidenceReviewIO.N(first.Item1,"mark");
        var bases=new List<long>();
        for(int i=first.Item2[0];i<first.Item2[1];i++) if(b[i]==0x99) {
            long basis=mark-i;
            if(basis>=0 && observations.All(o=>Matches(b,basis,o.Item1,o.Item2))) bases.Add(basis);
        }
        EvidenceReviewIO.Require(bases.Count==1,"The guest addresses do not identify one SMD base.");
        long baseAddress=bases[0];
        var dma=Obj(d["dma_evidence"]); var markers=List(dma["markers"],4);
        EvidenceReviewIO.Require(markers.Count==4,"Invalid DMA markers.");
        var delta=dma["dma_minus_ax_frames"] as IList;
        EvidenceReviewIO.Require(delta!=null && delta.Count==2,"Invalid DMA offset.");
        long lo=Convert.ToInt64(delta[0]), hi=Convert.ToInt64(delta[1]);
        var visits=List(d["visits"],2); EvidenceReviewIO.Require(visits.Count==2,"Two visits required.");
        long[] ax=new long[2], physical=new long[2]; bool mapped=true;
        for(int i=0;i<2;i++) {
            var m=Obj(markers[i]); ax[i]=EvidenceReviewIO.N(m,"ax_frame"); physical[i]=EvidenceReviewIO.N(m,"dma_frame");
            mapped &= EvidenceReviewIO.B(m,"mapped") && ax[i]==EvidenceReviewIO.N(Obj(visits[i]),"frame") && physical[i]-ax[i]==lo;
        }
        bool direct=mapped && lo==hi && EvidenceReviewIO.N(dma,"direct")>0 &&
            EvidenceReviewIO.N(dma,"unique_content")==0 && EvidenceReviewIO.N(dma,"ambiguous")==0 &&
            EvidenceReviewIO.N(dma,"missing")==0 && EvidenceReviewIO.N(dma,"contiguous")==EvidenceReviewIO.N(dma,"direct")-1 &&
            EvidenceReviewIO.N(dma,"repeated")==0 && EvidenceReviewIO.N(dma,"backward")==0 && EvidenceReviewIO.N(dma,"forward")==0;
        var notes=List(Obj(d["note_contributions"])["tracks"],32);
        EvidenceReviewIO.Require(notes.Count==tracks.Count,"Note track count mismatch.");
        var rows=new List<object>(); int stable=0; long?[] earliest=new long?[2];
        for(int i=0;i<notes.Count;i++) {
            var t=Obj(notes[i]); EvidenceReviewIO.Require(EvidenceReviewIO.N(t,"track")==i,"Invalid note track.");
            var passes=List(t["passes"],2); EvidenceReviewIO.Require(passes.Count==2,"Invalid note passes.");
            long?[] offsets=new long?[2], physicalFrames=new long?[2];
            for(int j=0;j<2;j++) {
                var p=Obj(passes[j]); EvidenceReviewIO.Require(EvidenceReviewIO.N(p,"mark_frame")==ax[j],"Mark mismatch.");
                if(!EvidenceReviewIO.B(p,"observed")) continue;
                long at=EvidenceReviewIO.N(p,"first_contribution_frame"), block=EvidenceReviewIO.N(p,"apply_frame"),
                    within=EvidenceReviewIO.N(p,"apply_offset");
                EvidenceReviewIO.Require(within<96 && at>=checked(block+within) && at<checked(block+96) && at>=ax[j] &&
                    EvidenceReviewIO.N(p,"note_tick")>=EvidenceReviewIO.N(p,"mark_tick"),"Invalid sample observation.");
                offsets[j]=at-ax[j]; long projected=checked(at+lo);
                if(direct && projected>=0 && projected<checked(EvidenceReviewIO.N(dma,"dma_blocks")*8)) physicalFrames[j]=projected;
                if(!earliest[j].HasValue || offsets[j]<earliest[j]) earliest[j]=offsets[j];
            }
            bool same=offsets[0].HasValue && offsets[0]==offsets[1]; if(same) stable++;
            rows.Add(new { Track=i, FirstVoiceOffsets=offsets, MappedDmaFrames=physicalFrames, SameObservedOffset=same });
        }
        var result=new { Schema="adventure-first-sample-anchors-v1", Selector=selector, SequenceKey=identity["key"],
            SourceSha256=hash, SummarySha256=EvidenceReviewIO.Hash(summary), RunSha256=EvidenceReviewIO.Hash(run),
            SourceOpcodeMatched=true, GuestBase=baseAddress, MatchedReturns=observations.Count, DirectContiguousDma=direct,
            DmaMinusAxFrames=delta, MarkerPeriodFrames=ax[1]-ax[0], EarliestNewVoiceOffsets=earliest,
            StableObservedTracks=stable, Tracks=rows, FullMixedBoundaryVerified=false, FullIsolationVerified=false,
            SceneVerified=false, Scope="New-voice samples before final mixing; sustained voices and acoustic loop remain unverified." };
        if(source=="-") EvidenceReviewIO.Write(result,output,directory);
        else EvidenceReviewIO.Write(result,output,directory,source);
    }
}
}
