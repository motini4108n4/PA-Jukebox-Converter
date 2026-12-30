from array import array
def compare(x,a,b):
 # seek the same CONTIGUOUS 250ms each side of both event returns within 12ms phase uncertainty;
 # the audio at output is neither rate-corrected nor crossfaded.
 rates=(8000,3200,1600,320,96); radius=384
 for n in rates:
  if min(a,b)<radius+n or (b+n)*4>len(x):continue
  target=x[(b-n)*4:(b+n)*4]; search=x[(a-n-radius)*4:(a+n+radius)*4]
  j=-1;candidates=[]
  while (j:=search.find(target,j+1))>=0:
   if j%4==0:candidates.append(j//4-radius)
  if candidates:
   lead=x[(b-n)*4:b*4]; tail=x[b*4:(b+n)*4]
   return {'half_window_frames':n,'shift_frames':min(candidates,key=abs),'distinct_alignments':len(candidates),'both_audible':any(lead) and any(tail),'audible_unique':len(candidates)==1 and any(lead) and any(tail)}
 return {'half_window_frames':0,'shift_frames':None,'distinct_alignments':0,'both_audible':False,'audible_unique':False}
def find_one(b,m):
 hw=4800  # 150 ms EACH SIDE
 step=1600  # every 50 ms; select first actually verified
 # Prefer a phase near an actual return, then same-phase points in the piece.
 for off in range(0,max(m[1]-m[0],m[2]-m[1])+1,step):
  for i in (0,1):
   lo,hi,end=m[i:i+3];u=lo+off;v=hi+off
   if u<hw or u+hw>=hi or v+hw>=end:continue
   # Equal index first. If lattice quantization differs, allow up to one 3ms native block
   # and mention this explicitly; require uniqueness in a 2s window and non-degenerate signal.
   sig=b[(v-hw)*4:(v+hw)*4]
   if sig[:32]==sig[4:36] and sig[-36:-4]==sig[-32:]:continue
   wlo=max(0,u-hw-96);plot=b[wlo*4:(u+hw+96)*4];ix=plot.find(sig)
   if ix<0 or ix%4 or plot.find(sig,ix+1)>=0:continue
   uact=wlo+ix//4+hw
   if uact<=0 or uact>=hi or abs(uact-u)>96:continue
   wide=b[max(0,(u-hw-32000))*4:min(len(b),(u+hw+32000)*4)]
   j=wide.find(sig)
   if j<0 or wide.find(sig,j+1)>=0:continue
   xs=array('h');xs.frombytes(sig)
   # Two-channel, clearly variable content on each side (no silent or pure DC joins).
   good=True
   for side in (xs[:hw*2],xs[hw*2:]):
    for ch in (0,1):
     y=side[ch::2]
     if len(set(y))<128 or max(y)-min(y)<1024:good=False;break
   if not good:continue
   assert b[(uact-hw)*4:(uact+hw)*4]==b[(v-hw)*4:(v+hw)*4]
   return dict(native_pass=i+1,align_offset_frames=off,phase_correction_frames=uact-u,start=uact,end=v,verified_window_each_side=hw)
 return None
def match(b,m):
 h=4800;N=len(m)-1
 for k in range(1,N):
  # Earliest usable phase across all possible returns with the same number of genuine cycles.
  for off in range(0,max(m[i+1]-m[i] for i in range(N)),960):
   for i in range(N-k):
    j=i+k;u=m[i]+off;v=m[j]+off
    if u<5000 or u+h>=m[i+1] or v+h>=m[j+1]:continue
    sig=b[(v-h)*4:(v+h)*4]
    if sig[:32]==sig[4:36] and sig[-36:-4]==sig[-32:]:continue
    start=(u-h-96)*4;win=b[start:(u+h+96)*4];q=win.find(sig)
    if q<0 or q%4 or win.find(sig,q+1)>=0:continue
    centre=start//4+q//4+h
    if centre<m[i] or centre+h>=m[i+1] or abs(centre-u)>96:continue
    wide=b[max(0,centre-h-32000)*4:(centre+h+32000)*4]
    q=wide.find(sig)
    if q<0 or wide.find(sig,q+1)>=0:continue
    xs=array('h');xs.frombytes(sig)
    if any(len(set(y))<128 or max(y)-min(y)<1024 for y in (xs[:2*h:2],xs[1:2*h:2],xs[2*h::2],xs[2*h+1::2])):continue
    assert b[(centre-h)*4:(centre+h)*4]==sig
    return dict(start=centre,end=v,phase_shift_frames=centre-u,offset_from_native_marker=off,native_start_pass=i+1,native_end_pass=j+1,native_cycles_per_tag=k,each_side_exact_frames=h)
