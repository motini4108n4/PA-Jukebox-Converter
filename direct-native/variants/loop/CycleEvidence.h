// SPDX-License-Identifier: GPL-2.0-or-later
// Compare actual DMA samples across two native loop returns in memory only.
#pragma once
#include <array>
#include <vector>
#include <cstdint>
#include <cstdio>
#include <cstring>
namespace AdventureCycleEvidence {
using U64=std::uint64_t;
inline constexpr U64 limit=8000000;
inline std::vector<std::array<unsigned char,32>> reference;
inline U64 start=0, period=0, stored=0, compared=0, missing=0, different=0, first_diff=0;
inline unsigned max_delta=0;
inline bool armed=false, rejected=false;
template<class M> inline void Observe(U64 dma,const unsigned char* data,const M& m) {
  if(!m[0].mapped || !m[1].ax || m[1].ax<=m[0].ax) return;
  if(!armed && !rejected) {
    period=m[1].ax-m[0].ax;
    if(period>limit || (period%8)!=0) { rejected=true; return; }
    start=m[0].dma+period; armed=true; reference.resize(size_t(period/8));
  }
  if(!armed || dma<start || dma>=start+2*period) return;
  U64 at=dma-start;
  if(at%8 || !data) { ++missing; return; }
  size_t index=size_t((at%period)/8);
  if(at<period) {
    if(index!=stored) { ++missing; return; }
    std::memcpy(reference[index].data(),data,32); ++stored; return;
  }
  if(index!=compared || index>=stored) { ++missing; return; }
  const auto& a=reference[index]; ++compared;
  for(unsigned i=0;i<16;i++) {
    int x=(int(a[2*i])<<8)|a[2*i+1], y=(int(data[2*i])<<8)|data[2*i+1];
    if(x>=32768) x-=65536; if(y>=32768) y-=65536;
    unsigned delta=unsigned(x>y?x-y:y-x);
    if(delta) {
      if(!different) first_diff=at-period+i/2;
      ++different; if(delta>max_delta) max_delta=delta;
    }
  }
}
template<class M> inline void Print(std::FILE* f,const M& m) {
  bool geometry=armed && m[0].mapped && m[1].mapped && m[2].mapped && m[3].mapped &&
    m[1].dma==start && m[2].dma==start+period && m[3].dma==start+2*period;
  bool complete=geometry && !rejected && !missing && stored==period/8 && compared==period/8;
  std::fprintf(f,",\"native_cycle_pcm\":{\"scope\":\"Actual AI DMA at native markers; no audio exported\","
    "\"period_frames\":%llu,\"stored_blocks\":%llu,\"compared_blocks\":%llu,\"missing_blocks\":%llu,"
    "\"different_channel_samples\":%llu,\"first_difference_frame\":%llu,\"max_difference\":%u,"
    "\"marker_geometry_verified\":%s,\"complete\":%s,\"sample_exact\":%s}",
    (unsigned long long)period,(unsigned long long)stored,(unsigned long long)compared,(unsigned long long)missing,
    (unsigned long long)different,(unsigned long long)first_diff,max_delta,geometry?"true":"false",
    complete?"true":"false",complete && !different?"true":"false");
}
}
