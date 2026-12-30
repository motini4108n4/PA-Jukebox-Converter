// SPDX-License-Identifier: GPL-2.0-or-later

// Experimental, opt-in separation of voices during normal WPAJ playback.

#pragma once

#ifdef _WIN32

#include <cstdio>

#include <array>

#include <algorithm>

#include <cstring>

#include <cstdlib>

#include <windows.h>

#include <bcrypt.h>

#pragma comment(lib,"bcrypt.lib")

#include "SequenceIdentity.h"

#include <unordered_map>

#include <unordered_set>

#include <fcntl.h>

#include <io.h>

#include <share.h>

#include <sys/stat.h>

#include "Common/StringUtil.h"

#include "Core/CoreTiming.h"

#include "Core/HW/Memmap.h"

#include "Core/PowerPC/PowerPC.h"

#include "Core/System.h"

#include "ProbeNoAudio.h"



// Shared read-only DMA diagnostic.

#include "DmaEvidence.h"

#include "LoopTargetEvidence.h"

#include "NoteContributionEvidence.h"

#include "SequenceClock.h"

#include "AuxProvenance.h"

namespace AdventureOwnership

{

inline errno_t ProbeNullOpen(int* fd,const wchar_t*,int,int,int) {

  return _wsopen_s(fd,L"NUL",_O_WRONLY|_O_TEXT,_SH_DENYNO,_S_IREAD|_S_IWRITE);

}



inline bool Enabled() { static const bool value=std::getenv("ADVENTURE_V22_OWNED")!=nullptr; return value; }

inline std::array<unsigned long long,32> matching_cursor{},extra_cursor{},missing_cursor{},track_voice_count{};

inline unsigned long long unknown_alloc=0, stale_candidate=0, joint_pb=0, cursor_only_pb=0, state_only_pb=0;

inline int CurrentSourceTrack=-1; inline u32 SourceChannel=0; inline u64 SourceTick=0;

inline std::unordered_map<u32,std::pair<u32,unsigned>> src_voices;

inline std::unordered_map<u32,unsigned> src_pbs;

inline int TruthMode() { static const int mode=[](){ const auto* s=std::getenv("LOCAL_TRUTH_MODE"); return !s ? 0 : !std::strcmp(s,"stock") ? 1 : !std::strcmp(s,"remove") ? 2 : !std::strcmp(s,"solo") ? 3 : 0; }(); return mode; }

inline unsigned long long counted[2]{}, changed[2][12]{}, first_changed[2][12]{}, last_changed[2][12]{};

inline void PrintTruth(std::FILE* f) {

 std::fprintf(f,",\"source_audit\":{\"unknown_allocations\":%llu,\"stale\":%llu,\"joint_pb\":%llu,\"cursor_only_pb\":%llu,\"state_only_pb\":%llu,\"track_totals\":[",unknown_alloc,stale_candidate,joint_pb,cursor_only_pb,state_only_pb);

 for(unsigned i=0;i<32;i++)std::fprintf(f,"%s[%llu,%llu,%llu,%llu]",i?",":"",matching_cursor[i],extra_cursor[i],missing_cursor[i],track_voice_count[i]);std::fprintf(f,"]}");



  std::fprintf(f,",\"truth_monitor\":{\"mode\":%d,\"partitions\":[",TruthMode());

  for(int g=0;g<2;g++){

    std::fprintf(f,"%s{\"owner\":%s,\"pb_blocks_observed\":%llu,\"lanes\":[",g?",":"",g?"true":"false",counted[g]);

    for(int i=0;i<12;i++) std::fprintf(f,"%s[%llu,%llu,%llu]",i?",":"",changed[g][i],first_changed[g][i],last_changed[g][i]);

    std::fprintf(f,"]}"); }

  std::fprintf(f,"]}");

}

inline bool initialized=false, failed=false, active=false, started=false;

inline u32 handle=0, seen=0;

inline u64 frame=0, lists=0, accepted=0;

inline std::FILE* log=nullptr;

inline std::FILE* inputs=nullptr;

inline std::FILE* events=nullptr;

inline std::FILE* details=nullptr;

inline std::FILE* notes=nullptr;

inline std::FILE* clock_log=nullptr;

inline std::FILE* apply_log=nullptr;

inline std::FILE* boundary_log=nullptr;

inline u64 boundary_until=0;

inline bool boundary_armed=false;

inline std::unordered_map<u32,u32> boundary_tracks;

inline std::array<u32,32> track_states{};

inline std::array<u32,32> track_first{},track_end{},loop_target{};

inline std::array<bool,32> awaiting{}, terminal_seen{};

inline u32 track_count=0, full_mask=0;

inline std::array<u64,32> terminal_frames{}; inline u64 last_terminal_frame=0,terminal_stop_frame=0;

inline bool Partial() { static const bool value=std::getenv("ADVENTURE_INTRO_PARTIAL")!=nullptr; return value; }

inline std::unordered_map<u32,u32> observed_selected_by_pb;

#include "IntroAudit.h"

#include "ProbeState.h"

inline u64 next_scan_frame=0;

inline unsigned scan_attempts=0;

inline bool opcode_scan=false;

inline std::FILE* scan_log=nullptr;

inline const SequenceIdentity* Identity(int index)

{

  for (const auto& item:sequence_identities) if (int(item.index)==index) return &item;

  return nullptr;

}

inline int ParseSelectedIndex()

{

  const char* p=std::getenv("ADVENTURE_V31_SELECTOR");

  if (!p || *p<'0' || *p>'9') return -1;

  char* end=nullptr;

  const long v=std::strtol(p,&end,10);

  return end && !*end && v>0 && v<48 && Identity(int(v)) ? int(v) : -1;

}

inline int SelectedIndex(){static const int value=ParseSelectedIndex();return value;}

inline bool MatchesIdentity(const u8* data,u32 size,const SequenceIdentity& id)

{

  BCRYPT_ALG_HANDLE algorithm=nullptr;

  if (BCryptOpenAlgorithmProvider(&algorithm,BCRYPT_SHA256_ALGORITHM,nullptr,0)<0) return false;

  unsigned char hash[32]{};

  const auto status=BCryptHash(algorithm,nullptr,0,const_cast<PUCHAR>(data),size,hash,sizeof(hash));

  BCryptCloseAlgorithmProvider(algorithm,0);

  if (status<0) return false;

  constexpr char hex[]="0123456789abcdef";

  char text[65]{};

  for (unsigned i=0;i<32;++i) { text[2*i]=hex[hash[i]>>4]; text[2*i+1]=hex[hash[i]&15]; }

  return !std::strcmp(text,id.sha256);

}

struct NoteInfo { u64 tick=0, frame=0, id=0; u32 track=0, channel=0, cursor=0; };

inline NoteInfo current_note{};

inline bool current_note_valid=false;

inline u64 note_id=0;

inline std::unordered_map<u32,NoteInfo> pending_voice;

inline std::unordered_map<u32,u32> pending_pb;

inline std::unordered_map<u32,u32> confirmed_voice;

inline std::unordered_set<u32> channels, allowed;

inline std::unordered_map<u32,u32> owner_by_pb;

struct VoiceState { u32 end=0, current=0, channel=0; };

inline std::unordered_map<u32,VoiceState> voice_state;

inline u32 Be32(const u8* p) { return (u32(p[0])<<24)|(u32(p[1])<<16)|(u32(p[2])<<8)|p[3]; }

inline void Init()

{

  if (initialized || !Enabled()) return;

  initialized=true;

  const char* path=std::getenv("ADVENTURE_V22_OWNED");

  if (!path || !AdventureAXPcm::Configure(path)) { failed=true; return; }

  int fd=-1;

  const auto lp=UTF8ToWString(std::string(path)+".ownership.csv");

  if (ProbeNullOpen(&fd,lp.c_str(),_O_CREAT|_O_EXCL|_O_WRONLY|_O_TEXT,_SH_DENYRW,_S_IREAD|_S_IWRITE))

  { failed=true; return; }

  log=_wfdopen(fd,L"w");

  if (!log) { _close(fd); failed=true; return; }

  std::fprintf(log,"ticks,frame,active,seen_mask,channels,allowed_pbs\n");

  int in_fd=-1;

  const auto in_path=UTF8ToWString(std::string(path)+".inputs.csv");

  if (ProbeNullOpen(&in_fd,in_path.c_str(),_O_CREAT|_O_EXCL|_O_WRONLY|_O_TEXT,_SH_DENYRW,_S_IREAD|_S_IWRITE))

  { failed=true; return; }

  inputs=_wfdopen(in_fd,L"w");

  if (!inputs) { _close(in_fd); failed=true; return; }

  std::fprintf(inputs,"frame,kind,address,bytes,nonzero\n");

  int event_fd=-1;

  const auto event_path=UTF8ToWString(std::string(path)+".events.csv");

  if (ProbeNullOpen(&event_fd,event_path.c_str(),_O_CREAT|_O_EXCL|_O_WRONLY|_O_TEXT,_SH_DENYRW,_S_IREAD|_S_IWRITE))

  { failed=true; return; }

  events=_wfdopen(event_fd,L"w");

  if (!events) { _close(event_fd); failed=true; return; }

  std::fprintf(events,"kind,ticks,frame,list,track,channel,pb,end,current\n");

  int detail_fd=-1;

  const auto detail_path=UTF8ToWString(std::string(path)+".details.csv");

  if (ProbeNullOpen(&detail_fd,detail_path.c_str(),_O_CREAT|_O_EXCL|_O_WRONLY|_O_TEXT,_SH_DENYRW,_S_IREAD|_S_IWRITE))

  { failed=true; return; }

  details=_wfdopen(detail_fd,L"w");

  if (!details) { _close(detail_fd); failed=true; return; }

  std::fprintf(details,"kind,frame,channel,pb,slot,first,last,peak,nonzero,value,delta\n");

  int note_fd=-1;

  const auto note_path=UTF8ToWString(std::string(path)+".notes.csv");

  if (ProbeNullOpen(&note_fd,note_path.c_str(),_O_CREAT|_O_EXCL|_O_WRONLY|_O_TEXT,_SH_DENYRW,_S_IREAD|_S_IWRITE))

  { failed=true; return; }

  notes=_wfdopen(note_fd,L"w");

  if (!notes) { _close(note_fd); failed=true; return; }

  std::fprintf(notes,"kind,id,track,channel,cursor,note_tick,note_frame,voice,pb,mix_frame\n");

  int scan_fd=-1;

  const auto scan_path=UTF8ToWString(std::string(path)+".resident.csv");

  if (ProbeNullOpen(&scan_fd,scan_path.c_str(),_O_CREAT|_O_EXCL|_O_WRONLY|_O_TEXT,_SH_DENYRW,_S_IREAD|_S_IWRITE))

  { failed=true; return; }

  scan_log=_wfdopen(scan_fd,L"w");

  if (!scan_log) { _close(scan_fd); failed=true; return; }

  std::fprintf(scan_log,"attempt,frame,status,address,size,name\n");

  int clock_fd=-1;

  const auto clock_path=UTF8ToWString(std::string(path)+".clock.csv");

  if (ProbeNullOpen(&clock_fd,clock_path.c_str(),_O_CREAT|_O_EXCL|_O_WRONLY|_O_TEXT,_SH_DENYRW,_S_IREAD|_S_IWRITE))

    { failed=true; return; }

  clock_log=_wfdopen(clock_fd,L"w");

  if (!clock_log) { _close(clock_fd); failed=true; return; }

  std::fprintf(clock_log,"kind,ticks,frame,track,address\n");

  int apply_fd=-1;

  const auto apply_path=UTF8ToWString(std::string(path)+".apply.csv");

  if (ProbeNullOpen(&apply_fd,apply_path.c_str(),_O_CREAT|_O_EXCL|_O_WRONLY|_O_TEXT,_SH_DENYRW,_S_IREAD|_S_IWRITE))

    { failed=true; return; }

  apply_log=_wfdopen(apply_fd,L"w");

  if (!apply_log) { _close(apply_fd); failed=true; return; }

  std::fprintf(apply_log,"id,track,cursor,note_tick,note_frame,voice,pb,block,offset,running\n");

  if (const char* path=std::getenv("ADVENTURE_V43_BOUNDARY")) {

    int fd=-1;

    if (ProbeNullOpen(&fd,UTF8ToWString(path).c_str(),_O_CREAT|_O_EXCL|_O_WRONLY|_O_TEXT,

                  _SH_DENYRW,_S_IREAD|_S_IWRITE)) { failed=true; return; }

    boundary_log=_wfdopen(fd,L"w");

    if (!boundary_log) { _close(fd); failed=true; return; }

    std::fprintf(boundary_log,"kind,frame,lists,track,channel,pb,offset,accepted,running,cur,end,frac,yn1,yn2,value\n");

  }

}

// Audit possible non-PB inputs to the AX mixer. Values are never exported.

inline void Input(Core::System& system,const char* kind,u32 address,size_t size)

{

  if (!Enabled() || !active || seen!=full_mask || !inputs) return;

  const u8* p=system.GetMemory().GetPointerForRange(address,size);

  if (!p) { failed=true; return; }

  bool nonzero=false;

  for (size_t i=0;i<size;i++) if (p[i]) { nonzero=true; break; }

  if (std::fprintf(inputs,"%llu,%s,%08X,%zu,%u\n",static_cast<unsigned long long>(frame),

                   kind,address,size,unsigned(nonzero))<0) failed=true;

}

inline void SetupInput(Core::System& system,u32 address)

{

  if (!Enabled() || !active || seen!=full_mask || !inputs) return;

  const u8* p=system.GetMemory().GetPointerForRange(address,120);

  if (!p) { failed=true; return; }

  // InitMixingBuffers ignores the delta when the initial value is zero.

  bool main=false,aux=false;

  for (size_t i=0;i<20;i++)

  {

    bool nonzero=p[6*i] || p[6*i+1] || p[6*i+2] || p[6*i+3];

    if (i<3) {

      main |= nonzero;

      if (nonzero && details) {

        const s32 value=s32(Be32(p+6*i));

        const s16 delta=s16((u16(p[6*i+4])<<8)|p[6*i+5]);

        if (std::fprintf(details,"init_main,%llu,0,0,%zu,0,0,0,0,%d,%d\n",

              static_cast<unsigned long long>(frame),i,int(value),int(delta))<0) failed=true;

      }

    } else aux |= nonzero;

  }

  std::fprintf(inputs,"%llu,setup_main,%08X,120,%u\n",static_cast<unsigned long long>(frame),address,unsigned(main));

  std::fprintf(inputs,"%llu,setup_aux,%08X,120,%u\n",static_cast<unsigned long long>(frame),address,unsigned(aux));

}

inline bool menu_target_requested=false;

inline void ObserveDispatch(Core::System& system)

{

  if (!Enabled()) return;

  Init();

  const auto& cpu=system.GetPPCState();

  if (cpu.pc==0x80052e60 && menu_target_requested && SelectedIndex()>=0 && cpu.gpr[30]==u32(SelectedIndex()*4))

  {

    // Only one known sys_menu instance is supported. A restart fails closed.

    if (started) { active=false; allowed.clear(); failed=true; return; }

    started=true; active=true; handle=cpu.gpr[3]; seen=0; channels.clear(); allowed.clear();

  }

  else if (cpu.pc==0x80052eb8)

  {

    const u64 slot=u64(cpu.gpr[31])+12;

    auto& mem=system.GetMemory();

    if (slot>=0x80000000 && slot<=0x817ffffc && mem.GetPointerForRange(u32(slot),4) &&

        mem.Read_U32(u32(slot))==handle && active)

    { active=false; channels.clear(); allowed.clear(); }

  }

}

inline void TrackState(Core::System& system,size_t track,u32 state,u32 reg_channel)

{

  if (!Enabled() || !active || track>=track_count || state<0x90000000 || state>=0x94000000 || (state&3)) return;

  auto& mem=system.GetMemory();

  if (!mem.GetPointerForRange(state,0x5c)) return;

  const u32 ch=mem.Read_U32(state+0x54);

  if (ch!=reg_channel || ch<0x90000000 || ch>=0x94000000 || (ch&3)) { failed=true; active=false; return; }

  IntroAudit::Seen(u32(track),frame);

  channels.insert(ch); boundary_tracks[ch]=u32(track); track_states[track]=state; seen |= 1u<<track;

}

inline void NoteBegin(Core::System& system)

{

  if (!Enabled()) return;

  current_note_valid=false;

  CurrentSourceTrack=-1; SourceChannel=0; SourceTick=0;

  if (!active || !notes) return;

  const auto& cpu=system.GetPPCState();

  for(u32 t=0;t<track_count;t++) if(cpu.gpr[28]>=track_first[t] && cpu.gpr[28]<track_end[t]) {

     CurrentSourceTrack=int(t); SourceChannel=cpu.gpr[27]; SourceTick=system.GetCoreTiming().GetTicks(); break;

  }

  for (u32 i=0;i<track_count;++i) if (track_states[i]==cpu.gpr[26] && channels.contains(cpu.gpr[27]))

  {

    current_note={system.GetCoreTiming().GetTicks(),frame,++note_id,i,cpu.gpr[27],cpu.gpr[28]};

    if (int(i)==CurrentSourceTrack) ++matching_cursor[i]; else{ ++missing_cursor[i]; if(CurrentSourceTrack>=0) ++extra_cursor[CurrentSourceTrack]; }

    IntroAudit::Note(i,frame);

    current_note_valid=true; return;

  }

  if(CurrentSourceTrack>=0)++extra_cursor[CurrentSourceTrack];

}

inline void NoteVoice(Core::System& system)

{

  if (!Enabled()) return;

  const auto& cpu=system.GetPPCState();

  const u32 voice=cpu.gpr[25];

  // Every new allocation invalidates the previous ownership of this slot.

  if (voice>=0x8056b6e8 && voice<0x8056b6e8+128*0x164 &&

      (voice-0x8056b6e8)%0x164==0)

  {

    src_voices.erase(voice);

    if(active && CurrentSourceTrack>=0 && cpu.gpr[20]==SourceChannel && system.GetCoreTiming().GetTicks()>=SourceTick && system.GetCoreTiming().GetTicks()-SourceTick<=1000000) {

      ++track_voice_count[CurrentSourceTrack];src_voices[voice]={SourceChannel,unsigned(CurrentSourceTrack)};

    }else if(active){++unknown_alloc;if(CurrentSourceTrack>=0)++stale_candidate;}

    confirmed_voice.erase(voice);

    pending_voice.erase(voice);

  }

  if (!current_note_valid || !notes) return;

  const u64 tick=system.GetCoreTiming().GetTicks();

  if (cpu.gpr[20]!=current_note.channel || tick<current_note.tick || tick-current_note.tick>1000000 ||

      voice<0x8056b6e8 || (voice-0x8056b6e8)%0x164 || voice>=0x8056b6e8+128*0x164) return;

  pending_voice[voice]=current_note;

  confirmed_voice[voice]=current_note.channel;

  IntroAudit::Alloc(current_note.track,frame);

  IntroAudit::VoiceIntroAlloc(current_note.track,current_note.tick,frame);

  if (std::fprintf(notes,"alloc,%llu,%u,%08X,%08X,%llu,%llu,%08X,0,0\n",

      static_cast<unsigned long long>(current_note.id),current_note.track,current_note.channel,current_note.cursor,

      static_cast<unsigned long long>(current_note.tick),static_cast<unsigned long long>(current_note.frame),voice)<0)

    failed=true;

}

inline void BeginList(Core::System& system)

{

  if (!Enabled()) return;

  Init(); ++lists; src_pbs.clear(); allowed.clear(); owner_by_pb.clear(); pending_pb.clear(); observed_selected_by_pb.clear();

  if (failed || !active || (!Partial() && seen!=full_mask) || !seen) return;

  auto& mem=system.GetMemory();

  const u16 count=mem.Read_U16(0x8056b6e6);

  if (!count || count>128) { failed=true; return; }

  const u8* pool=mem.GetPointerForRange(0x8056b6e8,size_t(count)*0x164);

  if (!pool) { failed=true; return; }

  std::unordered_map<u32,unsigned> references;

  std::unordered_map<u32,u32> selected, voice_for_pb;

  for (u32 i=0;i<count;++i)

  {

    const u8* v=pool+i*0x164;

    const u32 hw=Be32(v+0x154), ch=Be32(v+0x160);

    if (hw<0x804d0000 || hw>=0x80500000 || (hw&3)) continue;

    const u8* obj=mem.GetPointerForRange(hw,0x30);

    if (!obj) continue;

    const u32 pb=Be32(obj+0x2c);

    if (pb<0x804d0000 || pb>=0x80500000 || (pb&3)) continue;

    ++references[pb];

    const u32 va=0x8056b6e8+i*0x164;

    if(src_voices.contains(va) && src_voices[va].first==ch)src_pbs[pb]=src_voices[va].second;

    if (channels.contains(ch)) {

      selected[pb]=ch; voice_for_pb[pb]=0x8056b6e8+i*0x164;

    }

  }

  for (const auto& [pb,ch]:selected) if (references[pb]==1 && boundary_tracks.contains(ch))

    observed_selected_by_pb[pb]=boundary_tracks[ch];

  for (const auto& [pb,ch]:selected) if (references[pb]==1 &&

      confirmed_voice.contains(voice_for_pb[pb]) && confirmed_voice[voice_for_pb[pb]]==ch) {

    allowed.insert(pb); owner_by_pb[pb]=ch;

    const u32 voice=voice_for_pb[pb];

    if (pending_voice.contains(voice) && pending_voice[voice].channel==ch) pending_pb[pb]=voice;

  }

  for(auto it=src_pbs.begin();it!=src_pbs.end();){if(references[it->first]!=1)it=src_pbs.erase(it);else ++it;}

  for(auto [pb,t]:src_pbs){if(allowed.contains(pb))++joint_pb;else ++cursor_only_pb;}

  for(auto pb:allowed)if(!src_pbs.contains(pb))++state_only_pb;

  if (!allowed.empty()) ++accepted;

}

inline bool Accept(u32 pb) { static const bool muted=std::getenv("ADVENTURE_V39_MUTE")!=nullptr; return !Enabled() || (!muted && active && !failed && (Partial() || seen==full_mask) && allowed.contains(pb)); }



// Observe only the native processing windows around actual sequence markers.

// PB positions are sampled immediately before and after ProcessVoice.

inline void BoundaryMark(const char* kind,u32 track,u32 ch,u64 ticks)

{

  if(track==0 && (!std::strcmp(kind,"mark") || !std::strcmp(kind,"return"))) AdventureDmaEvidence::Mark(frame);

  if(!std::strcmp(kind,"mark")) IntroAudit::VoiceIntroMark(track,ticks);



  if(!std::strcmp(kind,"mark") || !std::strcmp(kind,"return")) AdventureNoteContribution::Mark(track,ticks,frame);



  ProbeMark(kind,track);

  if (!boundary_log) return;

  boundary_armed=true; boundary_until=std::max(boundary_until,frame+6720);

  if (std::fprintf(boundary_log,"%s,%llu,%llu,%u,%u,0,0,0,0,0,0,0,0,0,%llu\n",kind,

      static_cast<unsigned long long>(frame),static_cast<unsigned long long>(lists),track,ch,

      static_cast<unsigned long long>(ticks))<0) failed=true;

}



// Hash only fields used by the main AX voice renderer. Guest list/update

// addresses are excluded. Update data is observed after each subframe update.

template<class PB> inline u64 RenderStateHash(const PB& v)

{

  u64 h=14695981039346656037ull;

  auto add=[&](const auto& field) {

    const auto* p=reinterpret_cast<const u8*>(&field);

    for (size_t i=0;i<sizeof(field);++i) h=(h^p[i])*1099511628211ull;

  };

  add(v.src_type); add(v.coef_select); add(v.mixer_control_hi); add(v.mixer_control_lo);

  add(v.running); add(v.is_stream); add(v.mixer); add(v.initial_time_delay);

  add(v.dpop); add(v.vol_env); add(v.audio_addr); add(v.adpcm); add(v.src);

  add(v.adpcm_loop_info); add(v.lpf); add(v.biquad);

  return h;

}



template<class PB> inline void BoundaryPB(const char* kind,u32 pb,const PB& v,unsigned offset)

{

  if (!boundary_log || !boundary_armed || frame>boundary_until) return;

  auto it=owner_by_pb.find(pb);

  if (it==owner_by_pb.end() || !boundary_tracks.contains(it->second)) return;

  const u64 state_hash=RenderStateHash(v);

  if (std::fprintf(boundary_log,"%s_full,%llu,%llu,%u,%u,%u,%u,%u,%u,0,0,0,0,0,%llu\n",

      kind,static_cast<unsigned long long>(frame),static_cast<unsigned long long>(lists),

      boundary_tracks[it->second],it->second,pb,offset,unsigned(Accept(pb)),unsigned(v.running),

      static_cast<unsigned long long>(state_hash))<0) failed=true;

  const u32 cur=(u32(v.audio_addr.cur_addr_hi)<<16)|v.audio_addr.cur_addr_lo;

  const u32 end=(u32(v.audio_addr.end_addr_hi)<<16)|v.audio_addr.end_addr_lo;

  if (std::fprintf(boundary_log,"%s,%llu,%llu,%u,%u,%u,%u,%u,%u,%u,%u,%u,%d,%d,0\n",kind,

      static_cast<unsigned long long>(frame),static_cast<unsigned long long>(lists),

      boundary_tracks[it->second],it->second,pb,offset,unsigned(Accept(pb)),unsigned(v.running),

      cur,end,unsigned(v.src.cur_addr_frac),int(v.adpcm.yn1),int(v.adpcm.yn2))<0) failed=true;

}

inline void BoundaryOutput(Core::System& system,const int* left,const int* right)

{

  if (!boundary_log || !boundary_armed || frame>boundary_until) return;

  u32 h=2166136261u;

  for (unsigned i=0;i<96;i++) for (int v:{left[i],right[i]}) {

    const u16 x=u16(v); h=(h^u8(x))*16777619u; h=(h^u8(x>>8))*16777619u;

  }

  if (std::fprintf(boundary_log,"output,%llu,%llu,0,0,0,0,0,0,0,0,0,0,0,%u\n",

      static_cast<unsigned long long>(frame),static_cast<unsigned long long>(lists),h)<0) failed=true;

}



inline void Jump(Core::System& system,size_t track,u32 state,u32 ch)

{

  if (!Enabled() || !events || !active || seen!=full_mask || track>=track_count || !channels.contains(ch)) return;

  auto& mem=system.GetMemory();

  if (state<0x90000000 || state>=0x94000000 || (state&3) || !mem.GetPointerForRange(state,0x5c) ||

      mem.Read_U32(state+0x54)!=ch) { failed=true; return; }

  BoundaryMark("return",u32(track),ch,system.GetCoreTiming().GetTicks());

  if (std::fprintf(events,"sequence_return,%llu,%llu,%llu,%zu,%08X,0,0,0\n",

      static_cast<unsigned long long>(system.GetCoreTiming().GetTicks()),static_cast<unsigned long long>(frame),

      static_cast<unsigned long long>(lists),track,ch)<0) failed=true;

}

struct Measurement {

