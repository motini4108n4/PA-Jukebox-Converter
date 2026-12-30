// SPDX-License-Identifier: GPL-2.0-or-later
// Metadata only. Counts refer to native AX processing blocks, not PCM samples.
namespace IntroAudit {
struct Track {
  bool seen=false, note=false, allocated=false, processed=false, accepted=false, rejected=false;
  u64 seen_frame=0, note_frame=0, allocated_frame=0, processed_frame=0;
  u64 accepted_frame=0, rejected_frame=0, accepted_blocks=0, rejected_blocks=0;
};
inline std::array<Track,32> tracks{};
// Independent truth ledger for true NoteInfo.track, not the last track for a channel.
// Counts distinct confirmed premark allocations and their first measured nonzero delta.
struct VoiceIntro { bool marked=false; u64 mark_tick=0, allocations=0, mixed=0, first_note_frame=~u64(0),first_mix_frame=~u64(0); };
inline std::array<VoiceIntro,32> voice_intro{};
inline void VoiceIntroMark(u32 track,u64 tick) {
  if(track<32 && !voice_intro[track].marked) { voice_intro[track].marked=true; voice_intro[track].mark_tick=tick; }
}
inline bool Premark(u32 tr,u64 tick) {
  return tr<32 && (!voice_intro[tr].marked || tick<voice_intro[tr].mark_tick);
}
inline void VoiceIntroAlloc(u32 tr,u64 tick,u64 f) {
  if(Premark(tr,tick)) { auto& q=voice_intro[tr]; ++q.allocations; if(f<q.first_note_frame) q.first_note_frame=f; }
}
inline void VoiceIntroMixed(u32 tr,u64 tick,u64 f) {
  if(Premark(tr,tick)) { auto& q=voice_intro[tr]; ++q.mixed; if(f<q.first_mix_frame) q.first_mix_frame=f; }
}
inline void PrintVoiceIntro(std::FILE* out,u32 count) {
  std::fprintf(out,",\"preloop_true_track_contributions\":[");
  for(u32 i=0;i<count && i<32;++i) {
    const auto& t=voice_intro[i];
    std::fprintf(out,"%s{\"track\":%u,\"allocations\":%llu,\"first_nonzero_contributions\":%llu,\"first_note_frame\":%llu,\"first_mix_frame\":%llu,\"mark_tick\":%llu}",i?",":"",i,
      (unsigned long long)t.allocations,(unsigned long long)t.mixed,(unsigned long long)(t.allocations?t.first_note_frame:0),
      (unsigned long long)(t.mixed?t.first_mix_frame:0),(unsigned long long)t.mark_tick);
  }
  std::fprintf(out,"]");
}

inline void Seen(u32 i,u64 frame) {
  if(i<32 && !tracks[i].seen) { tracks[i].seen=true; tracks[i].seen_frame=frame; }
}
inline void Note(u32 i,u64 frame) {
  if(i<32 && !tracks[i].note) { tracks[i].note=true; tracks[i].note_frame=frame; }
}
inline void Alloc(u32 i,u64 frame) {
  if(i<32 && !tracks[i].allocated) { tracks[i].allocated=true; tracks[i].allocated_frame=frame; }
}
inline void Process(u32 i,u64 frame,bool ok) {
  if(i>=32) return;
  auto& t=tracks[i];
  if(!t.processed) { t.processed=true; t.processed_frame=frame; }
  if(ok) {
    if(!t.accepted) { t.accepted=true; t.accepted_frame=frame; }
    ++t.accepted_blocks;
  } else {
    if(!t.rejected) { t.rejected=true; t.rejected_frame=frame; }
    ++t.rejected_blocks;
  }
}
inline void Print(std::FILE* f,u32 count) {
  std::fprintf(f,",\"intro_audit\":{\"scope\":\"Native selected-channel PB observations; blocks, not sample accuracy\",\"tracks\":[");
  for(u32 i=0;i<count && i<32;i++) {
    const auto& t=tracks[i];
    std::fprintf(f,"%s{\"track\":%u,\"seen\":%s,\"seen_frame\":%llu,\"note\":%s,\"note_frame\":%llu,"
      "\"allocated\":%s,\"allocated_frame\":%llu,\"processed\":%s,\"processed_frame\":%llu,"
      "\"accepted\":%s,\"accepted_frame\":%llu,\"rejected\":%s,\"rejected_frame\":%llu,"
      "\"accepted_blocks\":%llu,\"rejected_blocks\":%llu}",
      i?",":"",i,t.seen?"true":"false",(unsigned long long)t.seen_frame,
      t.note?"true":"false",(unsigned long long)t.note_frame,t.allocated?"true":"false",
      (unsigned long long)t.allocated_frame,t.processed?"true":"false",(unsigned long long)t.processed_frame,
      t.accepted?"true":"false",(unsigned long long)t.accepted_frame,t.rejected?"true":"false",
      (unsigned long long)t.rejected_frame,(unsigned long long)t.accepted_blocks,(unsigned long long)t.rejected_blocks);
  }
  std::fprintf(f,"]}");
}
}
