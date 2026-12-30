// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace AdventureReview {
public static class VoiceAnchorReview {
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer { MaxJsonLength=1000000 };
    static void Require(bool ok,string message) { if(!ok) throw new InvalidDataException(message); }
    static Dictionary<string,object> Row(object value) {
        var row=value as Dictionary<string,object>; Require(row!=null,"Invalid diagnostic row."); return row;
    }
    static Dictionary<string,object> Read(string path) {
        Require(new FileInfo(path).Length<=1000000,"Diagnostic file is too large.");
        return Row(Json.DeserializeObject(File.ReadAllText(path,Encoding.UTF8)));
    }
    static long N(Dictionary<string,object> row,string key) {
        Require(row.ContainsKey(key),"Missing field: "+key); long value=Convert.ToInt64(row[key]);
        Require(value>=0,"Negative diagnostic value."); return value;
    }
    static string Hash(string path) {
        using(var sha=SHA256.Create()) using(var f=File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(f)).Replace("-","").ToLowerInvariant();
    }
    static Dictionary<string,int> StringKeys(Dictionary<long,int> values) {
        var result=new Dictionary<string,int>();
        foreach(var pair in values) result.Add(pair.Key.ToString(CultureInfo.InvariantCulture),pair.Value);
        return result;
    }
    public static void Write(string directory,string output) {
        string root=Path.GetFullPath(directory).TrimEnd('\\','/'), dest=Path.GetFullPath(output);
        Require(!String.Equals(root,dest,StringComparison.OrdinalIgnoreCase) &&
            !dest.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),
            "Output must be outside the evidence directory.");
        string runPath=Path.Combine(root,"run.json"), summaryPath=Path.Combine(root,"summary.json");
        var run=Read(runPath); var data=Read(summaryPath);
        Require(N(run,"exit_code")==0 && (bool)run["summary_valid"] && !(bool)run["audio_written"],
            "A completed metadata-only diagnostic is required.");
        long selector=N(run,"selector"); Require(selector>=1 && selector<=32,"Invalid selector.");
        var tracks=data["tracks"] as IList; Require(tracks!=null && tracks.Count>0 && tracks.Count<=32,"Invalid tracks.");
        var ids=new HashSet<long>(); var periods=new Dictionary<long,int>(); var offsets=new Dictionary<long,int>();
        var results=new List<object>(); int found=0, intervals=0, sameCursor=0;
        foreach(object raw in tracks) {
            var row=Row(raw); long track=N(row,"track"); Require(track<32 && ids.Add(track),"Invalid track.");
            var markers=row["markers"] as IList; Require(markers!=null && markers.Count<=4,"Invalid markers.");
            var observed=new List<long?>(); var returns=new List<object>(); long lastMarker=-1, lastVoice=-1, lastCursor=-1;
            for(int i=0;i<markers.Count;i++) {
                var m=Row(markers[i]); long marker=N(m,"marker_frame"), tick=N(m,"marker_ticks");
                Require(marker>lastMarker,"Markers must advance."); lastMarker=marker;
                bool present=(bool)m["found"];
                if(!present) { observed.Add(null); lastVoice=lastCursor=-1; continue; }
                long voice=N(m,"voice_frame"), cursor=N(m,"cursor");
                Require(voice>=marker && N(m,"note_ticks")>=tick,"Voice precedes marker.");
                long offset=voice-marker; observed.Add(offset); ++found;
                if(!offsets.ContainsKey(offset)) offsets[offset]=0; offsets[offset]++;
                // Exclude the initial marker from return-to-return intervals.
                if(i>=2 && lastVoice>=0) {
                    Require(voice>lastVoice,"Voice positions must advance.");
                    long period=voice-lastVoice; bool same=cursor==lastCursor;
                    if(!periods.ContainsKey(period)) periods[period]=0; periods[period]++;
                    ++intervals; if(same) ++sameCursor;
                    returns.Add(new { Frames=period, SameCursor=same });
                }
                lastVoice=voice; lastCursor=cursor;
            }
            results.Add(new { Track=track, ObservedOffsets=observed, ReturnIntervals=returns });
        }
        var report=new { Schema="adventure-voice-anchor-review-v1", Selector=selector,
            RunSha256=Hash(runPath), SummarySha256=Hash(summaryPath), TrackCount=tracks.Count,
            ObservedAnchors=found, ReturnIntervals=intervals, SameCursorIntervals=sameCursor,
            OffsetHistogram=StringKeys(offsets), VoiceIntervalHistogram=StringKeys(periods), Tracks=results,
            CanonicalIntroVerified=false, FullIsolationVerified=false, SceneVerified=false, SampleExactLoopVerified=false,
            Scope="First observed nonzero owned-voice contribution. Silence, overlap and voice assignment can shift this anchor." };
        using(var f=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(var w=new StreamWriter(f,new UTF8Encoding(false))) w.Write(Json.Serialize(report));
    }
}
}
