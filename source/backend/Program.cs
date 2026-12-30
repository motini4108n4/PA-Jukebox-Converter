using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Globalization;
using System.Windows.Forms;
using System.Web.Script.Serialization;

namespace AdventureExport {
static class Program {
    static int RunBatch(string input,string report,CancellationToken cancel) {
        if(report!=null && File.Exists(report)) throw new IOException("Report already exists; preserved.");
        Result[] result=Pipeline.Run(Pipeline.Load(input),cancel,delegate(Result r) {
            lock(typeof(Program)) { Console.WriteLine(Pipeline.Json(r)); Console.Out.Flush(); }
        });
        if(report!=null) NewFile(report,Pipeline.Json(result));
        foreach(Result r in result) if(r.State!="ok") return 1;
        return 0;
    }
    public const string Template="{\n  \"Output\": \"output\",\n  \"Format\": \"flac\",\n  \"Parallelism\": 2,\n  \"Loops\": 1,\n  \"TargetMinutes\": 0,\n  \"FadeSeconds\": 0,\n  \"AllowUnconfirmed\": false,\n  \"Tracks\": [{\n    \"Id\": \"local-001\",\n    \"Input\": \"local-recording.wav\",\n    \"Status\": \"unconfirmed\",\n    \"Evidence\": \"\",\n    \"Title\": \"\",\n    \"Album\": \"\",\n    \"Artist\": \"\",\n    \"Genre\": \"Soundtrack\",\n    \"Number\": 1\n  }]\n}\n";
    public static void NewFile(string path,string text) {
        using(FileStream f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(StreamWriter w=new StreamWriter(f,new UTF8Encoding(false))) w.Write(text);
    }
    static int NativeExport(string[] args) {
        string proof=Path.GetFullPath(args[1]);
        var p=new JavaScriptSerializer().Deserialize<AdventureReview.NativeLoopProof>(File.ReadAllText(proof,Encoding.UTF8));
        if(p==null || !p.Passed) throw new InvalidDataException("A passed native boundary review is required.");
        string wave=Path.Combine(p.PositiveDirectory,"owned.wav");
        var reviewed=(AdventureReview.NativeLoopProof)AdventureReview.NativeBoundaryReview.Check(wave,proof,"WPAJ",p.StartFrame,p.EndFrame);
        bool allow=false; double minutes=0; bool haveMinutes=false;
        for(int i=10;i<args.Length;i+=2) {
            if(args[i]=="--minutes" && !haveMinutes) { minutes=Double.Parse(args[i+1],CultureInfo.InvariantCulture); haveMinutes=true; }
            else if(args[i]=="--allow-unconfirmed" && !allow && args[i+1]=="yes") allow=true;
            else throw new ArgumentException("Unknown or repeated native export option.");
        }
        bool canonical=AdventureReview.NativeBoundaryReview.IsVerifiedCanonicalLoop(reviewed);
        if(!canonical && !allow) throw new InvalidDataException("Unconfirmed native loop requires --allow-unconfirmed yes.");
        var title=AdventureReview.NativeBoundaryReview.AdoptedTitle(p.SequenceKey);
        Track t=new Track { Id=p.SequenceKey,Input=wave,Category="bgm",Status=canonical?"confirmed":"inferred",
            Evidence="Forced native selector "+p.Selector+"; linked returns, silent control and matching PCM seams. Scene use unconfirmed.",
            LoopStartFrame=p.StartFrame,LoopEndFrame=p.EndFrame,RuntimeLoopReviewFile=proof,
            Title=title==null?null:title.Kanji,
            TitleStatus=title==null?"unconfirmed":"user",
            TitleEvidence=title==null?null:title.Evidence,
            Album="ポケモン不思議のダンジョン いくぞ! 嵐の冒険団",Genre="Soundtrack",Composer=BgmCredits.Japanese };
        Batch b=new Batch { Edition="WPAJ",Output=Path.GetFullPath(args[3]),Format=args[5],
            Loops=Double.Parse(args[7],CultureInfo.InvariantCulture),
            FadeSeconds=Double.Parse(args[9],CultureInfo.InvariantCulture),
            TargetMinutes=minutes,AllowUnconfirmed=allow,UseEmbeddedLoops=false,Tracks=new[]{t} };
        Result[] result=Pipeline.Run(b,CancellationToken.None,delegate(Result r) { Console.WriteLine(Pipeline.Json(r)); });
        foreach(Result r in result) if(r.State!="ok") return 1;
        return 0;
    }
    static int DmaExport(string[] args) {
        bool phase=args[10]=="--accept-phase";
        bool local=args[10]=="--accept-marker" || phase;
        var proof=DmaReview.Check(args[1],CancellationToken.None,local);
        if(phase && (!proof.SelectedDirectPathVerified || proof.GlobalPhase==null ||
            !proof.GlobalPhase.Measured || !proof.GlobalPhase.SeamExact))
            throw new InvalidDataException("A verified direct-route sample phase and local seam are required.");
        double minutes=0;
        if(args.Length==14) minutes=Double.Parse(args[13],CultureInfo.InvariantCulture);
        var title=AdventureReview.NativeBoundaryReview.AdoptedTitle(proof.SequenceKey);
        var t=new Track { Id=proof.SequenceKey,Input=proof.Wave,Category="bgm",Status="inferred",
            Evidence=proof.Scope,LoopStartFrame=phase?proof.GlobalPhase.AnchorCapturedFrame:proof.StartFrame,
            LoopEndFrame=phase?proof.GlobalPhase.NextAnchorCapturedFrame:proof.EndFrame,
            DmaReviewDirectory=Path.GetFullPath(args[1]),DmaAllowLocal=local,DmaUsePhaseAnchor=phase,Title=title==null?null:title.Kanji,
            TitleStatus=title==null?"unconfirmed":"user",TitleEvidence=title==null?null:title.Evidence,
            Album="ポケモン不思議のダンジョン いくぞ! 嵐の冒険団",Genre="Soundtrack",Composer=BgmCredits.Japanese };
        var b=new Batch { Edition="WPAJ",Output=Path.GetFullPath(args[3]),Format=args[5],
            Loops=Double.Parse(args[7],CultureInfo.InvariantCulture),FadeSeconds=Double.Parse(args[9],CultureInfo.InvariantCulture),
            TargetMinutes=minutes,AllowUnconfirmed=true,UseEmbeddedLoops=false,Tracks=new[]{t} };
        var results=Pipeline.Run(b,CancellationToken.None,delegate(Result r) { Console.WriteLine(Pipeline.Json(r)); });
        foreach(var r in results) if(r.State!="ok") return 1;
        return 0;
    }
    static void PrintUsage() {
        Console.WriteLine("DMA: --inspect-dma-loop <review-dir> [--allow-marker]");
        Console.WriteLine("DMA: --export-dma-loop <review-dir> --out <new-dir> --format wav|flac|mp3|alac --loops <n> --fade <seconds> --accept-steady|--accept-marker|--accept-phase yes [--minutes <n>]");
        Console.WriteLine("Edition identity: --identify-edition <wad|app> [title.tmd] or --identify-edition <member.at7> <title.tmd> <parent.app>");
        Console.WriteLine("Runtime loop review: --inspect-runtime-loop <local.wav> <review.json> (WPAJ, explicitly reviewed only)");
        Console.WriteLine("Additional light-backend commands:\n  --inspect-bank-samples <local.app|local.at7> <bank-member>\n  --sample-info <local.app|local.at7> <sample-member>\n  --extract-sample <local.app|local.at7> <sample-member> <new.wav> [passes]\n  --sequence-loop-map <local.app|local.at7> <sequence-member>\n  --sequence-loop-catalog <local.app|local.at7>\n  --loop-proof <pcm16.wav> <start-frame> <end-frame>\n  --find-loop <pcm16.wav> <start-frame> <min-period-frames> <max-period-frames>\nSample extraction is a single waveform, not a complete BGM. Sequence maps are hypotheses.");
        Console.WriteLine("Adventure Squad Export\n  --template <new.json>\n  --wave-info <pcm16.wav>\n  --compare <pcm16.wav> <first-frame> <second-frame> <frames>\n  --list-songs <catalog.json>\n  --check-selection <recording-dir> <select.txt> <metadata.json>\n  --verify-sequence-timing <local.app> <ax.csv> <metadata.json> <sys_menu|sys_map>\n  --inspect-container <local.app|local.at7>\n  --inspect-dse <local.app|local.at7>\n  --inspect-tree <local.app|local.at7>\n  --inspect-map-labels <local.app|local.at7>\n  --inspect-game-tables <local.app|local.at7>\n  --run <batch.json> [--report <new.json>]\nLaunch AdventureUnified.exe for the UI.");
    }
    [STAThread]
    static int Main(string[] args) {
        if(args.Length==0) { Console.Error.WriteLine("Use --run <batch.json> [--report <new.json>] or launch AdventureUnified.exe."); return 2; }
        try {
            Console.OutputEncoding=new UTF8Encoding(false);
            if((args.Length==2 || (args.Length==3 && args[2]=="--allow-marker")) && args[0]=="--inspect-dma-loop") {
                Console.WriteLine(Pipeline.Json(DmaReview.Check(args[1],CancellationToken.None,args.Length==3))); return 0;
            }
            if((args.Length==2 || (args.Length==3 && args[2]=="--allow-marker")) && args[0]=="--write-dma-review") {
                Console.WriteLine(Pipeline.Json(DmaReview.Write(args[1],args.Length==3))); return 0;
            }
            if((args.Length==12 || args.Length==14) && args[0]=="--export-dma-loop" &&
               args[2]=="--out" && args[4]=="--format" && args[6]=="--loops" && args[8]=="--fade" &&
                (args[10]=="--accept-steady" || args[10]=="--accept-marker" || args[10]=="--accept-phase") && args[11]=="yes" && (args.Length==12 || args[12]=="--minutes"))
                return DmaExport(args);
            if((args.Length==10 || args.Length==12 || args.Length==14) && args[0]=="--native-export" &&
               args[2]=="--out" && args[4]=="--format" && args[6]=="--loops" && args[8]=="--fade" &&
               (args.Length==10 || args[10]=="--minutes" || args[10]=="--allow-unconfirmed")) return NativeExport(args);
            if(args[0]=="--identify-edition" && (args.Length>=2 && args.Length<=4)) {
                string id=EditionGuard.Identify(args[1],args.Length>=3?args[2]:null,args.Length==4?args[3]:null);
                Console.WriteLine(Pipeline.Json(new { Edition=id, Scope="WAD TMD title ID or APP content hash matched to supplied TMD; signature authenticity not checked." }));
                return 0;
            }
            if(args[0]=="--inspect-runtime-loop" && args.Length==3) {
                Console.WriteLine(Pipeline.Json(RuntimeLoopReviews.Check(args[1],args[2],"WPAJ")));
                return 0;
            }
            if(args[0]=="--worker" && args.Length==4) {
                if(File.Exists(args[3])) throw new OperationCanceledException();
                using(CancellationTokenSource cancel=new CancellationTokenSource())
                using(CancellationTokenSource finished=new CancellationTokenSource()) {
                    Task watcher=Task.Factory.StartNew(delegate {
                        while(!finished.IsCancellationRequested) {
                            if(File.Exists(args[3])) { cancel.Cancel(); return; }
                            finished.Token.WaitHandle.WaitOne(100);
                        }
                    },TaskCreationOptions.LongRunning);
                    try { return RunBatch(args[1],args[2],cancel.Token); }
                    finally { finished.Cancel(); watcher.Wait(); }
                }
            }
            if(args.Length==1 && (args[0]=="--help" || args[0]=="-h")) { PrintUsage(); return 0; }
            if(args[0]=="--template" && args.Length==2) { NewFile(args[1],Template.Insert(1,"\n  \"Edition\": \"\",")); return 0; }
            if(args[0]=="--wave-info" && args.Length==2) {
                using(PcmReader p=new PcmReader(args[1])) Console.WriteLine(Pipeline.Json(new { Rate=p.Rate, Channels=p.Channels, Frames=p.Frames, Seconds=(double)p.Frames/p.Rate }));
                return 0;
            }
            if(args[0]=="--loop-proof" && args.Length==4) {
                using(PcmReader p=new PcmReader(args[1])) {
                    LoopProof proof=p.ProveLoop(Int64.Parse(args[2],CultureInfo.InvariantCulture),
                        Int64.Parse(args[3],CultureInfo.InvariantCulture),CancellationToken.None);
                    Console.WriteLine(Pipeline.Json(proof)); return proof.SampleExact?0:1;
                }
            }
            if(args[0]=="--find-loop" && args.Length==5) {
                using(PcmReader p=new PcmReader(args[1])) {
                    LoopSearch result=p.FindLoop(Int64.Parse(args[2],CultureInfo.InvariantCulture),
                        Int64.Parse(args[3],CultureInfo.InvariantCulture),Int64.Parse(args[4],CultureInfo.InvariantCulture),CancellationToken.None);
                    Console.WriteLine(Pipeline.Json(result)); return result.Found?0:1;
                }
            }
            if(args[0]=="--sample-info" && args.Length==3) {
                Console.WriteLine(Pipeline.Json(BankSamples.Info(BankSamples.Decode(args[1],args[2],CancellationToken.None)))); return 0;
            }
            if(args[0]=="--inspect-bank-samples" && args.Length==3) {
                Console.WriteLine(Pipeline.Json(BankSamples.ListSource(args[1],args[2],CancellationToken.None))); return 0;
            }
            if(args[0]=="--sequence-loop-map" && args.Length==3) {
                Console.WriteLine(Pipeline.Json(SequenceLoopMap.Read(args[1],args[2]))); return 0;
            }
            if(args[0]=="--sequence-loop-catalog" && args.Length==2) {
                Console.WriteLine(Pipeline.Json(SequenceLoopMap.Read(args[1],null))); return 0;
            }
            if(args[0]=="--extract-sample" && (args.Length==4 || args.Length==5)) {
                int repeats=args.Length==5?Int32.Parse(args[4],CultureInfo.InvariantCulture):1;
                BankSamples.Export(args[1],args[2],args[3],repeats,CancellationToken.None);
                Console.WriteLine(Pipeline.Json(new { Output=Path.GetFullPath(args[3]),Kind=BankSamples.Kind })); return 0;
            }
            if(args[0]=="--compare" && args.Length==5) {
                using(PcmReader p=new PcmReader(args[1])) Console.WriteLine(Pipeline.Json(p.Compare(
                    Int64.Parse(args[2],CultureInfo.InvariantCulture),Int64.Parse(args[3],CultureInfo.InvariantCulture),Int64.Parse(args[4],CultureInfo.InvariantCulture))));
                return 0;
            }
            if(args[0]=="--list-songs" && args.Length==2) {
                Console.WriteLine(Pipeline.Json(SongCatalog.Load(args[1]))); return 0;
            }
            if(args[0]=="--check-selection" && args.Length==4) {
                Recording.ValidateSelection(new RecordOptions { Directory=args[1], Select=args[2], SelectionMetadata=args[3], Trace=true });
                Console.WriteLine(Pipeline.Json(new { SelectionValid=true })); return 0;
            }
            if((args[0]=="--verify-sequence-timing" || args[0]=="--verify-sequence-scene") && args.Length==5) {
                SequenceEvidence.Report r=SequenceEvidence.Verify(args[1],args[2],args[3],args[4]);
                Console.WriteLine(Pipeline.Json(r)); return r.Passed?0:1;
            }
            if(args[0]=="--inspect-container" && args.Length==2) {
                Console.WriteLine(Pipeline.Json(ContainerReader.Scan(args[1],CancellationToken.None))); return 0;
            }
            if(args[0]=="--inspect-tree" && args.Length==2) {
                Console.WriteLine(Pipeline.Json(ContainerReader.Inventory(args[1],CancellationToken.None))); return 0;
            }
            if(args[0]=="--inspect-map-labels" && args.Length==2) {
                Console.WriteLine(Pipeline.Json(ContainerReader.MapLabels(args[1],CancellationToken.None))); return 0;
            }
            if(args[0]=="--inspect-game-tables" && args.Length==2) {
                Console.WriteLine(Pipeline.Json(ContainerReader.GameTables(args[1],CancellationToken.None))); return 0;
            }
            if(args[0]=="--inspect-dse" && args.Length==2) {
                Console.WriteLine(Pipeline.Json(ContainerReader.Headers(args[1],CancellationToken.None))); return 0;
            }
            if(args[0]=="--preview-check" && args.Length==5) {
                byte[] data=Preview.Build(new Track { Input=args[1],Member=args[2]=="-"?null:args[2] },args[3],args[4],CancellationToken.None);
                Console.WriteLine(Pipeline.Json(new { Bytes=data.Length,Wave=data.Length>44 && Encoding.ASCII.GetString(data,8,4)=="WAVE" })); return 0;
            }
            if(args[0]!="--run" || (args.Length!=2 && !(args.Length==4 && args[2]=="--report"))) {
                PrintUsage(); return 2;
            }
            using(CancellationTokenSource cancel=new CancellationTokenSource()) {
                Console.CancelKeyPress+=delegate(object sender,ConsoleCancelEventArgs e) { e.Cancel=true; cancel.Cancel(); };
                return RunBatch(args[1],args.Length==4?args[3]:null,cancel.Token);
            }
        } catch(OperationCanceledException) { Console.Error.WriteLine("Cancelled."); return 3; }
          catch(Exception e) { Console.Error.WriteLine(e.Message); return 2; }
    }
}
}
