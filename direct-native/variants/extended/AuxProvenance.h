// SPDX-License-Identifier: GPL-2.0-or-later
// Exact byte matching of observed AUX writes and later guest returns.
#pragma once
#include <array>
#include <unordered_map>
#include <cstring>
#include <cstdio>
namespace AdventureAuxProvenance {
struct Snapshot {
  std::array<unsigned char,384> bytes{};
  u64 hash=0;
  u32 address=0;
  bool present=false;
};
inline std::array<Snapshot,32768> ring{};
inline std::unordered_multimap<u64,size_t> index;
inline size_t cursor=0;
struct Counts { u64 zero=0, same=0, other=0, unknown=0; };
inline std::array<Counts,5> counts{};
inline u64 writes=0, evictions=0;
inline u64 Hash(const u8* p) {
  u64 h=14695981039346656037ull;
  for(size_t i=0;i<384;i++) { h^=p[i]; h*=1099511628211ull; }
  return h;
}
inline bool Zero(const u8* p) {
  for(size_t i=0;i<384;i++) if(p[i]) return false;
  return true;
}
// AX setup is repeated during playback. Keep the process-local history.
inline void Reset() {}
inline void Tag(Core::System& system,u32 address,bool) {
  const auto* p=system.GetMemory().GetPointerForRange(address,384);
  if(!p || Zero(p)) return;
  auto& slot=ring[cursor];
  if(slot.present) {
    auto range=index.equal_range(slot.hash);
    for(auto it=range.first;it!=range.second;++it) if(it->second==cursor) {
      index.erase(it); break;
    }
    ++evictions;
  }
  slot.hash=Hash(p); slot.address=address; slot.present=true;
  std::memcpy(slot.bytes.data(),p,384);
  index.emplace(slot.hash,cursor); cursor=(cursor+1)%ring.size(); ++writes;
}
inline bool Classify(Core::System& system,u32 address,unsigned route) {
  auto& c=counts[route];
  const auto* p=system.GetMemory().GetPointerForRange(address,384);
  if(!p) { ++c.unknown; return false; }
  if(Zero(p)) { ++c.zero; return true; }
  const auto range=index.equal_range(Hash(p));
  for(auto it=range.first;it!=range.second;++it) {
    const auto& s=ring[it->second];
    if(s.present && !std::memcmp(s.bytes.data(),p,384)) {
      if(s.address==address) { ++c.same; return true; }
      ++c.other; return true;
    }
  }
  ++c.unknown; return false;
}
inline void Print(std::FILE* f) {
  std::fprintf(f,",\"aux_content\":{\"scope\":\"Byte identity only; no causal or source ownership proof\","
      "\"writes\":%llu,\"evictions\":%llu,\"routes\":[",(unsigned long long)writes,(unsigned long long)evictions);
  for(size_t i=0;i<counts.size();i++) {
    const auto& c=counts[i];
    std::fprintf(f,"%s{\"route\":%zu,\"zero\":%llu,\"same_address\":%llu,\"other_address\":%llu,\"unknown\":%llu}",
      i?",":"",i,(unsigned long long)c.zero,(unsigned long long)c.same,
      (unsigned long long)c.other,(unsigned long long)c.unknown);
  }
  std::fprintf(f,"]}");
}
}
