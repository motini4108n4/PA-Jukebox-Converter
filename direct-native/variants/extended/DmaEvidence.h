// SPDX-License-Identifier: GPL-2.0-or-later
// Compare exact bytes at AX output and audio DMA without exporting samples.
#pragma once
#include <array>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <mutex>
#include "DmaCapture.h"
#include "StreamEvidence.h"
#include "CycleEvidence.h"
#include "AlignmentEvidence.h"
namespace AdventureDmaEvidence {
using U64=std::uint64_t;
using U32=std::uint32_t;
using S64=std::int64_t;
struct TagRecord {
  U32 address=0; U64 frame=0,tick=0;
  std::array<unsigned char,384> bytes{};
  std::array<U32,12> hashes{};
};
struct Marker { bool mapped=false; U64 ax=0,dma=0; };
inline std::mutex lock;
inline std::array<TagRecord,256> tags{};
inline std::array<Marker,12> markers{};
inline unsigned TargetCycles(){static const unsigned count=[](){const char* p=std::getenv("LOCAL_NATIVE_CYCLES");unsigned v=p?unsigned(std::atoi(p)):3u;return v>=3u&&v<=9u?v:3u;}();return count;}
inline U64 terminal_stop=0;
inline void StopAt(U64 f) { std::lock_guard<std::mutex> guard(lock);terminal_stop=f; }
inline U64 first_tagged=~U64(0);
inline U64 written=0, reads=0, direct=0, content=0, ambiguous=0, missing=0, silent=0;
inline U64 contiguous=0, repeated=0, backward=0, forward=0, previous_ax=0;
inline bool have_previous=false;
inline U64 level_blocks=0, nonzero_frames=0, first_nonzero=~U64(0), last_nonzero=0;
inline unsigned peak=0;
inline S64 min_lag=0,max_lag=0,min_offset=0,max_offset=0;
inline bool have_lag=false;
inline U32 Hash(const unsigned char* p) {
  U32 h=2166136261u; for(unsigned i=0;i<32;i++) h=(h^p[i])*16777619u; return h;
}
inline U32 Address(U32 a) { return a&0x3fffffffu; }
inline void Tag(U32 address,const void* data,std::size_t size,U64 frame,U64 tick) {
  if(size!=384 || !data) return;
  std::lock_guard<std::mutex> guard(lock);
  if(first_tagged==~U64(0)) first_tagged=frame;
  auto& t=tags[written%tags.size()];
  t.address=Address(address); t.frame=frame; t.tick=tick;
  std::memcpy(t.bytes.data(),data,384);
  for(unsigned i=0;i<12;i++) t.hashes[i]=Hash(t.bytes.data()+32*i);
  ++written;
}
inline void Mark(U64 frame) {
  std::lock_guard<std::mutex> guard(lock);
  for(auto& m:markers) if(m.ax==0) { m.ax=frame; return; }
}
inline void Read(U32 address,const void* data,U64 tick) {
  std::lock_guard<std::mutex> guard(lock);
  if(!written) return;
  const U64 dma=reads++*8;
  if(!data) { AdventureCycleEvidence::Observe(dma,nullptr,markers); AdventureAlignmentEvidence::Observe(dma,nullptr,markers); ++missing; have_previous=false; return; }
  auto* p=static_cast<const unsigned char*>(data);
  AdventureCycleEvidence::Observe(dma,p,markers);
  AdventureAlignmentEvidence::Observe(dma,p,markers);
  ++level_blocks;
  for(unsigned i=0;i<8;i++) {
    bool nz=false;
    for(unsigned ch=0;ch<2;ch++) {
      unsigned j=4*i+2*ch;
      int v=(int(p[j])<<8)|p[j+1]; if(v>=32768) v-=65536;
      unsigned magnitude=unsigned(v<0?-v:v);
      if(magnitude>peak) peak=magnitude;
      nz |= v!=0;
    }
    if(nz) {
      ++nonzero_frames; U64 at=dma+i;
      if(first_nonzero==~U64(0)) first_nonzero=at;
      last_nonzero=at;
    }
  }
  const U32 addr=Address(address);
  const TagRecord* hit=nullptr; unsigned slot=0; bool by_address=false;
  const U64 count=written<tags.size()?written:tags.size();
  for(U64 n=0;n<count;n++) {
    const auto& t=tags[(written-1-n)%tags.size()];
    if(addr>=t.address && addr-t.address<384 && (addr-t.address)%32==0) {
      unsigned s=(addr-t.address)/32;
      if(!std::memcmp(t.bytes.data()+32*s,p,32)) { hit=&t; slot=s; by_address=true; }
      break; // Never accept an older generation at the same address.
    }
  }
  if(!hit) {
    bool zero=true; for(unsigned i=0;i<32;i++) if(p[i]) { zero=false; break; }
    if(zero) { ++silent; have_previous=false; return; }
    U32 hash=Hash(p); unsigned matches=0;
    U64 recent=count<32?count:32;
    for(U64 n=0;n<recent;n++) {
      const auto& t=tags[(written-1-n)%tags.size()];
      for(unsigned s=0;s<12;s++) if(t.hashes[s]==hash && !std::memcmp(t.bytes.data()+32*s,p,32)) {
        ++matches; hit=&t; slot=s;
      }
    }
    if(matches!=1) { if(matches>1) ++ambiguous; else ++missing; have_previous=false; return; }
  }
  if(by_address) ++direct; else ++content;
  U64 ax=hit->frame+slot*8;
  if(first_tagged!=~U64(0)) AdventureDmaCapture::Block(ax,p,by_address,first_tagged,terminal_stop?terminal_stop:markers[TargetCycles()].ax);

  if(have_previous) {
    if(ax==previous_ax+8) ++contiguous;
    else if(ax==previous_ax) ++repeated;
    else if(ax<previous_ax) ++backward;
    else ++forward;
  }
  have_previous=true; previous_ax=ax;
  S64 lag=tick>=hit->tick?S64(tick-hit->tick):-S64(hit->tick-tick);
  S64 offset=S64(dma)-S64(ax);
  if(!have_lag) { min_lag=max_lag=lag; min_offset=max_offset=offset; have_lag=true; }
  else {
    if(lag<min_lag) min_lag=lag; if(lag>max_lag) max_lag=lag;
    if(offset<min_offset) min_offset=offset; if(offset>max_offset) max_offset=offset;
  }
  for(auto& m:markers) if(m.ax && !m.mapped && m.ax>=ax && m.ax<ax+8) {
    m.mapped=true; m.dma=dma+(m.ax-ax);
  }
}
inline void Print(std::FILE* f) {
  std::lock_guard<std::mutex> guard(lock);
  std::fprintf(f,",\"dma_evidence\":{\"scope\":\"Exact AX bytes at DMA; content matches may be ambiguous\","
    "\"tagged_blocks\":%llu,\"dma_blocks\":%llu,\"direct\":%llu,\"unique_content\":%llu,"
    "\"ambiguous\":%llu,\"missing\":%llu,\"silent_unmatched\":%llu,\"contiguous\":%llu,"
    "\"repeated\":%llu,\"backward\":%llu,\"forward\":%llu,\"lag_ticks\":[%lld,%lld],"
    "\"dma_minus_ax_frames\":[%lld,%lld],\"markers\":[",
    (unsigned long long)written,(unsigned long long)reads,(unsigned long long)direct,(unsigned long long)content,
    (unsigned long long)ambiguous,(unsigned long long)missing,(unsigned long long)silent,
    (unsigned long long)contiguous,(unsigned long long)repeated,(unsigned long long)backward,(unsigned long long)forward,
    (long long)min_lag,(long long)max_lag,(long long)min_offset,(long long)max_offset);
  for(unsigned i=0;i<markers.size();i++) std::fprintf(f,"%s{\"ax_frame\":%llu,\"mapped\":%s,\"dma_frame\":%llu}",
    i?",":"",(unsigned long long)markers[i].ax,markers[i].mapped?"true":"false",(unsigned long long)markers[i].dma);
  std::fprintf(f,"]}");
  std::fprintf(f,",\"dma_levels\":{\"scope\":\"Actual AI DMA after first AX tag; excludes separate streaming input\","
    "\"data_blocks\":%llu,\"nonzero_frames\":%llu,\"first_nonzero\":%llu,\"last_nonzero\":%llu,\"peak\":%u}",
    (unsigned long long)level_blocks,(unsigned long long)nonzero_frames,
    (unsigned long long)(nonzero_frames?first_nonzero:0),(unsigned long long)last_nonzero,peak);
  AdventureCycleEvidence::Print(f,markers);
  AdventureAlignmentEvidence::Print(f,markers);
  AdventureStreamEvidence::Print(f);
  AdventureDmaCapture::Print(f);
}
}
