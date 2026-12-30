// SPDX-License-Identifier: GPL-2.0-or-later
// Local WPAJ content is exposed only through an explicit, read-only allowlist.
#pragma once
#ifdef _WIN32
#include <algorithm>
#include <cwctype>
#include <filesystem>
#include <optional>
#include <string>
#include "Common/StringUtil.h"

namespace AdventureReadOnlyContent
{
inline std::string root;

inline bool Configure(const std::string& source, const std::string& profile)
{
  namespace fs = std::filesystem;
  std::error_code ec;
  const auto src = fs::canonical(fs::path(UTF8ToWString(source)), ec);
  if (ec || !fs::is_directory(src, ec)) return false;
  const auto dst = fs::canonical(fs::path(UTF8ToWString(profile)), ec);
  if (ec || !fs::is_directory(dst, ec) || !fs::is_empty(dst, ec) || ec) return false;
  auto lower = [](const fs::path& p) {
    auto s = p.native();
    std::transform(s.begin(), s.end(), s.begin(), [](wchar_t c) { return std::towlower(c); });
    if (!s.empty() && s.back() != L'\\') s += L'\\';
    return s;
  };
  const auto a = lower(src), b = lower(dst);
  if (a.starts_with(b) || b.starts_with(a)) return false;
  if (!fs::is_regular_file(src / L"title/00010001/5750414a/content/title.tmd", ec) ||
      !fs::is_regular_file(src / L"ticket/00010001/5750414a.tik", ec) ||
      !fs::is_regular_file(src / L"shared1/content.map", ec)) return false;
  fs::create_directories(dst / L"Wii/title/00010001/5750414a/data", ec);
  if (ec) return false;
  fs::create_directories(dst / L"Wii/ticket/00010001", ec);
  if (ec) return false;
  root = WStringToUTF8(src.native());
  return true;
}

inline bool Protected(const std::string& path)
{
  if (root.empty()) return false;
  const auto under = [&path](const std::string& p) {
    return path == p || (path.starts_with(p) && path.size() > p.size() && path[p.size()] == '/');
  };
  return under("/title/00010001/5750414a/content") || under("/shared1") ||
         under("/ticket/00010001/5750414a.tik");
}

inline bool AppName(const std::string& s)
{
  return s.size() == 12 && s.substr(8) == ".app" &&
         std::all_of(s.begin(), s.begin() + 8, [](char c) {
           return (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f');
         });
}

inline std::optional<std::string> Resolve(const std::string& path)
{
  if (!Protected(path)) return std::nullopt;
  const std::string content = "/title/00010001/5750414a/content";
  if (path == content || path == content + "/title.tmd" ||
      path == "/shared1" || path == "/shared1/content.map" ||
      path == "/ticket/00010001/5750414a.tik")
    return root + path;
  if (path.starts_with(content + "/") && AppName(path.substr(content.size() + 1)))
    return root + path;
  if (path.starts_with("/shared1/") && AppName(path.substr(9)))
    return root + path;
  return std::nullopt;
}
}
#endif
