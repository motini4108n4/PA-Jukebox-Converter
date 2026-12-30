// Diagnostic sink. No audio file is created.
#pragma once
#include <string>
namespace AdventureAXPcm {
inline bool Configure(const std::string& p) { return p.size()>=4 && p.substr(p.size()-4)==".wav"; }
inline void Tap(const int*,const int*) {}
inline bool Finish() { return true; }
}
