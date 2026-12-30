# SPDX-License-Identifier: GPL-3.0-or-later
"""ROM converter: native proof, safe exact-replay shortcut, independent fallback."""
from pathlib import Path
from concurrent.futures import ThreadPoolExecutor,as_completed
import argparse,hashlib,json,os,queue,shutil,subprocess,tempfile,time,wave,sys,stat,threading
from contextlib import contextmanager
import convert_rom as c
from cpu_core_slots import available_core_slots
from metadata_cli import load_cover
from tag_backend import write_tags
HASH=lambda b:hashlib.sha256(b).hexdigest()
def req(ok,msg):c.require(ok,msg) 
def prune_generated_capture(folder):
 # The caller owns a newly-created, confined per-selector work directory.
 # Never remove a pre-existing proof folder, user input, output audio, or any reparse point.
 root=folder.resolve()
 for name in ('solo','pair','pair-fallback','extended-fallback'):
  p=folder/name
  if not p.exists():continue
  if not p.resolve().is_relative_to(root):continue
  found=False
  for x in [p,*p.rglob('*')]:
   if x.is_symlink() or x.is_junction() or getattr(x.lstat(),'st_file_attributes',0)&stat.FILE_ATTRIBUTE_REPARSE_POINT:
    found=True;break
  if not found:shutil.rmtree(p)
def load(p):return json.loads(p.read_bytes())
def atomic(p,v):tmp=p.with_suffix('.tmp');tmp.write_text(json.dumps(v,ensure_ascii=False,indent=2),encoding='utf8');tmp.replace(p)
MIB=1024**2
SAFETY=128*MIB
CAPTURE_LIMIT={'terminal':230,'loop':890,'extended':1750}
def free_bytes(path):
 path=Path(path)
 while not path.exists():
  parent=path.parent
  req(parent!=path,'output drive not found')
  path=parent
 return shutil.disk_usage(path).free
def capture_need(kind):
 # Worst allowed virtual recording length, plus measured profile/diagnostic overhead.
 return CAPTURE_LIMIT[kind]*32000*4+64*MIB
