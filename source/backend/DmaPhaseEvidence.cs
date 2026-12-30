 // SPDX-License-Identifier: GPL-2.0-or-later
 // Observe new-voice sample phases. Sustained voices and canonical boundaries are excluded.
 using System;
 using System.Linq;
 namespace AdventureExport {
 public sealed class DmaPhaseEvidence {
     public bool Measured {get;set;} public bool SeamExact {get;set;} public int SeamBeforeFrames {get;set;} public long SeamAfterFrames {get;set;}
     public bool NativeMappingVerified {get;set;}
     public bool TraceCoverageComplete {get;set;} public bool NoteTracksCovered {get;set;}
     public bool NativePeriodsEqual {get;set;}
     public int CoveredTracks {get;set;}
     public int MatchingTracks {get;set;}
     public int TrackCount {get;set;}
     public long NewVoiceEvents {get;set;}
     public long? AnchorOffsetFrames {get;set;}
     public long? AnchorCapturedFrame {get;set;}
     public long? NextAnchorCapturedFrame {get;set;}
     public string Scope {get;set;}
     static Tuple<long,long>[] Events(DmaNotePass p,long marker,long period) {
         if(p==null || p.event_offsets==null || p.event_trace_dropped!=0 ||
             p.event_allocations!=p.voices || p.event_offsets.LongLength!=p.voices) return null;
         var result=new Tuple<long,long>[p.event_offsets.Length];
         for(int i=0;i<result.Length;i++) {
             long[] x=p.event_offsets[i];
             if(x==null || x.Length!=2 || x[0]<0 || x[1]<0) return null;
             long at;
             try { at=checked(p.mark_frame+x[1]-marker); } catch(OverflowException) { return null; }
             if(at<0 || at>=period) return null;
             result[i]=Tuple.Create(at,x[0]);
         }
         return result.OrderBy(x=>x.Item1).ThenBy(x=>x.Item2).ToArray();
     }
     public void VerifySeam(string wave,System.Threading.CancellationToken token) {
         if(!Measured || !AnchorCapturedFrame.HasValue || !NextAnchorCapturedFrame.HasValue) return;
         long a=AnchorCapturedFrame.Value,b=NextAnchorCapturedFrame.Value;
         using(var pcm=new PcmReader(wave)) {
             if(a<384 || b<=a || b>=pcm.Frames) return;
             long after=Math.Min(320000L,pcm.Frames-b);
             if(after<3200) return;
             var proof=pcm.ProveWindow(a-384,b-384,384+after,token);
             if(proof.SampleExact && proof.NonSilent) {
                 SeamExact=true; SeamBeforeFrames=384; SeamAfterFrames=after;
             }
         }
     }
     public static DmaPhaseEvidence Inspect(DmaSummary s) {
         var r=new DmaPhaseEvidence { Scope="First nonzero new-voice contributions in the native AX mixer. Sustains, effects, canonical intro and game loop command boundary are unverified." };
         if(s==null || s.dma_evidence==null || s.private_capture==null || s.note_contributions==null ||
             s.note_contributions.tracks==null) return r;
         var d=s.dma_evidence; var m=d.markers; var c=s.private_capture; var tracks=s.note_contributions.tracks;
         r.TrackCount=s.tracks;
         if(s.intro_audit==null || s.intro_audit.tracks==null) return r;
         var notes=s.intro_audit.tracks.Where(t=>t.note).Select(t=>t.track).ToArray();
         var byTrack=tracks.ToDictionary(t=>t.track);
         r.NoteTracksCovered=notes.Length>0 && notes.All(n=>byTrack.ContainsKey(n) &&
             byTrack[n].passes!=null && byTrack[n].passes.Length>=3 &&
             byTrack[n].passes[1].voices>0 && byTrack[n].passes[2].voices>0);
         if(m==null || m.Length!=4 || d.dma_minus_ax_frames==null || d.dma_minus_ax_frames.Length!=2) return r;
         r.NativeMappingVerified=c.complete && !c.failed && d.direct>0 && d.contiguous==d.direct-1 &&
             d.missing==0 && d.repeated==0 && d.backward==0 && d.forward==0 && d.unique_content==0 && d.ambiguous==0 &&
             d.dma_minus_ax_frames[0]==d.dma_minus_ax_frames[1] && m.All(x=>x.mapped);
         long period=m[2].ax_frame-m[1].ax_frame;
         r.NativePeriodsEqual=period>0 && m[3].ax_frame-m[2].ax_frame==period;
         if(!r.NativeMappingVerified || !r.NativePeriodsEqual) return r;
         long? first=null;
         foreach(var t in tracks) {
             if(t.passes==null || t.passes.Length<3) continue;
             var a=Events(t.passes[1],m[1].ax_frame,period); var b=Events(t.passes[2],m[2].ax_frame,period);
             if(a==null || b==null) continue;
             ++r.CoveredTracks;
             if(!a.SequenceEqual(b)) continue;
             ++r.MatchingTracks; r.NewVoiceEvents+=a.Length;
             if(a.Length>0 && (!first.HasValue || a[0].Item1<first.Value)) first=a[0].Item1;
         }
         r.TraceCoverageComplete=tracks.Length==r.TrackCount && r.CoveredTracks==r.TrackCount;
         if(!r.NoteTracksCovered || !r.TraceCoverageComplete || r.MatchingTracks!=r.TrackCount || !first.HasValue) return r;
         long start=m[1].ax_frame+first.Value-c.first_ax_frame;
         long end=m[2].ax_frame+first.Value-c.first_ax_frame;
         if(start<0 || end<=start || end>=c.frames) return r;
         r.Measured=true; r.AnchorOffsetFrames=first; r.AnchorCapturedFrame=start; r.NextAnchorCapturedFrame=end;
         return r;
     }
 }
 }
