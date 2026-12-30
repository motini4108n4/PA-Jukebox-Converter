// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AdventureReview {
public static class RenderEvidenceReview {
    static Dictionary<string,object> Obj(object value) {
        var row=value as Dictionary<string,object>;
        EvidenceReviewIO.Require(row!=null,"Invalid render evidence object."); return row;
    }
    static IList List(object value,int max) {
        var list=value as IList;
        EvidenceReviewIO.Require(list!=null && list.Count<=max,"Invalid render evidence list."); return list;
    }
    static long CountAt(IList list,int n) {
        EvidenceReviewIO.Require(list.Count==2,"Two output passes are required.");
        long value=Convert.ToInt64(list[n]); EvidenceReviewIO.Require(value>=0,"Negative count."); return value;
    }
    public static void Write(string directory,string output) {
        string summary=Path.Combine(directory,"summary.json"), run=Path.Combine(directory,"run.json");
        var r=EvidenceReviewIO.Read(run);
        EvidenceReviewIO.Require(EvidenceReviewIO.N(r,"exit_code")==0 && EvidenceReviewIO.B(r,"summary_valid") &&
            !EvidenceReviewIO.B(r,"audio_written") && !EvidenceReviewIO.B(r,"selected_muted"),"A successful positive diagnostic is required.");
        long selector=EvidenceReviewIO.N(r,"selector");
        EvidenceReviewIO.Require(selector>=1 && selector<=32,"Invalid selector.");
        var doc=EvidenceReviewIO.Read(summary);
        var events=Obj(doc["render_events"]); var full=Obj(doc["full_post_clamp"]);
        var channels=List(events["channels"],2); var nonzero=List(events["nonzero"],2); var peak=List(events["peak"],2);
        long[] counts={CountAt(channels,0),CountAt(channels,1)}, active={CountAt(nonzero,0),CountAt(nonzero,1)};
        for(int i=0;i<2;i++) EvidenceReviewIO.Require(counts[i]>0 && counts[i]%192==0 && active[i]<=counts[i] &&
            CountAt(peak,i)<=32768,"Invalid output activity.");
        long reference=EvidenceReviewIO.N(full,"reference_frames"), compared=EvidenceReviewIO.N(full,"compared_frames"),
            different=EvidenceReviewIO.N(full,"differing_channel_samples");
        bool overflow=EvidenceReviewIO.B(full,"overflow");
        var tracks=List(events["tracks"],32); var ids=new HashSet<long>(); var results=new List<object>();
        long expected=EvidenceReviewIO.N(doc,"tracks"); int pairs=0,same=0,withinBlock=0;
        EvidenceReviewIO.Require(expected>0 && tracks.Count==expected,"Track count mismatch.");
        foreach(object raw in tracks) {
            var t=Obj(raw); long id=EvidenceReviewIO.N(t,"track");
            EvidenceReviewIO.Require(id<expected && ids.Add(id),"Invalid or duplicate track.");
            var passes=List(t["passes"],4); Dictionary<string,object> prev=null; var comparisons=new List<object>();
            foreach(object value in passes) {
                var e=Obj(value); long mark=EvidenceReviewIO.N(e,"mark_frame"), tick=EvidenceReviewIO.N(e,"mark_tick");
                bool applied=EvidenceReviewIO.B(e,"applied");
                if(applied) {
                    long at=EvidenceReviewIO.N(e,"apply_frame"), offset=EvidenceReviewIO.N(e,"offset");
                    EvidenceReviewIO.Require(offset<96 && at>=offset && (at-offset)%96==0 &&
                        EvidenceReviewIO.N(e,"note_tick")>=tick,"Invalid application position.");
                }
                if(prev!=null) {
                    long oldMark=EvidenceReviewIO.N(prev,"mark_frame");
                    EvidenceReviewIO.Require(mark>oldMark && tick>EvidenceReviewIO.N(prev,"mark_tick"),"Unordered markers.");
                    if(applied && EvidenceReviewIO.B(prev,"applied")) {
                        long markDelta=mark-oldMark;
                        long applyDelta=EvidenceReviewIO.N(e,"apply_frame")-EvidenceReviewIO.N(prev,"apply_frame");
                        bool cursor=EvidenceReviewIO.N(e,"cursor")==EvidenceReviewIO.N(prev,"cursor") &&
                            EvidenceReviewIO.B(e,"running") && EvidenceReviewIO.B(prev,"running");
                        pairs++; if(cursor) same++; if(applyDelta==markDelta) withinBlock++;
                        comparisons.Add(new { MarkDelta=markDelta, ApplyDelta=applyDelta,
                            ApplyMinusMarkDelta=applyDelta-markDelta, SameRunningCursor=cursor });
                    }
                }
                prev=e;
            }
            results.Add(new { Track=id, MarkerCount=passes.Count, Comparisons=comparisons });
        }
        object firstPass=null, observedSplice=null, dmaObservation=null;
        long? spliceOffset=null, splicePeriod=null;
        if(doc.ContainsKey("first_pass_comparison")) {
            var first=Obj(doc["first_pass_comparison"]);
            long firstFrames=EvidenceReviewIO.N(first,"first_frames"), secondFrames=EvidenceReviewIO.N(first,"second_frames"),
                checkedFrames=EvidenceReviewIO.N(first,"compared_frames"), differences=EvidenceReviewIO.N(first,"different_channels");
            bool firstOverflow=EvidenceReviewIO.B(first,"overflow");
            EvidenceReviewIO.Require(checkedFrames<=firstFrames && checkedFrames<=secondFrames &&
                differences<=checked(2*checkedFrames),"Invalid first interval comparison.");
            long lastDifference=0;
            if(differences>0) {
                lastDifference=EvidenceReviewIO.N(first,"last_difference");
                EvidenceReviewIO.Require(lastDifference<checkedFrames,"Invalid last difference.");
            }
            firstPass=new { FirstFrames=firstFrames, SecondFrames=secondFrames, ComparedFrames=checkedFrames,
                DifferingChannelSamples=differences, Overflow=firstOverflow,
                ObservedExact=!firstOverflow && firstFrames>0 && firstFrames==secondFrames &&
                    firstFrames==checkedFrames && differences==0 };
            var visits=List(doc["visits"],4);
            if(visits.Count==4) {
                long[] at=visits.Cast<object>().Select(v=>EvidenceReviewIO.N(Obj(v),"frame")).ToArray();
                long period=at[1]-at[0], offset=differences==0?0:checked(lastDifference+1);
                bool exact=!firstOverflow && !overflow && period>0 && at[2]-at[1]==period &&
                    at[3]-at[2]==period && firstFrames==period && secondFrames==period &&
                    checkedFrames==period && reference==period && compared==period && different==0 &&
                    active[0]>0 && active[1]>0 && offset<period;
                if(exact) { spliceOffset=offset; splicePeriod=period; }
                // A suffix equal in A/B plus complete B/C equality proves the
                // rotated observed interval [offset, offset+period) for A/B vs B/C.
                observedSplice=new { ObservedSampleExactSplice=exact,
                    OffsetFromFirstMarker=exact?(long?)offset:null, PeriodFrames=exact?(long?)period:null,
                    NativeStartFrame=exact?(long?)checked(at[0]+offset):null,
                    NativeEndFrame=exact?(long?)checked(at[0]+offset+period):null,
                    CanonicalLoopVerified=false, FullIsolationVerified=false,
                    Scope="Observed output repetition only. The splice is not an authored loop marker and is not a WAV-relative position." };
            }
        }
        if(doc.ContainsKey("dma_evidence")) {
            var d=Obj(doc["dma_evidence"]);
            long blocks=EvidenceReviewIO.N(d,"dma_blocks"), direct=EvidenceReviewIO.N(d,"direct"),
                content=EvidenceReviewIO.N(d,"unique_content"), ambiguous=EvidenceReviewIO.N(d,"ambiguous"),
                missing=EvidenceReviewIO.N(d,"missing"), silent=EvidenceReviewIO.N(d,"silent_unmatched"),
                contiguous=EvidenceReviewIO.N(d,"contiguous"), repeated=EvidenceReviewIO.N(d,"repeated"),
                backward=EvidenceReviewIO.N(d,"backward"), forward=EvidenceReviewIO.N(d,"forward");
            EvidenceReviewIO.Require(blocks==checked(direct+content+ambiguous+missing+silent) &&
                checked(contiguous+repeated+backward+forward)<=Math.Max(0,direct+content-1),
                "Invalid DMA accounting.");
            var marks=List(d["markers"],4); var visits=List(doc["visits"],4);
            EvidenceReviewIO.Require(marks.Count==4 && visits.Count==4,"Four DMA markers are required.");
            long[] ax=new long[4], dma=new long[4]; bool mapped=true;
            for(int i=0;i<4;i++) {
                var m=Obj(marks[i]); ax[i]=EvidenceReviewIO.N(m,"ax_frame");
                EvidenceReviewIO.Require(ax[i]==EvidenceReviewIO.N(Obj(visits[i]),"frame"),"DMA marker mismatch.");
                mapped &= EvidenceReviewIO.B(m,"mapped"); dma[i]=EvidenceReviewIO.N(m,"dma_frame");
            }
            bool equalOffsets=mapped;
            for(int i=0;i<3;i++) equalOffsets &= dma[i+1]-dma[i]==ax[i+1]-ax[i];
            var offsets=List(d["dma_minus_ax_frames"],2);
            var lag=List(d["lag_ticks"],2);
            EvidenceReviewIO.Require(offsets.Count==2 && lag.Count==2,"Invalid DMA clock bounds.");
            long low=Convert.ToInt64(offsets[0]), high=Convert.ToInt64(offsets[1]);
            long lagLow=Convert.ToInt64(lag[0]), lagHigh=Convert.ToInt64(lag[1]);
            EvidenceReviewIO.Require(low<=high && lagLow<=lagHigh,"Unordered DMA clock bounds.");
            bool uninterrupted=direct>0 && content==0 && ambiguous==0 && missing==0 && contiguous==direct-1 &&
                repeated==0 && backward==0 && forward==0 && low==high && equalOffsets;
            object dmaSplice=null;
            if(uninterrupted && spliceOffset.HasValue && splicePeriod.HasValue)
                dmaSplice=new { StartFromFirstTaggedDmaFrame=checked(dma[0]+spliceOffset.Value),
                    EndFromFirstTaggedDmaFrame=checked(dma[0]+spliceOffset.Value+splicePeriod.Value),
                    PeriodFrames=splicePeriod.Value, CanonicalLoopVerified=false };
            dmaObservation=new { DirectBlocks=direct, DmaBlocks=blocks, SilentUnmatched=silent,
                Contiguous=contiguous, UninterruptedExactAddressAndBytes=uninterrupted,
                LagTicks=new[]{lagLow,lagHigh}, DmaMinusAxFrames=new[]{low,high},
                ObservedDmaSplice=dmaSplice, PhysicalDeviceTimingVerified=false };
        }
        var report=new { Schema="adventure-render-evidence-review-v1", Selector=selector,
            SummarySha256=EvidenceReviewIO.Hash(summary), RunSha256=EvidenceReviewIO.Hash(run),
            ReferenceFrames=reference, ComparedFrames=compared, DifferingChannelSamples=different,
            ObservedNonzeroRepeat=!overflow && reference>0 && reference==compared && different==0 && active[0]>0 && active[1]>0,
            NonzeroChannels=active, AppliedPairs=pairs, SameRunningCursorPairs=same, EqualDeltaPairs=withinBlock,
            Tracks=results, FirstPassComparison=firstPass, ObservedSplice=observedSplice, DmaObservation=dmaObservation,
            CanonicalIntroVerified=false, FullIsolationVerified=false, SceneVerified=false,
            SampleExactLoopVerified=false,
            Scope="AX processing positions and post-clamp repeat activity. Neither a processing boundary nor a repeated output establishes the canonical song loop." };
        EvidenceReviewIO.Write(report,output,directory);
    }
}
}
