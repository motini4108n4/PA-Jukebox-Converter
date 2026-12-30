using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace AdventureOST {
public sealed class SwdSample {
    public int Slot, Offset, Length, Frames, Rate, LoopStart=-1, LoopEnd=-1;
    public bool Looped { get { return LoopStart>=0 && LoopEnd>LoopStart; } }
    public string Description {
        get { return "slot "+Slot.ToString("D4")+" | "+Rate+" Hz | "+((double)Frames/Rate).ToString("F3")+
            " s | "+(Looped?"loop ["+LoopStart+","+LoopEnd+")":"no loop"); }
    }
}
public sealed class SwdScan {
    public int Slots, Empty, Unverified;
    public List<SwdSample> Samples=new List<SwdSample>();
}
public static class SwdDsp {
    static int Frame(uint nibble) {
        if(nibble%16<2 || nibble>Int32.MaxValue) return -1;
        return checked((int)(nibble/16*14+nibble%16-2));
    }
    // Wii WPAJ SWDB 0x0415: accept only independently self-consistent DSP headers.
    public static SwdScan Scan(byte[] b,CancellationToken token=default(CancellationToken)) {
        Bin.Need(b,0,0x50);
        if(!Dse.IsBank(Bin.Str(b,0,4)) || Char.ToUpperInvariant((char)b[3])!='B' || Bin.U16(b,12,true)!=0x0415)
            throw new NotSupportedException("Only big-endian SWDB version 0x0415 with embedded DSP samples is supported.");
        int end=Bin.Size(Bin.U32(b,8,true));
        if(end<0x50 || end>b.Length) throw new InvalidDataException("Invalid SWDB length.");
        int wav=-1, wavLen=0, pcm=-1, pcmLen=0, p=0x50;
        for(int count=0;p<=end-16 && count<4096;count++) {
            string id=Bin.Str(b,p,4);
            if(Bin.U32(b,p+8,false)!=16) throw new InvalidDataException("Unrecognized Wii SWDB chunk header.");
            int n=Bin.Size(Bin.U32(b,p+12,true));
            if(n>end-p-16) throw new InvalidDataException("SWDB chunk outside bank.");
            if(id=="wavi") { if(wav>=0) throw new InvalidDataException("Duplicate WAVI."); wav=p+16; wavLen=n; }
            if(id=="pcmd") { if(pcm>=0) throw new InvalidDataException("Duplicate PCMD."); pcm=p+16; pcmLen=n; }
            if(id=="eod ") break;
            long next=((long)p+16+n+15)&~15L;
            if(next<=p || next>end) throw new InvalidDataException("Invalid SWDB chunk alignment.");
            p=(int)next;
        }
        if(wav<0 || pcm<0) throw new NotSupportedException("SWDB has no embedded WAVI/PCMD pair; external references are not inferred.");
        int slots=Bin.U16(b,0x46,true);
        if(slots>32768 || slots*2>wavLen) throw new InvalidDataException("Invalid WAVI table.");
        SwdScan result=new SwdScan{Slots=slots};
        for(int i=0;i<slots;i++) {
            token.ThrowIfCancellationRequested();
            int rel=Bin.U16(b,wav+i*2,true);
            if(rel==0) { result.Empty++; continue; }
            if(rel<slots*2 || rel>wavLen-64) { result.Unverified++; continue; }
            int q=wav+rel;
            if(Bin.U16(b,q,true)!=0x01aa || Bin.U16(b,q+2,false)!=i || Bin.U16(b,q+0x12,true)!=0x0100) {
                result.Unverified++; continue;
            }
            uint pos=Bin.U32(b,q+0x24,true);
            if(pos>pcmLen || pcmLen-(long)pos<0x60) { result.Unverified++; continue; }
            int h=pcm+(int)pos;
            uint frames=Bin.U32(b,h,true), nibbles=Bin.U32(b,h+4,true), rate=Bin.U32(b,h+8,true);
            int loop=Bin.U16(b,h+12,true), format=Bin.U16(b,h+14,true);
            long blocks=((long)frames+13)/14, length=0x60+blocks*8;
            if(frames<1 || frames>100000000 || nibbles!=frames+2*blocks || rate<4000 || rate>192000 ||
                rate!=Bin.U32(b,q+0x20,true) || loop>1 || loop!=b[q+0x15] || format!=0 ||
                length>pcmLen-(long)pos) { result.Unverified++; continue; }
            int a=-1,z=-1;
            if(loop==1) {
                a=Frame(Bin.U32(b,h+0x10,true)); z=Frame(Bin.U32(b,h+0x14,true))+1;
                if(a<0 || z<=a || z>frames) { result.Unverified++; continue; }
            }
            result.Samples.Add(new SwdSample{Slot=i,Offset=h,Length=(int)length,Frames=(int)frames,Rate=(int)rate,LoopStart=a,LoopEnd=z});
        }
        return result;
    }
    public static Track MakeTrack(Track bank,byte[] bytes,SwdSample sample,Settings settings) {
        Track t=new Track{Id=bank.Id+"/sample_"+sample.Slot.ToString("D4"),Name="sample_"+sample.Slot.ToString("D4")+".dsp",
            Kind="DSP",Source=bank.Source,Bytes=bytes,Offset=sample.Offset,Length=sample.Length};
        settings.Apply(t); return t;
    }
}
}
