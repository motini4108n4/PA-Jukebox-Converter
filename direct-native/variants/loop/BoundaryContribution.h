// SPDX-License-Identifier: GPL-2.0-or-later
#pragma once
namespace AdventureOwnership {
struct BoundaryContribution { bool enabled=false; u32 track=0; std::array<int,96> l{},r{}; };
inline BoundaryContribution BeginContribution(u32 pb,const int* l,const int* r) {
  BoundaryContribution b;
  if (!ProbeWindowActive()) return b;
  ProbeEnsureBaseline(l,r,1);
  auto it=owner_by_pb.find(pb);
  b.enabled=true; b.track=32;
  if (it!=owner_by_pb.end() && boundary_tracks.contains(it->second)) b.track=boundary_tracks[it->second];
  std::copy_n(l,96,b.l.begin()); std::copy_n(r,96,b.r.begin()); return b;
}
inline void EndContribution(const BoundaryContribution& b,const int* l,const int* r) {
  if(!b.enabled) return;
  if(b.track<32) ProbeAdd(b.track,b.l.data(),b.r.data(),l,r);
  else ProbeOtherAdd(b.l.data(),b.r.data(),l,r);
  ProbeEndStep(l,r,1);
}
}
