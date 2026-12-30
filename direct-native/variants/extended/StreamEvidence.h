// SPDX-License-Identifier: GPL-2.0-or-later
// Observe the separate DVD streaming input to the audio mixer.
#pragma once
#include <atomic>
#include <cstdint>
#include <cstdio>
namespace AdventureStreamEvidence {
inline std::atomic<std::uint64_t> callbacks{0}, frames{0}, nonzero{0};
inline void Observe(const s16* samples,std::size_t count) {
  ++callbacks; frames+=count;
  std::uint64_t nz=0;
  for(std::size_t i=0;i<count;i++) if(samples[2*i] || samples[2*i+1]) ++nz;
  nonzero+=nz;
}
inline void Print(std::FILE* f) {
  std::fprintf(f,",\"dvd_stream\":{\"callbacks\":%llu,\"frames\":%llu,\"nonzero_frames\":%llu}",
    (unsigned long long)callbacks.load(),(unsigned long long)frames.load(),(unsigned long long)nonzero.load());
}
}
