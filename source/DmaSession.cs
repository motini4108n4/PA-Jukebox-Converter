// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using AdventureExport;

namespace AdventureNativeReview {
public static class DmaSession {
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    static void NewJson(string path,object value) {
        using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read))
        using(var w=new StreamWriter(f,new UTF8Encoding(false))) w.Write(new JavaScriptSerializer().Serialize(value));
    }
    static void Stop(string path) {
        if(!File.Exists(path)) using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read)) {}
    }
    static bool Cancelled(string cancel,string external) {
        return File.Exists(cancel) || (!String.IsNullOrEmpty(external) && File.Exists(external));
    }
    static void Capture(string wii,int selector,string key,string dir,bool mute,string cancel,string external,bool direct) {
        if(Cancelled(cancel,external)) throw new OperationCanceledException();
        NativeSession.Check(wii);
        string engine=DmaReview.Engine, lockFile=Path.Combine(Path.GetDirectoryName(DmaReview.InputLock),"native-dma-engine.sha256");
        if(!String.Equals(DmaReview.Hash(engine),File.ReadAllText(lockFile).Trim(),StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("DMA engine hash mismatch.");
        Directory.CreateDirectory(dir);
        string profile=Path.Combine(dir,"profile"); Directory.CreateDirectory(profile);
        string live=Path.Combine(dir,"live.txt"), stop=Path.Combine(dir,"engine.stop");
        string summary=Path.Combine(dir,"summary.json"), wave=Path.Combine(dir,"owned.wav");
        File.WriteAllText(live,"1 0000",Encoding.ASCII);
        string[] args={ "-p","headless","-v","Null","-a","HLE","-u",profile,"-n","000100015750414a",
            "--readonly-wii-content",wii,"--live-input",live,"--song-trace",Path.Combine(dir,"song.csv"),
            "--scene-trace",Path.Combine(dir,"scene.csv"),"-C","Dolphin.Core.EmulationSpeed=0.0",
            "-C","Dolphin.DSP.MuteOnDisabledSpeedLimit=False" };
        var si=new ProcessStartInfo(engine,String.Join(" ",args.Select(NativeSession.Quote).ToArray()));
        si.UseShellExecute=false; si.CreateNoWindow=true; si.RedirectStandardOutput=true; si.RedirectStandardError=true;
        foreach(string name in si.EnvironmentVariables.Keys.Cast<string>().Where(k=>k.StartsWith("ADVENTURE_",StringComparison.OrdinalIgnoreCase)).ToArray())
            si.EnvironmentVariables.Remove(name);
        si.EnvironmentVariables["ADVENTURE_V22_OWNED"]=wave;
        si.EnvironmentVariables["ADVENTURE_V31_SELECTOR"]=selector.ToString(Inv);
        si.EnvironmentVariables["ADVENTURE_V20_DISCOVERY"]=Path.Combine(dir,"discovery.csv");
        si.EnvironmentVariables["ADVENTURE_V43_BOUNDARY"]=Path.Combine(dir,"boundary-state.csv");
        si.EnvironmentVariables["ADVENTURE_V52_PROGRESS"]=Path.Combine(dir,"progress.txt");
        si.EnvironmentVariables["ADVENTURE_V52_REPORT"]=summary;
        si.EnvironmentVariables["ADVENTURE_V52_STOP"]=stop;
        si.EnvironmentVariables["ADVENTURE_DMA_CAPTURE"]=wave;
        if(direct) si.EnvironmentVariables["ADVENTURE_DMA_DRY"]="1";
        if(mute) si.EnvironmentVariables["ADVENTURE_V39_MUTE"]="1";
        int code=-1; bool cancelled=false;
        using(var log=new StreamWriter(new FileStream(Path.Combine(dir,"process.log"),FileMode.CreateNew,FileAccess.Write,FileShare.Read),Encoding.UTF8))
        using(var p=new Process()) {
            p.StartInfo=si;
            DataReceivedEventHandler write=delegate(object sender,DataReceivedEventArgs e) {
                if(e.Data!=null) lock(log) { log.WriteLine(e.Data); log.Flush(); }
            };
            p.OutputDataReceived+=write; p.ErrorDataReceived+=write;
            if(!p.Start()) throw new IOException("Could not start native DMA engine.");
            try { p.PriorityClass=ProcessPriorityClass.BelowNormal; } catch(System.ComponentModel.Win32Exception) {}
            try {
                long mask=p.ProcessorAffinity.ToInt64();
                if(mask!=0) p.ProcessorAffinity=new IntPtr(mask & -mask);
            } catch(Exception e) { if(!(e is System.ComponentModel.Win32Exception) && !(e is InvalidOperationException) &&
                !(e is System.Security.SecurityException) && !(e is NotSupportedException)) throw; }
            p.BeginOutputReadLine(); p.BeginErrorReadLine();
            var clock=Stopwatch.StartNew(); int next=36,token=1;
            try {
                while(!p.WaitForExit(100)) {
                    if(Cancelled(cancel,external)) { cancelled=true; Stop(stop); break; }
                    if(clock.Elapsed.TotalSeconds>900) { Stop(stop); break; }
                    if(File.Exists(summary)) { Stop(stop); break; }
                    try {
                        string progress=Path.Combine(dir,"progress.txt");
                        if(File.Exists(progress)) {
                            string first=File.ReadAllText(progress).Split(' ')[0]; long frame;
                            if(Int64.TryParse(first,out frame)) {
                                double seconds=frame/32000.0;
                                if(seconds>900) { Stop(stop); break; }
                                if(next<75 && seconds>=next) {
                                    File.WriteAllText(live,(++token).ToString(Inv)+" 0800",Encoding.ASCII); next+=3;
                                }
                            }
                        }
                    } catch(IOException) {}
                }
                if(!p.HasExited && !p.WaitForExit(30000)) { p.Kill(); p.WaitForExit(); }
                else p.WaitForExit();
                code=p.ExitCode;
            } finally {
                if(!p.HasExited) { Stop(stop); if(!p.WaitForExit(30000)) { p.Kill(); p.WaitForExit(); } }
            }
        }
        if(cancelled) throw new OperationCanceledException();
        if(code!=0 || !File.Exists(summary) || !File.Exists(wave)) throw new IOException("Native DMA capture did not finish. See process.log.");
        NativeSession.Check(wii);
        NewJson(Path.Combine(dir,"capture.json"),new DmaReceipt { Schema="adventure-dma-capture-v1",Selector=selector,
            SequenceKey=key,Muted=mute,InputUnchanged=true,DirectRouteRequested=direct,EngineSha256=DmaReview.Hash(engine),
            InputLockSha256=DmaReview.Hash(DmaReview.InputLock),WaveSha256=DmaReview.Hash(wave),SummarySha256=DmaReview.Hash(summary) });
    }
    public static DmaLoopInfo Prepare(string wii,int selector,string destination,Action<string> progress=null,bool allowLocal=false,string externalStop=null,bool direct=false) {
        wii=Path.GetFullPath(wii); destination=Path.GetFullPath(destination);
        if(Directory.Exists(destination) || File.Exists(destination) ||
           destination.StartsWith(wii.TrimEnd('\\','/')+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase) ||
           String.Equals(destination,wii,StringComparison.OrdinalIgnoreCase)) throw new IOException("Choose a new output directory outside the input.");
        SequenceIdentity id;
        if(!NativeSession.Identities().TryGetValue(selector.ToString(Inv),out id) || selector==15 || selector==16)
            throw new InvalidDataException("Unsupported loop selector.");
        // Two captures are individually capped at 16 million stereo frames.
        // Leave additional space for logs and isolated profiles.
        if(new DriveInfo(Path.GetPathRoot(destination)).AvailableFreeSpace<256L*1024*1024)
            throw new IOException("At least 256 MiB is needed for the capture pair and logs.");
        NativeSession.Check(wii); Directory.CreateDirectory(destination);
        string stop=Path.Combine(destination,"stop.request");
        if(progress!=null) progress("Capturing selected native DMA.");
        Capture(wii,selector,id.key,Path.Combine(destination,"positive"),false,stop,externalStop,direct);
        if(direct) DmaReview.CheckDirectPositive(Path.Combine(destination,"positive"));
        if(progress!=null) progress("Capturing mute control.");
        Capture(wii,selector,id.key,Path.Combine(destination,"control"),true,stop,externalStop,direct);
        if(progress!=null) progress("Verifying complete steady cycles.");
        var proof=DmaReview.Check(destination,CancellationToken.None,allowLocal);
        if(Cancelled(stop,externalStop)) throw new OperationCanceledException();
        NewJson(Path.Combine(destination,"dma-review.json"),proof);
        return proof;
    }
}
public sealed class DmaBatchItem {
    public int Selector {get;set;} public string State {get;set;} public string Detail {get;set;}
    public string Directory {get;set;} public string BoundaryKind {get;set;}
    public DmaLoopInfo Review {get;set;}
}
public static class DmaBatch {
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer { MaxJsonLength=16000000 };
    public sealed class Summary { public string Schema {get;set;} public bool Cancelled {get;set;} public DmaBatchItem[] Results {get;set;} }
    public static DmaLoopInfo[] Read(string root,bool allowLocal) {
        root=Path.GetFullPath(root);
        string revised=Path.Combine(root,"batch-review-v2.json");
        var summary=Json.Deserialize<Summary>(File.ReadAllText(File.Exists(revised)?revised:Path.Combine(root,"batch-summary.json"),Encoding.UTF8));
        if(summary==null || summary.Schema!="adventure-dma-batch-v1" || summary.Results==null)
            throw new InvalidDataException("Invalid DMA batch summary.");
        var rows=summary.Results.Where(x=>x.State=="reviewed").ToArray();
        if(rows.Length==0 || rows.Select(x=>x.Selector).Distinct().Count()!=rows.Length)
            throw new InvalidDataException("No unique reviewed selectors in the batch.");
        return rows.Select(x=> {
            var proof=DmaReview.Check(Path.Combine(root,"selector-"+x.Selector.ToString("D2",CultureInfo.InvariantCulture)),
                CancellationToken.None,allowLocal);
            if(proof.Selector!=x.Selector) throw new InvalidDataException("Batch selector does not match its capture.");
            return proof;
        }).ToArray();
    }
    public static int Recheck(string root,bool allowLocal) {
        root=Path.GetFullPath(root);
        var prior=Json.Deserialize<Summary>(File.ReadAllText(Path.Combine(root,"batch-summary.json"),Encoding.UTF8));
        if(prior==null || prior.Schema!="adventure-dma-batch-v1" || prior.Results==null)
            throw new InvalidDataException("Invalid original batch summary.");
        string report=Path.Combine(root,"batch-review-v2.json");
        if(File.Exists(report)) throw new IOException("Recheck report already exists; it was preserved.");
        var rows=new System.Collections.Generic.List<DmaBatchItem>();
        foreach(var old in prior.Results) {
            string dir=Path.Combine(root,"selector-"+old.Selector.ToString("D2",CultureInfo.InvariantCulture));
            var item=new DmaBatchItem { Selector=old.Selector,Directory=dir };
            try {
                var proof=DmaReview.Check(dir,CancellationToken.None,allowLocal);
                if(proof.Selector!=old.Selector) throw new InvalidDataException("Selector mismatch.");
                if(!File.Exists(Path.Combine(dir,"dma-review.json"))) DmaReview.Write(dir,allowLocal);
                item.State="reviewed"; item.BoundaryKind=proof.BoundaryKind; item.Detail=proof.Scope; item.Review=proof;
            } catch(Exception e) { item.State="error"; item.Detail=e.Message; }
            rows.Add(item);
        }
        using(var f=new FileStream(report,FileMode.CreateNew,FileAccess.Write,FileShare.Read))
        using(var w=new StreamWriter(f,new UTF8Encoding(false))) w.Write(Json.Serialize(new { Schema="adventure-dma-batch-v1",Cancelled=prior.Cancelled,Results=rows }));
        return rows.Any(x=>x.State!="reviewed")?1:0;
    }
    public static int Run(string wii,string destination,string selection,bool allowLocal,Action<string> progress=null,bool direct=false) {
        wii=Path.GetFullPath(wii); destination=Path.GetFullPath(destination);
        string prefix=wii.TrimEnd('\\','/')+Path.DirectorySeparatorChar;
        if(Directory.Exists(destination) || File.Exists(destination) || destination.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) ||
           String.Equals(destination,wii,StringComparison.OrdinalIgnoreCase)) throw new IOException("Choose a new batch directory outside the input.");
        var ids=NativeSession.Identities();
        int[] selectors=selection=="all"?ids.Keys.Select(s=>Int32.Parse(s,CultureInfo.InvariantCulture)).Where(n=>n!=15 && n!=16).OrderBy(n=>n).ToArray():
            selection.Split(',').Select(s=>Int32.Parse(s,CultureInfo.InvariantCulture)).ToArray();
        if(selectors.Length==0 || selectors.Distinct().Count()!=selectors.Length ||
           selectors.Any(n=>n==15 || n==16 || !ids.ContainsKey(n.ToString(CultureInfo.InvariantCulture))))
            throw new InvalidDataException("Select unique supported loop candidates.");
        NativeSession.Check(wii); Directory.CreateDirectory(destination);
        using(var marker=new FileStream(Path.Combine(destination,"batch.lock"),FileMode.CreateNew,FileAccess.Write,FileShare.None)) {}
        string stop=Path.Combine(destination,"stop.request"); var results=new System.Collections.Generic.List<DmaBatchItem>();
        using(var stream=new FileStream(Path.Combine(destination,"batch-results.jsonl"),FileMode.CreateNew,FileAccess.Write,FileShare.Read))
        using(var writer=new StreamWriter(stream,new UTF8Encoding(false))) {
            writer.AutoFlush=true;
            foreach(int selector in selectors) {
                if(File.Exists(stop)) break;
                string dir=Path.Combine(destination,"selector-"+selector.ToString("D2",CultureInfo.InvariantCulture));
                var item=new DmaBatchItem { Selector=selector,Directory=dir };
                try {
                    Console.WriteLine("Review selector "+selector);
                    if(progress!=null) progress("Review selector "+selector);
                    var proof=DmaSession.Prepare(wii,selector,dir,progress??Console.WriteLine,allowLocal,stop,direct);
                    item.State="reviewed"; item.BoundaryKind=proof.BoundaryKind; item.Detail=proof.Scope;
                } catch(OperationCanceledException) { item.State="cancelled"; item.Detail="Stopped by request."; }
                  catch(Exception e) { item.State="error"; item.Detail=e.Message; }
                results.Add(item); writer.WriteLine(Json.Serialize(item));
                if(item.State=="cancelled") break;
            }
        }
        bool cancelled=File.Exists(stop) || results.Count!=selectors.Length || results.Any(x=>x.State=="cancelled");
        using(var f=new FileStream(Path.Combine(destination,"batch-summary.json"),FileMode.CreateNew,FileAccess.Write,FileShare.Read))
        using(var w=new StreamWriter(f,new UTF8Encoding(false))) w.Write(Json.Serialize(new { Schema="adventure-dma-batch-v1",Cancelled=cancelled,Results=results }));
        return cancelled?3:results.Any(x=>x.State!="reviewed")?1:0;
    }
}
}
