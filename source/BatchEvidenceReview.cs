// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AdventureReview {
public static class BatchEvidenceReview {
    public static Dictionary<string,object>[] Read(string path) {
        var doc=EvidenceReviewIO.Read(path);
        EvidenceReviewIO.Require(Convert.ToString(doc["schema"])=="adventure-forced-accounting-batch-v1" &&
            Convert.ToString(doc["edition"])=="WPAJ","Unsupported batch evidence.");
        var entries=doc["entries"] as IList;
        EvidenceReviewIO.Require(entries!=null && entries.Count==30,"Thirty selector records are required.");
        var ids=new HashSet<long>(); var keys=new HashSet<string>(StringComparer.Ordinal);
        var result=new List<Dictionary<string,object>>();
        foreach(object raw in entries) {
            var row=raw as Dictionary<string,object>; EvidenceReviewIO.Require(row!=null,"Invalid batch row.");
            long id=EvidenceReviewIO.N(row,"selector_candidate"); string key=Convert.ToString(row["sequence_key"]);
            string kind=Convert.ToString(row["diagnostic_kind"]), hash=Convert.ToString(row["summary_sha256"]);
            EvidenceReviewIO.Require(id>=1 && id<=32 && ids.Add(id) && !String.IsNullOrWhiteSpace(key) && keys.Add(key) &&
                (kind=="loop_candidate" || kind=="terminal") && hash!=null && hash.Length==64 && hash.All(Uri.IsHexDigit) &&
                EvidenceReviewIO.N(row,"channel_samples")>0 && EvidenceReviewIO.B(row,"ledger_explained"),"Invalid selector evidence.");
            foreach(string flag in new[]{"canonical_intro_verified","full_isolation_verified","scene_verified","sample_exact_loop_verified"})
                EvidenceReviewIO.Require(!EvidenceReviewIO.B(row,flag),"Batch evidence cannot promote a verified flag.");
            if(EvidenceReviewIO.N(row,"auxiliary_nonzero")>0)
                EvidenceReviewIO.Require(EvidenceReviewIO.B(row,"muted_control_dependency"),"Auxiliary control is missing.");
            result.Add(row);
        }
        return result.OrderBy(r=>EvidenceReviewIO.N(r,"selector_candidate")).ToArray();
    }
    public static void Write(string path,string output) {
        var rows=Read(path);
        var report=new { Schema="adventure-batch-review-v1", SelectorCount=rows.Length,
            InputSha256=EvidenceReviewIO.Hash(path),
            LoopCandidates=rows.Count(r=>Convert.ToString(r["diagnostic_kind"])=="loop_candidate"),
            Terminals=rows.Count(r=>Convert.ToString(r["diagnostic_kind"])=="terminal"),
            AuxiliaryControls=rows.Count(r=>EvidenceReviewIO.B(r,"muted_control_dependency")),
            ObservedExactRepeats=rows.Count(r=>EvidenceReviewIO.B(r,"observed_repeat_exact")),
            CanonicalIntroVerified=false, FullIsolationVerified=false, SceneVerified=false, SampleExactLoopVerified=false,
            Scope="A summary consistency check. Original diagnostic hashes and game scenes require separate verification." };
        EvidenceReviewIO.Require(!String.Equals(Path.GetFullPath(path),Path.GetFullPath(output),StringComparison.OrdinalIgnoreCase),
            "Input must be preserved.");
        EvidenceReviewIO.Write(report,output);
    }
}
public static class FirstPassBatchReview {
    public static Dictionary<long,Dictionary<string,object>> Read(string path) {
        var doc=EvidenceReviewIO.Read(path);
        EvidenceReviewIO.Require(Convert.ToString(doc["schema"])=="adventure-first-pass-batch-v1" &&
            Convert.ToString(doc["edition"])=="WPAJ","Unsupported first-pass evidence.");
        var entries=doc["entries"] as IList;
        EvidenceReviewIO.Require(entries!=null && entries.Count==30,"Thirty first-pass records are required.");
        var rows=new Dictionary<long,Dictionary<string,object>>();
        foreach(object raw in entries) {
            var r=raw as Dictionary<string,object>; EvidenceReviewIO.Require(r!=null,"Invalid first-pass row.");
            long id=EvidenceReviewIO.N(r,"selector_candidate");
            EvidenceReviewIO.Require(id>=1 && id<=32 && !rows.ContainsKey(id),"Duplicate selector.");
            foreach(string flag in new[]{"canonical_intro_verified","full_isolation_verified","scene_verified","sample_exact_loop_verified"})
                EvidenceReviewIO.Require(!EvidenceReviewIO.B(r,flag),"First-pass evidence cannot promote a canonical flag.");
            string kind=Convert.ToString(r["diagnostic_kind"]);
            EvidenceReviewIO.Require(kind=="loop_candidate" || kind=="terminal","Unknown diagnostic kind.");
            if(kind=="loop_candidate") {
                EvidenceReviewIO.B(r,"first_exact"); EvidenceReviewIO.B(r,"steady_exact");
                var splice=r["observed_splice"] as Dictionary<string,object>;
                if(splice!=null) {
                    long start=EvidenceReviewIO.N(splice,"native_start_frame"), end=EvidenceReviewIO.N(splice,"native_end_frame"),
                        period=EvidenceReviewIO.N(splice,"period_frames"), offset=EvidenceReviewIO.N(splice,"offset_from_first_marker");
                    EvidenceReviewIO.Require(EvidenceReviewIO.B(r,"steady_exact") && period>0 && offset<period &&
                        end-start==period && !EvidenceReviewIO.B(splice,"canonical_loop_verified") &&
                        !EvidenceReviewIO.B(splice,"full_isolation_verified"),"Invalid observed splice.");
                }
            }
            rows.Add(id,r);
        }
        return rows;
    }
    public static void Write(string path,string output) {
        var rows=Read(path);
        var report=new { Schema="adventure-first-pass-review-v1", SelectorCount=rows.Count,
            LoopCandidates=rows.Values.Count(r=>Convert.ToString(r["diagnostic_kind"])=="loop_candidate"),
            ObservedExactSplices=rows.Values.Count(r=>r.ContainsKey("observed_splice") && r["observed_splice"]!=null),
            InputSha256=EvidenceReviewIO.Hash(path), CanonicalLoopVerified=false, FullIsolationVerified=false,
            Scope="Summary consistency only. An observed splice is not an authored loop or a verified scene." };
        EvidenceReviewIO.Write(report,output,path);
    }
}
public sealed class BatchEvidenceForm : Form {
    public int EntryCount { get; private set; }
    public bool HasFirstPassEvidence { get; private set; }
    static readonly string[][] Labels={
        new[]{"30曲の照合一覧","30-selector review","30개 선택자 검토","30项核查列表","30項核查清單"},
        new[]{"候補番号","Candidate","후보 번호","候选编号","候選編號"},
        new[]{"内部キー","Sequence key","시퀀스 키","序列键","序列鍵"},
        new[]{"曲名候補","Title candidate","제목 후보","曲名候选","曲名候選"},
        new[]{"曲名根拠","Title status","제목 상태","曲名状态","曲名狀態"},
        new[]{"観測","Observation","관측","观测","觀測"},
        new[]{"ループ候補","Loop candidate","반복 후보","循环候选","循環候選"},
        new[]{"終端","Terminal","종료","终止","終止"},
        new[]{"補助対照","Auxiliary control","보조 대조","辅助对照","輔助對照"},
        new[]{"反復一致","Exact repeat","반복 일치","重复一致","重複一致"},
        new[]{"未確認","Unverified","미확인","未确认","未確認"},
        new[]{"観測あり","Observed","관측됨","已观测","已觀測"},
        new[]{"初回一致","First exact","첫 구간 일치","首次一致","首次一致"},
        new[]{"定常一致","Steady exact","정상 구간 일치","稳定一致","穩定一致"},
        new[]{"観測接続","Observed splice","관측 연결","观测接点","觀測接點"}
    };
    static string W(int n) { return Labels[n][AdventureUnified.Language.Current]; }
    public BatchEvidenceForm(string path) {
        var rows=BatchEvidenceReview.Read(path); EntryCount=rows.Length;
        string companion=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)),"v22-first-pass-summary.json");
        Dictionary<long,Dictionary<string,object>> first=null;
        if(File.Exists(companion)) {
            first=FirstPassBatchReview.Read(companion); HasFirstPassEvidence=true;
            foreach(var r in rows) {
                long id=EvidenceReviewIO.N(r,"selector_candidate");
                EvidenceReviewIO.Require(first.ContainsKey(id) && Convert.ToString(first[id]["sequence_key"])==Convert.ToString(r["sequence_key"]),
                    "First-pass catalog does not match the selector list.");
            }
        }
        Text=W(0); Size=new Size(980,550); StartPosition=FormStartPosition.CenterParent;
        var grid=new DataGridView { Dock=DockStyle.Fill, ReadOnly=true, AllowUserToAddRows=false,
            AllowUserToDeleteRows=false, RowHeadersVisible=false, AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells };
        foreach(int n in new[]{1,2,3,4,5,8,9}) grid.Columns.Add("c"+n,W(n));
        if(first!=null) foreach(int n in new[]{12,13,14}) grid.Columns.Add("c"+n,W(n));
        foreach(var r in rows) {
            int i=grid.Rows.Add(r["selector_candidate"],r["sequence_key"],r["title"],r["title_status"],
                Convert.ToString(r["diagnostic_kind"])=="terminal"?W(7):W(6),
                EvidenceReviewIO.B(r,"muted_control_dependency")?W(11):W(10),
                EvidenceReviewIO.B(r,"observed_repeat_exact")?W(11):W(10));
            if(first!=null) {
                var e=first[EvidenceReviewIO.N(r,"selector_candidate")];
                bool loop=Convert.ToString(e["diagnostic_kind"])=="loop_candidate";
                grid.Rows[i].Cells["c12"].Value=loop && EvidenceReviewIO.B(e,"first_exact")?W(11):W(10);
                grid.Rows[i].Cells["c13"].Value=loop && EvidenceReviewIO.B(e,"steady_exact")?W(11):W(10);
                grid.Rows[i].Cells["c14"].Value=loop && e["observed_splice"]!=null?W(11):W(10);
            }
        }
        Controls.Add(grid);
    }
}
}
