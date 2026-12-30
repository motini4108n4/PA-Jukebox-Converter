// SPDX-License-Identifier: GPL-2.0-or-later
// Capture the emulated clock around a marker's AX output block.
struct ClockBracket { bool found=false; u64 previous=0,current=0; };
inline std::array<std::array<ClockBracket,4>,32> clock_brackets{};
inline u64 clock_previous=0, clock_pending=u64(-1);
inline void ClockArm() { clock_pending=frame; }
inline void ClockBlock(u64 tick) {
  if(clock_pending==frame) {
    for(unsigned t=0;t<track_count && t<32;t++)
      for(unsigned p=0;p<render_tracks[t].count;p++)
        if(render_tracks[t].passes[p].frame==frame)
          clock_brackets[t][p]={clock_previous!=0,clock_previous,tick};
    clock_pending=u64(-1);
  }
  clock_previous=tick;
}
inline void PrintClockBrackets(std::FILE* f) {
  std::fprintf(f,",\"output_clock\":{\"scope\":\"AX callback clocks; no physical sample alignment assumed\",\"tracks\":[");
  for(unsigned t=0;t<track_count && t<32;t++) {
    std::fprintf(f,"%s{\"track\":%u,\"brackets\":[",t?",":"",t);
    for(unsigned p=0;p<render_tracks[t].count;p++) {
      const auto& b=clock_brackets[t][p];
      std::fprintf(f,"%s{\"found\":%s,\"previous_tick\":%llu,\"current_tick\":%llu}",p?",":"",
        b.found?"true":"false",(unsigned long long)b.previous,(unsigned long long)b.current);
    }
    std::fprintf(f,"]}");
  }
  std::fprintf(f,"]}");
}
