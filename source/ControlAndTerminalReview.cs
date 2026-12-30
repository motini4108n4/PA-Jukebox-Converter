// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace AdventureReview {
internal static class EvidenceReviewIO {
    internal static readonly JavaScriptSerializer Json=new JavaScriptSerializer { MaxJsonLength=1000000 };
    internal static void Require(bool ok,string message) { if(!ok) throw new InvalidDataException(message); }
    internal static Dictionary<string,object> Read(string path) {
        Require(new FileInfo(path).Length<=1000000,"Diagnostic file is too large.");
        var row=Json.DeserializeObject(File.ReadAllText(path,Encoding.UTF8)) as Dictionary<string,object>;
        Require(row!=null,"Invalid diagnostic object."); return row;
    }
    internal static long N(Dictionary<string,object> row,string key) {
        Require(row.ContainsKey(key) && row[key]!=null,"Missing count: "+key);
        long n=Convert.ToInt64(row[key]); Require(n>=0,"Negative count."); return n;
    }
    internal static bool B(Dictionary<string,object> row,string key) {
        Require(row.ContainsKey(key) && row[key] is bool,"Missing flag: "+key); return (bool)row[key];
    }
    internal static string Hash(string path) {
        using(var sha=SHA256.Create()) using(var f=File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(f)).Replace("-","").ToLowerInvariant();
    }
    internal static Dictionary<string,object> Bus(string path) {
        return (Dictionary<string,object>)Json.DeserializeObject(Json.Serialize(BusAccountingReview.Analyze(path)));
    }
    internal static void Write(object report,string output,params string[] inputs) {
        string dest=Path.GetFullPath(output);
        foreach(string input in inputs) {
            string root=Path.GetFullPath(input).TrimEnd('\\','/');
            Require(!String.Equals(root,dest,StringComparison.OrdinalIgnoreCase) &&
                !dest.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),
                "Output must be outside the evidence directories.");
        }
        using(var f=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(var w=new StreamWriter(f,new UTF8Encoding(false))) w.Write(Json.Serialize(report));
    }
    internal static long Owned(string path) {
        var data=Read(Path.Combine(path,"summary.json")); var rows=data["accounting"] as IList;
        Require(rows!=null && rows.Count==5,"Invalid accounting rows."); long total=0;
        foreach(object row in rows) checked { total+=N((Dictionary<string,object>)row,"owned_nonzero"); }
        return total;
    }
}
public static class BusControlReview {
    public static void Write(string positive,string muted,string output) {
        var p=EvidenceReviewIO.Bus(positive); var m=EvidenceReviewIO.Bus(muted);
        var pr=EvidenceReviewIO.Read(Path.Combine(positive,"run.json"));
        var mr=EvidenceReviewIO.Read(Path.Combine(muted,"run.json"));
        long selector=EvidenceReviewIO.N(p,"Selector");
        EvidenceReviewIO.Require(selector==EvidenceReviewIO.N(m,"Selector") &&
            (!pr.ContainsKey("selected_muted") || !EvidenceReviewIO.B(pr,"selected_muted")) &&
            EvidenceReviewIO.B(mr,"selected_muted"),"Matching positive and muted runs are required.");
        long pa=EvidenceReviewIO.N(p,"AuxiliaryNonzero"), ma=EvidenceReviewIO.N(m,"AuxiliaryNonzero");
        long mo=EvidenceReviewIO.Owned(muted);
        bool ledgers=EvidenceReviewIO.B(p,"LedgerExplained") && EvidenceReviewIO.B(m,"LedgerExplained");
        bool dependent=ledgers && pa>0 && ma==0 && mo==0;
        var report=new { Schema="adventure-bus-control-review-v1", Selector=selector,
            PositiveSummarySha256=p["SummarySha256"], MutedSummarySha256=m["SummarySha256"],
            PositiveRunSha256=p["RunSha256"], MutedRunSha256=m["RunSha256"],
            PositiveAuxiliaryNonzero=pa, MutedAuxiliaryNonzero=ma, MutedOwnedNonzero=mo,
            LedgersExplained=ledgers, ObservedDependenceOnSelectedVoices=dependent,
            CanonicalIntroVerified=false, FullIsolationVerified=false, SceneVerified=false, SampleExactLoopVerified=false,
            Scope="A muted control tests dependence on selected voices. It cannot establish the identity of every auxiliary input or exclude all effects." };
        EvidenceReviewIO.Write(report,output,positive,muted);
    }
}
public static class TerminalAccountingReview {
    public static void Write(string directory,string output) {
        var bus=EvidenceReviewIO.Bus(directory);
        var run=EvidenceReviewIO.Read(Path.Combine(directory,"run.json"));
        var data=EvidenceReviewIO.Read(Path.Combine(directory,"summary.json"));
        EvidenceReviewIO.Require(!EvidenceReviewIO.B(run,"selected_muted"),"A positive terminal run is required.");
        var one=data["oneshot"] as Dictionary<string,object>; EvidenceReviewIO.Require(one!=null,"Missing terminal data.");
        long tracks=EvidenceReviewIO.N(one,"tracks"), ends=EvidenceReviewIO.N(one,"terminals"),
            loops=EvidenceReviewIO.N(one,"loop_events"), samples=EvidenceReviewIO.N(one,"tail_samples"),
            nonzero=EvidenceReviewIO.N(one,"tail_nonzero");
        var frames=one["terminal_frames"] as IList;
        EvidenceReviewIO.Require(tracks>0 && tracks<=32 && ends==tracks && frames!=null && frames.Count==tracks,
            "All tracks must have a terminal observation.");
        var positions=new List<long>();
        foreach(object raw in frames) { long at=Convert.ToInt64(raw); EvidenceReviewIO.Require(at>=0,"Invalid terminal frame."); positions.Add(at); }
        bool terminal=loops==0 && samples==128000 && nonzero==0;
        var report=new { Schema="adventure-terminal-accounting-review-v1", Selector=bus["Selector"],
            SummarySha256=bus["SummarySha256"], RunSha256=bus["RunSha256"], Tracks=tracks,
            Terminals=ends, LoopEvents=loops, TailChannelSamples=samples, TailNonzero=nonzero,
            TerminalFrames=positions, ObservedTerminalAndSilentTail=terminal,
            LedgerExplained=bus["LedgerExplained"], NoObservedForeignContribution=bus["NoObservedForeignContribution"],
            CanonicalIntroVerified=false, FullIsolationVerified=false, SceneVerified=false, SampleExactLoopVerified=false,
            Scope="Native terminal events and a measured two-second silent tail under forced selection. Scene and canonical intro remain unverified." };
        EvidenceReviewIO.Write(report,output,directory);
    }
}
}
