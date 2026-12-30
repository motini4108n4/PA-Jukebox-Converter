using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Old = AdventureOST;

namespace AdventureExport {
// Structural timing inspection. Wii event timing semantics remain a hypothesis.
public static class SequenceLoopMap {
    public sealed class Tempo { public long Tick { get; set; } public int Bpm { get; set; } }
    public sealed class TrackMap {
        public int Track { get; set; } public int Channel { get; set; }
        public long? LoopTick { get; set; } public long? EndTick { get; set; }
        public string Stop { get; set; } public List<Tempo> Tempos { get; set; }
    }
    public sealed class Map {
        public string Member { get; set; } public string DelayOrder { get; set; }
        public int TicksPerBeatCandidate { get; set; } public string Status { get; set; }
        public long? CommonLoopTick { get; set; } public long? CommonEndTick { get; set; }
        public double? LoopSecondsCandidate { get; set; } public double? EndSecondsCandidate { get; set; }
        public List<TrackMap> Tracks { get; set; } public string Scope { get; set; }
    }
    static readonly int[] Pauses={96,72,64,48,36,32,24,18,16,12,9,8,6,4,3,2};
    static readonly int[] One={0xa0,0xa1,0xa4,0xa5,0xa9,0xaa,0xac,0xbe,0xbf,0xdb,0xe0,0xe3,0xe8};
    static readonly int[] Two={0xa8,0xcb,0xd7};
    static TrackMap Parse(byte[] b,int p,int end,bool big) {
        TrackMap t=new TrackMap { Track=b[p],Channel=b[p+1],Tempos=new List<Tempo>() };
        int i=p+4,last=0; long tick=0;
        while(i<end) {
            int op=b[i++], width=0;
            if(op<0x80) {
                if(i>=end) { t.Stop="truncated-note"; break; }
                width=1+(b[i]>>6);
            } else if(op<0x90) { last=Pauses[op-0x80]; tick+=last; }
            else if(op==0x90) tick+=last;
            else if(op>=0x91 && op<=0x94) {
                width=op==0x94?3:op==0x93?2:1;
                if(width>end-i) { t.Stop="truncated-delay"; break; }
                int v=0; for(int j=0;j<width;j++) v|=b[i+j]<<(8*(big?width-1-j:j));
                last=op==0x91?checked(last+v):v; tick=checked(tick+last);
            } else if(op==0x98) { t.EndTick=tick; t.Stop="end-marker"; return t; }
            else if(op==0x99) {
                if(t.LoopTick.HasValue) { t.Stop="multiple-loop-markers"; break; }
                t.LoopTick=tick;
            } else if(op==0xab) width=1;
            else if(One.Contains(op)) {
                width=1;
                if((op==0xa4 || op==0xa5) && i<end) t.Tempos.Add(new Tempo { Tick=tick,Bpm=b[i] });
            } else if(Two.Contains(op)) width=2;
            else { t.Stop="unsupported-opcode-"+op.ToString("X2"); break; }
            if(width>end-i) { t.Stop="truncated-command"; break; }
            i+=width;
        }
        if(t.Stop==null) t.Stop="missing-end-marker";
        return t;
    }
    static Map Inspect(string member,byte[] b,bool big) {
        if(b.Length<128 || !Old.Dse.IsSequence(Old.Bin.Str(b,0,4)) ||
            Old.Bin.U16(b,12,true)!=0x0415 || !Old.Bin.Str(b,64,4).Equals("song",StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("Only Wii SMD 0x0415 is supported for timing inspection.");
        int size=Old.Bin.Size(Old.Bin.U32(b,8,true));
        if(size<128 || size>b.Length) throw new InvalidDataException("Invalid SMD size.");
        Map result=new Map { Member=member,DelayOrder=big?"BE hypothesis":"LE hypothesis",
            TicksPerBeatCandidate=Old.Bin.U16(b,0x52,true),Tracks=new List<TrackMap>(),
            Scope="Structural markers under a DS-derived event interpretation. No PCM or game-loop verification." };
        for(int p=128;p<=size-16;) {
            if(Old.Bin.Str(b,p,4)!="trk ") break;
            int n=Old.Bin.Size(Old.Bin.U32(b,p+12,true));
            if(n<4 || n>size-p-16) throw new InvalidDataException("Invalid SMD track length.");
            result.Tracks.Add(Parse(b,p+16,p+16+n,big)); p=(p+16+n+3)&~3;
        }
        var tracks=result.Tracks;
        if(tracks.Count==0 || tracks.Any(t=>t.Stop!="end-marker")) result.Status="incomplete";
        else if(tracks.All(t=>!t.LoopTick.HasValue)) result.Status="no-loop-marker";
        else if(tracks.All(t=>t.LoopTick.HasValue && t.EndTick.HasValue && t.EndTick>t.LoopTick) &&
            tracks.Select(t=>t.LoopTick).Distinct().Count()==1 && tracks.Select(t=>t.EndTick).Distinct().Count()==1) {
            result.Status="common-markers-candidate"; result.CommonLoopTick=tracks[0].LoopTick; result.CommonEndTick=tracks[0].EndTick;
            var tempos=tracks.SelectMany(t=>t.Tempos).ToArray();
            if(result.TicksPerBeatCandidate>0 && tempos.Length>0 && tempos.All(t=>t.Tick==0 && t.Bpm>0) && tempos.Select(t=>t.Bpm).Distinct().Count()==1) {
                double secondsPerTick=60.0/(result.TicksPerBeatCandidate*tempos[0].Bpm);
                result.LoopSecondsCandidate=result.CommonLoopTick*secondsPerTick;
                result.EndSecondsCandidate=result.CommonEndTick*secondsPerTick;
            }
        } else result.Status="different-or-partial-markers";
        return result;
    }
    public static Map[] Read(string path,string member) {
        List<string> errors=new List<string>();
        var tracks=Old.Library.Open(new[]{path},new Old.Settings(),errors,CancellationToken.None);
        if(errors.Count>0) throw new InvalidDataException(String.Join(Environment.NewLine,errors.ToArray()));
        var selected=tracks.Where(t=>t.Kind=="DSE sequence" && !AssetPolicy.Excluded(t.Id) &&
            (member==null || String.Equals(t.Id,member,StringComparison.OrdinalIgnoreCase))).ToArray();
        if(selected.Length==0) throw new FileNotFoundException("No eligible sequence found.");
        List<Map> maps=new List<Map>();
        foreach(Old.Track t in selected) {
            byte[] bytes=Old.Library.Read(t); maps.Add(Inspect(t.Id,bytes,false)); maps.Add(Inspect(t.Id,bytes,true));
        }
        return maps.ToArray();
    }
}
}
