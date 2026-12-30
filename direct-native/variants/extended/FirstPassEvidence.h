// SPDX-License-Identifier: GPL-2.0-or-later
// Compare the first marker interval with the following interval in bounded
// memory. Only counts and positions are reported; no PCM is exported.
inline u64 first_frames=0, second_frames=0, first_compared=0, first_different=0;
inline u64 first_difference=u64(-1), last_difference=0;
inline s64 first_peak=0;
inline bool first_overflow=false;
inline void PrintFirstPass(std::FILE* f) {
  std::fprintf(f,",\"first_pass_comparison\":{\"first_frames\":%llu,\"second_frames\":%llu,"
    "\"compared_frames\":%llu,\"different_channels\":%llu,\"first_difference\":%llu,"
    "\"last_difference\":%llu,\"peak_difference\":%lld,\"overflow\":%s}",
    (unsigned long long)first_frames,(unsigned long long)second_frames,(unsigned long long)first_compared,
    (unsigned long long)first_different,(unsigned long long)first_difference,
    (unsigned long long)last_difference,(long long)first_peak,first_overflow?"true":"false");
}
