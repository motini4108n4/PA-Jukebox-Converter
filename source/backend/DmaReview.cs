// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace AdventureExport {
public sealed class DmaMarker { public long ax_frame {get;set;} public long dma_frame {get;set;} public bool mapped {get;set;} }
public sealed class DmaEvidence {
    public long direct {get;set;} public long unique_content {get;set;} public long ambiguous {get;set;}
    public long missing {get;set;} public long contiguous {get;set;} public long repeated {get;set;}
    public long backward {get;set;} public long forward {get;set;} public DmaMarker[] markers {get;set;} public long[] dma_minus_ax_frames {get;set;}
}
public sealed class DmaPrivateCapture {
    public bool requested {get;set;} public bool complete {get;set;} public bool failed {get;set;}
    public long first_ax_frame {get;set;} public long next_ax_frame {get;set;} public long frames {get;set;}
}
public sealed class DmaReturn {
    public bool matched {get;set;} public long mark {get;set;} public long end {get;set;} public long resume {get;set;}
    public long resume_frame {get;set;} public long resume_tick {get;set;}
}
public sealed class DmaTrack {
    public int track {get;set;} public int marks {get;set;} public int ends {get;set;} public int returns {get;set;}
    public DmaReturn[] observations {get;set;}
}
public sealed class DmaSummary {
    public int tracks {get;set;} public DmaEvidence dma_evidence {get;set;}
    public DmaPrivateCapture private_capture {get;set;} public DmaTrackGroup loop_targets {get;set;}
    public DmaStream dvd_stream {get;set;}
    public DmaAuditGroup intro_audit {get;set;}
    public DmaNoteGroup note_contributions {get;set;}
    public DmaAuxGroup aux_content {get;set;} public DmaDryGroup dry_route_audit {get;set;}
}
public sealed class DmaDryGroup {
    public bool enabled {get;set;} public long selected_pb_blocks {get;set;}
    public long bypassed_mix_returns {get;set;} public long bypassed_upload_returns {get;set;}
    public long[] selected_route_changes {get;set;}
}
public sealed class DmaAuxGroup { public DmaAuxRoute[] routes {get;set;} }
public sealed class DmaAuxRoute { public int route {get;set;} public long zero {get;set;}
    public long same_address {get;set;} public long other_address {get;set;} public long unknown {get;set;} }
