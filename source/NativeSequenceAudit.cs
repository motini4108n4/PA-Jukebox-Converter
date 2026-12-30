// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace AdventureReview {
// Read-only analysis of the native traces already bound to a reviewed capture.
public static class NativeSequenceAudit {
    sealed class Mark { public long Tick; public bool Return; }
    sealed class Note {
        public long Tick, Frame, MixedFrame, NoteFrame, AppliedFrame=-1;
        public int Track; public string Cursor, Id, Voice, Pb;
    }
    sealed class Visit {
        public long[] Frames { get; set; }
        public long PeriodDriftFrames { get; set; }
        public int MatchedTracks { get; set; }
        public int[] MismatchedTracks { get; set; }
        public long MaxNoteShiftFrames { get; set; }
        public long MaxTickError { get; set; }
        public bool SequenceRepeatObserved { get; set; }
        public List<object> TrackAnchors { get; set; }
        public int MixedNotes { get; set; }
        public int ExactMixedNotes { get; set; }
        public int ExactMixedTracks { get; set; }
        public int[] MixedMismatchedTracks { get; set; }
        public long MaxMixedShiftFrames { get; set; }
        public bool AllMixedOffsetsExact { get; set; }
        public int AppliedPairs { get; set; }
        public int MissingAppliedPairs { get; set; }
        public int ApplicationShiftNotes { get; set; }
        public int PostApplicationShiftNotes { get; set; }
        public int BothShiftNotes { get; set; }
        public int SourceFrameShiftNotes { get; set; }
        public int QueueShiftNotes { get; set; }
        public long MaxApplicationShiftFrames { get; set; }
        public long MaxPostApplicationShiftFrames { get; set; }
        public long MaxSourceFrameShiftFrames { get; set; }
        public long MaxQueueShiftFrames { get; set; }
    }
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    static long N(string s) { return Int64.Parse(s,Inv); }
    static string Key(long frame,int track) { return frame.ToString(Inv)+":"+track.ToString(Inv); }
    static IEnumerable<string[]> Rows(string path,int columns) {
        using(var r=new StreamReader(path,Encoding.UTF8,true)) {
            r.ReadLine(); string line;
            while((line=r.ReadLine())!=null) {
                string[] fields=line.Split(',');
                if(fields.Length!=columns) throw new InvalidDataException("Invalid native trace row: "+Path.GetFileName(path));
                yield return fields;
            }
        }
    }
    static object Analyze(NativeLoopProof p) {
        string root=p.PositiveDirectory;
        var marks=new SortedDictionary<long,Dictionary<int,Mark>>();
        foreach(var r in Rows(Path.Combine(root,"boundary-state.csv"),15)) {
            if(r[0]!="mark" && r[0]!="return") continue;
            long f=N(r[1]); int t=checked((int)N(r[3]));
            if(!marks.ContainsKey(f)) marks.Add(f,new Dictionary<int,Mark>());
            marks[f].Add(t,new Mark { Tick=N(r[14]),Return=r[0]=="return" });
        }
        int tracks=marks.Values.Select(x=>x.Count).DefaultIfEmpty(0).Max();
        if(tracks<1 || tracks>32) throw new InvalidDataException("Invalid native track count.");
        var frames=marks.Where(k=>k.Value.Count==tracks && Enumerable.Range(0,tracks).All(k.Value.ContainsKey)).Select(k=>k.Key).ToArray();
        var ends=new Dictionary<string,long>(); var returns=new Dictionary<string,long>();
        foreach(var r in Rows(Path.Combine(root,"owned.wav.clock.csv"),5))
            if(r[0]=="loop_end") ends[Key(N(r[2]),checked((int)N(r[3])))]=N(r[1]);
        foreach(var r in Rows(Path.Combine(root,"owned.wav.events.csv"),9))
            if(r[0]=="sequence_return") returns[Key(N(r[2]),checked((int)N(r[4])))]=N(r[1]);
        var nativeOk=new HashSet<long>(frames.Where(f=>marks[f].All(k=> {
            if(!k.Value.Return) return true;
            string key=Key(f,k.Key); long end,ret;
            return ends.TryGetValue(key,out end) && returns.TryGetValue(key,out ret) && ret>=end && ret-end<10000;
        })));
        var mix=new Dictionary<string,long>(); var mixedByTrack=new Dictionary<int,List<Note>>();
        var mixedById=new Dictionary<string,Note>();
        foreach(var r in Rows(Path.Combine(root,"owned.wav.notes.csv"),10)) {
            if(r[0]!="mix") continue;
            mix[r[1]]=N(r[9]); int t=checked((int)N(r[2]));
            if(!mixedByTrack.ContainsKey(t)) mixedByTrack.Add(t,new List<Note>());
            var note=new Note { Tick=N(r[5]),NoteFrame=N(r[6]),MixedFrame=N(r[9]),Track=t,
                Cursor=r[4],Id=r[1],Voice=r[7],Pb=r[8] };
            mixedByTrack[t].Add(note); mixedById.Add(r[1],note);
        }
        foreach(var ns in mixedByTrack.Values) ns.Sort((a,b)=> {
            int c=a.Tick.CompareTo(b.Tick); if(c!=0) return c;
            c=a.MixedFrame.CompareTo(b.MixedFrame); return c!=0?c:StringComparer.Ordinal.Compare(a.Cursor,b.Cursor);
        });
        var selected=new Dictionary<string,Note>();
        foreach(var r in Rows(Path.Combine(root,"owned.wav.apply.csv"),10)) {
            long block=N(r[7]), at=block+N(r[8]), mixed; Note old;
            Note actual;
            // Match the observed voice and PB as well as the note identity. Only an
            // application in the actual output block can anchor a measured onset.
            if(mixedById.TryGetValue(r[0],out actual) && r[9]=="1" &&
               actual.Track==N(r[1]) && actual.Cursor==r[2] && actual.Tick==N(r[3]) &&
               actual.NoteFrame==N(r[4]) && actual.Voice==r[5] && actual.Pb==r[6] &&
               at>=block && at<block+96 && at<=actual.MixedFrame && block/96==actual.MixedFrame/96 &&
               (actual.AppliedFrame<0 || at<actual.AppliedFrame)) actual.AppliedFrame=at;
            if(!mix.TryGetValue(r[0],out mixed) || at>mixed || at>=block+96) continue;
            if(!selected.TryGetValue(r[0],out old) || at<old.Frame)
                selected[r[0]]=new Note { Tick=N(r[3]),Frame=at,MixedFrame=mixed,Track=checked((int)N(r[1])),Cursor=r[2],Id=r[0] };
        }
        var notes=selected.Values.GroupBy(n=>n.Track).ToDictionary(g=>g.Key,
            g=>g.OrderBy(n=>n.Tick).ThenBy(n=>n.Frame).ThenBy(n=>n.Cursor,StringComparer.Ordinal).ToArray());
        var visits=new List<Visit>(); Visit best=null;
        for(int i=0;i+2<frames.Length;i++) {
            long x=frames[i],y=frames[i+1],z=frames[i+2],drift=(z-y)-(y-x);
            if(!nativeOk.Contains(x) || !nativeOk.Contains(y) || !nativeOk.Contains(z) || Math.Abs(drift)>96) continue;
            int matched=0; long maxFrame=0,maxTick=0; var errors=new List<int>(); var anchors=new List<object>();
            for(int t=0;t<tracks;t++) {
                long tx=marks[x][t].Tick,ty=marks[y][t].Tick,tz=marks[z][t].Tick;
                Note[] ns; if(!notes.TryGetValue(t,out ns)) continue;
                var left=ns.Where(n=>tx<=n.Tick && n.Tick<ty).ToArray();
                var right=ns.Where(n=>ty<=n.Tick && n.Tick<tz).ToArray();
                if(left.Length==0 && right.Length==0) continue;
                if(!left.Select(n=>n.Cursor).SequenceEqual(right.Select(n=>n.Cursor))) { errors.Add(t); continue; }
                long fe=0,te=0;
                for(int j=0;j<left.Length;j++) {
                    fe=Math.Max(fe,Math.Abs((right[j].Frame-y)-(left[j].Frame-x)));
                    te=Math.Max(te,Math.Abs((right[j].Tick-ty)-(left[j].Tick-tx)));
                }
                maxFrame=Math.Max(maxFrame,fe); maxTick=Math.Max(maxTick,te);
                if(fe>96 || te>2209781) { errors.Add(t); continue; }
                matched++;
                if(left.Length>0) anchors.Add(new { Track=t, FirstCursor=left[0].Cursor,
                    FirstNoteId=left[0].Id, NextNoteId=right[0].Id,
                    FirstAppliedFrame=left[0].Frame, NextAppliedFrame=right[0].Frame,
                    FirstMixedFrame=left[0].MixedFrame, NextMixedFrame=right[0].MixedFrame,
                    FirstMixedOffsetFromMarker=left[0].MixedFrame-x, NextMixedOffsetFromMarker=right[0].MixedFrame-y,
                    FirstOffsetFromMarker=left[0].Frame-x, NextOffsetFromMarker=right[0].Frame-y });
            }
            int mixedCount=0,mixedExact=0,mixedTracks=0,appliedPairs=0,missingApplied=0;
            int applicationShifts=0,postShifts=0,bothShifts=0,sourceShifts=0,queueShifts=0;
            long mixedMax=0,applicationMax=0,postMax=0,sourceMax=0,queueMax=0; var mixedErrors=new List<int>();
            for(int t=0;t<tracks;t++) {
                List<Note> ns; if(!mixedByTrack.TryGetValue(t,out ns)) continue;
                long tx=marks[x][t].Tick,ty=marks[y][t].Tick,tz=marks[z][t].Tick;
                var l=ns.Where(n=>tx<=n.Tick && n.Tick<ty).ToArray();
                var r=ns.Where(n=>ty<=n.Tick && n.Tick<tz).ToArray();
                if(l.Length==0 && r.Length==0) continue;
                if(!l.Select(n=>n.Cursor).SequenceEqual(r.Select(n=>n.Cursor))) { mixedErrors.Add(t); continue; }
                bool exact=true;
                for(int j=0;j<l.Length;j++) {
                    long shift=Math.Abs((r[j].MixedFrame-y)-(l[j].MixedFrame-x));
                    mixedCount++; if(shift==0) mixedExact++; else exact=false;
                    mixedMax=Math.Max(mixedMax,shift);
                    if(l[j].AppliedFrame<0 || r[j].AppliedFrame<0) { missingApplied++; continue; }
                    long da=(r[j].AppliedFrame-y)-(l[j].AppliedFrame-x);
                    long dd=(r[j].MixedFrame-r[j].AppliedFrame)-(l[j].MixedFrame-l[j].AppliedFrame);
                    long ds=(r[j].NoteFrame-y)-(l[j].NoteFrame-x);
                    long dq=(r[j].AppliedFrame-r[j].NoteFrame)-(l[j].AppliedFrame-l[j].NoteFrame);
                    appliedPairs++;
                    if(da!=0) applicationShifts++;
                    if(dd!=0) postShifts++;
                    if(da!=0 && dd!=0) bothShifts++;
                    if(ds!=0) sourceShifts++;
                    if(dq!=0) queueShifts++;
                    applicationMax=Math.Max(applicationMax,Math.Abs(da));
                    postMax=Math.Max(postMax,Math.Abs(dd));
                    sourceMax=Math.Max(sourceMax,Math.Abs(ds)); queueMax=Math.Max(queueMax,Math.Abs(dq));
                }
                if(exact && l.Length>0) mixedTracks++;
            }
            var visit=new Visit { Frames=new[]{x,y,z},PeriodDriftFrames=drift,MatchedTracks=matched,
                MismatchedTracks=errors.ToArray(),MaxNoteShiftFrames=maxFrame,MaxTickError=maxTick,
                SequenceRepeatObserved=matched>0 && errors.Count==0,TrackAnchors=anchors,
                MixedNotes=mixedCount,ExactMixedNotes=mixedExact,ExactMixedTracks=mixedTracks,
                MixedMismatchedTracks=mixedErrors.ToArray(),MaxMixedShiftFrames=mixedMax,
                AppliedPairs=appliedPairs,MissingAppliedPairs=missingApplied,
                ApplicationShiftNotes=applicationShifts,PostApplicationShiftNotes=postShifts,
                BothShiftNotes=bothShifts,MaxApplicationShiftFrames=applicationMax,
                MaxPostApplicationShiftFrames=postMax,
                SourceFrameShiftNotes=sourceShifts,QueueShiftNotes=queueShifts,
                MaxSourceFrameShiftFrames=sourceMax,MaxQueueShiftFrames=queueMax,
                AllMixedOffsetsExact=mixedCount>0 && mixedCount==mixedExact && mixedErrors.Count==0 };
            visits.Add(visit); if(visit.SequenceRepeatObserved) best=visit;
        }
        var bestMixed=visits.Where(v=>v.SequenceRepeatObserved).OrderBy(v=>!v.AllMixedOffsetsExact)
            .ThenBy(v=>v.MaxMixedShiftFrames).ThenBy(v=>v.MixedNotes-v.ExactMixedNotes)
            .ThenByDescending(v=>v.MixedNotes).FirstOrDefault();
        return new { Selector=p.Selector, p.SequenceKey, Tracks=tracks, CompleteNativeVisits=frames.Length,
            SequenceRepeatObserved=best!=null, BestTriplet=best, Triplets=visits,
            BestMixedTriplet=bestMixed,
            CanonicalAudioIntroVerified=false, SceneVerified=false,
            FullPcmRepeatVerified=p.Schema=="adventure-native-repeat-v1" };
    }
    public static void Run(string index,string output,int? selector,Func<bool> cancelled=null) {
        if(File.Exists(output) || Directory.Exists(output)) throw new IOException("Output already exists.");
        var json=new JavaScriptSerializer { MaxJsonLength=16000000 }; var entries=new List<object>(); int count=0;
        foreach(string dir in Directory.GetDirectories(index,"selector-*").OrderBy(x=>x,StringComparer.Ordinal)) {
            if(cancelled!=null && cancelled()) throw new OperationCanceledException();
            string[] files=Directory.GetFiles(dir,"*review.json");
            if(files.Length!=1) throw new InvalidDataException("Expected one review per selector.");
            var p=json.Deserialize<NativeLoopProof>(File.ReadAllText(files[0],Encoding.UTF8));
            if(selector.HasValue && p.Selector!=selector.Value) continue;
            if(p.Schema=="adventure-native-oneshot-v1") continue;
            // Check all original hashes and the positive/muted-control evidence before reading trace data.
            p=(NativeLoopProof)NativeBoundaryReview.Check(Path.Combine(p.PositiveDirectory,"owned.wav"),files[0],"WPAJ",null,null);
            entries.Add(Analyze(p)); count++;
        }
        if(count==0) throw new InvalidDataException("No native loop reviews found.");
        var result=new { Schema="adventure-native-sequence-audit-v1", Checked=count,
            Scope="Per-track native cursor and applied timing evidence. Not proof of canonical acoustic intro, scene, or full PCM identity.", Entries=entries };
        string serialized=json.Serialize(result);
        if(cancelled!=null && cancelled()) throw new OperationCanceledException();
        using(var f=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(var w=new StreamWriter(f,new UTF8Encoding(false))) w.Write(serialized);
    }
}
}
