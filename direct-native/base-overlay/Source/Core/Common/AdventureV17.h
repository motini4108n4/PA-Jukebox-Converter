// SPDX-License-Identifier: GPL-2.0-or-later
// Private, opt-in WPAJ observation and one-shot floor-increment experiment.
#pragma once
#ifdef _WIN32
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <fcntl.h>
#include <io.h>
#include <share.h>
#include <sys/stat.h>
#include "Common/StringUtil.h"
#include "Core/CoreTiming.h"
#include "Core/HW/Memmap.h"
#include "Core/PowerPC/PowerPC.h"
#include "Core/State.h"
#include "Core/System.h"

namespace AdventureV17
{
// Published WPAJ "See Stairs Location" instruction, emulated for the isolated
// run only. The next instruction stores r0, so this matches li r0,255.
inline void ObserveStairs(Core::System& system)
{
  static const char* enabled = std::getenv("ADVENTURE_V17_STAIRS");
  static const char* base = std::getenv("ADVENTURE_V17_LOG");
  static std::FILE* log = nullptr;
  static bool attempted = false;
  static unsigned rows = 0;
  if (!enabled || std::strcmp(enabled,"1") || !base) return;
  auto& cpu = system.GetPPCState();
  auto& mem = system.GetMemory();
  const u32 global=cpu.gpr[13]-0x7acc, source=cpu.gpr[31];
  if (cpu.pc!=0x8006c34c || !mem.GetPointerForRange(global,4) ||
      !mem.GetPointerForRange(source+0x1cb,1) || mem.Read_U32(0x8006c348)!=0x881f01cb ||
      mem.Read_U32(cpu.pc)!=0x981e7eb5) return;
  const u32 state=mem.Read_U32(global);
  if (state<0x80000000 || state>0x93fd4790 || !mem.GetPointerForRange(state+0x2e8,2) ||
      mem.Read_U8(state+0x2e8)!=34 || mem.Read_U8(state+0x2e9)!=1) return;
  const u32 original=mem.Read_U8(source+0x1cb);
  if (cpu.gpr[0]!=original || original==255) return;
  if (!attempted)
  {
    attempted=true;
    int fd=-1;
    if (_wsopen_s(&fd,UTF8ToWString(std::string(base)+".stairs.csv").c_str(),
                  _O_CREAT|_O_EXCL|_O_WRONLY|_O_TEXT,_SH_DENYRW,_S_IREAD|_S_IWRITE)==0)
      log=_wfdopen(fd,L"w");
    if (fd>=0 && !log) _close(fd);
    if (log) std::fprintf(log,"ticks,pc,source,original,replacement\n");
  }
  if (!log) return;
  if (rows<100)
  {
    std::fprintf(log,"%llu,%08X,%08X,%u,255\n",
        static_cast<unsigned long long>(system.GetCoreTiming().GetTicks()),cpu.pc,source,original);
    if (std::fflush(log)) return;
    ++rows;
  }
  cpu.gpr[0]=255;
}

// Equivalent to the published WPAJ health hook, restricted to the observed
// dungeon and exact original instructions. No game file is modified.
inline void ObserveHealth(Core::System& system)
{
  static const char* enabled = std::getenv("ADVENTURE_V17_HEALTH");
  static const char* base = std::getenv("ADVENTURE_V17_LOG");
  static std::FILE* log = nullptr;
  static bool attempted = false;
  if (!enabled || std::strcmp(enabled, "1") || !base) return;
  auto& cpu = system.GetPPCState();
  auto& mem = system.GetMemory();
  const u32 global = cpu.gpr[13] - 0x7acc, target = cpu.gpr[25];
  if (cpu.pc != 0x8008fa14 || !mem.GetPointerForRange(global, 4) ||
      !mem.GetPointerForRange(target, 0x14) ||
      mem.Read_U32(0x8008fa0c) != 0xab590010 || mem.Read_U32(0x8008fa10) != 0x80150000 ||
      mem.Read_U32(cpu.pc) != 0x7c1a0000) return;
  const u32 state = mem.Read_U32(global);
  if (state < 0x80000000 || state > 0x93fd4790 || !mem.GetPointerForRange(state+0x2e8, 2) ||
      mem.Read_U8(state+0x2e8) != 34) return;
  const u32 hp = mem.Read_U16(target+0x10), maximum = mem.Read_U16(target+0x12);
  const u32 damage = cpu.gpr[0], kind = cpu.gpr[19];
  const bool apply = kind == 0 && maximum > 0 && maximum < 32768 && hp <= maximum;
  if (!attempted)
  {
    attempted = true;
    int fd = -1;
    if (_wsopen_s(&fd, UTF8ToWString(std::string(base)+".hp.csv").c_str(),
                  _O_CREAT|_O_EXCL|_O_WRONLY|_O_TEXT, _SH_DENYRW, _S_IREAD|_S_IWRITE) == 0)
      log = _wfdopen(fd, L"w");
    if (fd >= 0 && !log) _close(fd);
    if (log) std::fprintf(log,"ticks,pc,kind,target,hp,max_hp,damage,applied\n");
  }
  // Refuse to alter execution when the audit log cannot be written.
  if (!log) return;
  std::fprintf(log,"%llu,%08X,%u,%08X,%u,%u,%u,%u\n",
      static_cast<unsigned long long>(system.GetCoreTiming().GetTicks()),cpu.pc,kind,target,hp,maximum,damage,apply?1:0);
  if (std::fflush(log)) return;
  if (apply) { cpu.gpr[26] = maximum; cpu.gpr[0] = 0; }
}

inline void Observe(Core::System& system)
{
  static const char* path = std::getenv("ADVENTURE_V17_LOG");
  static const char* arm = std::getenv("ADVENTURE_V17_APPLY_LR");
  static const char* target_pair = std::getenv("ADVENTURE_V17_TARGET_PAIR");
  static std::FILE* log = nullptr;
  static bool attempted_open = false, applied = false;
  if (!path || !*path) return;
  if (!attempted_open)
  {
    attempted_open = true;
    int fd = -1;
    if (_wsopen_s(&fd, UTF8ToWString(path).c_str(), _O_CREAT | _O_EXCL | _O_WRONLY | _O_TEXT,
                  _SH_DENYRW, _S_IREAD | _S_IWRITE) == 0)
      log = _wfdopen(fd, L"w");
    if (fd >= 0 && !log) _close(fd);
    if (log) std::fprintf(log, "ticks,pc,lr,state,dungeon,floor,r0,r4,word_8153c568,applied\n");
  }
  if (!log) return;
  auto& cpu = system.GetPPCState();
  auto& mem = system.GetMemory();
  const u32 global = cpu.gpr[13] - 0x7acc;
  if (!mem.GetPointerForRange(global, 4)) return;
  const u32 state = mem.Read_U32(global);
  if (state < 0x80000000 || state > 0x93fd4790 || !mem.GetPointerForRange(state+0x2e8, 2)) return;
  const u32 dungeon = mem.Read_U8(state+0x2e8), floor = mem.Read_U8(state+0x2e9);
  const u32 word = mem.GetPointerForRange(0x8153c568, 4) ? mem.Read_U32(0x8153c568) : 0;
  const u32 lr = LR(cpu);
  bool changed = false;
  static bool saved_checkpoint = false;
  const char* checkpoint = std::getenv("ADVENTURE_V17_CHECKPOINT_SAVE");
  if (checkpoint && *checkpoint && !saved_checkpoint && !arm && cpu.pc == 0x80069fc4 &&
      dungeon == 34 && floor == 1 && cpu.gpr[4] == state && cpu.gpr[0] == 2 &&
      lr == 0x80069fb0 && mem.Read_U32(cpu.pc) == 0x980402e9)
  {
    // The runner supplies a new private path, never an existing game save.
    if (_waccess(UTF8ToWString(checkpoint).c_str(), 0) != 0)
    {
      saved_checkpoint = true;
      State::SaveAs(system, checkpoint);
    }
  }
  // This is the verified stb r0,0x2e9(r4) after the game's floor increment.
  // Only a previously observed caller may change 1 -> 2 into 1 -> 7 once.
  if (arm && *arm && !applied && cpu.pc == 0x80069fc4 && dungeon == 34 && floor == 1 &&
      cpu.gpr[4] == state && cpu.gpr[0] == 2 && mem.Read_U32(cpu.pc) == 0x980402e9 &&
      std::strtoul(arm, nullptr, 16) == lr)
  {
    // The only additional pair is a separately audited static table entry.
    // Leave the previous-floor bytes to the game's normal transition code.
    if (target_pair && std::strcmp(target_pair,"0201")==0)
    {
      mem.Write_U8(2,state+0x2e8);
      cpu.gpr[0]=1;
    }
    else
      cpu.gpr[0] = 7;
    applied = changed = true;
  }
  static u32 last_pc = 0, last_state = 0, last_pair = 0;
  const u32 pair = (dungeon << 8) | floor;
  if (changed || cpu.pc == 0x80069fc4 || cpu.pc != last_pc || state != last_state || pair != last_pair)
  {
    std::fprintf(log, "%llu,%08X,%08X,%08X,%u,%u,%08X,%08X,%08X,%u\n",
        static_cast<unsigned long long>(system.GetCoreTiming().GetTicks()), cpu.pc, lr, state,
        dungeon, floor, cpu.gpr[0], cpu.gpr[4], word, changed ? 1 : 0);
    std::fflush(log);
    last_pc = cpu.pc; last_state = state; last_pair = pair;
  }
}
}
#endif
