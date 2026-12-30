// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using AdventureExport;
using AdventureUnified;

namespace AdventureNativeReview {
public sealed class DmaForm : Form {
    public static readonly string[] Names={"DMA実測ループ（嵐）","DMA observed loop (Storm)","DMA 실측 루프 (폭풍)","DMA 实测循环（岚）","DMA 實測循環（嵐）"};
    static string L(params string[] s) { return s[Language.Current]; }
    readonly TextBox wii=new TextBox(), output=new TextBox();
    readonly ComboBox selector=new ComboBox();
    readonly Label status=new Label();
    readonly CheckBox local=new CheckBox(), all=new CheckBox(), direct=new CheckBox(), phase=new CheckBox();
    readonly Button start=new Button(), stop=new Button(), import=new Button();
    readonly Action<string,string,string> accept;
    readonly Action<DmaLoopInfo[]> acceptBatch;
    bool running, stopping, canStop;
    string destination;
    public DmaForm(Action<string,string,string> accept,Action<DmaLoopInfo[]> acceptBatch=null) {
        this.accept=accept; this.acceptBatch=acceptBatch; Text=Names[Language.Current]; Width=720; Height=430;
        StartPosition=FormStartPosition.CenterParent; MinimizeBox=false;
        var panel=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=3,RowCount=10,Padding=new Padding(10) };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,140));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,95));
        Controls.Add(panel);
        panel.Controls.Add(new Label { Text=L("展開済みWii","Expanded Wii","펼친 Wii","已展开 Wii","已展開 Wii"),AutoSize=true },0,0);
        panel.Controls.Add(wii,1,0);
        var browseWii=new Button { Text=L("参照","Browse","찾기","浏览","瀏覽") };
        browseWii.Click+=delegate { Browse(wii,false); }; panel.Controls.Add(browseWii,2,0);
        panel.Controls.Add(new Label { Text=L("新規出力先","New output","새 출력","新输出","新輸出"),AutoSize=true },0,1);
        panel.Controls.Add(output,1,1);
        var browseOut=new Button { Text=browseWii.Text };
        browseOut.Click+=delegate { Browse(output,true); }; panel.Controls.Add(browseOut,2,1);
        panel.Controls.Add(new Label { Text=L("セレクター","Selector","선택자","选择器","選擇器"),AutoSize=true },0,2);
        selector.DropDownStyle=ComboBoxStyle.DropDownList;
        foreach(int n in NativeSession.Identities().Keys.Select(Int32.Parse).Where(n=>n!=15 && n!=16).OrderBy(n=>n))
            selector.Items.Add(n);
        if(selector.Items.Count>0) selector.SelectedIndex=0;
        panel.Controls.Add(selector,1,2);
        var note=new Label { Dock=DockStyle.Fill,AutoSize=true,Text=L(
            "強制選択の戻りと PCM 一致を検証します。イントロ・完全分離・場面は未確定です。",
            "Checks forced-selection returns and PCM agreement. Intro, full isolation and scene remain unverified.",
            "강제 선택 복귀와 PCM 일치를 검사합니다. 도입, 완전 분리, 장면은 미확인입니다.",
            "检查强制选择的返回与 PCM 一致性。前奏、完全分离和场景尚未确认。",
            "檢查強制選擇的返回與 PCM 一致性。前奏、完全分離和場景尚未確認。") };
        panel.SetColumnSpan(note,3); panel.Controls.Add(note,0,3);
        local.Text=L("全周期不一致時は戻り直後の部分一致を許可（候補）","Allow exact local continuation if full cycles differ (candidate)",
            "전체 주기 불일치 시 복귀 후 부분 일치 허용 (후보)","全周期不同时允许返回后局部完全一致（候选）","全週期不同時允許返回後局部完全一致（候選）");
        local.AutoSize=true; panel.SetColumnSpan(local,3); panel.Controls.Add(local,0,4);
        all.Text=L("全ループ候補を順次実測","Review all loop candidates sequentially","모든 루프 후보 순차 검토","顺序检查全部循环候选","依序檢查全部循環候選");
        direct.Text=L("直接経路を検証（選択声部の AUX 使用時は拒否）","Verify direct route (reject selected AUX sends)",
            "직접 경로 검증 (선택 AUX 사용 시 거부)","验证直接路径（选中声部使用 AUX 时拒绝）","驗證直接路徑（選中聲部使用 AUX 時拒絕）");
        direct.AutoSize=true; panel.SetColumnSpan(direct,3); panel.Controls.Add(direct,0,5);
        all.AutoSize=true; all.Enabled=acceptBatch!=null; panel.SetColumnSpan(all,3); panel.Controls.Add(all,0,6);
        all.CheckedChanged+=delegate { selector.Enabled=!all.Checked; };
        phase.Text=L("実測した発音位相を使用（直接経路・局所接続確認済みのみ）",
            "Use measured voice phase (verified direct local seam only)",
            "측정 발음 위상 사용 (직접 경로와 국소 접합 확인 시)",
            "使用实测发音相位（仅限已验证的直接局部接点）",
            "使用實測發音相位（僅限已驗證的直接局部接點）");
        phase.AutoSize=true; phase.Enabled=acceptBatch!=null;
        panel.SetColumnSpan(phase,3); panel.Controls.Add(phase,0,7);
        var actions=new FlowLayoutPanel { Dock=DockStyle.Fill,AutoSize=true };
        start.Text=L("実測開始","Capture","측정 시작","开始测量","開始測量");
        stop.Text=L("停止","Stop","중지","停止","停止");
        import.Text=L("既存結果を読込","Import result","결과 가져오기","导入结果","匯入結果");
        actions.Controls.AddRange(new Control[]{start,stop,import}); panel.SetColumnSpan(actions,3); panel.Controls.Add(actions,0,8);
        status.Dock=DockStyle.Fill; status.AutoSize=true; panel.SetColumnSpan(status,3); panel.Controls.Add(status,0,9);
        stop.Enabled=false;
        start.Click+=delegate { if(all.Checked || selector.SelectedItem!=null) Run(false); };
        import.Click+=delegate { Run(true); };
        stop.Click+=delegate { RequestStop(); };
        FormClosing+=delegate(object sender,FormClosingEventArgs e) { if(running) { e.Cancel=true; RequestStop(); } };
    }
    void Browse(TextBox field,bool newChild) {
        using(var d=new FolderBrowserDialog()) if(d.ShowDialog(this)==DialogResult.OK)
            field.Text=newChild && !File.Exists(Path.Combine(d.SelectedPath,"dma-review.json")) &&
                !File.Exists(Path.Combine(d.SelectedPath,"batch-summary.json"))?Path.Combine(d.SelectedPath,"dma-"+Guid.NewGuid().ToString("N")):d.SelectedPath;
    }
    void RequestStop() {
        if(!canStop) return;
        stopping=true;
        if(destination!=null && Directory.Exists(destination)) {
            string marker=Path.Combine(destination,"stop.request");
            try { if(!File.Exists(marker)) using(var f=new FileStream(marker,FileMode.CreateNew,FileAccess.Write,FileShare.Read)) {} }
            catch(IOException) {}
        }
    }

    // Exercise the same capture action without showing a window during regression tests.
    internal void DiagnosticStartDirect(string input,string destinationPath,int number) {
        wii.Text=input; output.Text=destinationPath;
        int index=selector.Items.IndexOf(number);
        if(index<0) throw new ArgumentOutOfRangeException("number");
        selector.SelectedIndex=index; local.Checked=true; direct.Checked=true; Run(false);
    }
    internal void DiagnosticImportPhase(string directory) {
        output.Text=directory; phase.Checked=true; Run(true);
    }
    internal bool DiagnosticRunning { get { return running; } }
    internal string DiagnosticStatus { get { return status.Text; } }
    internal void DiagnosticStop() { RequestStop(); }
    void Run(bool existing) {
        if(running) return;
        if(String.IsNullOrWhiteSpace(output.Text) || (!existing && String.IsNullOrWhiteSpace(wii.Text))) return;
        destination=Path.GetFullPath(output.Text.Trim());
        string w=wii.Text.Trim(), dest=destination; int n=selector.SelectedItem==null?0:(int)selector.SelectedItem;
        bool usePhase=phase.Checked, allowLocal=local.Checked || usePhase, directRoute=direct.Checked, batch=all.Checked && !existing;
        if(usePhase && !directRoute && !existing) { status.Text="Select direct route to use a measured phase."; return; }
        bool batchImport=existing && File.Exists(Path.Combine(dest,"batch-summary.json"));
        if(batchImport && acceptBatch==null) return;
        running=true; stopping=false; canStop=!existing; start.Enabled=import.Enabled=local.Enabled=all.Enabled=direct.Enabled=phase.Enabled=false; stop.Enabled=!existing;
        var ui=TaskScheduler.FromCurrentSynchronizationContext();
        Action<string> progress=delegate(string text) {
            if(stopping) RequestStop();
            try { BeginInvoke((Action)delegate { status.Text=text; }); } catch(InvalidOperationException) {}
        };
        Task.Factory.StartNew(delegate {
            if(batch) { int code=DmaBatch.Run(w,dest,"all",allowLocal,progress,directRoute); if(code==3) throw new OperationCanceledException("Batch stopped. Partial results are retained."); return DmaBatch.Read(dest,allowLocal); }
            if(batchImport) return DmaBatch.Read(dest,allowLocal);
            return new[]{existing?DmaReview.Check(dest,CancellationToken.None,allowLocal):DmaSession.Prepare(w,n,dest,progress,allowLocal,null,directRoute)};
        }).ContinueWith(delegate(Task<DmaLoopInfo[]> task) {
            running=false; canStop=false; start.Enabled=import.Enabled=local.Enabled=direct.Enabled=true; phase.Enabled=acceptBatch!=null; all.Enabled=acceptBatch!=null; stop.Enabled=false;
            if(task.IsFaulted) { status.Text=task.Exception.GetBaseException().Message; return; }
            if(task.IsCanceled) { status.Text="Cancelled."; return; }
            var proofs=task.Result;
            if(usePhase) {
                int count=proofs.Length;
                proofs=proofs.Where(p=>p.SelectedDirectPathVerified && p.GlobalPhase!=null &&
                    p.GlobalPhase.Measured && p.GlobalPhase.SeamExact).ToArray();
                if(proofs.Length==0) { status.Text="No direct sample phase with an exact local seam was verified."; return; }
                foreach(var p in proofs) { p.UsePhaseAnchor=true; p.PhaseSkippedCount=count-proofs.Length; }
            }
            try {
                if(acceptBatch!=null) acceptBatch(proofs);
                else { var proof=proofs[0]; accept(proof.Wave,proof.SequenceKey,Path.Combine(dest,"dma-review.json")); }
                Close();
            }
            catch(Exception e) { status.Text=e.Message; }
        },ui);
    }
}
}
