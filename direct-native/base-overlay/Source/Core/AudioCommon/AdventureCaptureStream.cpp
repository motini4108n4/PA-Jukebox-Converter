// SPDX-License-Identifier: GPL-2.0-or-later
#include "AudioCommon/AdventureCaptureStream.h"
#include "AudioCommon/AdventureCapture.h"

#include <algorithm>
#include <array>
#include <atomic>
#include <chrono>
#include <cstdint>
#include <cstdio>
#include <cwchar>
#include <string>
#include <vector>
#include <fcntl.h>
#include <io.h>
#include <share.h>
#include <sys/stat.h>
#include "Common/StringUtil.h"
#include "Common/FileUtil.h"

namespace
{
constexpr unsigned RATE = 48000;
std::string s_path;
std::string s_stop_file;
unsigned long long s_limit = 0;
std::atomic<bool> s_complete{false};
std::atomic<bool> s_failed{false};

void Put16(unsigned char* p, unsigned value)
{
  p[0] = static_cast<unsigned char>(value);
  p[1] = static_cast<unsigned char>(value >> 8);
}
void Put32(unsigned char* p, unsigned long value)
{
  for (unsigned i = 0; i < 4; ++i)
    p[i] = static_cast<unsigned char>(value >> (8 * i));
}
}

namespace AdventureCapture
{
bool Configure(const std::string& path, unsigned seconds)
{
  if (path.empty() || seconds == 0 || seconds > 3600 || !s_path.empty())
    return false;
  const auto dot = path.find_last_of('.');
  if (dot == std::string::npos)
    return false;
  const auto ext = path.substr(dot);
  if (ext != ".wav" && ext != ".flac")
    return false;
  s_path = path;
  s_limit = static_cast<unsigned long long>(seconds) * RATE;
  return true;
}
bool Enabled() { return !s_path.empty(); }
bool SetStopFile(const std::string& path)
{
  if (path.empty() || File::Exists(path)) return false;
  s_stop_file = path;
  return true;
}
bool Complete() { return s_complete.load() || s_failed.load() ||
                         (!s_stop_file.empty() && File::Exists(s_stop_file)); }
bool Failed() { return s_failed.load(); }
}

AdventureCaptureStream::~AdventureCaptureStream()
{
  SetRunning(false);
  Close();
}

bool AdventureCaptureStream::Init()
{
  // Exclusive creation protects existing outputs, including during a race.
  int fd = -1;
  const auto path = UTF8ToWString(s_path);
  if (_wsopen_s(&fd, path.c_str(), _O_CREAT | _O_EXCL | _O_RDWR | _O_BINARY,
                _SH_DENYRW, _S_IREAD | _S_IWRITE) != 0)
  {
    std::fprintf(stderr, "Cannot exclusively create capture output.\n");
    s_failed = true;
    return false;
  }
  m_file = _wfdopen(fd, L"w+b");
  if (!m_file)
  {
    _close(fd);
    s_failed = true;
    return false;
  }
  m_flac = s_path.ends_with(".flac");
  if (m_flac)
  {
    m_encoder = FLAC__stream_encoder_new();
    if (!m_encoder || !FLAC__stream_encoder_set_channels(m_encoder, 2) ||
        !FLAC__stream_encoder_set_bits_per_sample(m_encoder, 16) ||
        !FLAC__stream_encoder_set_sample_rate(m_encoder, RATE) ||
        !FLAC__stream_encoder_set_compression_level(m_encoder, 5))
    {
      std::fprintf(stderr, "Cannot initialize FLAC encoder.\n");
      s_failed = true;
      Close();
      return false;
    }
    // init_FILE transfers ownership even if initialization fails.
    std::FILE* output = m_file;
    m_file = nullptr;
    if (FLAC__stream_encoder_init_FILE(m_encoder, output, nullptr, nullptr) !=
        FLAC__STREAM_ENCODER_INIT_STATUS_OK)
    {
      std::fprintf(stderr, "Cannot initialize FLAC encoder.\n");
      s_failed = true;
      Close();
      return false;
    }
  }
  else if (!WriteHeader())
  {
    s_failed = true;
    Close();
    return false;
  }
  return true;
}

bool AdventureCaptureStream::WriteHeader()
{
  std::array<unsigned char, 44> h{};
  std::copy_n("RIFF", 4, h.begin());
  Put32(h.data() + 4, 36);
  std::copy_n("WAVEfmt ", 8, h.begin() + 8);
  Put32(h.data() + 16, 16);
  Put16(h.data() + 20, 1);
  Put16(h.data() + 22, 2);
  Put32(h.data() + 24, RATE);
  Put32(h.data() + 28, RATE * 4);
  Put16(h.data() + 32, 4);
  Put16(h.data() + 34, 16);
  std::copy_n("data", 4, h.begin() + 36);
  return std::fwrite(h.data(), 1, h.size(), m_file) == h.size();
}

bool AdventureCaptureStream::WriteFrames(const s16* samples, unsigned frames)
{
  if (m_flac)
  {
    std::array<FLAC__int32, 960> converted{};
    for (unsigned i = 0; i < frames * 2; ++i)
      converted[i] = samples[i];
    return FLAC__stream_encoder_process_interleaved(m_encoder, converted.data(), frames);
  }
  return std::fwrite(samples, sizeof(s16) * 2, frames, m_file) == frames;
}

void AdventureCaptureStream::Run()
{
  std::array<s16, 960> samples{};
  auto next = std::chrono::steady_clock::now();
  while (m_running && m_frames < s_limit)
  {
    const auto frames = static_cast<unsigned>(std::min<unsigned long long>(480, s_limit - m_frames));
    GetMixer()->Mix(samples.data(), frames);
    if (!WriteFrames(samples.data(), frames))
    {
      s_failed = true;
      break;
    }
    m_frames += frames;
    next += std::chrono::microseconds(static_cast<long long>(frames) * 1000000 / RATE);
    std::this_thread::sleep_until(next);
    // Avoid bursts if the host was suspended or severely delayed.
    if (std::chrono::steady_clock::now() - next > std::chrono::milliseconds(100))
      next = std::chrono::steady_clock::now();
  }
  if (m_frames == s_limit)
    s_complete = true;
}

bool AdventureCaptureStream::SetRunning(bool running)
{
  if (running)
  {
    if (m_running || s_failed || s_complete)
      return false;
    m_running = true;
    m_thread = std::thread([this] { Run(); });
  }
  else
  {
    m_running = false;
    if (m_thread.joinable())
      m_thread.join();
  }
  return true;
}

void AdventureCaptureStream::Close()
{
  if (m_encoder)
  {
    if (FLAC__stream_encoder_get_state(m_encoder) == FLAC__STREAM_ENCODER_OK &&
        !FLAC__stream_encoder_finish(m_encoder))
      s_failed = true;
    FLAC__stream_encoder_delete(m_encoder);
    m_encoder = nullptr;
  }
  if (m_file)
  {
    const auto bytes = static_cast<unsigned long>(m_frames * 4);
    std::array<unsigned char, 4> value{};
    if (std::fseek(m_file, 4, SEEK_SET) != 0)
      s_failed = true;
    Put32(value.data(), bytes + 36);
    if (std::fwrite(value.data(), 1, 4, m_file) != 4 || std::fseek(m_file, 40, SEEK_SET) != 0)
      s_failed = true;
    Put32(value.data(), bytes);
    if (std::fwrite(value.data(), 1, 4, m_file) != 4 || std::fclose(m_file) != 0)
      s_failed = true;
    m_file = nullptr;
  }
}
