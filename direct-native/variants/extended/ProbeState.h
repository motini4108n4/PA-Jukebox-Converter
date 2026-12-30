// SPDX-License-Identifier: GPL-2.0-or-later
// Included inside AdventureOwnership after frame and track declarations.
// Counts native samples only. No waveform is written to disk.
inline constexpr unsigned probe_window=6720;
inline std::array<std::array<s64,192>,32> probe_block{};
inline std::array<s64,192> probe_aux{};
inline std::array<std::array<s64,probe_window*2>,32> probe_reference{};
inline std::array<s64,probe_window*2> probe_bus_reference{};
inline std::array<u64,12> probe_marks{};
inline unsigned probe_visits=0;
inline bool probe_written=false;
// Bounded in-memory comparison of the actual post-clamp samples. Never exported.
inline constexpr u64 probe_full_limit=8000000;
inline std::array<std::array<s16,2>,probe_full_limit> probe_pcm{};
inline u64 probe_ref_frames=0,probe_cmp_frames=0,probe_diff_samples=0,probe_first_diff=u64(-1);
inline s64 probe_max_diff=0;
inline bool probe_full_overflow=false;
inline constexpr unsigned probe_buckets=251;
// Diagnostic hashes locate differing seconds and tracks. PCM equality is tested separately.
inline std::array<std::array<std::array<u64,34>,probe_buckets>,2> probe_hash{};
inline std::array<u64,2> probe_full_residual{};
inline std::array<s64,2> probe_full_peak{};
inline bool ProbeFullActive() { return probe_visits==2 || probe_visits==3; }
inline bool ProbeWindowActive() {
  return started && active && !probe_written;
}
inline u64 probe_progress=u64(-1);
struct ProbeCounts {
  u64 samples=0, bus_exact=0, owned_exact=0, owned_aux_exact=0, aux_nonzero=0;
  s64 owned_peak=0, owned_aux_peak=0;
  std::array<u64,32> track_exact{};
  std::array<s64,32> track_peak{};
};
inline std::array<ProbeCounts,4> probe_counts{};
#include "ProbeAccounting.h"
struct ProbeAuxGuard {
  const int *l,*r; bool enabled;
  std::array<int,96> before_l{},before_r{};
  unsigned kind;
  ProbeAuxGuard(const int* left,const int* right,unsigned k):l(left),r(right),kind(k),
    enabled(ProbeWindowActive()) {
    if(enabled) { ProbeEnsureBaseline(l,r,kind); std::copy_n(l,96,before_l.begin()); std::copy_n(r,96,before_r.begin()); }
  }
  ~ProbeAuxGuard() {
    if(!enabled) return;
    for(unsigned i=0;i<96;i++) { probe_aux[2*i]+=s64(l[i])-before_l[i]; probe_aux[2*i+1]+=s64(r[i])-before_r[i]; }
    ProbeEndStep(l,r,kind);
  }
};
#include "RenderEventEvidence.h"
#include "FirstPassEvidence.h"
#include "OutputClockEvidence.h"
inline void ProbeMark(const char* kind,u32 track) {
  if(track!=0 || (std::strcmp(kind,"mark") && std::strcmp(kind,"return"))) return;
  if(probe_visits && probe_marks[probe_visits-1]==frame) return;
  if(probe_visits<probe_marks.size()) probe_marks[probe_visits++]=frame;
}
inline void ProbeAdd(u32 track,const int* before_l,const int* before_r,const int* left,const int* right) {
  if(track>=32 || !ProbeWindowActive()) return;
  for(unsigned i=0;i<96;i++) {
    probe_block[track][2*i]+=s64(left[i])-before_l[i];
    probe_block[track][2*i+1]+=s64(right[i])-before_r[i];
  }
}

#include "RawReturnEvidence.h"
// Compare native contributions in memory only.
inline void ProbeOutput(Core::System&,const int*,const int*) {}
inline void ProbeMaster(const int* left,const int* right) {
  if (!Enabled()) return;
  AdventureRawReturn::Observe(left,right,frame);
  const u64 progress=frame/160000;
  if (progress!=probe_progress) {
    probe_progress=progress;
    const char* path=std::getenv("ADVENTURE_V52_PROGRESS");
    if(path) { std::FILE* f=std::fopen(path,"wb"); if(f) {
      std::fprintf(f,"%llu %u %u %u %u %u %u %llu",(unsigned long long)frame,probe_visits,
        unsigned(active),unsigned(failed),unsigned(started),track_count,seen,(unsigned long long)accepted); std::fclose(f); } }
  }
  const bool oneshot=(std::getenv("LOCAL_ONE_SHOT")!=nullptr);
  if (probe_written || (oneshot ? (!terminal_stop_frame || frame<terminal_stop_frame+6720) : (probe_visits<=AdventureDmaEvidence::TargetCycles() || frame<probe_marks[AdventureDmaEvidence::TargetCycles()]+6720))) return;
  probe_written=true;
  const char* path=std::getenv("ADVENTURE_V52_REPORT"); int fd=-1;
  if(path && !_wsopen_s(&fd,UTF8ToWString(path).c_str(),_O_CREAT|_O_EXCL|_O_WRONLY|_O_TEXT,_SH_DENYRW,_S_IREAD|_S_IWRITE)) {
    std::FILE* f=_wfdopen(fd,L"w");
    if(f) {
      std::fprintf(f,"{\"scope\":\"First guest loop return, AX counter only\",\"tracks\":%u,\"visits\":[",track_count);
      for(unsigned v=0;v<probe_visits;v++)
        std::fprintf(f,"%s{\"frame\":%llu}",v?",":"",(unsigned long long)probe_marks[v]);
      std::fprintf(f,"]"); AdventureLoopTargets::Print(f,track_count); AdventureDmaEvidence::Print(f); AdventureNoteContribution::Print(f,track_count); AdventureSequenceClock::Print(f,track_count); AdventureAuxProvenance::Print(f); AdventureRawReturn::Print(f); IntroAudit::Print(f,track_count);
  IntroAudit::PrintVoiceIntro(f,track_count); PrintTruth(f);
  if(oneshot){std::fprintf(f,",\"terminal_verified\":{\"last_terminal_frame\":%llu,\"actual_capture_stop\":%llu,\"all_ended\":true,\"terminal_frames\":[",(unsigned long long)last_terminal_frame,(unsigned long long)terminal_stop_frame);
  for(unsigned tr=0;tr<track_count;tr++)std::fprintf(f,"%s%llu",tr?",":"",(unsigned long long)terminal_frames[tr]);std::fprintf(f,"]}");}
 std::fprintf(f,"}\n"); std::fclose(f);
    } else _close(fd);
  }
}
