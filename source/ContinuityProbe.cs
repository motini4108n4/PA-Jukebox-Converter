// SPDX-License-Identifier: GPL-2.0-or-later
// Bounded, metadata-only observation of the native audio path.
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

namespace AdventureNativeReview {
public static class ContinuityProbe {
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer { MaxJsonLength=16000000 };
    static string Hash(string path) {
        using(var h=SHA256.Create()) using(var f=File.OpenRead(path))
            return BitConverter.ToString(h.ComputeHash(f)).Replace("-","").ToLowerInvariant();
    }
    static void WriteNew(string path,object value) {
        using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read))
        using(var w=new StreamWriter(f,new UTF8Encoding(false))) w.Write(Json.Serialize(value));
    }
    public static int Run(string wii,int selector,string destination,bool muted=false) {
        string root=NativeSession.Root;
        if(selector==15 || selector==16 || !NativeSession.Identities().ContainsKey(selector.ToString(Inv)))
            throw new InvalidDataException("This selector has no loop observation plan.");
        string resources=Path.Combine(root,"resources","native-review");
        string engine=Path.Combine(root,"runtime","AdventureContinuityHeadless.exe");
        string expected=File.ReadAllText(Path.Combine(resources,"native-continuity-engine.sha256")).Trim();
        if(!File.Exists(engine) || !String.Equals(Hash(engine),expected,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Continuity engine hash mismatch.");
        var plan=Json.Deserialize<Dictionary<string,object>>(File.ReadAllText(
            Path.Combine(resources,"continuity-plan.json"),Encoding.UTF8));
        if(!plan.ContainsKey("schema") || (string)plan["schema"]!="adventure-continuity-plan-v1")
            throw new InvalidDataException("Invalid observation plan.");
        var entries=Json.Deserialize<List<Dictionary<string,object>>>(Json.Serialize(plan["plan"]));
        var entry=entries.SingleOrDefault(e=>Convert.ToInt32(e["selector"],Inv)==selector);
        if(entry==null) throw new InvalidDataException("This selector has no loop observation plan.");
        int maximum=Convert.ToInt32(entry["selected_max"],Inv);
        if(maximum<85 || maximum>900) throw new InvalidDataException("Invalid observation limit.");
        wii=Path.GetFullPath(wii); destination=Path.GetFullPath(destination);
        string prefix=wii.TrimEnd('\\','/')+Path.DirectorySeparatorChar;
        if(destination.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) ||
           String.Equals(destination,wii,StringComparison.OrdinalIgnoreCase) ||
           Directory.Exists(destination) || File.Exists(destination))
            throw new IOException("Choose a new output directory outside the input.");
        NativeSession.Check(wii);
        Directory.CreateDirectory(destination);
        using(var f=new FileStream(Path.Combine(destination,"session.lock"),FileMode.CreateNew,FileAccess.Write,FileShare.None)) {}
        string profile=Path.Combine(destination,"profile"), live=Path.Combine(destination,"live.txt");
        Directory.CreateDirectory(profile); File.WriteAllText(live,"1 0000",Encoding.ASCII);
        string stopFile=Path.Combine(destination,"done.stop"), progress=Path.Combine(destination,"progress.txt");
        string summary=Path.Combine(destination,"summary.json");
        var args=new List<string>{ "-p","headless","-v","Null","-a","HLE","-u",profile,"-n","000100015750414a",
            "--readonly-wii-content",wii,"--live-input",live,"--song-trace",Path.Combine(destination,"song.csv"),
            "--scene-trace",Path.Combine(destination,"scene.csv"),"-C","Dolphin.Core.EmulationSpeed=0.0",
            "-C","Dolphin.DSP.MuteOnDisabledSpeedLimit=False","--capture",Path.Combine(destination,"unused-mix.wav"),
            "--capture-seconds","900","--stop-file",stopFile };
        var si=new ProcessStartInfo(engine,String.Join(" ",args.Select(NativeSession.Quote).ToArray()));
        si.UseShellExecute=false; si.CreateNoWindow=true; si.RedirectStandardOutput=true; si.RedirectStandardError=true;
        foreach(string key in si.EnvironmentVariables.Keys.Cast<string>().Where(k=>k.StartsWith("ADVENTURE_V",StringComparison.Ordinal)).ToArray())
            si.EnvironmentVariables.Remove(key);
        si.EnvironmentVariables["ADVENTURE_V22_OWNED"]=Path.Combine(destination,"unused.wav");
        si.EnvironmentVariables["ADVENTURE_V31_SELECTOR"]=selector.ToString(Inv);
        si.EnvironmentVariables["ADVENTURE_V43_BOUNDARY"]=Path.Combine(destination,"unused-boundary.csv");
        si.EnvironmentVariables["ADVENTURE_V52_PROGRESS"]=progress;
        si.EnvironmentVariables["ADVENTURE_V52_REPORT"]=summary;
        si.EnvironmentVariables["ADVENTURE_V52_STOP"]=stopFile;
        si.EnvironmentVariables["ADVENTURE_V20_DISCOVERY"]=Path.Combine(destination,"unused-discovery.csv");
        if(muted) si.EnvironmentVariables["ADVENTURE_V39_MUTE"]="1";
        bool cancelled=false; string reason="process_exit", error=null; int code=-1, next=36, token=1;
        double virtualSeconds=0; var elapsed=Stopwatch.StartNew();
        using(var stop=new EventWaitHandle(false,EventResetMode.ManualReset,NativeSession.StopName(Process.GetCurrentProcess().Id)))
        using(var log=new StreamWriter(new FileStream(Path.Combine(destination,"process.log"),FileMode.CreateNew,FileAccess.Write,FileShare.Read),Encoding.UTF8))
        using(var p=new Process()) {
            p.StartInfo=si;
            DataReceivedEventHandler write=delegate(object sender,DataReceivedEventArgs e) {
                if(e.Data!=null) lock(log) { log.WriteLine(e.Data); log.Flush(); }
            };
            p.OutputDataReceived+=write; p.ErrorDataReceived+=write;
            try {
                if(!p.Start()) throw new IOException("Native engine did not start.");
                try { p.PriorityClass=ProcessPriorityClass.BelowNormal; } catch(System.ComponentModel.Win32Exception) {}
                try {
                    long available=p.ProcessorAffinity.ToInt64();
                    if(available!=0) p.ProcessorAffinity=new IntPtr(available & -available);
                } catch(System.ComponentModel.Win32Exception) {} catch(InvalidOperationException) {}
                  catch(System.Security.SecurityException) {} catch(NotSupportedException) {}
                p.BeginOutputReadLine(); p.BeginErrorReadLine();
                while(!p.WaitForExit(100)) {
                    if(stop.WaitOne(0)) { cancelled=true; reason="cancelled"; break; }
                    if(File.Exists(summary)) { reason="summary"; break; }
                    try {
                        if(File.Exists(progress)) {
                            string first=File.ReadAllText(progress).Split(' ')[0]; long frame;
                            if(Int64.TryParse(first,out frame)) virtualSeconds=Math.Max(virtualSeconds,frame/32000.0);
                        }
                    } catch(IOException) {}
                    if(virtualSeconds>=maximum) { reason="virtual_limit"; break; }
                    if(elapsed.Elapsed.TotalSeconds>=900) { reason="wall_limit"; break; }
                    if(next<75 && virtualSeconds>=next) {
                        try { File.WriteAllText(live,(++token).ToString(Inv)+" 0800",Encoding.ASCII); next+=3; }
                        catch(IOException) {}
                    }
                }
                if(!p.HasExited) {
                    using(var f=new FileStream(stopFile,FileMode.OpenOrCreate,FileAccess.Write,FileShare.Read)) {}
                    if(!p.WaitForExit(30000)) { p.Kill(); p.WaitForExit(); }
                } else p.WaitForExit();
                code=p.ExitCode;
            } catch(Exception e) {
                error=e.Message;
                try { if(!p.HasExited) { p.Kill(); p.WaitForExit(); } } catch(InvalidOperationException) {}
            }
        }
        bool unchanged=false;
        try { NativeSession.Check(wii); unchanged=true; } catch(Exception e) { error=e.Message; }
        bool audio=File.Exists(Path.Combine(destination,"unused.wav")) || File.Exists(Path.Combine(destination,"unused-mix.wav"));
        bool validSummary=false;
        if(File.Exists(summary)) {
            try {
                var data=Json.Deserialize<Dictionary<string,object>>(File.ReadAllText(summary,Encoding.UTF8));
                validSummary=data!=null && data.ContainsKey("native_alignment") && data.ContainsKey("dma_levels") &&
                    data.ContainsKey("sequence_clock");
            } catch(Exception e) { error=e.Message; }
        }
        bool valid=validSummary && code==0 && unchanged && !audio && !cancelled && error==null;
        WriteNew(Path.Combine(destination,"run.json"),new { selector=selector,reason=reason,exit_code=code,
            virtual_seconds=virtualSeconds,summary_present=File.Exists(summary),summary_valid=valid,
            selected_muted=muted,audio_written=audio,input_unchanged=unchanged,engine_sha256=expected,
            forced_selection=true,full_isolation_verified=false,canonical_intro_verified=false,
            scene_verified=false,error=error });
        return valid?0:cancelled?3:1;
    }
}
}
