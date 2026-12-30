// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace AdventureReview {
public static class TrackLoopReview {
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer { MaxJsonLength=1000000 };
    static void Require(bool ok,string message) { if(!ok) throw new InvalidDataException(message); }
    static Dictionary<string,object> Read(string path) {
        Require(new FileInfo(path).Length<=1000000,"Diagnostic file is too large.");
        return Json.Deserialize<Dictionary<string,object>>(File.ReadAllText(path,Encoding.UTF8));
    }
    static long N(Dictionary<string,object> row,string key) {
        Require(row.ContainsKey(key),"Missing field: "+key); return Convert.ToInt64(row[key]);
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
        Require(N(run,"exit_code")==0 && (bool)run["summary_valid"] && !(bool)run["audio_written"],
            "A completed metadata-only diagnostic is required.");
        long selector=N(run,"selector"), track=N(data,"track");
        Require(selector>=1 && selector<=32 && track>=0 && track<32,"Invalid selector or track.");
        Require(!(bool)data["overflow"] && N(data,"visits_count")==3,"Incomplete track comparison.");
        var visits=data["visits"] as IList;
        Require(visits!=null && visits.Count==3,"Three returns are required.");
        long a=Convert.ToInt64(visits[0]), b=Convert.ToInt64(visits[1]), c=Convert.ToInt64(visits[2]);
        long first=N(data,"reference_frames"), second=N(data,"comparison_frames");
        Require(a>=0 && b>a && c>b && b-a==first && c-b==second && first<=8000000 && second<=8000000,
            "Inconsistent observed frame positions.");
        var range=data["shift_range"] as IList;
        Require(range!=null && range.Count==2 && Convert.ToInt64(range[0])==-192 && Convert.ToInt64(range[1])==192 &&
            N(data,"sample_windows")==64 && N(data,"window_frames")==128,"Unsupported sample search.");
        long zeroSamples=N(data,"zero_difference_sample_shifts");
        Require(zeroSamples>=0 && zeroSamples<=385,"Invalid sampled shift count.");
        var full=data["full"] as IList; Require(full!=null && full.Count>=1 && full.Count<=4,"Invalid full comparisons.");
        var seen=new HashSet<long>(); long bestDifference=long.MaxValue, bestShift=0, zeroDifference=-1;
        foreach(object item in full) {
            var row=item as Dictionary<string,object>; Require(row!=null,"Invalid comparison.");
            long shift=N(row,"shift"), compared=N(row,"compared"), different=N(row,"different"), nonzero=N(row,"nonzero");
            Require(shift>=-192 && shift<=192 && seen.Add(shift) && compared>0 && different>=0 &&
                different<=compared && nonzero>=0 && nonzero<=compared,"Invalid comparison counts.");
            if(shift==0) zeroDifference=different;
            if(different<bestDifference) { bestDifference=different; bestShift=shift; }
        }
        Require(zeroDifference>=0,"Zero-offset comparison is missing.");
        var report=new { Schema="adventure-track-loop-review-v1", Selector=selector, Track=track,
            RunSha256=Hash(runPath), SummarySha256=Hash(summaryPath), ReferenceFrames=first,
            ComparisonFrames=second, SampledShiftRange=new[]{-192,192}, ZeroDifferenceSampleShifts=zeroSamples,
            ZeroShiftDifferences=zeroDifference, BestFullShift=bestShift, BestFullDifferences=bestDifference,
            NoExactShiftInSampledRange=zeroSamples==0, CanonicalIntroVerified=false, FullIsolationVerified=false,
            SceneVerified=false, SampleExactLoopVerified=false,
            Scope="Forced selector, one track, pre-transform contributions aligned to AX blocks. Sampled offsets and full selected comparisons do not prove a canonical loop." };
        using(var f=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(var w=new StreamWriter(f,new UTF8Encoding(false))) w.Write(Json.Serialize(report));
    }
}
}
