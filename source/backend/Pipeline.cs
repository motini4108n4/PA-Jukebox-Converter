using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace AdventureExport {
public static class BgmCredits {
    // Whole-game BGM credits checked against the local Storm game staff roll.
    // Flame and Light staff rolls and individual track assignments remain unverified.
    public const string Japanese="伊藤賢治,佐々木啓介,白戸秀明,清水愛未,稲毛夏来,金明振,長谷川亘";
    public const string English="Kenji Ito,Keisuke Sasaki,Hideaki Shirato,Ami Shimizu,Natsuki Inage,Miyonjin Kimu,Wataru Hasegawa";
    public const string StaffKana="イトウ ケンジ,ササキ ケイスケ,シラト ヒデアキ,シミズ アミ,イナゲ ナツキ,キム ミョンジン,ハセガワ ワタル";
    public static string Default(string edition,bool japanese) {
        return edition=="WPAJ" ? (japanese?Japanese:English) : "";
    }
}
public class Batch {
    public string Edition { get; set; }
    public string ProvenanceTmd { get; set; }
    public string ProvenanceApp { get; set; }
    public string Ffmpeg { get; set; }
    public string MetadataWriter { get; set; }
    public string Output { get; set; }
    public string Format { get; set; }
    public int Parallelism { get; set; }
    public double Loops { get; set; }
    public double TargetMinutes { get; set; }
    public double FadeSeconds { get; set; }
    public string NonLoop { get; set; }
    public bool AllowUnconfirmed { get; set; }
    public string Cover { get; set; }
    public int AudioRate { get; set; }
    public int AudioChannels { get; set; }
    public int BitDepth { get; set; }
    public int FlacLevel { get; set; }
    public int Mp3Kbps { get; set; }
    public bool Mp3Vbr { get; set; }
    public bool UseEmbeddedLoops { get; set; }
    public RecordOptions Record { get; set; }
    public Track[] Tracks { get; set; }
    public Batch() { Format="flac"; Parallelism=2; Loops=1; NonLoop="error"; BitDepth=16; FlacLevel=5; Mp3Vbr=true; Mp3Kbps=192; UseEmbeddedLoops=true; }
}
public class Track {
    public Track() { Genre="Soundtrack"; }
    public string Category { get; set; }
      public long? CropStartFrame { get; set; }
      public long? CropEndFrame { get; set; }
    public string Id { get; set; }
    public string Input { get; set; }
    public string Status { get; set; }
    public string Evidence { get; set; }
    public long? LoopStartFrame { get; set; }
    public long? LoopEndFrame { get; set; }
    public string RuntimeLoopReviewFile { get; set; }
    public string DmaReviewDirectory { get; set; }
    public bool DmaAllowLocal { get; set; }
    public bool DmaUsePhaseAnchor { get; set; }
    public string NativeOneShotReviewFile { get; set; }
    public double? Loops { get; set; }
    public double? TargetMinutes { get; set; }
    public double? FadeSeconds { get; set; }
    public string NonLoop { get; set; }
    public string Title { get; set; }
    public string TitleStatus { get; set; }
    public string TitleEvidence { get; set; }
    public string Album { get; set; }
    public string Artist { get; set; }
    public string Composer { get; set; }
    public string Genre { get; set; }
    public int? Number { get; set; }
    public string Format { get; set; }
    public string Member { get; set; }
    public string InputError { get; set; }
    public long? EmbeddedStart { get; set; }
    public long? EmbeddedEnd { get; set; }
    public bool OneShotVerified { get; set; }
    public string OneShotEvidence { get; set; }
    internal string DspLoopPath;
}
public class Result {
    public string Id { get; set; }
    public string State { get; set; }
    public string Output { get; set; }
    public string Detail { get; set; }
    public int? Peak { get; set; }
    public long? Frames { get; set; }
    public int? SampleRate { get; set; }
}
public static class Pipeline {
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    public static string Json(object value) { return new JavaScriptSerializer { MaxJsonLength=16000000 }.Serialize(value); }
    public static Batch Load(string file) {
        Batch b=new JavaScriptSerializer { MaxJsonLength=16000000 }.Deserialize<Batch>(File.ReadAllText(file,Encoding.UTF8));
        string dir=Path.GetDirectoryName(Path.GetFullPath(file));
        Func<string,string> full=delegate(string s) { return String.IsNullOrWhiteSpace(s)?s:Path.GetFullPath(Path.Combine(dir,s)); };
        b.Output=full(b.Output); b.Cover=full(b.Cover);
        if(!String.IsNullOrWhiteSpace(b.Ffmpeg) && (b.Ffmpeg.Contains("\\") || b.Ffmpeg.Contains("/"))) b.Ffmpeg=full(b.Ffmpeg);
        if(!String.IsNullOrWhiteSpace(b.MetadataWriter)) b.MetadataWriter=full(b.MetadataWriter);
        if(b.Record!=null) {
            b.Record.Exe=full(b.Record.Exe); b.Record.Wad=full(b.Record.Wad);
            b.Record.Directory=full(b.Record.Directory); b.Record.Select=full(b.Record.Select); b.Record.Catalog=full(b.Record.Catalog); b.Record.Plan=full(b.Record.Plan);
            b.Record.SelectionMetadata=full(b.Record.SelectionMetadata);
            b.Record.SceneSource=full(b.Record.SceneSource);
        }
        b.ProvenanceTmd=full(b.ProvenanceTmd);
        b.ProvenanceApp=full(b.ProvenanceApp);
        if(b.Tracks!=null) foreach(Track t in b.Tracks) {
            if(t.Input!=null && !t.Input.StartsWith("@")) t.Input=full(t.Input);
            t.RuntimeLoopReviewFile=full(t.RuntimeLoopReviewFile);
            t.DmaReviewDirectory=full(t.DmaReviewDirectory);
            t.NativeOneShotReviewFile=full(t.NativeOneShotReviewFile);
        }
        return b;
    }
    public static string Quote(string s) {
        if(s==null) s="";
        StringBuilder b=new StringBuilder("\""); int slash=0;
        foreach(char c in s) {
            if(c=='\\') { slash++; continue; }
            if(c=='\"') { b.Append('\\',slash*2+1); b.Append(c); }
            else { b.Append('\\',slash); b.Append(c); }
            slash=0;
        }
        b.Append('\\',slash*2); b.Append('\"'); return b.ToString();
    }
    static string Ext(string format) {
        switch((format??"").ToLowerInvariant()) {
            case "wav": return ".wav"; case "flac": return ".flac"; case "mp3": return ".mp3"; case "alac": return ".m4a";
            default: throw new InvalidDataException("Unsupported format: "+format);
        }
    }
    static string SafeId(string id) {
        if(String.IsNullOrWhiteSpace(id) || id=="." || id==".." || id.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
           id.EndsWith(".") || id.EndsWith(" ") || System.Text.RegularExpressions.Regex.IsMatch(id,@"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)",System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            throw new InvalidDataException("Id must be a safe Windows filename.");
        return id;
    }
    static bool ContainsLoopTag(object value) {
        var dict=value as Dictionary<string,object>;
        if(dict!=null) {
            foreach(var pair in dict) {
                string key=new String(pair.Key.Where(Char.IsLetterOrDigit).Select(Char.ToLowerInvariant).ToArray());
                if((key=="loop" || key=="loopstart" || key=="loopend" || key=="looplength" || key=="loopcount" ||
                    key=="loopstartsample" || key=="loopendsample" || key=="looping") && pair.Value!=null) return true;
                if(ContainsLoopTag(pair.Value)) return true;
            }
        }
        var array=value as object[];
        return array!=null && array.Any(ContainsLoopTag);
    }
    static bool HasLoopTags(string ffmpeg,string input,CancellationToken token) {
        string probe=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(ffmpeg)),"ffprobe.exe");
        if(!File.Exists(probe)) throw new FileNotFoundException("ffprobe is required to check one-shot loop tags.",probe);
        ProcessStartInfo si=new ProcessStartInfo(probe,String.Join(" ",new[]{"-v","error","-show_entries","format_tags:stream_tags","-of","json",input}.Select(Quote).ToArray()));
        si.UseShellExecute=false; si.CreateNoWindow=true; si.RedirectStandardOutput=true; si.RedirectStandardError=true;
        si.StandardOutputEncoding=Encoding.UTF8; si.StandardErrorEncoding=Encoding.UTF8;
        using(Process p=Process.Start(si)) {
            var output=p.StandardOutput.ReadToEndAsync(); var error=p.StandardError.ReadToEndAsync();
            while(!p.WaitForExit(100)) { if(token.IsCancellationRequested) { try { p.Kill(); } catch(InvalidOperationException) { } token.ThrowIfCancellationRequested(); } }
            if(p.ExitCode!=0) throw new InvalidDataException("Cannot check one-shot loop tags: "+error.Result);
            return ContainsLoopTag(new JavaScriptSerializer().DeserializeObject(output.Result));
        }
    }
    public static void Encode(string executable,List<string> args,CancellationToken token,string workingDirectory=null) {
        token.ThrowIfCancellationRequested();
        ProcessStartInfo psi=new ProcessStartInfo(executable,String.Join(" ",args.Select(Quote).ToArray()));
        psi.UseShellExecute=false; psi.CreateNoWindow=true; psi.RedirectStandardError=true;
        if(workingDirectory!=null) psi.WorkingDirectory=workingDirectory;
        using(Process p=Process.Start(psi)) {
            Task<string> err=p.StandardError.ReadToEndAsync();
            while(!p.WaitForExit(100)) {
                if(token.IsCancellationRequested) { try { p.Kill(); } catch(InvalidOperationException) {} p.WaitForExit(); token.ThrowIfCancellationRequested(); }
            }
            string message=err.Result;
            if(p.ExitCode!=0) throw new IOException(Path.GetFileName(executable)+" "+p.ExitCode+": "+message.Trim());
        }
    }
    static void Tag(List<string> a,string key,string value) {
        if(!String.IsNullOrEmpty(value)) { a.Add("-metadata"); a.Add(key+"="+value); }
    }
    static double Number(double n,string name) {
        if(Double.IsNaN(n)||Double.IsInfinity(n)||n<0) throw new InvalidDataException("Invalid "+name);
        return n;
    }
    static Result Export(Batch b,Track t,string dest,CancellationToken token,MetadataServer server) {
        Result r=new Result { Id=t.Id, Output=dest };
        string temp=Path.Combine(b.Output,".adventure-"+Guid.NewGuid().ToString("N"));
        bool ownTemp=false, nonLoopOnce=false; string loopNote=null;
        try {
            token.ThrowIfCancellationRequested();
            if(File.Exists(dest)) throw new IOException("Output already exists; preserved.");
            if(!String.IsNullOrWhiteSpace(t.InputError)) throw new InvalidDataException(t.InputError);
            if(AssetPolicy.ExcludedCategory(t.Category) || AssetPolicy.Excluded(t.Id) || AssetPolicy.Excluded(t.Input) || AssetPolicy.Excluded(t.Member))
                throw new InvalidDataException("Environmental audio and silence are excluded.");
            if(!File.Exists(t.Input)) throw new FileNotFoundException("Input missing.",t.Input);
            DmaLoopInfo dma=null;
            if(!String.IsNullOrWhiteSpace(t.DmaReviewDirectory)) {
                dma=DmaReview.Check(t.DmaReviewDirectory,token,t.DmaAllowLocal);
                if(t.DmaUsePhaseAnchor && (!t.DmaAllowLocal || !dma.SelectedDirectPathVerified ||
                    dma.GlobalPhase==null || !dma.GlobalPhase.Measured || !dma.GlobalPhase.SeamExact))
                    throw new InvalidDataException("A verified direct-route sample phase and local seam are required.");
                long phaseStart=t.DmaUsePhaseAnchor?dma.GlobalPhase.AnchorCapturedFrame.Value:dma.StartFrame;
                long phaseEnd=t.DmaUsePhaseAnchor?dma.GlobalPhase.NextAnchorCapturedFrame.Value:dma.EndFrame;
                if(b.Edition!="WPAJ" || !String.Equals(Path.GetFullPath(t.Input),dma.Wave,StringComparison.OrdinalIgnoreCase) ||
                   t.LoopStartFrame!=phaseStart || t.LoopEndFrame!=phaseEnd ||
                   !String.Equals(t.Status,"inferred",StringComparison.OrdinalIgnoreCase) ||
                   !String.IsNullOrWhiteSpace(t.RuntimeLoopReviewFile) || t.OneShotVerified ||
                   t.CropStartFrame.HasValue || t.CropEndFrame.HasValue)
                    throw new InvalidDataException("DMA review does not match the requested inferred track.");
            }
            string status=(t.Status??"unconfirmed").ToLowerInvariant();
            if(status!="confirmed" && status!="inferred" && status!="unconfirmed") throw new InvalidDataException("Invalid Status.");
            if(status!="confirmed" && !b.AllowUnconfirmed) throw new InvalidDataException("Unconfirmed/inferred track requires AllowUnconfirmed.");
            if(status=="confirmed" && String.IsNullOrWhiteSpace(t.Evidence)) throw new InvalidDataException("Confirmed status requires Evidence.");
            if(!String.IsNullOrWhiteSpace(t.Title) && String.IsNullOrWhiteSpace(t.TitleStatus) && !b.AllowUnconfirmed)
                throw new InvalidDataException("A title without a review status requires AllowUnconfirmed.");
            if(!String.IsNullOrWhiteSpace(t.TitleStatus)) {
                if(t.TitleStatus!="user" && t.TitleStatus!="inferred" && t.TitleStatus!="unconfirmed")
                    throw new InvalidDataException("Invalid title status.");
                if(t.TitleStatus=="user" && String.IsNullOrWhiteSpace(t.TitleEvidence))
                    throw new InvalidDataException("User-selected title requires title evidence.");
                if(!String.IsNullOrWhiteSpace(t.Title) && t.TitleStatus!="user" && !b.AllowUnconfirmed)
                    throw new InvalidDataException("Unconfirmed title requires AllowUnconfirmed.");
            }
            double loops=Number(t.Loops??b.Loops,"Loops"), minutes=Number(t.TargetMinutes??b.TargetMinutes,"TargetMinutes"), fade=Number(t.FadeSeconds??b.FadeSeconds,"FadeSeconds");
            string nonLoop=(t.NonLoop??b.NonLoop??"error").ToLowerInvariant();
            if(nonLoop!="error" && nonLoop!="once") throw new InvalidDataException("NonLoop must be error or once.");
            if(loops<1 || loops!=Math.Floor(loops) || loops>10000) throw new InvalidDataException("Loops must be an integer from 1 to 10000.");
            if(t.LoopStartFrame.HasValue!=t.LoopEndFrame.HasValue) throw new InvalidDataException("Both loop frame markers are required.");
            if(t.LoopStartFrame.HasValue && String.IsNullOrWhiteSpace(t.Evidence))
                throw new InvalidDataException("Explicit loop markers require evidence.");
            if(!String.IsNullOrWhiteSpace(t.RuntimeLoopReviewFile) &&
               ((status!="confirmed" && !b.AllowUnconfirmed) || !t.LoopStartFrame.HasValue || t.OneShotVerified ||
                t.CropStartFrame.HasValue || t.CropEndFrame.HasValue ||
                !String.Equals(t.Category,"bgm",StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Runtime review requires BGM, explicit frames, an uncropped local WAV and permission for unconfirmed tracks.");
            if(!String.IsNullOrWhiteSpace(t.NativeOneShotReviewFile) &&
               (b.Edition!="WPAJ" || status!="confirmed" || !t.OneShotVerified || t.LoopStartFrame.HasValue ||
                t.CropStartFrame.HasValue || t.CropEndFrame.HasValue || !String.IsNullOrWhiteSpace(t.RuntimeLoopReviewFile) ||
                !String.Equals(t.Category,"bgm",StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Native one-shot review requires confirmed WPAJ BGM without loop or crop markers.");
            string format=(t.Format??b.Format).ToLowerInvariant();
            if((b.AudioRate!=0 && (b.AudioRate<8000 || b.AudioRate>192000)) ||
               (b.AudioChannels<0 || b.AudioChannels>2) || (b.BitDepth!=16 && b.BitDepth!=24) ||
               b.FlacLevel<0 || b.FlacLevel>12 || b.Mp3Kbps<64 || b.Mp3Kbps>320)
                throw new InvalidDataException("Invalid audio settings.");
            if(!String.IsNullOrEmpty(b.Cover) && format=="wav") throw new InvalidDataException("WAV cover art is unsupported; omit Cover for WAV.");
            if(Directory.Exists(temp) || File.Exists(temp)) throw new IOException("Temporary path already exists.");
            Directory.CreateDirectory(temp); ownTemp=true;
            if(t.OneShotVerified && status=="confirmed" && !String.IsNullOrWhiteSpace(t.OneShotEvidence) && HasLoopTags(b.Ffmpeg,t.Input,token))
                throw new InvalidDataException("One-shot evidence conflicts with loop metadata tags.");
            if(!String.IsNullOrWhiteSpace(t.NativeOneShotReviewFile)) {
                if(!String.Equals(Path.GetExtension(t.Input),".wav",StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Native one-shot review requires the original WAV.");
                var one=AdventureReview.NativeBoundaryReview.OneShot.Check(t.Input,t.NativeOneShotReviewFile,b.Edition);
                if(!one.FullIsolationVerified) throw new InvalidDataException("Native one-shot requires verified full isolation.");
            }
            string pcm=Path.Combine(temp,"input.wav");
            // PCM WAV is read directly. Other input formats are decoded into the private work directory.
            if(String.Equals(Path.GetExtension(t.Input),".wav",StringComparison.OrdinalIgnoreCase)) pcm=t.Input;
            else Encode(b.Ffmpeg,new List<string>{"-nostdin","-v","error","-n","-i",t.Input,"-map","0:a:0","-c:a","pcm_s16le",pcm},token);
              if(t.CropStartFrame.HasValue || t.CropEndFrame.HasValue) {
                  if(!t.CropStartFrame.HasValue || !t.CropEndFrame.HasValue ||
                     t.CropStartFrame.Value<0 || t.CropEndFrame.Value<=t.CropStartFrame.Value)
                      throw new InvalidDataException("Both valid crop frame markers are required.");
                  using(PcmReader original=new PcmReader(pcm)) {
                      if(t.CropEndFrame.Value>original.Frames) throw new InvalidDataException("Crop exceeds audio.");
                      if(b.UseEmbeddedLoops && (original.LoopStart.HasValue || t.EmbeddedStart.HasValue || t.DspLoopPath!=null))
                          throw new InvalidDataException("Cropping requires embedded loops to be disabled.");
                      string cropped=Path.Combine(temp,"cropped.wav");
                      original.Render(cropped,false,0,0,t.CropEndFrame.Value-t.CropStartFrame.Value,0,token,null,t.CropStartFrame.Value);
                      pcm=cropped;
                  }
              }
            string rendered=Path.Combine(temp,"rendered.wav");
            using(PcmReader reader=new PcmReader(pcm)) {
                long? embeddedStart=b.UseEmbeddedLoops?(t.EmbeddedStart??reader.LoopStart):null;
                long? embeddedEnd=b.UseEmbeddedLoops?(t.EmbeddedEnd??reader.LoopEnd):null;
                if(b.UseEmbeddedLoops) loopNote=reader.LoopNote;
                long total=reader.Frames, start=t.LoopStartFrame??embeddedStart??0, end=t.LoopEndFrame??embeddedEnd??total;
                bool has=t.LoopStartFrame.HasValue || (embeddedStart.HasValue && embeddedEnd.HasValue);
                if(has && (start<0 || end<=start || end>total)) throw new InvalidDataException("Loop markers outside PCM frames.");
                bool oneShot=t.OneShotVerified;
                if(oneShot) {
                    if(String.IsNullOrWhiteSpace(t.OneShotEvidence))
                        throw new InvalidDataException("Verified one-shot requires separate positive evidence.");
                    if(status!="confirmed") throw new InvalidDataException("Verified one-shot requires confirmed status.");
                    if(has || reader.LoopStart.HasValue || t.EmbeddedStart.HasValue || t.EmbeddedEnd.HasValue ||
                        t.DspLoopPath!=null || !String.IsNullOrEmpty(reader.LoopNote))
                        throw new InvalidDataException("One-shot evidence conflicts with loop markers or loop metadata.");
                    loops=1; minutes=0; fade=0; nonLoopOnce=true;
                }
                if(!has && (loops>1 || minutes>0)) {
                    if(nonLoop!="once") throw new InvalidDataException("Loop expansion requires explicit loop markers.");
                    nonLoopOnce=true; minutes=0;
                }
                long output=has ? checked(start+checked((end-start)*(long)loops)) : total;
                if(dma!=null && minutes<=0) output=checked(start+checked((end-start)*((long)loops-1)));
                if(minutes>0) output=checked((long)Math.Round(minutes*60*reader.Rate,MidpointRounding.AwayFromZero));
                long fadeFrames=checked((long)Math.Round(fade*reader.Rate,MidpointRounding.AwayFromZero));
                long sourceOffset=0;
                if(oneShot) {
                    long[] range=reader.NonLoopEdgeRange(token);
                    sourceOffset=range[0]; output=range[1]-range[0];
                    loopNote="verified one-shot; fade disabled; edge trim start="+sourceOffset+" frames, end="+(reader.Frames-range[1])+" frames";
                }
                if(output<=0) throw new InvalidDataException("Empty output.");
                bool useDspLoop=has && t.DspLoopPath!=null && start==t.EmbeddedStart && end==t.EmbeddedEnd;
                bool waveHeaderLoop=has && b.UseEmbeddedLoops && reader.LoopStart==start && reader.LoopEnd==end;
                // A WAV smpl chunk describes markers, but does not prove a BGM loop.
                // Require matching PCM cycles whenever that WAV is expanded.
                if(!String.IsNullOrWhiteSpace(t.RuntimeLoopReviewFile)) {
                    if(b.Edition!="WPAJ" || t.Input.StartsWith("@") ||
                       !String.Equals(Path.GetExtension(t.Input),".wav",StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Runtime review requires a local WPAJ WAV.");
                    var native=RuntimeLoopReviews.Check(t.Input,t.RuntimeLoopReviewFile,b.Edition,start,end)
                        as AdventureReview.NativeLoopProof;
                    if(native!=null) {
                        if(status=="confirmed" && !AdventureReview.NativeBoundaryReview.IsVerifiedCanonicalLoop(native))
                            throw new InvalidDataException("Native loop requires verified canonical intro and full isolation.");
                        sourceOffset=native.SourceStartFrame;
                        if(sourceOffset<0 || sourceOffset>start) throw new InvalidDataException("Invalid native pre-roll.");
                        if(minutes<=0) {
                            if(native.Schema==AdventureReview.NativeBoundaryReview.Anchor.ExactSchema ||
                               native.Schema==AdventureReview.NativeBoundaryReview.Anchor.LocalSchema) {
                                long[] boundaries=native.NativeObservedBoundaries;
                                if(boundaries==null || boundaries.Length<2 ||
                                   boundaries[0]<sourceOffset || boundaries[boundaries.Length-2]!=start ||
                                   boundaries[boundaries.Length-1]!=end)
                                    throw new InvalidDataException("Native cycle count has no complete observed boundary map.");
                                int prefix=boundaries.Length-2;
                                output=loops<=prefix ? checked(boundaries[(int)loops]-sourceOffset) :
                                    checked((start-sourceOffset)+checked((end-start)*(long)(loops-prefix)));
                            } else {
                            output=checked(output-sourceOffset);
                            // A later verified repeat may already include complete
                            // native cycles in the captured prefix. Count them once.
                    if((native.Schema==AdventureReview.NativeBoundaryReview.Anchor.ExactSchema ||
                        native.Schema==AdventureReview.NativeBoundaryReview.Anchor.GridSchema ||
                        native.Schema==AdventureReview.NativeBoundaryReview.Anchor.OnsetSchema ||
                        native.Schema==AdventureReview.NativeBoundaryReview.Anchor.LocalSchema) &&
                               native.NativePrefixCycles>0)
                                output=checked(output-checked((end-start)*native.NativePrefixCycles));
                            }
                        }
                    }
                    loopNote="runtime evidence checked; see the review file for its scope";
                } else if(dma!=null) {
                    loopNote="DMA review: "+(t.DmaUsePhaseAnchor?"measured new-voice phase and local seam":dma.BoundaryKind)+"; canonical intro, full isolation and scene unverified";
                } else if(has && !useDspLoop && (!waveHeaderLoop || loops>1 || minutes>0)) {
                    LoopProof proof=reader.ProveLoop(start,end,token);
                    if(!proof.SampleExact) throw new InvalidDataException("Loop unverified: "+proof.Reason);
                }
                using(PcmReader loopReader=useDspLoop?new PcmReader(t.DspLoopPath):null)
                    reader.Render(rendered,has,start,end,output,Math.Min(output,fadeFrames),token,loopReader,sourceOffset);
                r.Peak=reader.Peak; r.Frames=output; r.SampleRate=reader.Rate;
                if(reader.Peak==0) throw new InvalidDataException("Silent output is excluded.");
            }
            string encoded=Path.Combine(temp,"encoded"+Ext(format));
            List<string> a=new List<string>{"-nostdin","-v","error","-n","-i",rendered};
            if(!String.IsNullOrEmpty(b.Cover) && !File.Exists(b.Cover)) throw new FileNotFoundException("Cover missing.",b.Cover);
            a.AddRange(new string[]{"-map","0:a:0","-map_metadata","-1"});
            switch(format) {
                case "wav": a.AddRange(new string[]{"-c:a",b.BitDepth==24?"pcm_s24le":"pcm_s16le"}); break;
                case "flac": a.AddRange(new string[]{"-c:a","flac","-compression_level",b.FlacLevel.ToString(Inv)}); break;
                case "mp3": a.AddRange(new string[]{"-c:a","libmp3lame","-id3v2_version","3"});
                    if(b.Mp3Vbr) a.AddRange(new string[]{"-q:a","2"});
                    else a.AddRange(new string[]{"-b:a",b.Mp3Kbps.ToString(Inv)+"k"}); break;
                case "alac": a.AddRange(new string[]{"-c:a","alac"}); break;
            }
            if(b.AudioRate>0) a.AddRange(new string[]{"-ar",b.AudioRate.ToString(Inv)});
            if(b.AudioChannels>0) a.AddRange(new string[]{"-ac",b.AudioChannels.ToString(Inv)});
            if(format=="flac" || format=="alac") {
                string sample=b.BitDepth==24?"s32":"s16";
                if(format=="alac") sample+="p";
                a.AddRange(new string[]{"-sample_fmt",sample});
                if(b.BitDepth==24) a.AddRange(new string[]{"-bits_per_raw_sample","24"});
            }
            if(format=="alac") a.AddRange(new string[]{"-f","ipod"});
            a.Add(encoded); Encode(b.Ffmpeg,a,token); token.ThrowIfCancellationRequested();
            // All formats use the same Mutagen metadata writer. Audio-only FFmpeg
            // is independent of image codecs. The request lives only in the
            // private per-track temporary directory (removed on error/stop).
            Dictionary<string,string> tags=new Dictionary<string,string>();
            tags["title"]=t.Title; tags["album"]=t.Album; tags["artist"]=t.Artist;
            tags["composer"]=t.Composer; tags["genre"]=t.Genre; tags["year"]="2009";
            if(t.Number.HasValue) tags["track"]=t.Number.Value.ToString(Inv);
            string metadata=Path.Combine(temp,"metadata.json");
            File.WriteAllText(metadata,Json(new { Tags=tags,Cover=b.Cover }),new UTF8Encoding(false));
            if(server!=null) server.Write(encoded,metadata,token); else Encode(b.MetadataWriter,new List<string> { encoded,metadata },token,temp);
            token.ThrowIfCancellationRequested();
            File.Move(encoded,dest); r.State="ok"; r.Detail="Exported; status="+status+(nonLoopOnce?"; non-loop exported once":"")+
                (loopNote==null?"":"; WARNING: "+loopNote)+(r.Peak==0?"; WARNING: silent PCM":"");
        } catch(OperationCanceledException) { r.State="cancelled"; r.Detail="Cancelled."; }
          catch(Exception e) { r.State="error"; r.Detail=e.Message; }
        finally { if(ownTemp && Directory.Exists(temp)) { try { Directory.Delete(temp,true); } catch(IOException) {} catch(UnauthorizedAccessException) {} } }
        return r;
    }
    public static Result[] Run(Batch b,CancellationToken token,Action<Result> progress) {
        token.ThrowIfCancellationRequested();
        // Recording and container preparation resolve paths in place. Keep the caller's
        // configuration reusable after success, failure or cancellation.
        b=new JavaScriptSerializer { MaxJsonLength=16000000 }.Deserialize<Batch>(Json(b));
        if(b.Tracks==null || b.Tracks.Length==0) throw new InvalidDataException("No tracks.");
        if(b.Tracks.Any(t=>t==null)) throw new InvalidDataException("Null track.");
        EditionGuard.RequireEdition(b.Edition);
        foreach(Track t in b.Tracks) if(t.Composer==null && b.Edition=="WPAJ") t.Composer=BgmCredits.Japanese;
        if(b.Record!=null) {
            EditionGuard.Check(b.Edition,b.Record.Wad);
            if(!String.IsNullOrWhiteSpace(b.Record.SceneSource))
                EditionGuard.Check(b.Edition,b.Record.SceneSource,b.ProvenanceTmd,b.ProvenanceApp);
            if(b.Edition!="WPAJ" && !String.IsNullOrWhiteSpace(b.Record.SongId))
                throw new InvalidDataException("WPAJ playback presets are unavailable for other editions.");
        }
        var checkedContainers=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(Track t in b.Tracks) {
            if(!String.IsNullOrWhiteSpace(t.Member) && checkedContainers.Add(t.Input??""))
                EditionGuard.Check(b.Edition,t.Input,b.ProvenanceTmd,b.ProvenanceApp);
            if(AssetPolicy.Deferred(t.Id) || AssetPolicy.Deferred(t.Input) || AssetPolicy.Deferred(t.Member) || AssetPolicy.DeferredCategory(t.Category))
                throw new InvalidDataException("ME and jingles are held for review and excluded from BGM export.");
        }
        foreach(Track t in b.Tracks) {
            if(AssetPolicy.ExcludedCategory(t.Category) || AssetPolicy.Excluded(t.Id) || AssetPolicy.Excluded(t.Input) || AssetPolicy.Excluded(t.Member))
                t.InputError="Environmental audio and silence are excluded.";
        }
        if(b.Record!=null && b.Tracks.Any(t=>!String.IsNullOrWhiteSpace(t.InputError)))
            throw new InvalidDataException("Excluded tracks cannot be recorded.");
        if(b.Record!=null && b.Tracks.Any(t=>t.OneShotVerified))
            throw new InvalidDataException("One-shot processing requires a confirmed local input, not a new mixed recording.");
        if(b.Record!=null && b.Tracks.Any(t=>!String.IsNullOrWhiteSpace(t.RuntimeLoopReviewFile)))
            throw new InvalidDataException("Runtime loop reviews cannot be applied to new mixed recordings.");
        if(b.Record!=null && b.Tracks.Any(t=>!String.IsNullOrWhiteSpace(t.NativeOneShotReviewFile)))
            throw new InvalidDataException("Native one-shot reviews cannot be applied to new mixed recordings.");
        if(String.IsNullOrWhiteSpace(b.Output)) throw new InvalidDataException("Output directory required.");
        if(String.IsNullOrWhiteSpace(b.Ffmpeg)) b.Ffmpeg=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tools","ffmpeg.exe");
        if(String.IsNullOrWhiteSpace(b.MetadataWriter)) b.MetadataWriter=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tools","metadata-tag","metadata-tag.exe");
        if(!File.Exists(b.MetadataWriter)) throw new FileNotFoundException("Bundled metadata writer missing.",b.MetadataWriter);
        if(b.Parallelism<1 || b.Parallelism>4) throw new InvalidDataException("Parallelism must be 1 to 4.");
        if(b.Record!=null) {
            // Reject invalid destinations before starting a potentially long recording.
            string[] destinations=b.Tracks.Select(t=>Path.GetFullPath(Path.Combine(b.Output,SafeId(t.Id)+Ext(t.Format??b.Format)))).ToArray();
            if(destinations.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=destinations.Length)
                throw new InvalidDataException("Duplicate output filenames.");
            if(destinations.Any(File.Exists)) throw new IOException("A recording output already exists; choose a new destination.");
            if(b.Record.CandidateCrop && (b.Tracks.Length!=1 || b.Tracks[0].Input!="@mix" ||
                b.Tracks[0].CropStartFrame.HasValue || b.Tracks[0].CropEndFrame.HasValue))
                throw new InvalidDataException("Candidate crop requires one @mix track without manual capture crop.");
            if(!b.AllowUnconfirmed && !b.Tracks.Any(t=>t!=null && String.Equals(t.Status,"confirmed",StringComparison.OrdinalIgnoreCase) && !String.IsNullOrWhiteSpace(t.Evidence)))
                throw new InvalidDataException("Recording requires a confirmed track with evidence or AllowUnconfirmed=true.");
            SongCatalog.Resolve(b.Record,b.AllowUnconfirmed);
            string[] dumps=Recording.Run(b.Record,token);
            if(b.Record.CandidateCrop) {
                string reportPath=Path.Combine(b.Record.Directory,"sequence-signature.json");
                var report=new JavaScriptSerializer().Deserialize<SequenceEvidence.Report>(File.ReadAllText(reportPath));
                if(report==null || !report.Passed || report.SuggestedEndFrame<=report.SuggestedStartFrame)
                    throw new InvalidDataException("No passing candidate range is available.");
                using(PcmReader pcm=new PcmReader(Path.Combine(b.Record.Directory,"mix.wav"))) {
                    if(pcm.Rate!=48000 || report.SuggestedStartFrame<0 || report.SuggestedEndFrame>pcm.Frames)
                        throw new InvalidDataException("Estimated range exceeds the 48 kHz selected mixer capture.");
                }
                b.Tracks[0].CropStartFrame=report.SuggestedStartFrame;
                b.Tracks[0].CropEndFrame=report.SuggestedEndFrame;
                b.UseEmbeddedLoops=false;
                b.Tracks[0].Evidence=(b.Tracks[0].Evidence??"")+"; estimated sequence crop; boundaries and isolation unverified";
            }
            foreach(Track t in b.Tracks) {
                if(t.Input=="@mix") t.Input=Path.Combine(b.Record.Directory,"mix.wav");
                else if(t.Input!=null && t.Input.StartsWith("@dsp:")) {
                    int index; if(!Int32.TryParse(t.Input.Substring(5),out index) || index<0 || index>=dumps.Length)
                        throw new InvalidDataException("Requested DSP dump index does not exist.");
                    t.Input=dumps[index];
                }
            }
        }
        Directory.CreateDirectory(b.Output);
        string[] paths=b.Tracks.Select(t=>Path.Combine(b.Output,SafeId(t.Id)+Ext(t.Format??b.Format))).ToArray();
        if(paths.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=paths.Length) throw new InvalidDataException("Duplicate output filenames.");
        foreach(Track t in b.Tracks) if(String.IsNullOrWhiteSpace(t.Input) || paths.Contains(Path.GetFullPath(t.Input),StringComparer.OrdinalIgnoreCase)) throw new InvalidDataException("Missing input or input/output collision.");
        string staging=null; bool ownStaging=false; MetadataServer server=null;
        try {
            if(b.Tracks.Any(t=>!String.IsNullOrWhiteSpace(t.Member))) {
                staging=Path.Combine(b.Output,".adventure-input-"+Guid.NewGuid().ToString("N"));
                if(Directory.Exists(staging) || File.Exists(staging)) throw new IOException("Staging path exists.");
                Directory.CreateDirectory(staging); ownStaging=true; ContainerReader.Prepare(b,staging,token);
            }
            if(MetadataServer.IsBundled(b.MetadataWriter)) { MetadataServer.ValidateCover(b.Cover); server=new MetadataServer(b.MetadataWriter); }
            Result[] results=new Result[b.Tracks.Length];
            Parallel.For(0,b.Tracks.Length,new ParallelOptions { MaxDegreeOfParallelism=b.Parallelism },delegate(int i) {
                results[i]=Export(b,b.Tracks[i],paths[i],token,server); if(progress!=null) progress(results[i]);
            });
            return results;
        } finally {
            if(server!=null)server.Dispose();
            if(ownStaging && Directory.Exists(staging)) { try { Directory.Delete(staging,true); } catch(IOException) {} catch(UnauthorizedAccessException) {} }
        }
    }
}
}