public sealed class DmaAuditGroup { public DmaAuditTrack[] tracks {get;set;} }
public sealed class DmaAuditTrack { public int track {get;set;} public bool note {get;set;} public long accepted_blocks {get;set;} public long rejected_blocks {get;set;} }
public sealed class DmaNoteGroup { public DmaNoteTrack[] tracks {get;set;} }
public sealed class DmaNoteTrack { public int track {get;set;} public DmaNotePass[] passes {get;set;} }
public sealed class DmaNotePass {
    public bool observed {get;set;} public long mark_frame {get;set;}
    public double first_contribution_frame {get;set;} public long note_tick {get;set;}
    public long apply_frame {get;set;} public int apply_offset {get;set;} public long voices {get;set;}
    public long event_allocations {get;set;} public string event_sum {get;set;} public string event_xor {get;set;} public long[][] event_offsets {get;set;} public long event_trace_dropped {get;set;}
}
public sealed class DmaTrackGroup { public DmaTrack[] tracks {get;set;} }
public sealed class DmaStream { public long nonzero_frames {get;set;} }
public sealed class DmaReceipt {
    public string Schema {get;set;} public int Selector {get;set;} public string SequenceKey {get;set;}
    public bool Muted {get;set;} public bool InputUnchanged {get;set;} public bool DirectRouteRequested {get;set;}
    public string EngineSha256 {get;set;} public string InputLockSha256 {get;set;}
    public string WaveSha256 {get;set;} public string SummarySha256 {get;set;}
}
public sealed class DmaIdentity { public string key {get;set;} }
public sealed class DmaLoopInfo {
    public string Schema {get;set;} public int Selector {get;set;} public string SequenceKey {get;set;}
    public string Wave {get;set;} public long FirstMarker {get;set;} public long StartFrame {get;set;}
    public long EndFrame {get;set;} public long PeriodFrames {get;set;}
    public bool CanonicalIntroVerified {get;set;} public bool FullIsolationVerified {get;set;}
    public bool SceneVerified {get;set;} public string Scope {get;set;}
    public string BoundaryKind {get;set;} public bool FullCycleExact {get;set;}
    public long LocalWindowFrames {get;set;}
    public long[] ObservedPeriodFrames {get;set;} public bool NativePeriodStable {get;set;}
    public int TracksWithoutAcceptedVoice {get;set;} public long KnownRejectedVoiceBlocks {get;set;}
    public int[] NoteTracksWithoutObservedDelta {get;set;}
    public bool ExternalAuxInputsAllZero {get;set;} public long ExternalAuxNonzeroBlocks {get;set;}
    public bool SelectedDirectPathVerified {get;set;}
    public bool NativeReturnSeamExact {get;set;} public int SeamBeforeFrames {get;set;}
    public long SeamAfterFrames {get;set;} public int StableNativeOnsetTracks {get;set;}
    public int ThreePassNativeOnsetTracks {get;set;}
    public bool UsePhaseAnchor {get;set;} public int PhaseSkippedCount {get;set;}
    public bool SteadyOnsetSignaturesMatch {get;set;} public int SteadyOnsetCoveredTracks {get;set;}
    public int SteadyOnsetMatchingTracks {get;set;} public int SteadyOnsetTrackCount {get;set;} public DmaPhaseEvidence GlobalPhase {get;set;}
    public CycleDifference CycleComparison {get;set;}
    public int NativeReturnVerifiedTracks {get;set;}
}
public static class DmaReview {
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer { MaxJsonLength=16000000 };
    static void Require(bool ok,string message) { if(!ok) throw new InvalidDataException(message); }
    public static string Hash(string path) {
        using(SHA256 h=SHA256.Create()) using(FileStream f=File.OpenRead(path))
            return BitConverter.ToString(h.ComputeHash(f)).Replace("-","").ToLowerInvariant();
    }
    static T Read<T>(string path) { return Json.Deserialize<T>(File.ReadAllText(path,Encoding.UTF8)); }
    public static string Engine { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"runtime","AdventureDmaHeadless.exe"); } }
    public static string InputLock { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"resources","native-review","wpaJ-input-lock.json"); } }
    public static void CheckDirectPositive(string dir) {
        var receipt=Read<DmaReceipt>(Path.Combine(dir,"capture.json"));
        Require(receipt!=null && receipt.DirectRouteRequested,"Direct-route receipt is missing.");
        ValidateCapture(dir,false,receipt,CancellationToken.None);
    }
    static long[] ValidateCapture(string dir,bool muted,DmaReceipt receipt,CancellationToken token) {
        string wave=Path.Combine(dir,"owned.wav"), summary=Path.Combine(dir,"summary.json");
        Require(receipt!=null && receipt.Schema=="adventure-dma-capture-v1" && receipt.InputUnchanged && receipt.Muted==muted,
            "Invalid capture receipt.");
        Require(String.Equals(receipt.EngineSha256,Hash(Engine),StringComparison.OrdinalIgnoreCase) &&
            String.Equals(receipt.InputLockSha256,Hash(InputLock),StringComparison.OrdinalIgnoreCase) &&
            String.Equals(receipt.WaveSha256,Hash(wave),StringComparison.OrdinalIgnoreCase) &&
            String.Equals(receipt.SummarySha256,Hash(summary),StringComparison.OrdinalIgnoreCase),"Capture identity mismatch.");
        var s=Read<DmaSummary>(summary);
        Require(s!=null && s.private_capture!=null && s.dma_evidence!=null && s.loop_targets!=null &&
            s.loop_targets.tracks!=null && s.dvd_stream!=null,"Incomplete native evidence.");
        if(receipt.DirectRouteRequested) {
            var route=s.dry_route_audit;
            Require(route!=null && route.enabled && route.selected_route_changes!=null && route.selected_route_changes.Length==10 &&
                route.selected_route_changes.All(n=>n==0) && (muted?route.selected_pb_blocks==0:route.selected_pb_blocks>0),
                "Selected voices used surround or auxiliary routes, or direct-route evidence is missing.");
        } else Require(s.dry_route_audit==null || !s.dry_route_audit.enabled,"Unexpected direct-route capture.");
        var c=s.private_capture; var d=s.dma_evidence; var m=d.markers;
        Require(c.requested && c.complete && !c.failed && c.next_ax_frame-c.first_ax_frame==c.frames &&
            d.direct>0 && d.contiguous==d.direct-1 && d.unique_content==0 && d.ambiguous==0 &&
            d.missing==0 && d.repeated==0 && d.backward==0 && d.forward==0 &&
            m!=null && m.Length==4 && m.All(x=>x.mapped) && s.dvd_stream.nonzero_frames==0,
            "DMA mapping or separate stream is unverified.");
        long[] at=m.Select(x=>x.ax_frame-c.first_ax_frame).ToArray();
        Require(at[0]>=0 && at[1]>at[0] && at[2]>at[1] && at[3]>at[2] && at[3]==c.frames,
            "Invalid native marker geometry.");
        Require(Math.Abs((at[3]-at[2])-(at[2]-at[1]))<=96,
            "Native return intervals differ by more than one AX block.");
        for(int i=0;i<4;i++) Require(m[i].dma_frame-m[0].dma_frame==at[i]-at[0],"AX/DMA marker mismatch.");
        var tracks=s.loop_targets.tracks;
        Require(s.tracks>0 && tracks.Length==s.tracks && tracks.Select(t=>t.track).Distinct().Count()==s.tracks,
            "Incomplete sequence track map.");
        foreach(var t in tracks) {
            Require(t.marks==1 && t.ends>=3 && t.returns>=3 && t.observations!=null && t.observations.Length>=3,
                "A sequence track has no three verified returns.");
            for(int i=0;i<3;i++) {
                var o=t.observations[i];
                Require(o.matched && o.resume==o.mark+1 && o.end>o.mark && o.resume_frame==m[i+1].ax_frame,
                    "A sequence return does not match its DMA marker.");
            }
        }
        Require(s.intro_audit!=null && s.intro_audit.tracks!=null && s.intro_audit.tracks.Length==s.tracks,
            "Missing selected-voice audit.");
        if(!muted) Require(s.intro_audit.tracks.Any(t=>t.accepted_blocks>0) &&
            s.intro_audit.tracks.All(t=>t.rejected_blocks==0),"A known selected voice was rejected or no selected voice was accepted.");
        if(!muted) {
            Require(s.note_contributions!=null && s.note_contributions.tracks!=null &&
                s.note_contributions.tracks.Length==s.tracks,"Missing native note contribution audit.");
            var notes=s.note_contributions.tracks.ToDictionary(t=>t.track);
            var unresolved=s.intro_audit.tracks.Where(t=>t.note && t.accepted_blocks==0 && (!notes.ContainsKey(t.track) ||
                notes[t.track].passes==null || !notes[t.track].passes.Any(p=>p.observed))).Select(t=>t.track).ToArray();
            Require(unresolved.Length==0,"No accepted voice or native mixer delta observed for note-bearing track(s): "+String.Join(",",unresolved));
        }
        using(var pcm=new PcmReader(wave)) {
            Require(pcm.Rate==32000 && pcm.Channels==2 && pcm.Frames==c.frames,"Unexpected native PCM format.");
            if(muted) Require(pcm.IsSilent(token),"Mute control contains audio.");
        }
        return at;
    }
    public static DmaLoopInfo Check(string root,CancellationToken token,bool allowLocal=false) {
        root=Path.GetFullPath(root);
        var positive=Read<DmaReceipt>(Path.Combine(root,"positive","capture.json"));
        var control=Read<DmaReceipt>(Path.Combine(root,"control","capture.json"));
        Require(positive!=null && control!=null && positive.Selector==control.Selector &&
            positive.SequenceKey==control.SequenceKey && positive.DirectRouteRequested==control.DirectRouteRequested &&
            !String.IsNullOrWhiteSpace(positive.SequenceKey),
            "Positive and control identities differ.");
        var identities=Read<System.Collections.Generic.Dictionary<string,DmaIdentity>>(
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"resources","native-review","sequence-identities.json"));
        DmaIdentity identity;
        Require(positive.Selector!=15 && positive.Selector!=16 &&
            identities.TryGetValue(positive.Selector.ToString(System.Globalization.CultureInfo.InvariantCulture),out identity) &&
            identity.key==positive.SequenceKey,"Selector and sequence identity do not match the catalog.");
        long[] at=ValidateCapture(Path.Combine(root,"positive"),false,positive,token);
        long[] controlAt=ValidateCapture(Path.Combine(root,"control"),true,control,token);
        Require(Math.Abs((at[2]-at[1])-(controlAt[2]-controlAt[1]))<=96,"Mute control has a different native period.");
        bool stable=at[2]-at[1]==at[3]-at[2], full=false, preExact=false; long window=0;
        int pre=0; var cycle=new CycleDifference();
        using(var pcm=new PcmReader(Path.Combine(root,"positive","owned.wav"))) {
            if(stable) {
                cycle=pcm.MeasureCycle(at[1],at[2],token);
                full=cycle.Available && cycle.SampleExact && cycle.NonSilent;
            }
            if(!full) {
                Require(allowLocal,"Complete steady DMA cycles differ or are silent. Local marker review requires explicit opt-in.");
                long limit=Math.Min(320000L,Math.Min(at[2]-at[1],at[3]-at[2]));
                var prefix=pcm.ProveWindow(at[1],at[2],limit,token);
                window=prefix.SampleExact?limit:(prefix.FirstMismatchFrame.HasValue?prefix.FirstMismatchFrame.Value-at[1]:0);
                Require(window>=3200,"The native return has less than 100 ms of exact PCM continuation.");
                var local=pcm.ProveWindow(at[1],at[2],window,token);
                Require(local.SampleExact && local.NonSilent,"The native return continuation is silent or unverified.");
            }
            if(at[1]>=384) {
                var before=pcm.ProveWindow(at[1]-384,at[2]-384,384,token);
                preExact=before.SampleExact; if(preExact) pre=384;
            }
        }
        var summary=Read<DmaSummary>(Path.Combine(root,"positive","summary.json"));
        var audit=summary.intro_audit.tracks;
        var notesByTrack=summary.note_contributions.tracks.ToDictionary(t=>t.track);
        var threePass=summary.note_contributions.tracks.Where(t=>t.passes!=null && t.passes.Length>=3 &&
            t.passes.Take(3).All(p=>p.observed)).ToArray();
        int stableOnsets=threePass.Count(t=>t.passes.Take(3).Select(p=>(long)p.first_contribution_frame-p.mark_frame).Distinct().Count()==1);
        var noteFlags=audit.ToDictionary(t=>t.track,t=>t.note);
        var covered=summary.note_contributions.tracks.Where(t=>t.passes!=null && t.passes.Length>=3 &&
            t.passes.Skip(1).Take(2).All(p=>p.event_sum!=null && p.event_xor!=null && p.event_allocations==p.voices) &&
            (!noteFlags.ContainsKey(t.track) || !noteFlags[t.track] || t.passes[1].voices>0)).ToArray();
        var matching=covered.Where(t=>t.passes[1].voices==t.passes[2].voices &&
            t.passes[1].event_sum==t.passes[2].event_sum && t.passes[1].event_xor==t.passes[2].event_xor).ToArray();
        var phase=DmaPhaseEvidence.Inspect(summary);
        phase.VerifySeam(Path.Combine(root,"positive","owned.wav"),token);
        bool eventMatch=stable && covered.Length==summary.tracks && matching.Length==summary.tracks &&
            matching.Any(t=>t.passes[1].voices>0);
        long after=full?Math.Min(320000L,at[2]-at[1]):window;
        bool seam=stable && preExact && after>=3200;
        Require(summary.aux_content!=null && summary.aux_content.routes!=null && summary.aux_content.routes.Length==5 &&
            summary.aux_content.routes.Select(r=>r.route).Distinct().Count()==5,"Missing external AUX routing audit.");
        long auxNonzero=summary.aux_content.routes.Sum(r=>r.same_address+r.other_address+r.unknown);
        string scope=full?"Exact consecutive steady DMA cycles with native track returns and silent mute control.":
            "Native track returns and "+window+" exact post-return PCM frames with silent mute control. Complete cycles or periods differ.";
        scope+=" External AUX nonzero blocks="+auxNonzero+". Intro, full isolation and scene remain unverified.";
        if(positive.DirectRouteRequested) scope+=" Selected surround/AUX changes were zero; external returns were bypassed.";
        if(seam) scope+=" The observed cut has exact PCM on both sides; canonical boundaries remain unverified.";
        if(eventMatch) scope+=" Steady new-voice timing fingerprints match; sustained voices and effects remain unverified.";
        if(cycle.Available && !cycle.SampleExact) scope+=" Full-cycle PCM differs in "+cycle.DifferentChannelSamples+" channel samples; peak absolute difference "+cycle.PeakAbsoluteDifference+".";
        if(phase.Measured) scope+=" A repeated new-voice sample anchor is at +"+phase.AnchorOffsetFrames+" frames from the native marker. Local seam exact="+phase.SeamExact+". This does not certify the canonical loop.";
        return new DmaLoopInfo { Schema="adventure-dma-review-v2",Selector=positive.Selector,SequenceKey=positive.SequenceKey,
            Wave=Path.Combine(root,"positive","owned.wav"),FirstMarker=at[0],StartFrame=at[1],EndFrame=at[2],
            PeriodFrames=at[2]-at[1],CanonicalIntroVerified=false,FullIsolationVerified=false,SceneVerified=false,
            BoundaryKind=full?"full-cycle-exact":"native-return-local-exact",FullCycleExact=full,LocalWindowFrames=window,
            ObservedPeriodFrames=new[]{at[1]-at[0],at[2]-at[1],at[3]-at[2]},NativePeriodStable=stable,
            TracksWithoutAcceptedVoice=audit.Count(t=>t.accepted_blocks==0),KnownRejectedVoiceBlocks=audit.Sum(t=>t.rejected_blocks),
            NoteTracksWithoutObservedDelta=audit.Where(t=>t.note && (!notesByTrack.ContainsKey(t.track) ||
                notesByTrack[t.track].passes==null || !notesByTrack[t.track].passes.Any(p=>p.observed))).Select(t=>t.track).ToArray(),
            ExternalAuxInputsAllZero=auxNonzero==0,ExternalAuxNonzeroBlocks=auxNonzero,
            NativeReturnSeamExact=seam,SeamBeforeFrames=pre,SeamAfterFrames=after,
            StableNativeOnsetTracks=stableOnsets,ThreePassNativeOnsetTracks=threePass.Length,
            SteadyOnsetSignaturesMatch=eventMatch,SteadyOnsetCoveredTracks=covered.Length,
            SteadyOnsetMatchingTracks=matching.Length,SteadyOnsetTrackCount=summary.tracks,GlobalPhase=phase,
            CycleComparison=cycle,NativeReturnVerifiedTracks=summary.loop_targets.tracks.Length,
            SelectedDirectPathVerified=positive.DirectRouteRequested,
            Scope=scope };
    }
    public static DmaLoopInfo Write(string root,bool allowLocal) {
        var proof=Check(root,CancellationToken.None,allowLocal);
        byte[] bytes=new UTF8Encoding(false).GetBytes(Json.Serialize(proof));
        using(var f=new FileStream(Path.Combine(root,"dma-review.json"),FileMode.CreateNew,FileAccess.Write,FileShare.Read))
            f.Write(bytes,0,bytes.Length);
        return proof;
    }
}
}
