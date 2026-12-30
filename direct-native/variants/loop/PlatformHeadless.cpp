// Copyright 2018 Dolphin Emulator Project
// SPDX-License-Identifier: GPL-2.0-or-later

#include <cstdio>
#include <cstdlib>
#include <windows.h>
#include "Common/StringUtil.h"
#include <thread>

#ifdef _WIN32
#include "AudioCommon/AdventureCapture.h"
#endif
#include "Core/Core.h"
#include "Core/System.h"
#include "DolphinNoGUI/Platform.h"

namespace
{
class PlatformHeadless final : public Platform
{
public:
  void SetTitle(const std::string& title) override;
  void MainLoop() override;

  WindowSystemInfo GetWindowSystemInfo() const override;
};

void PlatformHeadless::SetTitle(const std::string& title)
{
  std::fprintf(stdout, "%s\n", title.c_str());
}

void PlatformHeadless::MainLoop()
{
  while (m_running.IsSet())
  {
#ifdef _WIN32
    if (const char* stop=std::getenv("ADVENTURE_V52_STOP"))
      if (GetFileAttributesW(UTF8ToWString(stop).c_str())!=INVALID_FILE_ATTRIBUTES) Stop();
    if (AdventureCapture::Enabled() && AdventureCapture::Complete())
      Stop();
#endif
    UpdateRunningFlag();
    Core::HostDispatchJobs(Core::System::GetInstance());
    std::this_thread::sleep_for(std::chrono::milliseconds(100));
  }
}

WindowSystemInfo PlatformHeadless::GetWindowSystemInfo() const
{
  WindowSystemInfo wsi;
  wsi.type = WindowSystemType::Headless;
  wsi.display_connection = nullptr;
  wsi.render_window = nullptr;
  wsi.render_surface = nullptr;
  return wsi;
}

}  // namespace

std::unique_ptr<Platform> Platform::CreateHeadlessPlatform()
{
  return std::make_unique<PlatformHeadless>();
}
