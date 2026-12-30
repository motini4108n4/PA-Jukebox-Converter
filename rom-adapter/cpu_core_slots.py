# SPDX-License-Identifier: GPL-3.0-or-later
from pathlib import Path
import ctypes,struct,json

def available_core_slots():
 k=ctypes.WinDLL('kernel32',use_last_error=True);q=k.GetSystemCpuSetInformation;q.argtypes=[ctypes.c_void_p,ctypes.c_ulong,ctypes.POINTER(ctypes.c_ulong),ctypes.c_void_p,ctypes.c_ulong];q.restype=ctypes.c_int
 size=ctypes.c_ulong();q(None,0,ctypes.byref(size),None,0);assert size.value>0;b=ctypes.create_string_buffer(size.value);assert q(b,size.value,ctypes.byref(size),None,0)
 ga=k.GetProcessAffinityMask;ga.argtypes=[ctypes.c_void_p,ctypes.POINTER(ctypes.c_size_t),ctypes.POINTER(ctypes.c_size_t)];ga.restype=ctypes.c_int;gcp=k.GetCurrentProcess;gcp.restype=ctypes.c_void_p;mask=ctypes.c_size_t();system=ctypes.c_size_t();assert ga(gcp(),ctypes.byref(mask),ctypes.byref(system));bits=[i for i in range(64) if mask.value>>i&1]
 raw=b.raw;pos=0;cores={}
 while pos<size.value:
  n,t=struct.unpack_from('<II',raw,pos);assert n>=20 and pos+n<=size.value
  if t==0:
   ident,group,logical,core,llc,numa,eff,flags=struct.unpack_from('<IH6B',raw,pos+8)
   if group==0 and logical in bits and not (flags&2 and not flags&4):
    key=(group,core);value={'logical':logical,'core':core,'efficiency_class':eff,'slot':bits.index(logical),'group':group,'parked':bool(flags&1)};
    if key not in cores or logical<cores[key]['logical']:cores[key]=value
  pos+=n
 return sorted(cores.values(),key=lambda x:(-x['efficiency_class'],x['logical']))
if __name__=='__main__':print(json.dumps(available_core_slots()))

