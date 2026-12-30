using System;
using System.IO;
using System.Text;
using System.Threading;

namespace AdventureOST {
public sealed class Pcm {
    public int Rate, Channels;
    public byte[] Data, LoopData;
    public int LoopStart=-1, LoopEnd=-1; // frame indices, end exclusive
    public int Frames { get { return Data.Length/(Channels*2); } }
    public bool Looped { get { return LoopStart>=0 && LoopEnd>LoopStart && LoopEnd<=Frames; } }
}
public static class Wave {
    public static Pcm Read(byte[] b) {
        if(b.Length<12 || Bin.Str(b,0,4)!="RIFF" || Bin.Str(b,8,4)!="WAVE") throw new InvalidDataException("Expected RIFF WAVE");
        int p=12, rate=0, ch=0, bits=0, format=0, align=0, dataAt=-1, dataLen=0, ls=-1, le=-1;
        while(p<=b.Length-8) {
            string id=Bin.Str(b,p,4); int n=Bin.Size(Bin.U32(b,p+4,false)); int start=p+8;
            Bin.Need(b,start,n);
            if(id=="fmt ") {
                if(n<16) throw new InvalidDataException("Short WAV fmt");
                format=Bin.U16(b,start,false); ch=Bin.U16(b,start+2,false);
                rate=Bin.Size(Bin.U32(b,start+4,false)); align=Bin.U16(b,start+12,false); bits=Bin.U16(b,start+14,false);
            } else if(id=="data" && dataAt<0) { dataAt=start; dataLen=n; }
            else if(id=="smpl" && n>=60 && Bin.U32(b,start+28,false)>0) {
                uint type=Bin.U32(b,start+40,false), a=Bin.U32(b,start+44,false), z=Bin.U32(b,start+48,false);
                if(type==0 && a<Int32.MaxValue && z<Int32.MaxValue) { ls=(int)a; le=(int)z+1; }
            }
            long next=(long)start+n+(n&1); if(next>b.Length) break; p=(int)next;
        }
        if(format!=1 || bits!=16 || ch<1 || ch>2 || rate<4000 || rate>192000 || align!=ch*2 || dataAt<0 || dataLen%align!=0)
            throw new InvalidDataException("Only mono/stereo PCM16 WAV is read directly");
        Pcm pcm=new Pcm{Rate=rate,Channels=ch,Data=Bin.Slice(b,dataAt,dataLen),LoopStart=ls,LoopEnd=le};
        if(ls>=0 && !pcm.Looped) throw new InvalidDataException("WAV loop outside sample data");
        return pcm;
    }
    public static void Write(string path,Pcm a,int repeats,double targetSeconds,double fadeSeconds,CancellationToken token) {
        if(repeats<1 || repeats>100 || targetSeconds<0 || targetSeconds>7200 || fadeSeconds<0 || fadeSeconds>120)
            throw new ArgumentOutOfRangeException("Invalid loop or fade setting");
        long frames=a.Looped ? (long)a.LoopEnd+(long)(repeats-1)*(a.LoopEnd-a.LoopStart) : a.Frames;
        if(a.Looped && targetSeconds>0) frames=Math.Max(1,(long)Math.Round(targetSeconds*a.Rate));
        int stride=a.Channels*2;
        if(frames*stride>1500000000L) throw new InvalidDataException("Output exceeds 1.5 GB limit");
        long fade=Math.Min(frames,(long)Math.Round(fadeSeconds*a.Rate));
        using(BinaryWriter w=new BinaryWriter(File.Open(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))) {
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write((uint)(36+frames*stride)); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write((uint)16); w.Write((ushort)1); w.Write((ushort)a.Channels); w.Write((uint)a.Rate);
            w.Write((uint)(a.Rate*stride)); w.Write((ushort)stride); w.Write((ushort)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write((uint)(frames*stride));
            byte[] buf=new byte[65536-(65536%stride)]; long done=0;
            while(done<frames) {
                token.ThrowIfCancellationRequested();
                int n=(int)Math.Min(buf.Length/stride,frames-done);
                for(int i=0;i<n;i++) {
                    long t=done+i; int source; byte[] data=a.Data;
                    if(!a.Looped || t<a.LoopEnd) source=(int)t;
                    else {
                        int rel=(int)((t-a.LoopEnd)%(a.LoopEnd-a.LoopStart));
                        if(a.LoopData!=null) { data=a.LoopData; source=rel; }
                        else source=a.LoopStart+rel;
                    }
                    double gain=fade>0 && t>=frames-fade ? (double)(frames-1-t)/fade : 1;
                    for(int c=0;c<a.Channels;c++) {
                        int q=source*stride+c*2; int v=(short)(data[q]|(data[q+1]<<8));
                        short sample=(short)Math.Round(v*gain); int o=i*stride+c*2;
                        buf[o]=(byte)sample; buf[o+1]=(byte)(sample>>8);
                    }
                }
                w.Write(buf,0,n*stride); done+=n;
            }
        }
    }
}
public static class Dsp {
    static int NibbleToFrame(uint n) {
        if(n%16<2) throw new InvalidDataException("DSP loop address points at frame header");
        return checked((int)(n/16*14+n%16-2));
    }
    public static Pcm Decode(byte[] b) {
        Bin.Need(b,0,0x60);
        int samples=Bin.Size(Bin.U32(b,0,true)), rate=Bin.Size(Bin.U32(b,8,true));
        uint nibbles=Bin.U32(b,4,true); int loop=Bin.U16(b,0x0c,true), format=Bin.U16(b,0x0e,true);
        if(samples<1 || samples>100000000 || rate<4000 || rate>192000 || format!=0 || loop>1)
            throw new InvalidDataException("Invalid DSP header");
        long bytes=((long)samples+13)/14*8;
        if(bytes>b.Length-0x60 || nibbles < (uint)(samples+2*((samples+13)/14)))
            throw new InvalidDataException("DSP sample data is truncated");
        int[] coefs=new int[16]; for(int i=0;i<16;i++) coefs[i]=(short)Bin.U16(b,0x1c+2*i,true);
        int h1=(short)Bin.U16(b,0x40,true), h2=(short)Bin.U16(b,0x42,true);
        byte[] data=DecodeRange(b,coefs,0,samples,h1,h2,-1);
        Pcm pcm=new Pcm{Rate=rate,Channels=1,Data=data};
        if(loop==1) {
            int a=NibbleToFrame(Bin.U32(b,0x10,true)), z=NibbleToFrame(Bin.U32(b,0x14,true))+1;
            if(a<0 || z<=a || z>samples) throw new InvalidDataException("DSP loop outside samples");
            pcm.LoopStart=a; pcm.LoopEnd=z;
            pcm.LoopData=DecodeRange(b,coefs,a,z,(short)Bin.U16(b,0x46,true),(short)Bin.U16(b,0x48,true),Bin.U16(b,0x44,true)&255);
        }
        return pcm;
    }
    static byte[] DecodeRange(byte[] b,int[] coef,int start,int end,int h1,int h2,int firstPs) {
        byte[] result=new byte[checked((end-start)*2)];
        for(int n=start;n<end;n++) {
            int frame=n/14, within=n%14, off=0x60+frame*8;
            int ps=(n==start && firstPs>=0)?firstPs:b[off];
            if(n!=start && within!=0) ps=b[off];
            int predictor=ps>>4, shift=ps&15;
            if(predictor>7) throw new InvalidDataException("Invalid DSP predictor");
            int packed=b[off+1+within/2], nib=(within%2==0)?packed>>4:packed&15;
            if(nib>=8) nib-=16;
            long x=(((long)nib<<shift)<<11)+(long)coef[predictor*2]*h1+(long)coef[predictor*2+1]*h2+1024;
            int v=(int)Math.Max(-32768,Math.Min(32767,x>>11)); h2=h1; h1=v;
            int q=(n-start)*2; result[q]=(byte)v; result[q+1]=(byte)(v>>8);
        }
        return result;
    }
}
}
