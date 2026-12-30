// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Drawing;
using AdventureReview;
using AdventureExport;

namespace AdventureNativeReview {
public class SequenceIdentity {
    public string key { get; set; }
    public int bytes { get; set; }
    public string sha256 { get; set; }
}
public class FileIdentity {
    public long size { get; set; }
    public string sha256 { get; set; }
}
public class InputLock {
    public Dictionary<string,FileIdentity> files { get; set; }
}
public static class NativeSession {
    public static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
    static readonly string Resources=Path.Combine(Root,"resources","native-review");
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer { MaxJsonLength=16000000 };
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    public static Dictionary<string,SequenceIdentity> Identities() {
        return Json.Deserialize<Dictionary<string,SequenceIdentity>>(File.ReadAllText(Path.Combine(Resources,"sequence-identities.json"),Encoding.UTF8));
    }
    static string Hash(string path) {
        using(SHA256 h=SHA256.Create()) using(FileStream f=File.OpenRead(path))
            return BitConverter.ToString(h.ComputeHash(f)).Replace("-","").ToLowerInvariant();
    }
    public static void Check(string wii) {
        string content=Path.Combine(Path.GetFullPath(wii),"title","00010001","5750414a","content");
        if(!Directory.Exists(content)) throw new InvalidDataException("Expanded WPAJ content directory is missing.");
        InputLock expected=Json.Deserialize<InputLock>(File.ReadAllText(Path.Combine(Resources,"wpaJ-input-lock.json"),Encoding.UTF8));
        string[] files=Directory.GetFiles(content).Select(Path.GetFileName).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
        if(expected==null || expected.files==null || !files.SequenceEqual(expected.files.Keys.OrderBy(x=>x,StringComparer.Ordinal)))
            throw new InvalidDataException("The WPAJ file list differs from the verified local input.");
        foreach(string name in files) {
            string path=Path.Combine(content,name); FileIdentity id=expected.files[name];
            if(new FileInfo(path).Length!=id.size || !String.Equals(Hash(path),id.sha256,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("WPAJ content identity mismatch: "+name);
        }
        string engine=Path.Combine(Root,"runtime","AdventureNativeHeadless.exe");
        if(!File.Exists(engine)) throw new FileNotFoundException("Native diagnostic engine is missing.");
        string engineHash=File.ReadAllText(Path.Combine(Resources,"native-engine.sha256"),Encoding.ASCII).Trim();
        if(!String.Equals(Hash(engine),engineHash,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Native diagnostic engine hash mismatch.");
        string terminal=Path.Combine(Root,"runtime","AdventureTerminalHeadless.exe");
        string terminalHash=File.ReadAllText(Path.Combine(Resources,"native-terminal-engine.sha256"),Encoding.ASCII).Trim();
        if(!File.Exists(terminal) || !String.Equals(Hash(terminal),terminalHash,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Native terminal engine hash mismatch.");
        string deferred=Path.Combine(Root,"runtime","AdventureDeferredHeadless.exe");
        string deferredHash=File.ReadAllText(Path.Combine(Resources,"native-deferred-engine.sha256"),Encoding.ASCII).Trim();
        if(!File.Exists(deferred) || !String.Equals(Hash(deferred),deferredHash,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Native deferred engine hash mismatch.");
    }
    public static string Quote(string s) {
        StringBuilder b=new StringBuilder("\""); int slash=0;
        foreach(char c in s) {
            if(c=='\\') { slash++; continue; }
            if(c=='"') { b.Append('\\',slash*2+1); b.Append(c); }
            else { b.Append('\\',slash); b.Append(c); }
            slash=0;
        }
        b.Append('\\',slash*2); b.Append('"'); return b.ToString();
    }
    static void NewJson(string path,object data) {
        using(FileStream f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read))
        using(StreamWriter w=new StreamWriter(f,new UTF8Encoding(false))) w.Write(Json.Serialize(data));
    }
    public static int Capture(string wii,int selector,string destination,int seconds,bool mute=false,bool unlimited=false,string batchStop=null) {
        if(seconds<85 || seconds>900) throw new ArgumentOutOfRangeException("seconds");
        SequenceIdentity identity;
        if(!Identities().TryGetValue(selector.ToString(Inv),out identity))
            throw new InvalidDataException("Unsupported BGM candidate selector.");
        wii=Path.GetFullPath(wii); destination=Path.GetFullPath(destination);
        string prefix=wii.TrimEnd('\\','/')+Path.DirectorySeparatorChar;
        if(destination.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) ||
            String.Equals(destination,wii,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Output must be outside the input directory.");
        if(Directory.Exists(destination) || File.Exists(destination)) throw new IOException("Output already exists and was preserved.");
        Check(wii);
        Directory.CreateDirectory(destination);
        using(new FileStream(Path.Combine(destination,"session.lock"),FileMode.CreateNew,FileAccess.Write,FileShare.None)) {}
        string profile=Path.Combine(destination,"profile"); Directory.CreateDirectory(profile);
        string live=Path.Combine(destination,"live.txt"), mix=Path.Combine(destination,"mix.wav");
        string owned=Path.Combine(destination,"owned.wav"), stopFile=Path.Combine(destination,"owned-complete.stop");
        File.WriteAllText(live,"1 0000",Encoding.ASCII);
        List<string> args=new List<string>{ "-p","headless","-v","Null","-a","HLE","-u",profile,"-n","000100015750414a",
            "--readonly-wii-content",wii,"--capture",mix,"--capture-seconds",seconds.ToString(Inv),
            "--song-trace",Path.Combine(destination,"song.csv"),"--scene-trace",Path.Combine(destination,"scene.csv"),
            "--live-input",live };
        if(unlimited) args.AddRange(new[]{"-C","Dolphin.Core.EmulationSpeed=0.0",
            "-C","Dolphin.DSP.MuteOnDisabledSpeedLimit=False","--stop-file",stopFile});
        string engine=Path.Combine(Root,"runtime",selector==15?"AdventureDeferredHeadless.exe":"AdventureTerminalHeadless.exe");
        ProcessStartInfo si=new ProcessStartInfo(engine,
            String.Join(" ",args.Select(Quote).ToArray()));
        si.UseShellExecute=false; si.CreateNoWindow=true; si.RedirectStandardOutput=true; si.RedirectStandardError=true;
        foreach(string k in si.EnvironmentVariables.Keys.Cast<string>().Where(k=>k.StartsWith("ADVENTURE_V",StringComparison.Ordinal)).ToArray())
            si.EnvironmentVariables.Remove(k);
        si.EnvironmentVariables["ADVENTURE_V22_OWNED"]=Path.Combine(destination,"owned.wav");
        si.EnvironmentVariables["ADVENTURE_V31_SELECTOR"]=selector.ToString(Inv);
        si.EnvironmentVariables["ADVENTURE_V20_DISCOVERY"]=Path.Combine(destination,"discovery.csv");
        si.EnvironmentVariables["ADVENTURE_V43_BOUNDARY"]=Path.Combine(destination,"boundary-state.csv");
        if(mute) si.EnvironmentVariables["ADVENTURE_V39_MUTE"]="1";
        bool cancelled=false; int code=-1; string error=null;
        Stopwatch elapsed=Stopwatch.StartNew();
        using(EventWaitHandle stop=new EventWaitHandle(false,EventResetMode.ManualReset,StopName(Process.GetCurrentProcess().Id)))
        using(StreamWriter log=new StreamWriter(new FileStream(Path.Combine(destination,"process.log"),FileMode.CreateNew,FileAccess.Write,FileShare.Read),Encoding.UTF8))
        using(Process proc=new Process()) {
            proc.StartInfo=si;
            DataReceivedEventHandler write=delegate(object s,DataReceivedEventArgs e) { if(e.Data!=null) lock(log) { log.WriteLine(e.Data); log.Flush(); } };
            proc.OutputDataReceived+=write; proc.ErrorDataReceived+=write;
            try {
                if(!proc.Start()) throw new IOException("Could not start native engine.");
                try { proc.PriorityClass=ProcessPriorityClass.BelowNormal; } catch(System.ComponentModel.Win32Exception) {}
                try {
                    // Limit only our child. Keep other applications responsive.
                    long available=proc.ProcessorAffinity.ToInt64(), selected=0;
                    for(int i=0,count=0;i<63 && count<2;i++) if((available & (1L<<i))!=0) { selected|=1L<<i; count++; }
                    if(selected!=0) proc.ProcessorAffinity=new IntPtr(selected);
                } catch(System.ComponentModel.Win32Exception) {} catch(InvalidOperationException) {}
                  catch(System.Security.SecurityException) {} catch(NotSupportedException) {}
                proc.BeginOutputReadLine(); proc.BeginErrorReadLine();
                int next=36, token=1;
                while(!proc.WaitForExit(unlimited?25:150)) {
                    if(stop.WaitOne(0) || (batchStop!=null && File.Exists(batchStop))) { cancelled=true; break; }
                    if(elapsed.Elapsed.TotalSeconds>seconds+100) { error="Native session timed out."; break; }
                    long length=0; try {
                        string clockFile=unlimited?owned:mix;
                        if(File.Exists(clockFile)) length=new FileInfo(clockFile).Length;
                    } catch(IOException) {}
                    double at=Math.Max(0,(length-44)/(unlimited?128000.0:192000.0));
                    if(unlimited && at>=seconds && !File.Exists(stopFile)) {
                        using(FileStream marker=new FileStream(stopFile,FileMode.CreateNew,FileAccess.Write,FileShare.Read)) {}
                    }
                    if(next<75 && at>=next) {
                        try { File.WriteAllText(live,(++token).ToString(Inv)+" 0800",Encoding.ASCII); next+=3; }
                        catch(IOException) {}
                    }
                }
                if(!proc.HasExited) { proc.Kill(); proc.WaitForExit(); }
                else proc.WaitForExit();
                code=proc.ExitCode;
            } catch(Exception e) {
                error=e.Message;
                try { if(!proc.HasExited) { proc.Kill(); proc.WaitForExit(); } } catch(InvalidOperationException) {}
            }
        }
        bool unchanged=false;
        try { Check(wii); unchanged=true; } catch(Exception e) { error=e.Message; }
        bool captured=File.Exists(Path.Combine(destination,"owned.wav")) && File.Exists(Path.Combine(destination,"discovery.csv"));
        bool ok=code==0 && captured && unchanged && !cancelled && error==null;
        NewJson(Path.Combine(destination,"report.json"),new { Schema="adventure-native-capture-v2", MuteControl=mute,
            Unlimited=unlimited, Passed=ok, Cancelled=cancelled, ExitCode=code,
            InputUnchanged=unchanged, Selector=selector, SequenceKey=identity.key, Error=error, EngineSha256=Hash(engine),
            ForcedSelection=true, SceneVerified=false, FullIsolationVerified=false, SampleExactLoopVerified=false,
            Scope="Private native diagnostic PCM. No automatic loop approval or scene confirmation." });
        return ok?0:cancelled?3:1;
    }
    public static int Prepare(string wii,int selector,string destination,int seconds,bool unlimited=false,string batchStop=null,string controlReuse=null) {
        destination=Path.GetFullPath(destination); wii=Path.GetFullPath(wii);
        string prefix=wii.TrimEnd('\\','/')+Path.DirectorySeparatorChar;
        if(destination.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) ||
           String.Equals(destination,wii,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Output must be outside the input directory.");
        if(Directory.Exists(destination) || File.Exists(destination)) throw new IOException("Output already exists; preserved.");
        Check(wii);
        if(controlReuse!=null) {
            controlReuse=Path.GetFullPath(controlReuse);
            var report=Json.Deserialize<Dictionary<string,object>>(File.ReadAllText(Path.Combine(controlReuse,"report.json"),Encoding.UTF8));
            string engine=Hash(Path.Combine(Root,"runtime",selector==15?"AdventureDeferredHeadless.exe":"AdventureTerminalHeadless.exe"));
            if((string)report["Schema"]!="adventure-native-capture-v2" || !(bool)report["Passed"] || !(bool)report["InputUnchanged"] ||
               !(bool)report["MuteControl"] || Convert.ToInt32(report["Selector"],Inv)!=selector || !report.ContainsKey("EngineSha256") ||
               !String.Equals((string)report["EngineSha256"],engine,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The reused control does not match this selector and engine.");
        }
        Directory.CreateDirectory(destination);
        int code=Capture(wii,selector,Path.Combine(destination,"positive"),seconds,false,unlimited,batchStop);
        if(code!=0) return code;
        if(batchStop!=null && File.Exists(batchStop)) return 3;
        string control=controlReuse??Path.Combine(destination,"control");
        if(controlReuse==null) {
            code=Capture(wii,selector,control,seconds,true,unlimited,batchStop);
            if(code!=0) return code;
        }
        string positive=Path.Combine(destination,"positive");
        int exact=NativeBoundaryReview.Anchor.CreateExact(selector,positive,control,Path.Combine(destination,"exact-review.json"));
        if(exact==0) return 0;
        int aligned=NativeBoundaryReview.Anchor.CreateAligned(selector,positive,control,Path.Combine(destination,"aligned-review.json"));
        if(aligned==0) return 0;
        int local=NativeBoundaryReview.Anchor.CreateLocal(selector,positive,control,Path.Combine(destination,"local-review.json"));
        if(local==0) return 0;
        int grid=NativeBoundaryReview.Anchor.CreateGrid(selector,positive,control,Path.Combine(destination,"grid-review.json"));
        if(grid==0) return 0;
        int onset=NativeBoundaryReview.Anchor.CreateOnset(selector,positive,control,Path.Combine(destination,"onset-review.json"));
        if(onset==0) return 0;
        int loop=NativeBoundaryReview.Create(selector,positive,control,Path.Combine(destination,"boundary-review.json"));
        int anchor=NativeBoundaryReview.Anchor.Create(selector,positive,control,Path.Combine(destination,"anchor-review.json"));
        if(loop==0 || anchor==0) return 0;
        int marker=NativeBoundaryReview.Anchor.CreateMarker(selector,positive,control,Path.Combine(destination,"marker-review.json"));
        if(marker==0) return 0;
        return NativeBoundaryReview.OneShot.Create(selector,positive,control,Path.Combine(destination,"oneshot-review.json"));
    }
    public static int Batch(string wii,string destination,int seconds,string selection,bool unlimited,string reuse=null,bool reuseOnly=false) {
        if(seconds<85 || seconds>900) throw new ArgumentOutOfRangeException("seconds");
        var ids=Identities();
        int[] selectors=String.IsNullOrWhiteSpace(selection)?ids.Keys.Select(k=>Int32.Parse(k,Inv)).OrderBy(k=>k).ToArray():
            selection.Split(',').Select(k=>Int32.Parse(k,Inv)).ToArray();
        if(selectors.Length==0 || selectors.Distinct().Count()!=selectors.Length ||
           selectors.Any(k=>!ids.ContainsKey(k.ToString(Inv)))) throw new InvalidDataException("Invalid selector list.");
        wii=Path.GetFullPath(wii); destination=Path.GetFullPath(destination);
        if(reuse!=null) {
            reuse=Path.GetFullPath(reuse).TrimEnd('\\','/');
            if(String.Equals(destination,reuse,StringComparison.OrdinalIgnoreCase) ||
               destination.StartsWith(reuse+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("New output must be outside the reused batch.");
        }
        string prefix=wii.TrimEnd('\\','/')+Path.DirectorySeparatorChar;
        if(destination.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) ||
           String.Equals(destination,wii,StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Output overlaps input.");
        if(Directory.Exists(destination) || File.Exists(destination)) throw new IOException("Output already exists; preserved.");
        Check(wii); Directory.CreateDirectory(destination);
        string stop=Path.Combine(destination,"stop.request");
        List<object> tracks=new List<object>(); bool failed=false,cancelled=false;
        using(StreamWriter log=new StreamWriter(new FileStream(Path.Combine(destination,"progress.jsonl"),
            FileMode.CreateNew,FileAccess.Write,FileShare.Read),new UTF8Encoding(false))) {
            log.AutoFlush=true;
            foreach(int selector in selectors) {
                if(File.Exists(stop)) { cancelled=true; break; }
                // Keep a reserve for one capture pair and its diagnostic files.
                DriveInfo drive=new DriveInfo(Path.GetPathRoot(destination));
                if(drive.AvailableFreeSpace<2L*1024*1024*1024) {
                    log.WriteLine(Json.Serialize(new { Selector=selector,State="disk-reserve",FreeBytes=drive.AvailableFreeSpace }));
                    failed=true; break;
                }
                string dir=Path.Combine(destination,"selector-"+selector.ToString("D2",Inv));
                int code=4; bool reused=false;
                if(reuse!=null) {
                    string prior=Path.Combine(reuse,"selector-"+selector.ToString("D2",Inv));
                    foreach(string name in new[]{"exact-review.json","aligned-review.json","local-review.json","grid-review.json","onset-review.json","marker-review.json","anchor-review.json","boundary-review.json"}) {
                    string priorProof=Path.Combine(prior,name);
                    if(!reused && File.Exists(priorProof)) {
                        try {
                            var old=Json.Deserialize<NativeLoopProof>(File.ReadAllText(priorProof,Encoding.UTF8));
                            if(old!=null && old.Passed && old.Selector==selector) {
                                NativeBoundaryReview.Check(Path.Combine(old.PositiveDirectory,"owned.wav"),priorProof,"WPAJ",
                                                           old.StartFrame,old.EndFrame);
                                dir=prior; code=0; reused=true;
                            }
                        } catch(Exception e) {
                            log.WriteLine(Json.Serialize(new { Selector=selector,State="reuse-rejected",Reason=e.Message }));
                        }
                    }
                    }
                    if(!reused) {
                        string oneProof=Path.Combine(prior,"oneshot-review.json");
                        if(File.Exists(oneProof)) try {
                            var old=Json.Deserialize<NativeOneShotProof>(File.ReadAllText(oneProof,Encoding.UTF8));
                            if(old!=null && old.Passed && old.Selector==selector) {
                                NativeBoundaryReview.OneShot.Check(Path.Combine(old.PositiveDirectory,"owned.wav"),oneProof,"WPAJ");
                                dir=prior; code=0; reused=true;
                            }
                        } catch(Exception e) {
                            log.WriteLine(Json.Serialize(new { Selector=selector,State="reuse-rejected",Reason=e.Message }));
                        }
                    }
                }
                if(!reused && reuseOnly) {
                    log.WriteLine(Json.Serialize(new { Selector=selector,State="unverified",Reason="No valid reusable proof; capture disabled." }));
                    failed=true; continue;
                }
                try { if(!reused) code=Prepare(wii,selector,dir,seconds,unlimited,stop); }
                catch(Exception e) {
                    log.WriteLine(Json.Serialize(new { Selector=selector,State="error",Reason=e.Message })); failed=true; continue;
                }
                log.WriteLine(Json.Serialize(new { Selector=selector,ExitCode=code,Reused=reused,
                    State=code==0?"reviewed":code==3?"cancelled":"unverified" }));
                if(code==3) { cancelled=true; break; }
                if(code!=0) { failed=true; continue; }
                string proof=Path.Combine(dir,"boundary-review.json");
                string anchorPath=Path.Combine(dir,"anchor-review.json");
                if(File.Exists(anchorPath)) {
                    var anchor=Json.Deserialize<NativeLoopProof>(File.ReadAllText(anchorPath,Encoding.UTF8));
                    if(anchor!=null && anchor.Passed) proof=anchorPath;
                }
                string markerPath=Path.Combine(dir,"marker-review.json");
                if(File.Exists(markerPath)) {
                    var marker=Json.Deserialize<NativeLoopProof>(File.ReadAllText(markerPath,Encoding.UTF8));
                    if(marker!=null && marker.Passed) proof=markerPath;
                }
                string exactPath=Path.Combine(dir,"exact-review.json");
                if(File.Exists(exactPath)) {
                    var exact=Json.Deserialize<NativeLoopProof>(File.ReadAllText(exactPath,Encoding.UTF8));
                    if(exact!=null && exact.Passed) proof=exactPath;
                }
                string alignedPath=Path.Combine(dir,"aligned-review.json");
                if(File.Exists(alignedPath)) {
                    var aligned=Json.Deserialize<NativeLoopProof>(File.ReadAllText(alignedPath,Encoding.UTF8));
                    if(aligned!=null && aligned.Passed &&
                       (proof!=exactPath || !File.Exists(exactPath))) proof=alignedPath;
                }
                string gridPath=Path.Combine(dir,"grid-review.json");
                if(File.Exists(gridPath)) {
                    var grid=Json.Deserialize<NativeLoopProof>(File.ReadAllText(gridPath,Encoding.UTF8));
                    if(grid!=null && grid.Passed && proof!=exactPath && proof!=alignedPath) proof=gridPath;
                }
                string onsetPath=Path.Combine(dir,"onset-review.json");
                if(File.Exists(onsetPath)) {
                    var onset=Json.Deserialize<NativeLoopProof>(File.ReadAllText(onsetPath,Encoding.UTF8));
                    if(onset!=null && onset.Passed && proof!=exactPath && proof!=alignedPath && proof!=gridPath) proof=onsetPath;
                }
                string localPath=Path.Combine(dir,"local-review.json");
                if(File.Exists(localPath)) {
                    var local=Json.Deserialize<NativeLoopProof>(File.ReadAllText(localPath,Encoding.UTF8));
                    if(local!=null && local.Passed && proof!=exactPath && proof!=alignedPath) proof=localPath;
                }
                var p=File.Exists(proof)?Json.Deserialize<NativeLoopProof>(File.ReadAllText(proof,Encoding.UTF8)):
                    new NativeLoopProof { Passed=false };
                if(!p.Passed) {
                    string onePath=Path.Combine(dir,"oneshot-review.json");
                    var one=Json.Deserialize<NativeOneShotProof>(File.ReadAllText(onePath,Encoding.UTF8));
                    if(!one.Passed) throw new InvalidDataException("Missing passed one-shot review.");
                    var oneTitle=NativeBoundaryReview.AdoptedTitle(one.SequenceKey);
                    tracks.Add(new { Id=one.SequenceKey,Input=Path.Combine(one.PositiveDirectory,"owned.wav"),Category="bgm",
                        Status="confirmed",Evidence="Forced native selector "+selector+"; all native tracks ended, owned bus and silent control checked. Scene unconfirmed.",
                        OneShotVerified=true,OneShotEvidence="Native terminal opcodes and silent tail; see proof.",NativeOneShotReviewFile=onePath,
                        Title=oneTitle==null?null:oneTitle.Kanji,TitleStatus=oneTitle==null?"unconfirmed":"user",
                        TitleEvidence=oneTitle==null?null:oneTitle.Evidence,Number=tracks.Count+1,
                        Album="ポケモン不思議のダンジョン いくぞ! 嵐の冒険団",Genre="Soundtrack",Composer=AdventureExport.BgmCredits.Japanese });
                    continue;
                }
                var title=NativeBoundaryReview.AdoptedTitle(p.SequenceKey);
                tracks.Add(new { Id=p.SequenceKey,Input=Path.Combine(p.PositiveDirectory,"owned.wav"),Category="bgm",
                    Status=NativeBoundaryReview.IsVerifiedCanonicalLoop(p)?"confirmed":"inferred",
                    Evidence="Forced native selector "+selector+"; "+p.BoundaryKind+
                        "; game cycles per export loop="+p.SequenceCyclesPerExportLoop+". "+p.Scope,
                    LoopStartFrame=p.StartFrame,LoopEndFrame=p.EndFrame,RuntimeLoopReviewFile=proof,
                    Title=title==null?null:title.Kanji,TitleStatus=title==null?"unconfirmed":"user",
                    TitleEvidence=title==null?null:title.Evidence,Number=tracks.Count+1,
                    Album="ポケモン不思議のダンジョン いくぞ! 嵐の冒険団",Genre="Soundtrack",Composer=AdventureExport.BgmCredits.Japanese });
            }
        }
        if(tracks.Count>0) NewJson(Path.Combine(destination,"reviewed-batch.json"),new { Edition="WPAJ",
            Output=Path.Combine(destination,"converted"),Format="flac",Parallelism=2,Loops=1,FadeSeconds=0,
            UseEmbeddedLoops=false,Tracks=tracks });
        return cancelled?3:failed?4:0;
    }
    public static int BatchExport(string wii,string destination,int seconds,string selection,bool unlimited,
                                  string format,double loops,double minutes,double fade,int workers,
                                  string titleLanguage,string artist,string album,string genre,string cover,string reuse,bool reuseOnly=false,
                                  bool allowUnconfirmed=false,string composer=null) {
        if(!new[]{"wav","flac","mp3","alac"}.Contains(format) || loops<1 || loops>100 ||
           minutes<0 || minutes>1440 || fade<0 || fade>3600 || workers<1 || workers>4 ||
           Double.IsNaN(loops) || Double.IsNaN(minutes) || Double.IsNaN(fade) ||
           (titleLanguage!="kanji" && titleLanguage!="kana") || (cover!=null && !File.Exists(cover)))
            throw new ArgumentException("Invalid conversion settings.");
        destination=Path.GetFullPath(destination);
        if(reuseOnly && String.IsNullOrWhiteSpace(reuse)) throw new ArgumentException("Reuse-only requires a proof index.");
        int captureCode=Batch(wii,destination,seconds,selection,unlimited,reuse,reuseOnly);
        string manifest=Path.Combine(destination,"reviewed-batch.json");
        if(captureCode==3 || !File.Exists(manifest) || File.Exists(Path.Combine(destination,"stop.request")))
            return captureCode==0?3:captureCode;
        var doc=Json.Deserialize<Dictionary<string,object>>(File.ReadAllText(manifest,Encoding.UTF8));
        doc["Format"]=format; doc["Loops"]=loops; doc["TargetMinutes"]=minutes;
        doc["FadeSeconds"]=fade; doc["Parallelism"]=workers;
        doc["AllowUnconfirmed"]=allowUnconfirmed;
        if(cover!=null) doc["Cover"]=Path.GetFullPath(cover);
        foreach(Dictionary<string,object> row in (System.Collections.IEnumerable)doc["Tracks"]) {
            var title=NativeBoundaryReview.AdoptedTitle((string)row["Id"]);
            if(title!=null) row["Title"]=titleLanguage=="kana"?title.Kana:title.Kanji;
            if(artist!=null) row["Artist"]=artist;
            if(album!=null) row["Album"]=album;
            if(genre!=null) row["Genre"]=genre;
            if(composer!=null) row["Composer"]=composer;
        }
        string configured=Path.Combine(destination,"export-batch.json");
        NewJson(configured,doc);
        string exe=Path.Combine(Root,"AdventureExport.exe");
        var si=new ProcessStartInfo(exe,String.Join(" ",new[]{ "--worker",Quote(configured),
            Quote(Path.Combine(destination,"conversion-report.json")),Quote(Path.Combine(destination,"stop.request")) }));
        si.UseShellExecute=false; si.CreateNoWindow=true;
        using(Process p=Process.Start(si)) {
            try { p.PriorityClass=ProcessPriorityClass.BelowNormal; } catch(System.ComponentModel.Win32Exception) {}
            p.WaitForExit();
            if(p.ExitCode!=0) return p.ExitCode;
        }
        return captureCode;
    }
    public static string StopName(int pid) { return @"Local\AdventureNativeReviewStop-"+pid.ToString(Inv); }
}
public static class NativeReviewCli {
    public static int Main(string[] args) {
        try {
            if(args.Length==2 && args[0]=="--check-direct-route") {
                DmaReview.CheckDirectPositive(args[1]); Console.WriteLine("Selected direct route passed."); return 0;
            }
            if(args.Length==4 && args[0]=="--audit-dma-continuity" && args[2]=="--out") {
                DmaContinuity.Write(args[1],args[3]); return 0;
            }
            if((args.Length==2 || (args.Length==3 && args[2]=="--allow-marker")) && args[0]=="--review-dma-batch")
                return DmaBatch.Recheck(args[1],args.Length==3);
            if((args.Length==4 || (args.Length==5 && args[4]=="--allow-marker")) && args[0]=="--dma-prepare-batch-direct")
                return DmaBatch.Run(args[1],args[2],args[3],args.Length==5,null,true);
            if((args.Length==4 || (args.Length==5 && args[4]=="--allow-marker")) && args[0]=="--dma-prepare-batch")
                return DmaBatch.Run(args[1],args[2],args[3],args.Length==5);
            if(args.Length==4 && (args[0]=="--dma-prepare-direct" || args[0]=="--dma-prepare-direct-marker")) {
                var proof=DmaSession.Prepare(args[1],Int32.Parse(args[2],CultureInfo.InvariantCulture),args[3],
                    Console.WriteLine,args[0]=="--dma-prepare-direct-marker",null,true);
                Console.WriteLine(new JavaScriptSerializer().Serialize(proof)); return 0;
            }
            if(args.Length==4 && (args[0]=="--dma-prepare" || args[0]=="--dma-prepare-marker")) {
                var proof=DmaSession.Prepare(args[1],Int32.Parse(args[2],CultureInfo.InvariantCulture),args[3],Console.WriteLine,args[0]=="--dma-prepare-marker");
                Console.WriteLine(new JavaScriptSerializer().Serialize(proof)); return 0;
            }
            if((args.Length==6 || (args.Length==7 && args[6]=="--mute")) &&
               args[0]=="--probe-continuity" && args[2]=="--selector" && args[4]=="--out")
                return ContinuityProbe.Run(args[1],Int32.Parse(args[3],CultureInfo.InvariantCulture),args[5],args.Length==7);
            if(args.Length==4 && args[0]=="--audit-first-batch" && args[2]=="--out") {
                FirstPassBatchReview.Write(args[1],args[3]);
                Console.WriteLine("First-pass batch review saved."); return 0;
            }
            if(args.Length==5 && args[0]=="--audit-dma-control" && args[3]=="--out") {
                LogicalClockReview.CompareControls(args[1],args[2],args[4]); return 0;
            }
            if(args.Length==4 && args[0]=="--audit-logical-clock" && args[2]=="--out") {
                LogicalClockReview.Write(args[1],args[3]); return 0;
            }
            if(args.Length==5 && args[0]=="--audit-sample-anchors" && args[3]=="--out") {
                SampleAnchorReview.Write(args[1],args[2],args[4]); return 0;
            }
            if(args.Length==4 && args[0]=="--audit-loop-targets" && args[2]=="--out") {
                LoopTargetReview.Write(args[1],args[3]); return 0;
            }
            if(args.Length==2 && args[0]=="--stop-voice-probe") return VoiceRenderProbe.Stop(Int32.Parse(args[1],CultureInfo.InvariantCulture));
            if(args.Length==4 && args[0]=="--audit-voice-render" && args[2]=="--out") {
                  VoiceRenderProbe.Audit(args[1],args[3]); return 0;
              }
              if(args.Length==5 && args[0]=="--probe-voice-render" && args[3]=="--out")
                  return VoiceRenderProbe.Run(args[1],Int32.Parse(args[2],CultureInfo.InvariantCulture),args[4]);
            if(args.Length==4 && args[0]=="--audit-render" && args[2]=="--out") {
                RenderEvidenceReview.Write(args[1],args[3]);
                Console.WriteLine("Render evidence review saved."); return 0;
            }
            if(args.Length==4 && args[0]=="--audit-batch" && args[2]=="--out") {
                BatchEvidenceReview.Write(args[1],args[3]);
                Console.WriteLine("Batch evidence review saved."); return 0;
            }
            if(args.Length==5 && args[0]=="--audit-bus-control" && args[3]=="--out") {
                BusControlReview.Write(args[1],args[2],args[4]);
                Console.WriteLine("Bus control audit saved."); return 0;
            }
            if(args.Length==4 && args[0]=="--audit-terminal" && args[2]=="--out") {
                TerminalAccountingReview.Write(args[1],args[3]);
                Console.WriteLine("Terminal audit saved."); return 0;
            }
            if(args.Length==4 && args[0]=="--audit-voice-anchors" && args[2]=="--out") {
                VoiceAnchorReview.Write(args[1],args[3]);
                Console.WriteLine("Voice anchor audit saved."); return 0;
            }
            if(args.Length==4 && args[0]=="--audit-joins" && args[2]=="--out") {
                BoundaryContinuityReview.Write(args[1],args[3]);
                Console.WriteLine("Boundary continuity audit saved."); return 0;
            }
            if(args.Length==4 && args[0]=="--audit-markers" && args[2]=="--out") {
                MarkerReview.Write(args[1],args[3]);
                Console.WriteLine("Marker audit saved."); return 0;
            }
            if(args.Length==4 && args[0]=="--audit-track-loop" && args[2]=="--out") {
                TrackLoopReview.Write(args[1],args[3]);
                Console.WriteLine("Track loop audit saved."); return 0;
            }
            if(args.Length==4 && args[0]=="--audit-bus" && args[2]=="--out") {
                BusAccountingReview.Write(args[1],args[3]);
                Console.WriteLine("Bus accounting audit saved."); return 0;
            }
            if((args.Length==4 || args.Length==6) && args[0]=="--audit-sequence" && args[2]=="--out") {
                int? selector=null;
                if(args.Length==6) {
                    if(args[4]!="--selector") throw new ArgumentException("Unknown audit option.");
                    selector=Int32.Parse(args[5],CultureInfo.InvariantCulture);
                }
                using(var stop=new EventWaitHandle(false,EventResetMode.ManualReset,NativeSession.StopName(Process.GetCurrentProcess().Id))) {
                    try { AdventureReview.NativeSequenceAudit.Run(args[1],args[3],selector,()=>stop.WaitOne(0)); }
                    catch(OperationCanceledException) { return 3; }
                }
                Console.WriteLine("Native sequence audit saved."); return 0;
            }
            if(args.Length==1 && args[0]=="--list") {
                foreach(var item in NativeSession.Identities().OrderBy(x=>Int32.Parse(x.Key,CultureInfo.InvariantCulture)))
                    Console.WriteLine(item.Key+"\t"+item.Value.key);
                return 0;
            }
            if(args.Length==2 && args[0]=="--check") { NativeSession.Check(args[1]); Console.WriteLine("WPAJ identity matches."); return 0; }
            if(args.Length==2 && args[0]=="--title") {
                SequenceIdentity identity;
                if(!NativeSession.Identities().TryGetValue(args[1],out identity)) throw new InvalidDataException("Unknown selector.");
                var title=NativeBoundaryReview.AdoptedTitle(identity.key);
                Console.WriteLine(new JavaScriptSerializer().Serialize(new { Selector=args[1],SequenceKey=identity.key,
                    AdoptedTitle=title,OfficialTitleVerified=false }));
                return 0;
            }
            if(args.Length==8 && args[0]=="--capture" && args[2]=="--selector" && args[4]=="--out" && args[6]=="--seconds")
                return NativeSession.Capture(args[1],Int32.Parse(args[3],CultureInfo.InvariantCulture),args[5],
                                             Int32.Parse(args[7],CultureInfo.InvariantCulture));
            if(args.Length==10 && args[0]=="--capture-control" && args[2]=="--selector" && args[4]=="--out" &&
               args[6]=="--seconds" && args[8]=="--speed" && args[9]=="unlimited")
                return NativeSession.Capture(args[1],Int32.Parse(args[3],CultureInfo.InvariantCulture),args[5],
                                             Int32.Parse(args[7],CultureInfo.InvariantCulture),true,true);
            if(args.Length==8 && args[0]=="--prepare" && args[2]=="--selector" && args[4]=="--out" && args[6]=="--seconds")
                return NativeSession.Prepare(args[1],Int32.Parse(args[3],CultureInfo.InvariantCulture),args[5],
                                             Int32.Parse(args[7],CultureInfo.InvariantCulture));
            if(args.Length==10 && args[0]=="--prepare" && args[2]=="--selector" && args[4]=="--out" &&
               args[6]=="--seconds" && args[8]=="--speed" && args[9]=="unlimited")
                return NativeSession.Prepare(args[1],Int32.Parse(args[3],CultureInfo.InvariantCulture),args[5],
                                             Int32.Parse(args[7],CultureInfo.InvariantCulture),true);
            if(args.Length==12 && args[0]=="--prepare-reuse-control" && args[2]=="--selector" && args[4]=="--out" &&
               args[6]=="--seconds" && args[8]=="--control" && args[10]=="--speed" && args[11]=="unlimited")
                return NativeSession.Prepare(args[1],Int32.Parse(args[3],CultureInfo.InvariantCulture),args[5],
                    Int32.Parse(args[7],CultureInfo.InvariantCulture),true,null,args[9]);
            if(args.Length>=6 && args[0]=="--batch" && args[2]=="--out" && args[4]=="--seconds") {
                string selectors=null,reuse=null; bool unlimited=false,reuseOnly=false;
                for(int i=6;i<args.Length;i+=2) {
                    if(i+1>=args.Length) throw new ArgumentException("Missing batch option.");
                    if(args[i]=="--selectors" && selectors==null) selectors=args[i+1];
                    else if(args[i]=="--reuse" && reuse==null) reuse=args[i+1];
                    else if(args[i]=="--reuse-only" && args[i+1]=="yes" && !reuseOnly) reuseOnly=true;
                    else if(args[i]=="--speed" && args[i+1]=="unlimited" && !unlimited) unlimited=true;
                    else throw new ArgumentException("Unknown batch option.");
                }
                if(reuseOnly && String.IsNullOrWhiteSpace(reuse)) throw new ArgumentException("Reuse-only requires a proof index.");
                return NativeSession.Batch(args[1],args[3],Int32.Parse(args[5],CultureInfo.InvariantCulture),selectors,unlimited,reuse,reuseOnly);
            }
            if(args.Length>=6 && args[0]=="--batch-export" && args[2]=="--out" && args[4]=="--seconds") {
                string selectors=null,format="flac",titleLanguage="kanji",artist=null,album=null,genre=null,cover=null,reuse=null,composer=null;
                bool unlimited=false,reuseOnly=false,allowUnconfirmed=false;
                double loops=2,minutes=0,fade=0; int workers=2;
                var seen=new HashSet<string>();
                for(int i=6;i<args.Length;i+=2) {
                    if(i+1>=args.Length || !seen.Add(args[i])) throw new ArgumentException("Invalid batch-export options.");
                    switch(args[i]) {
                        case "--selectors": selectors=args[i+1]; break;
                        case "--speed": if(args[i+1]!="unlimited") throw new ArgumentException("Unknown speed."); unlimited=true; break;
                        case "--format": format=args[i+1]; break;
                        case "--loops": loops=Double.Parse(args[i+1],CultureInfo.InvariantCulture); break;
                        case "--target-minutes": minutes=Double.Parse(args[i+1],CultureInfo.InvariantCulture); break;
                        case "--fade": fade=Double.Parse(args[i+1],CultureInfo.InvariantCulture); break;
                        case "--workers": workers=Int32.Parse(args[i+1],CultureInfo.InvariantCulture); break;
                        case "--title-language": titleLanguage=args[i+1]; break;
                        case "--artist": artist=args[i+1]; break;
                        case "--album": album=args[i+1]; break;
                        case "--genre": genre=args[i+1]; break;
                        case "--composer": composer=args[i+1]; break;
                        case "--cover": cover=args[i+1]; break;
                        case "--reuse": reuse=args[i+1]; break;
                        case "--reuse-only": if(args[i+1]!="yes") throw new ArgumentException("Expected yes."); reuseOnly=true; break;
                        case "--allow-unconfirmed": if(args[i+1]!="yes") throw new ArgumentException("Expected yes."); allowUnconfirmed=true; break;
                        default: throw new ArgumentException("Unknown batch-export option.");
                    }
                }
                return NativeSession.BatchExport(args[1],args[3],Int32.Parse(args[5],CultureInfo.InvariantCulture),
                    selectors,unlimited,format,loops,minutes,fade,workers,titleLanguage,artist,album,genre,cover,reuse,reuseOnly,allowUnconfirmed,composer);
            }
            if(args.Length==7 && args[0]=="--assess" && args[2]=="--positive" && args[4]=="--control")
                return NativeBoundaryReview.Create(Int32.Parse(args[1],CultureInfo.InvariantCulture),args[3],args[5],args[6]);
            if(args.Length==7 && args[0]=="--assess-anchor" && args[2]=="--positive" && args[4]=="--control")
                return NativeBoundaryReview.Anchor.Create(Int32.Parse(args[1],CultureInfo.InvariantCulture),args[3],args[5],args[6]);
            if(args.Length==7 && args[0]=="--assess-marker" && args[2]=="--positive" && args[4]=="--control")
                return NativeBoundaryReview.Anchor.CreateMarker(Int32.Parse(args[1],CultureInfo.InvariantCulture),args[3],args[5],args[6]);
            if(args.Length==7 && args[0]=="--assess-exact" && args[2]=="--positive" && args[4]=="--control")
                return NativeBoundaryReview.Anchor.CreateExact(Int32.Parse(args[1],CultureInfo.InvariantCulture),args[3],args[5],args[6]);
            if(args.Length==7 && args[0]=="--assess-aligned" && args[2]=="--positive" && args[4]=="--control")
                return NativeBoundaryReview.Anchor.CreateAligned(Int32.Parse(args[1],CultureInfo.InvariantCulture),args[3],args[5],args[6]);
            if(args.Length==7 && args[0]=="--assess-grid" && args[2]=="--positive" && args[4]=="--control")
                return NativeBoundaryReview.Anchor.CreateGrid(Int32.Parse(args[1],CultureInfo.InvariantCulture),args[3],args[5],args[6]);
            if(args.Length==7 && args[0]=="--assess-onset" && args[2]=="--positive" && args[4]=="--control")
                return NativeBoundaryReview.Anchor.CreateOnset(Int32.Parse(args[1],CultureInfo.InvariantCulture),args[3],args[5],args[6]);
            if(args.Length==7 && args[0]=="--assess-local" && args[2]=="--positive" && args[4]=="--control")
                return NativeBoundaryReview.Anchor.CreateLocal(Int32.Parse(args[1],CultureInfo.InvariantCulture),args[3],args[5],args[6]);
            if(args.Length==7 && args[0]=="--assess-voice-local" && args[2]=="--positive" && args[4]=="--control")
                return NativeBoundaryReview.Anchor.CreateLocal(Int32.Parse(args[1],CultureInfo.InvariantCulture),args[3],args[5],args[6],true);
            if(args.Length==7 && args[0]=="--assess-oneshot" && args[2]=="--positive" && args[4]=="--control")
                return NativeBoundaryReview.OneShot.Create(Int32.Parse(args[1],CultureInfo.InvariantCulture),args[3],args[5],args[6]);
            Console.WriteLine("AdventureNativeReview --list | --check <expanded-Wii>");
            Console.WriteLine("--dma-prepare|--dma-prepare-marker <expanded-Wii> <selector> <new-dir>");
            Console.WriteLine("--dma-prepare-direct|--dma-prepare-direct-marker <expanded-Wii> <selector> <new-dir>");
            Console.WriteLine("--dma-prepare-batch-direct <expanded-Wii> <new-dir> all|<selectors> [--allow-marker]");
            Console.WriteLine("--check-direct-route <positive-capture-dir>");
            Console.WriteLine("--dma-prepare-batch <expanded-Wii> <new-dir> all|<selectors> [--allow-marker]");
            Console.WriteLine("--review-dma-batch <batch-dir> [--allow-marker]");
            Console.WriteLine("--audit-dma-continuity <capture-dir> --out <new-json>");
            Console.WriteLine("--probe-continuity <expanded-Wii> --selector <index> --out <new-dir> [--mute]");
            Console.WriteLine("--audit-logical-clock <probe-dir> --out <new-json>");
            Console.WriteLine("--audit-dma-control <selected-probe-dir> <muted-probe-dir> --out <new-json>");
            Console.WriteLine("--audit-sequence <review-index> --out <new-json> [--selector <index>]");
            Console.WriteLine("--capture|--prepare <expanded-Wii> --selector <index> --out <new-dir> --seconds <85..900> [--speed unlimited]");
            Console.WriteLine("--batch|--batch-export <expanded-Wii> --out <new-dir> --seconds <85..900> [--selectors 1,2] [--reuse <index> --reuse-only yes]");
            Console.WriteLine("Batch export options: --format wav|flac|mp3|alac --loops <n> --target-minutes <n> --fade <seconds> --workers <1..4> --title-language kanji|kana [--allow-unconfirmed yes]");
            Console.WriteLine("--assess|--assess-anchor|--assess-marker|--assess-exact|--assess-aligned|--assess-local|--assess-voice-local|--assess-grid|--assess-onset|--assess-oneshot <selector> --positive <dir> --control <dir> <new-json>");
            return args.Length==0?0:2;
        } catch(Exception e) { Console.Error.WriteLine(e.Message); return 1; }
    }
}
public sealed class NativeCaptureForm : Form {
    readonly TextBox wii=new TextBox(), output=new TextBox();
    readonly ComboBox selector=new ComboBox();
    readonly NumericUpDown seconds=new NumericUpDown { Minimum=85,Maximum=900,Value=180 };
    readonly Button start=new Button(), stop=new Button(), add=new Button(), audit=new Button(), busAudit=new Button(), trackAudit=new Button(), markerAudit=new Button(), joinAudit=new Button(), voiceAudit=new Button(), controlAudit=new Button(), terminalAudit=new Button(), batchAudit=new Button(), renderAudit=new Button(), loopTargets=new Button(), continuity=new Button();
    readonly Label status=new Label();
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer { Interval=300 };
    readonly Action<string,string,string> import;
    Process worker; bool stopping, auditing; string currentOutput, currentKey, auditOutput;
    static readonly string[][] Words={
        new[]{"ネイティブ診断（嵐）","Native review (Storm)","네이티브 검토 (폭풍)","原生诊断（嵐）","原生診斷（嵐）"},
        new[]{"展開済み Wii フォルダ","Expanded Wii folder","펼친 Wii 폴더","已展开 Wii 文件夹","已展開 Wii 資料夾"},
        new[]{"新規出力フォルダ","New output folder","새 출력 폴더","新输出文件夹","新輸出資料夾"},
        new[]{"セレクター","Selector","선택자","选择器","選擇器"},
        new[]{"秒数","Seconds","초","秒数","秒數"},
        new[]{"参照","Browse","찾기","浏览","瀏覽"},
        new[]{"診断開始","Start review","검토 시작","开始诊断","開始診斷"},
        new[]{"停止","Stop","중지","停止","停止"},
        new[]{"WAV を一覧へ","Add WAV to list","WAV 목록에 추가","添加 WAV 到列表","加入 WAV 至清單"},
        new[]{"実音声と無音対照を順に実行します。使用場面は別途確認が必要です。","Runs audio and muted control in sequence. Scene use needs separate verification.","실제 음성과 무음 대조를 순서대로 실행합니다. 장면은 별도 확인이 필요합니다.","依次运行音频和静音对照。场景需单独确认。","依序執行音訊和靜音對照。場景需另行確認。"},
        new[]{"既存診断の反復照合","Audit existing repeats","기존 반복 검토","核查已有循环","核查已有循環"},
        new[]{"既存の診断索引を選択","Select existing review index","기존 검토 색인 선택","选择已有诊断索引","選擇已有診斷索引"},
        new[]{"新規の照合結果 JSON","New audit JSON","새 검토 JSON","新建核查 JSON","新增核查 JSON"},
        new[]{"バス寄与を照合","Audit bus contributions","버스 기여 검토","核查总线贡献","核查匯流排貢獻"},
        new[]{"バス診断フォルダを選択","Select bus diagnostic folder","버스 진단 폴더 선택","选择总线诊断文件夹","選擇匯流排診斷資料夾"},
        new[]{"トラック戻りを照合","Audit track returns","트랙 반복 검토","核查音轨返回","核查音軌返回"},
        new[]{"全トラックの時刻を照合","Audit track markers","전체 트랙 시각 검토","核查全部音轨标记","核查全部音軌標記"},
        new[]{"接続波形を照合","Audit boundary continuity","경계 연속성 검토","核查接点波形","核查接點波形"},
        new[]{"発音位置を照合","Audit voice anchors","발음 위치 검토","核查发声位置","核查發聲位置"},
        new[]{"無音対照を照合","Audit muted control","무음 대조 검토","核查静音对照","核查靜音對照"},
        new[]{"終端を照合","Audit terminal","종료 검토","核查终止","核查終止"},
        new[]{"正の診断フォルダを選択","Select positive diagnostic folder","양성 진단 폴더 선택","选择正向诊断文件夹","選擇正向診斷資料夾"},
        new[]{"無音対照フォルダを選択","Select muted control folder","무음 대조 폴더 선택","选择静音对照文件夹","選擇靜音對照資料夾"}
    };
    static string W(int i) { return Words[i][AdventureUnified.Language.Current]; }
    public static string Caption { get { return W(0); } }
    public static Process StartAudit(string index,string destination) {
        if(File.Exists(destination) || Directory.Exists(destination)) throw new IOException("Output already exists.");
        var p=Process.Start(new ProcessStartInfo(Path.Combine(NativeSession.Root,"AdventureNativeReview.exe"),
            "--audit-sequence "+NativeSession.Quote(index)+" --out "+NativeSession.Quote(destination))
            { UseShellExecute=false,CreateNoWindow=true });
        try { p.PriorityClass=ProcessPriorityClass.BelowNormal; } catch(System.ComponentModel.Win32Exception) {} catch(InvalidOperationException) {}
        return p;
    }
    public int DiagnosticSelectorCount { get { return selector.Items.Count; } }
    sealed class Item {
        public int Index; public string Key;
        public override string ToString() { return Index.ToString("D2")+"  "+Key; }
    }
    public static void DiagnosticLogicalClock(string directory,string output) {
        LogicalClockReview.Write(directory,output);
    }
    public static void DiagnosticSampleAnchors(string directory,string source,string output) {
        SampleAnchorReview.Write(directory,source,output);
    }
    public NativeCaptureForm(Action<string,string,string> importAction) {
        import=importAction; Text=W(0); Size=new Size(900,400); MinimumSize=new Size(700,360);
        StartPosition=FormStartPosition.CenterParent;
        TableLayoutPanel p=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=3,RowCount=7,Padding=new Padding(10) };
        p.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,150)); p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        p.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,90)); Controls.Add(p);
        for(int i=0;i<2;i++) {
            TextBox box=i==0?wii:output; p.Controls.Add(new Label { Text=W(i+1),Dock=DockStyle.Fill },0,i);
            box.Dock=DockStyle.Fill; p.Controls.Add(box,1,i);
            Button browse=new Button { Text=W(5),Dock=DockStyle.Fill }; p.Controls.Add(browse,2,i);
            browse.Click+=delegate {
                using(FolderBrowserDialog d=new FolderBrowserDialog()) if(d.ShowDialog(this)==DialogResult.OK)
                    box.Text=box==output?Path.Combine(d.SelectedPath,"native-"+Guid.NewGuid().ToString("N")):d.SelectedPath;
            };
        }
        p.Controls.Add(new Label { Text=W(3) },0,2); selector.DropDownStyle=ComboBoxStyle.DropDownList; selector.Dock=DockStyle.Fill;
        p.Controls.Add(selector,1,2); p.Controls.Add(new Label { Text=W(4) },0,3); p.Controls.Add(seconds,1,3);
        foreach(var kv in NativeSession.Identities().OrderBy(x=>Int32.Parse(x.Key,CultureInfo.InvariantCulture)))
            selector.Items.Add(new Item { Index=Int32.Parse(kv.Key,CultureInfo.InvariantCulture),Key=kv.Value.key });
        selector.SelectedIndex=0;
        Label note=new Label { Text=W(9),AutoSize=true }; p.Controls.Add(note,0,4); p.SetColumnSpan(note,3);
        FlowLayoutPanel buttons=new FlowLayoutPanel { Dock=DockStyle.Fill,AutoSize=true };
        start.Text=W(6); stop.Text=W(7); add.Text=W(8); stop.Enabled=add.Enabled=false;
        audit.Text=W(10); audit.AutoSize=true;
        busAudit.Text=W(13); busAudit.AutoSize=true;
        trackAudit.Text=W(15); trackAudit.AutoSize=true;
        markerAudit.Text=W(16); markerAudit.AutoSize=true;
        joinAudit.Text=W(17); joinAudit.AutoSize=true;
        voiceAudit.Text=W(18); voiceAudit.AutoSize=true;
        controlAudit.Text=W(19); controlAudit.AutoSize=true;
        terminalAudit.Text=W(20); terminalAudit.AutoSize=true;
        batchAudit.Text=AdventureUnified.Language.Current==0?"30曲の照合一覧":new[]{"","30-selector review","30개 선택자 검토","30项核查列表","30項核查清單"}[AdventureUnified.Language.Current]; batchAudit.AutoSize=true;
        renderAudit.Text=new[]{"発音適用を照合","Audit render timing","렌더 시각 검토","核查渲染时刻","核查算繪時刻"}[AdventureUnified.Language.Current]; renderAudit.AutoSize=true;
        loopTargets.Text=new[]{"ループ復帰先を照合","Audit loop targets","루프 복귀 대상 검토","核查循环返回地址","核查循環返回位址"}[AdventureUnified.Language.Current]; loopTargets.AutoSize=true;
        continuity.Text=new[]{"ループ波形を観測","Observe loop waveform","루프 파형 관측","观察循环波形","觀察循環波形"}[AdventureUnified.Language.Current];
        continuity.AutoSize=true;
        buttons.Controls.AddRange(new Control[]{start,stop,add,audit,busAudit,trackAudit,markerAudit,joinAudit,voiceAudit,controlAudit,terminalAudit,batchAudit,renderAudit,loopTargets,continuity}); p.Controls.Add(buttons,0,5); p.SetColumnSpan(buttons,3);
        status.Dock=DockStyle.Fill; p.Controls.Add(status,0,6); p.SetColumnSpan(status,3);
        continuity.Click+=delegate {
            try {
                if(String.IsNullOrWhiteSpace(wii.Text) || String.IsNullOrWhiteSpace(output.Text) || selector.SelectedItem==null)
                    throw new InvalidDataException(W(1)+" / "+W(2));
                int index=((Item)selector.SelectedItem).Index;
                if(index==15 || index==16) throw new InvalidDataException("This selector has no loop observation plan.");
                auditOutput=Path.GetFullPath(output.Text); currentOutput=null;
                if(Directory.Exists(auditOutput) || File.Exists(auditOutput)) throw new IOException("Output already exists.");
                string a="--probe-continuity "+NativeSession.Quote(wii.Text)+" --selector "+index.ToString(CultureInfo.InvariantCulture)+
                    " --out "+NativeSession.Quote(auditOutput);
                worker=Process.Start(new ProcessStartInfo(Path.Combine(NativeSession.Root,"AdventureNativeReview.exe"),a)
                    { UseShellExecute=false,CreateNoWindow=true });
                stopping=false; auditing=true;
                start.Enabled=add.Enabled=audit.Enabled=busAudit.Enabled=trackAudit.Enabled=markerAudit.Enabled=
                    joinAudit.Enabled=voiceAudit.Enabled=controlAudit.Enabled=terminalAudit.Enabled=batchAudit.Enabled=
                    renderAudit.Enabled=loopTargets.Enabled=continuity.Enabled=false;
                stop.Enabled=true; timer.Start(); status.Text=continuity.Text;
            } catch(Exception e) { status.Text=e.Message; }
        };
        start.Click+=delegate {
            try {
                if(String.IsNullOrWhiteSpace(wii.Text) || String.IsNullOrWhiteSpace(output.Text)) throw new InvalidDataException(W(1)+" / "+W(2));
                currentOutput=Path.GetFullPath(output.Text); currentKey=((Item)selector.SelectedItem).Key;
                if(Directory.Exists(currentOutput) || File.Exists(currentOutput)) throw new IOException("Output already exists.");
                string exe=Path.Combine(NativeSession.Root,"AdventureNativeReview.exe");
                string a="--prepare "+NativeSession.Quote(wii.Text)+" --selector "+((Item)selector.SelectedItem).Index+
                    " --out "+NativeSession.Quote(output.Text)+" --seconds "+seconds.Value;
                worker=Process.Start(new ProcessStartInfo(exe,a) { UseShellExecute=false,CreateNoWindow=true });
                stopping=auditing=false; start.Enabled=add.Enabled=audit.Enabled=busAudit.Enabled=trackAudit.Enabled=markerAudit.Enabled=joinAudit.Enabled=voiceAudit.Enabled=controlAudit.Enabled=terminalAudit.Enabled=batchAudit.Enabled=renderAudit.Enabled=loopTargets.Enabled=continuity.Enabled=false; stop.Enabled=true; timer.Start();
            } catch(Exception e) { status.Text=e.Message; }
        };
        audit.Click+=delegate {
            try {
                using(FolderBrowserDialog d=new FolderBrowserDialog()) {
                    d.Description=W(11); if(d.ShowDialog(this)!=DialogResult.OK) return;
                    using(SaveFileDialog s=new SaveFileDialog()) {
                        s.Title=W(12); s.Filter="JSON (*.json)|*.json"; s.DefaultExt="json";
                        s.OverwritePrompt=false; if(s.ShowDialog(this)!=DialogResult.OK) return;
                        auditOutput=Path.GetFullPath(s.FileName);
                        if(File.Exists(auditOutput) || Directory.Exists(auditOutput)) throw new IOException("Output already exists.");
                        worker=StartAudit(d.SelectedPath,auditOutput);
                        stopping=false; auditing=true; start.Enabled=add.Enabled=audit.Enabled=busAudit.Enabled=trackAudit.Enabled=markerAudit.Enabled=joinAudit.Enabled=voiceAudit.Enabled=controlAudit.Enabled=terminalAudit.Enabled=batchAudit.Enabled=renderAudit.Enabled=loopTargets.Enabled=continuity.Enabled=false; stop.Enabled=true; timer.Start();
                        status.Text=W(10);
                    }
                }
            } catch(Exception e) { status.Text=e.Message; }
        };
        busAudit.Click+=delegate {
            try {
                using(FolderBrowserDialog d=new FolderBrowserDialog()) {
                    d.Description=W(14); if(d.ShowDialog(this)!=DialogResult.OK) return;
                    using(SaveFileDialog s=new SaveFileDialog()) {
                        s.Title=W(12); s.Filter="JSON (*.json)|*.json"; s.DefaultExt="json";
                        s.OverwritePrompt=false; if(s.ShowDialog(this)!=DialogResult.OK) return;
                        BusAccountingReview.Write(d.SelectedPath,s.FileName);
                        status.Text=W(13)+" · "+s.FileName;
                    }
                }
            } catch(Exception e) { status.Text=e.Message; }
        };
        trackAudit.Click+=delegate {
            try {
                using(FolderBrowserDialog d=new FolderBrowserDialog()) {
                    d.Description=W(14); if(d.ShowDialog(this)!=DialogResult.OK) return;
                    using(SaveFileDialog s=new SaveFileDialog()) {
                        s.Title=W(12); s.Filter="JSON (*.json)|*.json"; s.DefaultExt="json";
                        s.OverwritePrompt=false; if(s.ShowDialog(this)!=DialogResult.OK) return;
                        TrackLoopReview.Write(d.SelectedPath,s.FileName);
                        status.Text=W(15)+" · "+s.FileName;
                    }
                }
            } catch(Exception e) { status.Text=e.Message; }
        };
        markerAudit.Click+=delegate {
            try {
                using(FolderBrowserDialog d=new FolderBrowserDialog()) {
                    d.Description=W(14); if(d.ShowDialog(this)!=DialogResult.OK) return;
                    using(SaveFileDialog s=new SaveFileDialog()) {
                        s.Title=W(12); s.Filter="JSON (*.json)|*.json"; s.DefaultExt="json";
                        s.OverwritePrompt=false; if(s.ShowDialog(this)!=DialogResult.OK) return;
                        MarkerReview.Write(d.SelectedPath,s.FileName);
                        status.Text=W(16)+" · "+s.FileName;
                    }
                }
            } catch(Exception e) { status.Text=e.Message; }
        };
        joinAudit.Click+=delegate {
            try {
                using(FolderBrowserDialog d=new FolderBrowserDialog()) {
                    d.Description=W(14); if(d.ShowDialog(this)!=DialogResult.OK) return;
                    using(SaveFileDialog s=new SaveFileDialog()) {
                        s.Title=W(12); s.Filter="JSON (*.json)|*.json"; s.DefaultExt="json";
                        s.OverwritePrompt=false; if(s.ShowDialog(this)!=DialogResult.OK) return;
                        BoundaryContinuityReview.Write(d.SelectedPath,s.FileName);
                        status.Text=W(17)+" · "+s.FileName;
                    }
                }
            } catch(Exception e) { status.Text=e.Message; }
        };
        voiceAudit.Click+=delegate {
            try {
                using(FolderBrowserDialog d=new FolderBrowserDialog()) {
                    d.Description=W(14); if(d.ShowDialog(this)!=DialogResult.OK) return;
                    using(SaveFileDialog s=new SaveFileDialog()) {
                        s.Title=W(12); s.Filter="JSON (*.json)|*.json"; s.DefaultExt="json";
                        s.OverwritePrompt=false; if(s.ShowDialog(this)!=DialogResult.OK) return;
                        VoiceAnchorReview.Write(d.SelectedPath,s.FileName);
                        status.Text=W(18)+" · "+s.FileName;
                    }
                }
            } catch(Exception e) { status.Text=e.Message; }
        };
        controlAudit.Click+=delegate { ReviewControlOrTerminal(true); };
        terminalAudit.Click+=delegate { ReviewControlOrTerminal(false); };
        loopTargets.Click+=delegate {
            try {
                using(FolderBrowserDialog d=new FolderBrowserDialog()) {
                    d.Description=W(14); if(d.ShowDialog(this)!=DialogResult.OK) return;
                    using(SaveFileDialog s=new SaveFileDialog()) {
                        s.Title=W(12); s.Filter="JSON (*.json)|*.json"; s.DefaultExt="json";
                        s.OverwritePrompt=false; if(s.ShowDialog(this)!=DialogResult.OK) return;
                        if(LogicalClockReview.IsClock(d.SelectedPath)) {
                            DiagnosticLogicalClock(d.SelectedPath,s.FileName);
                        } else if(SampleAnchorReview.IsFirst(d.SelectedPath)) {
                            using(OpenFileDialog source=new OpenFileDialog()) {
                                source.Filter="SMD (*.smd)|*.smd|All files (*.*)|*.*";
                                if(source.ShowDialog(this)!=DialogResult.OK) return;
                                DiagnosticSampleAnchors(d.SelectedPath,source.FileName,s.FileName);
                            }
                        } else LoopTargetReview.Write(d.SelectedPath,s.FileName);
                        status.Text=W(18)+" · "+s.FileName;
                    }
                }
            } catch(Exception e) { status.Text=e.Message; }
        };
        renderAudit.Click+=delegate {
            try {
                using(FolderBrowserDialog d=new FolderBrowserDialog()) {
                    d.Description=W(14); if(d.ShowDialog(this)!=DialogResult.OK) return;
                    using(SaveFileDialog s=new SaveFileDialog()) {
                        s.Title=W(12); s.Filter="JSON (*.json)|*.json"; s.DefaultExt="json";
                        s.OverwritePrompt=false; if(s.ShowDialog(this)!=DialogResult.OK) return;
                        RenderEvidenceReview.Write(d.SelectedPath,s.FileName);
                        status.Text=W(18)+" · "+s.FileName;
                    }
                }
            } catch(Exception e) { status.Text=e.Message; }
        };
        batchAudit.Click+=delegate {
            try {
                using(var form=new BatchEvidenceForm(Path.Combine(NativeSession.Root,"validation","v22-batch-summary.json"))) form.ShowDialog(this);
            } catch(Exception e) { status.Text=e.Message; }
        };
        stop.Click+=delegate { stopping=true; };
        timer.Tick+=delegate {
            if(worker==null) return;
            if(stopping) {
                try { using(EventWaitHandle signal=EventWaitHandle.OpenExisting(NativeSession.StopName(worker.Id))) signal.Set(); }
                catch(WaitHandleCannotBeOpenedException) {}
            }
            if(!worker.HasExited) return;
            timer.Stop(); int code=worker.ExitCode; worker.Dispose(); worker=null;
            start.Enabled=audit.Enabled=busAudit.Enabled=trackAudit.Enabled=markerAudit.Enabled=joinAudit.Enabled=voiceAudit.Enabled=controlAudit.Enabled=terminalAudit.Enabled=batchAudit.Enabled=renderAudit.Enabled=loopTargets.Enabled=continuity.Enabled=true; stop.Enabled=false;
            string completedOutput=auditing?auditOutput:currentOutput;
            add.Enabled=(auditing || code==0) && currentOutput!=null && File.Exists(Path.Combine(currentOutput,"positive","owned.wav"));
            auditing=false;
            status.Text="Exit "+code+" · "+completedOutput;
        };
        add.Click+=delegate {
            try { import(Path.Combine(currentOutput,"positive","owned.wav"),currentKey,
                         ReviewPath(currentOutput)); Close(); }
            catch(Exception e) { status.Text=e.Message; }
        };
        FormClosing+=delegate(object s,FormClosingEventArgs e) { if(worker!=null) { stopping=true; e.Cancel=true; } };
    }
    void ReviewControlOrTerminal(bool control) {
        try {
            string first, second=null;
            using(FolderBrowserDialog d=new FolderBrowserDialog()) {
                d.Description=control?W(21):W(14); if(d.ShowDialog(this)!=DialogResult.OK) return; first=d.SelectedPath;
            }
            if(control) using(FolderBrowserDialog d=new FolderBrowserDialog()) {
                d.Description=W(22); if(d.ShowDialog(this)!=DialogResult.OK) return; second=d.SelectedPath;
            }
            using(SaveFileDialog s=new SaveFileDialog()) {
                s.Title=W(12); s.Filter="JSON (*.json)|*.json"; s.DefaultExt="json"; s.OverwritePrompt=false;
                if(s.ShowDialog(this)!=DialogResult.OK) return;
                if(control) BusControlReview.Write(first,second,s.FileName);
                else TerminalAccountingReview.Write(first,s.FileName);
                status.Text=W(control?19:20)+" · "+s.FileName;
            }
        } catch(Exception e) { status.Text=e.Message; }
    }
    static bool PassedLoopProof(string dir) {
        var json=new JavaScriptSerializer();
        var p=json.Deserialize<NativeLoopProof>(File.ReadAllText(Path.Combine(dir,"boundary-review.json")));
        return p!=null && p.Passed;
    }
    static string ReviewPath(string dir) {
        string exact=Path.Combine(dir,"exact-review.json");
        if(File.Exists(exact)) {
            var p=new JavaScriptSerializer().Deserialize<NativeLoopProof>(File.ReadAllText(exact));
            if(p!=null && p.Passed) return exact;
        }
        string aligned=Path.Combine(dir,"aligned-review.json");
        if(File.Exists(aligned)) {
            var p=new JavaScriptSerializer().Deserialize<NativeLoopProof>(File.ReadAllText(aligned));
            if(p!=null && p.Passed) return aligned;
        }
        string local=Path.Combine(dir,"local-review.json");
        if(File.Exists(local)) {
            var p=new JavaScriptSerializer().Deserialize<NativeLoopProof>(File.ReadAllText(local));
            if(p!=null && p.Passed) return local;
        }
        string grid=Path.Combine(dir,"grid-review.json");
        if(File.Exists(grid)) {
            var p=new JavaScriptSerializer().Deserialize<NativeLoopProof>(File.ReadAllText(grid));
            if(p!=null && p.Passed) return grid;
        }
        string onset=Path.Combine(dir,"onset-review.json");
        if(File.Exists(onset)) {
            var p=new JavaScriptSerializer().Deserialize<NativeLoopProof>(File.ReadAllText(onset));
            if(p!=null && p.Passed) return onset;
        }
        string anchor=Path.Combine(dir,"anchor-review.json");
        if(File.Exists(anchor)) {
            var p=new JavaScriptSerializer().Deserialize<NativeLoopProof>(File.ReadAllText(anchor));
            if(p!=null && p.Passed) return anchor;
        }
        return PassedLoopProof(dir)?Path.Combine(dir,"boundary-review.json"):Path.Combine(dir,"oneshot-review.json");
    }
}
}
