using System;
using System.IO;
using System.Text;
using System.Threading;

namespace AdventureExport {
public sealed class LoopProof {
    public long Start { get; set; }
    public long End { get; set; }
    public long ComparedFrames { get; set; }
    public long? FirstMismatchFrame { get; set; }
    public bool NonSilent { get; set; }
    public bool SampleExact { get; set; }
    public string Scope { get; set; }
    public string Reason { get; set; }
}
public sealed class CycleDifference {
    public bool Available { get; set; }
    public bool NonSilent { get; set; }
    public bool SampleExact { get; set; }
    public long ComparedFrames { get; set; }
    public long DifferentFrames { get; set; }
    public long DifferentChannelSamples { get; set; }
    public long? FirstDifferentOffset { get; set; }
    public long? LastDifferentOffset { get; set; }
    public int PeakAbsoluteDifference { get; set; }
}
public sealed class LoopSearch {
    public bool Found { get; set; } public int Candidates { get; set; }
    public bool Limited { get; set; } public LoopProof Proof { get; set; }
    public string Scope { get; set; }
}
public sealed class PcmReader : IDisposable {
    readonly FileStream stream;
    readonly BinaryReader reader;
    long dataOffset, dataBytes;
    public int Rate { get; private set; }
    public int Channels { get; private set; }
    public int Peak { get; private set; }
    public long? LoopStart { get; private set; }
    public long? LoopEnd { get; private set; }
    public string LoopNote { get; private set; }
    public long Frames { get { return dataBytes/(Channels*2); } }
    static string Four(BinaryReader r) { return Encoding.ASCII.GetString(r.ReadBytes(4)); }
    public PcmReader(string path) {
        stream=File.OpenRead(path); reader=new BinaryReader(stream);
        try {
            if(Four(reader)!="RIFF") throw new InvalidDataException("Only RIFF WAV is supported directly.");
            uint riff=reader.ReadUInt32();
            if(Four(reader)!="WAVE" || (long)riff+8>stream.Length) throw new InvalidDataException("Invalid RIFF WAV.");
            bool fmt=false, data=false; long limit=(long)riff+8;
            while(stream.Position+8<=limit) {
                string id=Four(reader); uint size=reader.ReadUInt32(); long at=stream.Position, next=at+size+(size&1);
                if(at+size>limit || next>stream.Length) throw new InvalidDataException("Invalid WAV chunk size.");
                if(id=="fmt ") {
                    if(size<16) throw new InvalidDataException("Invalid fmt chunk.");
                    int type=reader.ReadUInt16(); Channels=reader.ReadUInt16(); Rate=reader.ReadInt32();
                    int bytesPerSecond=reader.ReadInt32(), align=reader.ReadUInt16(), bits=reader.ReadUInt16();
                    if(type==0xfffe) {
                        if(size<40) throw new InvalidDataException("Invalid extensible WAV.");
                        int extra=reader.ReadUInt16(); reader.ReadUInt16(); reader.ReadUInt32();
                        byte[] guid=reader.ReadBytes(16);
                        if(extra<22 || !new Guid(guid).Equals(new Guid("00000001-0000-0010-8000-00aa00389b71"))) throw new InvalidDataException("WAV is not PCM.");
                    } else if(type!=1) throw new InvalidDataException("WAV is not PCM.");
                    if((Channels!=1 && Channels!=2) || Rate<8000 || Rate>192000 || bits!=16 || align!=Channels*2 || bytesPerSecond!=Rate*align)
                        throw new InvalidDataException("Expected mono/stereo 16-bit PCM WAV.");
                    fmt=true;
                } else if(id=="data" && !data) { dataOffset=at; dataBytes=size; data=true; }
                else if(id=="smpl" && size<36) LoopNote="Truncated WAV smpl metadata.";
                else if(id=="smpl" && size>=36) {
                    stream.Position=at+28; uint count=reader.ReadUInt32();
                    if(count>0) {
                        if(size<60) LoopNote="Truncated WAV smpl loop.";
                        else {
                            stream.Position=at+40; uint type=reader.ReadUInt32(), start=reader.ReadUInt32(), end=reader.ReadUInt32();
                            if(type==0 && end>=start) { LoopStart=start; LoopEnd=(long)end+1; }
                            else LoopNote="Unsupported WAV smpl loop type or range.";
                        }
                    }
                }
                stream.Position=next;
            }
            if(!fmt || !data || dataBytes==0 || dataBytes%(Channels*2)!=0) throw new InvalidDataException("Missing or misaligned PCM data.");
            if(LoopEnd.HasValue && (LoopStart.Value>=LoopEnd.Value || LoopEnd.Value>Frames)) {
                LoopStart=null; LoopEnd=null; LoopNote="WAV smpl loop outside audio.";
            }
        } catch { reader.Dispose(); throw; }
    }
    // Only the positive one-shot gate may use this range.
    public long[] NonLoopEdgeRange(CancellationToken token) {
          // Only digital silence may be trimmed. Quiet audio and reverb are retained.
          const int threshold=0;
        int align=Channels*2;
        byte[] buffer=new byte[65536-(65536%align)];
        Func<int,bool> quiet=delegate(int index) {
            for(int ch=0;ch<Channels;ch++) {
                int j=index*align+ch*2;
                int sample=(short)(buffer[j]|(buffer[j+1]<<8));
                if(Math.Abs(sample)>threshold) return false;
            }
            return true;
        };
        long first=0;
        while(first<Frames) {
            token.ThrowIfCancellationRequested();
            int n=(int)Math.Min(Frames-first,buffer.Length/align);
            ReadAt(first,buffer,n*align);
            int i=0; while(i<n && quiet(i)) i++;
            first+=i; if(i<n) break;
        }
        if(first==Frames) return new long[]{0,Frames};
        long end=Frames;
        while(end>first) {
            token.ThrowIfCancellationRequested();
            int n=(int)Math.Min(end-first,buffer.Length/align);
            ReadAt(end-n,buffer,n*align);
            int i=n-1; while(i>=0 && quiet(i)) i--;
            end-=n-1-i; if(i>=0) break;
        }
        long half=Rate/2;
        return new long[]{first>=Rate?first-half:0,Frames-end>=Rate?end+half:Frames};
    }
    public void Render(string path,bool loop,long start,long end,long count,long fade,CancellationToken token,PcmReader loopReader=null,long sourceOffset=0) {
        int align=Channels*2; long bytes=checked(count*align);
        if(sourceOffset<0 || sourceOffset>Frames || (!loop && count>Frames-sourceOffset))
            throw new InvalidDataException("PCM source offset outside audio.");
        if(bytes>UInt32.MaxValue-36) throw new InvalidDataException("Output exceeds RIFF size limit.");
        if(loopReader!=null && (loopReader.Rate!=Rate || loopReader.Channels!=Channels || loopReader.Frames!=end-start))
            throw new InvalidDataException("DSP loop PCM format mismatch.");
        byte[] buf=new byte[65536-(65536%align)];
        using(FileStream output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(BinaryWriter w=new BinaryWriter(output)) {
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write((uint)(bytes+36)); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write((uint)16); w.Write((ushort)1); w.Write((ushort)Channels); w.Write(Rate); w.Write(Rate*align);
            w.Write((ushort)align); w.Write((ushort)16); w.Write(Encoding.ASCII.GetBytes("data")); w.Write((uint)bytes);
            long produced=0, pos=sourceOffset; bool repeating=false;
            while(produced<count) {
                token.ThrowIfCancellationRequested();
                long limit=loop?end:Frames;
                if(pos==limit) { if(!loop) throw new InvalidDataException("Input ended before output target."); pos=start; repeating=true; }
                long n=Math.Min(Math.Min(limit-pos,count-produced),buf.Length/align);
                if(n<=0) throw new InvalidDataException("Invalid render range.");
                int size=checked((int)n*align);
                PcmReader source=repeating && loopReader!=null?loopReader:this;
                source.stream.Position=source.dataOffset+(source==this?pos:pos-start)*align;
                int read=0; while(read<size) { int got=source.stream.Read(buf,read,size-read); if(got==0) throw new EndOfStreamException(); read+=got; }
                if(fade>0 && produced+n>count-fade) {
                    for(int frame=0;frame<n;frame++) {
                        long remaining=count-1-(produced+frame);
                        if(remaining>=fade) continue;
                        double gain=(double)remaining/fade;
                        for(int ch=0;ch<Channels;ch++) {
                            int i=frame*align+ch*2; short sample=(short)(buf[i]|(buf[i+1]<<8));
                            short v=(short)Math.Round(sample*gain,MidpointRounding.AwayFromZero);
                            buf[i]=(byte)v; buf[i+1]=(byte)(v>>8);
                        }
                    }
                }
                for(int i=0;i<size;i+=2) {
                    int v=Math.Abs((int)(short)(buf[i]|(buf[i+1]<<8))); if(v>Peak) Peak=v;
                }
                w.Write(buf,0,size); produced+=n; pos+=n;
            }
        }
    }
    public bool IsSilent(CancellationToken token) {
        byte[] buffer=new byte[65536]; int align=Channels*2;
        for(long frame=0;frame<Frames;) {
            token.ThrowIfCancellationRequested();
            int n=(int)Math.Min(Frames-frame,buffer.Length/align), size=n*align;
            ReadAt(frame,buffer,size);
            for(int i=0;i<size;i++) if(buffer[i]!=0) return false;
            frame+=n;
        }
        return true;
    }
    public LoopProof ProveWindow(long first,long second,long frames,CancellationToken token) {
        var proof=new LoopProof { Start=first,End=second,Scope="Exact PCM comparison of two bounded windows." };
        if(first<0 || second<=first || frames<=0 || first>Frames-frames || second>Frames-frames) {
            proof.Reason="Invalid comparison window."; return proof;
        }
        int align=Channels*2, capacity=65536-(65536%align);
        byte[] a=new byte[capacity], b=new byte[capacity];
        for(long done=0;done<frames;) {
            token.ThrowIfCancellationRequested();
            int count=(int)Math.Min(frames-done,capacity/align), size=count*align;
            ReadAt(first+done,a,size); ReadAt(second+done,b,size);
            for(int i=0;i<size;i++) {
                if(a[i]!=0) proof.NonSilent=true;
                if(a[i]!=b[i]) { proof.FirstMismatchFrame=first+done+i/align;
                    proof.ComparedFrames=done+i/align; proof.Reason="PCM windows differ."; return proof; }
            }
            done+=count; proof.ComparedFrames=done;
        }
        proof.SampleExact=proof.NonSilent;
        if(!proof.NonSilent) proof.Reason="Comparison window is silent.";
        return proof;
    }
    // Scan the entire adjacent cycles. A mismatch does not stop the audit.
    public CycleDifference MeasureCycle(long start,long end,CancellationToken token) {
        var result=new CycleDifference();
        if(start<0 || end<=start || end>Frames || end-start>Frames-end) return result;
        int align=Channels*2, capacity=65536-(65536%align);
        byte[] a=new byte[capacity], b=new byte[capacity];
        long length=end-start, done=0;
        while(done<length) {
            token.ThrowIfCancellationRequested();
            int count=(int)Math.Min(length-done,capacity/align), size=count*align;
            ReadAt(start+done,a,size); ReadAt(end+done,b,size);
            for(int frame=0;frame<count;frame++) {
                bool different=false;
                for(int ch=0;ch<Channels;ch++) {
                    int i=frame*align+ch*2;
                    int x=(short)(a[i]|a[i+1]<<8), y=(short)(b[i]|b[i+1]<<8);
                    if(x!=0 || y!=0) result.NonSilent=true;
                    if(x==y) continue;
                    different=true; ++result.DifferentChannelSamples;
                    result.PeakAbsoluteDifference=Math.Max(result.PeakAbsoluteDifference,Math.Abs(x-y));
                }
                if(different) {
                    long offset=done+frame;
                    if(!result.FirstDifferentOffset.HasValue) result.FirstDifferentOffset=offset;
                    result.LastDifferentOffset=offset; ++result.DifferentFrames;
                }
            }
            done+=count;
        }
        result.Available=true; result.ComparedFrames=done;
        result.SampleExact=result.NonSilent && result.DifferentChannelSamples==0;
        return result;
    }
    public LoopProof ProveLoop(long start,long end,CancellationToken token) {
        LoopProof proof=new LoopProof { Start=start,End=end,Scope="Two adjacent complete PCM cycles only; song identity and isolation remain unverified." };
        if(start<0 || end<=start || end>Frames) { proof.Reason="Invalid loop range."; return proof; }
        long length=end-start;
        if(length>(Frames-end)) { proof.Reason="A second complete cycle is not present."; return proof; }
        int align=Channels*2, capacity=65536-(65536%align);
        byte[] a=new byte[capacity], b=new byte[capacity];
        long done=0;
        while(done<length) {
            token.ThrowIfCancellationRequested();
            int frames=(int)Math.Min(length-done,capacity/align), size=frames*align;
            ReadAt(start+done,a,size); ReadAt(end+done,b,size);
            for(int i=0;i<size;i++) {
                if(a[i]!=0) proof.NonSilent=true;
                if(a[i]!=b[i]) {
                    proof.ComparedFrames=done+i/align;
                    proof.FirstMismatchFrame=start+done+i/align;
                    proof.Reason="PCM differs between complete cycles."; return proof;
                }
            }
            done+=frames; proof.ComparedFrames=done;
        }
        proof.SampleExact=proof.NonSilent;
        proof.Reason=proof.NonSilent?"Both complete cycles match byte-for-byte.":"Both cycles are silent; no musical loop evidence.";
        return proof;
    }
    static uint Frame(byte[] bytes,int p,int channels) {
        uint v=(uint)(bytes[p]|bytes[p+1]<<8);
        if(channels==2) v|=(uint)(bytes[p+2]|bytes[p+3]<<8)<<16;
        return v;
    }
    // Search a bounded period range at an explicitly supplied loop start. Anchor
    // matches are only a prefilter; each result must pass a full two-cycle comparison.
    public LoopSearch FindLoop(long start,long minLength,long maxLength,CancellationToken token) {
        if(start<0 || minLength<128 || maxLength<minLength || maxLength>20000000 || start>Frames)
            throw new InvalidDataException("Invalid search range; periods must be 128–20000000 frames.");
        LoopSearch result=new LoopSearch { Scope="PCM repetition only; BGM identity, isolation and game loop remain unverified." };
        maxLength=Math.Min(maxLength,(Frames-start)/2);
        if(maxLength<minLength) return result;
        int align=Channels*2, anchor=128, probe=(int)Math.Min(minLength,4096);
        byte[] head=new byte[probe*align]; ReadAt(start,head,head.Length);
        int offset=-1; long best=0;
        for(int p=0;p+anchor<=probe;p+=anchor) {
            long variation=0; uint last=Frame(head,p*align,Channels);
            for(int j=1;j<anchor;j++) { uint v=Frame(head,(p+j)*align,Channels); if(v!=last) variation++; last=v; }
            if(variation>best) { best=variation; offset=p; }
        }
        if(offset<0) return result;
        uint[] pattern=new uint[anchor]; int[] prefix=new int[anchor];
        for(int j=0;j<anchor;j++) pattern[j]=Frame(head,(offset+j)*align,Channels);
        for(int j=1,k=0;j<anchor;j++) {
            while(k>0 && pattern[j]!=pattern[k]) k=prefix[k-1];
            if(pattern[j]==pattern[k]) k++; prefix[j]=k;
        }
        byte[] block=new byte[65536-(65536%align)]; int matched=0;
        long cursor=start+minLength+offset, limit=start+maxLength+offset+anchor;
        while(cursor<limit) {
            token.ThrowIfCancellationRequested();
            int count=(int)Math.Min(limit-cursor,block.Length/align); ReadAt(cursor,block,count*align);
            for(int j=0;j<count;j++) {
                uint v=Frame(block,j*align,Channels);
                while(matched>0 && v!=pattern[matched]) matched=prefix[matched-1];
                if(v==pattern[matched]) matched++;
                if(matched!=anchor) continue;
                long end=cursor+j-anchor+1-offset;
                result.Candidates++; LoopProof proof=ProveLoop(start,end,token);
                if(proof.SampleExact) { result.Found=true; result.Proof=proof; return result; }
                if(result.Candidates>=64) { result.Limited=true; return result; }
                matched=prefix[matched-1];
            }
            cursor+=count;
        }
        return result;
    }
    public object Compare(long first,long second,long frames) {
        if(first<0 || second<0 || frames<=0 || first>Frames-frames || second>Frames-frames)
            throw new InvalidDataException("Comparison range outside PCM.");
        int align=Channels*2; byte[] a=new byte[65536-(65536%align)], b=new byte[a.Length];
        double sx=0,sy=0,xx=0,yy=0,xy=0,err=0; long equal=0, done=0;
        while(done<frames) {
            int n=(int)Math.Min(frames-done,a.Length/align), size=n*align;
            ReadAt(first+done,a,size); ReadAt(second+done,b,size);
            for(int i=0;i<size;i+=2) {
                int x=(short)(a[i]|(a[i+1]<<8)), y=(short)(b[i]|(b[i+1]<<8));
                sx+=x; sy+=y; xx+=(double)x*x; yy+=(double)y*y; xy+=(double)x*y;
                double d=x-y; err+=d*d; if(x==y) equal++;
            }
            done+=n;
        }
        double samples=(double)frames*Channels, den=(xx-sx*sx/samples)*(yy-sy*sy/samples);
        return new { Rate=Rate, Channels=Channels, Frames=frames, First=first, Second=second,
            Pearson=den>0?(xy-sx*sy/samples)/Math.Sqrt(den):0, RmsFirst=Math.Sqrt(xx/samples),
            RmsSecond=Math.Sqrt(yy/samples), RmsDifference=Math.Sqrt(err/samples), ExactSampleFraction=equal/samples,
            Status="waveform comparison only; song loop unconfirmed" };
    }
    internal byte[] ReadFrames(long frame,int count) {
        if(frame<0 || count<0 || frame>Frames-count) throw new ArgumentOutOfRangeException();
        byte[] bytes=new byte[checked(count*Channels*2)]; ReadAt(frame,bytes,bytes.Length); return bytes;
    }
    void ReadAt(long frame,byte[] buffer,int size) {
        stream.Position=dataOffset+frame*Channels*2; int n=0;
        while(n<size) { int got=stream.Read(buffer,n,size-n); if(got==0) throw new EndOfStreamException(); n+=got; }
    }
    public void Dispose() { reader.Dispose(); }
}
}
