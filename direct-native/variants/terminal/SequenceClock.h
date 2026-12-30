// SPDX-License-Identifier: GPL-2.0-or-later
// Read-only snapshots of the guest scheduler's timing fields at loop commands.
#pragma once
#include <array>
#include <cstdio>
namespace AdventureSequenceClock {
struct Point { bool valid=false; u64 ax_frame=0,guest_tick=0; std::array<u32,6> fields{}; };
inline std::array<std::array<Point,3>,32> points{};
inline void Take(Core::System& system,unsigned track,unsigned kind,u64 frame) {
  if(track>=32 || kind>=3 || points[track][kind].valid) return;
  u32 root=system.GetPPCState().gpr[25]; auto& mem=system.GetMemory();
  if((root&3) || !mem.GetPointerForRange(root,0x50)) return;
  auto& p=points[track][kind]; p.valid=true; p.ax_frame=frame; p.guest_tick=system.GetCoreTiming().GetTicks();
  for(unsigned i=0;i<6;i++) p.fields[i]=mem.Read_U32(root+0x38+4*i);
}
inline void Print(std::FILE* f,unsigned count) {
  std::fprintf(f,",\"sequence_clock\":{\"scope\":\"Guest scheduler fields 0x38 through 0x4c at loop commands\",\"tracks\":[");
  for(unsigned i=0;i<count && i<32;++i) {
    std::fprintf(f,"%s{\"track\":%u,\"points\":[",i?",":"",i);
    for(unsigned j=0;j<3;++j) {
      const auto& p=points[i][j];
      std::fprintf(f,"%s{\"valid\":%s,\"ax_frame\":%llu,\"guest_tick\":%llu,\"fields\":[",j?",":"",p.valid?"true":"false",
          (unsigned long long)p.ax_frame,(unsigned long long)p.guest_tick);
      for(unsigned k=0;k<6;k++) std::fprintf(f,"%s%u",k?",":"",p.fields[k]);
      std::fprintf(f,"]}");
    }
    std::fprintf(f,"]}");
  }
  std::fprintf(f,"]}");
}
}
