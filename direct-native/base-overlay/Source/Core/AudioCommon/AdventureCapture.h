// SPDX-License-Identifier: GPL-2.0-or-later
#pragma once

#include <string>

namespace AdventureCapture
{
// Configuration is set once, before the emulation core starts.
bool Configure(const std::string& path, unsigned seconds);
bool Enabled();
bool Complete();
bool SetStopFile(const std::string& path);
bool Failed();
}
