// SPDX-License-Identifier: GPL-2.0-or-later
// Included inside AdventureOwnership. Count contributions; never write samples.
inline std::array<s64,192> accounting_other{};
struct AccountingCounts {
  u64 samples=0, owned_nonzero=0, aux_nonzero=0, other_nonzero=0;
  u64 baseline_nonzero=0, gap_nonzero=0, transform_nonzero=0, owned_equal=0, raw_equal=0;
  u64 transformed_equal=0, ledger_equal=0, first_residual=u64(-1);
  s64 gap_peak=0, transform_peak=0, residual_peak=0;
};
inline std::array<AccountingCounts,5> accounting_counts{};
inline std::array<s64,192> accounting_baseline{};
inline std::array<s64,192> accounting_last{}, accounting_gap{};
inline bool accounting_baseline_armed=false;
inline unsigned accounting_last_kind=0;
inline std::array<std::array<u64,7>,7> accounting_transitions{};
inline std::array<std::array<s64,7>,7> accounting_transition_peak{};
inline u64 accounting_resets=0, accounting_discarded_nonzero=0;
inline std::array<s64,192> accounting_transform{};
inline u64 accounting_compressor_calls=0;
// SetupProcessing clears the actual isolated bus. The ledger must follow that
// lifecycle, including outputs that were never emitted before the clear.
inline void ProbeReset() {
  if (!ProbeWindowActive()) return;
  ++accounting_resets;
  for(auto& t:probe_block) for(auto v:t) if(v) ++accounting_discarded_nonzero;
  for(auto& t:probe_block) t.fill(0);
  probe_aux.fill(0); accounting_other.fill(0); accounting_gap.fill(0); accounting_transform.fill(0);
  accounting_baseline_armed=false;
}
inline void ProbeEnsureBaseline(const int* left,const int* right,unsigned kind) {
  if (!ProbeWindowActive()) return;
  for(unsigned i=0;i<96;i++) for(unsigned ch=0;ch<2;ch++) {
    unsigned n=2*i+ch; s64 v=ch?right[i]:left[i];
    if(!accounting_baseline_armed) accounting_baseline[n]=v;
    else {
      s64 d=v-accounting_last[n]; accounting_gap[n]+=d;
      if(d) {
        ++accounting_transitions[accounting_last_kind][kind];
        s64 a=d<0?-d:d;
        if(a>accounting_transition_peak[accounting_last_kind][kind]) accounting_transition_peak[accounting_last_kind][kind]=a;
      }
    }
    accounting_last[n]=v;
  }
  accounting_baseline_armed=true;
  accounting_last_kind=kind;
}
inline void ProbeEndStep(const int* left,const int* right,unsigned kind) {
  if (!ProbeWindowActive()) return;
  for(unsigned i=0;i<96;i++) { accounting_last[2*i]=left[i]; accounting_last[2*i+1]=right[i]; }
  accounting_last_kind=kind;
}
// The compressor is a nonlinear bus transformation, not a separate voice.
struct ProbeTransformGuard {
  const int *l,*r; bool enabled; std::array<int,96> bl{},br{};
  ProbeTransformGuard(const int* left,const int* right):l(left),r(right),enabled(ProbeWindowActive()) {
    if(enabled) { ++accounting_compressor_calls; ProbeEnsureBaseline(l,r,6); std::copy_n(l,96,bl.begin()); std::copy_n(r,96,br.begin()); }
  }
  ~ProbeTransformGuard() {
    if(!enabled) return;
    for(unsigned i=0;i<96;i++) { accounting_transform[2*i]+=s64(l[i])-bl[i]; accounting_transform[2*i+1]+=s64(r[i])-br[i]; }
    ProbeEndStep(l,r,6);
  }
};
inline void ProbeOtherAdd(const int* before_l,const int* before_r,const int* left,const int* right) {
  if (!ProbeWindowActive()) return;
  for(unsigned i=0;i<96;i++) {
    accounting_other[2*i]+=s64(left[i])-before_l[i];
    accounting_other[2*i+1]+=s64(right[i])-before_r[i];
  }
}
inline void ProbeAccounting(const int* left,const int* right) {
  if (!ProbeWindowActive()) return;
  ProbeEnsureBaseline(left,right,3);
  auto& c=accounting_counts[std::min<unsigned>(probe_visits,4)];
  for(unsigned i=0;i<96;i++) for(unsigned ch=0;ch<2;ch++) {
    unsigned n=2*i+ch;
    s64 owned=0, bus=ch?right[i]:left[i];
    for(unsigned t=0;t<track_count && t<32;t++) owned+=probe_block[t][n];
    s64 aux=probe_aux[n], other=accounting_other[n], baseline=accounting_baseline[n];
    s64 gap=accounting_gap[n], transform=accounting_transform[n];
    s64 diff=bus-owned-aux-other-baseline-gap-transform;
    if(diff<0) diff=-diff;
    ++c.samples;
    if(owned) ++c.owned_nonzero;
    if(aux) ++c.aux_nonzero;
    if(other) ++c.other_nonzero;
    if(baseline) ++c.baseline_nonzero;
    if(gap) ++c.gap_nonzero;
    if(transform) ++c.transform_nonzero;
    if(bus==owned) ++c.owned_equal;
    if(bus==owned+aux+other) ++c.raw_equal;
    if(bus==owned+aux+other+transform) ++c.transformed_equal;
    if(!diff) ++c.ledger_equal;
    else if(c.first_residual==u64(-1)) c.first_residual=frame+i;
    if(diff>c.residual_peak) c.residual_peak=diff;
    s64 ag=gap<0?-gap:gap; if(ag>c.gap_peak) c.gap_peak=ag;
    s64 at=transform<0?-transform:transform; if(at>c.transform_peak) c.transform_peak=at;
  }
  accounting_baseline_armed=false;
  accounting_gap.fill(0);
  accounting_transform.fill(0);
}
inline void PrintAccounting(std::FILE* f) {
  std::fprintf(f,",\"accounting\":[");
  for(unsigned i=0;i<5;i++) {
    const auto& c=accounting_counts[i];
    std::fprintf(f,"%s{\"phase\":%u,\"channel_samples\":%llu,\"owned_nonzero\":%llu,\"aux_nonzero\":%llu,\"other_nonzero\":%llu,\"baseline_nonzero\":%llu,\"gap_nonzero\":%llu,\"transform_nonzero\":%llu,\"owned_equal\":%llu,\"raw_equal\":%llu,\"transformed_equal\":%llu,\"ledger_equal\":%llu,\"first_residual_frame\":%llu,\"gap_peak\":%lld,\"transform_peak\":%lld,\"residual_peak\":%lld}",
      i?",":"",i,(unsigned long long)c.samples,(unsigned long long)c.owned_nonzero,
      (unsigned long long)c.aux_nonzero,(unsigned long long)c.other_nonzero,(unsigned long long)c.baseline_nonzero,(unsigned long long)c.gap_nonzero,
      (unsigned long long)c.transform_nonzero,(unsigned long long)c.owned_equal,(unsigned long long)c.raw_equal,
      (unsigned long long)c.transformed_equal,(unsigned long long)c.ledger_equal,
      (unsigned long long)c.first_residual,(long long)c.gap_peak,(long long)c.transform_peak,(long long)c.residual_peak);
  }
  std::fprintf(f,"],\"gap_transitions\":[");
  for(unsigned a=0;a<7;a++) for(unsigned b=0;b<7;b++)
    std::fprintf(f,"%s{\"from\":%u,\"to\":%u,\"channel_samples\":%llu,\"peak\":%lld}",a||b?",":"",a,b,
      (unsigned long long)accounting_transitions[a][b],(long long)accounting_transition_peak[a][b]);
  std::fprintf(f,"],\"bus_resets\":%llu,\"discarded_nonzero_contributions\":%llu,\"compressor_calls\":%llu}",
    (unsigned long long)accounting_resets,(unsigned long long)accounting_discarded_nonzero,(unsigned long long)accounting_compressor_calls);
}
