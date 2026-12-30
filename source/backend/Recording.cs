using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace AdventureExport {
public class RecordOptions {
    public string Exe { get; set; }
    public string Wad { get; set; }
    public string Directory { get; set; }
    public string Select { get; set; }
    public string Catalog { get; set; }
    public string SongId { get; set; }
    public string SceneSource { get; set; }
    public string SelectionMetadata { get; set; }
    public string Plan { get; set; }
    public int Seconds { get; set; }
    public bool Navigate { get; set; }
    public bool Trace { get; set; }
    public bool AxPcm { get; set; }
    public bool VideoProbe { get; set; }
    public bool CandidateCrop { get; set; }
    public RecordOptions() { Seconds=420; }
}
public class SongProfile {
    public string SongId { get; set; }
    public string Status { get; set; }
    public string Evidence { get; set; }
    public string Select { get; set; }
    public string Metadata { get; set; }
    public string TitleJa { get; set; }
    public string TitleStatus { get; set; }
    public string TitleEvidence { get; set; }
}
public class SelectionEntry {
    public string End { get; set; }
    public string Loop { get; set; }
    public int Looping { get; set; }
    public int Slot { get; set; }
}
public class SelectionManifest { public SelectionEntry[] Entries { get; set; } }
public class SongCatalog {
    public SongProfile[] Songs { get; set; }
    public static SongCatalog Load(string path) {
        SongCatalog c=new JavaScriptSerializer().Deserialize<SongCatalog>(File.ReadAllText(path,Encoding.UTF8));
        if(c==null || c.Songs==null || c.Songs.Any(s=>s==null || String.IsNullOrWhiteSpace(s.SongId)) ||
           c.Songs.Select(s=>s.SongId).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=c.Songs.Length)
            throw new InvalidDataException("Invalid or duplicate song IDs in catalog.");
        return c;
    }
    public static void Resolve(RecordOptions o,bool allowUnconfirmed) {
        if(String.IsNullOrWhiteSpace(o.SongId)) return;
        if(String.IsNullOrWhiteSpace(o.Catalog) || !String.IsNullOrWhiteSpace(o.Select)) throw new InvalidDataException("SongId requires Catalog and no direct Select.");
        SongProfile p=Load(o.Catalog).Songs.FirstOrDefault(s=>String.Equals(s.SongId,o.SongId,StringComparison.OrdinalIgnoreCase));
        if(p==null) throw new InvalidDataException("SongId is not in the supplied catalog.");
        if(String.IsNullOrWhiteSpace(p.Evidence) || (p.Status!="confirmed" && !(allowUnconfirmed && (p.Status=="inferred" || p.Status=="unconfirmed"))))
            throw new InvalidDataException("Song profile requires evidence and an allowed status.");
        if(String.IsNullOrWhiteSpace(p.Select)) throw new InvalidDataException("Song profile has no selection file.");
        o.Select=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(o.Catalog)),p.Select));
        if(!String.IsNullOrWhiteSpace(p.Metadata))
            o.SelectionMetadata=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(o.Catalog)),p.Metadata));
    }
}
public static class Recording {
    public static void ValidateSelection(RecordOptions o) {
        if(!o.Trace) throw new InvalidDataException("Selection validation requires an AX trace.");
        SelectionManifest manifest=new JavaScriptSerializer().Deserialize<SelectionManifest>(File.ReadAllText(o.SelectionMetadata,Encoding.UTF8));
        if(manifest==null || manifest.Entries==null || manifest.Entries.Length==0)
            throw new InvalidDataException("Empty selection metadata.");
        var entries=manifest.Entries.ToDictionary(e=>e.End,StringComparer.OrdinalIgnoreCase);
        var selected=new HashSet<string>(File.ReadAllLines(o.Select,Encoding.ASCII)
            .Select(s=>s.Split('#')[0].Trim()).Where(s=>s.Length>0),StringComparer.OrdinalIgnoreCase);
        if(!selected.SetEquals(entries.Keys)) throw new InvalidDataException("Selection metadata does not match the address list.");
        string trace=Path.Combine(o.Directory,"ax.csv"); int count=0;
        using(StreamReader reader=new StreamReader(trace,Encoding.UTF8)) {
            string header=reader.ReadLine();
            if(header==null || !header.StartsWith("block,pb,running_before,")) throw new InvalidDataException("Invalid AX trace.");
            string line;
            while((line=reader.ReadLine())!=null) {
                string[] fields=line.Split(',');
                if(fields.Length<9) throw new InvalidDataException("Truncated AX trace.");
                SelectionEntry entry;
                if(fields[2]!="1" || !entries.TryGetValue(fields[8],out entry)) continue;
                if(fields[6]!="0" || fields[4]!="0" || !String.Equals(fields[7],entry.Loop,StringComparison.OrdinalIgnoreCase)
                    || fields[5]!=entry.Looping.ToString(System.Globalization.CultureInfo.InvariantCulture))
                    throw new InvalidDataException("AX voice metadata differs from the selected bank.");
                count++;
            }
        }
        if(count==0) throw new InvalidDataException("No selected AX voices were observed.");
    }
    class Press { public double Time; public string Mask; }
    static List<Press> ReadPlan(string path,int seconds) {
        object[][] rows=new JavaScriptSerializer { MaxJsonLength=1000000 }.Deserialize<object[][]>(File.ReadAllText(path,Encoding.UTF8));
        if(rows==null || rows.Length>10000) throw new InvalidDataException("Invalid input plan.");
        List<Press> result=new List<Press>(); double last=-1;
        foreach(object[] row in rows) {
            if(row==null || row.Length!=2) throw new InvalidDataException("Plan rows must contain seconds and hexadecimal mask.");
            double at=Convert.ToDouble(row[0],System.Globalization.CultureInfo.InvariantCulture);
            string mask=Convert.ToString(row[1],System.Globalization.CultureInfo.InvariantCulture); uint bits;
            if(Double.IsNaN(at) || Double.IsInfinity(at) || at<0 || at<=last ||
                !UInt32.TryParse(mask,System.Globalization.NumberStyles.HexNumber,System.Globalization.CultureInfo.InvariantCulture,out bits) || (bits & ~0x9f1fu)!=0)
                throw new InvalidDataException("Invalid or unsorted input plan.");
            if(at<seconds) result.Add(new Press { Time=at,Mask=bits.ToString("X4") }); last=at;
        }
        return result;
    }
    static void WritePress(string path,int token,string mask) {
        for(int i=0;i<100;i++) {
            try { File.WriteAllText(path,token+" "+mask,Encoding.ASCII); return; }
            catch(IOException) { Thread.Sleep(20); }
        }
        throw new IOException("Live input file remained locked.");
    }
    public static string[] Run(RecordOptions o,CancellationToken token) {
        token.ThrowIfCancellationRequested();
        if(!File.Exists(o.Exe) || !File.Exists(o.Wad)) throw new FileNotFoundException("Local Dolphin CLI and WAD are required.");
        bool verifyScene=o.SongId=="sys_map" || o.SongId=="sys_menu";
        if(o.CandidateCrop && !verifyScene) throw new InvalidDataException("Candidate crop requires a supported sequence.");
        if(verifyScene && (String.IsNullOrWhiteSpace(o.SceneSource) || !File.Exists(o.SceneSource) ||
           String.Equals(Path.GetExtension(o.SceneSource),".wad",StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Select the local extracted app or U8 for sequence verification.");
        if(verifyScene && (!o.Trace || !o.AxPcm || String.IsNullOrWhiteSpace(o.Select) || !File.Exists(o.Select) ||
           String.IsNullOrWhiteSpace(o.SelectionMetadata) || !File.Exists(o.SelectionMetadata)))
            throw new InvalidDataException("Sequence verification requires AX PCM, trace and selection metadata.");
        if(String.IsNullOrWhiteSpace(o.Directory) || Directory.Exists(o.Directory) || File.Exists(o.Directory)) throw new IOException("Recording directory must be new.");
        if(o.Seconds<10 || o.Seconds>3600) throw new InvalidDataException("Recording duration must be 10–3600 seconds.");
        if(o.Navigate && !String.IsNullOrWhiteSpace(o.Plan)) throw new InvalidDataException("Choose Navigate or Plan.");
        List<Press> plan=new List<Press>();
        if(!String.IsNullOrWhiteSpace(o.Plan)) plan=ReadPlan(o.Plan,o.Seconds);
        else if(o.Navigate) {
            for(int i=0;i<26;i++) plan.Add(new Press { Time=36+3*i,Mask="0800" });
            for(int i=0;i<23;i++) plan.Add(new Press { Time=114+3*i,Mask="0100" });
            string[] navigation={"0800","0008","0800","0008","0800","0002","0800"};
            for(int i=0;i<navigation.Length;i++) plan.Add(new Press { Time=194+2*i,Mask=navigation[i] });
            for(int i=0;i<20;i++) plan.Add(new Press { Time=215+3*i,Mask="0800" });
        }
        if(!String.IsNullOrEmpty(o.Select) && !File.Exists(o.Select)) throw new FileNotFoundException("Selection file missing.");
        Directory.CreateDirectory(o.Directory);
        string capture=Path.Combine(o.Directory,"mix.wav"), live=Path.Combine(o.Directory,"live.txt");
        string[] args={"-p","headless","-v","Null","-a","HLE","-u",Path.Combine(o.Directory,"profile"),"-e",o.Wad,
            "--capture",capture,"--capture-seconds",o.Seconds.ToString(System.Globalization.CultureInfo.InvariantCulture),"-C","Dolphin.DSP.DumpAudio=True"};
        System.Collections.Generic.List<string> list=args.ToList();
        string frames=Path.Combine(o.Directory,"frames");
        if(o.VideoProbe) {
            Directory.CreateDirectory(frames);
            list[3]="D3D"; list.Add("--probe-dir"); list.Add(frames);
            File.WriteAllText(Path.Combine(o.Directory,"frame-clock.csv"),
                "frame_file,capture_seconds_estimate,observed_utc_ns"+Environment.NewLine,Encoding.ASCII);
        }
        if(o.Trace) { list.Add("--ax-trace"); list.Add(Path.Combine(o.Directory,"ax.csv")); }
        if(!String.IsNullOrEmpty(o.Select)) { list.Add("--ax-select"); list.Add(o.Select); }
        // --ax-select filters AX voices inside Dolphin. The capture is the
        // resulting 48 kHz mixer output, which can also contain non-AX sources.
        if(plan.Count>0) { File.WriteAllText(live,"1 0000",Encoding.ASCII); list.Add("--live-input"); list.Add(live); }
        ProcessStartInfo psi=new ProcessStartInfo(o.Exe,String.Join(" ",list.Select(Pipeline.Quote).ToArray()));
        psi.UseShellExecute=false; psi.CreateNoWindow=true; psi.RedirectStandardError=true; psi.RedirectStandardOutput=true;
        using(Process p=Process.Start(psi)) {
            Task<string> stdout=p.StandardOutput.ReadToEndAsync(), stderr=p.StandardError.ReadToEndAsync();
            Stopwatch startup=Stopwatch.StartNew(), nav=null; int eventIndex=0, sequence=1;
            HashSet<string> seenFrames=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while(!p.WaitForExit(100)) {
                if(token.IsCancellationRequested || (nav==null && startup.Elapsed.TotalSeconds>120) ||
                   (nav!=null && nav.Elapsed.TotalSeconds>o.Seconds+120)) {
                    try { p.Kill(); } catch(InvalidOperationException) {} p.WaitForExit();
                    token.ThrowIfCancellationRequested(); throw new TimeoutException("Dolphin timed out; recording may be incomplete.");
                }
                if(nav==null && File.Exists(capture)) nav=Stopwatch.StartNew();
                if(o.VideoProbe && nav!=null) {
                    foreach(string frame in Directory.GetFiles(frames,"frame-*.png")) {
                        if(!seenFrames.Add(frame)) continue;
                        long ns=(DateTime.UtcNow.Ticks-621355968000000000L)*100;
                        File.AppendAllText(Path.Combine(o.Directory,"frame-clock.csv"),
                            Path.GetFileName(frame)+","+nav.Elapsed.TotalSeconds.ToString("F3",System.Globalization.CultureInfo.InvariantCulture)+
                            ","+ns+Environment.NewLine,Encoding.ASCII);
                    }
                }
                // Match the replay plan to the recorded audio clock. Wall time remains a watchdog.
                double captureSeconds=nav==null?0:Math.Max(0,(new FileInfo(capture).Length-44)/192000.0);
                if(nav!=null && eventIndex<plan.Count && captureSeconds>=plan[eventIndex].Time) {
                    sequence++; WritePress(live,sequence,plan[eventIndex].Mask);
                    File.AppendAllText(Path.Combine(o.Directory,"input-log.csv"),captureSeconds.ToString("F3",System.Globalization.CultureInfo.InvariantCulture)+","+sequence+","+plan[eventIndex].Mask+Environment.NewLine,Encoding.ASCII); eventIndex++;
                }
            }
            File.WriteAllText(Path.Combine(o.Directory,"stdout.log"),stdout.Result,Encoding.UTF8);
            File.WriteAllText(Path.Combine(o.Directory,"stderr.log"),stderr.Result,Encoding.UTF8);
            if(p.ExitCode!=0) throw new IOException("Dolphin exited "+p.ExitCode+"; inspect recording logs.");
        }
        if(!String.IsNullOrWhiteSpace(o.SelectionMetadata)) ValidateSelection(o);
        if(verifyScene) {
            SequenceEvidence.Report report=SequenceEvidence.Verify(o.SceneSource,Path.Combine(o.Directory,"ax.csv"),
                o.SelectionMetadata,o.SongId);
            File.WriteAllText(Path.Combine(o.Directory,"sequence-signature.json"),Pipeline.Json(report),Encoding.UTF8);
            if(!report.Passed) throw new InvalidDataException("Sequence timing did not match. Recording retained; export stopped.");
        }
        if(o.AxPcm) {
            if(String.IsNullOrWhiteSpace(o.Select)) throw new InvalidDataException("Selected capture requires an AX selection.");
            using(PcmReader pcm=new PcmReader(capture))
                if(pcm.Rate!=48000 || pcm.Channels!=2 || pcm.Frames<=0)
                    throw new IOException("Selected mixer capture is missing or invalid.");
        }
        string dump=Path.Combine(o.Directory,"profile","Dump","Audio");
        if(!Directory.Exists(dump)) return new string[0];
        return Directory.GetFiles(dump,"*_dspdump.wav").OrderBy(s=>s,StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
}
