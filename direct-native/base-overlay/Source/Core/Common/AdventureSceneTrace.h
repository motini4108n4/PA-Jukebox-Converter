// SPDX-License-Identifier: GPL-2.0-or-later
#pragma once
#ifdef _WIN32
#include <array>
#include <cstdio>
#include <fcntl.h>
#include <io.h>
#include <share.h>
#include <sys/stat.h>
#include <string>
#include "Common/CommonTypes.h"
#include "Common/StringUtil.h"
#include "Core/CoreTiming.h"
#include "Core/HW/Memmap.h"
#include "Core/PowerPC/PowerPC.h"
#include "Core/System.h"

// WPAJ-only, opt-in metadata observation. No guest writes or audio export.
namespace AdventureSceneTrace
{
inline std::FILE* file = nullptr;
inline bool failed = false;
inline std::array<u32, 15> previous{};
inline bool has_previous = false;

inline bool Configure(const std::string& path)
{
  int fd = -1;
  if (_wsopen_s(&fd, UTF8ToWString(path).c_str(), _O_CREAT | _O_EXCL | _O_WRONLY | _O_TEXT,
                _SH_DENYRW, _S_IREAD | _S_IWRITE)) return false;
  file = _wfdopen(fd, L"w");
  if (!file) { _close(fd); return false; }
  failed = std::fprintf(file, "ticks,pc,lr,argument,dungeon_raw,floor_raw,base_selector,"
      "layout_code,transition_state,pending,current,desired,flag_226be,flag_34a,flag_34d,flag_349\n") < 0;
  return !failed;
}

inline void Observe(Core::System& system)
{
  if (!file || failed) return;
  const auto& cpu = system.GetPPCState();
  const u32 pc = cpu.pc;
  if (pc != 0x801854fc && pc != 0x80185770 && pc != 0x80185a68 && pc != 0x80052a90)
    return;
  auto& mem = system.GetMemory();
  const u32 global = cpu.gpr[13] - 0x7acc;
  if (global < 0x80000000 || !mem.GetPointerForRange(global, 4)) return;
  const u32 state = mem.Read_U32(global);
  if (state < 0x80000000 || state > 0x93fd4790 ||
      !mem.GetPointerForRange(state + 0x2b85a, 3) ||
      !mem.GetPointerForRange(state + 0x226be, 1) ||
      !mem.GetPointerForRange(state + 0x12a9c, 1) ||
      !mem.GetPointerForRange(state + 0x2b850, 1) ||
      !mem.GetPointerForRange(state + 0x2e8, 2)) return;
  auto byte = [&](u32 offset) -> u32 { return mem.Read_U8(state + offset); };
  const u32 argument = pc == 0x80052a90 ? cpu.gpr[4] :
                       pc == 0x80185a68 ? cpu.gpr[3] : 0xffffffff;
  if ((pc == 0x80052a90 || pc == 0x80185a68) && argument > 47) return;
  const std::array<u32, 15> row = {pc, LR(cpu), argument, byte(0x2e8), byte(0x2e9),
      byte(0x12a98), byte(0x12a9c), byte(0x2b850), byte(0x2b85a), byte(0x2b85b),
      byte(0x2b85c), byte(0x226be), byte(0x34a), byte(0x34d), byte(0x349)};
  // The transition-state probe can be called every frame. Other events retain repeats.
  if (pc == 0x80185770 && has_previous && row == previous) return;
  previous = row;
  has_previous = true;
  if (std::fprintf(file, "%llu", static_cast<unsigned long long>(system.GetCoreTiming().GetTicks())) < 0)
    failed = true;
  for (u32 value : row) if (std::fprintf(file, ",%u", value) < 0) failed = true;
  if (std::fprintf(file, "\n") < 0 || std::fflush(file)) failed = true;
}
inline bool Finish()
{
  if (file) { if (std::fclose(file)) failed = true; file = nullptr; }
  return !failed;
}
}
#endif
