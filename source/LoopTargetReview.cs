// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AdventureReview {
public static class LoopTargetReview {
    static Dictionary<string,object> Obj(object value) {
        var d=value as Dictionary<string,object>;
        EvidenceReviewIO.Require(d!=null,"Invalid loop target object."); return d;
    }
    static IList List(object value,int limit) {
        var a=value as IList;
        EvidenceReviewIO.Require(a!=null && a.Count>0 && a.Count<=limit,"Invalid loop target list."); return a;
    }
    public static void Write(string directory,string output) {
        string summary=Path.Combine(directory,"summary.json"), run=Path.Combine(directory,"run.json");
        var r=EvidenceReviewIO.Read(run);
        EvidenceReviewIO.Require(EvidenceReviewIO.N(r,"exit_code")==0 && EvidenceReviewIO.B(r,"summary_valid") &&
            !EvidenceReviewIO.B(r,"selected_muted"),"A successful positive run is required.");
        long selector=EvidenceReviewIO.N(r,"selector");
        EvidenceReviewIO.Require(selector>0 && selector<=32,"Invalid selector.");
        var doc=EvidenceReviewIO.Read(summary); var evidence=Obj(doc["loop_targets"]);
        var tracks=List(evidence["tracks"],32);
        EvidenceReviewIO.Require(tracks.Count==EvidenceReviewIO.N(doc,"tracks"),"Track count mismatch.");
        var rows=new List<object>(); int returns=0;
        for(int i=0;i<tracks.Count;i++) {
            var t=Obj(tracks[i]);
            EvidenceReviewIO.Require(EvidenceReviewIO.N(t,"track")==i && EvidenceReviewIO.N(t,"marks")==1 &&
                EvidenceReviewIO.N(t,"ends")==3 && EvidenceReviewIO.N(t,"returns")==3,"Incomplete track observations.");
            var obs=List(t["observations"],3);
            EvidenceReviewIO.Require(obs.Count==3,"Three returns are required.");
            long mark=0,end=0,previous=0; var frames=new List<long>();
            foreach(object item in obs) {
                var o=Obj(item); long m=EvidenceReviewIO.N(o,"mark"), e=EvidenceReviewIO.N(o,"end"),
                    dest=EvidenceReviewIO.N(o,"resume"), mt=EvidenceReviewIO.N(o,"mark_tick"),
                    et=EvidenceReviewIO.N(o,"end_tick"), rt=EvidenceReviewIO.N(o,"resume_tick"),
                    mf=EvidenceReviewIO.N(o,"mark_frame"), ef=EvidenceReviewIO.N(o,"end_frame"),
                    rf=EvidenceReviewIO.N(o,"resume_frame");
                EvidenceReviewIO.Require(EvidenceReviewIO.B(o,"matched") && m>0 && e>m && dest==m+1 &&
                    mt<=et && et<=rt && mf<=ef && ef<=rf && rf>previous &&
                    (mark==0 || (mark==m && end==e)),"Inconsistent branch target.");
                mark=m; end=e; previous=rf; frames.Add(rf); returns++;
            }
            rows.Add(new { Track=i, MarkAddress=mark, EndAddress=end, ResumeAddress=mark+1, ReturnAxFrames=frames });
        }
        var dma=Obj(doc["dma_evidence"]); var markers=List(dma["markers"],4);
        EvidenceReviewIO.Require(markers.Count==4,"Four DMA markers are required.");
        long[] ax=new long[4], physical=new long[4];
        for(int i=0;i<4;i++) {
            var m=Obj(markers[i]);
            EvidenceReviewIO.Require(EvidenceReviewIO.B(m,"mapped"),"Unmapped DMA marker.");
            ax[i]=EvidenceReviewIO.N(m,"ax_frame"); physical[i]=EvidenceReviewIO.N(m,"dma_frame");
        }
        long period=ax[1]-ax[0];
        EvidenceReviewIO.Require(period>0 && Enumerable.Range(0,3).All(i=>ax[i+1]-ax[i]==period &&
            physical[i+1]-physical[i]==period),"Inconsistent marker periods.");
        bool direct=EvidenceReviewIO.N(dma,"direct")>0 && EvidenceReviewIO.N(dma,"unique_content")==0 &&
            EvidenceReviewIO.N(dma,"ambiguous")==0 && EvidenceReviewIO.N(dma,"missing")==0 &&
            EvidenceReviewIO.N(dma,"contiguous")==EvidenceReviewIO.N(dma,"direct")-1 &&
            EvidenceReviewIO.N(dma,"repeated")==0 && EvidenceReviewIO.N(dma,"backward")==0 &&
            EvidenceReviewIO.N(dma,"forward")==0;
        object noteReview=null;
        if(doc.ContainsKey("note_contributions")) {
            var notes=List(Obj(doc["note_contributions"])["tracks"],32);
            EvidenceReviewIO.Require(notes.Count==tracks.Count,"Note track count mismatch.");
            var noteRows=new List<object>(); int stable=0; long? earliest=null;
            for(int i=0;i<notes.Count;i++) {
                var t=Obj(notes[i]); var passes=List(t["passes"],4);
                EvidenceReviewIO.Require(EvidenceReviewIO.N(t,"track")==i && passes.Count==4,"Invalid note track.");
                var offsets=new List<long?>();
                for(int j=0;j<4;j++) {
                    var p=Obj(passes[j]); long mark=EvidenceReviewIO.N(p,"mark_frame");
                    EvidenceReviewIO.Require(mark==ax[j],"Note marker mismatch.");
                    if(!EvidenceReviewIO.B(p,"observed")) { offsets.Add(null); continue; }
                    long first=EvidenceReviewIO.N(p,"first_contribution_frame"), apply=EvidenceReviewIO.N(p,"apply_frame"),
                        offset=EvidenceReviewIO.N(p,"apply_offset");
                    EvidenceReviewIO.Require(offset<96 && first>=checked(apply+offset) && first<checked(apply+96) &&
                        first>=mark && EvidenceReviewIO.N(p,"note_tick")>=EvidenceReviewIO.N(p,"mark_tick"),
                        "Invalid new-voice contribution.");
                    long delta=first-mark; offsets.Add(delta);
                    if(j<3 && (!earliest.HasValue || delta<earliest.Value)) earliest=delta;
                }
                bool same=offsets[0].HasValue && offsets[0]==offsets[1] && offsets[1]==offsets[2];
                if(same) stable++;
                noteRows.Add(new { Track=i, OffsetsFromMarker=offsets, StableFirstThree=same });
            }
            noteReview=new { StableTracks=stable, EarliestObservedNewVoiceOffset=earliest, Tracks=noteRows,
                FinalMixedSampleBoundaryVerified=false };
        }
        EvidenceReviewIO.Write(new { Schema="adventure-loop-target-review-v1", Selector=selector,
            SummarySha256=EvidenceReviewIO.Hash(summary), RunSha256=EvidenceReviewIO.Hash(run),
            TrackCount=tracks.Count, MatchedReturns=returns, Tracks=rows, MarkerPeriodFrames=period,
            DirectContinuousDma=direct, NoteContributions=noteReview, AuthoredSampleBoundaryVerified=false,
            FullIsolationVerified=false, SceneVerified=false,
            Scope="Guest branch destinations and AX/DMA marker periods. These do not establish the acoustic loop start." },
            output,directory);
    }
}
}
