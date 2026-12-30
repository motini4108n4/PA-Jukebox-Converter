using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Old = AdventureOST;

namespace AdventureExport {
public class EditionTitle {
    public string sequence_key { get; set; } public string kana { get; set; } public string kanji { get; set; }
    public string title_status { get; set; } public string evidence { get; set; }
}
public class EditionTitles {
    public string edition { get; set; } public EditionTitle[] entries { get; set; }
}
// Identity checks read only public WAD/TMD metadata. No ticket or content decryption.
public static class EditionGuard {
    public static readonly string[] Editions={"WPFJ","WPAJ","WPHJ"};
    public static string RequireEdition(string id) {
        if(!Editions.Contains(id,StringComparer.Ordinal)) throw new InvalidDataException("Choose a supported edition: WPFJ, WPAJ or WPHJ.");
        return id;
    }
    static uint U32(byte[] b,int p) {
        if(p<0 || p>b.Length-4) throw new InvalidDataException("Truncated title metadata.");
        return ((uint)b[p]<<24)|((uint)b[p+1]<<16)|((uint)b[p+2]<<8)|b[p+3];
    }
    static int U16(byte[] b,int p) {
        if(p<0 || p>b.Length-2) throw new InvalidDataException("Truncated title metadata.");
        return b[p]*256+b[p+1];
    }
    static long Align(long n) { return checked((n+63)&~63L); }
    static byte[] Read(FileStream f,long at,int length) {
        if(at<0 || length<0 || at>f.Length-length) throw new InvalidDataException("Invalid title metadata offset.");
        byte[] b=new byte[length]; f.Position=at;
        for(int n=0;n<length;) { int k=f.Read(b,n,length-n); if(k==0) throw new EndOfStreamException(); n+=k; }
        return b;
    }
    static string Title(byte[] t,out int body) {
        uint sig=U32(t,0); body=sig==0x10000?0x240:sig==0x10001?0x140:sig==0x10002?0x80:-1;
        if(body<0 || body>t.Length-0xa4 || U32(t,body+0x4c)!=0x00010001) throw new InvalidDataException("Unsupported TMD or title type.");
        uint low=U32(t,body+0x50);
        string id=Encoding.ASCII.GetString(new byte[]{(byte)(low>>24),(byte)(low>>16),(byte)(low>>8),(byte)low});
        return RequireEdition(id);
    }
    static byte[] Tmd(string path) {
        using(FileStream f=File.OpenRead(path)) {
            if(f.Length<0xa4 || f.Length>1048576) throw new InvalidDataException("Invalid TMD length.");
            return Read(f,0,(int)f.Length);
        }
    }
    // A detached container is accepted only when its bytes occur as a member
    // of an APP whose content hash matches the supplied title metadata.
    static bool ContainsMember(byte[] b,int at,int length,byte[] wanted,int wantedLength,
                               int depth,ref long budget) {
        if(depth>8 || length<4) return false;
        if(length==wantedLength) {
            using(SHA256 sha=SHA256.Create()) if(sha.ComputeHash(b,at,length).SequenceEqual(wanted)) return true;
        }
        string magic=Old.WiiContainer.Magic(b,at,length);
        bool u8=Old.WiiContainer.U8(b,at,length), wrapped=Old.WiiContainer.Wrapped(magic);
        bool packed=magic=="AT7P" || magic=="AT7X";
        bool raw=!u8 && !wrapped && !packed && Old.WiiContainer.LooksAt7(b,at,length);
        if(!u8 && !wrapped && !packed && !raw) return false;
        byte[] data=at==0 && length==b.Length?b:Old.Bin.Slice(b,at,length);
        if(wrapped || packed) {
            data=wrapped?Old.WiiContainer.Unwrap(data,CancellationToken.None):Old.At7.Unpack(data,CancellationToken.None);
            budget+=data.Length;
            if(budget>1073741824L) throw new InvalidDataException("Container expansion exceeds the verification limit.");
            if(wrapped) return ContainsMember(data,0,data.Length,wanted,wantedLength,depth+1,ref budget);
        }
        if(u8) {
            foreach(var item in Old.WiiContainer.ReadU8(data))
                if(ContainsMember(data,item.Offset,item.Length,wanted,wantedLength,depth+1,ref budget)) return true;
        } else {
            foreach(var item in Old.At7.Table(data))
                if(ContainsMember(data,item.Offset,item.Length,wanted,wantedLength,depth+1,ref budget)) return true;
        }
        return false;
    }
    public static string Identify(string path,string tmdPath=null,string parentApp=null) {
        string ext=Path.GetExtension(path).ToLowerInvariant();
        if(ext==".wad") {
            using(FileStream f=File.OpenRead(path)) {
                byte[] h=Read(f,0,32); uint header=U32(h,0); int type=U16(h,4);
                if(header<32 || header>4096 || (type!=0x4973 && type!=0x6962)) throw new InvalidDataException("Invalid WAD header.");
                long at=Align(checked(Align(checked(Align(checked(Align(header)+U32(h,8)))+U32(h,12)))+U32(h,16)));
                uint size=U32(h,20); if(size<0xa4 || size>1048576) throw new InvalidDataException("Invalid WAD TMD size.");
                int body; return Title(Read(f,at,(int)size),out body);
            }
        }
        if(ext!=".app") {
            if(String.IsNullOrWhiteSpace(parentApp) || !File.Exists(parentApp) ||
               !String.Equals(Path.GetExtension(parentApp),".app",StringComparison.OrdinalIgnoreCase) ||
               !(new[]{".at7",".at7p",".at7x",".u8",".bin",".szs",".lz",".raw"}).Contains(ext))
                throw new InvalidDataException("Detached containers require a matching parent APP and title.tmd.");
            string parentEdition=Identify(parentApp,tmdPath);
            long size=new FileInfo(path).Length;
            if(size<4 || size>268435456L) throw new InvalidDataException("Invalid detached container size.");
            byte[] hash; using(SHA256 sha=SHA256.Create()) using(FileStream f=File.OpenRead(path)) hash=sha.ComputeHash(f);
            byte[] app=Old.Bin.ReadFile(parentApp); long budget=app.Length;
            if(!ContainsMember(app,0,app.Length,hash,(int)size,0,ref budget))
                throw new InvalidDataException("Detached container does not match a member of the verified parent APP.");
            return parentEdition;
        }
        if(String.IsNullOrWhiteSpace(tmdPath)) tmdPath=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)),"title.tmd");
        if(!File.Exists(tmdPath)) throw new InvalidDataException("APP requires the matching title.tmd for edition verification.");
        string name=Path.GetFileNameWithoutExtension(path); uint contentId;
        if(name.Length!=8 || !UInt32.TryParse(name,System.Globalization.NumberStyles.HexNumber,null,out contentId))
            throw new InvalidDataException("APP must retain its eight-digit content ID filename.");
        byte[] t=Tmd(tmdPath); int b; string edition=Title(t,out b); int count=U16(t,b+0x9e), matches=0;
        if(count>4096 || b+0xa4+count*36>t.Length) throw new InvalidDataException("Invalid TMD content table.");
        for(int i=0;i<count;i++) {
            int p=b+0xa4+i*36; if(U32(t,p)!=contentId) continue;
            matches++; ulong length=((ulong)U32(t,p+8)<<32)|U32(t,p+12);
            using(FileStream f=File.OpenRead(path)) {
                if(length!=(ulong)f.Length) throw new InvalidDataException("APP size differs from TMD.");
                using(SHA1 sha=SHA1.Create()) {
                    byte[] hash=sha.ComputeHash(f);
                    for(int j=0;j<20;j++) if(hash[j]!=t[p+16+j]) throw new InvalidDataException("APP hash differs from TMD.");
                }
            }
        }
        if(matches!=1) throw new InvalidDataException("APP content ID is missing or ambiguous in TMD.");
        return edition;
    }
    public static void Check(string expected,string path,string tmdPath=null,string parentApp=null) {
        RequireEdition(expected);
        string found=Identify(path,tmdPath,parentApp);
        if(found!=expected) throw new InvalidDataException("Edition mismatch: selected "+expected+", input "+found+".");
    }
}
}
