from pathlib import Path,PurePosixPath
import argparse,hashlib,json,re,shutil,stat,zipfile
p=argparse.ArgumentParser();p.add_argument('--work',type=Path,required=True);p.add_argument('--variant',choices=['terminal','loop','extended'],required=True);a=p.parse_args();r=Path(__file__).resolve().parent;w=a.work.resolve();assert not w.exists();w.mkdir(parents=True);base=w/'native-src';base.mkdir();zpath=r/'corresponding-source'/'Dolphin-base-source.zip';lock=json.loads((r/'source/native/base-source-manifest.json').read_bytes());assert hashlib.sha256(zpath.read_bytes()).hexdigest()==lock['sha256']
with zipfile.ZipFile(zpath) as z:
 assert len(z.namelist())==len(set(z.namelist()))
 for info in z.infolist():
  n=PurePosixPath(info.filename);assert n.parts[0]=='src' and not n.is_absolute() and all(x not in ('','.','..') and '\\' not in x and ':' not in x for x in n.parts) and not stat.S_ISLNK(info.external_attr>>16)
  f=base.joinpath(*n.parts[1:]);f.parent.mkdir(parents=True,exist_ok=True)
  assert not info.is_dir();b=z.read(info);assert hashlib.sha256(b).hexdigest()==lock['files'][n.as_posix()[4:]]['sha256'];f.write_bytes(b)
base_overlay=r/'direct-native/base-overlay'
for f in base_overlay.rglob('*'):
 if f.is_file():q=base/f.relative_to(base_overlay);q.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(f,q)
snap=r/'direct-native/variants'/a.variant;mapping={Path(n).name:n for n in json.loads((r/'direct-native/overlay-paths.json').read_bytes())};headers={f.name for f in snap.glob('*.h')}
for f in snap.iterdir():
 if f.suffix not in ('.h','.cpp'):continue
 q=base/mapping[f.name];q.parent.mkdir(parents=True,exist_ok=True);s=f.read_text(encoding='utf-8-sig')
 if f.suffix=='.cpp':s=re.sub(r'(#\s*include\s*")([^"/\\]+\.h)(")',lambda m:m.group(1)+'AdventureTrial/'+m.group(2)+m.group(3) if m.group(2) in headers else m.group(0),s)
 q.write_text(s,encoding='utf-8')
shutil.copytree(r/'source/native/flac-src',w/'flac-src');print('Pinned source + base delta + relative variant overlay prepared.')
