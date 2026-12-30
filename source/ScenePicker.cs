using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace AdventureUnified {
public class SceneUsage {
    public string scene { get; set; }
    public string scene_status { get; set; }
    public string music_status { get; set; }
    public string evidence { get; set; }
}
public class AxMatchCount {
    public int matches { get; set; }
    public int events { get; set; }
}
public class SceneAxTiming {
    public AxMatchCount return_candidate { get; set; }
    public bool sample_exact_loop_verified { get; set; }
    public bool isolated_bgm_verified { get; set; }
}
public class VisualAxScene {
    public int frame { get; set; }
    public string scene { get; set; }
}
public class RuntimeIndexCounts {
    public int lookup_observations { get; set; }
    public int start_dispatches { get; set; }
}
public class RuntimeSequenceCoverage {
    public int static_table_index { get; set; }
    public Dictionary<string,RuntimeIndexCounts> runs { get; set; }
    public int Starts { get { return runs==null?0:runs.Values.Sum(r=>r.start_dispatches); } }
    public int RunsWithStarts { get { return runs==null?0:runs.Values.Count(r=>r.start_dispatches>0); } }
    public int Lookups { get { return runs==null?0:runs.Values.Sum(r=>r.lookup_observations); } }
}
public class RuntimeCoverageIndex {
    public Dictionary<string,RuntimeSequenceCoverage> sequences { get; set; }
}
public class DispatchStackSummary {
    public int starts { get; set; }
    public int distinct_chains { get; set; }
    public string[] nearest_returns { get; set; }
    public int static_name_matches { get; set; }
}
public class DispatchStackIndex {
    public Dictionary<string,DispatchStackSummary> sequences { get; set; }
}
public class ReviewedDispatch {
    public string sequence { get; set; }
}
public class ReviewedFrame {
    public int frame { get; set; }
    public string scene { get; set; }
    public ReviewedDispatch[] active_dispatch_candidates { get; set; }
}
public class ReviewedFrames {
    public ReviewedFrame[] rows { get; set; }
}
public class WaveReferenceCounts {
    public int slots { get; set; }
    public int shared_bgm { get; set; }
    public int shared_excluded { get; set; }
    public int missing_addresses { get; set; }
    public int missing_programs { get; set; }
}
public class SelectedRunEvidence {
    public int return_matches { get; set; }
    public int return_events { get; set; }
    public int max_equal_frames { get; set; }
    public int window_frames { get; set; }
    public bool complete_bgm_isolation_verified { get; set; }
    public bool sample_exact_loop_verified { get; set; }
}
public class ScriptLiteralEvidence {
    public int count { get; set; }
    public string[] scripts { get; set; }
    public bool execution_verified { get; set; }
}
public class IndexedLoadEvidence {
    public string edition { get; set; }
    public int table_index { get; set; }
    public string load_pc { get; set; }
    public bool scene_verified { get; set; }
    public bool audio_isolation_verified { get; set; }
}
public class SceneEntry {
    // Set only with independently verified one-shot playback evidence.
    public bool OneShotVerified { get; set; }
    public string OneShotEvidence { get; set; }
    public IndexedLoadEvidence indexed_load_evidence { get; set; }
    public ScriptLiteralEvidence script_literal_evidence { get; set; }
    public string catalog_id { get; set; }
    public object game_song_id { get; set; }
    public int? static_table_index { get; set; }
    public bool runtime_index_observed { get; set; }
    public string static_index_evidence { get; set; }
    public string category { get; set; }
    public string title_candidate { get; set; }
    public string title_status { get; set; }
    public string title_evidence { get; set; }
    public SceneUsage[] usage { get; set; }
    public SceneAxTiming sequence_ax_evidence { get; set; }
    public VisualAxScene[] visual_ax_evidence { get; set; }
    public RuntimeIndexCounts runtime_lookup_dispatch { get; set; }
    public WaveReferenceCounts wave_reference_counts { get; set; }
    public SelectedRunEvidence selected_run_evidence { get; set; }
}
public class SceneCatalog {
    public SceneEntry[] entries { get; set; }
}
public class TitleReviewEntry {
    public string catalog_id { get; set; } public int selector_index { get; set; }
    public string title_ja { get; set; } public string status { get; set; }
    public string evidence { get; set; } public string wiki { get; set; }
}
public class TitleReview {
    public TitleReviewEntry[] entries { get; set; }
}
public class ReferenceUse {
    public string place { get; set; } public string floors { get; set; } public string context { get; set; }
}
public class ReferenceLink {
    public string catalog_id { get; set; } public string basis { get; set; } public string evidence { get; set; }
}
public class ReferenceRecord {
    public string key { get; set; } public string title { get; set; } public string source { get; set; }
    public string edition { get; set; } public ReferenceUse[] uses { get; set; } public ReferenceLink[] links { get; set; }
}
public class ReferenceIndex {
    public Dictionary<string,string> sources { get; set; } public ReferenceRecord[] records { get; set; }
    public static ReferenceIndex Load(string file) {
        var data=new JavaScriptSerializer { MaxJsonLength=16000000 }.Deserialize<ReferenceIndex>(File.ReadAllText(file));
        if(data==null || data.records==null || data.sources==null) throw new InvalidDataException("Invalid reference index.");
        return data;
    }
    public static string Basis(string value) {
        string key="basis-"+(value??""); string label=Language.Get(key); return label==key?value:label;
    }
    public static string Source(string value) {
        string key="source-"+(value??""); string label=Language.Get(key); return label==key?value:label;
    }
    public static string Uses(ReferenceRecord r) {
        return String.Join(" / ",(r.uses??new ReferenceUse[0]).Select(u=>String.Join(" ",new[]{u.place,u.floors,u.context}.Where(s=>!String.IsNullOrWhiteSpace(s)).ToArray())).ToArray());
    }
    public static string Links(ReferenceRecord r) {
        return String.Join(" / ",(r.links??new ReferenceLink[0]).Select(l=>l.catalog_id+" · "+Basis(l.basis)).ToArray());
    }
    public static string LinkEvidence(ReferenceRecord r) {
        return String.Join(Environment.NewLine,(r.links??new ReferenceLink[0]).Select(l=>l.catalog_id+" · "+Basis(l.basis)+" · "+l.evidence).ToArray());
    }
}
public sealed class ReferenceBrowser : Form {
    public int EntryCount { get; private set; }
    public ReferenceBrowser(ReferenceIndex data) {
        EntryCount=data.records.Length; Text=Language.Get("reference"); Size=new Size(1100,560);
        StartPosition=FormStartPosition.CenterParent;
        TableLayoutPanel layout=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(8) };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,75)); layout.RowStyles.Add(new RowStyle(SizeType.Percent,25));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,36)); Controls.Add(layout);
        DataGridView grid=new DataGridView { Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,
            AllowUserToDeleteRows=false,RowHeadersVisible=false,MultiSelect=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill };
        foreach(string key in new[]{"reference-title","reference-source","reference-uses","reference-link"}) {
            var column=new DataGridViewTextBoxColumn { HeaderText=Language.Get(key),Name=key };
            column.FillWeight=key=="reference-uses"||key=="reference-link"?150:85; grid.Columns.Add(column);
        }
        foreach(ReferenceRecord r in data.records) {
            int i=grid.Rows.Add(r.title,ReferenceIndex.Source(r.source)+(String.IsNullOrWhiteSpace(r.edition)?"":" · "+r.edition),ReferenceIndex.Uses(r),ReferenceIndex.Links(r));
            grid.Rows[i].Tag=r;
        }
        layout.Controls.Add(grid,0,0);
        TextBox details=new TextBox { Dock=DockStyle.Fill,ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical };
        layout.Controls.Add(details,0,1);
        Action show=delegate {
            var r=grid.CurrentRow==null?null:grid.CurrentRow.Tag as ReferenceRecord;
            if(r==null) return;
            string url; data.sources.TryGetValue(r.source,out url);
            details.Text=r.key+"\r\n"+url+"\r\n"+ReferenceIndex.Uses(r)+"\r\n"+ReferenceIndex.LinkEvidence(r);
        };
        grid.SelectionChanged+=delegate { show(); }; show();
        Button close=new Button { Text=Language.Get("close"),AutoSize=true,DialogResult=DialogResult.OK,Anchor=AnchorStyles.Right };
        layout.Controls.Add(close,0,2); AcceptButton=close;
    }
}
public sealed class ScenePicker : Form {
    readonly DataGridView grid=new DataGridView();
    readonly TextBox evidence=new TextBox();
    Action refreshEvidence;
    public SceneEntry Selected { get; private set; }
    public int EntryCount { get; private set; }
    public int ReferenceCount { get; private set; }
    public int StackEntryCount { get; private set; }
    public string FirstStackEntryId { get; private set; }
    public string EvidenceText { get { return evidence.Text; } }
    public SceneEntry FindEntry(string id) {
        foreach(DataGridViewRow row in grid.Rows) {
            SceneEntry entry=row.Tag as SceneEntry; if(entry!=null && entry.catalog_id==id) return entry;
        }
        return null;
    }
    public bool SelectEntry(string id) {
        foreach(DataGridViewRow row in grid.Rows) {
            SceneEntry entry=row.Tag as SceneEntry;
            if(entry!=null && entry.catalog_id==id) {
                grid.CurrentCell=row.Cells[0]; row.Selected=true;
                if(refreshEvidence!=null) refreshEvidence();
                return true;
            }
        }
        return false;
    }
    static string State(string value) {
        if(value=="confirmed") return Language.Get("confirmed");
        if(value=="observed") return Language.Get("observed");
        if(value=="inferred") return Language.Get("inferred");
        return Language.Get("unconfirmed");
    }
    static string Category(string value) {
        string key="cat-"+(value??"unknown"), text=Language.Get(key);
        return text==key?(value??""):text;
    }
    public ScenePicker(string catalog) {
        SceneCatalog data=new JavaScriptSerializer { MaxJsonLength=16000000 }.Deserialize<SceneCatalog>(File.ReadAllText(catalog));
        if(data==null || data.entries==null) throw new InvalidDataException("Invalid scene catalog.");
        string titlePath=Path.Combine(Path.GetDirectoryName(catalog),"title-review.json");
        if(File.Exists(titlePath)) {
            TitleReview review=new JavaScriptSerializer { MaxJsonLength=4000000 }.Deserialize<TitleReview>(File.ReadAllText(titlePath));
            var titles=(review.entries??new TitleReviewEntry[0]).ToDictionary(t=>t.catalog_id,StringComparer.Ordinal);
            foreach(SceneEntry item in data.entries) {
                TitleReviewEntry title;
                if(!titles.TryGetValue(item.catalog_id,out title) || item.static_table_index!=title.selector_index) continue;
                if(!String.IsNullOrWhiteSpace(title.title_ja)) item.title_candidate=title.title_ja;
                item.title_status=title.status;
                item.title_evidence=(item.title_evidence??"")+" | "+title.status+": "+title.evidence+" | "+title.wiki;
            }
        }
        EntryCount=data.entries.Length;
        string referencePath=Path.Combine(Path.GetDirectoryName(catalog),"reference-crosswalk.json");
        ReferenceIndex references=File.Exists(referencePath)?ReferenceIndex.Load(referencePath):null;
        string runtimePath=Path.Combine(Path.GetDirectoryName(catalog),"runtime-coverage.json");
        RuntimeCoverageIndex coverage=File.Exists(runtimePath)?new JavaScriptSerializer { MaxJsonLength=4000000 }
            .Deserialize<RuntimeCoverageIndex>(File.ReadAllText(runtimePath)):null;
        string stackPath=Path.Combine(Path.GetDirectoryName(catalog),"dispatch-stack-summary.json");
        DispatchStackIndex stacks=File.Exists(stackPath)?new JavaScriptSerializer { MaxJsonLength=4000000 }
            .Deserialize<DispatchStackIndex>(File.ReadAllText(stackPath)):null;
        StackEntryCount=stacks==null || stacks.sequences==null?0:stacks.sequences.Count(p=>p.Value.starts>0);
        FirstStackEntryId=StackEntryCount==0?null:"sequence-"+stacks.sequences.Where(p=>p.Value.starts>0).Select(p=>p.Key).OrderBy(k=>k,StringComparer.Ordinal).First();
        string reviewedPath=Path.Combine(Path.GetDirectoryName(catalog),"reviewed-frame-dispatch.json");
        ReviewedFrames reviewed=File.Exists(reviewedPath)?new JavaScriptSerializer { MaxJsonLength=4000000 }
            .Deserialize<ReviewedFrames>(File.ReadAllText(reviewedPath)):null;
        string reviewedV9Path=Path.Combine(Path.GetDirectoryName(catalog),"reviewed-frame-dispatch-v9.json");
        ReviewedFrames reviewedV9=File.Exists(reviewedV9Path)?new JavaScriptSerializer { MaxJsonLength=4000000 }
            .Deserialize<ReviewedFrames>(File.ReadAllText(reviewedV9Path)):null;
        ReferenceCount=references==null?0:references.records.Length;
        Text=Language.Get("scenes"); Size=new Size(1050,590); MinimumSize=new Size(700,400);
        StartPosition=FormStartPosition.CenterParent; Font=new Font("Segoe UI",9F);
        TableLayoutPanel layout=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(8) };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,75)); layout.RowStyles.Add(new RowStyle(SizeType.Percent,25));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,38)); Controls.Add(layout);
        grid.Dock=DockStyle.Fill; grid.ReadOnly=true; grid.AllowUserToAddRows=false; grid.AllowUserToDeleteRows=false;
        grid.RowHeadersVisible=false; grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect; grid.MultiSelect=false;
        grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
        foreach(string key in new[]{"localid","gameid","title","titlestatus","category","scene","scenestatus","status"}) {
            DataGridViewTextBoxColumn c=new DataGridViewTextBoxColumn { Name=key,HeaderText=Language.Get(key=="gameid"?"index-label":key) };
            c.FillWeight=key=="scene"?160:key=="title"?115:key=="titlestatus"?135:key=="localid"?115:80; grid.Columns.Add(c);
        }
        layout.Controls.Add(grid,0,0);
        foreach(SceneEntry entry in data.entries) {
            SceneUsage[] usage=entry.usage??new SceneUsage[0];
            string observed=usage.Length>0 && usage.All(u=>u.scene_status=="observed")?"observed":
                usage.Any(u=>u.scene_status=="observed" || u.scene_status=="inferred")?"inferred":"unconfirmed";
            string music=usage.Any(u=>u.music_status=="confirmed" && !String.IsNullOrWhiteSpace(u.evidence))?"confirmed":
                usage.Any(u=>u.music_status=="inferred")?"inferred":"unconfirmed";
            string titleStatus=entry.title_status=="user_listening_confirmed"?Language.Get("title-listening"):
                entry.title_status=="user_name_confirmed" || entry.title_status=="user_requested_first_dungeon_name"?Language.Get("title-user"):
                entry.title_status=="awaiting_user_name_choice"?Language.Get("title-awaiting"):
                entry.title_status=="official_place_name"?Language.Get("title-place"):
                entry.title_status=="scene_hint_only"?Language.Get("title-scene"):
                entry.title_status=="wiki_hint" || entry.title_status=="edition_candidate"?Language.Get("title-wiki"):
                String.IsNullOrWhiteSpace(entry.title_candidate)?"":Language.Get("unconfirmed");
            RuntimeSequenceCoverage coverageRow=null;
            if(coverage!=null && coverage.sequences!=null && entry.catalog_id.StartsWith("sequence-"))
                coverage.sequences.TryGetValue(entry.catalog_id.Substring(9),out coverageRow);
            bool runtime=entry.runtime_index_observed || (coverageRow!=null && coverageRow.Starts>0) ||
                (entry.runtime_lookup_dispatch!=null && entry.runtime_lookup_dispatch.start_dispatches>0);
            string index=entry.static_table_index.HasValue?entry.static_table_index.Value+" · "+Language.Get(runtime?"index-runtime":"index-static"):String.Empty;
            int n=grid.Rows.Add(entry.catalog_id,index,entry.title_candidate,titleStatus,Category(entry.category),
                String.Join(" / ",usage.Select(u=>u.scene).ToArray()),State(observed),State(music));
            grid.Rows[n].Tag=entry;
        }
        evidence.Dock=DockStyle.Fill; evidence.Multiline=true; evidence.ReadOnly=true; evidence.ScrollBars=ScrollBars.Vertical;
        layout.Controls.Add(evidence,0,1);
        Action showEvidence=delegate {
            SceneEntry item=grid.CurrentRow==null?null:grid.CurrentRow.Tag as SceneEntry;
            RuntimeSequenceCoverage observed=null;
            DispatchStackSummary stack=null;
            if(item!=null && coverage!=null && coverage.sequences!=null && item.catalog_id.StartsWith("sequence-"))
                coverage.sequences.TryGetValue(item.catalog_id.Substring(9),out observed);
            if(item!=null && stacks!=null && stacks.sequences!=null && item.catalog_id.StartsWith("sequence-"))
                stacks.sequences.TryGetValue(item.catalog_id.Substring(9),out stack);
            evidence.Text=item==null?"":String.Join(Environment.NewLine,(item.usage??new SceneUsage[0])
                .Select(u=>u.scene+" | "+State(u.scene_status)+" / "+State(u.music_status)+" | "+u.evidence)
                  .Concat(item.script_literal_evidence==null?new string[0]:new[]{Language.Get("script-literal")+" · "+
                      item.script_literal_evidence.count+" · "+String.Join(" / ",item.script_literal_evidence.scripts??new string[0])})
                  .Concat(item.indexed_load_evidence==null?new string[0]:new[]{Language.Get("indexed-load")+" · "+
                      item.indexed_load_evidence.edition+" #"+item.indexed_load_evidence.table_index+" · "+item.indexed_load_evidence.load_pc})
                .Concat(String.IsNullOrWhiteSpace(item.static_index_evidence)?new string[0]:new[]{item.static_index_evidence})
                .Concat(stack==null || stack.starts==0?new string[0]:new[]{Language.Get("dispatch-stack")+" "+stack.starts+
                    " · "+stack.distinct_chains+" · "+String.Join(" / ",stack.nearest_returns??new string[0])})
                .Concat(stack==null || stack.static_name_matches==0?new string[0]:
                    new[]{Language.Get("static-name-match")+" "+stack.static_name_matches})
                .Concat(observed==null?new string[0]:new[]{Language.Get("runtime-coverage")+" "+observed.Starts+
                    " · "+observed.RunsWithStarts+"/"+(observed.runs==null?0:observed.runs.Count)+
                    " · "+Language.Get("lookup-count")+" "+observed.Lookups})
                .Concat(observed!=null || item.runtime_lookup_dispatch==null?new string[0]:
                    new[]{Language.Get("lookup-count")+" "+item.runtime_lookup_dispatch.lookup_observations+
                          " · "+Language.Get("dispatch-count")+" "+item.runtime_lookup_dispatch.start_dispatches})
                .Concat(item.sequence_ax_evidence==null || item.sequence_ax_evidence.return_candidate==null?new string[0]:
                    new[]{Language.Get("ax-timing")+" "+item.sequence_ax_evidence.return_candidate.matches+"/"+item.sequence_ax_evidence.return_candidate.events})
                .Concat(item.wave_reference_counts==null?new string[0]:
                    new[]{Language.Get("wave-sharing")+" "+item.wave_reference_counts.slots+" · "+
                          Language.Get("wave-bgm")+" "+item.wave_reference_counts.shared_bgm+" · "+
                          Language.Get("wave-excluded")+" "+item.wave_reference_counts.shared_excluded+" · "+
                          Language.Get("wave-missing")+" "+item.wave_reference_counts.missing_addresses+"/"+
                          item.wave_reference_counts.missing_programs})
                .Concat(item.selected_run_evidence==null?new string[0]:
                    new[]{Language.Get("selected-return")+" "+item.selected_run_evidence.return_matches+"/"+
                          item.selected_run_evidence.return_events,
                          Language.Get("selected-pcm")+" "+item.selected_run_evidence.max_equal_frames+"/"+
                          item.selected_run_evidence.window_frames})
                .Concat((item.visual_ax_evidence??new VisualAxScene[0]).Select(v=>Language.Get("visual-frame")+" "+v.frame+" · "+v.scene))
                .Concat(reviewed==null || reviewed.rows==null?new string[0]:reviewed.rows
                    .Where(v=>v.active_dispatch_candidates!=null && v.active_dispatch_candidates.Any(d=>"sequence-"+d.sequence==item.catalog_id))
                    .Select(v=>Language.Get("visual-frame")+" "+v.frame+" · "+v.scene+" · "+Language.Get("inferred")))
                .Concat(reviewedV9==null || reviewedV9.rows==null?new string[0]:reviewedV9.rows
                    .Where(v=>v.active_dispatch_candidates!=null && v.active_dispatch_candidates.Any(d=>"sequence-"+d.sequence==item.catalog_id))
                    .Select(v=>Language.Get("visual-frame")+" v9 · "+v.frame+" · "+v.scene+" · "+Language.Get("inferred")))
                .Concat(String.IsNullOrWhiteSpace(item.title_evidence)?new string[0]:new[]{item.title_evidence})
                .Concat(references==null?new string[0]:references.records.Where(r=>(r.links??new ReferenceLink[0]).Any(l=>l.catalog_id==item.catalog_id))
                    .Select(r=>r.title+" | "+ReferenceIndex.Source(r.source)+" | "+ReferenceIndex.Uses(r)+" | "+ReferenceIndex.LinkEvidence(r))).ToArray());
        };
        refreshEvidence=showEvidence;
        grid.SelectionChanged+=delegate { showEvidence(); };
        grid.CurrentCellChanged+=delegate { showEvidence(); };
        Button add=new Button { Text=Language.Get("choose"),AutoSize=true,Anchor=AnchorStyles.Right };
        add.Click+=delegate {
            if(grid.CurrentRow==null) return;
            Selected=grid.CurrentRow.Tag as SceneEntry;
            if(Selected!=null) { DialogResult=DialogResult.OK; Close(); }
        };
        grid.CellDoubleClick+=delegate(object sender,DataGridViewCellEventArgs e) { if(e.RowIndex>=0) add.PerformClick(); };
        FlowLayoutPanel buttons=new FlowLayoutPanel { Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft };
        buttons.Controls.Add(add);
        if(references!=null) {
            Button browse=new Button { Text=Language.Get("reference"),AutoSize=true };
            browse.Click+=delegate { using(ReferenceBrowser dialog=new ReferenceBrowser(references)) dialog.ShowDialog(this); };
            buttons.Controls.Add(browse);
        }
        layout.Controls.Add(buttons,0,2); AcceptButton=add;
        if(grid.Rows.Count>0) { grid.CurrentCell=grid.Rows[0].Cells[0]; grid.Rows[0].Selected=true; }
        showEvidence();
    }
}
}
