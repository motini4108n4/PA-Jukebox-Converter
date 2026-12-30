using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Old = AdventureOST;

namespace AdventureExport {
public static class AssetPolicy {
    static readonly HashSet<string> ExcludedNames=new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
        "me_wave_m","me_wave_s","me_wind_m","me_wind_s","no_sound"
    };
    static readonly HashSet<string> MeNames=new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
        "me_dunopen","me_evolution","me_evolution_e","me_exclude","me_item","me_join","me_lankup","me_lvup","me_reward","me_system"
    };
    public static bool Excluded(string value) {
        if(String.IsNullOrWhiteSpace(value)) return false;
        foreach(string part in value.Replace('\\','/').Split('/')) {
            int dot=part.LastIndexOf('.'); string stem=dot<0?part:part.Substring(0,dot);
            if(stem.StartsWith("sequence-",StringComparison.OrdinalIgnoreCase)) stem=stem.Substring(9);
            if(ExcludedNames.Contains(stem)) return true;
        }
        return false;
    }
    public static bool ExcludedCategory(string category) {
        string c=(category??"").Trim().ToLowerInvariant();
        return c=="ambience" || c=="ambient" || c=="environment" || c=="environmental" ||
            c=="silence" || c=="silent" || c=="ambience_candidate" || c=="silence_placeholder";
    }
    public static bool DeferredCategory(string category) {
        string c=(category??"").Trim().ToLowerInvariant();
        return c=="me" || c=="jingle" || c=="me_candidate" || c=="jingle_candidate" || c=="me candidate" || c=="jingle candidate";
    }
    public static bool Deferred(string value) {
        if(String.IsNullOrWhiteSpace(value)) return false;
        foreach(string part in value.Replace('\\','/').Split('/')) {
            string stem=Path.GetFileNameWithoutExtension(part);
            if(stem.StartsWith("sequence-",StringComparison.OrdinalIgnoreCase)) stem=stem.Substring(9);
            if(MeNames.Contains(stem) || stem.Equals("gameclear",StringComparison.OrdinalIgnoreCase) ||
               stem.Equals("gameover",StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
    public static string DisplayKind(string name,string kind) {
        if(kind!="DSE sequence") return kind;
        string stem=Path.GetFileNameWithoutExtension(name.Replace('/','\\'));
        if(MeNames.Contains(stem)) return "ME candidate";
        if(stem.Equals("gameclear",StringComparison.OrdinalIgnoreCase) || stem.Equals("gameover",StringComparison.OrdinalIgnoreCase)) return "Jingle candidate";
        return kind;
    }
}
// A bank sample is a single instrument waveform, never a complete BGM.
public static class BankSamples {
    public const string Kind="DSP sample (not BGM)";
    static readonly Regex Suffix=new Regex(@"^(.*)/sample_([0-9]{4,5})\.dsp$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    public static string Member(string bank,int slot) {
        return bank+"/sample_"+slot.ToString("D4",CultureInfo.InvariantCulture)+".dsp";
    }
    public static IEnumerable<ContainerItem> List(Old.Track bank,CancellationToken token) {
        byte[] bytes=Old.Library.Read(bank);
        Old.SwdScan scan=Old.SwdDsp.Scan(bytes,token);
        List<ContainerItem> items=new List<ContainerItem>();
        foreach(Old.SwdSample sample in scan.Samples) {
            token.ThrowIfCancellationRequested();
            Old.Pcm pcm=Old.Dsp.Decode(Old.Bin.Slice(bytes,sample.Offset,sample.Length));
            if(!pcm.Data.Any(b=>b!=0) && (pcm.LoopData==null || !pcm.LoopData.Any(b=>b!=0))) continue;
            items.Add(new ContainerItem { Member=Member(bank.Id,sample.Slot),Kind=Kind });
        }
        return items;
    }
    public static byte[] Read(string member,Dictionary<string,Old.Track> lookup,
                              Dictionary<string,Tuple<byte[],Old.SwdScan>> cache,CancellationToken token) {
        Match m=Suffix.Match(member??""); Old.Track bank;
        if(!m.Success || !lookup.TryGetValue(m.Groups[1].Value,out bank) || bank.Kind!="DSE bank")
            throw new FileNotFoundException("Container member not found: "+member);
        Tuple<byte[],Old.SwdScan> data;
        if(!cache.TryGetValue(bank.Id,out data)) {
            byte[] bytes=Old.Library.Read(bank);
            data=Tuple.Create(bytes,Old.SwdDsp.Scan(bytes,token)); cache.Add(bank.Id,data);
        }
        int slot=Int32.Parse(m.Groups[2].Value,CultureInfo.InvariantCulture);
        Old.SwdSample sample=data.Item2.Samples.FirstOrDefault(s=>s.Slot==slot);
        if(sample==null) throw new InvalidDataException("Missing or unverified DSP sample slot: "+slot);
        return Old.Bin.Slice(data.Item1,sample.Offset,sample.Length);
    }
    public static Old.Pcm Decode(string path,string member,CancellationToken token) {
        if(AssetPolicy.Excluded(path) || AssetPolicy.Excluded(member)) throw new InvalidDataException("Environmental audio and silence are excluded.");
        List<string> errors=new List<string>();
        List<Old.Track> tracks=Old.Library.Open(new[]{path},new Old.Settings(),errors,token);
        if(errors.Count>0) throw new InvalidDataException(String.Join(Environment.NewLine,errors.ToArray()));
        var lookup=tracks.ToDictionary(t=>t.Id,StringComparer.OrdinalIgnoreCase);
        var cache=new Dictionary<string,Tuple<byte[],Old.SwdScan>>(StringComparer.OrdinalIgnoreCase);
        return Old.Dsp.Decode(Read(member,lookup,cache,token));
    }
    public static IEnumerable<ContainerItem> ListSource(string path,string member,CancellationToken token) {
        List<string> errors=new List<string>();
        List<Old.Track> tracks=Old.Library.Open(new[]{path},new Old.Settings(),errors,token);
        if(errors.Count>0) throw new InvalidDataException(String.Join(Environment.NewLine,errors.ToArray()));
        Old.Track bank=tracks.FirstOrDefault(t=>String.Equals(t.Id,member,StringComparison.OrdinalIgnoreCase) && t.Kind=="DSE bank");
        if(bank==null) throw new FileNotFoundException("Bank not found: "+member);
        return List(bank,token);
    }
    public static object Info(Old.Pcm pcm) {
        return new { Kind=Kind, Rate=pcm.Rate, Channels=pcm.Channels, Frames=pcm.Frames,
            LoopStart=pcm.Looped?(int?)pcm.LoopStart:null, LoopEnd=pcm.Looped?(int?)pcm.LoopEnd:null,
            Scope="Instrument waveform only; no sequence playback or BGM identity verified." };
    }
    public static void Export(string path,string member,string output,int repeats,CancellationToken token) {
        string full=Path.GetFullPath(output);
        if(!String.Equals(Path.GetExtension(full),".wav",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Sample output must be a new WAV file.");
        if(File.Exists(full)) throw new IOException("Output already exists; preserved.");
        if(repeats<1 || repeats>100) throw new InvalidDataException("Repeats must be 1 through 100.");
        Old.Pcm pcm=Decode(path,member,token);
        if(!pcm.Data.Any(b=>b!=0)) throw new InvalidDataException("Silent sample is excluded.");
        if(repeats>1 && !pcm.Looped) throw new InvalidDataException("Sample has no source loop.");
        string temp=Path.Combine(Path.GetDirectoryName(full),".adventure-sample-"+Guid.NewGuid().ToString("N")+".wav");
        try {
            Old.Wave.Write(temp,pcm,repeats,0,0,token);
            token.ThrowIfCancellationRequested(); File.Move(temp,full);
        } finally { if(File.Exists(temp)) File.Delete(temp); }
    }
}
}
