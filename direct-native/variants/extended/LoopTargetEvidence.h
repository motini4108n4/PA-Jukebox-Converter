// SPDX-License-Identifier: GPL-2.0-or-later
// Bounded metadata from actual guest opcode fetches, never note data or PCM.
#pragma once
#include <array>
#include <cstdio>
#include <cstdint>
namespace AdventureLoopTargets {
using U32=std::uint32_t;
using U64=std::uint64_t;
struct Return {
  U32 mark=0,end=0,resume=0;
  U64 mark_tick=0,end_tick=0,resume_tick=0,mark_frame=0,end_frame=0,resume_frame=0;
  bool matched=false;
};
struct Track {
  U32 mark=0,end=0,marks=0,ends=0,returns=0;
  U64 mark_tick=0,end_tick=0,mark_frame=0,end_frame=0;
  std::array<Return,12> observations{};
};
inline std::array<Track,32> tracks{};
inline void Mark(unsigned i,U32 addr,U64 tick,U64 frame) {
  if(i>=tracks.size()) return;
  auto& t=tracks[i]; t.mark=addr; t.mark_tick=tick; t.mark_frame=frame; ++t.marks;
}
inline void End(unsigned i,U32 addr,U64 tick,U64 frame) {
  if(i>=tracks.size()) return;
  auto& t=tracks[i]; t.end=addr; t.end_tick=tick; t.end_frame=frame; ++t.ends;
}
inline void Resume(unsigned i,U32 addr,U64 tick,U64 frame) {
  if(i>=tracks.size()) return;
  auto& t=tracks[i];
  if(t.returns<12) t.observations[t.returns]={t.mark,t.end,addr,t.mark_tick,t.end_tick,tick,
      t.mark_frame,t.end_frame,frame,t.mark && t.end && addr==t.mark+1};
  ++t.returns;
}
inline void Print(std::FILE* f,unsigned count) {
  std::fprintf(f,",\"loop_targets\":{\"scope\":\"Observed guest fetch addresses and returns; frame values are AX counters\",\"tracks\":[");
  for(unsigned i=0;i<count && i<tracks.size();++i) {
    auto& t=tracks[i];
    std::fprintf(f,"%s{\"track\":%u,\"marks\":%u,\"ends\":%u,\"returns\":%u,\"observations\":[",
      i?",":"",i,t.marks,t.ends,t.returns);
    for(unsigned j=0;j<t.returns && j<12;++j) {
      const auto& r=t.observations[j];
      std::fprintf(f,"%s{\"mark\":%u,\"end\":%u,\"resume\":%u,\"matched\":%s,"
        "\"mark_tick\":%llu,\"end_tick\":%llu,\"resume_tick\":%llu,"
        "\"mark_frame\":%llu,\"end_frame\":%llu,\"resume_frame\":%llu}",
        j?",":"",r.mark,r.end,r.resume,r.matched?"true":"false",
        (unsigned long long)r.mark_tick,(unsigned long long)r.end_tick,(unsigned long long)r.resume_tick,
        (unsigned long long)r.mark_frame,(unsigned long long)r.end_frame,(unsigned long long)r.resume_frame);
    }
    std::fprintf(f,"]}");
  }
  std::fprintf(f,"]}");
}
}
