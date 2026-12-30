// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace AdventureReview {
public static class BusAccountingReview {
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer { MaxJsonLength=1000000 };
    static void Require(bool ok,string message) { if(!ok) throw new InvalidDataException(message); }
    static Dictionary<string,object> Read(string path) {
        Require(new FileInfo(path).Length<=1000000,"Diagnostic file is too large.");
        return Json.Deserialize<Dictionary<string,object>>(File.ReadAllText(path,Encoding.UTF8));
    }
    static long Number(Dictionary<string,object> row,string key) {
        Require(row.ContainsKey(key),"Missing diagnostic field: "+key);
        long n=Convert.ToInt64(row[key]); Require(n>=0,"Negative diagnostic count."); return n;
    }
    static bool Flag(Dictionary<string,object> row,string key) {
        Require(row.ContainsKey(key) && row[key] is bool,"Missing diagnostic flag: "+key); return (bool)row[key];
    }
    static string Hash(string path) {
        using(var sha=SHA256.Create()) using(var f=File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(f)).Replace("-","").ToLowerInvariant();
    }
    public static object Analyze(string directory) {
        directory=Path.GetFullPath(directory);
        string summary=Path.Combine(directory,"summary.json"), runFile=Path.Combine(directory,"run.json");
        var run=Read(runFile); var data=Read(summary);
        Require(Number(run,"exit_code")==0 && Flag(run,"summary_valid") && !Flag(run,"audio_written"),
            "A completed metadata-only diagnostic run is required.");
        long selector=Number(run,"selector"); Require(selector>=1 && selector<=32,"Invalid selector.");
        long calls=Number(data,"compressor_calls"), discarded=Number(data,"discarded_nonzero_contributions");
        Require(calls>0 && Number(data,"bus_resets")==calls,"Compressor accounting is missing or incomplete.");
        var rows=data["accounting"] as IList; var gaps=data["gap_transitions"] as IList;
        Require(rows!=null && rows.Count==5 && gaps!=null && gaps.Count==49,"Unsupported accounting schema.");
        long samples=0, transformed=0, aux=0, other=0, baseline=0, gap=0, compression=0, residualPeak=0, ledger=0;
        var phases=new HashSet<long>();
        foreach(object item in rows) {
            var row=item as Dictionary<string,object>; Require(row!=null,"Invalid accounting row.");
            long phase=Number(row,"phase"), n=Number(row,"channel_samples");
            Require(phase<5 && phases.Add(phase),"Duplicate or invalid phase.");
            long eq=Number(row,"transformed_equal"), a=Number(row,"aux_nonzero"), o=Number(row,"other_nonzero"),
                b=Number(row,"baseline_nonzero"), g=Number(row,"gap_nonzero"), c=Number(row,"transform_nonzero");
            long le=Number(row,"ledger_equal");
            Require(eq<=n && le<=n && a<=n && o<=n && b<=n && g<=n && c<=n,"Invalid sample counts.");
            checked { samples+=n; transformed+=eq; ledger+=le; aux+=a; other+=o; baseline+=b; gap+=g; compression+=c; }
            residualPeak=Math.Max(residualPeak,Number(row,"residual_peak"));
        }
        long transitions=0; var pairs=new HashSet<long>();
        foreach(object item in gaps) {
            var row=item as Dictionary<string,object>; Require(row!=null,"Invalid transition.");
            long from=Number(row,"from"), to=Number(row,"to");
            Require(from<7 && to<7 && pairs.Add(from*7+to),"Invalid transition kind.");
            checked { transitions+=Number(row,"channel_samples"); }
        }
        Require(samples>0,"No observed samples.");
        return new { Schema="adventure-bus-review-v1", Selector=selector, SummarySha256=Hash(summary), RunSha256=Hash(runFile),
            ChannelSamples=samples, TransformedEqual=transformed, CompressorCalls=calls, CompressorChanged=compression,
            AuxiliaryNonzero=aux, OtherNonzero=other, BaselineNonzero=baseline, GapNonzero=gap,
            GapTransitionSamples=transitions, ResidualPeak=residualPeak, DiscardedNonzero=discarded,
            LedgerExplained=transformed==samples && ledger==samples && residualPeak==0 && gap==0 && transitions==0,
            NoObservedForeignContribution=aux==0 && other==0 && baseline==0 && discarded==0,
            CanonicalIntroVerified=false, FullIsolationVerified=false, SceneVerified=false, SampleExactLoopVerified=false,
            Scope="Diagnostic accounting from a forced selector. Hashes identify the supplied reports; they do not authenticate them or prove a game scene or loop." };
    }
    public static void Write(string directory,string output) {
        string root=Path.GetFullPath(directory).TrimEnd('\\','/'), dest=Path.GetFullPath(output);
        Require(!String.Equals(root,dest,StringComparison.OrdinalIgnoreCase) &&
            !dest.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),"Output must be outside the evidence directory.");
        object report=Analyze(root);
        using(var f=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(var w=new StreamWriter(f,new UTF8Encoding(false))) w.Write(Json.Serialize(report));
    }
}
}
