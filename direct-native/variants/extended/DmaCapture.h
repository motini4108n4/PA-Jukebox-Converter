// SPDX-License-Identifier: GPL-2.0-or-later

// Opt-in continuous private diagnostic capture of directly matched DMA blocks.

#pragma once

#include <array>

#include <cstdio>

#include <cstdlib>
#include <string>

#include <cstring>

#include <cstdint>

#include <fcntl.h>

#include <io.h>

#include <share.h>

#include <sys/stat.h>

#include "Common/StringUtil.h"

namespace AdventureDmaCapture {

using U64=std::uint64_t;

inline std::FILE* file=nullptr;

inline bool requested=false, attempted=false, complete=false, failed=false;

inline U64 first=0,next=0,frames=0;

inline void Put16(unsigned char* p,unsigned v) { p[0]=v; p[1]=v>>8; }

inline void Put32(unsigned char* p,unsigned v) { for(unsigned i=0;i<4;i++) p[i]=v>>(8*i); }

inline bool Header() {

  std::array<unsigned char,44> h{};

  std::memcpy(h.data(),"RIFF",4); Put32(h.data()+4,36+unsigned(frames*4));

  std::memcpy(h.data()+8,"WAVEfmt ",8); Put32(h.data()+16,16); Put16(h.data()+20,1);

  Put16(h.data()+22,2); Put32(h.data()+24,32000); Put32(h.data()+28,128000);

  Put16(h.data()+32,4); Put16(h.data()+34,16); std::memcpy(h.data()+36,"data",4);

  Put32(h.data()+40,unsigned(frames*4));

  return !std::fseek(file,0,SEEK_SET) && std::fwrite(h.data(),1,h.size(),file)==h.size() && !std::fflush(file);

}

inline void Close(bool ok) {

  if(!file) return;

  bool header=Header(); int closed=std::fclose(file); file=nullptr;

  complete=ok && header && closed==0 && !failed;

  if(!complete) failed=true;

}

inline void Block(U64 ax,const unsigned char* bytes,bool direct,U64 start,U64 stop) {

  static const std::string capture_path=[](){const char* p=std::getenv("ADVENTURE_DMA_CAPTURE");return p?std::string(p):std::string();}();
  const char* path=capture_path.c_str();

  if(!path || !*path) return;

  requested=true;

  if(!start || ax<start || complete || failed) return;

  if(!attempted) {

    attempted=true;

    if(ax!=start || !direct) { failed=true; return; }

    int fd=-1;

    if(_wsopen_s(&fd,UTF8ToWString(path).c_str(),_O_CREAT|_O_EXCL|_O_WRONLY|_O_BINARY,

                 _SH_DENYRW,_S_IREAD|_S_IWRITE)) { failed=true; return; }

    file=_fdopen(fd,"wb");

    if(!file) { _close(fd); failed=true; return; }

    first=next=ax;

    if(!Header() || std::fseek(file,44,SEEK_SET)) { failed=true; Close(false); return; }

  }

  if(!file) return;

  if(stop && ax>=stop) { Close(ax==stop && next==stop); return; }

  if(!direct || !bytes || ax!=next || frames>55000000) { failed=true; Close(false); return; }

  // Wii AI DMA stores big-endian R,L. WAV PCM uses little-endian L,R.

  std::array<unsigned char,32> pcm{};

  for(unsigned i=0;i<8;i++) {

    pcm[4*i]=bytes[4*i+3]; pcm[4*i+1]=bytes[4*i+2];

    pcm[4*i+2]=bytes[4*i+1]; pcm[4*i+3]=bytes[4*i];

  }

  if(std::fwrite(pcm.data(),1,pcm.size(),file)!=pcm.size()) { failed=true; Close(false); return; }

  frames+=8; next+=8;

}

inline void Print(std::FILE* out) {

  if(file) Close(false);

  std::fprintf(out,",\"private_capture\":{\"requested\":%s,\"complete\":%s,\"failed\":%s,"

    "\"first_ax_frame\":%llu,\"next_ax_frame\":%llu,\"frames\":%llu}",

    requested?"true":"false",complete?"true":"false",failed?"true":"false",

    (unsigned long long)first,(unsigned long long)next,(unsigned long long)frames);

}

}

