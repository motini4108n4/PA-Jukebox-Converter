using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using AdventureOST;

namespace AdventureExport {
// Local timing metadata only. The Wii interpretation remains a hypothesis.
public static class SequenceEvidence {
    const double Scale=0.9989958333;
    static readonly int[] Pauses={96,72,64,48,36,32,24,18,16,12,9,8,6,4,3,2};
    static readonly int[] One={0xa0,0xa1,0xa4,0xa5,0xa9,0xaa,0xac,0xbe,0xbf,0xdb,0xe0,0xe3,0xe8};
    static readonly int[] Two={0xa8,0xcb,0xd7};
    class Note { public int Tick,Program; public Note(int t,int p) { Tick=t; Program=p; } }
    class Timing {
        public int Ppqn,Tempo,Loop,End;
        public List<Note> Notes=new List<Note>();
    }
    class Event {
        public int Ms,Program;
        public Event(int ms,int program) { Ms=ms; Program=program; }
    }
    public class Report {
        public string Sequence { get; set; }
        public bool Passed { get; set; }
        public double OriginSeconds { get; set; }
        public int TrainMatches { get; set; }
        public int TrainEvents { get; set; }
        public int HoldoutMatches { get; set; }
        public int HoldoutEvents { get; set; }
        public int ControlMatches { get; set; }
        public int LoopMatches { get; set; }
        public int LoopEvents { get; set; }
        public int BranchMatches { get; set; }
        public int BranchEvents { get; set; }
        public int AlternativeMatches { get; set; }
        public int AlternativeEvents { get; set; }
        public long SuggestedStartFrame { get; set; }
        public long SuggestedEndFrame { get; set; }
        public string Scope { get; set; }
    }
    static Timing ReadTiming(byte[] b) {
        Timing t=new Timing { Ppqn=Bin.U16(b,0x52,true),Loop=-1,End=-1 };
        HashSet<int> tempos=new HashSet<int>();
        int tracks=0;
        for(int p=128;p<=b.Length-16;) {
            if(Bin.Str(b,p,4)!="trk ") break;
            int size=Bin.Size(Bin.U32(b,p+12,true));
            if(size<4 || size>b.Length-p-16) throw new InvalidDataException("Invalid sequence track.");
            int end=p+16+size, i=p+20, tick=0,last=0,program=0,loop=-1; bool complete=false;
            while(i<end) {
                int op=b[i++], width=0;
                if(op<0x80) {
                    if(i>=end) break;
                    width=1+(b[i]>>6); t.Notes.Add(new Note(tick,program));
                } else if(op<0x90) { last=Pauses[op-0x80]; tick+=last; }
                else if(op==0x90) tick+=last;
                else if(op>=0x91 && op<=0x94) {
                    width=op==0x94?3:op==0x93?2:1;
                    if(width>end-i) break;
                    int value=0; for(int j=0;j<width;j++) value|=b[i+j]<<(8*j);
                    last=op==0x91?last+value:value; tick+=last;
                } else if(op==0x98) { complete=true; break; }
                else if(op==0x99) { if(loop!=-1) throw new InvalidDataException("Multiple loop markers."); loop=tick; }
                else if(One.Contains(op)) {
                    width=1; if(i>=end) break;
                    if(op==0xac) program=b[i];
                    if(op==0xa4 || op==0xa5) {
                        if(tick!=0 || b[i]==0) throw new InvalidDataException("Unsupported tempo map.");
                        tempos.Add(b[i]);
                    }
                } else if(Two.Contains(op)) width=2;
                else throw new InvalidDataException("Unsupported sequence opcode "+op.ToString("X2"));
                if(width>end-i) break;
                i+=width;
            }
            if(!complete || loop<0 || tick<=loop || (tracks>0 && (t.Loop!=loop || t.End!=tick)))
                throw new InvalidDataException("Inconsistent sequence loop markers.");
            t.Loop=loop; t.End=tick; tracks++;
            p=(end+3)&~3;
        }
        if(tracks==0 || t.Ppqn<=0 || tempos.Count!=1) throw new InvalidDataException("Incomplete sequence timing.");
        t.Tempo=tempos.First(); return t;
    }
    static Dictionary<int,int[]> ReadPrograms(byte[] b) {
        int slots=Bin.U16(b,0x48,true);
        for(int p=80;p<=b.Length-16;) {
            int size=Bin.Size(Bin.U32(b,p+12,true)), start=p+16;
            if(size>b.Length-start) throw new InvalidDataException("Invalid bank chunk.");
            if(Bin.Str(b,p,4)!="prgi") { p=start+size; continue; }
            if(slots>4096 || slots*2>size) throw new InvalidDataException("Invalid program table.");
            int[] offsets=Enumerable.Range(0,slots).Select(i=>Bin.U16(b,start+2*i,true)).ToArray();
            var programs=new Dictionary<int,int[]>();
            foreach(int offset in offsets) {
                if(offset<slots*2 || offset>size-16) continue;
                int q=start+offset, splits=b[q+2], first=q+96;
                int next=offsets.Where(v=>v>offset).DefaultIfEmpty(size).Min();
                if(first+(long)splits*48>start+next || first+(long)splits*48>start+size) continue;
                int id=Bin.U16(b,q,true);
                programs[id]=Enumerable.Range(0,splits).Select(j=>Bin.U16(b,first+j*48+0x12,true)).Distinct().ToArray();
            }
            return programs;
        }
        throw new InvalidDataException("Program bank not found.");
    }
    static List<Event> Schedule(Timing t,double from,double to,bool repeat) {
        double factor=60.0/(t.Ppqn*t.Tempo)*Scale*1000;
        var seen=new HashSet<string>(); var events=new List<Event>();
        Action<int,int> add=delegate(int tick,int program) {
            double ms=tick*factor;
            if(ms<from*1000 || ms>=to*1000) return;
            int m=(int)Math.Round(ms); string key=m+":"+program;
            if(seen.Add(key)) events.Add(new Event(m,program));
        };
        foreach(Note n in t.Notes) add(n.Tick,n.Program);
        if(repeat) {
            int shift=t.End-t.Loop;
            while((long)(t.Loop+shift)*factor<to*1000) {
                foreach(Note n in t.Notes) if(n.Tick>=t.Loop && n.Tick<t.End) add(n.Tick+shift,n.Program);
                shift+=t.End-t.Loop;
            }
        }
        return events;
    }
    static int Lower(List<int> values,int n) {
        int lo=0,hi=values.Count;
        while(lo<hi) { int mid=lo+(hi-lo)/2; if(values[mid]<n) lo=mid+1; else hi=mid; }
        return lo;
    }
    static bool Near(List<int> values,int n) {
        int i=Lower(values,n-9); return i<values.Count && values[i]<=n+9;
    }
    static int Score(List<Event> events,int origin,Dictionary<int,int[]> programs,Dictionary<int,List<int>> observed) {
        int count=0;
        foreach(Event e in events) {
            int[] slots; if(!programs.TryGetValue(e.Program,out slots)) continue;
            foreach(int slot in slots) {
                List<int> times;
                if(observed.TryGetValue(slot,out times) && Near(times,e.Ms+origin)) { count++; break; }
            }
        }
        return count;
    }
    static List<Event> Unique(List<Event> one,List<Event> other,Dictionary<int,int[]> programs) {
        var occupied=new Dictionary<int,List<int>>();
        foreach(Event e in other) {
            int[] slots; if(!programs.TryGetValue(e.Program,out slots)) continue;
            foreach(int slot in slots) {
                if(!occupied.ContainsKey(slot)) occupied[slot]=new List<int>();
                occupied[slot].Add(e.Ms);
            }
        }
        foreach(var v in occupied.Values) v.Sort();
        return one.Where(e=> {
            int[] slots; if(!programs.TryGetValue(e.Program,out slots)) return false;
            return !slots.Any(s=>occupied.ContainsKey(s) && Near(occupied[s],e.Ms));
        }).ToList();
    }
    public static Report Verify(string source,string trace,string metadata,string song) {
        if(song!="sys_map" && song!="sys_menu") throw new InvalidDataException("Unsupported sequence signature.");
        if(!File.Exists(source) || String.Equals(Path.GetExtension(source),".wad",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Select a local extracted app or U8 for sequence verification.");
        Timing target=null, alternative=null; Dictionary<int,int[]> programs=null;
        foreach(AdventureOST.Track t in Library.Open(new[]{source},new Settings())) {
            string name=Path.GetFileName(t.Name).ToLowerInvariant();
            if(name=="b.swd") programs=ReadPrograms(Library.Read(t));
            if(name==song+".smd") target=ReadTiming(Library.Read(t));
            if(song=="sys_map" && name=="ev_ed.smd") alternative=ReadTiming(Library.Read(t));
        }
        if(target==null || programs==null || (song=="sys_map" && alternative==null))
            throw new InvalidDataException("Required local sequence or bank metadata is absent.");
        SelectionManifest manifest=new JavaScriptSerializer().Deserialize<SelectionManifest>(File.ReadAllText(metadata));
        if(manifest==null || manifest.Entries==null) throw new InvalidDataException("Invalid selection metadata.");
        var entries=manifest.Entries.ToDictionary(e=>e.End,StringComparer.OrdinalIgnoreCase);
        var observed=new Dictionary<int,List<int>>(); var previous=new Dictionary<string,Tuple<int,string,int>>();
        using(var reader=new StreamReader(trace)) {
            string header=reader.ReadLine(),line;
            if(header==null || !header.StartsWith("block,pb,running_before,")) throw new InvalidDataException("Invalid AX trace.");
            while((line=reader.ReadLine())!=null) {
                string[] f=line.Split(','); if(f.Length<12) throw new InvalidDataException("Truncated AX trace.");
                string pb=f[1]; if(f[2]!="1") { previous.Remove(pb); continue; }
                int block=Int32.Parse(f[0]),cur=Convert.ToInt32(f[9],16); SelectionEntry entry;
                Tuple<int,string,int> old; previous.TryGetValue(pb,out old);
                if(entries.TryGetValue(f[8],out entry) && f[7].Equals(entry.Loop,StringComparison.OrdinalIgnoreCase)
                   && f[6]=="0" && f[4]=="0" && f[5]==entry.Looping.ToString() &&
                   (old==null || block-old.Item1>32 || !f[8].Equals(old.Item2,StringComparison.OrdinalIgnoreCase) || cur<old.Item3)) {
                    if(!observed.ContainsKey(entry.Slot)) observed[entry.Slot]=new List<int>();
                    observed[entry.Slot].Add(block*3);
                }
                previous[pb]=Tuple.Create(block,f[8],cur);
            }
        }
        foreach(var v in observed.Values) v.Sort();
        List<Event> initial=Schedule(target,0,24,false), train=initial.Where(e=>e.Ms<12000).ToList();
        List<Event> test=initial.Where(e=>e.Ms>=12000).ToList();
        List<Event> repeat=new List<Event>();
        if(song=="sys_menu") {
            double tickMs=60.0/(target.Ppqn*target.Tempo)*Scale*1000;
            int shift=(int)Math.Round((target.End-target.Loop)*tickMs);
            repeat=Schedule(target,target.Loop*tickMs/1000,(target.Loop*tickMs/1000)+10,false)
                .Select(e=>new Event(e.Ms+shift,e.Program)).ToList();
        }
        if(train.Count<10 || test.Count<10) throw new InvalidDataException("Insufficient timing events.");
        int lo=song=="sys_map"?500000:20000, hi=song=="sys_map"?680000:100000;
        var hist=new Dictionary<int,int>();
        foreach(Event e in train) {
            int[] slots; if(!programs.TryGetValue(e.Program,out slots)) continue;
            foreach(int slot in slots) {
                List<int> times; if(!observed.TryGetValue(slot,out times)) continue;
                int start=Lower(times,lo+e.Ms), stop=Lower(times,hi+e.Ms+1);
                for(int i=start;i<stop;i++) {
                    int bin=(int)Math.Round((times[i]-e.Ms)/3.0);
                    int count; hist.TryGetValue(bin,out count); hist[bin]=count+1;
                }
            }
        }
        Func<int,int> votes=delegate(int bin) {
            int total=0,n; for(int j=-3;j<=3;j++) if(hist.TryGetValue(bin+j,out n)) total+=n; return total;
        };
        int origin=0,best=-1;
        foreach(int bin in hist.Keys.OrderByDescending(votes).Take(song=="sys_menu"?3000:100)) {
            int score=Score(train,bin*3,programs,observed);
            if(song=="sys_menu") score+=Score(test,bin*3,programs,observed)+Score(repeat,bin*3,programs,observed);
            if(score>best) { best=score; origin=bin*3; }
        }
        Report r=new Report { Sequence=song,OriginSeconds=origin/1000.0,
            TrainMatches=Score(train,origin,programs,observed),TrainEvents=train.Count,HoldoutMatches=Score(test,origin,programs,observed),
            HoldoutEvents=test.Count,ControlMatches=Score(test,origin+31,programs,observed),
            LoopMatches=Score(repeat,origin,programs,observed),LoopEvents=repeat.Count,
            Scope="Timing hypothesis only. Shared waves and 3 ms AX blocks limit attribution. Numeric game ID and isolation remain unverified." };
        bool passed=r.TrainMatches>=train.Count*.85 && r.HoldoutMatches>=test.Count*.85 && r.ControlMatches<test.Count*.5;
        if(song=="sys_menu") passed=passed && repeat.Count>=50 && r.LoopMatches>=repeat.Count*.9;
        if(song=="sys_map") {
            var a=Schedule(target,80,120,true); var b=Schedule(alternative,80,120,true);
            var uniqueA=Unique(a,b,programs); var uniqueB=Unique(b,a,programs);
            r.BranchEvents=uniqueA.Count; r.BranchMatches=Score(uniqueA,origin,programs,observed);
            r.AlternativeEvents=uniqueB.Count; r.AlternativeMatches=Score(uniqueB,origin,programs,observed);
            passed=passed && uniqueA.Count>=100 && uniqueB.Count>=100 &&
                r.BranchMatches>=uniqueA.Count*.85 && r.AlternativeMatches<uniqueB.Count*.4;
        }
        // The selected Dolphin mixer capture is 48 kHz stereo. AX block timing
        // and mixer timing can differ. These estimates are never loop markers.
        double duration=target.End*60.0/(target.Ppqn*target.Tempo)*Scale;
        r.SuggestedStartFrame=checked((long)Math.Round(origin/1000.0*48000));
        r.SuggestedEndFrame=checked((long)Math.Round((origin/1000.0+duration)*48000));
        r.Passed=passed; return r;
    }
}
}
