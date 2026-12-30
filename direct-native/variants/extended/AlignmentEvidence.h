// SPDX-License-Identifier: GPL-2.0-or-later
// Native DMA continuity diagnostics. Metrics do not establish a canonical loop.
#pragma once
#include <array>
#include <vector>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <limits>
#include <cstdlib>
#include <cmath>
namespace AdventureAlignmentEvidence {
using U64=std::uint64_t;
using S64=std::int64_t;
inline constexpr U64 limit=8000000, margin=384;
inline std::vector<std::array<unsigned char,32>> blocks;
inline U64 start=0, period=0, count=0, missing=0;
inline bool armed=false, rejected=false;

template<class M> inline void Observe(U64 dma,const unsigned char* data,const M& m) {
  if(!m[0].mapped || !m[1].ax || m[1].ax<=m[0].ax) return;
  if(!armed && !rejected) {
    period=m[1].ax-m[0].ax;
    if(period>limit || period<2048 || period%8) { rejected=true; return; }
    start=m[0].dma+period; armed=true;
    blocks.resize(size_t((2*period+margin)/8));
  }
  if(!armed || dma<start || dma>=start+2*period+margin) return;
  U64 i=(dma-start)/8;
  if((dma-start)%8 || !data || i!=count) { ++missing; return; }
  std::memcpy(blocks[size_t(i)].data(),data,32); ++count;
}

inline int Sample(U64 frame,unsigned ch) {
  const auto& b=blocks[size_t(frame/8)]; unsigned j=unsigned(frame%8)*4+2*ch;
  int v=(int(b[j])<<8)|b[j+1]; return v>=32768?v-65536:v;
}

template<class M> inline void Print(std::FILE* f,const M& m) {
  bool ready=armed && !rejected && !missing && count==blocks.size() &&
    m[0].mapped && m[1].mapped && m[2].mapped && m[3].mapped && m[1].dma==start;
  S64 best=0; U64 differences=0, first=0; unsigned peak=0;
  double xx=0, yy=0, xy=0, dd=0;
  if(ready) {
    U64 score=std::numeric_limits<U64>::max();
    std::array<U64,6> anchors={0,period/8,period/4,period/2,3*period/4,period-64};
    for(S64 shift=-S64(margin);shift<=S64(margin);++shift) {
      U64 q=0;
      for(U64 a:anchors) for(U64 j=0;j<64;j++) for(unsigned ch=0;ch<2;ch++) {
        S64 d=S64(Sample(a+j,ch))-Sample(U64(S64(period+a+j)+shift),ch);
        q+=U64(d*d);
      }
      if(q<score || (q==score && std::llabs(shift)<std::llabs(best))) { score=q; best=shift; }
    }
    for(U64 i=0;i<period;i++) for(unsigned ch=0;ch<2;ch++) {
      int a=Sample(i,ch), b=Sample(U64(S64(period+i)+best),ch);
      double x=a,y=b,d=x-y; xx+=x*x; yy+=y*y; xy+=x*y; dd+=d*d;
      unsigned delta=unsigned(a>b?a-b:b-a);
      if(delta) { if(!differences) first=i; ++differences; if(delta>peak) peak=delta; }
    }
  }
  S64 marker_shift=(m[1].mapped && m[2].mapped)?S64(m[2].dma)-S64(start+period):0;
  double denom=ready?double(period)*2:1;
  double cosine=(xx>0 && yy>0)?xy/std::sqrt(xx*yy):0;
  std::fprintf(f,",\"native_alignment\":{\"scope\":\"Bounded offset search and waveform metrics; no canonical loop claim\","
    "\"ready\":%s,\"period_frames\":%llu,\"search_radius\":%llu,\"best_shift_frames\":%lld,"
    "\"native_marker_shift_frames\":%lld,\"different_channel_samples\":%llu,\"first_difference_frame\":%llu,"
    "\"max_difference\":%u,\"aligned_sample_exact\":%s,\"reference_rms\":%.12g,"
    "\"comparison_rms\":%.12g,\"residual_rms\":%.12g,\"cosine_similarity\":%.12g,\"boundaries\":[",
    ready?"true":"false",(unsigned long long)period,(unsigned long long)margin,(long long)best,
    (long long)marker_shift,(unsigned long long)differences,(unsigned long long)first,peak,
    ready && !differences?"true":"false",std::sqrt(xx/denom),std::sqrt(yy/denom),
    std::sqrt(dd/denom),cosine);
  for(unsigned k=2;k<=3;k++) {
    bool observed=ready && m[k].mapped && m[k].dma>=start+65 &&
      m[k].dma+65<start+U64(blocks.size())*8;
    unsigned jump=0; double energy=0;
    if(observed) {
      U64 at=m[k].dma-start;
      for(unsigned ch=0;ch<2;ch++) {
        unsigned j=unsigned(std::abs(Sample(at,ch)-Sample(at-1,ch)));
        if(j>jump) jump=j;
      }
      for(U64 i=at-64;i<at+64;i++) for(unsigned ch=0;ch<2;ch++) {
        double d=Sample(i,ch)-Sample(i-1,ch); energy+=d*d;
      }
    }
    std::fprintf(f,"%s{\"observed\":%s,\"jump_peak\":%u,\"local_delta_rms\":%.12g}",
      k==2?"":",",observed?"true":"false",jump,std::sqrt(energy/256));
  }
  std::fprintf(f,"]}");
}
}
