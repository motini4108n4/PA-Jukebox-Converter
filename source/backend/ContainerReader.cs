using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Old = AdventureOST;

namespace AdventureExport {
public class ContainerItem {
    public string Member { get; set; }
    public string Kind { get; set; }
}
public class ContainerNode {
    public string Path { get; set; }
    public string Format { get; set; }
    public int Bytes { get; set; }
}
public class MapLabelFile {
    public string Member { get; set; }
    public string Encoding { get; set; }
    public string Header { get; set; }
    public string DimensionLine { get; set; }
    public int DataRows { get; set; }
    public Dictionary<string,int> CodeCounts { get; set; }
}
public class GameTableInfo {
    public string Member { get; set; }
    public int Bytes { get; set; }
    public string HeaderHex { get; set; }
    public Sir0Probe Sir0 { get; set; }
}
public class Sir0String {
    public int PointerOffset { get; set; }
    public int TargetOffset { get; set; }
    public string Value { get; set; }
}
public class Sir0Probe {
    public uint EntryOffset { get; set; }
    public uint RelocationOffset { get; set; }
    public int PointerCount { get; set; }
    public int InvalidPointers { get; set; }
    public Sir0String[] StringTargets { get; set; }
}
public class DseChunkInfo {
    public string Id { get; set; }
    public uint Bytes { get; set; }
}
public class DseHeaderInfo {
    public string Member { get; set; }
    public string Magic { get; set; }
    public string ByteOrder { get; set; }
    public string Version { get; set; }
    public uint DeclaredBytes { get; set; }
    public int MemberBytes { get; set; }
    public string HeaderName { get; set; }
    public int? DsLayoutTicks { get; set; }
    public int? DsLayoutTracks { get; set; }
    public DseChunkInfo[] Chunks { get; set; }
    public string Note { get; set; }
    public DseTimingProbe TimingHypothesis { get; set; }
    public DseTimingProbe TimingLittleEndian { get; set; }
    public DseTimingProbe TimingBigEndian { get; set; }
}
public class DseTimingProbe {
    public int TrackChunks { get; set; }
    public int EndMarkers { get; set; }
    public int IncompleteTracks { get; set; }
    public int CandidateLoopMarkers { get; set; }
    public long? CandidateLoopTickMin { get; set; }
    public long? CandidateLoopTickMax { get; set; }
    public long? MaxCompleteTick { get; set; }
    public long? MinCompleteTick { get; set; }
    public int TempoTracks { get; set; }
    public int TempoCommands { get; set; }
    public double? HypotheticalEndSeconds { get; set; }
    public double? HypotheticalLoopSecondsMin { get; set; }
    public double? HypotheticalLoopSecondsMax { get; set; }
    internal List<Tuple<long,int>> TempoMap;
    public Dictionary<string,int> StopReasons { get; set; }
    public DseTimingProbe() { StopReasons=new Dictionary<string,int>(); }
}
public static class ContainerReader {
    static Sir0Probe ProbeSir0(byte[] b,int at,int size) {
        if(size<16 || Old.Bin.Str(b,at,4)!="SIR0") return null;
        uint entry=Old.Bin.U32(b,at+4,true), reloc=Old.Bin.U32(b,at+8,true);
        if(entry<16 || entry>=size || reloc<16 || reloc>=size) return null;
        int p=(int)reloc, location=0, count=0, invalid=0; bool terminated=false;
        List<Sir0String> strings=new List<Sir0String>();
        while(p<size && count<100000) {
            int v=b[at+p++]; if(v==0) { terminated=true; break; }
            long delta=v&127; int length=1;
            while((v&128)!=0 && p<size && length<5) { v=b[at+p++]; delta=(delta<<7)+(v&127); length++; }
            if((v&128)!=0 || delta<=0 || delta>size || location+delta>reloc) { invalid++; break; }
            location+=(int)delta; count++;
            if(location>size-4) { invalid++; continue; }
            uint target=Old.Bin.U32(b,at+location,true);
            if(target==0) continue;
            if(target>=reloc || target<16) { if(location!=8) invalid++; continue; }
            int t=(int)target;
            if(b[at+t-1]!=0) continue;
            int end=t; while(end<(int)reloc && end-t<64 && b[at+end]>=32 && b[at+end]<=126) end++;
            if(end-t<3 || end>=(int)reloc || b[at+end]!=0) continue;
            string value=Old.Bin.Str(b,at+t,end-t);
            if(System.Text.RegularExpressions.Regex.IsMatch(value,@"^[A-Za-z_][A-Za-z0-9_]{2,63}$") && strings.Count<2048)
                strings.Add(new Sir0String { PointerOffset=location,TargetOffset=t,Value=value });
        }
        if(!terminated) invalid++;
        return new Sir0Probe { EntryOffset=entry,RelocationOffset=reloc,PointerCount=count,InvalidPointers=invalid,StringTargets=strings.ToArray() };
    }
    static string HeaderName(byte[] b,int at) {
        int n=0; while(n<16 && b[at+n]!=0 && b[at+n]>=32 && b[at+n]<=126) n++;
        return System.Text.Encoding.ASCII.GetString(b,at,n).TrimEnd();
    }
    static readonly int[] Pauses={96,72,64,48,36,32,24,18,16,12,9,8,6,4,3,2};
    // Count timing markers only. No notes, pitches or event streams are exported.
    static int ControlWidth(int op) {
        switch(op) {
        case 0xa0: case 0xa1: case 0xa4: case 0xa5: case 0xa9: case 0xaa: case 0xac:
        case 0xbe: case 0xe0: case 0xe3: case 0xe8: return 1;
        case 0xa8: case 0xd7: case 0xcb: return 2;
        case 0xdb: return 1;
        default: return -1;
        }
    }
    static void ProbeTrack(byte[] b,int p,int end,int order,DseTimingProbe result) {
        result.TrackChunks++; long tick=0; int last=0; bool complete=false; string reason="end-without-marker";
        List<Tuple<long,int>> tempo=new List<Tuple<long,int>>();
        while(p<end) {
            int op=b[p++];
            if(op<0x80) {
                if(p>=end) { reason="truncated-note"; break; }
                int extra=(b[p++]>>6)&3; if(p>end-extra) { reason="truncated-note"; break; } p+=extra;
            } else if(op<=0x8f) { last=Pauses[op-0x80]; tick+=last; }
            else if(op==0x90) tick+=last;
            else if(op>=0x91 && op<=0x94) {
                int n=op==0x94?3:op==0x93?2:1;
                if(p>end-n) { reason="truncated-delay"; break; }
                if(order==0 && n>1) { reason="multibyte-delay-order"; break; }
                int v=0; for(int i=0;i<n;i++) { int x=b[p++]; if(order==2) v=(v<<8)|x; else v|=x<<(8*i); }
                last=op==0x91?last+v:v; tick+=last;
            } else if(op==0x98) { result.EndMarkers++; complete=true; break; }
            else if(op==0x99) {
                result.CandidateLoopMarkers++;
                result.CandidateLoopTickMin=Math.Min(result.CandidateLoopTickMin??tick,tick);
                result.CandidateLoopTickMax=Math.Max(result.CandidateLoopTickMax??tick,tick);
            } else {
                int width=op==0xab?1:ControlWidth(op);
                if(width<0) { reason="opcode-0x"+op.ToString("X2"); break; }
                if(p>end-width) { reason="truncated-control"; break; }
                if(op==0xa4 || op==0xa5) { tempo.Add(Tuple.Create(tick,(int)b[p])); result.TempoCommands++; }
                p+=width;
            }
        }
        if(!complete) {
            result.IncompleteTracks++;
            int n; result.StopReasons.TryGetValue(reason,out n); result.StopReasons[reason]=n+1;
        }
        else {
            result.MaxCompleteTick=Math.Max(result.MaxCompleteTick??tick,tick);
            result.MinCompleteTick=Math.Min(result.MinCompleteTick??tick,tick);
            if(tempo.Count>0) { result.TempoTracks++; result.TempoMap=result.TempoTracks==1?tempo:null; }
        }
    }
    static double? Seconds(long? tick,List<Tuple<long,int>> tempo,int ppqn) {
        if(!tick.HasValue || ppqn<=0 || tempo==null || tempo.Count==0 || tempo[0].Item1!=0) return null;
        double seconds=0; long previous=0; int bpm=0;
        foreach(var t in tempo) {
            if(t.Item1>tick.Value) break;
            if(t.Item1<previous || t.Item2<=0) return null;
            if(t.Item1>previous) { if(bpm<=0) return null; seconds+=(t.Item1-previous)*60.0/((double)ppqn*bpm); }
            previous=t.Item1; bpm=t.Item2;
        }
        if(bpm<=0) return null;
        return seconds+(tick.Value-previous)*60.0/((double)ppqn*bpm);
    }
    public static ContainerItem[] Scan(string path,CancellationToken token) {
        if(String.Equals(Path.GetExtension(path),".wad",StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("WAD decryption is unsupported. Use game recording or an authorized extracted app/U8/AT7.");
        List<string> errors=new List<string>();
        List<Old.Track> items=Old.Library.Open(new[]{path},new Old.Settings(),errors,token);
        if(errors.Count>0) throw new InvalidDataException(String.Join(Environment.NewLine,errors.ToArray()));
        return items.Where(t=>!AssetPolicy.Excluded(t.Id))
            .Select(t=>new ContainerItem { Member=t.Id,Kind=AssetPolicy.DisplayKind(t.Name,t.Kind) }).ToArray();
    }
    // Inventory names and sizes only. Never write archive members to disk.
    static void Tree(byte[] blob,int at,int size,string path,int depth,ref long budget,
                     List<ContainerNode> nodes,List<MapLabelFile> labels,List<GameTableInfo> tables,CancellationToken token) {
        token.ThrowIfCancellationRequested();
        if(depth>8 || nodes.Count>=100000) throw new InvalidDataException("Inventory limit exceeded.");
        string magic=Old.WiiContainer.Magic(blob,at,size);
        bool u8=Old.WiiContainer.U8(blob,at,size), wrapped=Old.WiiContainer.Wrapped(magic);
        bool packed=magic=="AT7P" || magic=="AT7X";
        bool raw=!u8 && !wrapped && !packed && (path.EndsWith(".at7",StringComparison.OrdinalIgnoreCase) ||
            Old.WiiContainer.LooksAt7(blob,at,size));
        nodes.Add(new ContainerNode { Path=path,Bytes=size,Format=u8?"U8":wrapped||packed?magic:raw?"AT7":"file" });
        string name=path.Substring(path.LastIndexOf('/')+1);
        if(labels!=null && System.Text.RegularExpressions.Regex.IsMatch(name,@"^dgMapTxt[0-9]+\.txt$",System.Text.RegularExpressions.RegexOptions.IgnoreCase)) {
            if(size>65536) throw new InvalidDataException("Map label file exceeds 64 KiB.");
            string text, encoding;
            try { text=new System.Text.UTF8Encoding(false,true).GetString(blob,at,size); encoding="UTF-8"; }
            catch(System.Text.DecoderFallbackException) {
                text=System.Text.Encoding.GetEncoding(932,System.Text.EncoderFallback.ExceptionFallback,System.Text.DecoderFallback.ExceptionFallback).GetString(blob,at,size);
                encoding="CP932";
            }
            string[] lines=text.TrimStart('\ufeff').Split(new[]{"\r\n","\n","\r"},StringSplitOptions.RemoveEmptyEntries);
            Dictionary<string,int> counts=new Dictionary<string,int>(StringComparer.Ordinal);
            for(int i=2;i<lines.Length && !lines[i].StartsWith("#");i++)
                foreach(string code in lines[i].Split((char[])null,StringSplitOptions.RemoveEmptyEntries)) {
                    if(!System.Text.RegularExpressions.Regex.IsMatch(code,@"^(?:[DK][0-9A-Fa-f]{2}[a-z]?|XXXX)$")) continue;
                    int n; counts.TryGetValue(code,out n); counts[code]=n+1;
                }
            labels.Add(new MapLabelFile { Member=path,Encoding=encoding,Header=lines.Length>0?lines[0]:"",
                DimensionLine=lines.Length>1?lines[1]:"",DataRows=Math.Max(0,lines.Length-3),CodeCounts=counts });
        }
        if(tables!=null && (name.Equals("bgset.bin",StringComparison.OrdinalIgnoreCase) ||
            name.Equals("mappa_s.bin",StringComparison.OrdinalIgnoreCase) || name.Equals("pkdw_event.dat",StringComparison.OrdinalIgnoreCase)))
            tables.Add(new GameTableInfo { Member=path,Bytes=size,HeaderHex=BitConverter.ToString(blob,at,Math.Min(64,size)),Sir0=ProbeSir0(blob,at,size) });
        if(!u8 && !wrapped && !packed && !raw) return;
        byte[] data=at==0 && size==blob.Length?blob:Old.Bin.Slice(blob,at,size);
        if(wrapped || packed) {
            data=wrapped?Old.WiiContainer.Unwrap(data,token):Old.At7.Unpack(data,token);
            budget+=data.Length;
            if(budget>1073741824L) throw new InvalidDataException("Inventory expansion exceeds 1 GiB.");
            if(wrapped) { Tree(data,0,data.Length,path+"/"+"[unwrapped]",depth+1,ref budget,nodes,labels,tables,token); return; }
        }
        if(u8) {
            foreach(var e in Old.WiiContainer.ReadU8(data)) Tree(data,e.Offset,e.Length,path+"/"+e.Name,depth+1,ref budget,nodes,labels,tables,token);
        } else {
            foreach(var e in Old.At7.Table(data)) Tree(data,e.Offset,e.Length,path+"/"+e.Name,depth+1,ref budget,nodes,labels,tables,token);
        }
    }
    static ContainerNode[] Inventory(string path,List<MapLabelFile> labels,List<GameTableInfo> tables,CancellationToken token) {
        if(String.Equals(Path.GetExtension(path),".wad",StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("WAD decryption is unsupported. Supply an authorized extracted container.");
        byte[] bytes=Old.Bin.ReadFile(path); long budget=bytes.Length;
        List<ContainerNode> nodes=new List<ContainerNode>();
        Tree(bytes,0,bytes.Length,Path.GetFileName(path),0,ref budget,nodes,labels,tables,token);
        return nodes.Where(n=>!AssetPolicy.Excluded(n.Path)).ToArray();
    }
    public static ContainerNode[] Inventory(string path,CancellationToken token) { return Inventory(path,null,null,token); }
    public static MapLabelFile[] MapLabels(string path,CancellationToken token) {
        List<MapLabelFile> labels=new List<MapLabelFile>(); Inventory(path,labels,null,token); return labels.ToArray();
    }
    public static GameTableInfo[] GameTables(string path,CancellationToken token) {
        List<GameTableInfo> tables=new List<GameTableInfo>(); Inventory(path,null,tables,token); return tables.ToArray();
    }
    public static DseHeaderInfo[] Headers(string path,CancellationToken token) {
        List<string> errors=new List<string>();
        List<Old.Track> items=Old.Library.Open(new[]{path},new Old.Settings(),errors,token);
        if(errors.Count>0) throw new InvalidDataException(String.Join(Environment.NewLine,errors.ToArray()));
        List<DseHeaderInfo> result=new List<DseHeaderInfo>();
        foreach(Old.Track item in items.Where(x=>!AssetPolicy.Excluded(x.Id) && x.Kind.StartsWith("DSE",StringComparison.OrdinalIgnoreCase))) {
            token.ThrowIfCancellationRequested();
            byte[] b=item.Bytes??Old.Library.Read(item); int at=item.Bytes==null?0:item.Offset, len=item.Bytes==null?b.Length:item.Length;
            if(len<64) continue;
            string magic=Old.Bin.Str(b,at,4); bool be=Char.ToUpperInvariant(magic[3])=='B';
            uint declared=Old.Bin.U32(b,at+8,be);
            DseHeaderInfo h=new DseHeaderInfo { Member=item.Id,Magic=magic,ByteOrder=be?"BE":"LE",
                Version="0x"+Old.Bin.U16(b,at+12,be).ToString("X4"),DeclaredBytes=declared,MemberBytes=len,
                HeaderName=HeaderName(b,at+32),
                Note="Header/chunk metadata only. DS-layout fields are provisional; no song ID or playback verified." };
            List<DseChunkInfo> chunks=new List<DseChunkInfo>();
            if(declared>=64 && declared<=len) {
                int limit=(int)declared, pos=Old.Dse.IsSequence(magic)?128:Old.Dse.IsBank(magic)?80:limit;
                if(Old.Dse.IsSequence(magic) && limit>=128 && String.Equals(Old.Bin.Str(b,at+64,4),"song",StringComparison.OrdinalIgnoreCase)) {
                    h.DsLayoutTicks=Old.Bin.U16(b,at+0x52,be); h.DsLayoutTracks=b[at+0x56];
                    h.TimingHypothesis=new DseTimingProbe();
                    h.TimingLittleEndian=new DseTimingProbe(); h.TimingBigEndian=new DseTimingProbe();
                }
                while(pos<=limit-16 && chunks.Count<4096) {
                    string id=Old.Bin.Str(b,at+pos,4); uint size=Old.Bin.U32(b,at+pos+12,be);
                    if(id.Any(c=>c<32 || c>126) || size>limit-pos-16) break;
                    chunks.Add(new DseChunkInfo { Id=id,Bytes=size }); pos+=16+(int)size;
                    if(h.TimingHypothesis!=null && String.Equals(id,"trk ",StringComparison.OrdinalIgnoreCase) && size>=4) {
                        int first=at+pos-(int)size+4, last=at+pos;
                        ProbeTrack(b,first,last,0,h.TimingHypothesis);
                        ProbeTrack(b,first,last,1,h.TimingLittleEndian);
                        ProbeTrack(b,first,last,2,h.TimingBigEndian);
                    }
                    if(String.Equals(id,"trk ",StringComparison.OrdinalIgnoreCase)) pos=(pos+3)&~3;
                    if(String.Equals(id,"eoc ",StringComparison.OrdinalIgnoreCase) || String.Equals(id,"eod ",StringComparison.OrdinalIgnoreCase)) break;
                }
            } else h.Note="Declared size outside member; header only.";
            if(h.DsLayoutTicks.HasValue && h.TimingHypothesis!=null) {
                foreach(DseTimingProbe t in new[]{h.TimingHypothesis,h.TimingLittleEndian,h.TimingBigEndian}) {
                    if(t==null || t.TempoTracks!=1 || t.IncompleteTracks!=0) continue;
                    int ppqn=h.DsLayoutTicks.Value;
                    t.HypotheticalEndSeconds=Seconds(t.MaxCompleteTick,t.TempoMap,ppqn);
                    t.HypotheticalLoopSecondsMin=Seconds(t.CandidateLoopTickMin,t.TempoMap,ppqn);
                    t.HypotheticalLoopSecondsMax=Seconds(t.CandidateLoopTickMax,t.TempoMap,ppqn);
                }
            }
            h.Chunks=chunks.ToArray(); result.Add(h);
        }
        return result.ToArray();
    }
    public static void Prepare(Batch batch,string directory,CancellationToken token) {
        foreach(var group in batch.Tracks.Where(t=>String.IsNullOrWhiteSpace(t.InputError) && !String.IsNullOrWhiteSpace(t.Member)).GroupBy(t=>t.Input,StringComparer.OrdinalIgnoreCase)) {
            token.ThrowIfCancellationRequested();
            try {
                List<string> errors=new List<string>();
                List<Old.Track> entries=Old.Library.Open(new[]{group.Key},new Old.Settings(),errors,token);
                if(errors.Count>0) throw new InvalidDataException(String.Join(Environment.NewLine,errors.ToArray()));
                var lookup=entries.ToDictionary(t=>t.Id,StringComparer.OrdinalIgnoreCase);
                var banks=new Dictionary<string,Tuple<byte[],Old.SwdScan>>(StringComparer.OrdinalIgnoreCase);
                foreach(Track track in group) {
                    token.ThrowIfCancellationRequested();
                    try {
                        Old.Track item; string kind; byte[] bytes;
                        if(!lookup.TryGetValue(track.Member,out item)) {
                            bytes=BankSamples.Read(track.Member,lookup,banks,token); kind="DSP";
                        } else {
                            kind=item.Kind;
                            bytes=Old.Library.Read(item);
                        }
                        if(kind.StartsWith("DSE",StringComparison.OrdinalIgnoreCase))
                            throw new NotSupportedException("DSE sequence/bank rendering is unverified. Use an explicitly supplied recording.");
                        string stem=Path.Combine(directory,Guid.NewGuid().ToString("N"));
                        if(kind=="DSP") {
                            Old.Pcm pcm=Old.Dsp.Decode(bytes);
                            if(pcm.Looped && pcm.LoopData!=null) {
                                track.EmbeddedStart=pcm.LoopStart; track.EmbeddedEnd=pcm.LoopEnd;
                                track.DspLoopPath=stem+"-loop.wav";
                                Old.Wave.Write(track.DspLoopPath,new Old.Pcm { Rate=pcm.Rate,Channels=pcm.Channels,Data=pcm.LoopData },1,0,0,token);
                            }
                            // Keep the full first pass and the separate predictor-history loop.
                            pcm.LoopStart=-1; pcm.LoopEnd=-1; pcm.LoopData=null;
                            Old.Wave.Write(stem+".wav",pcm,1,0,0,token);
                            track.Input=stem+".wav";
                        } else if(kind=="WAV") {
                            File.WriteAllBytes(stem+".bin",bytes);
                            try {
                                Old.Pcm pcm=Old.Wave.Read(bytes);
                                if(pcm.Looped) {
                                    track.EmbeddedStart=pcm.LoopStart; track.EmbeddedEnd=pcm.LoopEnd;
                                }
                                File.Move(stem+".bin",stem+".wav"); track.Input=stem+".wav";
                            } catch(InvalidDataException) { track.Input=stem+".bin"; }
                        } else {
                            File.WriteAllBytes(stem+".bin",bytes); track.Input=stem+".bin";
                        }
                    } catch(OperationCanceledException) { throw; }
                      catch(Exception ex) { track.InputError=ex.Message; }
                }
            } catch(OperationCanceledException) { throw; }
              catch(Exception ex) { foreach(Track t in group) t.InputError=ex.Message; }
        }
    }
}
}
