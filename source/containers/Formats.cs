using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace AdventureOST {
public static class Bin {
    public static void Need(byte[] b, int p, int n) {
        if(p<0 || n<0 || p>b.Length-n) throw new InvalidDataException("Truncated data at 0x"+p.ToString("X"));
    }
    public static int U16(byte[] b,int p,bool be) { Need(b,p,2); return be ? (b[p]<<8)|b[p+1] : b[p]|(b[p+1]<<8); }
    public static uint U32(byte[] b,int p,bool be) {
        Need(b,p,4);
        return be ? ((uint)b[p]<<24)|((uint)b[p+1]<<16)|((uint)b[p+2]<<8)|b[p+3]
                  : (uint)b[p]|((uint)b[p+1]<<8)|((uint)b[p+2]<<16)|((uint)b[p+3]<<24);
    }
    public static string Str(byte[] b,int p,int n) { Need(b,p,n); return Encoding.ASCII.GetString(b,p,n); }
    public static byte[] Slice(byte[] b,int p,int n) { Need(b,p,n); byte[] a=new byte[n]; Buffer.BlockCopy(b,p,a,0,n); return a; }
    public static int Size(uint n) { if(n>Int32.MaxValue) throw new InvalidDataException("Size too large"); return (int)n; }
    public static byte[] ReadFile(string path) {
        FileInfo f=new FileInfo(path);
        if(f.Length>536870912L) throw new InvalidDataException("Input exceeds 512 MiB safety limit");
        return File.ReadAllBytes(path);
    }
}

public sealed class ArchiveEntry {
    public string Name;
    public int Offset, Length;
}
public static class At7 {
    const int Max=536870912;
    // AT7P uses an LZ window with MSB-first flags and a 12-bit backward distance.
    public static byte[] Unpack(byte[] input,CancellationToken token=default(CancellationToken)) {
        using(MemoryStream output=new MemoryStream()) {
            int p=0; bool ended=false;
            while(p<input.Length) {
                token.ThrowIfCancellationRequested();
                Bin.Need(input,p,4); string id=Bin.Str(input,p,4);
                if(id=="AT7E") { ended=true; break; }
                Bin.Need(input,p,6); int field=Bin.U16(input,p+4,false);
                if(id!="AT7P" && id!="AT7X") throw new InvalidDataException("Unknown AT7 block "+id+" at "+p);
                // AT7P stores total block length; AT7X stores raw payload length.
                int len=id=="AT7X"?field+6:field;
                if(len<6 || p>input.Length-len) throw new InvalidDataException("Invalid AT7 block size");
                int end=p+len; p+=6; long begin=output.Length;
                if(id=="AT7X") { output.Write(input,p,end-p); p=end; }
                else {
                    while(p<end) {
                        int flags=input[p++];
                        for(int bit=7;bit>=0 && p<end;bit--) {
                            if((flags&(1<<bit))!=0) output.WriteByte(input[p++]);
                            else {
                                if(p>end-2) throw new InvalidDataException("Truncated AT7P reference");
                                int word=(input[p]<<8)|input[p+1]; p+=2;
                                int count=(word>>12)+3, distance=0x1000-(word&0xFFF);
                                if(distance>output.Length) throw new InvalidDataException("Invalid AT7P back reference");
                                for(int i=0;i<count;i++) {
                                    long pos=output.Position; output.Position=pos-distance;
                                    int v=output.ReadByte(); output.Position=pos; output.WriteByte((byte)v);
                                }
                            }
                            if(output.Length>Max || output.Length-begin>0xC000+18) throw new InvalidDataException("AT7 expansion limit exceeded");
                        }
                    }
                }
                if(output.Length>Max) throw new InvalidDataException("AT7 expansion limit exceeded");
            }
            if(!ended) throw new InvalidDataException("AT7E terminator missing");
            return output.ToArray();
        }
    }
    public static List<ArchiveEntry> Table(byte[] raw) {
        List<ArchiveEntry> entries=new List<ArchiveEntry>(); int p=0;
        while(p<=raw.Length-28 && entries.Count<100000) {
            if(Bin.U32(raw,p,true)==0 && raw[p+4]==0x7C &&
                Enumerable.Range(p+5,23).All(i=>raw[i]==0)) {
                foreach(ArchiveEntry e in entries)
                    if(e.Offset<p+28) throw new InvalidDataException("AT7 entry overlaps table");
                return entries;
            }
            int off=Bin.Size(Bin.U32(raw,p,true)), len=Bin.Size(Bin.U32(raw,p+4,true));
            int z=p+8; while(z<p+28 && raw[z]!=0) z++;
            if(z==p+8 || z==p+28) throw new InvalidDataException("Invalid AT7 name");
            string name=new UTF8Encoding(false,true).GetString(raw,p+8,z-p-8);
            if(name.IndexOfAny(new char[]{'\\','/',':','\r','\n'})>=0 || name=="." || name=="..")
                throw new InvalidDataException("Unsafe AT7 name");
            if(off<0 || len<0 || off>raw.Length-len) throw new InvalidDataException("AT7 entry outside archive: "+name);
            entries.Add(new ArchiveEntry{Name=name,Offset=off,Length=len}); p+=28;
        }
        throw new InvalidDataException("AT7 file table terminator missing");
    }
}

public sealed class DseReport {
    public string Magic, Name, Detail;
    public bool BigEndian;
}
public static class Dse {
    static readonly int[] Pauses={96,72,64,48,36,32,24,18,16,12,9,8,6,4,3,2};
    public static bool IsSequence(string magic) { return magic=="smdB"||magic=="smdL"||magic=="SMDB"||magic=="SMDL"||magic=="smdb"||magic=="smdl"; }
    public static bool IsBank(string magic) { return magic=="swdB"||magic=="swdL"||magic=="SWDB"||magic=="SWDL"||magic=="swdb"||magic=="swdl"; }
    public static bool IsEffect(string magic) { return magic=="sedB"||magic=="sedL"||magic=="SEDB"||magic=="SEDL"||magic=="sedb"||magic=="sedl"; }
    public static DseReport Inspect(byte[] b) {
        Bin.Need(b,0,64); string magic=Bin.Str(b,0,4);
        if(!IsSequence(magic) && !IsBank(magic) && !IsEffect(magic)) throw new InvalidDataException("Unknown DSE signature");
        bool be=Char.ToUpperInvariant(magic[3])=='B';
        StringBuilder s=new StringBuilder();
        s.AppendLine("Signature: "+magic+"; byte order: "+(be?"BE":"LE"));
        uint declared=Bin.U32(b,8,be);
        s.AppendLine("Declared length: "+declared+"; actual: "+b.Length+"; version: 0x"+Bin.U16(b,12,be).ToString("X4"));
        if(declared<64 || declared>b.Length) throw new InvalidDataException("DSE declared length outside file");
        int stop=(int)declared, p=64;
        string name=Encoding.ASCII.GetString(b,32,16).TrimEnd('\0','\u00aa',' ');
        s.AppendLine("Header name: "+name);
        if(IsSequence(magic)) {
            Bin.Need(b,64,64);
            if(!String.Equals(Bin.Str(b,64,4),"song",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Expected song chunk at 0x40");
            s.AppendLine("Song tick field (DS layout): "+Bin.U16(b,0x52,be)+"; track count: "+b[0x56]);
            p=128;
        } else if(IsBank(magic)) {
            Bin.Need(b,64,16);
            s.AppendLine("DS-layout bank slots: samples="+Bin.U16(b,0x46,be)+" programs="+Bin.U16(b,0x48,be));
            p=80;
        } else {
            s.AppendLine("DSE effect container. Event layout and playback require verification.");
            return new DseReport{Magic=magic,Name=name,BigEndian=be,Detail=s.ToString()};
        }
        int chunks=0;
        while(p<=stop-16 && chunks++<4096) {
            string id=Bin.Str(b,p,4); int n=Bin.Size(Bin.U32(b,p+12,be));
            if(id.Any(c=>c<32||c>126)) { s.AppendLine("Unrecognized chunk at 0x"+p.ToString("X")); break; }
            if(n>stop-p-16) { s.AppendLine("Invalid chunk length at 0x"+p.ToString("X")); break; }
            s.Append("0x"+p.ToString("X")+" "+id+" "+n);
            if(String.Equals(id,"trk ",StringComparison.OrdinalIgnoreCase) && n>=4) {
                s.AppendLine(" track="+b[p+16]+" channel="+b[p+17]);
                InspectEvents(b,p+20,p+16+n,be,s);
            } else {
                s.AppendLine();
                if(IsBank(magic) && String.Equals(id,"wavi",StringComparison.OrdinalIgnoreCase))
                    InspectWavi(b,p,n,be,Bin.U16(b,0x46,be),s);
                if(IsBank(magic) && String.Equals(id,"prgi",StringComparison.OrdinalIgnoreCase))
                    InspectPrograms(b,p,n,be,Bin.U16(b,0x48,be),s);
            }
            p+=16+n;
            if(String.Equals(id,"trk ",StringComparison.OrdinalIgnoreCase)) p=(p+3)&~3;
            if(String.Equals(id,"eoc ",StringComparison.OrdinalIgnoreCase)||String.Equals(id,"eod ",StringComparison.OrdinalIgnoreCase)) break;
        }
        s.AppendLine("Wii layout and playback are unverified. DS-derived fields are diagnostic only.");
        return new DseReport{Magic=magic,Name=name,BigEndian=be,Detail=s.ToString()};
    }
    // These offsets describe the documented DS layout. For BE banks the result
    // remains a hypothesis until compared with a user-provided Wii bank.
    static void InspectWavi(byte[] b,int chunk,int length,bool be,int slots,StringBuilder s) {
        int start=chunk+16, end=start+length;
        if(slots>4096 || slots*2>length) { s.AppendLine("  Invalid DS-layout sample pointer table"); return; }
        int found=0;
        for(int i=0;i<slots;i++) {
            int rel=Bin.U16(b,start+i*2,be);
            if(rel==0) continue;
            int q=start+rel;
            if(rel<slots*2 || q>end-64 || Bin.U16(b,q,be)!=0x01AA) {
                s.AppendLine("  sample slot "+i+": unverified pointer/marker"); continue;
            }
            uint rate=Bin.U32(b,q+0x20,be), pos=Bin.U32(b,q+0x24,be);
            uint loop=Bin.U32(b,q+0x28,be), len=Bin.U32(b,q+0x2c,be);
            s.AppendLine("  sample slot="+i+" id="+Bin.U16(b,q+2,be)+" format=0x"+Bin.U16(b,q+0x12,be).ToString("X4")+
                " rate="+rate+" dataOffset="+pos+" loopFlag="+b[q+0x15]+" loopStartWords="+loop+" loopLengthWords="+len+
                " root="+b[q+6]+" env="+BitConverter.ToString(b,q+0x38,7));
            found++;
        }
        s.AppendLine("  DS-layout sample records: "+found);
    }
    static void InspectPrograms(byte[] b,int chunk,int length,bool be,int slots,StringBuilder s) {
        int start=chunk+16, end=start+length;
        if(slots>4096 || slots*2>length) { s.AppendLine("  Invalid DS-layout program pointer table"); return; }
        for(int i=0;i<slots;i++) {
            int rel=Bin.U16(b,start+i*2,be); if(rel==0) continue;
            int q=start+rel;
            if(rel<slots*2 || q>end-16) { s.AppendLine("  program "+i+": unverified pointer"); continue; }
            int splits=Bin.U16(b,q+2,be), lfos=b[q+11];
            long splitAt=(long)q+16+lfos*16+16;
            if(splitAt+(long)splits*48>end) { s.AppendLine("  program "+i+": DS-layout bounds mismatch"); continue; }
            s.AppendLine("  program slot="+i+" id="+Bin.U16(b,q,be)+" splits="+splits+" LFOs="+lfos);
            for(int j=0;j<Math.Min(splits,128);j++) {
                int z=(int)splitAt+j*48;
                s.AppendLine("    split "+j+" sample="+Bin.U16(b,z+0x12,be)+" keys="+b[z+4]+".."+b[z+5]+" velocity="+b[z+8]+".."+b[z+9]);
            }
        }
    }
    static void InspectEvents(byte[] b,int p,int end,bool be,StringBuilder s) {
        long tick=0; int last=0, count=0;
        while(p<end && count++<100000) {
            int at=p, op=b[p++];
            if(op<0x80) {
                if(p>=end) break;
                int data=b[p++], extra=(data>>6)&3;
                if(p>end-extra) break;
                p+=extra;
            } else if(op<=0x8F) { last=Pauses[op-0x80]; tick+=last; }
            else if(op==0x90) tick+=last;
            else if(op>=0x91 && op<=0x94) {
                int n=op==0x94?3:op==0x93?2:1;
                if(p>end-n) break;
                if(be && n>1) { s.AppendLine("  Multi-byte delay needs Wii verification at 0x"+at.ToString("X")); break; }
                int v=0; for(int i=0;i<n;i++) v|=b[p++]<<(8*i);
                last=op==0x91?last+v:v; tick+=last;
            } else if(op==0x98) { s.AppendLine("  End at tick "+tick+" (provisional)"); break; }
            else if(op==0x99) s.AppendLine("  Loop marker at tick "+tick+" (provisional)");
            else if(op==0xA0||op==0xA1||op==0xA4||op==0xA5||op==0xAC) {
                if(p>=end) break;
                if(op==0xAC||op==0xA4||op==0xA5) s.AppendLine("  Event 0x"+op.ToString("X2")+" value "+b[p]+" at tick "+tick);
                p++;
            } else { s.AppendLine("  Unknown event 0x"+op.ToString("X2")+" at 0x"+at.ToString("X")+"; analysis stopped"); break; }
        }
    }
}
}
