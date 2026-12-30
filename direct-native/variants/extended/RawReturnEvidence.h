// SPDX-License-Identifier: GPL-2.0-or-later
// Bounded, in-memory comparison of native AX contributions. No audio is written.
namespace AdventureRawReturn {
using Samples = std::array<s64,192>;
struct VoiceState {
  u64 hash=0, first_hash=0;
  u32 count=0, pb=0, current=0, end=0, frac=0;
  int yn1=0, yn2=0;
};
struct Row { std::array<Samples,4> lanes{}; VoiceState voice{}; };
struct Difference {
  u64 samples=0, different=0, blocks=0, first=0, last=0, peak=0;
  long double squared=0;
};
inline std::vector<Row> reference;
inline std::array<Difference,4> differences{};
inline VoiceState current_voice{}, first_voice{}, second_voice{};
inline u64 voice_frame=u64(-1), compared=0, gaps=0, accounted_differences=0, unaccounted_differences=0;
inline bool initialized=false, invalid=false, voice_pair=false;
inline u32 target=32;
inline constexpr u64 expected_period=3303360;
inline void Init() {
  if(initialized) return;
  initialized=true;
  const char* p=std::getenv("ADVENTURE_RAW_TRACK");
  if(!p || !*p) { invalid=true; return; }
  char* end=nullptr; unsigned long n=std::strtoul(p,&end,10);
  if(*end || n>=32) { invalid=true; return; }
  target=static_cast<u32>(n);
}
template<class PB> inline void Voice(u32 track,u32 pb,const PB& v,u64 render_hash,u64 frame) {
  Init();
  if(invalid || track!=target || !ProbeWindowActive()) return;
  if(voice_frame!=frame) { voice_frame=frame; current_voice={}; }
  auto& s=current_voice;
  if(!s.count) {
    s.pb=pb; s.first_hash=render_hash;
    s.current=(u32(v.audio_addr.cur_addr_hi)<<16)|v.audio_addr.cur_addr_lo;
    s.end=(u32(v.audio_addr.end_addr_hi)<<16)|v.audio_addr.end_addr_lo;
    s.frac=v.src.cur_addr_frac; s.yn1=v.adpcm.yn1; s.yn2=v.adpcm.yn2;
  }
  ++s.count;
  s.hash^=(render_hash*1099511628211ull)^(u64(pb)*14695981039346656037ull);
}
inline bool Wants(u32 track) { Init(); return !invalid && track==target && ProbeWindowActive(); }
inline Row Current(const int* left,const int* right,u64 frame) {
  Row row;
  row.lanes[0]=probe_block[target];
  row.lanes[1]=probe_aux;
  for(unsigned i=0;i<96;i++) {
    row.lanes[2][2*i]=left[i]; row.lanes[2][2*i+1]=right[i];
  }
  for(unsigned t=0;t<track_count && t<32;t++)
    for(unsigned i=0;i<192;i++) row.lanes[3][i]+=probe_block[t][i];
  if(voice_frame==frame) row.voice=current_voice;
  return row;
}
inline void Observe(const int* left,const int* right,u64 frame) {
  Init();
  if(invalid || !ProbeWindowActive() || !probe_visits || frame<probe_marks[0]) return;
  u64 at=frame-probe_marks[0];
  if(at%96 || at>=2*expected_period) return;
  if(probe_visits>=2 && probe_marks[1]-probe_marks[0]!=expected_period) { invalid=true; return; }
  if(at==0 && reference.empty()) reference.reserve(expected_period/96);
  Row row=Current(left,right,frame);
  if(at<expected_period) {
    if(at/96!=reference.size()) { ++gaps; return; }
    reference.push_back(row); return;
  }
  u64 index=(at-expected_period)/96;
  if(index!=compared || index>=reference.size()) { ++gaps; return; }
  const auto& old=reference[index];
  for(unsigned lane=0;lane<4;lane++) {
    auto& d=differences[lane]; bool changed=false;
    for(unsigned i=0;i<192;i++) {
      s64 delta=row.lanes[lane][i]-old.lanes[lane][i];
      ++d.samples;
      if(!delta) continue;
      u64 mag=delta<0?u64(-delta):u64(delta);
      u64 pos=index*96+i/2;
      if(!d.different) { d.first=pos; if(lane==0) { first_voice=old.voice; second_voice=row.voice; voice_pair=true; } }
      d.last=pos; ++d.different; changed=true;
      if(mag>d.peak) d.peak=mag;
      d.squared+=static_cast<long double>(delta)*delta;
    }
    if(changed) ++d.blocks;
  }
  for(unsigned i=0;i<192;i++) {
    s64 bus=row.lanes[2][i]-old.lanes[2][i];
    s64 aux=row.lanes[1][i]-old.lanes[1][i];
    s64 direct=row.lanes[3][i]-old.lanes[3][i];
    if(bus!=direct+aux) ++unaccounted_differences;
    else if(bus || direct || aux) ++accounted_differences;
  }
  ++compared;
}
inline void PrintVoice(std::FILE* f,const VoiceState& v) {
  std::fprintf(f,"{\"voices\":%u,\"state_hash\":%llu,\"first_voice_hash\":%llu,\"pb\":%u,"
    "\"current\":%u,\"end\":%u,\"frac\":%u,\"yn1\":%d,\"yn2\":%d}",
    v.count,(unsigned long long)v.hash,(unsigned long long)v.first_hash,v.pb,
    v.current,v.end,v.frac,v.yn1,v.yn2);
}
inline void Print(std::FILE* f) {
  bool geometry=probe_visits>=3 && probe_marks[1]==probe_marks[0]+expected_period &&
    probe_marks[2]==probe_marks[1]+expected_period;
  bool complete=!invalid && geometry && !gaps && reference.size()==expected_period/96 && compared==expected_period/96;
  std::fprintf(f,",\"raw_return\":{\"scope\":\"Native AX pre-clamp contributions at block starts; no waveform exported\","
    "\"target_track\":%u,\"period_frames\":%llu,\"complete\":%s,\"geometry\":%s,\"gaps\":%llu,"
    "\"accounted_changed_samples\":%llu,\"unaccounted_samples\":%llu,\"lanes\":[",
    target,(unsigned long long)expected_period,complete?"true":"false",geometry?"true":"false",
    (unsigned long long)gaps,(unsigned long long)accounted_differences,(unsigned long long)unaccounted_differences);
  const char* names[]={"target_track","aux","bus","all_direct_tracks"};
  for(unsigned i=0;i<4;i++) {
    const auto& d=differences[i];
    double rms=d.samples?std::sqrt(double(d.squared/d.samples)):0;
    std::fprintf(f,"%s{\"name\":\"%s\",\"samples\":%llu,\"different\":%llu,\"blocks\":%llu,"
      "\"first_frame\":%llu,\"last_frame\":%llu,\"peak\":%llu,\"rms\":%.9f}",
      i?",":"",names[i],(unsigned long long)d.samples,(unsigned long long)d.different,
      (unsigned long long)d.blocks,(unsigned long long)d.first,(unsigned long long)d.last,
      (unsigned long long)d.peak,rms);
  }
  std::fprintf(f,"],\"first_target_difference_voice_pair\":%s",voice_pair?"true":"false");
  if(voice_pair) { std::fprintf(f,",\"first_voice\":"); PrintVoice(f,first_voice);
    std::fprintf(f,",\"second_voice\":"); PrintVoice(f,second_voice); }
  std::fprintf(f,"}");
}
}
