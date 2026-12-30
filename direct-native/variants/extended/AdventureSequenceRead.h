// SPDX-License-Identifier: GPL-2.0-or-later
#pragma once
#ifdef _WIN32
#include <algorithm>
#include <chrono>
#include <array>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <fcntl.h>
#include <io.h>
#include <share.h>
#include <sys/stat.h>
#include "Common/CommonTypes.h"
#include "Common/StringUtil.h"
#include "Core/CoreTiming.h"
#include "Core/HW/Memmap.h"
#include "Core/PowerPC/PowerPC.h"
#include "Core/System.h"
#include "AdventureOwnership.h"

// Observe guest reads of one previously located sequence. Emit control-byte
// candidates and cursor reversals only, never note streams or PCM.
namespace AdventureSequenceRead
{
struct Track { u32 first=0, end=0, previous=0; };
inline std::array<Track, 64> tracks{};
inline size_t count=0;
inline u32 expected=0;
inline std::FILE* log=nullptr;
inline u64 reads=0, events=0;
inline bool armed=false;
struct CloseLog {
  ~CloseLog() {
    if (log) {
      std::fprintf(log,"summary,0,0,0,0,0,0,0,0,0,0,0,%llu,%llu\n",
        static_cast<unsigned long long>(reads),static_cast<unsigned long long>(events));
      std::fclose(log);
    }
  }
};
inline CloseLog close_log;
inline bool Range(u32& first,u32& last)
{
  const char* a=std::getenv("ADVENTURE_V20_WATCH_START");
  const char* b=std::getenv("ADVENTURE_V20_WATCH_END");
  const char* c=std::getenv("ADVENTURE_V20_EXPECT_BASE");
  if (!a || !b || !c || !std::getenv("ADVENTURE_V20_READ_LOG")) return false;
  char *x=nullptr,*y=nullptr,*z=nullptr;
  unsigned long aa=std::strtoul(a,&x,16), bb=std::strtoul(b,&y,16), cc=std::strtoul(c,&z,16);
  if (*x || *y || *z || aa<0x90000000 || bb>=0x94000000 || bb<=aa || bb-aa>0x100000 ||
      cc<0x90000000 || cc>aa) return false;
  first=static_cast<u32>(aa); last=static_cast<u32>(bb); expected=static_cast<u32>(cc);
  return true;
}
inline void Arm(u32 base)
{
  if (armed || !expected || base!=expected) return;
  const char* path=std::getenv("ADVENTURE_V20_READ_LOG");
  if (!path) return;
  int fd=-1;
  if (_wsopen_s(&fd,UTF8ToWString(path).c_str(),_O_CREAT|_O_EXCL|_O_WRONLY|_O_TEXT,
                _SH_DENYRW,_S_IREAD|_S_IWRITE)) return;
  log=_wfdopen(fd,L"w"); if (!log) { _close(fd); return; }
  std::fprintf(log,"kind,ticks,track,pc,address,previous,size,marker,lr,r3,r4,r5,reads,events,host_ns\n");
  armed=true;
}
inline void AddTrack(u32 base,u32 index,u32 first,u32 end)
{
  if (armed && base==expected && index<tracks.size() && end>first)
  { tracks[index]={first,end,0}; count=std::max(count,size_t(index+1)); }
}
inline void Observe(Core::System& system,u32 pc,u32 addr,size_t size)
{
  if (!armed || !log || events>=100000) return;
  for (size_t i=0;i<count;i++)
  {
    auto& t=tracks[i];
    if (addr<t.first || addr>=t.end) continue;
    reads++;
    const u8* p=system.GetMemory().GetPointerForRange(addr,1);
    if (!p) return;
    bool reverse=t.previous && addr<t.previous;
    bool marker=size==1 && (*p==0x98 || *p==0x99);
    static std::array<u32,64> loop_targets{};
    static std::array<bool,64> awaiting_return{};
    // The 0x98 handler returns the saved pointer to the opcode fetch loop.
    // Observe the next opcode fetch at the exact 0x99 continuation address.
    if (pc==0x8031D42C && size==1 && awaiting_return[i] && addr==loop_targets[i])
    {
      const auto& cpu=system.GetPPCState();
      AdventureOwnership::Jump(system,i,cpu.gpr[26],cpu.gpr[27]);
      awaiting_return[i]=false;
    }
    if (marker && pc==0x8031D42C && size==1)
    {
      static std::array<std::array<unsigned,2>,64> samples{};
      const auto& cpu=system.GetPPCState();
      const unsigned which=(*p==0x98)?1:0;
      if (*p==0x99) { loop_targets[i]=addr+1; awaiting_return[i]=false; }
      else awaiting_return[i]=true;
      if (samples[i][which]++ < 3) AdventureOwnership::TrackState(system,i,cpu.gpr[26],cpu.gpr[27]);
    }
    if (reverse || marker)
    {
      const auto& cpu=system.GetPPCState();
      const char* kind=reverse?"backward":(*p==0x99?"candidate_99":"candidate_98");
      const auto ns=std::chrono::duration_cast<std::chrono::nanoseconds>(
          std::chrono::steady_clock::now().time_since_epoch()).count();
      std::fprintf(log,"%s,%llu,%zu,%08X,%08X,%08X,%zu,%02X,%08X,%08X,%08X,%08X,%llu,%llu,%lld\n",
        kind,static_cast<unsigned long long>(system.GetCoreTiming().GetTicks()),i,pc,addr,t.previous,size,
        marker?unsigned(*p):0,cpu.spr[SPR_LR],cpu.gpr[3],cpu.gpr[4],cpu.gpr[5],
        static_cast<unsigned long long>(reads),static_cast<unsigned long long>(++events),
        static_cast<long long>(ns));
      if (!(events%256)) std::fflush(log);
    }
    t.previous=addr;
    return;
  }
}
}
#endif
