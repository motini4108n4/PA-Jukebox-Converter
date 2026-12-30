"""Run one isolated, bounded native diagnostic without writing audio."""
import argparse
import ctypes
import hashlib
import json
import os
import subprocess
import time
from pathlib import Path

p=argparse.ArgumentParser()
for name in ("runtime","candidate","rom","out"):
    p.add_argument("--"+name,type=Path,required=True)
p.add_argument("--selector",type=int,required=True)
p.add_argument("--cancel-file",type=Path)
p.add_argument("--max-virtual",type=int,default=520)
p.add_argument("--timeout",type=int,default=360)
p.add_argument("--mute-selected",action="store_true",help="Route selected voices to the diagnostic mute sink.")
p.add_argument("--terminal",action="store_true",help="Allow the two native terminal-path selectors.")
a=p.parse_args()
assert a.selector in (*range(1,30),32) and ((a.selector in (15,16)) == a.terminal) and 85<=a.max_virtual<=1800
runtime,candidate,rom,out=(getattr(a,k).resolve() for k in ("runtime","candidate","rom","out"))
out.mkdir(parents=True,exist_ok=False)
profile=out/"profile"; profile.mkdir()
schedule=out/"input_schedule.txt"; schedule.write_bytes((Path(__file__).resolve().parent/"fixed_input_schedule.txt").read_bytes())
flags=subprocess.CREATE_NO_WINDOW | subprocess.BELOW_NORMAL_PRIORITY_CLASS
romdoc=json.loads(subprocess.check_output([str(candidate/"AdventureExport.exe"),"--identify-edition",str(rom)],creationflags=flags)); assert romdoc["Edition"] in ("WPAJ","WPFJ","WPHJ"), "Unsupported edition"
env={k:v for k,v in os.environ.items() if not k.startswith("ADVENTURE_V")}
env.update(ADVENTURE_V22_OWNED=str(out/"unused.wav"),ADVENTURE_V31_SELECTOR=str(a.selector),
    ADVENTURE_V43_BOUNDARY=str(out/"unused-boundary.csv"),ADVENTURE_V52_PROGRESS=str(out/"progress.txt"),
    ADVENTURE_V52_REPORT=str(out/"summary.json"),ADVENTURE_V52_STOP=str(out/"done.stop"),
    ADVENTURE_V20_DISCOVERY=str(out/"unused-discovery.csv"))
if a.mute_selected:
    env["ADVENTURE_V39_MUTE"]="1"
args=[str(runtime/"DolphinNoGUI.exe"),"-p","headless","-v","Null","-a","HLE","-u",str(profile),
      "-e",str(rom),"--input-script",str(schedule),
      "--song-trace",str(out/"song.csv"),"--scene-trace",str(out/"scene.csv"),
      "-C","Dolphin.Core.EmulationSpeed=0.0","-C","Dolphin.DSP.MuteOnDisabledSpeedLimit=False",
      "--capture",str(out/"unused-mix.wav"),"--capture-seconds","900","--stop-file",str(out/"done.stop")]
kernel=ctypes.WinDLL("kernel32",use_last_error=True)
with (out/"process.log").open("xb") as log:
    proc=subprocess.Popen(args,env=env,stdout=log,stderr=subprocess.STDOUT,creationflags=flags)
    mask,system=ctypes.c_size_t(),ctypes.c_size_t()
    handle=ctypes.c_void_p(int(proc._handle))
    if kernel.GetProcessAffinityMask(handle,ctypes.byref(mask),ctypes.byref(system)) and mask.value:
        bits=[i for i in range(64) if (mask.value>>i)&1]
        slot=int(os.environ.get("TRIAL_CPU_SLOT","0")) % len(bits)
        kernel.SetProcessAffinityMask(handle,ctypes.c_size_t(1<<bits[slot]))
    start=time.monotonic(); virtual=0; reason="process_exit"; telemetry=[]
    try:
        while proc.poll() is None:
            if a.cancel_file and a.cancel_file.is_file(): reason="cancelled"; break
            try:
                telemetry=[int(v) for v in (out/"progress.txt").read_text().split()]
                virtual=max(virtual,telemetry[0]/32000)
            except (OSError,ValueError,IndexError): pass
            if (out/"summary.json").exists(): reason="summary"; break
            if len(telemetry)>=8 and virtual>=90 and (telemetry[3] or not telemetry[4] or not telemetry[5]):
                reason="native_state_failed"; break
            if virtual>=a.max_virtual: reason="virtual_limit"; break
            if time.monotonic()-start>=a.timeout: reason="wall_limit"; break
            time.sleep(.1)
    finally:
        if proc.poll() is None:
            (out/"done.stop").touch(exist_ok=True)
            try: proc.wait(timeout=5 if reason=="cancelled" else 30)
            except subprocess.TimeoutExpired:
                # Only the child started by this job, with its own empty profile. No final output on cancellation.
                proc.terminate()
                try: proc.wait(timeout=5)
                except subprocess.TimeoutExpired: proc.kill(); proc.wait(timeout=5)
assert not (out/"unused.wav").exists() and not (out/"unused-mix.wav").exists(), "Unexpected audio output"
result=dict(selector=a.selector,reason=reason,exit_code=proc.returncode,virtual_seconds=virtual,
    summary_present=(out/"summary.json").exists(),audio_written=(out/"observed.wav").is_file(),final_telemetry=telemetry,
    telemetry_fields=["frame","visits","active","failed","started","track_count","seen_mask","accepted_lists"])
result["selected_muted"]=a.mute_selected
if result["summary_present"]:
    result["summary_valid"]=bool(json.loads((out/"summary.json").read_text(encoding="utf-8"))["visits"])
(out/"run.json").write_text(json.dumps(result,indent=2),encoding="utf-8")
print(json.dumps(result))
raise SystemExit(0 if result.get("summary_valid") and proc.returncode==0 else 1)


