// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace AdventureReview {
public static class BoundaryContinuityReview {
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer { MaxJsonLength=1000000 };
    static void Require(bool ok,string message) { if(!ok) throw new InvalidDataException(message); }
    static Dictionary<string,object> Read(string path) {
        Require(new FileInfo(path).Length<=1000000,"Diagnostic file is too large.");
        return Json.Deserialize<Dictionary<string,object>>(File.ReadAllText(path,Encoding.UTF8));
    }
    static long N(Dictionary<string,object> row,string key) {
        Require(row.ContainsKey(key),"Missing field: "+key);
        long n=Convert.ToInt64(row[key]); Require(n>=0,"Negative count or position."); return n;
    }
    static Dictionary<string,object> Row(object value) {
        var row=value as Dictionary<string,object>; Require(row!=null,"Invalid diagnostic row."); return row;
    }
    static long Peak(Dictionary<string,object> row,string key) {
        long n=N(row,key); Require(n<=65535,"Invalid PCM difference."); return n;
    }
    static string Hash(string path) {
        using(var sha=SHA256.Create()) using(var f=File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(f)).Replace("-","").ToLowerInvariant();
    }
    public static void Write(string directory,string output) {
        string root=Path.GetFullPath(directory).TrimEnd('\\','/'), dest=Path.GetFullPath(output);
        Require(!String.Equals(root,dest,StringComparison.OrdinalIgnoreCase) &&
            !dest.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),
            "Output must be outside the evidence directory.");
        string runPath=Path.Combine(root,"run.json"), summaryPath=Path.Combine(root,"summary.json");
        var run=Read(runPath); var data=Read(summaryPath);
        Require(N(run,"exit_code")==0 && (bool)run["summary_valid"] && !(bool)run["audio_written"] &&
            !(bool)data["invalid"],"A completed metadata-only diagnostic is required.");
        long selector=N(run,"selector"), track=N(data,"track");
        Require(selector>=1 && selector<=32 && track<32,"Invalid selector or track.");
        var windows=data["windows"] as IList; var visits=data["visits"] as IList; var joins=data["cross_joins"] as IList;
        Require(windows!=null && windows.Count==4 && visits!=null && visits.Count==3 &&
            joins!=null && joins.Count==2,"Incomplete boundary diagnostic.");
        var frames=new long[4]; var jumps=new long[4]; var joinsOut=new List<object>();
        for(int i=0;i<4;i++) {
            var w=Row(windows[i]); frames[i]=N(w,"frame"); jumps[i]=Peak(w,"boundary_jump_peak");
            Peak(w,"neighbor_derivative_peak");
            Require(N(w,"neighbor_channels_at_least_jump")<=1020,"Invalid neighbor count.");
            if(i>0) Require(frames[i]>frames[i-1] && frames[i]==Convert.ToInt64(visits[i-1]),"Inconsistent markers.");
        }
        for(int i=0;i<2;i++) {
            var j=Row(joins[i]);
            Require(N(j,"start_return")==1 && N(j,"end_return")==i+2 &&
                N(j,"neighbor_channels_at_least_join")<=2044,"Invalid join.");
            joinsOut.Add(new { EndReturn=i+2, JoinPeak=Peak(j,"join_peak"),
                PrecedingSlopePeak=Peak(j,"preceding_slope_peak"), FollowingSlopePeak=Peak(j,"following_slope_peak"),
                NeighborChannelsAtLeastJoin=N(j,"neighbor_channels_at_least_join") });
        }
        var report=new { Schema="adventure-boundary-continuity-v1", Selector=selector, Track=track,
            RunSha256=Hash(runPath), SummarySha256=Hash(summaryPath), ObservedAxFrames=frames,
            NaturalBoundaryJumpPeaks=jumps, CandidateBlockStartFrame=frames[1], CandidateBlockEndFrame=frames[2],
            CandidateBlockPeriodFrames=frames[2]-frames[1], CrossJoins=joinsOut,
            CanonicalIntroVerified=false, FullIsolationVerified=false, SceneVerified=false, SampleExactLoopVerified=false,
            Scope="Actual post-clamp samples at AX-block candidates. Frame origin is native output since process start. Join amplitude alone cannot establish the original loop boundary." };
        using(var f=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(var w=new StreamWriter(f,new UTF8Encoding(false))) w.Write(Json.Serialize(report));
    }
}
}
