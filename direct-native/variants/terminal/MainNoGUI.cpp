// Copyright 2008 Dolphin Emulator Project
// SPDX-License-Identifier: GPL-2.0-or-later

#include "DolphinNoGUI/Platform.h"

#include <OptionParser.h>
#include <charconv>
#include <csignal>
#include <string_view>
#include <cstdio>
#include <string>
#include <vector>

#ifndef _WIN32
#include <unistd.h>
#else
#include <windows.h>
#endif

#ifdef _WIN32
#include <cstdlib>
#include <cstring>
#include "AudioCommon/AdventureCapture.h"
#include "DolphinNoGUI/AdventureAnalyze.h"
#include "Common/AdventureAX.h"
#include "Common/AdventureCallTrace.h"
#include "Common/AdventureWatchTrace.h"
#include "Common/AdventureSongTrace.h"
#include "AdventureSequenceRead.h"
#include "Common/AdventureSceneTrace.h"
#include "Common/AdventureReadOnlyContent.h"
#include "Common/Logging/LogManager.h"
#include "Core/Config/MainSettings.h"
#include "Core/PowerPC/BreakPoints.h"
#include "DolphinNoGUI/AdventureTranscode.h"
#include "Common/AdventureProbe.h"
#endif
#include "Common/ScopeGuard.h"
#include "Core/Boot/Boot.h"
#include "Core/BootManager.h"
#include "Core/Core.h"
#include "Core/DolphinAnalytics.h"
#include "Core/Host.h"
#include "Core/System.h"

#include "UICommon/CommandLineParse.h"
#ifdef USE_DISCORD_PRESENCE
#include "UICommon/DiscordPresence.h"
#endif
#include "UICommon/UICommon.h"

static std::unique_ptr<Platform> s_platform;

static void signal_handler(int)
{
  constexpr char message[] = "A signal was received. A second signal will force Dolphin to stop.\n";
#ifdef _WIN32
  puts(message);
#else
  if (write(STDERR_FILENO, message, sizeof(message)) < 0)
  {
  }
#endif

  s_platform->RequestShutdown();
}

std::vector<std::string> Host_GetPreferredLocales()
{
  return {};
}

void Host_PPCSymbolsChanged()
{
}

void Host_PPCBreakpointsChanged()
{
}

bool Host_UIBlocksControllerState()
{
  return false;
}

void Host_Message(const HostMessageID id)
{
  if (id == HostMessageID::WMUserStop)
    s_platform->Stop();
}

void Host_UpdateTitle(const std::string& title)
{
  s_platform->SetTitle(title);
}

void Host_UpdateDisasmDialog()
{
}

void Host_JitCacheInvalidation()
{
}

void Host_JitProfileDataWiped()
{
}

void Host_RequestRenderWindowSize(int width, int height)
{
}

bool Host_RendererHasFocus()
{
  return s_platform->IsWindowFocused();
}

bool Host_RendererHasFullFocus()
{
  // Mouse capturing isn't implemented
  return Host_RendererHasFocus();
}

bool Host_RendererIsFullscreen()
{
  return s_platform->IsWindowFullscreen();
}

bool Host_TASInputHasFocus()
{
  return false;
}

void Host_YieldToUI()
{
}

void Host_TitleChanged()
{
#ifdef USE_DISCORD_PRESENCE
  Discord::UpdateDiscordPresence();
#endif
}

void Host_UpdateDiscordClientID(const std::string& client_id)
{
#ifdef USE_DISCORD_PRESENCE
  Discord::UpdateClientID(client_id);
#endif
}

bool Host_UpdateDiscordPresenceRaw(const std::string& details, const std::string& state,
                                   const std::string& large_image_key,
                                   const std::string& large_image_text,
                                   const std::string& small_image_key,
                                   const std::string& small_image_text,
                                   const int64_t start_timestamp, const int64_t end_timestamp,
                                   const int party_size, const int party_max)
{
#ifdef USE_DISCORD_PRESENCE
  return Discord::UpdateDiscordPresenceRaw(details, state, large_image_key, large_image_text,
                                           small_image_key, small_image_text, start_timestamp,
                                           end_timestamp, party_size, party_max);
#else
  return false;
#endif
}