def estimate_space(rows,lock,known,workers,fmt,mode,full_control,keep_evidence,cover_bytes=0):
 outputs=[];working=[];retained=[]
 for row in rows:
  ref=lock[row['selector']];kind=ref['engine'];cap=capture_need(kind)
  if known:
   frames=ref['output_frames'] if mode=='loop-tags' else ref['native_frames']
  else:frames=CAPTURE_LIMIT[kind]*32000
  pcm=frames*4
  # A conservative file estimate (including format and optional cover overhead).
  encoded=((frames*5+3)//4 if fmt=='mp3' else (pcm*11+9)//10)+cover_bytes+2*MIB
  pair_count=2 if (full_control or not known) else 1
  outputs.append(encoded)
  working.append((0 if keep_evidence else cap*pair_count)+2*pcm+8*MIB)
  retained.append(cap*pair_count if keep_evidence else 0)
 return SAFETY+sum(outputs)+sum(retained)+sum(sorted(working,reverse=True)[:workers])
class SpaceBudget:
 def __init__(self,path):
  self.path=path;self.lock=threading.Lock();self.reserved=0
 @contextmanager
 def reserve(self,size):
  with self.lock:
   free=free_bytes(self.path)
   need=self.reserved+size+SAFETY
   req(free>=need,f'Insufficient output space: need {need/MIB:.0f} MiB free, have {free/MIB:.0f} MiB')
   self.reserved+=size
  try:yield
  finally:
   with self.lock:self.reserved-=size
def solo(rom,folder,n,kind,mode,stop,slot):
 req(not stop.exists(),'cancelled')
 env={k:v for k,v in os.environ.items() if not k.startswith(('ADVENTURE_','LOCAL_TRUTH_','TRIAL_CPU_','LOCAL_ONE_SHOT','LOCAL_NATIVE_CYCLES','PA_PROFILE','PA_FAST_'))};env.update(LOCAL_TRUTH_MODE=mode,ADVENTURE_INTRO_PARTIAL='1',ADVENTURE_DMA_CAPTURE=str(folder/'observed.wav'),TRIAL_CPU_SLOT=str(slot))
 if kind=='terminal':env['LOCAL_ONE_SHOT']='1'
 if kind=='extended':env['LOCAL_NATIVE_CYCLES']='6'
 limit,timeout={'terminal':(230,450),'loop':(890,900),'extended':(1750,1800)}[kind]
 cmd=[sys.executable,'-B',str(c.ROOT/(kind+'_capture.py')),'--runtime',str(c.ROOT/'runtime'/kind),'--candidate',str(c.BASE),'--rom',str(rom),'--out',str(folder),'--selector',str(n),'--max-virtual',str(limit),'--timeout',str(timeout),'--cancel-file',str(stop)]
 if kind=='terminal':cmd+=['--terminal']
 q=subprocess.run(cmd,env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,creationflags=c.FLAGS);req(not stop.exists(),'cancelled');req(q.returncode==0,'native capture failed')
def verify_single(folder,kind,row):
 j=load(folder/'summary.json');run=load(folder/'run.json');g=j['source_audit'];part=j['truth_monitor']['partitions'];pc=j['private_capture']
 req(run['summary_valid'] and run['exit_code']==0 and pc['complete'] and not pc['failed'] and g['joint_pb'] and g['stale']==g['cursor_only_pb']==g['state_only_pb']==0 and sum(t[0] for t in g['track_totals'])>0 and all(t[1]==t[2]==0 for t in g['track_totals']) and not any(x[0] for x in part[0]['lanes']) and j['dvd_stream']['nonzero_frames']==0,'native audit mismatch')
 with wave.open(str(folder/'observed.wav'),'rb') as f:req((f.getframerate(),f.getnchannels(),f.getsampwidth())==(32000,2,2),'PCM format');b=f.readframes(f.getnframes())
 if kind=='terminal':
  e=j['terminal_verified'];req(e['all_ended'] and not j['visits'],'terminal not verified');m=[x-pc['first_ax_frame'] for x in e['terminal_frames']]
 else:
  q=j['dma_evidence']['markers'][:7 if kind=='extended' else 4];req(len(q)==(7 if kind=='extended' else 4) and all(x['mapped'] for x in q),'markers not verified');m=[x['ax_frame']-pc['first_ax_frame'] for x in q]
 req(HASH(b)==row['native_pcm_sha256'] and len(b)//4==pc['frames']==row['native_frames'] and m==row['native_marker_or_terminal_offsets'] and pc['first_ax_frame']==row['capture_start_frame'],'native hash/markers differ')
 b2,info=c.decide(b,m,kind,'loop-tags',2);req(HASH(b2)==row['output_pcm_sha256'] and info['type']==row['output_type'] and all(info.get(k)==row.get(k) for k in ('loopstart','loopend','native_cycles_per_tag','full_cycle_equal','each_side_frames')),'baseline decision differs')
 return b,m
def trim_terminal_zeros(b):
 req(len(b)%4==0,'invalid stereo PCM alignment')
 # Only remove complete frames where BOTH channels are digitally zero.
 frames=len(b)//4;end=frames
 while end>0 and b[4*(end-1):4*end]==b'\x00'*4:end-=1
 req(end>0,'silent terminal')
 keep=min(frames,end+8000)
 return b[:keep*4],frames-keep
def export(b,info,row,out,a,stop):
 req(not stop.exists(),'cancelled');req(row['category']=='bgm','BGM only');dest=out/'BGM';dest.mkdir(exist_ok=True);stem=f'{row["selector"]:02d}_{row["key"]}';req(stem.replace('_','').replace('-','').isalnum(),'unsafe name')
 ext='m4a' if a.format=='alac' else a.format;f=dest/(stem+'.'+ext);req(not f.exists(),'would overwrite')
 tags={'title':str(row['title'] or row['key']),'track':str(row['order']),'genre':a.genre,'year':'2009'}
 for k in ('artist','album','composer'):
  if getattr(a,k):tags[k]=getattr(a,k)
 if a.format=='flac' and 'loopstart' in info:tags.update(loopstart=str(info['loopstart']),loopend=str(info['loopend']),looplength=str(info['loopend']-info['loopstart']),native_cycles_per_tag=str(info['native_cycles_per_tag']))
 scratch=out/'private-qa'/'encoding';scratch.mkdir(parents=True,exist_ok=True);unit=Path(tempfile.mkdtemp(prefix=stem+'-',dir=scratch));tmp=unit/('unverified.'+ext);src=unit/'input.wav';dec=unit/'decode.wav';meta=unit/'tags.json'
 with wave.open(str(src),'wb') as z:z.setnchannels(2);z.setsampwidth(2);z.setframerate(32000);z.writeframes(b)
 ff=c.BASE/'tools/ffmpeg.exe';probe=c.BASE/'tools/ffprobe.exe';writer=c.BASE/'tools/metadata-tag/metadata-tag.exe'
 codec={'flac':'flac','wav':'pcm_s16le','mp3':'libmp3lame','alac':'alac'}[a.format]
 cmd=[str(ff),'-nostdin','-v','error','-n','-i',str(src),'-map','0:a:0','-c:a',codec,'-threads','1']
 if a.format=='mp3':cmd+=['-q:a','2','-id3v2_version','3']
 if a.format=='alac':cmd+=['-sample_fmt','s16p','-f','ipod']
 if a.format=='flac':cmd+=['-compression_level',str(a.flac_level)]
 subprocess.run(cmd+[str(tmp)],check=True,creationflags=c.FLAGS)
 meta.write_text(json.dumps({'Tags':tags,'Cover':str(a.cover) if a.cover else None},ensure_ascii=False),encoding='utf8')
 if hasattr(a,'cover_payload'):
  cover,mime=a.cover_payload
  write_tags(str(tmp),tags,cover,mime)
 else:
  subprocess.run([str(writer),str(tmp),str(meta)],check=True,creationflags=c.FLAGS)
 subprocess.run([str(ff),'-nostdin','-v','error','-n','-i',str(tmp),'-map','0:a:0','-c:a','pcm_s16le',str(dec)],check=True,creationflags=c.FLAGS)
 with wave.open(str(dec),'rb') as z:req((z.getframerate(),z.getnchannels(),z.getsampwidth())==(32000,2,2),'decoded sample format');decoded=z.readframes(z.getnframes())
 lossless=a.format!='mp3'
 req(decoded==b if lossless else len(decoded)==len(b),'decoded PCM mismatch' if lossless else 'MP3 decoded length mismatch')
 d=json.loads(subprocess.check_output([str(probe),'-v','error','-show_entries','format_tags:stream=codec_type:stream_disposition=attached_pic','-of','json',str(tmp)],creationflags=c.FLAGS));ts={k.lower():v for k,v in d.get('format',{}).get('tags',{}).items()}
 req(all(((ts.get('year') or ts.get('date')) if k=='year' else ts.get(k))==v for k,v in tags.items()),'metadata readback mismatch');attached=sum(x.get('disposition',{}).get('attached_pic',0) for x in d.get('streams',[]));req(attached==(1 if a.cover else 0),'cover readback mismatch')
 cover_exact=None
 if a.cover and a.cover.suffix.lower() in ('.png','.jpg','.jpeg'):
  packets=json.loads(subprocess.check_output([str(probe),'-v','error','-select_streams','v:0','-show_packets','-show_data_hash','sha256','-show_entries','packet=data_hash','-of','json',str(tmp)],creationflags=c.FLAGS)).get('packets',[])
  cover_exact=len(packets)==1 and packets[0]['data_hash'].lower()=='sha256:'+(HASH(a.cover_payload[0]) if hasattr(a,'cover_payload') else c.sha(a.cover))
  req(cover_exact,'cover bytes mismatch')
 req(not stop.exists(),'cancelled')
 src.unlink();dec.unlink();meta.unlink();tmp.rename(f);unit.rmdir()
 return {**info,'file':f.relative_to(out).as_posix(),'format':a.format,'selector':row['selector'],'category':row['category'],'title':tags['title'],'pcm_sha256':HASH(b),'file_sha256':c.sha(f),'pcm_readback_equal':decoded==b,'decoded_frames_equal':len(decoded)==len(b),'metadata_readback_equal':True,'cover_readback_equal':True,'cover_bytes_exact':cover_exact,'lossless':lossless,'frames':len(b)//4,'embedded_loop_tags':a.format=='flac' and 'loopstart' in info}
def main():
 p=argparse.ArgumentParser();p.add_argument('--rom',type=Path,required=True);p.add_argument('--edition',choices=('WPAJ','WPFJ','WPHJ'));p.add_argument('--out',type=Path,required=True);p.add_argument('--selectors',type=int,nargs='+');p.add_argument('--manifest',type=Path);p.add_argument('--workers',type=int,default=6);p.add_argument('--full-control',action='store_true');p.add_argument('--keep-evidence',action='store_true');p.add_argument('--format',choices=('flac','alac','wav','mp3'),default='flac');p.add_argument('--cover',type=Path);p.add_argument('--mode',choices=('loop-tags','native'),default='loop-tags');p.add_argument('--cycles',type=int,choices=(1,2,3),default=2);p.add_argument('--flac-level',type=int,choices=range(0,9),default=5)
 for k,d in [('artist',''),('album',''),('genre','Soundtrack'),('composer',load(c.ROOT/'verified-native-baseline.json')['tags']['composer'])]:p.add_argument('--'+k,default=d)
 a=p.parse_args();rom=a.rom.resolve();out=a.out.resolve();edition,digest,known=c.check(rom,a.edition);req(not out.exists(),'unused output directory required');req(1<=a.workers<=6,'workers 1..6');req(a.cover is None or (a.cover.is_file() and a.format!='wav'),'cover unsupported or missing')
 if a.cover:a.cover=a.cover.resolve()
 a.cover_payload=(None,'image/png')
 if a.cover:
  # Read the user's original cover once, verify the private snapshot, reuse exact bytes.
  raw=a.cover.read_bytes()
  with tempfile.TemporaryDirectory(prefix='pa-cover-') as td:
   snapshot=Path(td)/('cover'+a.cover.suffix.lower());snapshot.write_bytes(raw)
   subprocess.run([str(c.BASE/'tools/metadata-tag/metadata-tag.exe'),'--validate-cover',str(snapshot)],check=True,creationflags=c.FLAGS)
   a.cover_payload=load_cover(snapshot)
   req(a.cover_payload[0]==raw,'cover snapshot mismatch')
 bpath=c.ROOT/'verified-native-baseline.json';base=load(bpath)
 req(base['replay_validated'] and len(base['entries'])==30 and all(x['dual_control_proven'] and x['lossless_readback_proven'] for x in base['entries']) and base['rom_sha256']==c.LOCK['wad_sha256'] and base['engines']==c.LOCK['engines'] and base['input_schedule_sha256']==c.sha(c.ROOT/'fixed_input_schedule.txt'),'baseline not verified for this revision')
 lock={x['selector']:x for x in base['entries']}
 titles=load(c.BASE/'resources'/'editions'/edition/'titles.json')['entries'];names={x['selector_candidate']:x for x in titles}
 rows=[dict(r,order=names[r['selector']]['order_candidate'],title=names[r['selector']]['kana']) for r in c.CAT if r['category']=='bgm'];rows.sort(key=lambda x:x['order'])
 req(len(rows)==len(lock)==len(names)==30 and {r['selector'] for r in rows}==set(lock)==set(names),'BGM catalog mismatch')
 req(all(names[r['selector']]['sequence_key']==r['key'] for r in rows),'BGM table key mismatch')
 if a.manifest:
  req(a.selectors is None,'choose manifest or selector list');items=load(a.manifest);req(isinstance(items,list) and 1<=len(items)<=len(c.CAT),'invalid title manifest');ids=[i['selector'] for i in items];req(len(set(ids))==len(ids) and all(type(i) is int and i in lock for i in ids),'invalid selector');lookup={i['selector']:i for i in items};rows=[r for r in rows if r['selector'] in lookup]
  for r in rows:
   i=lookup[r['selector']];req(set(i)=={'selector','title','order'} and type(i['order']) is int and 1<=i['order']<=99999 and isinstance(i['title'],str) and len(i['title'])<=512,'invalid title/order');r.update(title=i['title'],order=i['order'])
 elif a.selectors:rows=[r for r in rows if r['selector'] in a.selectors];req(len(rows)==len(set(a.selectors)),'unknown selector')
 req(rows,'no tracks selected')
 cores=available_core_slots();req(cores,'no allowed CPU');fast=[x for x in cores if x['efficiency_class']==cores[0]['efficiency_class']];chosen=fast[1:-1] if len(fast)>=4 else fast[:max(1,len(fast)-1)];num=min(a.workers,len(chosen),len(rows));slots=queue.SimpleQueue()
 for co in chosen[:num]:slots.put(co['slot'])
 cover_bytes=a.cover.stat().st_size if a.cover else 0
 estimated=estimate_space(rows,lock,known,num,a.format,a.mode,a.full_control,a.keep_evidence,cover_bytes)
 free=free_bytes(out);req(free>=estimated,f'Insufficient output space: estimated {estimated/MIB:.0f} MiB, free {free/MIB:.0f} MiB')
 out.mkdir(parents=True);qa=out/'private-qa';qa.mkdir();stop=out/'stop.request';started=time.monotonic();results=[];failed=[];cancelled=[];budget=SpaceBudget(out)
 def capture_one(rom,folder,n,kind,mode,stop,slot):
  with budget.reserve(capture_need(kind)):solo(rom,folder,n,kind,mode,stop,slot)
 atomic(out/'job-settings.json',{'schema':3,'baseline_sha256':c.sha(bpath),'input_schedule_sha256':base['input_schedule_sha256'],'rom_sha256':digest,'edition':edition,'known_storm_baseline':known,'estimated_required_bytes':estimated,'free_at_start_bytes':free,'engines':base['engines'],'format':a.format,'mode':a.mode,'cycles':a.cycles,'workers':num,'full_control':a.full_control,'keep_evidence':a.keep_evidence,'selected':[r['selector'] for r in rows],'cover_sha256':HASH(a.cover_payload[0]) if a.cover else None})
 def task(row):
  n=row['selector'];slot=slots.get()
  if stop.exists():slots.put(slot);return None,{'selector':n,'reason':'cancelled'}
  folder=qa/f'{n:02d}';folder.mkdir();ref=lock[n];kind=ref['engine'];t=time.monotonic()
  try:
   if a.full_control or not known:proof='fresh-independent-pair';pairfolder=folder/'pair';pairfolder.mkdir()
   else:
    try:
     capture_one(rom,folder/'solo',n,kind,'solo',stop,slot);b,m=verify_single(folder/'solo',kind,ref);proof='fresh-solo-exact-to-independent-full-proof';pairfolder=None
    except Exception:
     req(not stop.exists(),'cancelled');pairfolder=folder/'pair-fallback';pairfolder.mkdir();proof='fresh-independent-pair-fallback'
   if pairfolder:
    for side in ('solo','remove'):capture_one(rom,pairfolder/side,n,kind,side,stop,slot)
    c.verify_selector(pairfolder,n);b,m=c.pair(pairfolder,kind)
   # Use actual consecutive PCM and verified marker-derived boundaries. No synthesized/repeated waveform.
   try:output,info=c.decide(b,m,kind,a.mode,a.cycles)
   except RuntimeError as e:
    if kind!='loop' or a.mode!='loop-tags' or str(e)!='unverified join; no inferred output' or pairfolder is None:raise
    extra=folder/'extended-fallback';extra.mkdir()
    for side in ('solo','remove'):capture_one(rom,extra/side,n,'extended',side,stop,slot)
    c.verify_selector(extra,n);b,m=c.pair(extra,'extended');output,info=c.decide(b,m,'extended',a.mode,a.cycles);info['extended_fallback']=True
   # Verify native and full loop decision first; trim only the actual terminal's exact-zero tail.
   info.update(pretrim_pcm_sha256=HASH(output),pretrim_frames=len(output)//4,trimmed_zero_frames=0)
   if kind=='terminal':
    output,removed=trim_terminal_zeros(output)
    info['trimmed_zero_frames']=removed
   with budget.reserve(3*len(output)+cover_bytes+8*MIB):
    result=export(output,info,row,out,a,stop)
   result.update(proof=proof,native_pcm_sha256=HASH(b),native_hash_matches_baseline=(HASH(b)==ref['native_pcm_sha256']) if known else None,wall_seconds=time.monotonic()-t);atomic(folder/'verified-result.json',result)
   if not a.keep_evidence:
    req(c.sha(out/result['file'])==result['file_sha256'],'final file hash mismatch')
    try:prune_generated_capture(folder)
    except OSError:pass # preserve remaining scratch on failure; never touch original evidence
   return result,None
  except Exception as e:
   if stop.exists():return None,{'selector':n,'reason':'cancelled'}
   reason=str(e).replace(str(c.ROOT),'[tool]').replace(str(out),'[output]').replace(str(rom),'[local WAD]');return None,{'selector':n,'reason':'encoder/decoder failed' if isinstance(e,subprocess.CalledProcessError) else reason[:500]}
  finally:slots.put(slot)
 def record(r,f):
  if r:results.append(r);print(f'{r["selector"]}: verified {r["type"]}',flush=True)
  if f:
   if f['reason']=='cancelled':cancelled.append(f['selector'])
   else:failed.append(f);print(f'{f["selector"]}: failed closed ({f["reason"]})',flush=True)
  atomic(out/'job-result.json',{'requested':len(rows),'validated':len(results),'results':results,'failures':failed,'cancelled_selectors':cancelled,'elapsed_seconds':time.monotonic()-started,'edition':edition,'release':False})
 todo=rows
 if not known:
  first,reason=task(rows[0]);record(first,reason)
  if reason:
   for row in rows[1:]:cancelled.append(row['selector'])
   record(None,None)
   return 1
  todo=rows[1:]
 with ThreadPoolExecutor(max_workers=num) as pool:
  for ft in as_completed([pool.submit(task,row) for row in todo]):
   r,f=ft.result();record(r,f)
 return int(bool(failed or cancelled))
if __name__=='__main__':
 try:raise SystemExit(main())
 except RuntimeError as e:
  print('Error: '+str(e),file=sys.stderr,flush=True);raise SystemExit(1)
