// SPDX-License-Identifier: GPL-2.0-or-later
// Sample-index metadata for actual new-voice contributions after loop commands.
#pragma once
#include <array>
#include <cstdio>
#include <unordered_map>
namespace AdventureNoteContribution {
struct Pass { u64 tick=0,frame=0,first=~u64(0),note_tick=0,apply_frame=0,offset=0,count=0; };
struct Track { unsigned count=0; std::array<Pass,4> passes{}; };
struct App { u64 id=0,frame=0; unsigned offset=96; };
inline std::array<Track,32> tracks{};
inline std::unordered_map<u32,App> applications;
inline void Mark(u32 track,u64 tick,u64 frame) {
  if(track>=tracks.size()) return;
  auto& t=tracks[track];
  if(t.count<4) t.passes[t.count++]={tick,frame};
}
inline void Apply(u32 pb,u64 id,u64 frame,unsigned offset) {
  if(offset>=96) return;
  auto& a=applications[pb];
  if(a.id!=id || a.frame!=frame) a={id,frame,offset};
  else if(offset<a.offset) a.offset=offset;
}
template<class M> inline void Observe(const M& m,u32 pb,u64 id,u32 track,u64 tick,u64 frame,
                                       const int* left,const int* right,u64 current) {
  if(track>=tracks.size()) return;
  auto& t=tracks[track]; auto it=applications.find(pb);
  if(!t.count || it==applications.end() || it->second.id!=id || it->second.frame!=current) return;
  auto& p=t.passes[t.count-1]; const auto& a=it->second;
  if(tick<p.tick || frame<p.frame) return;
  for(unsigned i=a.offset;i<96;i++) if(left[i]!=m.left[i] || right[i]!=m.right[i]) {
    u64 at=current+i;
    if(at<p.first) { p.first=at; p.note_tick=tick; p.apply_frame=current; p.offset=a.offset; }
    ++p.count;
    break;
  }
}
inline void Print(std::FILE* f,unsigned count) {
  std::fprintf(f,",\"note_contributions\":{\"scope\":\"First nonzero new-voice delta in the AX mixer before final transforms\",\"tracks\":[");
  for(unsigned i=0;i<count && i<tracks.size();i++) {
    auto& t=tracks[i]; std::fprintf(f,"%s{\"track\":%u,\"passes\":[",i?",":"",i);
    for(unsigned j=0;j<t.count;j++) {
      auto& p=t.passes[j];
      std::fprintf(f,"%s{\"mark_tick\":%llu,\"mark_frame\":%llu,\"observed\":%s,"
        "\"first_contribution_frame\":%llu,\"note_tick\":%llu,\"apply_frame\":%llu,\"apply_offset\":%llu,\"voices\":%llu}",
        j?",":"",(unsigned long long)p.tick,(unsigned long long)p.frame,p.first!=~u64(0)?"true":"false",
        (unsigned long long)p.first,(unsigned long long)p.note_tick,(unsigned long long)p.apply_frame,
        (unsigned long long)p.offset,(unsigned long long)p.count);
    }
    std::fprintf(f,"]}");
  }
  std::fprintf(f,"]}");
}
}
