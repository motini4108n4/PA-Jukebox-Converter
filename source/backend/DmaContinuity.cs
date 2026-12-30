// SPDX-License-Identifier: GPL-2.0-or-later
// Read-only diagnostics. No threshold here certifies a loop or exports audio.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace AdventureExport {
public static class DmaContinuity {
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer { MaxJsonLength=16000000 };
    static T Read<T>(string path) { return Json.Deserialize<T>(File.ReadAllText(path,Encoding.UTF8)); }
    static void Require(bool ok,string reason) { if(!ok) throw new InvalidDataException(reason); }
    static int Sample(byte[] b,int frame,int ch) { int p=4*frame+2*ch; return (short)(b[p]|(b[p+1]<<8)); }
    static int Step(byte[] a,int i,byte[] b,int j) {
        return Math.Max(Math.Abs(Sample(a,i,0)-Sample(b,j,0)),Math.Abs(Sample(a,i,1)-Sample(b,j,1)));
    }
    public sealed class AlignedSpan {
        public int ShiftFrames { get; set; } public int AnchorOffsetFrames { get; set; }
        public int ExactSpanFrames { get; set; } public int StartFromFirstReturn { get; set; }
        public int EndFromFirstReturn { get; set; }
    }
    static bool EqualFrame(byte[] a,int i,byte[] b,int j) {
        i*=4; j*=4;
        return a[i]==b[j] && a[i+1]==b[j+1] && a[i+2]==b[j+2] && a[i+3]==b[j+3];
    }
    // The AX marker is block-quantized. Search only existing PCM, without changing
    // the capture or treating a match as proof of a canonical loop.
    static AlignedSpan Align(PcmReader pcm,long a,long b,long c) {
        if(a<0 || b<=a || c<=b || c>pcm.Frames) return null;
        long x0=Math.Max(0,a-384), y0=Math.Max(0,b-576);
        long xe=Math.Min(b,a+320000), ye=Math.Min(c,b+320192);
        if(xe<=x0 || ye<=y0) return null;
        byte[] x=pcm.ReadFrames(x0,checked((int)(xe-x0))), y=pcm.ReadFrames(y0,checked((int)(ye-y0)));
        AlignedSpan best=null;
        foreach(int off in new[]{0,96,384,1536,6144,32000}) {
            long ax=a+off;
            if(ax+256>xe) continue;
            int xi=checked((int)(ax-x0));
            var distinct=new HashSet<uint>();
            for(int k=0;k<256 && distinct.Count<16;k++) {
                int p=(xi+k)*4;
                distinct.Add((uint)(x[p]|x[p+1]<<8|x[p+2]<<16|x[p+3]<<24));
            }
            if(distinct.Count<16) continue;
            for(int shift=-192;shift<=192;shift++) {
                long ay=b+off+shift;
                if(ay<y0 || ay+256>ye) continue;
                int yi=checked((int)(ay-y0)); bool match=true;
                for(int k=0;k<256;k++) if(!EqualFrame(x,xi+k,y,yi+k)) { match=false; break; }
                if(!match) continue;
                int left=0, maxLeft=(int)Math.Min(off+384,Math.Min(ax-x0,ay-y0));
                while(left<maxLeft && EqualFrame(x,xi-left-1,y,yi-left-1)) left++;
                int right=0, maxRight=(int)Math.Min(xe-ax,ye-ay);
                while(right<maxRight && EqualFrame(x,xi+right,y,yi+right)) right++;
                if(best==null || left+right>best.ExactSpanFrames)
                    best=new AlignedSpan { ShiftFrames=shift,AnchorOffsetFrames=off,ExactSpanFrames=left+right,
                        StartFromFirstReturn=off-left,EndFromFirstReturn=off+right };
            }
        }
        return best;
    }
    static object NoteOnsets(DmaSummary s) {
        var cap=s.private_capture; var dma=s.dma_evidence; var markers=dma.markers;
        long dmaOffset=markers[0].dma_frame-markers[0].ax_frame;
        bool mapping=cap.complete && dma.direct>0 && dma.contiguous==dma.direct-1 && dma.missing==0 &&
            dma.repeated==0 && dma.backward==0 && dma.forward==0 && dma.unique_content==0 && dma.ambiguous==0 &&
            markers.All(m=>m.mapped && m.dma_frame-m.ax_frame==dmaOffset);
        var tracks=s.note_contributions==null || s.note_contributions.tracks==null ?
            new DmaNoteTrack[0] : s.note_contributions.tracks;
        var results=tracks.Select(t=> {
            var passes=(t.passes??new DmaNotePass[0]).Take(3).Select(p=> {
                long? first=p.observed && p.first_contribution_frame>=0 && p.first_contribution_frame<9007199254740992.0 ?
                    (long?)p.first_contribution_frame : null;
                bool inCapture=mapping && first.HasValue && first.Value>=cap.first_ax_frame && first.Value<cap.next_ax_frame;
                long? mapped=inCapture ? first.Value+dmaOffset : (long?)null;
                long? captured=inCapture ? first.Value-cap.first_ax_frame : (long?)null;
                return new { p.observed,MarkAxFrame=p.mark_frame,FirstContributionAxFrame=first,
                    FirstContributionDmaFrame=mapped,FirstContributionCapturedFrame=captured,
                    OffsetFromMark=first.HasValue?(long?)(first.Value-p.mark_frame):null,
                    p.apply_frame,p.apply_offset,p.note_tick,p.voices,p.event_allocations,p.event_sum,p.event_xor };
            }).ToArray();
            bool stable=passes.Length==3 && passes.All(p=>p.OffsetFromMark.HasValue) &&
                passes.Select(p=>p.OffsetFromMark.Value).Distinct().Count()==1;
            bool steady=passes.Length==3 && passes[1].voices>0 &&
                passes[1].voices==passes[2].voices && passes[1].event_sum!=null &&
                passes[1].event_sum==passes[2].event_sum && passes[1].event_xor==passes[2].event_xor;
            bool coverage=passes.Length==3 && passes.Skip(1).All(p=>p.event_sum!=null &&
                p.event_xor!=null && p.event_allocations==p.voices);
            return new { t.track,FirstThreeOffsetsStable=stable,SteadyNewVoiceSignatureMatches=steady,
                SteadyNewVoiceAllocationCoverage=coverage,Passes=passes };
        }).ToArray();
        return new { DmaMappingVerified=mapping,Tracks=results,
            Scope="First nonzero new-voice delta in the AX main mixer, before final processing. " +
                "A stable onset offset does not certify a whole-track loop boundary or isolated output." };
    }
    public static object Audit(string root) {
        string dir=Path.Combine(Path.GetFullPath(root),"positive");
        string wav=Path.Combine(dir,"owned.wav"), summary=Path.Combine(dir,"summary.json");
        var receipt=Read<DmaReceipt>(Path.Combine(dir,"capture.json"));
        Require(receipt!=null && receipt.Schema=="adventure-dma-capture-v1" && !receipt.Muted && receipt.InputUnchanged &&
            String.Equals(receipt.EngineSha256,DmaReview.Hash(DmaReview.Engine),StringComparison.OrdinalIgnoreCase) &&
            String.Equals(receipt.InputLockSha256,DmaReview.Hash(DmaReview.InputLock),StringComparison.OrdinalIgnoreCase) &&
            String.Equals(receipt.WaveSha256,DmaReview.Hash(wav),StringComparison.OrdinalIgnoreCase) &&
            String.Equals(receipt.SummarySha256,DmaReview.Hash(summary),StringComparison.OrdinalIgnoreCase),"Capture identity mismatch.");
        var s=Read<DmaSummary>(summary);
        Require(s!=null && s.private_capture!=null && s.dma_evidence!=null && s.dma_evidence.markers!=null &&
            s.dma_evidence.markers.Length==4 && s.loop_targets!=null && s.loop_targets.tracks!=null,"Missing native evidence.");
        long[] marks=s.dma_evidence.markers.Select(m=>m.ax_frame-s.private_capture.first_ax_frame).ToArray();
        var tracks=s.loop_targets.tracks.Where(t=>t.observations!=null && t.observations.Length>=3).Select(t=>new {
            Track=t.track, Matched=t.observations.Take(3).All(o=>o.matched),
            Intervals=Enumerable.Range(0,2).Select(i=>new {
                AxFrames=t.observations[i+1].resume_frame-t.observations[i].resume_frame,
                ClockFrames=(t.observations[i+1].resume_tick-t.observations[i].resume_tick)*4.0/91125.0,
                ClockMinusAxFrames=(t.observations[i+1].resume_tick-t.observations[i].resume_tick)*4.0/91125.0-
                    (t.observations[i+1].resume_frame-t.observations[i].resume_frame)
            }).ToArray()
        }).ToArray();
        object continuity=null; AlignedSpan aligned=null;
        using(var pcm=new PcmReader(wav)) {
            Require(pcm.Rate==32000 && pcm.Channels==2,"Expected native stereo 32 kHz PCM.");
            long a=marks[1],b=marks[2];
            aligned=Align(pcm,a,b,marks[3]);
            if(a>=320 && b>=416 && a+320<=pcm.Frames && b+416<=pcm.Frames) {
                byte[] left=pcm.ReadFrames(a-320,640), right=pcm.ReadFrames(b-416,832);
                int[] steps=new int[1278]; int k=0;
                for(int i=1;i<640;i++) steps[k++]=Step(left,i-1,left,i);
                for(int i=97;i<=735;i++) steps[k++]=Step(right,i-1,right,i);
                Array.Sort(steps);
                var offsets=new System.Collections.Generic.List<int>();
                bool varying=false;
                for(int i=1;i<64;i++) if(Step(left,288,left,288+i)!=0) { varying=true; break; }
                if(varying) for(int shift=-384;shift<=384;shift++) {
                    bool same=true; int at=384+shift;
                    for(int i=0;i<64 && same;i++) same=Step(left,288+i,right,at+i)==0;
                    if(same) offsets.Add(shift);
                }
                continuity=new { HypotheticalJoinPeakStep=Step(right,415,left,320),
                    NaturalStepP99=steps[(int)(.99*(steps.Length-1))],NaturalStepMax=steps[steps.Length-1],
                    NativeStepAtReturn=Step(right,415,right,416),Exact64FrameAnchorOffsets=offsets.ToArray() };
            }
        }
        return new { Schema="adventure-dma-continuity-audit-v1",receipt.Selector,receipt.SequenceKey,
            NativeMarkerFrames=marks,Tracks=tracks,Continuity=continuity,AlignedReturnComparison=aligned,
            NativeNoteOnsets=NoteOnsets(s),GlobalPhase=DmaPhaseEvidence.Inspect(s),CanonicalLoopVerified=false,
            FullIsolationVerified=false,SceneVerified=false,
            Scope="Guest tick intervals at 729 MHz / 32 kHz and native PCM steps near a return. " +
                "The aligned comparison searches up to 192 frames either side for at most 10 seconds. " +
                "A small step or an exact local anchor does not certify the canonical sample boundary." };
    }
    public static void Write(string root,string output) {
        object result=Audit(root); byte[] data=new UTF8Encoding(false).GetBytes(Json.Serialize(result));
        using(var f=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.Read)) f.Write(data,0,data.Length);
    }
}
}
