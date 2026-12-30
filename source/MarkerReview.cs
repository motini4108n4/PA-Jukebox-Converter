// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace AdventureReview {
public static class MarkerReview {
    const decimal TicksPerSecond=729000000m, SampleRate=32000m;
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer { MaxJsonLength=1000000 };
    static void Require(bool ok,string message) { if(!ok) throw new InvalidDataException(message); }
    static Dictionary<string,object> Read(string path) {
        Require(new FileInfo(path).Length<=1000000,"Diagnostic file is too large.");
        return Json.Deserialize<Dictionary<string,object>>(File.ReadAllText(path,Encoding.UTF8));
    }
    static long N(Dictionary<string,object> row,string key) {
        Require(row.ContainsKey(key),"Missing field: "+key); long n=Convert.ToInt64(row[key]);
        Require(n>=0,"Negative timestamp or count."); return n;
    }
    static string Hash(string path) {
        using(var sha=SHA256.Create()) using(var f=File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(f)).Replace("-","").ToLowerInvariant();
    }
    static decimal Frames(long delta) { return delta*SampleRate/TicksPerSecond; }
    static long Nearest(decimal value) { return (long)Decimal.Round(value,0,MidpointRounding.AwayFromZero); }
    static Dictionary<string,object> Row(object item) {
        var row=item as Dictionary<string,object>; Require(row!=null,"Invalid marker row."); return row;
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
        var ids=new HashSet<long>(); var periods=new HashSet<long>(); var firstPeriods=new HashSet<long>();
        var markBlocks=new HashSet<long>(); var returnBlocks=new HashSet<long>();
        int complete=0, intervals=0; decimal maxError=0;
        foreach(object item in tracks) {
            var row=Row(item); long track=N(row,"track"); Require(track<32 && ids.Add(track),"Invalid track.");
            var series=row["series"] as IList; Require(series!=null && series.Count==3,"Invalid marker series.");
            IList marks=null, returns=null; var kinds=new HashSet<long>();
            foreach(object raw in series) {
                var s=Row(raw); long kind=N(s,"kind"), count=N(s,"count"); var entries=s["first"] as IList;
                Require(kind<3 && kinds.Add(kind) && entries!=null && entries.Count==Math.Min(4L,count),"Invalid series.");
                if(kind==0) marks=entries;
                if(kind==1) returns=entries;
            }
            if(marks.Count<1 || returns.Count<2) continue;
            ++complete;
            var mark=Row(marks[0]); var first=Row(returns[0]);
            long markTick=N(mark,"ticks"), firstTick=N(first,"ticks");
            Require(firstTick>markTick,"Invalid first return.");
            markBlocks.Add(N(mark,"frame")); returnBlocks.Add(N(first,"frame"));
            firstPeriods.Add(Nearest(Frames(firstTick-markTick)));
            for(int i=1;i<returns.Count;i++) {
                long before=N(Row(returns[i-1]),"ticks"), after=N(Row(returns[i]),"ticks");
                Require(after>before,"Invalid return interval.");
                decimal frames=Frames(after-before); long nearest=Nearest(frames);
                periods.Add(nearest); maxError=Math.Max(maxError,Math.Abs(frames-nearest)); ++intervals;
            }
        }
        bool common=complete==tracks.Count && periods.Count==1 && intervals>=tracks.Count;
        long? candidate=null, firstCandidate=null;
        if(common) foreach(long value in periods) candidate=value;
        if(complete==tracks.Count && firstPeriods.Count==1) foreach(long value in firstPeriods) firstCandidate=value;
        var report=new { Schema="adventure-marker-review-v1", Selector=selector, TrackCount=tracks.Count,
            TracksWithReturns=complete, ReturnIntervals=intervals, RunSha256=Hash(runPath), SummarySha256=Hash(summaryPath),
            NominalSampleRate=32000, GuestTicksPerSecond=729000000, CandidatePeriodFrames=candidate,
            CandidateFirstMarkToReturnFrames=firstCandidate, MaximumPeriodRoundingErrorFrames=maxError,
            DistinctFirstMarkAxBlocks=markBlocks.Count, DistinctFirstReturnAxBlocks=returnBlocks.Count,
            CanonicalIntroVerified=false, FullIsolationVerified=false, SceneVerified=false, SampleExactLoopVerified=false,
            Scope="Guest callback intervals rounded at the nominal sample rate. AX block positions are not sample-accurate acoustic boundaries." };
        using(var f=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(var w=new StreamWriter(f,new UTF8Encoding(false))) w.Write(Json.Serialize(report));
    }
}
}
