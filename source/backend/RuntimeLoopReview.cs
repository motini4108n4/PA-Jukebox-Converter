using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

namespace AdventureExport {
// An explicit review can authorize a non-identical PCM loop only when the
// original runtime logs, WAV, and supported executable are bound by hashes.
// Frame mapping and isolation remain the reviewer's assertions.
public class RuntimeLoopReview {
    public string Schema { get; set; }
    public string Edition { get; set; }
    public string WaveSha256 { get; set; }
    public string DolFile { get; set; }
    public string CursorLog { get; set; }
    public string CursorSha256 { get; set; }
    public string PlaybackLog { get; set; }
    public string PlaybackSha256 { get; set; }
    public int TableIndex { get; set; }
    public int Track { get; set; }
    public int SampleRate { get; set; }
    public long StartFrame { get; set; }
    public long EndFrame { get; set; }
    public bool ReviewerConfirmed { get; set; }
    public string FrameMappingEvidence { get; set; }
    public string IsolationEvidence { get; set; }
    public string BoundaryEvidence { get; set; }
}
public static class RuntimeLoopReviews {
    const string DolHash="598955719D86612222E4003E9F6999986F401423C2A86500B4BE53663D2CB500";
    static string Hash(string file) {
        using(SHA256 sha=SHA256.Create()) using(FileStream f=File.OpenRead(file))
            return BitConverter.ToString(sha.ComputeHash(f)).Replace("-","");
    }
    static string Resolve(string dir,string name) {
        if(String.IsNullOrWhiteSpace(name)) throw new InvalidDataException("Review file path is missing.");
        return Path.GetFullPath(Path.Combine(dir,name));
    }
    static void CheckHash(string file,string expected) {
        if(String.IsNullOrWhiteSpace(expected) || !String.Equals(Hash(file),expected,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Review input hash mismatch: "+Path.GetFileName(file));
    }
    public static object Check(string wave,string reviewFile,string edition,long? start=null,long? end=null) {
        if(!String.Equals(Path.GetExtension(wave),".wav",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Runtime review requires the original PCM WAV.");
        string dir=Path.GetDirectoryName(Path.GetFullPath(reviewFile));
        string reviewText=File.ReadAllText(reviewFile);
        var header=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(reviewText);
        if(header!=null && header.ContainsKey("Schema") && ((string)header["Schema"]=="adventure-native-boundary-v2" ||
            (string)header["Schema"]=="adventure-native-anchor-v1" || (string)header["Schema"]=="adventure-native-marker-v1" ||
            (string)header["Schema"]=="adventure-native-repeat-v1" || (string)header["Schema"]=="adventure-native-aligned-v1" ||
            (string)header["Schema"]=="adventure-native-event-grid-v1" || (string)header["Schema"]=="adventure-native-rendered-onset-v1" ||
            (string)header["Schema"]=="adventure-native-local-seam-v1"))
            return AdventureReview.NativeBoundaryReview.Check(wave,reviewFile,edition,start,end);
        RuntimeLoopReview r=new JavaScriptSerializer().Deserialize<RuntimeLoopReview>(reviewText);
        if(r==null || r.Schema!="adventure-runtime-loop-review-v1" || r.Edition!="WPAJ" || edition!=r.Edition ||
           !r.ReviewerConfirmed || String.IsNullOrWhiteSpace(r.FrameMappingEvidence) ||
           String.IsNullOrWhiteSpace(r.IsolationEvidence) || String.IsNullOrWhiteSpace(r.BoundaryEvidence))
            throw new InvalidDataException("Runtime loop review requires confirmed frame mapping, isolation and boundary evidence for WPAJ.");
        if(r.TableIndex!=25 || r.Track<0 || r.Track>11 ||
           (start.HasValue && start.Value!=r.StartFrame) || (end.HasValue && end.Value!=r.EndFrame))
            throw new InvalidDataException("Review selection or frame markers differ.");
        CheckHash(wave,r.WaveSha256);
        CheckHash(Resolve(dir,r.DolFile),DolHash);
        string cursor=Resolve(dir,r.CursorLog), playback=Resolve(dir,r.PlaybackLog);
        CheckHash(cursor,r.CursorSha256); CheckHash(playback,r.PlaybackSha256);
        using(PcmReader pcm=new PcmReader(wave)) {
            if(pcm.Rate!=r.SampleRate || r.StartFrame<0 || r.EndFrame<=r.StartFrame || r.EndFrame>pcm.Frames)
                throw new InvalidDataException("Reviewed frames exceed the PCM or sample rate differs.");
        }
        long dispatch=-1;
        foreach(string line in File.ReadLines(playback).Skip(1)) {
            string[] a=line.Split(','); long tick; int index;
            if(a.Length>=3 && a[1]=="start_dispatch" && Int64.TryParse(a[0],out tick) &&
               Int32.TryParse(a[2],out index) && index==r.TableIndex) dispatch=tick;
        }
        if(dispatch<0) throw new InvalidDataException("Matching playback dispatch is missing.");
        uint? target=null; bool pending=false; long pendingTick=0;
        List<long> returns=new List<long>();
        foreach(string line in File.ReadLines(cursor).Skip(1)) {
            string[] a=line.Split(','); int track; long tick; uint address;
            if(a.Length<8 || !Int32.TryParse(a[2],out track) || track!=r.Track ||
               !Int64.TryParse(a[1],out tick) || !UInt32.TryParse(a[4],NumberStyles.HexNumber,CultureInfo.InvariantCulture,out address))
                continue;
            if(a[0]=="candidate_99" && a[3]=="8031D42C") { target=checked(address+1); pending=false; continue; }
            if(pending && a[0]=="backward" && a[3]=="8031D42C" && target==address &&
               tick>=pendingTick && tick-pendingTick<1000 && pendingTick>=dispatch) returns.Add(pendingTick);
            pending=a[0]=="candidate_98" && a[3]=="8031D42C";
            if(pending) pendingTick=tick;
        }
        if(returns.Count<2) throw new InvalidDataException("Two matching runtime cursor returns are required.");
        long delta=returns[1]-returns[0];
        double expected=delta*(double)r.SampleRate/729000000.0;
        if(delta<=0 || Math.Abs((r.EndFrame-r.StartFrame)-expected)>1.0)
            throw new InvalidDataException("Reviewed frame interval differs from the observed guest period.");
        return new { ReviewAccepted=true, UserAttested=true, r.Edition, r.TableIndex, r.Track,
            r.StartFrame, r.EndFrame, ObservedPeriodSeconds=delta/729000000.0,
            Scope="Runtime return and file hashes checked; frame mapping, boundary and isolation are reviewer-attested." };
    }
}
}
