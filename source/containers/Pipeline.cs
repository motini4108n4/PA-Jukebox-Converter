using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;

namespace AdventureOST {
public sealed class Track {
    public string Id, Name, Kind, Source;
    public byte[] Bytes;
    public int Offset, Length;
    public int? LoopCount;
    public double? Target, Fade;
    public int? LoopStart, LoopEnd;
    public string Status="unmatched", Category="unknown", Versions="", Evidence="", Recording="";
    public Dictionary<string,string> Titles=new Dictionary<string,string>();
    public string Title(string lang) {
        string s; return Titles!=null && Titles.TryGetValue(lang,out s) && !String.IsNullOrWhiteSpace(s) ? s : Id;
    }
}
public sealed class TrackEdit {
    public string Status="unmatched", Category="unknown", Versions="", Evidence="", Recording="";
    public Dictionary<string,string> Titles=new Dictionary<string,string>();
    public int? LoopCount, LoopStart, LoopEnd;
    public double? Target, Fade;
}
public sealed class Settings {
    public string Ui="ja", TitleLanguage="ja", Format="FLAC", Ffmpeg="ffmpeg", Vgmstream="", TagCli="", Output="", Cover="", TempDirectory="";
    public string Album="Pokemon Mystery Dungeon: Adventure Squad", Artist="", Genre="Soundtrack";
    public int Loops=2, Workers=2, Mp3Bitrate=320, FlacLevel=5;
    public double Target=0, Fade=0;
    public string[] LastInputs=new string[0], UncheckedIds=new string[0];
    public string TempRoot() {
        string p=String.IsNullOrWhiteSpace(TempDirectory)?Path.GetTempPath():Path.GetFullPath(TempDirectory);
        Directory.CreateDirectory(p); return p;
    }
    public Dictionary<string,TrackEdit> Edits=new Dictionary<string,TrackEdit>();
    static string FilePath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"PMD Adventure Squad OST Tool","settings.json"); } }
    public static string NormalizeLanguage(string value) {
        string s=(value??"").ToLowerInvariant().Replace('_','-');
        if(s.StartsWith("ja")) return "ja"; if(s.StartsWith("en")) return "en"; if(s.StartsWith("ko")) return "ko";
        if(s.StartsWith("zh")) return s.Contains("hant")||s.Contains("-tw")||s.Contains("-hk")||s.Contains("-mo") ? "zh-TW" : "zh-CN";
        return "ja";
    }
    public static Settings Load() {
        try {
            if(File.Exists(FilePath)) {
                Settings s=new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(FilePath,Encoding.UTF8));
                if(s!=null) { if(s.Edits==null) s.Edits=new Dictionary<string,TrackEdit>(); return s; }
            }
        } catch(Exception) { }
        string lang=WinLanguage.Current();
        return new Settings{Ui=lang,TitleLanguage=lang};
    }
    public void Save() {
        string dir=Path.GetDirectoryName(FilePath); Directory.CreateDirectory(dir);
        string tmp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".tmp");
        File.WriteAllText(tmp,new JavaScriptSerializer().Serialize(this),new UTF8Encoding(false));
        if(File.Exists(FilePath)) File.Replace(tmp,FilePath,null); else File.Move(tmp,FilePath);
    }
    public void Apply(Track t) {
        TrackEdit e;
        if(Edits!=null && Edits.TryGetValue(t.Id,out e) && e!=null) {
            t.Status=e.Status; t.Category=e.Category; t.Versions=e.Versions; t.Evidence=e.Evidence; t.Recording=e.Recording??"";
            t.Titles=e.Titles??new Dictionary<string,string>();
            t.LoopCount=e.LoopCount; t.LoopStart=e.LoopStart; t.LoopEnd=e.LoopEnd; t.Target=e.Target; t.Fade=e.Fade;
        }
    }
    public void Store(Track t) {
        Edits[t.Id]=new TrackEdit{Status=t.Status,Category=t.Category,Versions=t.Versions,Evidence=t.Evidence,Recording=t.Recording,
            Titles=t.Titles,LoopCount=t.LoopCount,LoopStart=t.LoopStart,LoopEnd=t.LoopEnd,Target=t.Target,Fade=t.Fade};
    }
}
public static class Proc {
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern uint GetShortPathName(string path,StringBuilder result,uint size);
    public static string TagPath(string path) {
        string full=Path.GetFullPath(path);
        if(full.All(c=>c<128)) return full;
        StringBuilder buf=new StringBuilder(32768);
        uint n=GetShortPathName(full,buf,(uint)buf.Capacity);
        if(n>0 && n<buf.Capacity && buf.ToString().All(c=>c<128)) return buf.ToString();
        throw new IOException("tag-cli cannot safely open this Unicode path. Configure an ASCII temporary directory or leave tag-cli unset.");
    }
    // Windows command-line quoting, including trailing backslashes.
    public static string Quote(string s) {
        if(s==null) s="";
        StringBuilder b=new StringBuilder("\""); int slashes=0;
        foreach(char c in s) {
            if(c=='\\') { slashes++; continue; }
            if(c=='"') { b.Append('\\',slashes*2+1); b.Append('"'); }
            else { b.Append('\\',slashes); b.Append(c); }
            slashes=0;
        }
        b.Append('\\',slashes*2); b.Append('"'); return b.ToString();
    }
    public static string Run(string exe,IEnumerable<string> args,CancellationToken token) {
        if(String.IsNullOrWhiteSpace(exe)) throw new InvalidOperationException("Executable is not configured");
        ProcessStartInfo si=new ProcessStartInfo(exe,String.Join(" ",args.Select(Quote).ToArray()));
        si.UseShellExecute=false; si.CreateNoWindow=true; si.RedirectStandardOutput=true; si.RedirectStandardError=true;
        si.StandardOutputEncoding=Encoding.UTF8; si.StandardErrorEncoding=Encoding.UTF8;
        using(Process p=new Process()) {
            p.StartInfo=si;
            try { p.Start(); } catch(Exception e) { throw new IOException("Cannot start "+exe+": "+e.Message,e); }
            Task<string> stdout=p.StandardOutput.ReadToEndAsync(), stderr=p.StandardError.ReadToEndAsync();
            while(!p.WaitForExit(100)) {
                if(token.IsCancellationRequested) { try { p.Kill(); p.WaitForExit(); } catch(Exception) {} token.ThrowIfCancellationRequested(); }
            }
            Task.WaitAll(stdout,stderr);
            if(p.ExitCode!=0) throw new IOException(Path.GetFileName(exe)+" exit "+p.ExitCode+": "+stderr.Result.Trim());
            return stdout.Result;
        }
    }
}
public static class Library {
    static readonly HashSet<string> Exts=new HashSet<string>(StringComparer.OrdinalIgnoreCase){
        ".smd",".swd",".smdb",".swdb",".smdl",".swdl",".sed",".dsp",".brstm",".bcstm",".sadl",".bfstm",".bns",".wav",".flac",".mp3",".m4a"
    };
    public static List<Track> Open(IEnumerable<string> paths,Settings settings,List<string> errors=null,CancellationToken token=default(CancellationToken)) {
        List<Track> list=new List<Track>();
        foreach(string path in paths) {
            token.ThrowIfCancellationRequested();
            if(Directory.Exists(path)) {
                Stack<string> dirs=new Stack<string>(); dirs.Push(path);
                while(dirs.Count>0) {
                    token.ThrowIfCancellationRequested();
                    string d=dirs.Pop();
                    string[] files,subdirs;
                    try { files=Directory.GetFiles(d); subdirs=Directory.GetDirectories(d); }
                    catch(Exception e) { if(errors==null) throw; errors.Add(d+": "+e.Message); continue; }
                    foreach(string f in files) {
                        token.ThrowIfCancellationRequested();
                        int before=list.Count;
                        if(Exts.Contains(Path.GetExtension(f)) || IsArchiveExtension(f) || IsPossibleArchive(f)) AddSafe(f,list,errors,token);
                        for(int i=before;i<list.Count;i++) {
                            string relative=Path.GetFullPath(f).Substring(Path.GetFullPath(path).TrimEnd('\\').Length).TrimStart('\\');
                            string suffix=list[i].Id.Substring(Path.GetFileName(f).Length);
                            list[i].Id=relative+suffix;
                        }
                    }
                    foreach(string sub in subdirs) if((File.GetAttributes(sub)&FileAttributes.ReparsePoint)==0) dirs.Push(sub);
                }
            } else if(File.Exists(path)) AddSafe(path,list,errors,token);
        }
        foreach(var group in list.GroupBy(t=>t.Id,StringComparer.OrdinalIgnoreCase).Where(g=>g.Count()>1)) {
            foreach(Track t in group) t.Id=t.Source+(t.Bytes==null?"":"/"+t.Name);
        }
        foreach(Track t in list) settings.Apply(t);
        return list.OrderBy(t=>t.Id,StringComparer.OrdinalIgnoreCase).ToList();
    }
    static void AddSafe(string path,List<Track> list,List<string> errors,CancellationToken token) {
        try { Add(path,list,token); } catch(OperationCanceledException) { throw; }
        catch(Exception e) { if(errors==null) throw; errors.Add(path+": "+e.Message); }
    }
    static bool IsArchiveExtension(string f) {
        string e=Path.GetExtension(f); return String.Equals(e,".at7",StringComparison.OrdinalIgnoreCase)||String.Equals(e,".at7p",StringComparison.OrdinalIgnoreCase)||String.Equals(e,".raw",StringComparison.OrdinalIgnoreCase);
    }
    static bool IsPossibleArchive(string f) {
        string ext=Path.GetExtension(f).ToLowerInvariant();
        return ext==".bin"||ext==".bf"||ext==".dat"||ext==".app"||ext==".u8"||ext==".arc"||ext==".szs"||ext==".lz"||ext==".lz77"||ext==".wad";
    }
    static string Kind(string name,byte[] b) {
        string m=b==null||b.Length<4?"":Bin.Str(b,0,4);
        if(Dse.IsSequence(m)) return "DSE sequence";
        if(Dse.IsBank(m)) return "DSE bank";
        if(Dse.IsEffect(m)) return "DSE effect";
        if(m=="RSTM"||m=="CSTM"||m=="FSTM"||m=="BNS "||m=="SADL"||m=="sadl") return "Stream";
        string ext=Path.GetExtension(name).ToLowerInvariant();
        if(ext==".dsp") return "DSP";
        if(ext==".wav") return "WAV";
        if(ext==".flac"||ext==".mp3"||ext==".m4a") return "Audio";
        if(ext==".brstm"||ext==".bcstm"||ext==".sadl"||ext==".bfstm"||ext==".bns") return "Stream";
        if(Exts.Contains(ext)) return "DSE unknown";
        return null;
    }
    static void Add(string file,List<Track> list,CancellationToken token) {
        string ext=Path.GetExtension(file).ToLowerInvariant();
        if(ext==".wad") {
            Wad.Inspect(file);
            list.Add(new Track{Id=Path.GetFileName(file),Name=Path.GetFileName(file),Kind="WAD",Source=file}); return;
        }
        byte[] head=new byte[28]; int read; long fileSize;
        using(FileStream f=File.OpenRead(file)) { fileSize=f.Length; read=f.Read(head,0,head.Length); }
        if(read<4) return;
        string magic=Bin.Str(head,0,4);
        bool container=WiiContainer.U8(head,0,read)||WiiContainer.Wrapped(magic)||magic=="AT7P"||magic=="AT7X";
        bool rawCandidate=IsArchiveExtension(file)||(IsPossibleArchive(file)&&read>=28&&WiiContainer.LooksAt7Header(head,fileSize));
        if(container||rawCandidate) {
            byte[] raw=Bin.ReadFile(file); long budget=raw.Length;
            ScanBlob(raw,0,raw.Length,Path.GetFileName(file),Path.GetFileName(file),file,list,token,0,ref budget,true);
        } else {
            if(ext==".app"||ext==".u8"||ext==".arc"||ext==".szs"||ext==".lz"||ext==".lz77")
                throw new NotSupportedException("Unrecognized or encrypted content. Supply an unencrypted U8, IMD5, LZ77, Yaz0 or AT7 file.");
            string kind=Kind(file,head); if(kind==null) return;
            list.Add(new Track{Id=Path.GetFileName(file),Name=Path.GetFileName(file),Kind=kind,Source=file});
        }
    }
    static void ScanBlob(byte[] blob,int offset,int length,string name,string id,string source,List<Track> list,
                         CancellationToken token,int depth,ref long budget,bool required) {
        token.ThrowIfCancellationRequested();
        if(depth>6) throw new InvalidDataException("Container nesting exceeds six levels");
        string magic=WiiContainer.Magic(blob,offset,length);
        bool u8=WiiContainer.U8(blob,offset,length), wrapped=WiiContainer.Wrapped(magic), packed=magic=="AT7P"||magic=="AT7X";
        bool rawAt7=!u8&&!wrapped&&!packed && (IsArchiveExtension(name)||WiiContainer.LooksAt7(blob,offset,length));
        if(u8||wrapped||packed||rawAt7) {
            byte[] raw=offset==0&&length==blob.Length?blob:Bin.Slice(blob,offset,length);
            if(wrapped||packed) {
                raw=wrapped?WiiContainer.Unwrap(raw,token):At7.Unpack(raw,token);
                budget+=raw.Length; if(budget>1073741824L) throw new InvalidDataException("Nested expansion exceeds 1 GiB");
                if(packed) rawAt7=true;
                else { ScanBlob(raw,0,raw.Length,name,id,source,list,token,depth+1,ref budget,true); return; }
            }
            if(u8) {
                foreach(U8Entry e in WiiContainer.ReadU8(raw))
                    ScanBlob(raw,e.Offset,e.Length,e.Name,id+"/"+e.Name,source,list,token,depth+1,ref budget,false);
            } else {
                List<ArchiveEntry> table;
                try { table=At7.Table(raw); } catch(InvalidDataException) { if(required||packed) throw; return; }
                foreach(ArchiveEntry e in table)
                    ScanBlob(raw,e.Offset,e.Length,e.Name,id+"/"+e.Name,source,list,token,depth+1,ref budget,false);
            }
            return;
        }
        byte[] head=length>=4?Bin.Slice(blob,offset,4):new byte[0];
        string kind=Kind(name,head);
        if(magic=="RIFF" && length>=12 && Bin.Str(blob,offset+8,4)=="WAVE") kind="WAV";
        if(kind!=null)
            list.Add(new Track{Id=id,Name=Path.GetFileName(name),Kind=kind,Source=source,Bytes=blob,Offset=offset,Length=length});
        else if(required) throw new InvalidDataException("No supported container or audio found");
    }
    public static byte[] Read(Track t) { return t.Bytes==null?Bin.ReadFile(t.Source):Bin.Slice(t.Bytes,t.Offset,t.Length); }
    public static string Inspect(Track t) {
        if(t.Kind=="WAD") return Wad.Inspect(t.Source);
        if(t.Kind.StartsWith("DSE")) return Dse.Inspect(Read(t)).Detail;
        if(t.Kind=="DSP") { Pcm a=Dsp.Decode(Read(t)); return Describe(a); }
        if(t.Kind=="WAV") { Pcm a=Wave.Read(Read(t)); return Describe(a); }
        return "Stream or predecoded audio. Loop metadata requires a supported WAV/DSP header or explicit frame positions.";
    }
    static string Describe(Pcm a) {
        return a.Rate+" Hz, "+a.Channels+" ch, "+a.Frames+" frames ("+((double)a.Frames/a.Rate).ToString("F3")+" s)\n"+
            (a.Looped?"Loop frames ["+a.LoopStart+", "+a.LoopEnd+")":"No verified loop");
    }
}
public static class Pipeline {
    public static Pcm Decode(Track t,Settings s,string temp,CancellationToken token) {
        token.ThrowIfCancellationRequested();
        if(t.Kind=="WAD") throw new NotSupportedException("WAD decryption is unsupported. Use an authorized local extraction tool and open the decrypted .app/U8/AT7.");
        if(!String.IsNullOrWhiteSpace(t.Recording)) {
            string ext=Path.GetExtension(t.Recording).ToLowerInvariant();
            if(ext==".wav") return Wave.Read(Bin.ReadFile(t.Recording));
            if(ext!=".flac"&&ext!=".mp3"&&ext!=".m4a") throw new InvalidDataException("Recording must be WAV, FLAC, MP3 or M4A.");
            string rec=Path.Combine(temp,"recording.wav");
            Proc.Run(s.Ffmpeg,new string[]{"-nostdin","-v","error","-n","-i",t.Recording,"-map","0:a:0","-c:a","pcm_s16le",rec},token);
            return Wave.Read(Bin.ReadFile(rec));
        }
        if(t.Kind.StartsWith("DSE")) throw new NotSupportedException("DSE sequence/bank rendering is unverified. Inspect the structure; no MIDI substitute is produced.");
        if(t.Kind=="DSP") return Dsp.Decode(Library.Read(t));
        if(t.Kind=="WAV") return Wave.Read(Library.Read(t));
        string input=t.Source;
        if(t.Bytes!=null || (t.Kind=="Stream" && !new string[]{".brstm",".bcstm",".bfstm",".bns",".sadl"}.Contains(Path.GetExtension(t.Name).ToLowerInvariant()))) {
            string ext=Path.GetExtension(t.Name);
            if(t.Kind=="Stream") {
                byte[] stream=Library.Read(t); string m=stream.Length>=4?Bin.Str(stream,0,4):"";
                if(m=="RSTM") ext=".brstm"; else if(m=="CSTM") ext=".bcstm"; else if(m=="FSTM") ext=".bfstm";
                else if(m=="BNS ") ext=".bns"; else if(String.Equals(m,"SADL",StringComparison.OrdinalIgnoreCase)) ext=".sadl";
                input=Path.Combine(temp,"input"+ext); File.WriteAllBytes(input,stream);
            } else { input=Path.Combine(temp,"input"+ext); File.WriteAllBytes(input,Library.Read(t)); }
        }
        string output=Path.Combine(temp,"decoded.wav");
        if(t.Kind=="Stream") {
            if(String.IsNullOrWhiteSpace(s.Vgmstream)) throw new NotSupportedException("Configure vgmstream-cli for this stream format.");
            Proc.Run(s.Vgmstream,new string[]{"-i","-o",output,input},token);
        } else {
            Proc.Run(s.Ffmpeg,new string[]{"-nostdin","-v","error","-n","-i",input,"-map","0:a:0","-c:a","pcm_s16le",output},token);
        }
        return Wave.Read(Bin.ReadFile(output));
    }
    public static void ApplyLoop(Track t,Pcm a) {
        if(t.LoopStart.HasValue || t.LoopEnd.HasValue) {
            if(!t.LoopStart.HasValue || !t.LoopEnd.HasValue) throw new InvalidDataException("Both loop frame positions are required");
            a.LoopStart=t.LoopStart.Value; a.LoopEnd=t.LoopEnd.Value; a.LoopData=null;
            if(!a.Looped) throw new InvalidDataException("Manual loop outside audio");
        }
    }
    public static string SafeName(string name) {
        char[] bad=Path.GetInvalidFileNameChars();
        string s=new string((name??"").Select(c=>bad.Contains(c)?'_':c).ToArray()).Trim().TrimEnd('.',' ');
        if(s.Length==0) s="track";
        if(s.Length>120) s=s.Substring(0,120).TrimEnd('.',' ');
        string stem=s.Split('.')[0].ToUpperInvariant();
        if(stem=="CON"||stem=="PRN"||stem=="AUX"||stem=="NUL"||System.Text.RegularExpressions.Regex.IsMatch(stem,@"^(COM|LPT)[1-9]$")) s="_"+s;
        return s;
    }
    public static string Export(Track t,Settings s,int number,CancellationToken token,Action<string> note=null) {
        if(String.IsNullOrWhiteSpace(s.Output)) throw new IOException("Select an output directory");
        Directory.CreateDirectory(s.Output);
        string ext=s.Format=="ALAC"?".m4a":"."+s.Format.ToLowerInvariant();
        if(s.Format!="WAV"&&s.Format!="FLAC"&&s.Format!="MP3"&&s.Format!="ALAC") throw new InvalidDataException("Unknown format");
        string dest=Path.Combine(s.Output,number.ToString("D3")+" "+SafeName(t.Title(s.TitleLanguage))+ext);
        if(File.Exists(dest)) throw new IOException("Output exists, skipped: "+dest);
        string temp=Path.Combine(s.TempRoot(),"AdventureOST-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        string staging=Path.Combine(s.Output,".adventure-"+Guid.NewGuid().ToString("N")+ext);
        try {
            Pcm a=Decode(t,s,temp,token); ApplyLoop(t,a);
            if(!a.Looped && (t.Target??s.Target)>0) throw new InvalidDataException("Target duration requires a verified or explicitly specified loop.");
            if(!a.Looped && (t.LoopCount??s.Loops)>1 && note!=null) note("No loop metadata; exported once.");
            string wave=Path.Combine(temp,"expanded.wav");
            Wave.Write(wave,a,t.LoopCount??s.Loops,t.Target??s.Target,t.Fade??s.Fade,token);
            List<string> args=new List<string>{"-nostdin","-v","error","-n","-i",wave,"-map","0:a:0"};
            if(s.Format=="WAV") args.AddRange(new string[]{"-c:a","pcm_s16le"});
            if(s.Format=="FLAC") args.AddRange(new string[]{"-c:a","flac","-compression_level",Math.Max(0,Math.Min(8,s.FlacLevel)).ToString()});
            if(s.Format=="MP3") args.AddRange(new string[]{"-c:a","libmp3lame","-b:a",Math.Max(32,Math.Min(320,s.Mp3Bitrate))+"k","-id3v2_version","3"});
            if(s.Format=="ALAC") args.AddRange(new string[]{"-c:a","alac"});
            Dictionary<string,string> tags=new Dictionary<string,string>{
                {"title",t.Title(s.TitleLanguage)},{"album",s.Album},{"artist",s.Artist},{"genre",s.Genre},{"track",number.ToString()},
                {"comment","ID: "+t.Id+"; "+t.Status+"; "+t.Evidence+(String.IsNullOrWhiteSpace(t.Recording)?"":"; user-provided recording")}
            };
            foreach(var kv in tags) if(!String.IsNullOrEmpty(kv.Value)) { args.Add("-metadata"); args.Add(kv.Key+"="+kv.Value); }
            string encoded=Path.Combine(temp,"encoded"+ext);
            args.Add(encoded); Proc.Run(s.Ffmpeg,args,token);
            if(!String.IsNullOrWhiteSpace(s.TagCli)) {
                List<string> tagargs=new List<string>{"set","-i",Proc.TagPath(encoded),"-y"};
                foreach(var kv in tags) if(!String.IsNullOrEmpty(kv.Value)) tagargs.Add((kv.Key=="track"?"TRACKNUMBER":kv.Key.ToUpperInvariant())+"="+kv.Value);
                Proc.Run(s.TagCli,tagargs,token);
            }
            if(!String.IsNullOrWhiteSpace(s.Cover)) {
                if(String.IsNullOrWhiteSpace(s.TagCli)) throw new IOException("Cover embedding requires tag-cli");
                if(!File.Exists(s.Cover)) throw new FileNotFoundException("Cover not found",s.Cover);
                string cover=Path.Combine(temp,"cover"+Path.GetExtension(s.Cover));
                File.Copy(s.Cover,cover,false);
                Proc.Run(s.TagCli,new string[]{"cover","set","-i",Proc.TagPath(encoded),"-y","--no-process-cover",Proc.TagPath(cover)},token);
            }
            token.ThrowIfCancellationRequested();
            File.Copy(encoded,staging,false);
            File.Move(staging,dest); // Never replaces an existing output, including a concurrent writer.
            return dest;
        } finally {
            if(File.Exists(staging)) File.Delete(staging);
            try { Directory.Delete(temp,true); } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
    }
    public static string Preview(Track t,Settings s,string temp,CancellationToken token) {
        Directory.CreateDirectory(temp);
        Pcm a=Decode(t,s,temp,token); ApplyLoop(t,a);
        string p=Path.Combine(temp,"preview.wav");
        Wave.Write(p,a,Math.Min(t.LoopCount??s.Loops,2),Math.Min(t.Target??s.Target,30),0,token); return p;
    }
}
}