  bool enabled=false;

  u32 channel=0, pb=0, note_voice=0;

  std::array<int,96> left{},right{};

};

// A native DSP voice is about to be processed at this precise block offset.

// This is a processing boundary, not necessarily the first nonzero sample.

template<class PB> inline void VoiceApply(u32 pb,const PB& v,unsigned offset)

{

  if (!Enabled() || !apply_log || !pending_pb.contains(pb)) return;

  const u32 voice=pending_pb[pb];

  auto it=pending_voice.find(voice);

  if (it==pending_voice.end()) return;

  const NoteInfo& n=it->second;

  if(v.running==1) AdventureNoteContribution::Apply(pb,n.id,frame,offset);

  RenderApply(n.track,n.tick,n.frame,n.cursor,offset,unsigned(v.running));

  if (std::fprintf(apply_log,"%llu,%u,%08X,%llu,%llu,%08X,%08X,%llu,%u,%u\n",

      static_cast<unsigned long long>(n.id),n.track,n.cursor,

      static_cast<unsigned long long>(n.tick),static_cast<unsigned long long>(n.frame),

      voice,pb,static_cast<unsigned long long>(frame),offset,unsigned(v.running))<0) failed=true;

}

template<class PB> inline Measurement BeginMeasure(u32 pb,const PB& v,const int* left,const int* right)

{

  Measurement m;

  if (!Enabled() || !details || v.running!=1) return m;

  auto owner=owner_by_pb.find(pb);

  if (owner==owner_by_pb.end()) return m;

  auto prev=voice_state.find(pb);

  const u32 end=(u32(v.audio_addr.end_addr_hi)<<16)|v.audio_addr.end_addr_lo;

  auto pending=pending_pb.find(pb);

  if (pending!=pending_pb.end()) m.note_voice=pending->second;

  if (!m.note_voice && prev!=voice_state.end() && prev->second.channel==owner->second && prev->second.end==end) return m;

  m.enabled=true; m.channel=owner->second; m.pb=pb;

  std::copy_n(left,96,m.left.begin()); std::copy_n(right,96,m.right.begin());

  return m;

}

inline void EndMeasure(const Measurement& m,const int* left,const int* right)

{

  if (!m.enabled || !details) return;

  int first=-1,last=-1,count=0; s64 peak=0;

  for (int i=0;i<96;++i) {

    const s64 l=s64(left[i])-m.left[i], r=s64(right[i])-m.right[i];

    if (l || r) {

      if (first<0) first=i;

      last=i; ++count;

      peak=std::max(peak,std::max(l<0?-l:l,r<0?-r:r));

    }

  }

  if(m.note_voice && notes) {

    auto it=pending_voice.find(m.note_voice);

    if(it!=pending_voice.end()) { const auto& n=it->second;

      AdventureNoteContribution::Observe(m,m.pb,n.id,n.track,n.tick,n.frame,left,right,frame); }

  }

  if (m.note_voice && first>=0 && notes) {

    auto it=pending_voice.find(m.note_voice);

    if (it!=pending_voice.end()) {

      const NoteInfo& n=it->second;

      IntroAudit::VoiceIntroMixed(n.track,n.tick,frame+first);

      if (std::fprintf(notes,"mix,%llu,%u,%08X,%08X,%llu,%llu,%08X,%08X,%llu\n",

          static_cast<unsigned long long>(n.id),n.track,n.channel,n.cursor,

          static_cast<unsigned long long>(n.tick),static_cast<unsigned long long>(n.frame),

          m.note_voice,m.pb,static_cast<unsigned long long>(frame+first))<0) failed=true;

      pending_voice.erase(it);

    }

  }

  if (std::fprintf(details,"voice,%llu,%08X,%08X,-1,%d,%d,%lld,%d,0,0\n",

      static_cast<unsigned long long>(frame),m.channel,m.pb,first,last,

      static_cast<long long>(peak),count)<0) failed=true;

}

// Only the native game sound loader is redirected, in the isolated diagnostic

// process. This is not evidence that the selected song is used in the menu.

inline void SelectAtLoad(Core::System& system)

{

  if (!Enabled() || SelectedIndex()<0) return;

  auto& cpu=system.GetPPCState();

  if (!started && cpu.gpr[4]==25) {menu_target_requested=true;cpu.gpr[4]=u32(SelectedIndex());}

}

inline void Discover(Core::System& system,bool force=false)

{

  const int index=SelectedIndex();

  if (!Enabled() || !active || track_count || index<0) return;

  if (!force && frame<next_scan_frame) return;

  if (++scan_attempts>16) { failed=true; return; }

  next_scan_frame=frame+16000;

  auto status=[&](const char* what,u32 address,u32 size,const char* name) {

    if (scan_log && std::fprintf(scan_log,"%u,%llu,%s,%08X,%u,%s\n",scan_attempts,

        static_cast<unsigned long long>(frame),what,address,size,name)<0) failed=true;

  };

  const auto* identity=Identity(index);

  if (!identity) { failed=true; return; }

  const char* name=identity->key;

  auto& mem=system.GetMemory();

  u32 found=0,found_size=0;

  // Search for a valid SMD of the exact expected size, then verify its bytes.

  // Header names alone are truncated and can be shared by dungeon variants.

  for (u32 base:{0x80000000u,0x90000000u})

  {

    const u32 length=base==0x80000000u?0x01800000u:0x04000000u;

    for (u32 off=0;off<length;off+=0x100000)

    {

      const u32 span=std::min(0x100000u+128,length-off);

      const u8* p=mem.GetPointerForRange(base+off,span);

      if (!p) continue;

      const u8* q=p;

      const u8* limit=p+std::min(0x100000u,span);

      while (q<limit) {

        q=static_cast<const u8*>(std::memchr(q,'s',limit-q));

        if (!q || q+68>p+span) break;

        if (!std::memcmp(q,"smdb",4) && Be32(q+8)==identity->bytes &&

            !std::memcmp(q+64,"song",4)) {

          const u32 addr=base+off+u32(q-p);

          const u8* full=mem.GetPointerForRange(addr,identity->bytes);

          if (full && MatchesIdentity(full,identity->bytes,*identity)) {

            if (found && found!=addr) { status("duplicate",addr,identity->bytes,name); failed=true; return; }

            found=addr; found_size=identity->bytes;

          }

        }

        ++q;

      }

    }

  }

  if (!found) { status("not_found",0,0,name); return; }

  status("found",found,found_size,name);

  const u8* q=mem.GetPointerForRange(found,found_size);

  if (!q) { failed=true; return; }

  u32 pos=128,ntracks=0;

  while (pos<=found_size-16) {

    const u32 n=Be32(q+pos+12);

    if (n>found_size-pos-16) { status("bad_chunk",found+pos,n,name); failed=true; return; }

    if (!std::memcmp(q+pos,"trk ",4) && n>=4) {

      if (ntracks>=32) { status("too_many_tracks",found+pos,ntracks,name); failed=true; return; }

      track_first[ntracks]=found+pos+20; track_end[ntracks]=found+pos+16+n; ++ntracks;

    }

    pos=(pos+16+n+3)&~3u;

  }

  if (!ntracks) { status("no_tracks",found,found_size,name); failed=true; return; }

  track_count=ntracks; full_mask=ntracks==32?0xffffffffu:((1u<<ntracks)-1);

  const char* path=std::getenv("ADVENTURE_V20_DISCOVERY");

  if (!path) { failed=true; return; }

  int fd=-1;

  if (ProbeNullOpen(&fd,UTF8ToWString(path).c_str(),_O_CREAT|_O_EXCL|_O_WRONLY|_O_TEXT,_SH_DENYRW,_S_IREAD|_S_IWRITE))

    { failed=true; return; }

  auto f=_wfdopen(fd,L"w"); if (!f) { _close(fd); failed=true; return; }

  const auto tick=static_cast<unsigned long long>(system.GetCoreTiming().GetTicks());

  std::fprintf(f,"kind,ticks,address,track,start,end,bytes\nsequence,%llu,%08X,-,0,0,%u\n",tick,found,found_size);

  for (u32 i=0;i<ntracks;++i)

    std::fprintf(f,"track,%llu,%08X,%u,%08X,%08X,%u\n",tick,found,i,track_first[i],track_end[i],track_end[i]-track_first[i]);

  std::fprintf(f,"scan_complete,%llu,0,-,0,0,0\n",tick);

  if (std::fclose(f)) failed=true;

}

inline void Opcode(Core::System& system)

{

  if (!Enabled() || !active) return;

  if (!track_count) {

    const bool force=!opcode_scan; opcode_scan=true;

    Discover(system,force);

    if (!track_count) return;

  }

  const auto& cpu=system.GetPPCState(); const u32 addr=cpu.gpr[28];

  for (u32 i=0;i<track_count;++i) {

    if (addr<track_first[i] || addr>=track_end[i]) continue;

    if (boundary_log && terminal_seen[i]) {

      BoundaryMark("after_terminal",i,cpu.gpr[27],system.GetCoreTiming().GetTicks());

      failed=true; return;

    }

    const u8* p=system.GetMemory().GetPointerForRange(addr,1);

    if (!p) { failed=true; return; }

    if (!(seen&(1u<<i))) TrackState(system,i,cpu.gpr[26],cpu.gpr[27]);

    if (awaiting[i]) {

      AdventureSequenceClock::Take(system,i,2,frame);

      AdventureLoopTargets::Resume(i,addr,system.GetCoreTiming().GetTicks(),frame);

      if (addr==loop_target[i]) Jump(system,i,cpu.gpr[26],cpu.gpr[27]);

      awaiting[i]=false;

    }

    if (*p==0x99 || (*p==0x98 && loop_target[i])) {

      if (clock_log && std::fprintf(clock_log,"%s,%llu,%llu,%u,%08X\n",

          *p==0x99?"loop_mark":"loop_end",static_cast<unsigned long long>(system.GetCoreTiming().GetTicks()),

          static_cast<unsigned long long>(frame),i,addr)<0) failed=true;

    }

    if (boundary_log && *p==0x98 && !loop_target[i]) {

      terminal_seen[i]=true;

      terminal_frames[i]=frame;

      if(!terminal_stop_frame && track_count && std::all_of(terminal_seen.begin(),terminal_seen.begin()+track_count,[](bool b){return b;})) {

        last_terminal_frame=frame; terminal_stop_frame=frame+96*1024; AdventureDmaEvidence::StopAt(terminal_stop_frame);

      }

      BoundaryMark("terminal",i,cpu.gpr[27],system.GetCoreTiming().GetTicks());

    }

    if (*p==0x99) AdventureSequenceClock::Take(system,i,0,frame);

    else if (*p==0x98 && loop_target[i]) AdventureSequenceClock::Take(system,i,1,frame);

    if (*p==0x99) AdventureLoopTargets::Mark(i,addr,system.GetCoreTiming().GetTicks(),frame);

    else if (*p==0x98 && loop_target[i]) AdventureLoopTargets::End(i,addr,system.GetCoreTiming().GetTicks(),frame);

    if (*p==0x99) { BoundaryMark("mark",i,cpu.gpr[27],system.GetCoreTiming().GetTicks()); loop_target[i]=addr+1; }

    else if (*p==0x98 && loop_target[i]) awaiting[i]=true;

    return;

  }

}

template<class PB> inline void Voice(Core::System& system,u32 pb,const PB& v)

{

  if (!Enabled() || !events) return;

  auto candidate=observed_selected_by_pb.find(pb);

  if(v.running==1 && candidate!=observed_selected_by_pb.end()) IntroAudit::Process(candidate->second,frame,Accept(pb));

  auto owner=owner_by_pb.find(pb);

  if (owner==owner_by_pb.end() || v.running!=1) { voice_state.erase(pb); return; }

  auto track=boundary_tracks.find(owner->second);

  if(track!=boundary_tracks.end() && AdventureRawReturn::Wants(track->second))

    AdventureRawReturn::Voice(track->second,pb,v,RenderStateHash(v),frame);

  const u32 end=(u32(v.audio_addr.end_addr_hi)<<16)|v.audio_addr.end_addr_lo;

  const u32 cur=(u32(v.audio_addr.cur_addr_hi)<<16)|v.audio_addr.cur_addr_lo;

  auto prev=voice_state.find(pb);

  const char* kind=nullptr;

  if (prev==voice_state.end() || prev->second.channel!=owner->second) kind="pb_start";

  else if (prev->second.end!=end) kind="pb_change";

  else if (cur<prev->second.current) kind="pb_wrap";

  voice_state[pb]={end,cur,owner->second};

  if (kind && std::fprintf(events,"%s,%llu,%llu,%llu,-1,%08X,%08X,%08X,%08X\n",kind,

      static_cast<unsigned long long>(system.GetCoreTiming().GetTicks()),static_cast<unsigned long long>(frame),

      static_cast<unsigned long long>(lists),owner->second,pb,end,cur)<0) failed=true;

}

// Experimental separation of the game-side de-pop feedback. The DSP writes

// each voice's last mixed sample into its PB. Only in the isolated diagnostic

// session, clear that feedback for voices without unique target ownership.

// The voice's normal decoding and scratch routing still run.

template<class PB> inline void FilterDpop(u32 pb,PB& v)

{

  if (!Enabled() || failed || !active || (!Partial() && seen!=full_mask) || allowed.contains(pb) || !details) return;

  decltype(v.dpop) zero{};

  decltype(v.remote_dpop) remote_zero{};

  const bool nonzero=std::memcmp(&v.dpop,&zero,sizeof(zero)) ||

                     std::memcmp(&v.remote_dpop,&remote_zero,sizeof(remote_zero));

  if (nonzero && std::fprintf(details,"filtered_dpop,%llu,0,%08X,-1,0,0,0,1,0,0\n",

      static_cast<unsigned long long>(frame),pb)<0) failed=true;

  v.dpop=zero; v.remote_dpop=remote_zero;

}

inline void Output(Core::System& system,u32)

{

  if (!Enabled()) return;

  Init();

  if (clock_log && std::fprintf(clock_log,"ax_output,%llu,%llu,-,0\n",

      static_cast<unsigned long long>(system.GetCoreTiming().GetTicks()),

      static_cast<unsigned long long>(frame))<0) failed=true;

  if (log && !(lists%32) && std::fprintf(log,"%llu,%llu,%u,%u,%zu,%zu\n",

      static_cast<unsigned long long>(system.GetCoreTiming().GetTicks()),

      static_cast<unsigned long long>(frame),unsigned(active),seen,channels.size(),allowed.size())<0) failed=true;

  frame+=96;

}

inline bool Finish()

{

  if (!Enabled()) return true;

  if (boundary_log) { if (std::fclose(boundary_log)) failed=true; boundary_log=nullptr; }

  if (log) { if (std::fclose(log)) failed=true; log=nullptr; }

  if (inputs) { if (std::fclose(inputs)) failed=true; inputs=nullptr; }

  if (events) { if (std::fclose(events)) failed=true; events=nullptr; }

  if (details) { if (std::fclose(details)) failed=true; details=nullptr; }

  if (notes) { if (std::fclose(notes)) failed=true; notes=nullptr; }

  if (apply_log) { if (std::fclose(apply_log)) failed=true; apply_log=nullptr; }

  if (clock_log) { if (std::fclose(clock_log)) failed=true; clock_log=nullptr; }

  if (scan_log) { if (std::fclose(scan_log)) failed=true; scan_log=nullptr; }

  return AdventureAXPcm::Finish() && !failed && started && seen==full_mask && accepted>0;

}

}

#endif

