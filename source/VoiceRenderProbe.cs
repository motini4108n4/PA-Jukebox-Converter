// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using AdventureExport;
using AdventureReview;

namespace AdventureNativeReview {
public static class VoiceRenderProbe {
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    static void Require(bool ok,string message) { EvidenceReviewIO.Require(ok,message); }
    static Dictionary<string,object> Obj(object value) {
        var row=value as Dictionary<string,object>;
        Require(row!=null,"Invalid native voice evidence."); return row;
    }
    public static int Stop(int pid) {
        if(pid<=0) return 2;
        try {
            using(var signal=EventWaitHandle.OpenExisting(NativeSession.StopName(pid))) signal.Set();
            return 0;
        } catch(WaitHandleCannotBeOpenedException) { return 1; }
    }
    public static void Audit(string summary,string output) {
        var root=EvidenceReviewIO.Read(summary);
        var voices=Obj(root["voice_render_all"]); var dma=Obj(root["native_cycle_pcm"]);
        var tracks=voices["tracks"] as IList;
        long count=EvidenceReviewIO.N(root,"tracks"), period=EvidenceReviewIO.N(voices,"period");
        Require(count>0 && count<=32 && tracks!=null && tracks.Count==count && period>0 && period%96==0,
            "Invalid native track geometry.");
        var ids=new HashSet<long>(); var rows=new List<object>();
        long different=0,equalPre=0,differentPre=0,incomplete=0,unmatched=0,unknown=0,ambiguous=0;
        foreach(object item in tracks) {
            var t=Obj(item); long id=EvidenceReviewIO.N(t,"track"), diff=EvidenceReviewIO.N(t,"different");
            long matched=EvidenceReviewIO.N(t,"matched"), exact=EvidenceReviewIO.N(t,"exact");
            long pe=EvidenceReviewIO.N(t,"premix_equal"), pd=EvidenceReviewIO.N(t,"premix_different");
            long pi=EvidenceReviewIO.N(t,"premix_incomplete"), un=EvidenceReviewIO.N(t,"nonzero_unmatched");
            long uk=EvidenceReviewIO.N(t,"unknown"), am=EvidenceReviewIO.N(t,"ambiguous");
            Require(id<count && ids.Add(id) && checked(exact+diff)==matched && checked(pe+pd+pi)==diff,
                "Inconsistent native voice counts.");
            checked { different+=diff; equalPre+=pe; differentPre+=pd; incomplete+=pi; unmatched+=un; unknown+=uk; ambiguous+=am; }
            rows.Add(new { Track=id, Matched=matched, DifferingContributions=diff, EqualPreMix=pe,
                DifferentPreMix=pd, IncompletePreMix=pi, NonzeroUnmatched=un, Unknown=uk, Ambiguous=am });
        }
        long blocks=EvidenceReviewIO.N(voices,"blocks"), dmaDiff=EvidenceReviewIO.N(dma,"different_channel_samples");
        bool complete=EvidenceReviewIO.B(voices,"complete") && blocks==period/96 &&
            EvidenceReviewIO.N(voices,"gaps")==0 && EvidenceReviewIO.N(voices,"overflow")==0;
        var report=new { Schema="adventure-native-voice-audit-v1", SummarySha256=EvidenceReviewIO.Hash(summary),
            PeriodFrames=period, ComparedBlocks=blocks, CompleteObservation=complete,
            DifferingContributions=different, EqualPreMix=equalPre, DifferentPreMix=differentPre,
            IncompletePreMix=incomplete, NonzeroUnmatched=unmatched, Unknown=unknown, Ambiguous=ambiguous,
            DifferentDmaChannelSamples=dmaDiff, DmaSampleExact=EvidenceReviewIO.B(dma,"sample_exact"),
            Tracks=rows, AuthenticatedCapture=false, CanonicalLoopVerified=false, FullIsolationVerified=false,
            Scope="Pre-mix comparison concerns matched native contributions only. This report cannot certify an authored loop or scene." };
        EvidenceReviewIO.Write(report,output,summary);
    }
    public static int Run(string wii,int selector,string destination) {
        string root=NativeSession.Root, resources=Path.Combine(root,"resources","native-review");
        if(selector==15 || selector==16 || !NativeSession.Identities().ContainsKey(selector.ToString(Inv)))
            throw new InvalidDataException("Unsupported selector.");
        string engine=Path.Combine(root,"runtime","AdventureRenderProbe.exe");
        string expected=File.ReadAllText(Path.Combine(resources,"render-probe.sha256")).Trim();
        if(!String.Equals(EvidenceReviewIO.Hash(engine),expected,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Native render probe hash mismatch.");
        wii=Path.GetFullPath(wii); destination=Path.GetFullPath(destination);
        if(Directory.Exists(destination) || File.Exists(destination) ||
            String.Equals(destination,wii,StringComparison.OrdinalIgnoreCase) ||
            destination.StartsWith(wii.TrimEnd('\\','/')+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a new output directory outside the input.");
        if(new DriveInfo(Path.GetPathRoot(destination)).AvailableFreeSpace<256L*1024*1024)
            throw new IOException("At least 256 MiB is required.");
        NativeSession.Check(wii);
        Directory.CreateDirectory(destination);
        string profile=Path.Combine(destination,"profile"), live=Path.Combine(destination,"live.txt");
        Directory.CreateDirectory(profile); File.WriteAllText(live,"1 0000",Encoding.ASCII);
        string stop=Path.Combine(destination,"engine.stop"), summary=Path.Combine(destination,"summary.json");
        string wave=Path.Combine(destination,"owned.wav"), progress=Path.Combine(destination,"progress.txt");
        string[] args={ "-p","headless","-v","Null","-a","HLE","-u",profile,"-n","000100015750414a",
            "--readonly-wii-content",wii,"--live-input",live,"--song-trace",Path.Combine(destination,"song.csv"),
            "--scene-trace",Path.Combine(destination,"scene.csv"),"-C","Dolphin.Core.EmulationSpeed=0.0",
            "-C","Dolphin.DSP.MuteOnDisabledSpeedLimit=False" };
        var si=new ProcessStartInfo(engine,String.Join(" ",args.Select(NativeSession.Quote).ToArray()));
        si.UseShellExecute=false; si.CreateNoWindow=true; si.RedirectStandardOutput=true; si.RedirectStandardError=true;
        foreach(string key in si.EnvironmentVariables.Keys.Cast<string>().Where(k=>k.StartsWith("ADVENTURE_",StringComparison.OrdinalIgnoreCase)).ToArray())
            si.EnvironmentVariables.Remove(key);
        si.EnvironmentVariables["ADVENTURE_V22_OWNED"]=wave;
        si.EnvironmentVariables["ADVENTURE_V31_SELECTOR"]=selector.ToString(Inv);
        si.EnvironmentVariables["ADVENTURE_V20_DISCOVERY"]=Path.Combine(destination,"discovery.csv");
        si.EnvironmentVariables["ADVENTURE_V43_BOUNDARY"]=Path.Combine(destination,"boundary-state.csv");
        si.EnvironmentVariables["ADVENTURE_V52_PROGRESS"]=progress;
        si.EnvironmentVariables["ADVENTURE_V52_REPORT"]=summary;
        si.EnvironmentVariables["ADVENTURE_V52_STOP"]=stop;
        si.EnvironmentVariables["ADVENTURE_DMA_CAPTURE"]=wave;
        si.EnvironmentVariables["ADVENTURE_DMA_DRY"]="1";
        var timer=Stopwatch.StartNew(); int next=36,token=1,code=-1; bool stopped=false;
        using(var cancel=new EventWaitHandle(false,EventResetMode.ManualReset,NativeSession.StopName(Process.GetCurrentProcess().Id)))
        using(var log=new StreamWriter(new FileStream(Path.Combine(destination,"process.log"),FileMode.CreateNew),Encoding.UTF8))
        using(var process=new Process()) {
            process.StartInfo=si;
            DataReceivedEventHandler write=delegate(object sender,DataReceivedEventArgs e) {
                if(e.Data!=null) lock(log) { log.WriteLine(e.Data); log.Flush(); }
            };
            process.OutputDataReceived+=write; process.ErrorDataReceived+=write;
            if(!process.Start()) throw new IOException("Native probe did not start.");
            try {
                try { process.PriorityClass=ProcessPriorityClass.BelowNormal; } catch(System.ComponentModel.Win32Exception) {}
                try { long mask=process.ProcessorAffinity.ToInt64(); if(mask!=0) process.ProcessorAffinity=new IntPtr(mask & -mask); }
                catch(System.ComponentModel.Win32Exception) {} catch(InvalidOperationException) {} catch(NotSupportedException) {}
                process.BeginOutputReadLine(); process.BeginErrorReadLine();
                while(!process.WaitForExit(100)) {
                    if(cancel.WaitOne(0) || timer.Elapsed.TotalSeconds>900) { stopped=true; break; }
                    if(File.Exists(summary)) break;
                    try {
                        long frame;
                        if(File.Exists(progress) && Int64.TryParse(File.ReadAllText(progress).Split(' ')[0],out frame) &&
                           next<75 && frame/32000.0>=next) {
                            File.WriteAllText(live,(++token).ToString(Inv)+" 0800",Encoding.ASCII); next+=3;
                        }
                    } catch(IOException) {}
                }
            } finally {
                if(!process.HasExited) {
                    using(var f=new FileStream(stop,FileMode.OpenOrCreate,FileAccess.Write,FileShare.Read)) {}
                    if(!process.WaitForExit(30000)) { process.Kill(); process.WaitForExit(); }
                } else process.WaitForExit();
                code=process.ExitCode;
            }
        }
        NativeSession.Check(wii);
        if(stopped) return 3;
        if(code!=0 || !File.Exists(summary) || !File.Exists(wave)) throw new IOException("Native probe failed; see process.log.");
        Audit(summary,Path.Combine(destination,"voice-audit.json"));
        return 0;
    }
}
}
