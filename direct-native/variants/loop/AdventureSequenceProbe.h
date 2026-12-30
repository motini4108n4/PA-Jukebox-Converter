// SPDX-License-Identifier: GPL-2.0-or-later
#pragma once
#ifdef _WIN32
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <fcntl.h>
#include <io.h>
#include <share.h>
#include <sys/stat.h>
#include "Common/CommonTypes.h"
#include "Common/StringUtil.h"
#include "Core/CoreTiming.h"
#include "Core/HW/Memmap.h"
#include "Core/System.h"
#include "AdventureSequenceRead.h"

// Read-only discovery of resident sequence structures. This does not infer
// song loops from instrument sample wraps or from a guessed opcode value.
namespace AdventureSequenceProbe
{
inline bool scanned = false;
inline u32 be32(const u8* p)
{
  return (u32(p[0]) << 24) | (u32(p[1]) << 16) | (u32(p[2]) << 8) | p[3];
}
inline void Observe(Core::System& system)
{
  const char* path = std::getenv("ADVENTURE_V20_DISCOVERY");
  if (!path || scanned || system.GetPPCState().gpr[30] != 25 * 4)
    return;
  scanned = true;
  int fd = -1;
  if (_wsopen_s(&fd, UTF8ToWString(path).c_str(), _O_CREAT | _O_EXCL | _O_WRONLY | _O_TEXT,
                _SH_DENYRW, _S_IREAD | _S_IWRITE))
    return;
  std::FILE* f = _wfdopen(fd, L"w");
  if (!f) { _close(fd); return; }
  std::fprintf(f, "kind,ticks,address,track,start,end,bytes\n");
  const auto ticks = static_cast<unsigned long long>(system.GetCoreTiming().GetTicks());
  auto& mem = system.GetMemory();
  // Scan bounded mapped RAM only. Read no audio samples and write no guest state.
  for (u32 base : {0x80000000u, 0x90000000u})
  {
    const u32 length = base == 0x80000000u ? 0x01800000u : 0x04000000u;
    for (u32 off = 0; off < length; off += 0x100000)
    {
      const u8* p = mem.GetPointerForRange(base + off, 0x100000);
      if (!p) continue;
      const u8* end = p + 0x100000;
      const u8* q = p;
      while (q < end)
      {
        q = static_cast<const u8*>(std::memchr(q, 's', end - q));
        if (!q || end - q < 144) break;
        if (std::memcmp(q, "smdb", 4) || std::memcmp(q + 32, "BGM_PW_SYS_MENU", 15) ||
            std::memcmp(q + 64, "song", 4)) { ++q; continue; }
        u32 size = be32(q + 8), addr = base + off + static_cast<u32>(q - p);
        if (size < 144 || size > 0x100000 || size > static_cast<u32>(end - q))
        { ++q; continue; }
        std::fprintf(f, "sequence,%llu,%08X,-,0,0,%u\n", ticks, addr, size);
        AdventureSequenceRead::Arm(addr);
        u32 pos = 128, track = 0;
        while (pos <= size - 16)
        {
          u32 n = be32(q + pos + 12);
          if (n > size - pos - 16) break;
          if (!std::memcmp(q + pos, "trk ", 4) && n >= 4)
          {
            AdventureSequenceRead::AddTrack(addr,track,addr+pos+20,addr+pos+16+n);
            std::fprintf(f, "track,%llu,%08X,%u,%08X,%08X,%u\n",
                         ticks, addr, track++, addr + pos + 20, addr + pos + 16 + n, n - 4);
            pos = (pos + 16 + n + 3) & ~3u;
          }
          else pos += 16 + n;
        }
        ++q;
      }
    }
  }
  std::fprintf(f, "scan_complete,%llu,0,-,0,0,0\n", ticks);
  std::fclose(f);
}
}
#endif
