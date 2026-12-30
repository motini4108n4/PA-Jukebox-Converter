from pathlib import Path
import argparse,hashlib,json,os,shutil,subprocess,sys,wave,time,tempfile,struct,csv
from array import array
from phase_validation import compare,find_one,match
ROOT=Path(__file__).resolve().parent
BASE=ROOT.parent
LOCK=json.loads((ROOT/'verified-input-engine-lock.json').read_bytes())
CAT=json.loads((ROOT/'selectors.json').read_bytes())
FLAGS=subprocess.CREATE_NO_WINDOW|subprocess.BELOW_NORMAL_PRIORITY_CLASS

def require(ok,msg):
 if not ok:raise RuntimeError(msg)
def sha(p):
 h=hashlib.sha256()
 with p.open('rb') as f:
  for b in iter(lambda:f.read(8*1024*1024),b''):h.update(b)
 return h.hexdigest()
def identify(rom):
 require(rom.is_file() and rom.suffix.lower()=='.wad','local WAD required')
 d=json.loads(subprocess.check_output([str(BASE/'AdventureExport.exe'),'--identify-edition',str(rom)],creationflags=FLAGS))
 require(d['Edition'] in ('WPAJ','WPFJ','WPHJ'),'unsupported edition')
 return d['Edition']
def check(rom,expected_edition=None):
 edition=identify(rom)
 require(expected_edition is None or expected_edition==edition,'WAD edition does not match selection')
 # Metadata identification is not a proof that a file contains an executable game.
 with rom.open('rb') as f:
  head=f.read(32)
 require(len(head)==32,'incomplete WAD header')
 header,magic,cert,reserved,ticket,tmd,content,footer=struct.unpack('>I4s6I',head)
 require(ticket>0 and content>0 and tmd>=0xa4,'WAD contains no complete ticket/content')
 aligned=lambda n:(n+63)&~63
 require(sum(aligned(n) for n in (header,cert,reserved,ticket,tmd,content,footer))<=rom.stat().st_size,'incomplete WAD content')
 digest=sha(rom)
 known=edition=='WPAJ' and digest in [LOCK['wad_sha256'],*LOCK.get('compatible_wad_sha256',[])]
 for k,v in LOCK['engines'].items():require(sha(ROOT/'runtime'/k/'DolphinNoGUI.exe')==v,'engine mismatch')
 return edition,digest,known
def verify_selector(folder,selector):
 for side in ('solo','remove'):
  with (folder/side/'song.csv').open('r',encoding='utf8',newline='') as f:
   rows=list(csv.DictReader(f))
  require(any(int(r['table_index'])==selector for r in rows),'selected table index was not observed')
def capture(rom,work,n,kind,mode,stop):
 require(not stop.is_file(),"cancelled before capture")
 require(shutil.disk_usage(work.parent).free>({'terminal':230,'loop':890,'extended':1750}[kind]*32000*4+192*1024**2),'insufficient output space')
 env={k:v for k,v in os.environ.items() if not k.startswith(('ADVENTURE_','LOCAL_TRUTH_','TRIAL_CPU_','LOCAL_ONE_SHOT','LOCAL_NATIVE_CYCLES'))}
 env.update(LOCAL_TRUTH_MODE=mode,ADVENTURE_INTRO_PARTIAL='1',ADVENTURE_DMA_CAPTURE=str(work/'observed.wav'),TRIAL_CPU_SLOT='10' if mode=='solo' else '11')
 if kind=='terminal':env['LOCAL_ONE_SHOT']='1'
 if kind=='extended':env['LOCAL_NATIVE_CYCLES']='6'
 limit,timeout={'terminal':(230,450),'loop':(890,900),'extended':(1750,1800)}[kind]
 cmd=[sys.executable,'-B',str(ROOT/(kind+'_capture.py')),'--runtime',str(ROOT/'runtime'/kind),'--candidate',str(BASE),'--rom',str(rom),'--out',str(work),'--selector',str(n),'--max-virtual',str(limit),'--timeout',str(timeout),'--cancel-file',str(stop)]
 if kind=='terminal':cmd+=['--terminal']
 q=subprocess.run(cmd,env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,creationflags=FLAGS);require(not stop.is_file(),'cancelled');require(q.returncode==0,'capture failed '+mode)
