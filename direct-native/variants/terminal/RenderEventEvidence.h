// SPDX-License-Identifier: GPL-2.0-or-later
// Bounded scheduling metadata and output activity only. Never export PCM.
struct RenderEvent {
  u64 tick=0, frame=0, note_tick=0, apply_frame=0;
  u32 offset=0, cursor=0;
  bool present=false, applied=false, running=false;
};
struct RenderTrack { unsigned count=0; std::array<RenderEvent,4> passes{}; };
inline std::array<RenderTrack,32> render_tracks{};
inline std::array<u64,2> render_nonzero{}, render_channels{};
inline std::array<int,2> render_peak{};
inline void RenderMark(const char* kind,u32 track,u64 ticks) {
  if(track>=track_count || track>=32) return;
  auto& t=render_tracks[track];
  const bool first=!std::strcmp(kind,"mark"), ret=!std::strcmp(kind,"return");
  if((!first && !ret) || (t.count==0 && !first) || (t.count>0 && !ret) || t.count>=4) return;
  if(t.count && t.passes[t.count-1].frame==frame) return;
  auto& e=t.passes[t.count++]; e.present=true; e.tick=ticks; e.frame=frame;
}
// Called at the real AX ProcessVoice invocation, after any subframe updates.
// The offset is a processing boundary, not a first audible sample.
inline void RenderApply(u32 track,u64 note_tick,u64 note_frame,u32 cursor,unsigned offset,bool running) {
  if(track>=track_count || track>=32 || offset>=96) return;
  auto& t=render_tracks[track]; if(!t.count) return;
  auto& e=t.passes[t.count-1];
  if(note_tick<e.tick || note_frame<e.frame) return;
  const u64 at=frame+offset;
  if(!e.applied || at<e.apply_frame || (at==e.apply_frame && note_tick<e.note_tick)) {
    e.applied=true; e.note_tick=note_tick; e.apply_frame=at; e.offset=offset; e.cursor=cursor; e.running=running;
  }
}
inline void RenderActivity(unsigned pass,const int* l,const int* r) {
  if(pass>=2) return;
  for(unsigned i=0;i<96;i++) for(int v:{l[i],r[i]}) {
    ++render_channels[pass]; if(v) ++render_nonzero[pass];
    int a=v<0?-v:v; if(a>render_peak[pass]) render_peak[pass]=a;
  }
}
inline void PrintRenderEvidence(std::FILE* f) {
  std::fprintf(f,",\"render_events\":{\"scope\":\"AX application boundary and post-clamp activity; not an acoustic loop proof\","
    "\"channels\":[%llu,%llu],\"nonzero\":[%llu,%llu],\"peak\":[%d,%d],\"tracks\":[",
    (unsigned long long)render_channels[0],(unsigned long long)render_channels[1],
    (unsigned long long)render_nonzero[0],(unsigned long long)render_nonzero[1],render_peak[0],render_peak[1]);
  for(unsigned i=0;i<track_count && i<32;i++) {
    auto& t=render_tracks[i]; std::fprintf(f,"%s{\"track\":%u,\"passes\":[",i?",":"",i);
    for(unsigned p=0;p<t.count;p++) {
      auto& e=t.passes[p];
      std::fprintf(f,"%s{\"mark_tick\":%llu,\"mark_frame\":%llu,\"applied\":%s,\"note_tick\":%llu,"
        "\"apply_frame\":%llu,\"offset\":%u,\"cursor\":%u,\"running\":%s}",p?",":"",
        (unsigned long long)e.tick,(unsigned long long)e.frame,e.applied?"true":"false",
        (unsigned long long)e.note_tick,(unsigned long long)e.apply_frame,e.offset,e.cursor,e.running?"true":"false");
    }
    std::fprintf(f,"]}");
  }
  std::fprintf(f,"]}");
}
