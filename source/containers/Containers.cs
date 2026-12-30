using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Linq;
using System.Threading;

namespace AdventureOST {
public sealed class U8Entry {
    public string Name;
    public int Offset, Length;
}
public static class Wad {
    static long Align(long n) { return (n+63)&~63L; }
    static byte[] ReadAt(FileStream f,long offset,int size) {
        if(offset<0 || size<0 || offset>f.Length-size) throw new InvalidDataException("WAD metadata outside file");
        byte[] b=new byte[size]; f.Position=offset; int done=0;
        while(done<size) { int n=f.Read(b,done,size-done); if(n==0) throw new EndOfStreamException(); done+=n; }
        return b;
    }
    // Inspect the public container header and TMD only. Never read the ticket or content.
    public static string Inspect(string path) {
        using(FileStream f=File.OpenRead(path)) {
            byte[] h=ReadAt(f,0,32);
            uint header=Bin.U32(h,0,true); int type=Bin.U16(h,4,true);
            if(header<32 || header>4096 || (type!=0x4973 && type!=0x6962))
                throw new InvalidDataException("Unrecognized WAD header");
            long cert=Bin.U32(h,8,true), crl=Bin.U32(h,12,true), ticket=Bin.U32(h,16,true);
            uint tmdSize=Bin.U32(h,20,true), dataSize=Bin.U32(h,24,true), footerSize=Bin.U32(h,28,true);
            long tmdAt=Align(Align(Align(Align(header)+cert)+crl)+ticket);
            long dataAt=Align(tmdAt+tmdSize), footerAt=Align(dataAt+dataSize);
            if(tmdSize<4 || tmdSize>1048576 || dataAt>f.Length-dataSize ||
                (footerSize>0 && footerAt>f.Length-footerSize)) throw new InvalidDataException("Invalid WAD section sizes");
            byte[] t=ReadAt(f,tmdAt,(int)tmdSize); uint sig=Bin.U32(t,0,true);
            int body=sig==0x10000?0x240:sig==0x10001?0x140:sig==0x10002?0x80:-1;
            if(body<0) throw new InvalidDataException("Unsupported TMD signature type");
            Bin.Need(t,body,0xa4);
            int count=Bin.U16(t,body+0x9e,true);
            Bin.Need(t,body+0xa4,count*36);
            StringBuilder s=new StringBuilder();
            s.AppendLine("WAD header only; no ticket, keys or content decrypted.");
            s.AppendLine("Title ID: "+Bin.U32(t,body+0x4c,true).ToString("X8")+Bin.U32(t,body+0x50,true).ToString("X8"));
            s.AppendLine("Version: "+Bin.U16(t,body+0x9c,true)+"; contents: "+count+"; boot index: "+Bin.U16(t,body+0xa0,true));
            s.AppendLine("Content area: offset 0x"+dataAt.ToString("X")+"; size "+dataSize);
            for(int i=0;i<count;i++) {
                int p=body+0xa4+i*36;
                s.AppendLine("Content ID "+Bin.U32(t,p,true).ToString("X8")+" index "+Bin.U16(t,p+4,true)+
                    " type 0x"+Bin.U16(t,p+6,true).ToString("X4")+" size 0x"+
                    Bin.U32(t,p+8,true).ToString("X8")+Bin.U32(t,p+12,true).ToString("X8"));
            }
            s.AppendLine("WAD extraction is unsupported here. Supply an authorized decrypted .app/U8/AT7.");
            return s.ToString();
        }
    }
}
public static class ContainerExport {
    static void CheckName(string name) {
        foreach(string part in name.Split('/')) {
            string stem=part.Split('.')[0].ToUpperInvariant();
            if(part.Length==0 || part=="." || part==".." || part.EndsWith(".") || part.EndsWith(" ") ||
                part.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || part.Contains("\\") ||
                stem=="CON" || stem=="PRN" || stem=="AUX" || stem=="NUL" ||
                System.Text.RegularExpressions.Regex.IsMatch(stem,@"^(COM|LPT)[1-9]$"))
                throw new InvalidDataException("Unsafe output name: "+name);
        }
    }
    public static int Extract(string input,string destination,CancellationToken token) {
        if(String.Equals(Path.GetExtension(input),".wad",StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("WAD decryption is unsupported.");
        string dest=Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar);
        string parent=Path.GetDirectoryName(dest);
        if(String.IsNullOrEmpty(parent) || !Directory.Exists(parent)) throw new DirectoryNotFoundException("Choose an existing parent directory.");
        if(Directory.Exists(dest)||File.Exists(dest)) throw new IOException("Destination already exists: "+dest);
        byte[] raw=Bin.ReadFile(input);
        for(int i=0;i<6;i++) {
            token.ThrowIfCancellationRequested(); string m=raw.Length>=4?Bin.Str(raw,0,4):"";
            if(WiiContainer.Wrapped(m)) raw=WiiContainer.Unwrap(raw,token);
            else if(m=="AT7P"||m=="AT7X") raw=At7.Unpack(raw,token);
            else break;
        }
        List<U8Entry> files;
        if(WiiContainer.U8(raw,0,raw.Length)) files=WiiContainer.ReadU8(raw);
        else files=At7.Table(raw).Select(e=>new U8Entry{Name=e.Name,Offset=e.Offset,Length=e.Length}).ToList();
        HashSet<string> names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total=0;
        foreach(U8Entry e in files) {
            CheckName(e.Name); total+=e.Length;
            if(!names.Add(e.Name) || total>1073741824L) throw new InvalidDataException("Duplicate names or extraction limit exceeded.");
        }
        string stage=Path.Combine(parent,".adventure-unpack-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try {
            foreach(U8Entry e in files) {
                token.ThrowIfCancellationRequested();
                string file=Path.GetFullPath(Path.Combine(stage,e.Name.Replace('/',Path.DirectorySeparatorChar)));
                if(!file.StartsWith(stage+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Output escaped destination.");
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                using(FileStream f=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    f.Write(raw,e.Offset,e.Length);
            }
            token.ThrowIfCancellationRequested(); Directory.Move(stage,dest); return files.Count;
        } finally {
            if(Directory.Exists(stage)) Directory.Delete(stage,true);
        }
    }
}
public static class WiiContainer {
    public const int Limit=536870912;
    public static bool U8(byte[] b,int p,int n) {
        return n>=4 && p>=0 && p<=b.Length-4 && b[p]==0x55 && b[p+1]==0xAA && b[p+2]==0x38 && b[p+3]==0x2D;
    }
    public static string Magic(byte[] b,int p,int n) {
        return n>=4 ? Bin.Str(b,p,4) : "";
    }
    public static bool Wrapped(string m) { return m=="IMD5"||m=="LZ77"||m=="Yaz0"; }
    public static byte[] Unwrap(byte[] b,CancellationToken token) {
        string magic=Magic(b,0,b.Length);
        if(magic=="IMD5") {
            Bin.Need(b,0,32); int n=Bin.Size(Bin.U32(b,4,true)); Bin.Need(b,32,n);
            byte[] payload=Bin.Slice(b,32,n);
            using(MD5 md=MD5.Create()) {
                byte[] hash=md.ComputeHash(payload);
                if(!hash.SequenceEqual(Bin.Slice(b,16,16))) throw new InvalidDataException("IMD5 checksum mismatch");
            }
            return payload;
        }
        bool yaz=magic=="Yaz0"; int p, size;
        if(yaz) { Bin.Need(b,0,16); size=Bin.Size(Bin.U32(b,4,true)); p=16; }
        else if(magic=="LZ77") {
            p=4;
            if(p<b.Length && b[p]==0xF7) throw new NotSupportedException("LZ77 F7 variant is unsupported");
            Bin.Need(b,p,4); if(b[p]!=0x10) throw new NotSupportedException("Only LZ77 type 0x10 is supported");
            size=b[p+1]|(b[p+2]<<8)|(b[p+3]<<16); p+=4;
        } else throw new InvalidDataException("Unknown wrapper");
        if(size<1 || size>Limit) throw new InvalidDataException("Invalid decompressed size");
        byte[] output=new byte[size]; int w=0;
        while(w<size) {
            if((w&0xffff)==0) token.ThrowIfCancellationRequested();
            Bin.Need(b,p,1); int flags=b[p++];
            for(int bit=7;bit>=0 && w<size;bit--) {
                bool literal=yaz ? (flags&(1<<bit))!=0 : (flags&(1<<bit))==0;
                if(literal) { Bin.Need(b,p,1); output[w++]=b[p++]; }
                else {
                    Bin.Need(b,p,2); int a=b[p++], z=b[p++], distance=((a&15)<<8)+z+1, count;
                    if(yaz && (a>>4)==0) { Bin.Need(b,p,1); count=b[p++]+0x12; }
                    else count=(a>>4)+(yaz?2:3);
                    if(distance>w || count>size-w) throw new InvalidDataException("Invalid compressed back reference");
                    for(int i=0;i<count;i++) { output[w]=output[w-distance]; w++; }
                }
            }
        }
        return output;
    }
    public static List<U8Entry> ReadU8(byte[] b) {
        if(!U8(b,0,b.Length)) throw new InvalidDataException("U8 signature missing");
        Bin.Need(b,0,32);
        int root=Bin.Size(Bin.U32(b,4,true)), data=Bin.Size(Bin.U32(b,12,true));
        if(root<32 || data> b.Length || root>data-12) throw new InvalidDataException("Invalid U8 header");
        uint rootType=Bin.U32(b,root,true), count32=Bin.U32(b,root+8,true);
        if((rootType>>24)!=1 || count32<1 || count32>100000) throw new InvalidDataException("Invalid U8 root");
        int count=(int)count32;
        if((long)root+count*12>data) throw new InvalidDataException("U8 node table outside header");
        int strings=root+count*12;
        Stack<Tuple<int,string>> dirs=new Stack<Tuple<int,string>>(); dirs.Push(Tuple.Create(count,""));
        List<U8Entry> files=new List<U8Entry>();
        for(int i=1;i<count;i++) {
            while(dirs.Count>0 && i>=dirs.Peek().Item1) dirs.Pop();
            if(dirs.Count==0) throw new InvalidDataException("U8 directory nesting invalid");
            int n=root+i*12; uint word=Bin.U32(b,n,true); int kind=(int)(word>>24), nameOff=(int)(word&0xffffff);
            if(nameOff>=data-strings) throw new InvalidDataException("U8 name outside string table");
            int a=strings+nameOff,z=a; while(z<data && b[z]!=0) z++;
            if(z==data || z==a || z-a>1024) throw new InvalidDataException("Invalid U8 name");
            string name;
            try { name=new UTF8Encoding(false,true).GetString(b,a,z-a); }
            catch(DecoderFallbackException) { name=Encoding.GetEncoding(932,EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback).GetString(b,a,z-a); }
            if(name=="."||name==".."||name.IndexOfAny(new char[]{'/','\\',':','\0'})>=0) throw new InvalidDataException("Unsafe U8 name");
            string path=dirs.Peek().Item2+name;
            int off=Bin.Size(Bin.U32(b,n+4,true)), len=Bin.Size(Bin.U32(b,n+8,true));
            if(kind==1) {
                if(len<=i || len>dirs.Peek().Item1 || off>=i) throw new InvalidDataException("Invalid U8 directory range");
                dirs.Push(Tuple.Create(len,path+"/"));
            } else if(kind==0) {
                if(off<data || off>b.Length-len) throw new InvalidDataException("U8 file outside archive");
                files.Add(new U8Entry{Name=path,Offset=off,Length=len});
            } else throw new InvalidDataException("Unknown U8 node type");
        }
        return files;
    }
    public static bool LooksAt7(byte[] b,int p,int n) {
        if(n<28 || p<0 || p>b.Length-n || b[p]!=0 || b[p+1]!=0) return false;
        return LooksAt7Header(Bin.Slice(b,p,28),n);
    }
    public static bool LooksAt7Header(byte[] b,long size) {
        if(b.Length<28 || b[0]!=0 || b[1]!=0) return false;
        int p=0;
        uint off=Bin.U32(b,p,true), len=Bin.U32(b,p+4,true);
        if(off<28 || off>size || len>size-off) return false;
        int end=p+8; bool dot=false;
        while(end<p+28 && b[end]!=0) { if(b[end]=='.') dot=true; if(b[end]<32 || b[end]>126) return false; end++; }
        return end>p+8 && end<p+28 && dot;
    }
}
}
