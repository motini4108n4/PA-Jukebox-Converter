// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace AdventureReview {
public sealed class NativeLoopProof {
    public string Schema { get; set; }
    public bool Passed { get; set; }
    public int Selector { get; set; }
    public string SequenceKey { get; set; }
    public string PositiveDirectory { get; set; }
    public string ControlDirectory { get; set; }
    public int SampleRate { get; set; }
    public long StartFrame { get; set; }
    public long SourceStartFrame { get; set; }
    public long EndFrame { get; set; }
    public long WitnessFrame { get; set; }
    public long NativeAnchorFrame { get; set; }
    public int SpliceOffsetFrames { get; set; }
    public int NativeAnchorPass { get; set; }
    public int NativeAnchorStride { get; set; }
    public long NativeWitnessDriftFrames { get; set; }
    public long FirstNativeMarkerFrame { get; set; }
    public long FirstRenderedAnchorFrame { get; set; }
    public int NativeTargetTrack { get; set; }
    public int NativePrefixCycles { get; set; }
    public long[] NativeObservedBoundaries { get; set; }
    public int SequenceCyclesPerExportLoop { get; set; }
    public int Tracks { get; set; }
    public int LinkedTracks { get; set; }
    public int MatchedNativeNotes { get; set; }
    public long MaxNativeTimingResidualTicks { get; set; }
    public double MinimumLocalCorrelation { get; set; }
    public int MaximumJoinJump { get; set; }
    public int MaximumLocalStep { get; set; }
    public int LocalExactWindowFrames { get; set; }
    public int VoiceMatchedBlocks { get; set; }
    public int NativeReturnTracksVerified { get; set; }
    public double LocalWaveCorrelation { get; set; }
    public double LocalResidualRms { get; set; }
    public int LocalResidualPeak { get; set; }
    public int LocalSpliceJump { get; set; }
    public int LocalAnalysisWindowFrames { get; set; }
    public bool CanonicalIntroVerified { get; set; }
    public bool FullIsolationVerified { get; set; }
    public string BoundaryKind { get; set; }
    public string Scope { get; set; }
    public string Reason { get; set; }
    public Dictionary<string,string> Hashes { get; set; }
}
public sealed class NativeTitle {
    public string Kana { get; set; }
    public string Kanji { get; set; }
    public string Evidence { get; set; }
}
public sealed class NativeOneShotProof {
    public bool FullIsolationVerified { get; set; }
    public string Schema { get; set; }
    public bool Passed { get; set; }
    public int Selector { get; set; }
    public string SequenceKey { get; set; }
    public string PositiveDirectory { get; set; }
    public string ControlDirectory { get; set; }
    public int SampleRate { get; set; }
    public int Tracks { get; set; }
    public long LastTerminalFrame { get; set; }
    public long LastNonzeroFrame { get; set; }
    public long TrailingSilentFrames { get; set; }
    public string Scope { get; set; }
    public string Reason { get; set; }
    public Dictionary<string,string> Hashes { get; set; }
}
public static class NativeBoundaryReview {
    // A repeated PCM interval alone does not establish the original intro or
    // ownership of every output bus. Current native proofs leave these false.
    public static bool IsVerifiedCanonicalLoop(NativeLoopProof proof) {
        return proof!=null && proof.Passed && proof.Schema==Anchor.ExactSchema &&
            proof.CanonicalIntroVerified && proof.FullIsolationVerified;
    }
    const string Schema="adventure-native-boundary-v2";
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer { MaxJsonLength=16000000 };
    static readonly string[] PositiveFiles={"report.json","discovery.csv","owned.wav","owned.wav.resident.csv",
        "owned.wav.clock.csv","owned.wav.events.csv","owned.wav.apply.csv","owned.wav.notes.csv","boundary-state.csv"};
    static readonly string[] ControlFiles={"report.json","discovery.csv","owned.wav","owned.wav.resident.csv","owned.wav.notes.csv","boundary-state.csv"};
    static string Root { get { return AppDomain.CurrentDomain.BaseDirectory; } }
    public static NativeTitle AdoptedTitle(string key) {
        var doc=ObjectFile(Path.Combine(Root,"resources","editions","WPAJ","titles.json"));
        var entries=(System.Collections.IEnumerable)doc["entries"];
        foreach(object item in entries) {
            var row=(Dictionary<string,object>)item;
            if((string)row["sequence_key"]!=key || !((string)row["title_status"]).StartsWith("user_",StringComparison.Ordinal)) continue;
            return new NativeTitle { Kana=(string)row["kana"],Kanji=(string)row["kanji"],Evidence=(string)row["evidence"] };
        }
        return null;
    }
    static void Require(bool value,string message) { if(!value) throw new InvalidDataException(message); }
    static string Hash(string path) {
        using(SHA256 sha=SHA256.Create()) using(FileStream f=File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(f)).Replace("-","").ToLowerInvariant();
    }
    static Dictionary<string,object> ObjectFile(string path) {
        return Json.Deserialize<Dictionary<string,object>>(File.ReadAllText(path,Encoding.UTF8));
    }
    static IEnumerable<string[]> Rows(string path) {
        using(StreamReader f=new StreamReader(path,Encoding.UTF8,true)) {
            string line=f.ReadLine(); Require(line!=null,"Empty diagnostic log.");
            while((line=f.ReadLine())!=null) { string[] r=line.Split(','); if(r.Length>1) yield return r; }
        }
    }
    static long Num(string s) { return Int64.Parse(s,NumberStyles.Integer,Inv); }
    sealed class Wave : IDisposable {
        readonly FileStream f;
        public readonly long Offset,Frames;
        public Wave(string path) {
            f=File.OpenRead(path);
            try {
                using(BinaryReader r=new BinaryReader(f,Encoding.ASCII,true)) {
                    Func<string> four=delegate { return Encoding.ASCII.GetString(r.ReadBytes(4)); };
                    Require(four()=="RIFF","Expected RIFF."); uint size=r.ReadUInt32();
                    Require(four()=="WAVE" && (long)size+8<=f.Length,"Invalid WAV.");
                    long limit=(long)size+8,offset=-1,bytes=0; bool fmt=false;
                    while(f.Position+8<=limit) {
                        string id=four(); uint n=r.ReadUInt32(); long pos=f.Position,next=pos+n+(n&1);
                        Require(next<=limit,"Invalid WAV chunk.");
                        if(id=="fmt ") {
                            Require(n>=16 && r.ReadUInt16()==1 && r.ReadUInt16()==2 &&
                                r.ReadUInt32()==32000 && r.ReadUInt32()==128000 &&
                                r.ReadUInt16()==4 && r.ReadUInt16()==16,"Expected 32 kHz stereo PCM16.");
                            fmt=true;
                        } else if(id=="data") { Require(offset<0,"Multiple data chunks."); offset=pos; bytes=n; }
                        f.Position=next;
                    }
                    Require(fmt && offset>=0 && bytes>0 && bytes%4==0,"Invalid PCM data.");
                    Offset=offset; Frames=bytes/4;
                }
            } catch { f.Dispose(); throw; }
        }
        public byte[] Read(long at,int count) {
            Require(at>=0 && count>=0 && at+count<=Frames,"Window outside PCM.");
            byte[] b=new byte[checked(count*4)]; f.Position=Offset+at*4;
            int n=0; while(n<b.Length) { int k=f.Read(b,n,b.Length-n); Require(k>0,"Truncated PCM."); n+=k; }
            return b;
        }
        public bool Silent() {
            f.Position=Offset; long left=Frames*4; byte[] b=new byte[65536];
            while(left>0) {
                int n=f.Read(b,0,(int)Math.Min(left,b.Length)); Require(n>0,"Truncated control.");
                for(int i=0;i<n;i++) if(b[i]!=0) return false;
                left-=n;
            }
            return true;
        }
        public long FirstNonzeroFrame() {
            f.Position=Offset; long position=0; byte[] b=new byte[65536];
            while(position<Frames) {
                int bytes=checked((int)Math.Min((Frames-position)*4,b.Length)), n=0;
                while(n<bytes) { int k=f.Read(b,n,bytes-n); Require(k>0,"Truncated PCM."); n+=k; }
                for(int i=0;i<bytes;i+=4) if(b[i]!=0 || b[i+1]!=0 || b[i+2]!=0 || b[i+3]!=0)
                    return position+i/4;
                position+=bytes/4;
            }
            return -1;
        }
        public long LastNonzeroFrame() {
            byte[] b=new byte[65536]; long end=Frames;
            while(end>0) {
                int count=(int)Math.Min(end,b.Length/4); long start=end-count;
                f.Position=Offset+start*4; int bytes=count*4,n=0;
                while(n<bytes) { int k=f.Read(b,n,bytes-n); Require(k>0,"Truncated PCM."); n+=k; }
                for(int i=bytes-4;i>=0;i-=4) if(b[i]!=0 || b[i+1]!=0 || b[i+2]!=0 || b[i+3]!=0)
                    return start+i/4;
                end=start;
            }
            return -1;
        }
        public void Dispose() { f.Dispose(); }
    }
    static int CheckRun(string dir,int selector,string key,int expectedBytes,bool mute) {
        var report=ObjectFile(Path.Combine(dir,"report.json"));
        Require(report.ContainsKey("Schema") && (string)report["Schema"]=="adventure-native-capture-v2" &&
            (bool)report["Passed"] && (bool)report["InputUnchanged"] &&
            Convert.ToInt32(report["Selector"],Inv)==selector && (bool)report["MuteControl"]==mute &&
            (string)report["SequenceKey"]==key,"Capture report does not match the requested run.");
        var resident=Rows(Path.Combine(dir,"owned.wav.resident.csv")).Where(r=>r[2]=="found").ToList();
        Require(resident.Count==1 && resident[0][5]==key && Num(resident[0][4])==expectedBytes,
            "Resident sequence identity differs.");
        var discovery=Rows(Path.Combine(dir,"discovery.csv")).ToList();
        Require(discovery.Count(r=>r[0]=="sequence")==1 && discovery.Count(r=>r[0]=="scan_complete")==1,
            "Incomplete resident scan.");
        int tracks=discovery.Count(r=>r[0]=="track");
        Require(tracks>0 && tracks<=32,"Invalid track count.");
        return tracks;
    }
    static string EngineHash(string positive,string control,bool terminalOnly) {
        var p=ObjectFile(Path.Combine(positive,"report.json"));
        var c=ObjectFile(Path.Combine(control,"report.json"));
        string legacy=File.ReadAllText(Path.Combine(Root,"resources","native-review","native-engine.sha256")).Trim();
        string terminal=File.ReadAllText(Path.Combine(Root,"resources","native-review","native-terminal-engine.sha256")).Trim();
        string ph=p.ContainsKey("EngineSha256")?(string)p["EngineSha256"]:legacy;
        string ch=c.ContainsKey("EngineSha256")?(string)c["EngineSha256"]:legacy;
        Require(String.Equals(ph,ch,StringComparison.OrdinalIgnoreCase),"Capture engines differ.");
        string deferred=File.ReadAllText(Path.Combine(Root,"resources","native-review","native-deferred-engine.sha256")).Trim();
        bool isDeferred=String.Equals(ph,deferred,StringComparison.OrdinalIgnoreCase);
        bool isTerminal=String.Equals(ph,terminal,StringComparison.OrdinalIgnoreCase);
        Require(!isDeferred || (p.ContainsKey("Selector") && Convert.ToInt32(p["Selector"],Inv)==15),
            "Deferred engine evidence is restricted to selector 15.");
        Require(isTerminal || isDeferred || (!terminalOnly && String.Equals(ph,legacy,StringComparison.OrdinalIgnoreCase)),"Unrecognized capture engine.");
        string engine=Path.Combine(Root,"runtime",isDeferred?"AdventureDeferredHeadless.exe":isTerminal?"AdventureTerminalHeadless.exe":"AdventureNativeHeadless.exe");
        string actual=Hash(engine);
        Require(String.Equals(actual,ph,StringComparison.OrdinalIgnoreCase),"Native engine hash differs.");
        return actual;
    }
    sealed class Voice { public long Tick,Frame,Mix,NoteFrame; public string Cursor,Id; }
    sealed class TraceBlock {
        public uint? Output;
        public readonly List<string> Voices=new List<string>();
    }
    static uint Fnv(byte[] bytes) {
        uint h=2166136261;
        unchecked { foreach(byte b in bytes) h=(h^b)*16777619; }
        return h;
    }
    static Dictionary<long,TraceBlock> ReadTrace(string dir,bool control) {
        var blocks=new Dictionary<long,TraceBlock>();
        foreach(string[] r in Rows(Path.Combine(dir,"boundary-state.csv"))) {
            Require(r.Length==15,"Invalid native boundary trace row.");
            if(r[0]!="output" && r[0]!="contrib") continue;
            long frame=Num(r[1]);
            if(!blocks.ContainsKey(frame)) blocks.Add(frame,new TraceBlock());
            TraceBlock block=blocks[frame];
            if(r[0]=="output") {
                Require(!block.Output.HasValue,"Duplicate native output block.");
                block.Output=UInt32.Parse(r[14],Inv);
            } else {
                long count=Num(r[8]);
                Require(count>=0 && count<=96,"Invalid native contribution length.");
                if(control) Require(count==0 && r[7]=="0","Muted control contains a voice contribution.");
                if(count>0) {
                    Require(r[7]=="1","Unowned voice contributed to the main bus.");
                    block.Voices.Add(String.Join("/",new[]{r[3],r[4],r[8],r[9],r[14]}));
                }
            }
        }
        Require(blocks.Values.Any(b=>b.Output.HasValue),"No native output trace.");
        foreach(var block in blocks.Values) block.Voices.Sort(StringComparer.Ordinal);
        return blocks;
    }
    sealed class LocalMetrics {
        public double Correlation,Rms; public int Peak,Jump;
    }
    static bool SameNativeSplice(Wave wave,Dictionary<long,TraceBlock> trace,long b,long c,
                                 bool allowResidual=false,LocalMetrics metrics=null) {
        if(b<3200 || c+3200>wave.Frames) return false;
        byte[] wb=wave.Read(b-3200,6400),wc=wave.Read(c-3200,6400);
        if(!wb.Any(x=>x!=0)) return false;
        bool identical=wb.SequenceEqual(wc);
        if(!identical && !allowResidual) return false;
        if(allowResidual && identical) return false;
        if(!identical) {
            Func<byte[],int,int> sample=(buf,i)=>(short)(buf[i]|buf[i+1]<<8);
            double aa=0,bb=0,ab=0,dd=0; int peak=0,jump=0;
            for(int i=0;i<wb.Length;i+=2) {
                int x=sample(wb,i),y=sample(wc,i),d=x-y;
                aa+=(double)x*x; bb+=(double)y*y; ab+=(double)x*y; dd+=(double)d*d;
                peak=Math.Max(peak,Math.Abs(d));
            }
            if(aa==0 || bb==0) return false;
            double corr=ab/Math.Sqrt(aa*bb),rms=Math.Sqrt(dd/(wb.Length/2));
            if(corr<0.995 || rms/Math.Sqrt(bb/(wc.Length/2))>0.10 || peak>2048) return false;
            for(int ch=0;ch<2;ch++) {
                int off=ch*2,local=0;
                for(int i=3040;i<3360;i++) local=Math.Max(local,
                    Math.Abs(sample(wc,i*4+off)-sample(wc,(i-1)*4+off)));
                int step=Math.Abs(sample(wc,3199*4+off)-sample(wb,3200*4+off));
                if(step>Math.Max(1,local)+1) return false;
                jump=Math.Max(jump,step);
            }
            if(metrics!=null) { metrics.Correlation=corr; metrics.Rms=rms; metrics.Peak=peak; metrics.Jump=jump; }
        } else if(metrics!=null) metrics.Correlation=1;
        for(int i=0;i<4;i++) {
            long x=b+96*i,y=c+96*i;
            TraceBlock a,d;
            if(!trace.TryGetValue(x,out a) || !trace.TryGetValue(y,out d) ||
               !a.Output.HasValue || !d.Output.HasValue || a.Voices.Count==0 ||
               !a.Voices.SequenceEqual(d.Voices) ||
               Fnv(wave.Read(x,96))!=a.Output.Value || Fnv(wave.Read(y,96))!=d.Output.Value ||
               (!allowResidual && a.Output.Value!=d.Output.Value)) return false;
        }
        return true;
    }
    static NativeLoopProof Evaluate(int selector,string positive,string control,int maxStride=2,bool allowResidual=false,bool allowBlockDrift=false) {
        positive=Path.GetFullPath(positive); control=Path.GetFullPath(control);
        Require(!String.Equals(positive,control,StringComparison.OrdinalIgnoreCase),"Separate control required.");
        var ids=Json.Deserialize<Dictionary<string,Dictionary<string,object>>>(
            File.ReadAllText(Path.Combine(Root,"resources","native-review","sequence-identities.json"),Encoding.UTF8));
        Dictionary<string,object> id;
        Require(ids.TryGetValue(selector.ToString(Inv),out id),"Unknown selector.");
        string key=(string)id["key"]; int bytes=Convert.ToInt32(id["bytes"],Inv);
        int tracks=CheckRun(positive,selector,key,bytes,false);
        Require(CheckRun(control,selector,key,bytes,true)==tracks,"Control track count differs.");
        var alloc=new HashSet<string>(); var mixed=new Dictionary<string,long>();
        foreach(string[] r in Rows(Path.Combine(positive,"owned.wav.notes.csv"))) {
            if(r[0]=="alloc") Require(alloc.Add(r[1]),"Duplicate allocation.");
            if(r[0]=="mix") { Require(!mixed.ContainsKey(r[1]),"Duplicate mix."); mixed.Add(r[1],Num(r[9])); }
        }
        // An allocation may be silent or stolen before its first nonzero mix.
        // Native `mix` rows are emitted only on a measured nonzero contribution.
        Require(mixed.Count>0 && alloc.IsSupersetOf(mixed.Keys),"A measured mix has no selected allocation.");
        var controlNotes=Rows(Path.Combine(control,"owned.wav.notes.csv")).ToList();
        Require(controlNotes.Any(r=>r[0]=="alloc") && !controlNotes.Any(r=>r[0]=="mix"),"Invalid muted control.");
        long controlFrames;
        using(Wave w=new Wave(Path.Combine(control,"owned.wav"))) {
            Require(w.Silent(),"Muted control contains audio."); controlFrames=w.Frames;
        }
        var ends=new Dictionary<string,long>();
        foreach(string[] r in Rows(Path.Combine(positive,"owned.wav.clock.csv"))) if(r[0]=="loop_end")
            ends.Add(r[3]+":"+r[2],Num(r[1]));
        var returns=new SortedDictionary<long,Dictionary<int,long>>();
        foreach(string[] r in Rows(Path.Combine(positive,"owned.wav.events.csv"))) if(r[0]=="sequence_return") {
            long tick=Num(r[1]),frame=Num(r[2]),end; int track=(int)Num(r[4]);
            Require(ends.TryGetValue(r[4]+":"+r[2],out end) && tick>=end && tick-end<10000,
                "Return does not match a nearby loop-end opcode.");
            if(!returns.ContainsKey(frame)) returns.Add(frame,new Dictionary<int,long>());
            returns[frame].Add(track,tick);
        }
        long[] common=returns.Where(x=>x.Value.Count==tracks && Enumerable.Range(0,tracks).All(t=>x.Value.ContainsKey(t)))
                             .Select(x=>x.Key).ToArray();
        Require(common.Length>=3,"Three complete native returns are required.");
        var trace=ReadTrace(positive,false);
        ReadTrace(control,true);
        var voices=new Dictionary<int,List<Voice>>();
        var byId=new Dictionary<string,Voice>();
        for(int t=0;t<tracks;t++) voices[t]=new List<Voice>();
        foreach(string[] r in Rows(Path.Combine(positive,"owned.wav.apply.csv"))) if(r[9]=="1" && mixed.ContainsKey(r[0])) {
            long applied=Num(r[7])+Num(r[8]), mix=mixed[r[0]];
            if(applied>mix || mix>=Num(r[7])+96) continue;
            Voice prev;
            if(byId.TryGetValue(r[0],out prev) && prev.Frame>=applied) continue;
            byId[r[0]]=new Voice { Tick=Num(r[3]),NoteFrame=Num(r[4]),Frame=applied,
                Cursor=r[2],Id=r[0],Mix=mix };
        }
        foreach(string[] r in Rows(Path.Combine(positive,"owned.wav.apply.csv"))) {
            Voice v;
            if(byId.TryGetValue(r[0],out v)) {
                voices[(int)Num(r[1])].Add(v); byId.Remove(r[0]);
            }
        }
        Require(byId.Count==0 && voices.Values.Sum(v=>v.Count)==mixed.Count,"Missing applied native voices.");
        foreach(var list in voices.Values) list.Sort((a,b)=>a.Tick.CompareTo(b.Tick));
        // A repeated native event and a sample-identical, non-silent seam are both required.
        // Some songs alternate AX block schedules, so a two-cycle export loop is permitted.
        long chosenA=-1,chosenB=-1,chosenC=-1,sourceStart=-1; int chosenStride=0,linked=0;
        int periodRejected=0,spliceRejected=0,trackRejected=0; long chosenDrift=0;
        var metrics=new LocalMetrics();
        using(Wave wave=new Wave(Path.Combine(positive,"owned.wav"))) {
            sourceStart=voices.Values.SelectMany(v=>v).Min(v=>v.NoteFrame);
            long firstPcm=wave.FirstNonzeroFrame();
            Require(sourceStart>=0 && firstPcm>=sourceStart && firstPcm-sourceStart<96,
                "Capture pre-roll does not match the first native voice onset.");
            for(int i=0;i<common.Length && chosenA<0;i++) for(int stride=1;stride<=maxStride && chosenA<0;stride++) {
                if(i+2*stride>=common.Length) continue;
                long a=common[i],b=common[i+stride],c=common[i+2*stride];
                long drift=(c-b)-(b-a);
                if((allowBlockDrift?Math.Abs(drift)>96:drift!=0) || a<3200 || c+3200>wave.Frames) { periodRejected++; continue; }
                // The earlier return establishes the period. A later pair must
                // match in actual PCM and in each audible native voice.
                if(!SameNativeSplice(wave,trace,b,c,allowResidual,metrics)) { spliceRejected++; continue; }
                bool valid=true; int count=0;
                for(int t=0;t<tracks;t++) {
                    if(voices[t].Count==0) continue; // control-only track
                    long[] ticks={returns[a][t],returns[b][t],returns[c][t]};
                    // The witness can end before a late note. Compare the two complete
                    // intervals, and use the witness note only when it was captured.
                    Voice[] first={voices[t].FirstOrDefault(v=>v.Tick>=ticks[0] && v.Tick<ticks[1]),
                                   voices[t].FirstOrDefault(v=>v.Tick>=ticks[1] && v.Tick<ticks[2]),
                                   voices[t].FirstOrDefault(v=>v.Tick>=ticks[2])};
                    if(first[0]==null && first[1]==null) continue;
                    if(first[0]==null || first[1]==null || first.Where(v=>v!=null).Select(v=>v.Cursor).Distinct().Count()!=1)
                        { valid=false; break; }
                    long[] frames={a,b,c};
                    long[] offsets=first.Select((v,j)=>v==null?(long?)null:v.Frame-frames[j])
                                        .Where(v=>v.HasValue).Select(v=>v.Value).ToArray();
                    if(offsets.Min()<0 || offsets.Max()-offsets.Min()>96) { valid=false; break; }
                    var left=voices[t].Where(v=>v.NoteFrame>=a && v.NoteFrame<b).OrderBy(v=>v.Tick).ToArray();
                    var right=voices[t].Where(v=>v.NoteFrame>=b && v.NoteFrame<c).OrderBy(v=>v.Tick).ToArray();
                    if(left.Length!=right.Length || left.Where((v,j)=>v.Cursor!=right[j].Cursor ||
                        Math.Abs((v.Frame-a)-(right[j].Frame-b))>96).Any()) { valid=false; break; }
                    count++;
                }
                if(!valid || count==0) { trackRejected++; continue; }
                chosenA=b; chosenB=c; chosenC=a; chosenStride=stride; linked=count; chosenDrift=drift;
            }
        }
        Require(chosenA>=0,"No three native returns with matching note streams and a voice-matched 200 ms splice. " +
            "Rejected period/window="+periodRejected+", PCM/voice splice="+spliceRejected+", track events="+trackRejected+".");
        Require(controlFrames>=sourceStart+3200,"Muted control ends before the selected onset.");
        var hashes=new Dictionary<string,string>();
        foreach(string f in PositiveFiles) hashes["positive/"+f]=Hash(Path.Combine(positive,f));
        foreach(string f in ControlFiles) hashes["control/"+f]=Hash(Path.Combine(control,f));
        hashes["engine"]=EngineHash(positive,control,false);
        return new NativeLoopProof { Schema=Schema,Passed=true,Selector=selector,SequenceKey=key,
            PositiveDirectory=positive,ControlDirectory=control,SampleRate=32000,StartFrame=chosenA,
            EndFrame=chosenB,SourceStartFrame=sourceStart,WitnessFrame=chosenC,SequenceCyclesPerExportLoop=chosenStride,Tracks=tracks,
            LinkedTracks=linked,CanonicalIntroVerified=false,BoundaryKind="late_native_return_splice",Hashes=hashes,
            NativeWitnessDriftFrames=chosenDrift,
            LocalWaveCorrelation=metrics.Correlation,LocalResidualRms=metrics.Rms,
            LocalResidualPeak=metrics.Peak,LocalSpliceJump=metrics.Jump,
            Scope="Forced selector; three native returns establish the period. The later pair has identical 200 ms PCM and four blocks of matching per-voice contributions. WitnessFrame is the earlier return. Canonical intro, scene use and full-cycle bit identity are not established." };
    }
    public static int Create(int selector,string positive,string control,string output) {
        NativeLoopProof proof;
        try { proof=Evaluate(selector,positive,control); }
        catch(Exception e) { proof=new NativeLoopProof { Schema=Schema,Passed=false,Selector=selector,
            Reason=e.GetType().Name+": "+e.Message+" | "+e.StackTrace }; }
        using(FileStream f=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.Read))
        using(StreamWriter w=new StreamWriter(f,new UTF8Encoding(false))) w.Write(Json.Serialize(proof));
        return proof.Passed?0:4;
    }
    public static object Check(string wave,string proofPath,string edition,long? start,long? end) {
        NativeLoopProof p=Json.Deserialize<NativeLoopProof>(File.ReadAllText(proofPath,Encoding.UTF8));
        Require(p!=null && (p.Schema==Schema || p.Schema==Anchor.Schema || p.Schema==Anchor.MarkerSchema || p.Schema==Anchor.ExactSchema || p.Schema==Anchor.AlignedSchema || p.Schema==Anchor.GridSchema || p.Schema==Anchor.OnsetSchema || p.Schema==Anchor.LocalSchema) && p.Passed && edition=="WPAJ","Invalid native loop proof.");
        Require(String.Equals(Path.GetFullPath(wave),Path.GetFullPath(Path.Combine(p.PositiveDirectory,"owned.wav")),StringComparison.OrdinalIgnoreCase),
            "Review belongs to a different WAV.");
        Require((!start.HasValue || start==p.StartFrame) && (!end.HasValue || end==p.EndFrame),"Loop markers differ.");
        NativeLoopProof fresh=p.Schema==Anchor.LocalSchema?Anchor.EvaluateLocal(p.Selector,p.PositiveDirectory,p.ControlDirectory):
            p.Schema==Anchor.OnsetSchema?Anchor.RecheckOnset(p):
            p.Schema==Anchor.GridSchema?Anchor.RecheckGrid(p):
            p.Schema==Anchor.AlignedSchema?Anchor.EvaluateAligned(p.Selector,p.PositiveDirectory,p.ControlDirectory):
            p.Schema==Anchor.ExactSchema?Anchor.RecheckExact(p):
            p.Schema==Anchor.MarkerSchema?Anchor.RecheckMarker(p):
            p.Schema==Anchor.Schema?Anchor.Evaluate(p.Selector,p.PositiveDirectory,p.ControlDirectory):
            Evaluate(p.Selector,p.PositiveDirectory,p.ControlDirectory);
        Require(fresh.Schema==p.Schema && fresh.SequenceKey==p.SequenceKey && fresh.BoundaryKind==p.BoundaryKind &&
            fresh.CanonicalIntroVerified==p.CanonicalIntroVerified && fresh.FullIsolationVerified==p.FullIsolationVerified &&
            (p.FirstNativeMarkerFrame==0 || (fresh.FirstNativeMarkerFrame==p.FirstNativeMarkerFrame &&
             fresh.FirstRenderedAnchorFrame==p.FirstRenderedAnchorFrame)) &&
            (p.NativeObservedBoundaries==null || (fresh.NativeObservedBoundaries!=null &&
             fresh.NativeObservedBoundaries.SequenceEqual(p.NativeObservedBoundaries) &&
             fresh.NativePrefixCycles==p.NativePrefixCycles)) &&
            fresh.NativeAnchorPass==p.NativeAnchorPass && fresh.NativeAnchorStride==
                (p.Schema==Anchor.Schema && p.NativeAnchorStride==0?1:p.NativeAnchorStride) &&
            fresh.NativeWitnessDriftFrames==p.NativeWitnessDriftFrames && fresh.StartFrame==p.StartFrame &&
            fresh.EndFrame==p.EndFrame && fresh.SourceStartFrame==p.SourceStartFrame && fresh.WitnessFrame==p.WitnessFrame &&
            fresh.Hashes.Count==p.Hashes.Count && fresh.Hashes.All(k=>p.Hashes.ContainsKey(k.Key) && p.Hashes[k.Key]==k.Value),
            "Native evidence changed since review.");
        return fresh;
    }
    // The native marker is a guest instruction. Anchor the splice to the actual
    // AX application sample of the same immediate target note on three visits.
    public static class Anchor {
        public const string Schema="adventure-native-anchor-v1";
        public const string MarkerSchema="adventure-native-marker-v1";
        public const string ExactSchema="adventure-native-repeat-v1";
        public const string AlignedSchema="adventure-native-aligned-v1";
        sealed class Note { public long Tick,Frame; public string Cursor; }
        internal static NativeLoopProof Evaluate(int selector,string positive,string control) {
            // Prefer the initial marker. Later passes can provide a stable splice
            // when the first AX schedule differs. Keep that distinction in the proof.
            int minReturns=Rows(Path.Combine(positive,"boundary-state.csv"))
                .Where(r=>r[0]=="return").GroupBy(r=>Num(r[3])).Select(g=>g.Count()).DefaultIfEmpty(0).Min();
            var failures=new List<string>();
            for(int stride=1;stride<=2;stride++)
                for(int pass=-1;pass+2*stride<Math.Min(minReturns,9);pass++) {
                    try { return EvaluatePass(selector,positive,control,pass,stride); }
                    catch(InvalidDataException e) { failures.Add("pass="+(pass+1)+",stride="+stride+": "+e.Message); }
                }
            throw new InvalidDataException("No sample-anchored pass: "+
                (failures.Count==0?"insufficient native returns":String.Join("; ",failures.ToArray())));
        }
        internal static NativeLoopProof EvaluateMarker(int selector,string positive,string control) {
            int minReturns=Rows(Path.Combine(positive,"boundary-state.csv"))
                .Where(r=>r[0]=="return").GroupBy(r=>Num(r[3])).Select(g=>g.Count()).DefaultIfEmpty(0).Min();
            var failures=new List<string>();
            for(int stride=1;stride<=2;stride++)
                for(int pass=-1;pass+2*stride<Math.Min(minReturns,9);pass++) {
                    try { return EvaluatePass(selector,positive,control,pass,stride,true); }
                    catch(InvalidDataException e) { failures.Add("pass="+(pass+1)+",stride="+stride+": "+e.Message); }
                }
            throw new InvalidDataException("No native marker splice: "+
                (failures.Count==0?"insufficient native returns":String.Join("; ",failures.ToArray())));
        }
        internal static NativeLoopProof RecheckMarker(NativeLoopProof p) {
            Require(p.NativeAnchorPass>=0 && p.NativeAnchorPass<=8 && p.NativeAnchorStride>=1 && p.NativeAnchorStride<=2,
                "Invalid native marker pass.");
            return EvaluatePass(p.Selector,p.PositiveDirectory,p.ControlDirectory,p.NativeAnchorPass-1,p.NativeAnchorStride,true);
        }
        static bool EqualRange(Wave w,long a,long b,long length) {
            if(a<0 || b<0 || length<=0 || a+length>w.Frames || b+length>w.Frames) return false;
            for(long i=0;i<length;i+=65536) {
                int n=(int)Math.Min(65536,length-i);
                byte[] x=w.Read(a+i,n),y=w.Read(b+i,n);
                if(!x.SequenceEqual(y)) return false;
            }
            return true;
        }
        // Preserve the observed output positions. AX can advance a return by one
        // block between visits, so multiplying a later period is not a valid
        // way to count the cycles already present in the captured prefix.
        static void SetObservedBoundaries(NativeLoopProof p) {
            if(p.SequenceCyclesPerExportLoop!=1 || p.Tracks<=0) return;
            var groups=new SortedDictionary<long,HashSet<int>>();
            var marks=new HashSet<long>();
            long last=p.EndFrame-p.SpliceOffsetFrames;
            foreach(string[] r in Rows(Path.Combine(p.PositiveDirectory,"boundary-state.csv"))) {
                if(r[0]!="mark" && r[0]!="return") continue;
                long frame=Num(r[1]); if(frame>last) continue;
                int track=(int)Num(r[3]);
                if(track<0 || track>=p.Tracks) return;
                if(r[0]=="mark") marks.Add(frame);
                if(!groups.ContainsKey(frame)) groups[frame]=new HashSet<int>();
                if(!groups[frame].Add(track)) return;
            }
            if(marks.Count!=1 || groups.Count<2 ||
               groups.Any(g=>g.Value.Count!=p.Tracks) ||
               groups.Keys.First()!=marks.First() || groups.Keys.Last()!=last) return;
            long[] boundaries=groups.Keys.Select(f=>checked(f+p.SpliceOffsetFrames)).ToArray();
            int prefix=Array.IndexOf(boundaries,p.StartFrame);
            if(prefix<0 || prefix!=boundaries.Length-2 || boundaries[0]<p.SourceStartFrame) return;
            p.NativeObservedBoundaries=boundaries;
            p.NativePrefixCycles=prefix;
        }
        static NativeLoopProof ExactPass(int selector,string positive,string control,int pass,int stride) {
            NativeLoopProof p=EvaluatePass(selector,positive,control,pass,stride,true);
            long length=p.EndFrame-p.StartFrame;
            Require(p.WitnessFrame-p.EndFrame==length,"Native repeat lengths differ.");
            using(Wave w=new Wave(Path.Combine(positive,"owned.wav")))
                Require(EqualRange(w,p.StartFrame,p.EndFrame,length),"The complete observed PCM cycles differ.");
            p.Schema=ExactSchema;
            p.BoundaryKind="native_marker_exact_pcm_repeat";
            long[] firstMarks=Rows(Path.Combine(positive,"boundary-state.csv"))
                .Where(r=>r[0]=="mark").Select(r=>Num(r[1])).Distinct().ToArray();
            Require(firstMarks.Length==1,"Initial native markers differ.");
            p.FirstNativeMarkerFrame=firstMarks[0];
            long prefix=p.StartFrame-(p.FirstNativeMarkerFrame+p.SpliceOffsetFrames);
            long period=p.EndFrame-p.StartFrame;
            if(prefix>=0 && prefix%period==0 && prefix/period<=Int32.MaxValue)
                p.NativePrefixCycles=(int)(prefix/period);
            SetObservedBoundaries(p);
            p.Scope="Complete adjacent recorded PCM intervals are sample-identical and anchored to native track returns. " +
                "The chosen interval starts at native pass "+p.NativeAnchorPass+" with offset "+p.SpliceOffsetFrames+
                ". Native prefix cycles included before the chosen interval="+p.NativePrefixCycles+
                ". This proves the observed repeat, not the canonical acoustic intro or in-game scene.";
            return p;
        }
        internal static NativeLoopProof RecheckExact(NativeLoopProof p) {
            Require(p.NativeAnchorPass>=0 && p.NativeAnchorPass<=6 && p.NativeAnchorStride>=1 && p.NativeAnchorStride<=2,
                "Invalid exact native pass.");
            return ExactPass(p.Selector,p.PositiveDirectory,p.ControlDirectory,p.NativeAnchorPass-1,p.NativeAnchorStride);
        }
        internal static NativeLoopProof EvaluateExact(int selector,string positive,string control) {
            var marks=new Dictionary<int,long>();
            var returns=new Dictionary<int,List<long>>();
            foreach(string[] r in Rows(Path.Combine(positive,"boundary-state.csv"))) {
                if(r[0]=="mark") marks[(int)Num(r[3])]=Num(r[1]);
                if(r[0]=="return") {
                    int t=(int)Num(r[3]); if(!returns.ContainsKey(t)) returns[t]=new List<long>();
                    returns[t].Add(Num(r[1]));
                }
            }
            Require(marks.Count>0 && marks.Keys.All(t=>returns.ContainsKey(t)),"No complete native returns.");
            int count=marks.Keys.Min(t=>returns[t].Count);
            using(Wave w=new Wave(Path.Combine(positive,"owned.wav"))) {
                for(int stride=1;stride<=2;stride++) for(int pass=-1;pass<=5 && pass+2*stride<count;pass++) {
                    Func<int,int,long> frameAt=(t,n)=>n<0?marks[t]:returns[t][n];
                    int first=marks.Keys.First();
                    long a=frameAt(first,pass),b=frameAt(first,pass+stride),c=frameAt(first,pass+2*stride);
                    if(b-a!=c-b || b-a<=96 || c+96>w.Frames) continue;
                    if(!marks.Keys.All(t=>frameAt(t,pass)==a && frameAt(t,pass+stride)==b &&
                        frameAt(t,pass+2*stride)==c)) continue;
                    // Reject nonmatching interiors before the more expensive full review.
                    if(!EqualRange(w,a+96,b+96,b-a-96)) continue;
                    try { return ExactPass(selector,positive,control,pass,stride); }
                    catch(InvalidDataException) {}
                }
            }
            throw new InvalidDataException("No complete sample-identical native repeat was established.");
        }
        public static int CreateExact(int selector,string positive,string control,string output) {
            NativeLoopProof p;
            try { p=EvaluateExact(selector,positive,control); }
            catch(Exception e) { p=new NativeLoopProof { Schema=ExactSchema,Passed=false,Selector=selector,Reason=e.GetType().Name+": "+e.Message }; }
            using(FileStream f=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.Read))
            using(StreamWriter w=new StreamWriter(f,new UTF8Encoding(false))) w.Write(Json.Serialize(p));
            return p.Passed?0:4;
        }
        internal static NativeLoopProof EvaluateAligned(int selector,string positive,string control) {
            NativeLoopProof p=EvaluatePass(selector,positive,control,-1,1,false,true);
            p.Schema=AlignedSchema; p.BoundaryKind="native_sample_target_note_aligned";
            p.Scope="All native target notes and their observed repeat applications align to exact output samples. " +
                "Recorded source positions and ADPCM history agree across three visits. The native target is a " +
                "sample-aligned boundary. Whole-cycle PCM identity and global effect state are not asserted.";
            return p;
        }
        internal const string GridSchema="adventure-native-event-grid-v1";
        internal const string OnsetSchema="adventure-native-rendered-onset-v1";
        internal const string LocalSchema="adventure-native-local-seam-v1";
        internal const string VoiceLocalSchema="adventure-native-voice-local-seam-v1";
        internal static NativeLoopProof EvaluateLocal(int selector,string positive,string control,bool residual=false) {
            NativeLoopProof p;
            try { p=NativeBoundaryReview.Evaluate(selector,positive,control,1,residual); }
            catch(InvalidDataException) {
                // AX advances in 96-frame blocks. Preserve the selected observed interval
                // without stretching it when the witness differs by at most one block.
                p=NativeBoundaryReview.Evaluate(selector,positive,control,1,residual,true);
            }
            Require(p.SequenceCyclesPerExportLoop==1,"The observed seam spans multiple game cycles.");
            long[] wanted={p.WitnessFrame,p.StartFrame,p.EndFrame};
            var native=new Dictionary<long,Dictionary<int,long>>();
            long[] initial=Rows(Path.Combine(positive,"boundary-state.csv"))
                .Where(r=>r[0]=="mark").Select(r=>Num(r[1])).Distinct().ToArray();
            Require(initial.Length==1,"Initial native markers differ.");
            foreach(string[] r in Rows(Path.Combine(positive,"boundary-state.csv"))) {
                if(r[0]!="mark" && r[0]!="return") continue;
                long frame=Num(r[1]); if(!wanted.Contains(frame)) continue;
                if(!native.ContainsKey(frame)) native[frame]=new Dictionary<int,long>();
                int track=(int)Num(r[3]); Require(!native[frame].ContainsKey(track),"Duplicate native return.");
                native[frame][track]=Num(r[14]);
            }
            Require(wanted.All(f=>native.ContainsKey(f) && native[f].Count==p.Tracks &&
                Enumerable.Range(0,p.Tracks).All(t=>native[f].ContainsKey(t))),"Native return blocks do not cover all tracks.");
            var observed=new HashSet<string>();
            foreach(string[] r in Rows(Path.Combine(positive,"owned.wav.events.csv"))) {
                if(r[0]!="sequence_return") continue;
                long f=Num(r[2]); if(!wanted.Contains(f)) continue;
                int t=(int)Num(r[4]); long tick=Num(r[1]);
                Require(native[f].ContainsKey(t) && Math.Abs(native[f][t]-tick)<=10000,
                    "Native opcode and AX return clocks disagree.");
                Require(observed.Add(f+":"+t),"Duplicate AX return.");
            }
            Require(observed.Count==3*p.Tracks,"AX return evidence is incomplete.");
            p.Schema=residual?VoiceLocalSchema:LocalSchema;
            p.BoundaryKind=residual?"native_voice_aligned_return":"native_locally_identical_return";
            p.FirstNativeMarkerFrame=initial[0];
            p.NativeAnchorStride=1;
            long period=p.EndFrame-p.StartFrame,prefix=p.StartFrame-initial[0];
            if(prefix>=0 && prefix%period==0 && prefix/period<=Int32.MaxValue) p.NativePrefixCycles=(int)(prefix/period);
            SetObservedBoundaries(p);
            p.LocalExactWindowFrames=residual?0:6400; p.LocalAnalysisWindowFrames=6400;
            p.VoiceMatchedBlocks=4; p.NativeReturnTracksVerified=p.Tracks;
            p.MinimumLocalCorrelation=p.LocalWaveCorrelation;
            p.Scope=residual?"Experimental diagnostic only. Three native loop returns and all track cursors are linked to AX output. Four per-voice " +
                "AX blocks match exactly. The 200 ms output window has a bounded measured residual and the splice " +
                "step is within the local waveform step. Residual origin, full-cycle PCM and canonical intro remain unverified. Conversion rejects this schema.":
                "Three native loop returns and all track cursors are linked to AX output. The two selected " +
                "return blocks have identical 200 ms PCM around the boundary and four matching per-voice AX blocks. " +
                "This verifies an observed local seam. Full-cycle PCM, canonical acoustic intro and in-game scene remain unverified.";
            if(p.NativeWitnessDriftFrames!=0) p.Scope+=" The witness interval differs by "+p.NativeWitnessDriftFrames+
                " output frames. The selected interval is used without stretching.";
            return p;
        }
        public static int CreateLocal(int selector,string positive,string control,string output,bool residual=false) {
            NativeLoopProof p;
            try { p=EvaluateLocal(selector,positive,control,residual); }
            catch(Exception e) { p=new NativeLoopProof { Schema=residual?VoiceLocalSchema:LocalSchema,Passed=false,Selector=selector,Reason=e.GetType().Name+": "+e.Message }; }
            using(FileStream f=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.Read))
            using(StreamWriter w=new StreamWriter(f,new UTF8Encoding(false))) w.Write(Json.Serialize(p));
            return p.Passed?0:4;
        }
        static NativeLoopProof OnsetPass(int selector,string positive,string control,int pass,int stride) {
            NativeLoopProof p=EvaluatePass(selector,positive,control,pass,stride,false,false,false,true);
            long period=p.EndFrame-p.StartFrame, prefix=p.StartFrame-p.FirstRenderedAnchorFrame;
            if(p.FirstRenderedAnchorFrame>0 && prefix>=0 && prefix%period==0 && prefix/period<=Int32.MaxValue)
                p.NativePrefixCycles=(int)(prefix/period);
            p.Schema=OnsetSchema; p.BoundaryKind="native_rendered_target_onset_splice";
            p.Scope="An actual applied target-note sample is observed on three native returns. All active tracks " +
                "return to the same note cursors and both local joins pass continuity checks. The first audible " +
                "target note can follow a sequence rest. This is a candidate edit anchor, not a verified " +
                "canonical intro or complete PCM loop. Manual review is required.";
            return p;
        }
        internal static NativeLoopProof EvaluateOnset(int selector,string positive,string control) {
            int minReturns=Rows(Path.Combine(positive,"boundary-state.csv"))
                .Where(r=>r[0]=="return").GroupBy(r=>Num(r[3])).Select(g=>g.Count()).DefaultIfEmpty(0).Min();
            var failures=new Dictionary<string,int>();
            for(int stride=1;stride<=2;stride++) for(int pass=-1;pass+2*stride<Math.Min(minReturns,9);pass++) {
                try { return OnsetPass(selector,positive,control,pass,stride); }
                catch(InvalidDataException e) {
                    int n; failures.TryGetValue(e.Message,out n); failures[e.Message]=n+1;
                }
            }
            string detail=String.Join(" | ",failures.OrderByDescending(k=>k.Value).ThenBy(k=>k.Key)
                .Select(k=>k.Value+"x "+k.Key).ToArray());
            throw new InvalidDataException("No rendered target-note anchor with two continuous native joins was established. " +
                (detail.Length==0?"Insufficient native returns.":detail));
        }
        internal static NativeLoopProof RecheckOnset(NativeLoopProof p) {
            Require(p.NativeAnchorPass>=0 && p.NativeAnchorPass<=8 && p.NativeAnchorStride>=1 && p.NativeAnchorStride<=2,
                "Invalid rendered onset pass.");
            return OnsetPass(p.Selector,p.PositiveDirectory,p.ControlDirectory,p.NativeAnchorPass-1,p.NativeAnchorStride);
        }
        public static int CreateOnset(int selector,string positive,string control,string output) {
            NativeLoopProof p;
            try { p=EvaluateOnset(selector,positive,control); }
            catch(Exception e) { p=new NativeLoopProof { Schema=OnsetSchema,Passed=false,Selector=selector,Reason=e.GetType().Name+": "+e.Message }; }
            using(FileStream f=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.Read))
            using(StreamWriter w=new StreamWriter(f,new UTF8Encoding(false))) w.Write(Json.Serialize(p));
            return p.Passed?0:4;
        }
        static NativeLoopProof GridPass(int selector,string positive,string control,int pass,int stride) {
            NativeLoopProof p=EvaluatePass(selector,positive,control,pass,stride,true,false,true);
            long[] marks=Rows(Path.Combine(positive,"boundary-state.csv"))
                .Where(r=>r[0]=="mark").Select(r=>Num(r[1])).Distinct().ToArray();
            Require(marks.Length==1,"Initial native markers differ.");
            p.FirstNativeMarkerFrame=marks[0];
            long prefix=p.StartFrame-(marks[0]+p.SpliceOffsetFrames), period=p.EndFrame-p.StartFrame;
            if(prefix>=0 && prefix%period==0 && prefix/period<=Int32.MaxValue)
                p.NativePrefixCycles=(int)(prefix/period);
            p.Schema=GridSchema; p.BoundaryKind="native_event_grid_splice";
            p.Scope="Native return blocks and every observed applied note repeat on the same sample grid. " +
                "A nearby audible splice passes a local continuity test. This does not establish the canonical " +
                "acoustic intro, global effect state, or full PCM identity. Manual review is required.";
            return p;
        }
        internal static NativeLoopProof EvaluateGrid(int selector,string positive,string control) {
            int minReturns=Rows(Path.Combine(positive,"boundary-state.csv"))
                .Where(r=>r[0]=="return").GroupBy(r=>Num(r[3])).Select(g=>g.Count()).DefaultIfEmpty(0).Min();
            for(int stride=1;stride<=2;stride++) for(int pass=-1;pass+2*stride<Math.Min(minReturns,9);pass++) {
                try { return GridPass(selector,positive,control,pass,stride); }
                catch(InvalidDataException) {}
            }
            throw new InvalidDataException("No sample-grid native event recurrence with a continuous audible splice was established.");
        }
        internal static NativeLoopProof RecheckGrid(NativeLoopProof p) {
            Require(p.NativeAnchorPass>=0 && p.NativeAnchorPass<=8 && p.NativeAnchorStride>=1 && p.NativeAnchorStride<=2,
                "Invalid native event-grid pass.");
            return GridPass(p.Selector,p.PositiveDirectory,p.ControlDirectory,p.NativeAnchorPass-1,p.NativeAnchorStride);
        }
        public static int CreateGrid(int selector,string positive,string control,string output) {
            NativeLoopProof p;
            try { p=EvaluateGrid(selector,positive,control); }
            catch(Exception e) { p=new NativeLoopProof { Schema=GridSchema,Passed=false,Selector=selector,Reason=e.GetType().Name+": "+e.Message }; }
            using(FileStream f=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.Read))
            using(StreamWriter w=new StreamWriter(f,new UTF8Encoding(false))) w.Write(Json.Serialize(p));
            return p.Passed?0:4;
        }
        public static int CreateAligned(int selector,string positive,string control,string output) {
            NativeLoopProof p;
            try { p=EvaluateAligned(selector,positive,control); }
            catch(Exception e) { p=new NativeLoopProof { Schema=AlignedSchema,Passed=false,Selector=selector,Reason=e.GetType().Name+": "+e.Message }; }
            using(FileStream f=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.Read))
            using(StreamWriter w=new StreamWriter(f,new UTF8Encoding(false))) w.Write(Json.Serialize(p));
            return p.Passed?0:4;
        }
        static NativeLoopProof EvaluatePass(int selector,string positive,string control,int pass,int stride,bool marker=false,bool aligned=false,bool grid=false,bool onset=false) {
            positive=Path.GetFullPath(positive); control=Path.GetFullPath(control);
            Require(!String.Equals(positive,control,StringComparison.OrdinalIgnoreCase),"Separate control required.");
            var ids=Json.Deserialize<Dictionary<string,Dictionary<string,object>>>(File.ReadAllText(
                Path.Combine(Root,"resources","native-review","sequence-identities.json"),Encoding.UTF8));
            Dictionary<string,object> id; Require(ids.TryGetValue(selector.ToString(Inv),out id),"Unknown selector.");
            string key=(string)id["key"]; int size=Convert.ToInt32(id["bytes"],Inv);
            int count=CheckRun(positive,selector,key,size,false);
            Require(CheckRun(control,selector,key,size,true)==count,"Control track count differs.");
            string engine=EngineHash(positive,control,false);
            var marks=new Dictionary<int,long>(); var markFrames=new Dictionary<int,long>(); var returns=new Dictionary<int,List<long>>();
            var frames=new Dictionary<int,List<long>>();
            foreach(string[] r in Rows(Path.Combine(positive,"boundary-state.csv"))) {
                if(r[0]=="mark") { int t=(int)Num(r[3]); Require(!marks.ContainsKey(t),"Repeated native mark."); marks.Add(t,Num(r[14])); markFrames.Add(t,Num(r[1])); }
                if(r[0]=="return") {
                    int t=(int)Num(r[3]); if(!returns.ContainsKey(t)) { returns[t]=new List<long>(); frames[t]=new List<long>(); }
                    returns[t].Add(Num(r[14])); frames[t].Add(Num(r[1]));
                }
            }
            Require(marks.Count==count && returns.Count==count && Enumerable.Range(0,count).All(t=>
                marks.ContainsKey(t) && returns.ContainsKey(t) && returns[t].Count>=pass+2*stride+1),"Two complete native returns and one mark are required.");
            var mix=new Dictionary<string,long>(); var alloc=new HashSet<string>();
            foreach(string[] r in Rows(Path.Combine(positive,"owned.wav.notes.csv"))) {
                if(r[0]=="alloc") Require(alloc.Add(r[1]),"Duplicate allocation.");
                if(r[0]=="mix") { Require(!mix.ContainsKey(r[1]),"Duplicate mix."); mix.Add(r[1],Num(r[9])); }
            }
            Require(mix.Count>0 && alloc.IsSupersetOf(mix.Keys),"Unowned measured mix.");
            var selected=new Dictionary<string,Note>(); var trackById=new Dictionary<string,int>();
            foreach(string[] r in Rows(Path.Combine(positive,"owned.wav.apply.csv"))) if(mix.ContainsKey(r[0])) {
                long at=Num(r[7])+Num(r[8]);
                if(at>mix[r[0]] || at>=Num(r[7])+96) continue;
                if(selected.ContainsKey(r[0]) && selected[r[0]].Frame<=at) continue;
                selected[r[0]]=new Note { Tick=Num(r[3]),Frame=at,Cursor=r[2] }; trackById[r[0]]=(int)Num(r[1]);
            }
            Require(selected.Count==mix.Count,"Missing native applications.");
            var byTrack=Enumerable.Range(0,count).ToDictionary(t=>t,t=>new List<Note>());
            foreach(var n in selected) byTrack[trackById[n.Key]].Add(n.Value);
            foreach(var list in byTrack.Values) list.Sort((a,b)=>a.Tick.CompareTo(b.Tick));
            var immediate=new List<long[]>(); var immediateTracks=new List<int>();
            int linked=0,matchedNotes=0,onsetTrack=-1; long maxError=0;
            for(int t=0;t<count;t++) {
                long a=pass<0?marks[t]:returns[t][pass],b=returns[t][pass+stride],c=returns[t][pass+2*stride];
                Require(a<b && b<c,"Native marker order differs.");
                var left=byTrack[t].Where(n=>n.Tick>=a && n.Tick<b).ToArray();
                var right=byTrack[t].Where(n=>n.Tick>=b && n.Tick<c).ToArray();
                Require(left.Length==right.Length,"Native note count differs between passes.");
                matchedNotes+=left.Length;
                if(left.Length>0) linked++;
                for(int i=0;i<left.Length;i++) {
                    Require(left[i].Cursor==right[i].Cursor,"Native note cursor differs between passes.");
                    long err=Math.Abs((right[i].Tick-b)-(left[i].Tick-a)); maxError=Math.Max(maxError,err);
                    // Guest instruction dispatch can move by one 96-frame AX block.
                    // The sample anchor itself is checked independently below.
                    Require(err<=2209781,"Native instruction timing exceeds one AX block plus one sample.");
                }
                long[] ticks={a,b,c};
                Note[] first=ticks.Select(tick=>byTrack[t].FirstOrDefault(n=>n.Tick>=tick &&
                    (onset?n.Tick<tick+(b-a):n.Tick-tick<=1000))).ToArray();
                if(onset && left.Length>0) {
                    Require(first.All(n=>n!=null),"A rendered target note is missing from a native visit.");
                    Require(first.Select(n=>n.Cursor).Distinct().Count()==1,
                        "The first rendered target note cursor differs across native visits.");
                }
                if(first.All(n=>n!=null) && first.Select(n=>n.Cursor).Distinct().Count()==1 && (!onset || left.Length>0)) {
                    immediate.Add(first.Select(n=>n.Frame).ToArray()); immediateTracks.Add(t);
                }
            }
            Require(linked>0,"No linked native notes.");
            long[] f;
            if(marker) {
                // The frame counter denotes the next AX output block. Verify it
                // against the guest tick and the actual output clock below.
                var visits=new List<long[]>(); var ticksByFrame=new Dictionary<long,List<long>>();
                for(int t=0;t<count;t++) {
                    int[] indices={pass,pass+stride,pass+2*stride};
                    long[] ft=new long[3];
                    for(int j=0;j<3;j++) {
                        int n=indices[j]; long frame=n<0?markFrames[t]:frames[t][n];
                        long tick=n<0?marks[t]:returns[t][n]; ft[j]=frame;
                        if(!ticksByFrame.ContainsKey(frame)) ticksByFrame[frame]=new List<long>();
                        ticksByFrame[frame].Add(tick);
                    }
                    visits.Add(ft);
                }
                Require(visits.All(v=>v.SequenceEqual(visits[0])),"Native tracks reach different output blocks.");
                f=visits[0]; var verified=new HashSet<long>(); long previousTick=-1;
                foreach(string[] row in Rows(Path.Combine(positive,"owned.wav.clock.csv"))) if(row[0]=="ax_output") {
                    long tick=Num(row[1]),frame=Num(row[2]); List<long> wanted;
                    if(ticksByFrame.TryGetValue(frame,out wanted)) {
                        Require(previousTick>=0 && wanted.All(x=>previousTick<=x && x<=tick),
                            "Native marker is not between adjacent AX output ticks.");
                        verified.Add(frame);
                    }
                    previousTick=tick;
                }
                Require(verified.Count==3,"Native marker output clock is incomplete.");
            } else if(onset) {
                Require(immediate.Count>0,"No rendered target note.");
                int index=Enumerable.Range(0,immediate.Count).OrderBy(i=>immediate[i][0]).First();
                f=immediate[index]; onsetTrack=immediateTracks[index];
                Require(Enumerable.Range(0,3).All(i=>f[i]==immediate.Min(a=>a[i])),
                    "The first rendered target changes track across native visits.");
            } else {
                Require(immediate.Count>0 && immediate.All(a=>a.SequenceEqual(immediate[0])),
                    "No common sample-frame application of the native target note.");
                f=immediate[0];
                if(aligned) {
                    Require(immediate.Count==count && Enumerable.Range(0,count).All(t=>
                        f[0]>=markFrames[t] && f[0]-markFrames[t]<96),
                        "Every track must apply its initial native target within the marker's output block.");
                    var states=new Dictionary<long,List<string>>();
                    foreach(string[] r in Rows(Path.Combine(positive,"boundary-state.csv"))) {
                        if(r[0]!="pre" && r[0]!="post") continue;
                        long frame=Num(r[1]);
                        if(!states.ContainsKey(frame)) states[frame]=new List<string>();
                        states[frame].Add(String.Join("/",new[]{r[0],r[3],r[4],r[6],r[7],r[8],
                            r[9],r[10],r[11],r[12],r[13]}));
                    }
                    Require((f[1]-f[0])%96==0 && (f[2]-f[1])%96==0,"AX block phase differs.");
                    for(int k=0;k<3;k++) {
                        List<string>[] visits=f.Select(x=> {
                            List<string> s; return states.TryGetValue(x-x%96+96*k,out s)?s.OrderBy(v=>v,StringComparer.Ordinal).ToList():null;
                        }).ToArray();
                        Require(visits.All(v=>v!=null && v.Count>0) && visits[0].SequenceEqual(visits[1]) &&
                            visits[1].SequenceEqual(visits[2]),"Native voice source states differ across target visits.");
                    }
                }
            }
            long period=f[1]-f[0];
            long witnessDrift=(f[2]-f[1])-period;
            // Native AX output advances in 96-frame blocks. A marker may land
            // one block earlier/later on the next visit. Keep the actual first
            // interval and disclose the witness drift; never stretch the PCM.
            Require(period>0 && (marker && !grid?Math.Abs(witnessDrift)<=96:witnessDrift==0),"Native sample periods differ.");
            for(int t=0;t<count;t++) {
                long a=pass<0?marks[t]:returns[t][pass],b=returns[t][pass+stride],c=returns[t][pass+2*stride];
                var l=byTrack[t].Where(n=>n.Tick>=a && n.Tick<b).ToArray();
                var r=byTrack[t].Where(n=>n.Tick>=b && n.Tick<c).ToArray();
                for(int i=0;i<l.Length;i++) {
                    long error=Math.Abs((r[i].Frame-l[i].Frame)-period);
                    Require(aligned || grid?error==0:error<=96,"Native applied note timing differs.");
                }
            }
            var controlNotes=Rows(Path.Combine(control,"owned.wav.notes.csv")).ToList();
            Require(controlNotes.Any(r=>r[0]=="alloc") && !controlNotes.Any(r=>r[0]=="mix"),"Invalid muted control.");
            var pt=ReadTrace(positive,false); var ct=ReadTrace(control,true);
            long source=selected.Values.Min(n=>n.Frame); // Actual AX application, not guest tick conversion.
            double correlation=0; int jump=0,local=0,splice=-1;
            using(Wave w=new Wave(Path.Combine(positive,"owned.wav"))) {
                Require(f[0]>=3200 && f[2]+6688<=w.Frames,"Anchor window outside recording.");
                foreach(long x in f) {
                    long block=x-x%96; TraceBlock b;
                    Require(pt.TryGetValue(block,out b) && b.Output.HasValue && b.Voices.Count>0 &&
                        Fnv(w.Read(block,96))==b.Output.Value,"Native output at the target note is not verified.");
                }
                Func<byte[],int,int> sample=(buf,i)=>(short)(buf[i]|buf[i+1]<<8);
                if(onset) {
                    Require(source<=f[0],"Native onset follows the rendered target.");
                    splice=0; correlation=1;
                    for(int pair=0;pair<2;pair++) {
                        byte[] head=w.Read(f[pair],6400),tail=w.Read(f[pair+1]-160,6560);
                        int jmp=0,peak=0;
                        for(int ch=0;ch<2;ch++) {
                            int c=2*ch,channelPeak=0;
                            for(int i=1;i<160;i++) channelPeak=Math.Max(channelPeak,
                                Math.Abs(sample(tail,i*4+c)-sample(tail,(i-1)*4+c)));
                            int channelJump=Math.Abs(sample(tail,159*4+c)-sample(head,c));
                            Require(channelJump<=Math.Max(1,channelPeak)+1,"Rendered target join is discontinuous.");
                            jmp=Math.Max(jmp,channelJump); peak=Math.Max(peak,channelPeak);
                        }
                        double aa=0,bb=0,ab=0;
                        for(int i=0;i<6400*4;i+=2) {
                            int x=sample(head,i),y=sample(tail,160*4+i);
                            aa+=(double)x*x; bb+=(double)y*y; ab+=(double)x*y;
                        }
                        Require(aa>0 && bb>0,"Rendered target is silent.");
                        double corr=ab/Math.Sqrt(aa*bb);
                        Require(corr>=0.99,"Rendered target waveform is not locally continuous across visits.");
                        correlation=Math.Min(correlation,corr); jump=Math.Max(jump,jmp); local=Math.Max(local,peak);
                    }
                } else if(marker) {
                    Require(source<=f[0],"Native onset follows the marker.");
                    correlation=1;
                    foreach(long x in f) for(int k=0;k<3;k++) {
                        long block=x+96*k; TraceBlock b;
                        Require(pt.TryGetValue(block,out b) && b.Output.HasValue && b.Voices.Count>0 &&
                            Fnv(w.Read(block,96))==b.Output.Value,"Native marker output block is not verified.");
                    }
                    byte[][] heads=new byte[2][],tails=new byte[2][];
                    for(int pair=0;pair<2;pair++) {
                        heads[pair]=w.Read(f[pair],6496); tails[pair]=w.Read(f[pair+1]-160,6656);
                    }
                    // A splice can be moved within the first output block after
                    // the marker. This is an edit point, not the acoustic intro.
                    for(int k=0;k<96 && splice<0;k++) {
                        int maxJump=0,maxPeak=0; bool smooth=true;
                        for(int pair=0;pair<2;pair++) {
                            int jmp=0,peak=0;
                            for(int ch=0;ch<2;ch++) {
                                int c=2*ch;
                                int channelJump=Math.Abs(sample(tails[pair],(159+k)*4+c)-sample(heads[pair],k*4+c));
                                int channelPeak=0;
                                for(int i=1+k;i<160+k;i++) channelPeak=Math.Max(channelPeak,
                                    Math.Abs(sample(tails[pair],i*4+c)-sample(tails[pair],(i-1)*4+c)));
                                if(channelJump>Math.Max(1,channelPeak)+1) smooth=false;
                                jmp=Math.Max(jmp,channelJump); peak=Math.Max(peak,channelPeak);
                            }
                            maxJump=Math.Max(maxJump,jmp); maxPeak=Math.Max(maxPeak,peak);
                        }
                        if(!smooth) continue;
                        double minCorr=1;
                        for(int pair=0;pair<2;pair++) {
                            double aa=0,bb=0,ab=0;
                            for(int i=0;i<6400*4;i+=2) {
                                int x=sample(heads[pair],k*4+i),y=sample(tails[pair],(160+k)*4+i);
                                aa+=(double)x*x; bb+=(double)y*y; ab+=(double)x*y;
                            }
                            if(aa==0 || bb==0) { smooth=false; break; }
                            minCorr=Math.Min(minCorr,ab/Math.Sqrt(aa*bb));
                        }
                        if(grid && minCorr<0.99) continue;
                        if(smooth) { splice=k; jump=maxJump; local=maxPeak; correlation=minCorr; }
                    }
                    Require(splice>=0,"Native marker has no locally continuous audible splice in its output block.");
                } else {
                byte[] head=w.Read(f[0],6688),tail=w.Read(f[1]-160,6848);
                // Choose the earliest actual sample within three AX blocks that
                // satisfies the continuity gate. The offset is recorded explicitly.
                for(int k=0;k<=288 && splice<0;k++) {
                    jump=0; local=0;
                    for(int ch=0;ch<2;ch++) {
                        int c=2*ch;
                        jump=Math.Max(jump,Math.Abs(sample(tail,(159+k)*4+c)-sample(head,k*4+c)));
                        for(int j=k+1;j<160+k;j++) local=Math.Max(local,
                            Math.Abs(sample(tail,j*4+c)-sample(tail,(j-1)*4+c)));
                    }
                    if(jump>2*Math.Max(1,local)+1) continue;
                    double aa2=0,bb2=0,ab=0;
                    for(int i=0;i<6400*4;i+=2) {
                        int x=sample(head,k*4+i),y=sample(tail,(160+k)*4+i);
                        aa2+=(double)x*x; bb2+=(double)y*y; ab+=(double)x*y;
                    }
                    if(aa2==0 || bb2==0) continue;
                    correlation=ab/Math.Sqrt(aa2*bb2);
                    if(correlation>=0.99) splice=k;
                }
                Require(splice>=0,"No nearby sample passes the conservative waveform continuity gate.");
                }
                long first=w.FirstNonzeroFrame(); Require(first>=source && first-source<96,"Native onset differs from the recording.");
                if(aligned) Require(splice==0,"The native target requires an adjusted splice.");
            }
            using(Wave w=new Wave(Path.Combine(control,"owned.wav"))) Require(w.Silent(),"Muted control contains audio.");
            var hashes=new Dictionary<string,string>();
            foreach(string name in PositiveFiles) hashes["positive/"+name]=Hash(Path.Combine(positive,name));
            foreach(string name in ControlFiles) hashes["control/"+name]=Hash(Path.Combine(control,name));
            hashes["engine"]=engine;
            long firstRendered=0;
            if(onsetTrack>=0) {
                Note original=byTrack[onsetTrack].FirstOrDefault(n=>n.Tick>=marks[onsetTrack]);
                Note chosen=byTrack[onsetTrack].FirstOrDefault(n=>n.Frame==f[0] && n.Tick>=marks[onsetTrack]);
                if(original!=null && chosen!=null && original.Cursor==chosen.Cursor) firstRendered=original.Frame;
            }
            return new NativeLoopProof { Schema=marker?MarkerSchema:Schema,Passed=true,Selector=selector,SequenceKey=key,PositiveDirectory=positive,
                ControlDirectory=control,SampleRate=32000,StartFrame=f[0]+splice,EndFrame=f[1]+splice,WitnessFrame=f[2]+splice,SourceStartFrame=source,
                NativeAnchorFrame=f[0],SpliceOffsetFrames=splice,NativeAnchorPass=pass+1,NativeAnchorStride=stride,
                NativeWitnessDriftFrames=marker?witnessDrift:0,
                SequenceCyclesPerExportLoop=stride,Tracks=count,LinkedTracks=linked,CanonicalIntroVerified=false,
                FirstNativeMarkerFrame=onsetTrack>=0?markFrames[onsetTrack]:0,FirstRenderedAnchorFrame=firstRendered,
                NativeTargetTrack=onsetTrack,
                MatchedNativeNotes=matchedNotes,MaxNativeTimingResidualTicks=maxError,MinimumLocalCorrelation=correlation,
                MaximumJoinJump=jump,MaximumLocalStep=local,
                BoundaryKind=marker?((pass<0?"":"late_")+"native_marker_output_frame"+
                    (splice==0?"":"_shifted")+(witnessDrift==0?"":"_jitter")):
                    (pass<0?"native_target_note_anchor":"late_native_target_note_anchor"),Hashes=hashes,
                Scope=marker?"Native marker mapped to the next actual AX output frame, matching note cursors and two locally continuous joins. Native pass "+(pass+1)+", stride "+stride+", splice offset="+splice+", witness drift="+witnessDrift+" frames. The observed interval is used without stretching. Minimum 200 ms correlation="+
                    correlation.ToString("F6",Inv)+", maximum join jump="+jump+", maximum local step="+local+
                    ". Sustained voices and canonical acoustic intro remain unverified; scene use is unconfirmed.":
                    "Native pass "+(pass+1)+", stride "+stride+" and two returns; matching note cursors and sample-anchored target notes. Forward 200 ms correlation="+
                    correlation.ToString("F6",Inv)+", splice offset="+splice+", jump="+jump+", local peak step="+local+", max guest timing residual="+maxError+
                    " ticks. Sustained voices and canonical audio intro remain unverified; scene use is unconfirmed." };
        }
        public static int Create(int selector,string positive,string control,string output) {
            NativeLoopProof p;
            try { p=Evaluate(selector,positive,control); }
            catch(Exception e) { p=new NativeLoopProof { Schema=Schema,Passed=false,Selector=selector,Reason=e.GetType().Name+": "+e.Message }; }
            using(FileStream f=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.Read))
            using(StreamWriter w=new StreamWriter(f,new UTF8Encoding(false))) w.Write(Json.Serialize(p));
            return p.Passed?0:4;
        }
        public static int CreateMarker(int selector,string positive,string control,string output) {
            NativeLoopProof p;
            try { p=EvaluateMarker(selector,positive,control); }
            catch(Exception e) { p=new NativeLoopProof { Schema=MarkerSchema,Passed=false,Selector=selector,Reason=e.GetType().Name+": "+e.Message }; }
            using(FileStream f=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.Read))
            using(StreamWriter w=new StreamWriter(f,new UTF8Encoding(false))) w.Write(Json.Serialize(p));
            return p.Passed?0:4;
        }
    }
    public static class OneShot {
        const string OneSchema="adventure-native-oneshot-v1";
        static NativeOneShotProof Evaluate(int selector,string positive,string control) {
            positive=Path.GetFullPath(positive); control=Path.GetFullPath(control);
            Require(!String.Equals(positive,control,StringComparison.OrdinalIgnoreCase),"Separate control required.");
            var ids=Json.Deserialize<Dictionary<string,Dictionary<string,object>>>(
                File.ReadAllText(Path.Combine(Root,"resources","native-review","sequence-identities.json"),Encoding.UTF8));
            Dictionary<string,object> id;
            Require(ids.TryGetValue(selector.ToString(Inv),out id),"Unknown selector.");
            string key=(string)id["key"]; int bytes=Convert.ToInt32(id["bytes"],Inv);
            int tracks=CheckRun(positive,selector,key,bytes,false);
            Require(CheckRun(control,selector,key,bytes,true)==tracks,"Control track count differs.");
            string engine=EngineHash(positive,control,true);
            var trace=Rows(Path.Combine(positive,"boundary-state.csv")).ToList();
            var terminal=trace.Where(r=>r[0]=="terminal").ToList();
            Require(terminal.Count==tracks && new HashSet<long>(terminal.Select(r=>Num(r[3]))).SetEquals(Enumerable.Range(0,tracks).Select(n=>(long)n)) &&
                !trace.Any(r=>r[0]=="mark" || r[0]=="return" || r[0]=="after_terminal"),"Native tracks did not all terminate without a loop.");
            Require(!Rows(Path.Combine(positive,"owned.wav.clock.csv")).Any(r=>r[0]=="loop_mark" || r[0]=="loop_end") &&
                !Rows(Path.Combine(positive,"owned.wav.events.csv")).Any(r=>r[0]=="sequence_return"),"Loop events conflict with one-shot status.");
            long lastTerminal=terminal.Max(r=>Num(r[1]));
            var alloc=new HashSet<string>(); var mixed=new HashSet<string>();
            foreach(string[] r in Rows(Path.Combine(positive,"owned.wav.notes.csv"))) {
                if(r[0]=="alloc") Require(alloc.Add(r[1]),"Duplicate allocation.");
                if(r[0]=="mix") Require(mixed.Add(r[1]),"Duplicate mix.");
            }
            Require(mixed.Count>0 && alloc.IsSupersetOf(mixed),"A measured mix has no selected allocation.");
            var cn=Rows(Path.Combine(control,"owned.wav.notes.csv")).ToList();
            Require(cn.Any(r=>r[0]=="alloc") && !cn.Any(r=>r[0]=="mix"),"Invalid muted control.");
            var pt=ReadTrace(positive,false); var ct=ReadTrace(control,true);
            long last,frames;
            using(Wave w=new Wave(Path.Combine(positive,"owned.wav"))) {
                frames=w.Frames; last=w.LastNonzeroFrame();
                foreach(var row in pt.Where(x=>x.Value.Output.HasValue))
                    Require(Fnv(w.Read(row.Key,96))==row.Value.Output.Value,"Native output block differs from PCM.");
            }
            using(Wave w=new Wave(Path.Combine(control,"owned.wav"))) {
                Require(w.Silent(),"Muted control contains audio.");
                foreach(var row in ct.Where(x=>x.Value.Output.HasValue))
                    Require(Fnv(w.Read(row.Key,96))==row.Value.Output.Value,"Control output block differs from PCM.");
            }
            Require(last>=0 && frames-last-1>=32000 && last<=lastTerminal+32000,"No verified silent tail after native termination.");
            var hashes=new Dictionary<string,string>();
            foreach(string f in PositiveFiles) hashes["positive/"+f]=Hash(Path.Combine(positive,f));
            foreach(string f in ControlFiles) hashes["control/"+f]=Hash(Path.Combine(control,f));
            hashes["engine"]=engine;
            return new NativeOneShotProof { Schema=OneSchema,Passed=true,FullIsolationVerified=false,Selector=selector,SequenceKey=key,
                PositiveDirectory=positive,ControlDirectory=control,SampleRate=32000,Tracks=tracks,
                LastTerminalFrame=lastTerminal,LastNonzeroFrame=last,TrailingSilentFrames=frames-last-1,Hashes=hashes,
                Scope="Forced selection. All native tracks terminated without a loop target; the owned bus, silent control and trailing silence were checked. Scene and official title remain unverified." };
        }
        public static int Create(int selector,string positive,string control,string output) {
            NativeOneShotProof proof;
            try { proof=Evaluate(selector,positive,control); }
            catch(Exception e) { proof=new NativeOneShotProof { Schema=OneSchema,Passed=false,Selector=selector,Reason=e.GetType().Name+": "+e.Message }; }
            using(FileStream f=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.Read))
            using(StreamWriter w=new StreamWriter(f,new UTF8Encoding(false))) w.Write(Json.Serialize(proof));
            return proof.Passed?0:4;
        }
        public static NativeOneShotProof Check(string wave,string proofPath,string edition) {
            var p=Json.Deserialize<NativeOneShotProof>(File.ReadAllText(proofPath,Encoding.UTF8));
            Require(p!=null && p.Schema==OneSchema && p.Passed && edition=="WPAJ","Invalid native one-shot proof.");
            Require(String.Equals(Path.GetFullPath(wave),Path.GetFullPath(Path.Combine(p.PositiveDirectory,"owned.wav")),StringComparison.OrdinalIgnoreCase),"Review belongs to a different WAV.");
            var fresh=Evaluate(p.Selector,p.PositiveDirectory,p.ControlDirectory);
            Require(fresh.LastTerminalFrame==p.LastTerminalFrame && fresh.LastNonzeroFrame==p.LastNonzeroFrame &&
                fresh.TrailingSilentFrames==p.TrailingSilentFrames && fresh.Hashes.Count==p.Hashes.Count &&
                fresh.Hashes.All(k=>p.Hashes.ContainsKey(k.Key) && p.Hashes[k.Key]==k.Value),"Native one-shot evidence changed.");
            return fresh;
        }
    }
}
}