std::unique_ptr<GBAHostInterface> Host_CreateGBAHost(std::weak_ptr<HW::GBA::Core> core)
{
  return nullptr;
}

static std::unique_ptr<Platform> GetPlatform(const optparse::Values& options)
{
#ifdef _WIN32
  if (AdventureCapture::Enabled())
    return Platform::CreateHeadlessPlatform();
#endif
  std::string platform_name = static_cast<const char*>(options.get("platform"));

#if HAVE_X11
  if (platform_name == "x11" || platform_name.empty())
    return Platform::CreateX11Platform();
#endif

#ifdef __linux__
  if (platform_name == "fbdev" || platform_name.empty())
    return Platform::CreateFBDevPlatform();
#endif

#ifdef _WIN32
  if (platform_name == "win32" || platform_name.empty())
    return Platform::CreateWin32Platform();
#endif
#ifdef __APPLE__
  if (platform_name == "macos" || platform_name.empty())
    return Platform::CreateMacOSPlatform();
#endif

  if (platform_name == "headless" || platform_name.empty())
    return Platform::CreateHeadlessPlatform();

  return nullptr;
}

#ifdef _WIN32
#define main app_main
#endif

int main(const int argc, char* argv[])
{
#ifdef _WIN32
  if (argc == 4 && std::string_view(argv[1]) == "--wav-to-flac")
    return AdventureWavToFlac(argv[2], argv[3]);
  if (argc == 3 && std::string_view(argv[1]) == "--analyze")
    return AdventureAnalyze(argv[2]);
#endif
  const auto parser =
      CommandLineParse::CreateParser(CommandLineParse::ParserOptions::OmitGUIOptions);
  parser->add_option("-p", "--platform")
      .action("store")
      .help("Window platform to use [%choices]")
      .choices({"headless"
#ifdef __linux__
                ,
                "fbdev"
#endif
#if HAVE_X11
                ,
                "x11"
#endif
#ifdef _WIN32
                ,
                "win32"
#endif
#ifdef __APPLE__
                ,
                "macos"
#endif
      });

#ifdef _WIN32
  parser->add_option("--readonly-wii-content").action("store").help("Read-only WPAJ Wii content root");
  parser->add_option("--scene-self-test").action("store_true").help("Check scene configuration without a game");
  parser->add_option("--scene-trace").action("store").help("New WPAJ scene metadata CSV");
  parser->add_option("--song-trace").action("store").help("New WPAJ SMD lookup metadata CSV");
  parser->add_option("--watch-trace").action("store").help("New write-context metadata CSV");
  parser->add_option("--watch-running").action("store").help("Observed AX running flag address in hex");
  parser->add_option("--call-trace").action("store").help("New DSP call-context metadata CSV");
  parser->add_option("--ax-trace").action("store").help("New Wii AX metadata CSV");
  parser->add_option("--ax-select").action("store").help("Allowed raw AX end addresses file");
  parser->add_option("--live-input").action("store").help("Live Wii input token and mask file");
  parser->add_option("--input-script").action("store").help("Wii button schedule file");
  parser->add_option("--probe-dir").action("store").help("Existing private screenshot directory");
  parser->add_option("--capture").action("store").help("New .wav or .flac output file");
  parser->add_option("--stop-file").action("store").help("Optional new graceful-stop marker");
  parser->add_option("--capture-seconds").action("store").help("Capture duration in seconds (1-3600)");
#endif
  optparse::Values& options = CommandLineParse::ParseArguments(parser.get(), argc, argv);
#ifdef _WIN32
  // Only these two in-memory speed settings are accepted with read-only WPAJ.
  // All path, debugging, and other configuration overrides remain rejected.
  bool safe_speed_config=false;
  if (options.is_set("config"))
  {
    const auto configs=options.all("config");
    bool speed=false, unmute=false, other=false;
    for (const auto& value:configs)
    {
      if (value=="Dolphin.Core.EmulationSpeed=0.0" && !speed) speed=true;
      else if (value=="Dolphin.DSP.MuteOnDisabledSpeedLimit=False" && !unmute) unmute=true;
      else other=true;
    }
    safe_speed_config=speed && unmute && !other && configs.size()==2;
  }
  if (options.is_set("readonly_wii_content"))
  {
    const char* checkpoint = std::getenv("ADVENTURE_V17_CHECKPOINT_LOAD");
    const bool verified_checkpoint = options.is_set("save_state") && checkpoint &&
        std::strcmp(checkpoint, static_cast<const char*>(options.get("save_state"))) == 0;
    if (!options.is_set("user") || !options.is_set("nand_title") ||
        std::string(static_cast<const char*>(options.get("nand_title"))) != "000100015750414a" ||
        !options.is_set("platform") ||
        std::string(static_cast<const char*>(options.get("platform"))) != "headless" ||
        options.is_set("exec") || (options.is_set("save_state") && !verified_checkpoint) || (options.is_set("config") && !safe_speed_config) || options.is_set("scene_self_test") || !parser->args().empty() ||
        !AdventureReadOnlyContent::Configure(static_cast<const char*>(options.get("readonly_wii_content")),
                                              static_cast<const char*>(options.get("user"))))
    { std::fprintf(stderr, "Read-only content requires a separate existing empty -u directory and WPAJ NAND title.\n"); return 2; }
  }
  if (options.is_set("scene_self_test") &&
      (!options.is_set("scene_trace") || !options.is_set("user") ||
       !options.is_set("platform") ||
       std::string(static_cast<const char*>(options.get("platform"))) != "headless" ||
       options.is_set("exec") || options.is_set("nand_title") ||
       options.is_set("save_state") || !parser->args().empty()))
  { std::fprintf(stderr, "Scene self-test requires headless mode without a game.\n"); return 2; }
  if (options.is_set("scene_trace") && (!options.is_set("user") ||
      !(std::string(static_cast<const char*>(options.get("video_backend"))) == "Null" ||
        (options.is_set("probe_dir") && std::string(static_cast<const char*>(options.get("video_backend"))) == "D3D")) ||
      !AdventureSceneTrace::Configure(static_cast<const char*>(options.get("scene_trace")))))
  { std::fprintf(stderr, "Scene trace requires isolated -u, Null video and a new file.\n"); return 2; }
  if (options.is_set("song_trace") && (!options.is_set("user") ||
      (std::string(static_cast<const char*>(options.get("video_backend"))) != "Null" &&
       !(options.is_set("probe_dir") && std::string(static_cast<const char*>(options.get("video_backend"))) == "D3D")) ||
      !AdventureSongTrace::Configure(static_cast<const char*>(options.get("song_trace")))))
  { std::fprintf(stderr, "Song trace requires isolated -u, Null or D3D with probe, and a new file.\n"); return 2; }
  u32 watch_address = 0;
  if (options.is_set("watch_trace") || options.is_set("watch_running"))
  {
    const std::string video = static_cast<const char*>(options.get("video_backend"));
    if (!options.is_set("watch_trace") || !options.is_set("watch_running") || !options.is_set("user") ||
        (video != "Null" && !(video == "D3D" && options.is_set("probe_dir") &&
                               options.is_set("readonly_wii_content"))))
    { std::fprintf(stderr, "Watch requires -u, -v Null and both watch options.\n"); return 2; }
    const std::string value = static_cast<const char*>(options.get("watch_running"));
    const auto parsed = std::from_chars(value.data(), value.data() + value.size(), watch_address, 16);
    if (parsed.ec != std::errc{} || parsed.ptr != value.data() + value.size() ||
        !AdventureWatchTrace::Configure(static_cast<const char*>(options.get("watch_trace")), watch_address))
    { std::fprintf(stderr, "Invalid watch address or existing output.\n"); return 2; }
  }
  if (options.is_set("call_trace") &&
      (!options.is_set("user") || std::string(static_cast<const char*>(options.get("video_backend"))) != "Null" ||
       !AdventureCallTrace::Configure(static_cast<const char*>(options.get("call_trace")))))
  {
    std::fprintf(stderr, "Call trace requires -u, -v Null and a new output path.\n");
    return 2;
  }
  if (options.is_set("ax_trace") || options.is_set("ax_select"))
  {
    const std::string video = static_cast<const char*>(options.get("video_backend"));
    const bool visual_probe = video == "D3D" && options.is_set("probe_dir");
    if (!options.is_set("user") || (video != "Null" && !visual_probe) ||
        !AdventureAX::Configure(options.is_set("ax_trace") ? static_cast<const char*>(options.get("ax_trace")) : "",
                                options.is_set("ax_select") ? static_cast<const char*>(options.get("ax_select")) : ""))
    {
      std::fprintf(stderr, "AX diagnostics require -u, Null or D3D with probe, and valid new trace/select paths.\n");
      return 2;
    }
  }
  if (options.is_set("live_input") &&
      (options.is_set("input_script") || !AdventureProbe::SetLive(static_cast<const char*>(options.get("live_input")))))
  {
    std::fprintf(stderr, "Invalid or conflicting live input file.\n");
    return 2;
  }
  if (options.is_set("input_script") &&
      !AdventureProbe::LoadScript(static_cast<const char*>(options.get("input_script"))))
  {
    std::fprintf(stderr, "Invalid input script.\n");
    return 2;
  }
  if (options.is_set("probe_dir") &&
      !AdventureProbe::SetDirectory(static_cast<const char*>(options.get("probe_dir"))))
  {
    std::fprintf(stderr, "Invalid probe directory.\n");
    return 2;
  }
  if ((options.is_set("capture") || options.is_set("capture_seconds")) && !options.is_set("user"))
  {
    std::fprintf(stderr, "An isolated -u user directory is required for capture.\n");
    return 2;
  }
  if (options.is_set("capture") || options.is_set("capture_seconds"))
  {
    if (!options.is_set("capture") || !options.is_set("capture_seconds"))
    {
      std::fprintf(stderr, "Both --capture and --capture-seconds are required.\n");
      return 2;
    }
    const std::string duration = static_cast<const char*>(options.get("capture_seconds"));
    unsigned seconds = 0;
    const auto result = std::from_chars(duration.data(), duration.data() + duration.size(), seconds);
    if (result.ec != std::errc{} || result.ptr != duration.data() + duration.size() ||
        (std::string(static_cast<const char*>(options.get("video_backend"))) != "Null" &&
         (AdventureProbe::directory.empty() ||
          std::string(static_cast<const char*>(options.get("video_backend"))) != "D3D")) ||
        !AdventureCapture::Configure(static_cast<const char*>(options.get("capture")), seconds))
    {
      std::fprintf(stderr, "Use -v Null, a new .wav/.flac path and duration 1-3600.\n");
      return 2;
    }
  }
  if (options.is_set("stop_file") && (!AdventureCapture::Enabled() ||
      !AdventureCapture::SetStopFile(static_cast<const char*>(options.get("stop_file")))))
  { std::fprintf(stderr, "Invalid stop marker.\n"); return 2; }
#endif
  std::vector<std::string> args = parser->args();

  std::optional<std::string> save_state_path;
  if (options.is_set("save_state"))
  {
    save_state_path = static_cast<const char*>(options.get("save_state"));
  }

  std::unique_ptr<BootParameters> boot;
  bool game_specified = false;
  if (options.is_set("exec"))
  {
    const std::list<std::string> paths_list = options.all("exec");
    const std::vector<std::string> paths{std::make_move_iterator(std::begin(paths_list)),
                                         std::make_move_iterator(std::end(paths_list))};
    boot = BootParameters::GenerateFromFile(
        paths, BootSessionData(save_state_path, DeleteSavestateAfterBoot::No));
    game_specified = true;
  }
  else if (options.is_set("nand_title"))
  {
    const std::string hex_string = static_cast<const char*>(options.get("nand_title"));
    if (hex_string.length() != 16)
    {
      fprintf(stderr, "Invalid title ID\n");
      parser->print_help();
      return 1;
    }
    const u64 title_id = std::stoull(hex_string, nullptr, 16);
    boot = std::make_unique<BootParameters>(BootParameters::NANDTitle{title_id});
  }
  else if (args.size())
  {
    boot = BootParameters::GenerateFromFile(
        args.front(), BootSessionData(save_state_path, DeleteSavestateAfterBoot::No));
    args.erase(args.begin());
    game_specified = true;
  }
  else if (!options.is_set("scene_self_test"))
  {
    parser->print_help();
    return 0;
  }

  std::string user_directory;
  if (options.is_set("user"))
    user_directory = static_cast<const char*>(options.get("user"));

  s_platform = GetPlatform(options);
  if (!s_platform || !s_platform->Init())
  {
    fprintf(stderr, "No platform found, or failed to initialize.\n");
    return 1;
  }

  const WindowSystemInfo wsi = s_platform->GetWindowSystemInfo();

  UICommon::SetUserDirectory(user_directory);
#ifdef _WIN32
  if (options.is_set("readonly_wii_content")) UICommon::CreateDirectories();
#endif
  UICommon::Init();
#ifdef _WIN32
  if (options.is_set("readonly_wii_content"))
  {
    auto* log = Common::Log::LogManager::GetInstance();
    log->SetConfigLogLevel(Common::Log::LogLevel::LINFO);
    log->EnableListener(Common::Log::LogListener::FILE_LISTENER, true);
    log->SetEnable(Common::Log::LogType::IOS_FS, true);
    log->SetEnable(Common::Log::LogType::IOS_ES, true);
    log->SetEnable(Common::Log::LogType::IOS_WC24, true);
  }
  if (options.is_set("scene_trace") && !Config::IsDebuggingEnabled())
  { std::fprintf(stderr, "Scene trace requires debugging mode.\n"); return 2; }
#endif
#ifdef _WIN32
  if (options.is_set("scene_self_test"))
  {
    const bool ok = Config::IsDebuggingEnabled() && AdventureSceneTrace::Finish();
    UICommon::Shutdown();
    s_platform.reset();
    std::fprintf(stdout, "Scene configuration self-test: %s\n", ok ? "PASS" : "FAIL");
    return ok ? 0 : 2;
  }
#endif
  UICommon::InitControllers(wsi);

  Common::ScopeGuard ui_common_guard([] {
    UICommon::ShutdownControllers();
    UICommon::Shutdown();
  });

  if (save_state_path && !game_specified)
  {
    fprintf(stderr, "A save state cannot be loaded without specifying a game to launch.\n");
    return 1;
  }

  auto core_state_changed_hook = Core::AddOnStateChangedCallback([](const Core::State state) {
    if (state == Core::State::Uninitialized)
      s_platform->Stop();
  });

#ifdef _WIN32
  std::signal(SIGINT, signal_handler);
  std::signal(SIGTERM, signal_handler);
#else
  // Shut down cleanly on SIGINT and SIGTERM
  struct sigaction sa;
  sa.sa_handler = signal_handler;
  sigemptyset(&sa.sa_mask);
  sa.sa_flags = SA_RESTART | SA_RESETHAND;
  sigaction(SIGINT, &sa, nullptr);
  sigaction(SIGTERM, &sa, nullptr);
#endif

  DolphinAnalytics::Instance().ReportDolphinStart("nogui");

  if (!BootManager::BootCore(Core::System::GetInstance(), std::move(boot), wsi))
  {
    fprintf(stderr, "Could not boot the specified file\n");
    return 1;
  }

#ifdef USE_DISCORD_PRESENCE
  Discord::UpdateDiscordPresence();
#endif

#ifdef _WIN32
  if (options.is_set("song_trace"))
  {
    Core::System::GetInstance().GetPowerPC().GetBreakPoints().Add(0x80052e2c, false, false, std::nullopt);
    Core::System::GetInstance().GetPowerPC().GetBreakPoints().Add(0x80052a64, false, false, std::nullopt);
    Core::System::GetInstance().GetPowerPC().GetBreakPoints().Add(0x80052e60, false, false, std::nullopt);
    Core::System::GetInstance().GetPowerPC().GetBreakPoints().Add(0x80052eb8, false, false, std::nullopt);
  }
  if (options.is_set("scene_trace"))
  {
    auto& bp = Core::System::GetInstance().GetPowerPC().GetBreakPoints();
    for (u32 addr : {0x801854fc, 0x80185770, 0x80185a68, 0x80052a90, 0x80069fc4, 0x8008fa14})
      bp.Add(addr, false, false, std::nullopt);
    if (std::getenv("ADVENTURE_V17_STAIRS")) bp.Add(0x8006c34c, false, false, std::nullopt);
  }
  {
    u32 first=0,last=0;
    if (AdventureSequenceRead::Range(first,last)) {
      TMemCheck check; check.start_address=first; check.end_address=last-1;
      check.is_ranged=true; check.is_break_on_read=true; check.break_on_hit=false;
      Core::System::GetInstance().GetPowerPC().GetMemChecks().Add(std::move(check));
    }
  }
  if (AdventureOwnership::Enabled()) {
    auto& bp=Core::System::GetInstance().GetPowerPC().GetBreakPoints();
    bp.Add(0x80052e60,false,false,std::nullopt);
    bp.Add(0x80052eb8,false,false,std::nullopt);
    bp.Add(0x80052de8,false,false,std::nullopt);
    bp.Add(0x8031d42c,false,false,std::nullopt);
    bp.Add(0x8031d5fc,false,false,std::nullopt);
    bp.Add(0x80321020,false,false,std::nullopt);
  }
  if (watch_address)
  {
    TMemCheck check;
    check.start_address = watch_address;
    check.end_address = watch_address + 1;
    check.is_ranged = true;
    check.is_break_on_write = true;
    Core::System::GetInstance().GetPowerPC().GetMemChecks().Add(std::move(check));
  }
#endif

  s_platform->MainLoop();
  Core::Stop(Core::System::GetInstance());

  Core::Shutdown(Core::System::GetInstance());
  s_platform.reset();
#ifdef _WIN32
  if (!AdventureOwnership::Finish() || !AdventureAX::Finish() || !AdventureCallTrace::Finish() || !AdventureWatchTrace::Finish() || !AdventureSongTrace::Finish() || !AdventureSceneTrace::Finish()) return 2;
#endif

#ifdef _WIN32
  if (AdventureCapture::Enabled() && (AdventureCapture::Failed() || !AdventureCapture::Complete()))
  {
    std::fprintf(stderr, "Capture failed or stopped before the requested duration.\n");
    return 2;
  }
#endif
  return 0;
}

#ifdef _WIN32
int wmain(int, wchar_t*[], wchar_t*[])
{
  std::vector<std::string> args = Common::CommandLineToUtf8Argv(GetCommandLineW());
  const int argc = static_cast<int>(args.size());
  std::vector<char*> argv(args.size());
  for (size_t i = 0; i < args.size(); ++i)
    argv[i] = args[i].data();

  return main(argc, argv.data());
}

#undef main
#endif