def pair(folder,kind):
 data={};meta={}
 for mode in ('solo','remove'):
  src=folder/mode;run=json.loads((src/'run.json').read_bytes());require(run['summary_valid'] and run['exit_code']==0,'capture incomplete')
  j=json.loads((src/'summary.json').read_bytes());c=j['private_capture'];g=j['source_audit'];tr=g['track_totals'];part=j['truth_monitor']['partitions']
  with wave.open(str(src/'observed.wav'),'rb') as w:
   require((w.getframerate(),w.getnchannels(),w.getsampwidth())==(32000,2,2),'PCM format');b=w.readframes(w.getnframes())
  require(c['complete'] and not c['failed'] and len(b)==4*c['frames'],'stream incomplete')
  require(g['joint_pb'] and g['stale']==g['cursor_only_pb']==g['state_only_pb']==0 and sum(r[0] for r in tr)>0 and all(r[1]==r[2]==0 for r in tr),'source identity failed')
  require(j['dvd_stream']['nonzero_frames']==0 and not any(r[0] for r in part[0]['lanes']),'non-target audio')
  require((mode=='solo')==any(b),'null/solo failed')
  if kind=='terminal':
   e=j['terminal_verified'];require(e['all_ended'] and not j['visits'] and len(e['terminal_frames'])==j['tracks'] and all(e['terminal_frames']) and c['frames']==e['actual_capture_stop']-c['first_ax_frame'],'terminal not proven');require((mode=='solo')==any(r[0] for r in part[1]['lanes']),'terminal ownership failed');m=[x-c['first_ax_frame'] for x in e['terminal_frames']]
  else:
   count=7 if kind=='extended' else 4;q=j['dma_evidence']['markers'][:count];require(len(q)==count and all(z['mapped'] for z in q),'return markers incomplete');m=[z['ax_frame']-c['first_ax_frame'] for z in q];require(all(i<k for i,k in zip(m,m[1:])) and m[0]>=0 and len(b)==4*m[-1],'return interval invalid')
  data[mode]=b;meta[mode]=m
 require(meta['solo']==meta['remove'] and len(data['solo'])==len(data['remove']),'independent timing mismatch')
 b=data['solo'];m=meta['solo']
 if kind=='terminal':
  q=array('h');q.frombytes(b);last=next(((len(q)-1-i)//2 for i,x in enumerate(reversed(q)) if x),None);require(last is not None and len(q)//2-1-last>=32000,'terminal tail not proven')
 return b,m
def decide(b,m,kind,mode,cycles):
 if kind=='terminal':return b,{'type':'terminal','native_terminal':True,'full_cycle_equal':False}
 if mode=='native':require(cycles<len(m),'not enough native cycles');return b[:4*m[cycles]],{'type':'native','cycles':cycles,'native_markers':m,'full_cycle_equal':False}
 choices=[];n=len(m)-1
 for gap in range(1,n):
  for i in range(n-gap):
   a,e=m[i],m[i+gap];q=compare(b,a,e)
   if q['audible_unique'] and q['shift_frames']==0 and q['half_window_frames']>=3200:
    y=m[i+2*gap] if i+2*gap<=n else None;full=y is not None and y-e==e-a and b[4*a:4*e]==b[4*e:4*y];choices.append((not full,gap,i,-q['half_window_frames'],a,e))
 if choices:
  neq,k,i,neg,a,e=min(choices);info=dict(type='exactloop' if not neq else 'verifiedjoin',loopstart=a,loopend=e,native_cycles_per_tag=k,full_cycle_equal=not neq,each_side_frames=-neg,native_markers=m)
 else:
  q=match(b,m) if kind=='extended' else find_one(b,m);require(q is not None,'unverified join; no inferred output');a,e=q['start'],q['end'];info=dict(type='longjoin' if kind=='extended' else 'phasejoin',loopstart=a,loopend=e,native_cycles_per_tag=q.get('native_cycles_per_tag',1),full_cycle_equal=False,each_side_frames=q.get('each_side_exact_frames',q.get('verified_window_each_side')),native_markers=m)
 return b[:4*e],info

