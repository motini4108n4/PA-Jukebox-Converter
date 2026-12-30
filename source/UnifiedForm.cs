using AdventureExport;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Media;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace AdventureUnified {
public class TrackRow {
    public bool OneShotVerified { get; set; }
    public string OneShotEvidence { get; set; }
    public string NativeOneShotReviewFile { get; set; }
    public string RuntimeLoopReviewFile { get; set; }
    public string DmaReviewDirectory { get; set; }
    public bool DmaAllowLocal { get; set; }
    public bool DmaUsePhaseAnchor { get; set; }
    public string TitleStatus { get; set; }
    public string TitleEvidence { get; set; }
    public bool Use { get; set; }
    public string Id { get; set; }
    public string Input { get; set; }
    public int Number { get; set; }
    public string Status { get; set; }
    public string Evidence { get; set; }
    public string Scene { get; set; }
    public string GameSongId { get; set; }
    public string Category { get; set; }
    public string SceneStatus { get; set; }
    public string Member { get; set; }
    public string Kind { get; set; }
    public Dictionary<string,string> Titles { get; set; }
    public long? Start { get; set; }
    public long? End { get; set; }
    public int Passes { get; set; }
    public TrackRow() { Use=true; Status="unconfirmed"; TitleStatus="unconfirmed"; Titles=new Dictionary<string,string>(); Passes=1; }
}
public class CatalogDoc { public string Edition { get; set; } public TrackRow[] Tracks { get; set; } }
public class UiSettings {
    public string Edition { get; set; } public string ProvenanceTmd { get; set; } public string ProvenanceApp { get; set; } public bool Kanji { get; set; }
    public string Ui { get; set; } public string Titles { get; set; }
    public string Input { get; set; } public string Output { get; set; } public string Wad { get; set; }
    public string Format { get; set; } public string Album { get; set; } public string Artist { get; set; }
    public string Composer { get; set; } public string Genre { get; set; } public string Cover { get; set; }
    public int Rate { get; set; } public int Channels { get; set; } public int Depth { get; set; }
    public int Flac { get; set; } public int Mp3 { get; set; } public int Kbps { get; set; }
    public int Passes { get; set; } public decimal Minutes { get; set; } public decimal Fade { get; set; }
    public int Workers { get; set; } public int Scope { get; set; } public int NonLoop { get; set; }
    public string Start { get; set; } public string End { get; set; }
    public bool? Embedded { get; set; } public int? Filter { get; set; }
    public string CaptureStart { get; set; } public string CaptureEnd { get; set; }
    public string SceneSource { get; set; }
    public bool CandidateCrop { get; set; }
    public bool VideoProbe { get; set; }
}
public class Choice {
    public string Key;
    public Choice(string key) { Key=key; }
    public override string ToString() { return Language.Get(Key); }
}
public class UnifiedForm : Form {
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    readonly string baseDir, settingsPath;
    readonly Dictionary<Control,string> labels=new Dictionary<Control,string>();
    readonly Dictionary<ComboBox,string[]> choices=new Dictionary<ComboBox,string[]>();
    readonly List<TrackRow> tracks=new List<TrackRow>();
    List<TrackRow> directRows=new List<TrackRow>(); readonly List<TrackRow> fileRows=new List<TrackRow>(); readonly Dictionary<string,List<TrackRow>> directEditionRows=new Dictionary<string,List<TrackRow>>();
    bool showingDirect;
    public class DirectSong { public int selector {get;set;} public string key {get;set;} public string title {get;set;} public string category {get;set;} }
    public class DirectTitle { public int selector_candidate {get;set;} public string kana {get;set;} public string kanji {get;set;} }
    public class DirectTitles { public DirectTitle[] entries {get;set;} }
    public class DirectEdit { public int selector {get;set;} public string title {get;set;} public int order {get;set;} }
    public class DirectResult { public int selector {get;set;} public string file {get;set;} }
    public class DirectReport { public DirectResult[] results {get;set;} }
    int DirectId(TrackRow r) { return Int32.Parse(r.Id.Substring(4),Inv); }
    void LoadDirectRows() {
        if(directEditionRows.TryGetValue(Edition,out directRows))return; directRows=new List<TrackRow>(); directEditionRows[Edition]=directRows;
        var catalog=json.Deserialize<DirectSong[]>(File.ReadAllText(Path.Combine(baseDir,"rom-trial","selectors.json")));
        var names=json.Deserialize<DirectTitles>(File.ReadAllText(Path.Combine(baseDir,"resources","editions",Edition,"titles.json")));
        int n=0;
        foreach(var x in catalog.Where(x=>x.category=="bgm")) {
            var row=new TrackRow { Id="ROM-"+x.selector.ToString("D2"),GameSongId=x.key,Number=++n,Use=true,Category=x.category,Input="" };
            var name=names.entries.FirstOrDefault(y=>y.selector_candidate==x.selector);
            row.Titles["ja"]=name==null?(x.title??x.key):name.kana;
            row.Titles["ja-Kanji"]=name==null?row.Titles["ja"]:name.kanji??row.Titles["ja"];
            directRows.Add(row);
        }
    }
    void SwitchDirect(bool direct) {
        if(direct==showingDirect)return;
        if(direct) { fileRows.Clear();fileRows.AddRange(tracks);tracks.Clear();LoadDirectRows();tracks.AddRange(directRows); }
        else { tracks.Clear();tracks.AddRange(fileRows); }
        showingDirect=direct;active=null;RefreshGrid();
    }
    DirectEdit[] DirectEdits(bool selected) { return tracks.Where(t=>!selected||t.Use).Select(t=>new DirectEdit{selector=DirectId(t),title=TitleOf(t),order=t.Number}).ToArray(); }
    void ImportDirect(string path) {
        var items=json.Deserialize<DirectEdit[]>(File.ReadAllText(path));
        if(items==null||items.Length==0||items.Length>42||items.Select(x=>x.selector).Distinct().Count()!=items.Length||
           items.Any(x=>x.order<1||x.order>99999||x.title==null||x.title.Length>512||!tracks.Any(t=>DirectId(t)==x.selector)))
            throw new InvalidDataException("Invalid title correspondence table.");
        foreach(var x in items) { var r=tracks.First(t=>DirectId(t)==x.selector);r.Number=x.order;r.Titles[TitleKey]=x.title; }
        RefreshGrid();
    }
    void LoadDirectOutputs(string job) {
        var path=Path.Combine(job,"job-result.json");if(!File.Exists(path))return;
        var d=json.Deserialize<DirectReport>(File.ReadAllText(path));if(d==null||d.results==null)return;
        foreach(var x in d.results) {
            var row=tracks.FirstOrDefault(t=>DirectId(t)==x.selector);if(row==null)continue;
            var file=Path.GetFullPath(Path.Combine(job,x.file));
            if(file.StartsWith(Path.GetFullPath(job)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)&&File.Exists(file))row.Input=file;
        }
        RefreshGrid();
    }
    readonly Dictionary<string,DataGridViewColumn> columns=new Dictionary<string,DataGridViewColumn>();
    readonly JavaScriptSerializer json=new JavaScriptSerializer { MaxJsonLength=16000000 };
    readonly ComboBox uiLang=new ComboBox(), titleLang=new ComboBox(), mode=new ComboBox(), format=new ComboBox();
    readonly ComboBox edition=new ComboBox(), script=new ComboBox();
    readonly TextBox provenanceTmd=new TextBox(), provenanceApp=new TextBox();
    readonly Label editionInfo=new Label { Dock=DockStyle.Fill,AutoEllipsis=true };
    int lastEdition=1;
    string titleEditKey="ja";
    string Edition { get { return EditionGuard.Editions[Math.Max(0,edition.SelectedIndex)]; } }
    string EditionRoot { get { return Edition=="WPAJ"?Path.Combine(baseDir,"resources"):Path.Combine(baseDir,"resources","editions",Edition); } }
    string TitleKey { get { return Language.Codes[Math.Max(0,titleLang.SelectedIndex)]=="ja" && script.SelectedIndex==1?"ja-Kanji":Language.Codes[Math.Max(0,titleLang.SelectedIndex)]; } }
    readonly ComboBox rate=new ComboBox(), channels=new ComboBox(), depth=new ComboBox(), flac=new ComboBox(), mp3=new ComboBox(), kbps=new ComboBox();
    readonly ComboBox scope=new ComboBox(), nonLoop=new ComboBox(), status=new ComboBox(), sceneStatus=new ComboBox();
    readonly ComboBox titleStatus=new ComboBox();
    readonly ComboBox composerMode=new ComboBox();
    readonly ToolTip composerTip=new ToolTip();
    bool composerAuto, composerApplying;
    readonly TextBox input=new TextBox(), output=new TextBox(), wad=new TextBox(), album=new TextBox(), artist=new TextBox(),
        composer=new TextBox(), genre=new TextBox(), cover=new TextBox(), id=new TextBox(), title=new TextBox(),
        scene=new TextBox(), evidence=new TextBox(), gameId=new TextBox(), category=new TextBox(), audioFile=new TextBox(), startFrame=new TextBox(), endFrame=new TextBox(),
        commonStart=new TextBox(), commonEnd=new TextBox(), captureStart=new TextBox(), captureEnd=new TextBox(),
        sceneSource=new TextBox();
    readonly NumericUpDown seconds=Num(10,3600,175), number=Num(1,99999,1), passes=Num(1,10000,1),
        trackPasses=Num(1,10000,1), minutes=Num(0,10000,0), fade=Num(0,3600,0), workers=Num(1,6,6);
    readonly ComboBox bank=new ComboBox();
    readonly CheckBox allow=new CheckBox(), embedded=new CheckBox { Checked=true }, candidateCrop=new CheckBox(), videoProbe=new CheckBox(), oneShot=new CheckBox();
    readonly TextBox oneShotEvidence=new TextBox(), runtimeLoopReview=new TextBox(), titleEvidence=new TextBox();
    readonly DataGridView grid=new DataGridView();
    readonly TextBox log=new TextBox();
    readonly ProgressBar progress=new ProgressBar();
    readonly Label state=new Label();
    readonly Button start=new Button(), stop=new Button();
    readonly Panel scroll=new Panel();
    Control romTrialTracks,romTrialConversion;
    TableLayoutPanel fileConvertPanel,directConvertPanel,basicPanel,quickPanel;
    readonly Dictionary<Control,TableLayoutPanelCellPosition> directControlLocations=new Dictionary<Control,TableLayoutPanelCellPosition>();
    bool directLayout;
    void ArrangeDirectLayout(bool trial) {
        if(fileConvertPanel==null||directConvertPanel==null||directLayout==trial)return;
        var controls=new[]{(Control)format,workers,passes,flac};
        if(trial) {
            for(int i=0;i<controls.Length;i++) {
                var c=controls[i];var old=fileConvertPanel.GetPositionFromControl(c);var lbl=fileConvertPanel.GetControlFromPosition(old.Column-1,old.Row);
                directControlLocations[c]=old;directControlLocations[lbl]=fileConvertPanel.GetPositionFromControl(lbl);
                int col=(i%2)*2,row=i/2;directConvertPanel.Controls.Add(lbl,col,row);directConvertPanel.Controls.Add(c,col+1,row);
            }
            fileConvertPanel.Visible=false;directConvertPanel.Visible=true;directConvertPanel.BringToFront();
            body.RowStyles[body.GetRow(romTrialConversion)].Height=112;
        } else {
            foreach(var x in directControlLocations.ToArray())fileConvertPanel.Controls.Add(x.Key,x.Value.Column,x.Value.Row);
            directControlLocations.Clear();fileConvertPanel.Visible=true;directConvertPanel.Visible=false;fileConvertPanel.BringToFront();
            body.RowStyles[body.GetRow(romTrialConversion)].Height=184;
        }
        if(quickPanel!=null) {audioFile.Parent.Visible=!trial;var l=quickPanel.GetControlFromPosition(2,0);if(l!=null)l.Visible=!trial;}
        if(basicPanel!=null){var il=basicPanel.GetControlFromPosition(0,1);var ip=input.Parent;if(il!=null)il.Visible=!trial;ip.Visible=!trial;}
        directLayout=trial;
    }
    readonly TableLayoutPanel body=new TableLayoutPanel();
    readonly Dictionary<GroupBox,int> advancedGroups=new Dictionary<GroupBox,int>();
    readonly PictureBox coverPreview=new PictureBox { SizeMode=PictureBoxSizeMode.Zoom, Dock=DockStyle.Fill, BackColor=SystemColors.ControlLight };
    Button advancedButton;
    bool advancedVisible;
    TrackRow active;
    CancellationTokenSource cancel;
    SoundPlayer player;
    MemoryStream previewStream;
    System.Windows.Forms.Timer previewTimer;
    bool changing, filling, loading, running, closeAfterStop;
    int titleEditIndex;
    string loadedTitle="";
    public UnifiedForm(string settingsFile) {
        baseDir=AppDomain.CurrentDomain.BaseDirectory;
        settingsPath=settingsFile ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AdventureSquadOST-v15-speed-review","settings.json");
        Text="PA-Jukebox Converter"; Font=new Font("Segoe UI",9F); AutoScaleMode=AutoScaleMode.Dpi;
        StartPosition=FormStartPosition.CenterScreen; Size=new Size(1180,1000); MinimumSize=new Size(860,620);
        Build(); LoadSettings(); Localize(); UpdateMode(); UpdateScope();
        minutes.DecimalPlaces=2; minutes.Increment=0.25m; fade.DecimalPlaces=2; fade.Increment=0.25m;
        FormClosing+=delegate(object s,FormClosingEventArgs e) {
            if(running) { e.Cancel=true; closeAfterStop=true; RequestStop(); return; }
            EndPreview();
            try { SaveSettings(); } catch(Exception ex) { WriteLog(ex.Message); }
        };
    }
    static NumericUpDown Num(decimal min,decimal max,decimal value) {
        return new NumericUpDown { Minimum=min,Maximum=max,Value=value,Width=75 };
    }
    void Labelled(Control c,string key) { labels[c]=key; c.Text=Language.Get(key); }
    Label LabelFor(string key) {
        Label l=new Label { Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true };
        Labelled(l,key); return l;
    }
    Button ButtonFor(string key,EventHandler action) {
        Button b=new Button { AutoSize=true,Height=28,Margin=new Padding(3) };
        Labelled(b,key); b.Click+=action; return b;
    }
    void Raw(ComboBox box,object[] items,int index) {
        box.DropDownStyle=ComboBoxStyle.DropDownList; box.Dock=DockStyle.Fill;
        box.Items.AddRange(items); box.SelectedIndex=index;
    }
    void Choices(ComboBox box,string[] keys,int index) {
        choices[box]=keys; box.DropDownStyle=ComboBoxStyle.DropDownList; box.Dock=DockStyle.Fill;
        foreach(string key in keys) box.Items.Add(new Choice(key)); box.SelectedIndex=index;
    }
    GroupBox Group(string key,Control control,int height) {
        GroupBox g=new GroupBox { Dock=DockStyle.Fill,Padding=new Padding(10,13,10,6),Margin=new Padding(5,4,5,4) };
        Labelled(g,key); control.Dock=DockStyle.Fill; g.Controls.Add(control);
        int n=body.RowCount++; body.RowStyles.Add(new RowStyle(SizeType.Absolute,height)); body.Controls.Add(g,0,n); return g;
    }
    void AdvancedGroup(string key,Control control,int height) {
        var g=Group(key,control,height); advancedGroups[g]=height;
        body.RowStyles[body.GetRow(g)].Height=0; g.Visible=false;
    }
    void ToggleAdvanced() {
        advancedVisible=!advancedVisible;
        body.SuspendLayout();
        foreach(var g in advancedGroups) { g.Key.Visible=advancedVisible; body.RowStyles[body.GetRow(g.Key)].Height=advancedVisible?g.Value:0; }
        Labelled(advancedButton,advancedVisible?"advanced-close":"advanced");
        body.ResumeLayout(true);
    }
    void UpdateCoverPreview() {
        var previous=coverPreview.Image; coverPreview.Image=null;
        if(previous!=null) previous.Dispose();
        if(!File.Exists(cover.Text)) return;
        try { using(var source=Image.FromFile(cover.Text)) coverPreview.Image=new Bitmap(source); } catch(Exception) {}
    }
    TableLayoutPanel Fields(int rows) {
        TableLayoutPanel p=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=4,RowCount=rows };
        p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,20)); p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,30));
        p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,20)); p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,30));
        for(int i=0;i<rows;i++) p.RowStyles.Add(new RowStyle(SizeType.Percent,100F/rows));
        return p;
    }
    void Field(TableLayoutPanel p,int row,int side,string key,Control c) {
        int col=side*2; p.Controls.Add(LabelFor(key),col,row); c.Dock=DockStyle.Fill; c.Margin=new Padding(3,2,5,2);
        p.Controls.Add(c,col+1,row);
    }
    Control PathBox(TextBox box,bool folder,Func<string> filter) {
        TableLayoutPanel p=new TableLayoutPanel { ColumnCount=2,RowCount=1,Dock=DockStyle.Fill };
        p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); p.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,76));
        p.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        box.Dock=DockStyle.Fill; box.Margin=new Padding(0,1,4,1); p.Controls.Add(box,0,0);
        Button browse=ButtonFor("browse",delegate {
            if(folder) { using(FolderBrowserDialog d=new FolderBrowserDialog()) { if(d.ShowDialog(this)==DialogResult.OK) box.Text=d.SelectedPath; } }
            else { using(OpenFileDialog d=new OpenFileDialog { Filter=filter() }) { if(d.ShowDialog(this)==DialogResult.OK) box.Text=d.FileName; } }
        });
        browse.AutoSize=false; browse.Dock=DockStyle.Fill; browse.Margin=new Padding(0,1,0,1);
        p.Controls.Add(browse,1,0); return p;
    }
    void Build() {
        TableLayoutPanel root=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(6) };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,78)); root.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,114)); Controls.Add(root);
        TableLayoutPanel header=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=2 }; header.RowStyles.Add(new RowStyle(SizeType.Absolute,36)); header.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        FlowLayoutPanel headerBrand=new FlowLayoutPanel { Dock=DockStyle.Fill,WrapContents=false };
        FlowLayoutPanel headerSettings=new FlowLayoutPanel { Dock=DockStyle.Fill,WrapContents=true };
        header.Controls.Add(headerBrand,0,0); header.Controls.Add(headerSettings,0,1);
        Label brand=new Label { AutoSize=true,Font=new Font("Segoe UI",13F,FontStyle.Bold),Margin=new Padding(5,7,20,0) };
        Labelled(brand,"app"); headerBrand.Controls.Add(brand);
        Label ul=LabelFor("ui"); ul.AutoSize=true; ul.Margin=new Padding(4,7,4,0); headerSettings.Controls.Add(ul);
        Raw(uiLang,Language.Names.Cast<object>().ToArray(),0); uiLang.Width=105; uiLang.Dock=DockStyle.None; headerSettings.Controls.Add(uiLang);
        Label tl=LabelFor("titles"); tl.AutoSize=true; tl.Margin=new Padding(12,7,4,0); headerSettings.Controls.Add(tl);
        Raw(titleLang,Language.Names.Cast<object>().ToArray(),0); titleLang.Width=105; titleLang.Dock=DockStyle.None; headerSettings.Controls.Add(titleLang);
        Label sl=LabelFor("script"); sl.AutoSize=true; sl.Margin=new Padding(8,7,4,0); headerSettings.Controls.Add(sl);
        Raw(script,new object[]{new Choice("kana"),new Choice("kanji")},0); script.Width=76; script.Dock=DockStyle.None; headerSettings.Controls.Add(script);
        Label el=LabelFor("edition"); el.AutoSize=true; el.Margin=new Padding(8,7,4,0); headerBrand.Controls.Add(el);
        Raw(edition,new object[]{"炎 / WPFJ","嵐 / WPAJ","光 / WPHJ"},1); edition.Width=100; edition.Dock=DockStyle.None; headerBrand.Controls.Add(edition);
        root.Controls.Add(header,0,0);
        scroll.Dock=DockStyle.Fill; scroll.AutoScroll=true; root.Controls.Add(scroll,0,1);
        body.Dock=DockStyle.Top; body.AutoSize=true; body.AutoSizeMode=AutoSizeMode.GrowAndShrink; body.ColumnCount=1;
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); scroll.Controls.Add(body);

        TableLayoutPanel basic=Fields(2);basicPanel=basic;
        Choices(mode,new[]{"files","romtrial"},1); Field(basic,0,0,"source",mode);
        Field(basic,0,1,"output",PathBox(output,true,null));
        Field(basic,1,0,"input",PathBox(input,true,null));
        Field(basic,1,1,"wad",PathBox(wad,false,delegate { return "WAD|*.wad|All files|*.*"; }));
        Group("basic",basic,96);

        TableLayoutPanel rec=Fields(6);
        Choices(bank,new[]{"filteroff","filterbank","filtermenu","filterbeach"},0);
        Field(rec,0,0,"seconds",seconds); Field(rec,0,1,"bank",bank);
        Field(rec,1,0,"capturestart",captureStart); Field(rec,1,1,"captureend",captureEnd);
        Field(rec,2,0,"scenesource",PathBox(sceneSource,false,delegate { return "Extracted APP/U8|*.app;*.u8|All files|*.*"; }));
        Labelled(candidateCrop,"candidatecrop"); candidateCrop.Dock=DockStyle.Fill;
        rec.Controls.Add(candidateCrop,1,3); rec.SetColumnSpan(candidateCrop,3);
        Labelled(videoProbe,"videoprobe"); videoProbe.Dock=DockStyle.Fill;
        rec.Controls.Add(videoProbe,1,4); rec.SetColumnSpan(videoProbe,3);
        Field(rec,5,0,"tmd",PathBox(provenanceTmd,false,delegate { return "TMD|*.tmd|All files|*.*"; }));
        Field(rec,5,1,"parent-app",PathBox(provenanceApp,false,delegate { return "APP|*.app|All files|*.*"; }));
        TableLayoutPanel opt=Fields(4);
        Raw(format,new object[]{"FLAC","WAV","MP3","ALAC"},0);
        Field(opt,0,0,"artist",artist); Field(opt,0,1,"album",album);
        Field(opt,1,0,"genre",genre);
        TableLayoutPanel composerRow=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0) };
        composerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,92)); composerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        Choices(composerMode,new[]{"composer-mode-ja","composer-mode-en","composer-mode-kana","composer-mode-custom","composer-mode-none"},3);
        composerRow.Controls.Add(composerMode,0,0); composer.Dock=DockStyle.Fill; composerRow.Controls.Add(composer,1,0);
        composerMode.SelectedIndexChanged+=delegate { if(changing || composerApplying) return;
            composerAuto=false; int k=composerMode.SelectedIndex;
            if(k!=3) SetComposer(Edition!="WPAJ"?"":k==0?BgmCredits.Japanese:k==1?BgmCredits.English:k==2?BgmCredits.StaffKana:"");
        };
        composer.TextChanged+=delegate { if(!composerApplying && !changing) { composerAuto=false; SyncComposerMode(); } };
        opt.Controls.Add(LabelFor("composer"),0,2); opt.Controls.Add(composerRow,1,2); opt.SetColumnSpan(composerRow,3);
        var coverRow=new TableLayoutPanel { ColumnCount=2,RowCount=1,Dock=DockStyle.Fill,Margin=new Padding(0) };
        coverRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); coverRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,38)); coverRow.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        var coverPath=PathBox(cover,false,delegate { return "Images|*.png;*.jpg;*.jpeg|All files|*.*"; }); coverPath.Margin=new Padding(0); coverRow.Controls.Add(coverPath,0,0); coverRow.Controls.Add(coverPreview,1,0);
        cover.TextChanged+=delegate { UpdateCoverPreview(); };
        opt.Controls.Add(LabelFor("cover"),0,3); opt.Controls.Add(coverRow,1,3); opt.SetColumnSpan(coverRow,3);
        Group("metadata",opt,166);

        TableLayoutPanel trackPanel=new TableLayoutPanel { ColumnCount=1,RowCount=3 };
        trackPanel.RowStyles.Add(new RowStyle(SizeType.Percent,100)); trackPanel.RowStyles.Add(new RowStyle(SizeType.Absolute,33)); trackPanel.RowStyles.Add(new RowStyle(SizeType.Absolute,68));
        grid.Dock=DockStyle.Fill; grid.AllowUserToAddRows=false; grid.AllowUserToDeleteRows=false;
        grid.RowHeadersVisible=false; grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;
        grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill; grid.MultiSelect=false;
        AddColumn("use",new DataGridViewCheckBoxColumn(),45); AddColumn("id",new DataGridViewTextBoxColumn(),110);
        AddColumn("number",new DataGridViewTextBoxColumn(),55); AddColumn("title",new DataGridViewTextBoxColumn(),200);
        AddColumn("status",new DataGridViewTextBoxColumn(),95); columns["status"].Visible=false; AddColumn("scene",new DataGridViewTextBoxColumn(),160); columns["scene"].Visible=false;
        grid.CellValueChanged+=delegate(object s,DataGridViewCellEventArgs e) {
            if(!filling && e.RowIndex>=0 && e.ColumnIndex==0) tracks[e.RowIndex].Use=Convert.ToBoolean(grid.Rows[e.RowIndex].Cells[0].Value);
        };
        grid.CurrentCellDirtyStateChanged+=delegate { if(grid.IsCurrentCellDirty) grid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
        grid.SelectionChanged+=delegate {
            if(filling || grid.CurrentRow==null) return;
            TrackRow next=grid.CurrentRow.Tag as TrackRow;
            if(next==active) return;
            if(active!=null && !loading) {
                try { Commit(); } catch(Exception ex) {
                    WriteLog(ex.Message); int old=tracks.IndexOf(active);
                    if(old>=0) { filling=true; grid.CurrentCell=grid.Rows[old].Cells[1]; grid.Rows[old].Selected=true; filling=false; }
                    return;
                }
            }
            active=next; LoadDetails();
        };
        trackPanel.Controls.Add(grid,0,0);
        FlowLayoutPanel trackBar=new FlowLayoutPanel { Dock=DockStyle.Fill,WrapContents=false,AutoScroll=true };
        trackBar.Controls.Add(ButtonFor("all",delegate { SelectAll(true); }));
        trackBar.Controls.Add(ButtonFor("none",delegate { SelectAll(false); }));
        trackBar.Controls.Add(ButtonFor("preview",delegate { StartPreview(); }));
        trackBar.Controls.Add(ButtonFor("load-catalog",delegate { LoadMainCatalog(); }));
        trackBar.Controls.Add(ButtonFor("add",delegate { AddFiles(); }));
        trackBar.Controls.Add(ButtonFor("container",delegate { AddContainer(); }));
        trackBar.Controls.Add(ButtonFor("scan",delegate { Scan(); }));
        trackBar.Controls.Add(ButtonFor("import",delegate { Import(); }));
        trackBar.Controls.Add(ButtonFor("saveList",delegate { SaveList(); }));
        trackBar.Controls.Add(ButtonFor("remove",delegate { RemoveRow(); }));
        trackPanel.Controls.Add(trackBar,0,1);
        TableLayoutPanel quick=Fields(2);quickPanel=quick;
        Field(quick,0,0,"edit-title",title);
        Field(quick,0,1,"audiofile",PathBox(audioFile,false,delegate { return "Audio|*.wav;*.flac;*.mp3;*.m4a|All files|*.*"; }));
        Button quickApply=ButtonFor("apply",delegate { ApplyDetail(); }); quickApply.Dock=DockStyle.Left;
        quick.Controls.Add(quickApply,1,1);
        trackPanel.Controls.Add(quick,0,2); romTrialTracks=Group("tracks",trackPanel,340);

        TableLayoutPanel detail=Fields(6);
        Field(detail,0,0,"localid",id); Field(detail,0,1,"number",number);
        Choices(status,new[]{"unconfirmed","inferred","confirmed"},0);
        Field(detail,1,1,"status",status); Field(detail,2,0,"scene",scene);
        TableLayoutPanel ev=new TableLayoutPanel { ColumnCount=2,RowCount=1 };
        ev.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); ev.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,62));
        ev.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        evidence.Dock=DockStyle.Fill; ev.Controls.Add(evidence,0,0);
        Button apply=ButtonFor("apply",delegate { ApplyDetail(); }); apply.AutoSize=false; apply.Dock=DockStyle.Fill; apply.Margin=new Padding(0,1,0,1);
        ev.Controls.Add(apply,1,0);
        Field(detail,2,1,"evidence",ev);
        
        Field(detail,3,1,"gameid",gameId);
        Choices(sceneStatus,new[]{"unconfirmed","inferred","observed"},0);
        Field(detail,4,0,"scenestatus",sceneStatus); Field(detail,4,1,"category",category);
        Choices(titleStatus,new[]{"unconfirmed","inferred","title-user"},0);
        Field(detail,5,0,"title-status",titleStatus); Field(detail,5,1,"title-evidence",titleEvidence);

        TableLayoutPanel convert=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=6,RowCount=6 };
        for(int i=0;i<3;i++) { convert.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,13)); convert.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,20.333F)); }
        for(int i=0;i<6;i++) convert.RowStyles.Add(new RowStyle(SizeType.Percent,100F/6));
        Raw(rate,new object[]{new Choice("native"),"32000","44100","48000","96000"},0);
        Raw(channels,new object[]{new Choice("native"),new Choice("stereo"),new Choice("mono")},0);
        Raw(depth,new object[]{"16","24"},0); Raw(flac,Enumerable.Range(0,13).Select(x=>(object)x.ToString(Inv)).ToArray(),5);
        Choices(mp3,new[]{"vbr","cbr"},0); Raw(kbps,new object[]{"128","192","256","320"},1);
        Choices(scope,new[]{"common","pertrack"},0); Choices(nonLoop,new[]{"once","error"},1);
        Field(convert,0,0,"format",format); Field(convert,0,1,"rate",rate); Field(convert,0,2,"channels",channels);
        Field(convert,1,0,"depth",depth); Field(convert,1,1,"flac",flac); Field(convert,1,2,"mp3",mp3);
        Field(convert,2,0,"kbps",kbps); Field(convert,2,1,"passes",passes); Field(convert,2,2,"minutes",minutes);
        Field(convert,3,0,"fade",fade); Field(convert,3,1,"workers",workers); Field(convert,3,2,"nonloop",nonLoop);
        Field(convert,4,0,"scope",scope);
        Labelled(embedded,"embedded"); embedded.Dock=DockStyle.Fill; convert.Controls.Add(embedded,2,4); convert.SetColumnSpan(embedded,2);
        Labelled(allow,"allow"); allow.Dock=DockStyle.Fill; convert.Controls.Add(allow,4,4); convert.SetColumnSpan(allow,2);
        advancedButton=ButtonFor("advanced",delegate { ToggleAdvanced(); }); convert.Controls.Add(advancedButton,0,5); convert.SetColumnSpan(advancedButton,2);
        Field(convert,5,1,"startframe",commonStart); Field(convert,5,2,"endframe",commonEnd);
        romTrialConversion=Group("conversion",convert,184);
        fileConvertPanel=convert;directConvertPanel=Fields(3);
        var nativeNote=LabelFor("romtrial-format-note");directConvertPanel.Controls.Add(nativeNote,0,2);directConvertPanel.SetColumnSpan(nativeNote,4);
        romTrialConversion.Controls.Add(directConvertPanel);directConvertPanel.Visible=false;

        TableLayoutPanel per=Fields(4);
        Field(per,0,0,"startframe",startFrame); Field(per,0,1,"endframe",endFrame);
        Field(per,1,0,"passes",trackPasses);
        
        Field(per,2,0,"oneshot",oneShot); Field(per,2,1,"oneshot-evidence",oneShotEvidence);
        Field(per,3,0,"runtime-review",runtimeLoopReview);
        AdvancedGroup("record-advanced",rec,225); AdvancedGroup("edit",detail,222); AdvancedGroup("pertrack",per,164);

        TableLayoutPanel foot=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=3 };
        foot.RowStyles.Add(new RowStyle(SizeType.Absolute,34)); foot.RowStyles.Add(new RowStyle(SizeType.Absolute,22)); foot.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        FlowLayoutPanel actions=new FlowLayoutPanel { Dock=DockStyle.Fill,WrapContents=false };
        Labelled(start,"start"); Labelled(stop,"stop"); start.AutoSize=true; stop.AutoSize=true; stop.Enabled=false;
        start.Click+=delegate { StartRun(); }; stop.Click+=delegate { if(cancel!=null) RequestStop(); else EndPreview(); };
        actions.Controls.Add(start); actions.Controls.Add(stop); state.AutoSize=true; state.Margin=new Padding(10,7,8,0); actions.Controls.Add(state);
        root.SetColumnSpan(actions,1); foot.Controls.Add(actions,0,0); progress.Dock=DockStyle.Fill; foot.Controls.Add(progress,0,1);
        log.Multiline=true; log.ReadOnly=true; log.ScrollBars=ScrollBars.Vertical; log.Dock=DockStyle.Fill;
        GroupBox logGroup=new GroupBox { Dock=DockStyle.Fill,Padding=new Padding(6,16,6,4) }; Labelled(logGroup,"log");
        logGroup.Controls.Add(log); foot.Controls.Add(logGroup,0,2); root.Controls.Add(foot,0,2);
        uiLang.SelectedIndexChanged+=delegate { if(changing) return; if(active!=null) TryCommit(); Language.Current=uiLang.SelectedIndex; Localize(); RefreshGrid(); };
        titleLang.SelectedIndexChanged+=delegate { if(changing) return; if(active!=null) TryCommit(); RefreshGrid(); LoadDetails(); };
        title.TextChanged+=delegate {
            if(!loading && !filling && !changing) { titleStatus.SelectedIndex=String.IsNullOrWhiteSpace(title.Text)?0:2; titleEvidence.Text=String.IsNullOrWhiteSpace(title.Text)?"":"User-edited title"; }
        };
        script.SelectedIndexChanged+=delegate { if(changing) return; if(active!=null) TryCommit(); RefreshGrid(); };
        edition.SelectedIndexChanged+=delegate {
            if(changing) return;
            if((tracks.Count>0 && !showingDirect) || running) {
                changing=true; edition.SelectedIndex=lastEdition; changing=false;
                WriteLog(Language.Get("edition-clear")); return;
            }
            lastEdition=edition.SelectedIndex;
            if(showingDirect) { tracks.Clear();LoadDirectRows();tracks.AddRange(directRows);active=null;RefreshGrid(); }
            if(Edition!="WPAJ") bank.SelectedIndex=0;
            UpdateMode();
        };
        mode.SelectedIndexChanged+=delegate { UpdateMode(); };
        bank.SelectedIndexChanged+=delegate {
            if(bank.SelectedIndex==3 && seconds.Value<730) seconds.Value=740;
            UpdateMode();
        };
        scope.SelectedIndexChanged+=delegate { UpdateScope(); };
        format.SelectedIndexChanged+=delegate { UpdateScope(); };
        state.Text=Language.Get("idle");
    }
    void AddColumn(string key,DataGridViewColumn c,int weight) {
        c.Name=key; c.HeaderText=Language.Get(key); c.FillWeight=weight; c.ReadOnly=key!="use";
        columns[key]=c; grid.Columns.Add(c);
    }
    void SyncComposerMode() {
        composerApplying=true;
        try { composerMode.SelectedIndex=composer.Text==BgmCredits.Japanese?0:composer.Text==BgmCredits.English?1:composer.Text==BgmCredits.StaffKana?2:String.IsNullOrEmpty(composer.Text)?4:3; }
        finally { composerApplying=false; }
    }
    void SetComposer(string value) {
        composerApplying=true;
        try { composer.Text=value??""; } finally { composerApplying=false; }
        SyncComposerMode();
    }
    void ApplyComposerDefault() {
        if(composerAuto) SetComposer(BgmCredits.Default(Edition,Language.Current==0));
        composerTip.SetToolTip(composer,Language.Get("composer-team-note")); composerTip.SetToolTip(composerMode,Language.Get("composer-team-note"));
    }
    void Localize() {
        changing=true;
        Text=Language.Get("app")+" v1.0";
        foreach(var p in labels) p.Key.Text=Language.Get(p.Value);
        foreach(var p in labels) if(p.Value=="native-review") p.Key.Text=Language.NativeReviewNames[Language.Current];
        foreach(var p in choices) {
            int selected=p.Key.SelectedIndex; p.Key.BeginUpdate(); p.Key.Items.Clear();
            foreach(string k in p.Value) p.Key.Items.Add(new Choice(k));
            p.Key.SelectedIndex=selected; p.Key.EndUpdate();
        }
        foreach(ComboBox box in new[]{rate,channels}) {
            int selected=box.SelectedIndex;
            for(int i=0;i<box.Items.Count;i++) {
                Choice choice=box.Items[i] as Choice;
                if(choice!=null) box.Items[i]=new Choice(choice.Key);
            }
            box.SelectedIndex=selected; box.Refresh();
        }
        foreach(var p in columns) p.Value.HeaderText=Language.Get(p.Key);
        state.Text=Language.Get(running?"running":"idle"); ApplyComposerDefault(); changing=false;
    }
    string TitleOf(TrackRow t) {
        if(t==null || t.Titles==null) return "";
        string value; if(t.Titles.TryGetValue(TitleKey,out value)) return value??"";
        if(t.Titles.TryGetValue("ja",out value)) return value??"";
        return t.Titles.Values.FirstOrDefault()??"";
    }
    void RefreshGrid() {
        filling=true; grid.Rows.Clear();
        foreach(TrackRow t in tracks) {
            int i=grid.Rows.Add(t.Use,t.Id,t.Number,TitleOf(t),"","");
            grid.Rows[i].Tag=t;
        }
        if(active!=null && tracks.Contains(active)) {
            int i=tracks.IndexOf(active); grid.CurrentCell=grid.Rows[i].Cells[1]; grid.Rows[i].Selected=true;
        } else if(tracks.Count>0) { active=tracks[0]; grid.CurrentCell=grid.Rows[0].Cells[1]; grid.Rows[0].Selected=true; }
        filling=false; LoadDetails();
    }
    void LoadDetails() {
        loading=true;
        titleEditIndex=Math.Max(0,titleLang.SelectedIndex); titleEditKey=TitleKey;
        id.Text=active==null?"":active.Id; title.Text=TitleOf(active); loadedTitle=title.Text; scene.Text=active==null?"":active.Scene;
        audioFile.Text=active==null?"":active.Input; gameId.Text=active==null?"":active.GameSongId;
        category.Text=active==null?"":active.Category;
        sceneStatus.SelectedIndex=active==null?0:Math.Max(0,Array.IndexOf(new[]{"unconfirmed","inferred","observed"},active.SceneStatus));
        evidence.Text=active==null?"":active.Evidence; number.Value=active==null?1:Math.Max(1,Math.Min(99999,active.Number));
        status.SelectedIndex=active==null?0:Array.IndexOf(new[]{"unconfirmed","inferred","confirmed"},active.Status);
        startFrame.Text=active==null||!active.Start.HasValue?"":active.Start.Value.ToString(Inv);
        endFrame.Text=active==null||!active.End.HasValue?"":active.End.Value.ToString(Inv);
        trackPasses.Value=active==null?1:Math.Max(1,Math.Min(10000,active.Passes)); loading=false;
        oneShot.Checked=active!=null && active.OneShotVerified;
        oneShotEvidence.Text=active==null?"":active.OneShotEvidence??"";
        runtimeLoopReview.Text=active==null?"":active.RuntimeLoopReviewFile??"";
        titleStatus.SelectedIndex=active==null?0:Math.Max(0,Array.IndexOf(new[]{"unconfirmed","inferred","user"},active.TitleStatus));
        titleEvidence.Text=active==null?"":active.TitleEvidence??"";
    }
    static long? Marker(string s) {
        if(String.IsNullOrWhiteSpace(s)) return null;
        long n; if(!Int64.TryParse(s,NumberStyles.Integer,Inv,out n)||n<0) throw new InvalidDataException("Invalid frame marker.");
        return n;
    }
    void Commit() {
        if(active==null || loading) return;
        if(showingDirect) { active.Number=(int)number.Value;if(title.Text.Length>512)throw new InvalidDataException("Title too long.");active.Titles[titleEditKey]=title.Text;return; }
        long? a=Marker(startFrame.Text), b=Marker(endFrame.Text);
        if(a.HasValue!=b.HasValue || (a.HasValue && b.Value<=a.Value)) throw new InvalidDataException("Invalid loop markers.");
        if(a.HasValue && String.IsNullOrWhiteSpace(evidence.Text)) throw new InvalidDataException("Loop markers require evidence.");
        if(status.SelectedIndex==2 && String.IsNullOrWhiteSpace(evidence.Text)) throw new InvalidDataException(Language.Get("evidence"));
        if(titleStatus.SelectedIndex==2 && String.IsNullOrWhiteSpace(titleEvidence.Text))
            throw new InvalidDataException("A user-selected title requires separate title evidence.");
        if(oneShot.Checked && (status.SelectedIndex!=2 || String.IsNullOrWhiteSpace(oneShotEvidence.Text)))
            throw new InvalidDataException("Verified one-shot requires confirmed status and separate positive evidence.");
        if(String.IsNullOrWhiteSpace(id.Text)) throw new InvalidDataException(Language.Get("id"));
        active.Id=id.Text.Trim(); active.Number=(int)number.Value; active.Scene=scene.Text.Trim(); active.Evidence=evidence.Text.Trim();
        bool attach=String.IsNullOrWhiteSpace(active.Input) && !String.IsNullOrWhiteSpace(audioFile.Text);
        if(!String.Equals(active.Input,audioFile.Text.Trim(),StringComparison.OrdinalIgnoreCase)) { active.Member=null; active.Kind=null; active.NativeOneShotReviewFile=null; active.DmaReviewDirectory=null; active.DmaAllowLocal=false; active.DmaUsePhaseAnchor=false; runtimeLoopReview.Clear(); }
        active.Input=audioFile.Text.Trim(); active.GameSongId=gameId.Text.Trim(); active.Category=category.Text.Trim();
        active.SceneStatus=new[]{"unconfirmed","inferred","observed"}[Math.Max(0,sceneStatus.SelectedIndex)];
        if(attach && File.Exists(active.Input)) active.Use=true;
        active.Status=new[]{"unconfirmed","inferred","confirmed"}[Math.Max(0,status.SelectedIndex)];
        active.OneShotVerified=oneShot.Checked; active.OneShotEvidence=oneShotEvidence.Text.Trim();
        if(!active.OneShotVerified) active.NativeOneShotReviewFile=null;
        active.RuntimeLoopReviewFile=runtimeLoopReview.Text.Trim();
        active.TitleStatus=new[]{"unconfirmed","inferred","user"}[Math.Max(0,titleStatus.SelectedIndex)];
        active.TitleEvidence=titleEvidence.Text.Trim();
        if(active.Titles==null) active.Titles=new Dictionary<string,string>();
        string titleKey=titleEditKey;
        if(active.Titles.ContainsKey(titleKey) || title.Text!=loadedTitle) active.Titles[titleKey]=title.Text.Trim();
        active.Start=a; active.End=b; active.Passes=(int)trackPasses.Value;
    }
    bool TryCommit() { try { Commit(); return true; } catch(Exception ex) { WriteLog(ex.Message); return false; } }
    void ApplyDetail() { if(TryCommit()) RefreshGrid(); }
    void AddPath(string path) {
        string full=Path.GetFullPath(path);
        if(AssetPolicy.Excluded(full) || AssetPolicy.Deferred(full)) { WriteLog("Environmental audio, silence, ME and jingles are excluded from BGM."); return; }
        if(tracks.Any(t=>String.Equals(t.Input,full,StringComparison.OrdinalIgnoreCase))) return;
        int n=tracks.Count+1; tracks.Add(new TrackRow { Id="local-"+n.ToString("D3"),Input=full,Number=n,Scene="" });
    }
    void ImportDmaBatch(DmaLoopInfo[] proofs) {
        if(Edition!="WPAJ") throw new InvalidDataException("DMA review requires the Storm edition.");
        int added=0;
        foreach(var proof in proofs) {
            if(tracks.Any(t=>String.Equals(t.Input,proof.Wave,StringComparison.OrdinalIgnoreCase))) continue;
            AddPath(proof.Wave);
            var row=tracks.First(t=>String.Equals(t.Input,proof.Wave,StringComparison.OrdinalIgnoreCase));
            row.Status="inferred"; row.Category="bgm"; row.GameSongId=proof.SequenceKey;
            row.Start=proof.UsePhaseAnchor?proof.GlobalPhase.AnchorCapturedFrame:proof.StartFrame;
            row.End=proof.UsePhaseAnchor?proof.GlobalPhase.NextAnchorCapturedFrame:proof.EndFrame; row.Use=false; row.SceneStatus="unconfirmed";
            row.DmaReviewDirectory=Path.GetDirectoryName(Path.GetDirectoryName(proof.Wave));
            row.DmaAllowLocal=proof.BoundaryKind=="native-return-local-exact" || proof.UsePhaseAnchor;
            row.DmaUsePhaseAnchor=proof.UsePhaseAnchor; row.Evidence=proof.Scope;
            var title=AdventureReview.NativeBoundaryReview.AdoptedTitle(proof.SequenceKey);
            if(title!=null) { row.TitleStatus="user"; row.Titles["ja"]=title.Kana;
                row.Titles["ja-Kanji"]=title.Kanji; row.TitleEvidence=title.Evidence; }
            ++added;
        }
        scope.SelectedIndex=1; mode.SelectedIndex=0; RefreshGrid(); LoadDetails();
        WriteLog("DMA batch imported: "+added+". Phase-filtered: "+(proofs.Length>0?proofs[0].PhaseSkippedCount:0)+". Review the batch summary for failed or skipped selectors.");
    }
    void ImportNativeReview(string path,string key,string proof) {
        if(Edition!="WPAJ") throw new InvalidDataException("Native review requires the Storm edition.");
        AddPath(path);
        TrackRow importedRow=tracks.FirstOrDefault(t=>String.Equals(t.Input,Path.GetFullPath(path),StringComparison.OrdinalIgnoreCase));
        if(importedRow!=null) {
            var serializer=new System.Web.Script.Serialization.JavaScriptSerializer();
            string text=File.ReadAllText(proof);
            var header=serializer.Deserialize<Dictionary<string,object>>(text);
            if(header!=null && header.ContainsKey("Schema") && ((string)header["Schema"]=="adventure-dma-steady-v1" || (string)header["Schema"]=="adventure-dma-review-v2")) {
                bool local=header.ContainsKey("BoundaryKind") && (string)header["BoundaryKind"]=="native-return-local-exact";
                var dma=DmaReview.Check(Path.GetDirectoryName(proof),CancellationToken.None,local);
                if(!String.Equals(dma.Wave,Path.GetFullPath(path),StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("DMA source mismatch.");
                importedRow.Status="inferred"; importedRow.Category="bgm"; importedRow.GameSongId=dma.SequenceKey;
                importedRow.Start=dma.StartFrame; importedRow.End=dma.EndFrame; importedRow.RuntimeLoopReviewFile=null;
                importedRow.DmaReviewDirectory=Path.GetDirectoryName(proof); importedRow.DmaAllowLocal=local; importedRow.Use=false;
                importedRow.OneShotVerified=false; importedRow.NativeOneShotReviewFile=null;
                importedRow.SceneStatus="unconfirmed"; importedRow.Evidence=dma.Scope;
            } else if(header!=null && header.ContainsKey("Schema") && (string)header["Schema"]=="adventure-native-oneshot-v1") {
                var one=AdventureReview.NativeBoundaryReview.OneShot.Check(path,proof,"WPAJ");
                importedRow.Status="inferred"; importedRow.Category="bgm"; importedRow.GameSongId=one.SequenceKey;
                importedRow.Start=null; importedRow.End=null; importedRow.RuntimeLoopReviewFile=null;
                importedRow.OneShotVerified=false; importedRow.OneShotEvidence=null;
                importedRow.NativeOneShotReviewFile=null; importedRow.Use=false; importedRow.SceneStatus="unconfirmed";
                importedRow.Evidence="Forced native selector "+key+"; terminal tracks and silent tail checked. Full isolation and scene unconfirmed." ;
            } else {
            var review=serializer.Deserialize<AdventureReview.NativeLoopProof>(text);
            AdventureReview.NativeBoundaryReview.Check(path,proof,"WPAJ",review.StartFrame,review.EndFrame);
            bool exact=AdventureReview.NativeBoundaryReview.IsVerifiedCanonicalLoop(review);
            importedRow.Status=exact?"confirmed":"inferred"; importedRow.Category="bgm"; importedRow.GameSongId=key;
            importedRow.Start=review.StartFrame; importedRow.End=review.EndFrame;
            importedRow.OneShotVerified=false; importedRow.NativeOneShotReviewFile=null;
            importedRow.RuntimeLoopReviewFile=proof; importedRow.Use=exact;
            importedRow.SceneStatus="unconfirmed";
            importedRow.Evidence="Native forced selector "+key+"; "+review.BoundaryKind+
                "; game cycles per export loop="+review.SequenceCyclesPerExportLoop+
                "; audio intro and scene unconfirmed. "+review.Scope;
            }
            var title=AdventureReview.NativeBoundaryReview.AdoptedTitle(key);
            if(title!=null) {
                importedRow.TitleStatus="user";
                importedRow.Titles["ja"]=title.Kana; importedRow.Titles["ja-Kanji"]=title.Kanji;
                importedRow.TitleEvidence=title.Evidence;
            }
        }
        scope.SelectedIndex=1;
        mode.SelectedIndex=0; RefreshGrid(); LoadDetails();
    }
    public Batch DiagnosticDmaBatch(string reviewDirectory,string outputDirectory) {
        var proof=DmaReview.Check(reviewDirectory,CancellationToken.None,true);
        edition.SelectedIndex=Array.IndexOf(EditionGuard.Editions,"WPAJ");
        using(var form=new AdventureNativeReview.DmaForm(ImportNativeReview)) {
            if(form.IsDisposed) throw new InvalidDataException("DMA form failed to initialize.");
        }
        ImportNativeReview(proof.Wave,proof.SequenceKey,Path.Combine(reviewDirectory,"dma-review.json"));
        active.Use=true; allow.Checked=true; output.Text=outputDirectory; mode.SelectedIndex=0;
        return BuildBatch();
    }
    public Batch DiagnosticDmaPhase(string reviewDirectory,string outputDirectory) {
        edition.SelectedIndex=Array.IndexOf(EditionGuard.Editions,"WPAJ");
        bool imported=false;
        using(var form=new AdventureNativeReview.DmaForm(null,delegate(DmaLoopInfo[] proofs) {
            ImportDmaBatch(proofs); imported=true;
        })) {
            form.DiagnosticImportPhase(reviewDirectory);
            var timer=System.Diagnostics.Stopwatch.StartNew();
            while(form.DiagnosticRunning && timer.Elapsed.TotalSeconds<180) {
                Application.DoEvents(); System.Threading.Thread.Sleep(25);
            }
            if(!imported) throw new InvalidDataException("Phase import failed: "+form.DiagnosticStatus);
        }
        foreach(var row in tracks) row.Use=true;
        allow.Checked=true; output.Text=outputDirectory; mode.SelectedIndex=0;
        return BuildBatch();
    }
    public Batch DiagnosticDmaBatchList(string reviewDirectory,string outputDirectory) {
        var proofs=AdventureNativeReview.DmaBatch.Read(reviewDirectory,true);
        edition.SelectedIndex=Array.IndexOf(EditionGuard.Editions,"WPAJ");
        ImportDmaBatch(proofs);
        foreach(var row in tracks) row.Use=true;
        allow.Checked=true; output.Text=outputDirectory; mode.SelectedIndex=0; workers.Value=2;
        return BuildBatch();
    }
    public Batch DiagnosticNativeBatch(string proofPath,string outputDirectory) {
        string text=File.ReadAllText(proofPath);
        var header=json.Deserialize<Dictionary<string,object>>(text);
        if(header==null || !header.ContainsKey("Passed") || !(bool)header["Passed"]) throw new InvalidDataException("Passed native review required.");
        string positive=(string)header["PositiveDirectory"], key=(string)header["SequenceKey"];
        edition.SelectedIndex=Array.IndexOf(EditionGuard.Editions,"WPAJ");
        ImportNativeReview(Path.Combine(positive,"owned.wav"),key,proofPath);
        output.Text=outputDirectory; mode.SelectedIndex=0; format.SelectedIndex=0;
        return BuildBatch();
    }
    public bool DiagnosticNativeReview(string path) {
        using(var form=new AdventureNativeReview.NativeCaptureForm(ImportNativeReview)) {
              AddPath(path);
              TrackRow importedRow=tracks.FirstOrDefault(x=>String.Equals(x.Input,Path.GetFullPath(path),StringComparison.OrdinalIgnoreCase));
              if(importedRow!=null) { importedRow.Status="unconfirmed"; importedRow.Evidence="Synthetic diagnostic."; }
            TrackRow t=tracks.FirstOrDefault(x=>String.Equals(x.Input,Path.GetFullPath(path),StringComparison.OrdinalIgnoreCase));
            return form.DiagnosticSelectorCount==30 && t!=null && t.Status=="unconfirmed" &&
                !t.OneShotVerified && !t.Start.HasValue && !t.End.HasValue;
        }
    }
    void AddFiles() {
        if(!TryCommit()) return;
        using(OpenFileDialog d=new OpenFileDialog { Multiselect=true,Filter="Audio|*.wav;*.flac;*.mp3;*.m4a|All files|*.*" })
            if(d.ShowDialog(this)==DialogResult.OK) { foreach(string p in d.FileNames) AddPath(p); RefreshGrid(); }
    }
    void AddContainer() {
        if(running || !TryCommit()) return;
        using(OpenFileDialog d=new OpenFileDialog { Filter="U8 / AT7|*.app;*.u8;*.at7;*.at7p;*.bin;*.dat;*.raw;*.szs;*.lz;*.lz77;*.dsp|All files|*.*" }) {
            if(d.ShowDialog(this)!=DialogResult.OK) return;
            string path=Path.GetFullPath(d.FileName);
            try { EditionGuard.Check(Edition,path,provenanceTmd.Text,provenanceApp.Text); }
            catch(Exception ex) { WriteLog(ex.Message); return; }
            BeginOperation(); CancellationToken token=cancel.Token;
            start.Enabled=false; stop.Enabled=true; state.Text=Language.Get("running");
            Task.Factory.StartNew(delegate {
                try {
                    ContainerItem[] items=ContainerReader.Scan(path,token);
                    BeginInvoke(new Action(delegate {
                        foreach(ContainerItem item in items) {
                            if(AssetPolicy.Deferred(item.Member) || AssetPolicy.DeferredCategory(item.Kind)) continue;
                            if(tracks.Any(t=>String.Equals(t.Input,path,StringComparison.OrdinalIgnoreCase) && t.Member==item.Member)) continue;
                            tracks.Add(new TrackRow { Id=Path.GetFileName(path)+"/"+item.Member, Input=path, Member=item.Member,
                                Kind=item.Kind, Category=item.Kind=="ME candidate"?"me":item.Kind=="Jingle candidate"?"jingle":"unknown", Number=tracks.Count+1, Use=false, Status="unconfirmed",
                                Evidence="Container member: "+item.Member+"; "+item.Kind+"; song identity unverified." });
                        }
                        RefreshGrid(); WriteLog(path+" · "+items.Length); Finish("done");
                    }));
                } catch(OperationCanceledException) { BeginInvoke(new Action(delegate { Finish("cancelled"); })); }
                  catch(Exception ex) { string message=ex.Message; BeginInvoke(new Action(delegate { WriteLog(message); Finish("failed"); })); }
            });
        }
    }
    void LoadMainCatalog() {
        if(running || !TryCommit()) return;
        try {
            var doc=json.Deserialize<EditionTitles>(File.ReadAllText(Path.Combine(baseDir,"resources","editions",Edition,"titles.json")));
            foreach(var name in doc.entries) {
                string key="sequence-"+name.sequence_key;
                if(tracks.Any(t=>t.Id==key)) continue;
                var row=new TrackRow { Id=key,Number=tracks.Count+1,Use=false,Category="bgm",Status="unconfirmed",SceneStatus="unconfirmed",TitleStatus="user",TitleEvidence="Track table" };
                row.Titles["ja"]=name.kana;row.Titles["ja-Kanji"]=name.kanji;tracks.Add(row);
            }
            if(tracks.Count>0) { active=tracks[0]; RefreshGrid(); }
        } catch(Exception ex) { WriteLog(ex.Message); }
    }
    void PickScene() {
        if(!TryCommit()) return;
        try {
            string catalog=Path.Combine(EditionRoot,"scene-catalog.json");
            using(ScenePicker picker=new ScenePicker(catalog)) {
                if(picker.ShowDialog(this)!=DialogResult.OK || picker.Selected==null) return;
                AddScene(picker.Selected);
            }
        } catch(Exception ex) { WriteLog(ex.Message); }
    }
    void AddScene(SceneEntry s) {
        TrackRow row=tracks.FirstOrDefault(t=>t.Id==s.catalog_id);
        if(row==null) {
            row=new TrackRow { Id=s.catalog_id,Number=tracks.Count+1,Use=false,
                GameSongId=s.game_song_id==null?"":Convert.ToString(s.game_song_id,Inv),Category=s.category,
                Status="unconfirmed",SceneStatus="unconfirmed" };
            // Only names explicitly selected by the user are filled into tags automatically.
            if((s.title_status=="user_listening_confirmed" || s.title_status=="user_name_confirmed" ||
                s.title_status=="user_requested_first_dungeon_name") && !String.IsNullOrWhiteSpace(s.title_candidate))
                row.Titles["ja"]=s.title_candidate;
            var doc=json.Deserialize<EditionTitles>(File.ReadAllText(Path.Combine(baseDir,"resources","editions",Edition,"titles.json")));
            var titleRow=doc.entries.FirstOrDefault(x=>"sequence-"+x.sequence_key==s.catalog_id);
            if(titleRow!=null) {
                row.Titles["ja"]=titleRow.kana; row.Titles["ja-Kanji"]=titleRow.kanji;
                row.TitleStatus=(titleRow.title_status??"").StartsWith("user_",StringComparison.Ordinal)?"user":"inferred";
                row.TitleEvidence=titleRow.evidence;
                row.Evidence=titleRow.title_status+" | "+titleRow.evidence;
            }
            if(s.usage!=null) {
                row.Scene=String.Join(" / ",s.usage.Select(u=>u.scene).ToArray());
                row.Evidence=(row.Evidence??"")+" | "+String.Join(" | ",s.usage.Select(u=>u.scene_status+" / "+u.music_status+": "+u.evidence).ToArray());
                if(!String.IsNullOrWhiteSpace(s.title_evidence)) row.Evidence+=" | "+s.title_evidence;
                if(!String.IsNullOrWhiteSpace(s.static_index_evidence)) row.Evidence+=" | "+s.static_index_evidence;
                if(s.usage.Length>0 && s.usage.All(u=>u.scene_status=="observed")) row.SceneStatus="observed";
                else if(s.usage.Any(u=>u.scene_status=="observed" || u.scene_status=="inferred")) row.SceneStatus="inferred";
                if(s.usage.Any(u=>u.music_status=="confirmed" && !String.IsNullOrWhiteSpace(u.evidence))) row.Status="confirmed";
                else if(s.usage.Any(u=>u.music_status=="inferred")) row.Status="inferred";
            }
            if(s.OneShotVerified && row.Status=="confirmed" && !String.IsNullOrWhiteSpace(s.OneShotEvidence)) {
                row.OneShotVerified=true; row.OneShotEvidence=s.OneShotEvidence;
            }
            tracks.Add(row);
        }
        active=row; RefreshGrid(); WriteLog(Language.Get("attachnote"));
    }
    void Scan() {
        if(!TryCommit()) return;
        try {
            if(!Directory.Exists(input.Text)) throw new DirectoryNotFoundException(input.Text);
            foreach(string p in Directory.EnumerateFiles(input.Text).Where(p=>new[]{".wav",".flac",".mp3",".m4a"}.Contains(Path.GetExtension(p).ToLowerInvariant())).OrderBy(p=>p,StringComparer.OrdinalIgnoreCase)) AddPath(p);
            RefreshGrid();
        } catch(Exception ex) { WriteLog(ex.Message); }
    }
    void Import() {
        if(!TryCommit()) return;
        using(OpenFileDialog d=new OpenFileDialog { Filter="JSON|*.json" }) if(d.ShowDialog(this)==DialogResult.OK) {
            try {
                if(showingDirect) { ImportDirect(d.FileName);return; }
                CatalogDoc doc=json.Deserialize<CatalogDoc>(File.ReadAllText(d.FileName));
                if(doc==null || doc.Tracks==null || doc.Edition!=Edition)
                    throw new InvalidDataException("Catalog edition is missing or differs from the selected edition.");
                string dir=Path.GetDirectoryName(d.FileName);
                foreach(TrackRow t in doc.Tracks) {
                    if(String.IsNullOrWhiteSpace(t.Id)) throw new InvalidDataException("Missing catalog ID.");
                    if(AssetPolicy.Excluded(t.Id) || AssetPolicy.Excluded(t.Input) || AssetPolicy.Excluded(t.Member) || AssetPolicy.ExcludedCategory(t.Category) ||
                       AssetPolicy.Deferred(t.Id) || AssetPolicy.Deferred(t.Input) || AssetPolicy.Deferred(t.Member) || AssetPolicy.DeferredCategory(t.Category)) continue;
                    if(tracks.Any(x=>x.Id==t.Id) || doc.Tracks.Count(x=>x.Id==t.Id)>1) throw new InvalidDataException("Duplicate catalog ID: "+t.Id);
                    if(!String.IsNullOrWhiteSpace(t.Input)) t.Input=Path.GetFullPath(Path.Combine(dir,t.Input));
                    if(!String.IsNullOrWhiteSpace(t.RuntimeLoopReviewFile))
                        t.RuntimeLoopReviewFile=Path.GetFullPath(Path.Combine(dir,t.RuntimeLoopReviewFile));
                    if(!String.IsNullOrWhiteSpace(t.NativeOneShotReviewFile))
                        t.NativeOneShotReviewFile=Path.GetFullPath(Path.Combine(dir,t.NativeOneShotReviewFile));
                    if(!String.IsNullOrWhiteSpace(t.DmaReviewDirectory))
                        t.DmaReviewDirectory=Path.GetFullPath(Path.Combine(dir,t.DmaReviewDirectory));
                    if(String.IsNullOrWhiteSpace(t.Input) || !File.Exists(t.Input)) t.Use=false;
                    if(t.Status!="confirmed" && t.Status!="inferred" && t.Status!="unconfirmed") t.Status="unconfirmed";
                    if(t.Status=="confirmed" && String.IsNullOrWhiteSpace(t.Evidence)) t.Status="unconfirmed";
                    if(t.OneShotVerified && (t.Status!="confirmed" || String.IsNullOrWhiteSpace(t.OneShotEvidence)))
                        throw new InvalidDataException("Invalid one-shot evidence for "+t.Id);
                    if(t.Titles==null) t.Titles=new Dictionary<string,string>(); if(t.Passes<1) t.Passes=1;
                }
                tracks.AddRange(doc.Tracks.Where(t=>!AssetPolicy.Excluded(t.Id) && !AssetPolicy.Excluded(t.Input) && !AssetPolicy.Excluded(t.Member) && !AssetPolicy.ExcludedCategory(t.Category) &&
                    !AssetPolicy.Deferred(t.Id) && !AssetPolicy.Deferred(t.Input) && !AssetPolicy.Deferred(t.Member) && !AssetPolicy.DeferredCategory(t.Category))); RefreshGrid();
            } catch(Exception ex) { WriteLog(ex.Message); }
        }
    }
    void SaveList() {
        if(!TryCommit()) return;
        using(SaveFileDialog d=new SaveFileDialog { Filter="JSON|*.json",DefaultExt="json",OverwritePrompt=false }) {
            if(d.ShowDialog(this)!=DialogResult.OK) return;
            try {
                string content=showingDirect?json.Serialize(DirectEdits(false)):json.Serialize(new CatalogDoc { Edition=Edition,Tracks=tracks.ToArray() });
                using(FileStream f=new FileStream(d.FileName,FileMode.CreateNew,FileAccess.Write))
                using(StreamWriter w=new StreamWriter(f,new System.Text.UTF8Encoding(false))) w.Write(content);
                WriteLog(d.FileName);
            } catch(Exception ex) { WriteLog(ex.Message); }
        }
    }
    void RemoveRow() {
        if(active==null) return;
        tracks.Remove(active); active=null; RefreshGrid();
    }
    void SelectAll(bool use) { if(!TryCommit()) return; foreach(TrackRow t in tracks) t.Use=use; RefreshGrid(); }
    void UpdateMode() {
        ApplyComposerDefault();
        bool trial=mode.SelectedIndex==1, record=false;
        SwitchDirect(trial);ArrangeDirectLayout(trial);
        if(romTrialTracks!=null)romTrialTracks.Enabled=true;
        if(romTrialConversion!=null)romTrialConversion.Enabled=true;
        foreach(var item in labels.ToArray()) if(item.Key is Button) {
            if(new[]{"load-catalog","add","container","scan","remove"}.Contains(item.Value)){item.Key.Visible=!trial;item.Key.Enabled=!trial;}
        }
        id.ReadOnly=trial;audioFile.ReadOnly=trial;
        rate.Enabled=!trial;channels.Enabled=!trial;depth.Enabled=!trial;mp3.Enabled=!trial;kbps.Enabled=!trial;
        minutes.Enabled=!trial;fade.Enabled=!trial;scope.Enabled=!trial;nonLoop.Enabled=!trial;
        passes.Maximum=trial?3:10000;if(trial&&passes.Value>3)passes.Value=3;
        if(trial&&flac.SelectedIndex>8)flac.SelectedIndex=8;
        UpdateScope();
        input.Enabled=!record && !trial; wad.Enabled=record || trial; if(input.Parent!=null) input.Parent.Enabled=!record && !trial; if(wad.Parent!=null) wad.Parent.Enabled=record || trial; seconds.Enabled=record; bank.Enabled=record && Edition=="WPAJ";
        captureStart.Enabled=record; captureEnd.Enabled=record;
        sceneSource.Parent.Enabled=record && bank.SelectedIndex>=2;
        candidateCrop.Enabled=record && bank.SelectedIndex>=2;
        videoProbe.Enabled=record && bank.SelectedIndex>=2;
    }
    void UpdateScope() {
        bool trial=mode.SelectedIndex==1,per=scope.SelectedIndex==1; commonStart.Enabled=!per&&!trial; commonEnd.Enabled=!per&&!trial;
        startFrame.Enabled=per&&!trial; endFrame.Enabled=per&&!trial; trackPasses.Enabled=per&&!trial;
        bool coverOk=!trial||format.Text!="WAV";cover.Enabled=coverOk;if(cover.Parent!=null)cover.Parent.Enabled=coverOk;
        flac.Enabled=format.Text=="FLAC";if(!trial){mp3.Enabled=format.Text=="MP3";kbps.Enabled=format.Text=="MP3";}
    }
    static int ParseItem(ComboBox b,int fallback) { int n; return Int32.TryParse(b.Text,NumberStyles.Integer,Inv,out n)?n:fallback; }
    TrackRow MenuPreset() {
        SongProfile p=SongCatalog.Load(Path.Combine(baseDir,"resources","sequence-presets.json")).Songs
            .First(x=>x.SongId=="sys_menu");
        TrackRow row=new TrackRow { Id="sys_menu",Number=1,Input="@mix",Scene="チーム名入力（候補）",
            SceneStatus="inferred",Status="inferred",Category="menu",
            Evidence=p.Evidence+(String.IsNullOrWhiteSpace(p.TitleEvidence)?"":" | "+p.TitleEvidence) };
        if(p.TitleStatus=="user_listening_confirmed" && !String.IsNullOrWhiteSpace(p.TitleJa)) row.Titles["ja"]=p.TitleJa;
        return row;
    }
    TrackRow MapPreset() {
        SongProfile p=SongCatalog.Load(Path.Combine(baseDir,"resources","sequence-presets.json")).Songs
            .First(x=>x.SongId=="sys_map");
        TrackRow row=new TrackRow { Id="sys_map",Number=1,Input="@mix",Scene="ポケモンビーチ導入・会話",
            SceneStatus="inferred",Status="inferred",Category="event",
            Evidence=p.Evidence+(String.IsNullOrWhiteSpace(p.TitleEvidence)?"":" | "+p.TitleEvidence) };
        if(p.TitleStatus=="user_listening_confirmed" && !String.IsNullOrWhiteSpace(p.TitleJa)) row.Titles["ja"]=p.TitleJa;
        return row;
    }
    public Batch BuildBatch() {
        if(!TryCommit()) throw new InvalidDataException("Invalid selected track.");
        if(String.IsNullOrWhiteSpace(output.Text)) throw new InvalidDataException(Language.Get("missing"));
        bool recording=false;
        if(recording && !File.Exists(wad.Text)) throw new FileNotFoundException(Language.Get("wad"));
        if(recording) {
            EditionGuard.Check(Edition,wad.Text);
            if(bank.SelectedIndex>=2) EditionGuard.Check(Edition,sceneSource.Text,provenanceTmd.Text,provenanceApp.Text);
        }
        if(recording && bank.SelectedIndex==3 && seconds.Value<730)
            throw new InvalidDataException("The beach scene input plan requires at least 730 recording seconds.");
        if(recording && bank.SelectedIndex>=2 && (String.IsNullOrWhiteSpace(sceneSource.Text) || !File.Exists(sceneSource.Text)))
            throw new InvalidDataException(Language.Get("scenesource"));
        long? cropStart=recording?Marker(captureStart.Text):null, cropEnd=recording?Marker(captureEnd.Text):null;
        if(cropStart.HasValue!=cropEnd.HasValue || (cropStart.HasValue && cropEnd.Value<=cropStart.Value))
            throw new InvalidDataException("Both valid recording crop frames are required.");
        bool autoCrop=recording && bank.SelectedIndex>=2 && candidateCrop.Checked;
        if(autoCrop && cropStart.HasValue) throw new InvalidDataException(Language.Get("candidateconflict"));
        long? cs=Marker(commonStart.Text), ce=Marker(commonEnd.Text);
        if(cs.HasValue!=ce.HasValue || (cs.HasValue && ce.Value<=cs.Value)) throw new InvalidDataException("Invalid common loop markers.");
        string fmt=format.Text.ToLowerInvariant();
        if(fmt=="wav" && !String.IsNullOrWhiteSpace(cover.Text)) throw new InvalidDataException("WAV cover art is unsupported.");
        List<TrackRow> selected=tracks.Where(t=>t.Use).ToList();
        if(recording && selected.Count==0) selected.Add(bank.SelectedIndex==3
            ? MapPreset()
            : bank.SelectedIndex==2
            ? MenuPreset()
            : new TrackRow { Id="local-recording",Number=1,Input="@mix",Scene="" });
        if(selected.Count==0) throw new InvalidDataException(Language.Get("missing"));
        if(!recording && selected.Any(t=>String.IsNullOrWhiteSpace(t.Input) || !File.Exists(t.Input))) throw new InvalidDataException(Language.Get("attachnote"));
        if(recording && selected.Count!=1) throw new InvalidDataException("Recording requires one selected track.");
        if(recording && bank.SelectedIndex>=2) {
            string expected=bank.SelectedIndex==3?"sys_map":"sys_menu";
            if(!String.Equals(selected[0].Id,expected,StringComparison.OrdinalIgnoreCase) &&
               !String.Equals(selected[0].Id,"sequence-"+expected,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(Language.Get("candidateidconflict"));
        }
        if(!allow.Checked && (recording || selected.Any(t=>t.Status!="confirmed"))) throw new InvalidDataException(Language.Get("allow"));
        if(!allow.Checked && selected.Any(t=>!String.IsNullOrWhiteSpace(TitleOf(t)) && t.TitleStatus!="user"))
            throw new InvalidDataException("Unconfirmed title candidates require explicit permission.");
        string tool=Path.Combine(baseDir,"tools");
        Batch b=new Batch { Edition=Edition,ProvenanceTmd=String.IsNullOrWhiteSpace(provenanceTmd.Text)?null:Path.GetFullPath(provenanceTmd.Text),
            ProvenanceApp=String.IsNullOrWhiteSpace(provenanceApp.Text)?null:Path.GetFullPath(provenanceApp.Text),
            Ffmpeg=Path.Combine(tool,"ffmpeg.exe"),MetadataWriter=Path.Combine(tool,"metadata-tag","metadata-tag.exe"),Output=Path.GetFullPath(output.Text),
            Format=fmt,Parallelism=(int)workers.Value,Loops=(double)passes.Value,TargetMinutes=(double)minutes.Value,
            FadeSeconds=(double)fade.Value,NonLoop=nonLoop.SelectedIndex==0?"once":"error",AllowUnconfirmed=allow.Checked,
            Cover=String.IsNullOrWhiteSpace(cover.Text)?null:cover.Text, AudioRate=ParseItem(rate,0),
            AudioChannels=channels.SelectedIndex==1?2:(channels.SelectedIndex==2?1:0),BitDepth=ParseItem(depth,16),
            FlacLevel=ParseItem(flac,5),Mp3Vbr=mp3.SelectedIndex==0,Mp3Kbps=ParseItem(kbps,192),UseEmbeddedLoops=embedded.Checked };
        List<Track> outputTracks=new List<Track>(); int i=0;
        foreach(TrackRow t in selected) {
            i++; long? a=scope.SelectedIndex==1?t.Start:cs, z=scope.SelectedIndex==1?t.End:ce;
            if(t.OneShotVerified && (recording || t.Status!="confirmed" || String.IsNullOrWhiteSpace(t.OneShotEvidence) || a.HasValue))
                throw new InvalidDataException("Verified one-shot requires a confirmed local input, separate evidence and no loop markers.");
            if(!String.IsNullOrWhiteSpace(t.RuntimeLoopReviewFile) &&
                (recording || Edition!="WPAJ" || (t.Status!="confirmed" && !allow.Checked) || !a.HasValue || t.OneShotVerified ||
                 !String.Equals(t.Category,"bgm",StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Runtime review requires a confirmed WPAJ BGM and explicit loop frames.");
            if(!String.IsNullOrWhiteSpace(t.NativeOneShotReviewFile) &&
                (recording || Edition!="WPAJ" || !t.OneShotVerified || a.HasValue))
                throw new InvalidDataException("Native one-shot review requires a confirmed WPAJ BGM without loop markers.");
            if(a.HasValue && String.IsNullOrWhiteSpace(t.Evidence)) throw new InvalidDataException("Loop markers require evidence for each track.");
            string ev="catalog="+t.Id+"; game_id="+(t.GameSongId??"")+"; category="+(t.Category??"")+"; scene_status="+(t.SceneStatus??"")+"; scene="+(t.Scene??"")+"; "+(t.Evidence??"");
            if(recording && bank.SelectedIndex>=2) ev+="; sequence_candidate="+(bank.SelectedIndex==3?"sys_map":"sys_menu");
            outputTracks.Add(new Track { Id="track-"+i.ToString("D3"),Category=t.Category,Input=recording?"@mix":t.Input,Member=recording?null:t.Member,Status=recording?"unconfirmed":t.Status,Evidence=recording?"Unconfirmed game mix; "+ev:ev,
                Title=TitleOf(t),Album=album.Text,Artist=artist.Text,Composer=composer.Text,Genre=genre.Text,Number=t.Number,
                OneShotVerified=t.OneShotVerified,OneShotEvidence=t.OneShotEvidence,
                NativeOneShotReviewFile=String.IsNullOrWhiteSpace(t.NativeOneShotReviewFile)?null:Path.GetFullPath(t.NativeOneShotReviewFile),
                DmaReviewDirectory=String.IsNullOrWhiteSpace(t.DmaReviewDirectory)?null:Path.GetFullPath(t.DmaReviewDirectory),
                DmaAllowLocal=t.DmaAllowLocal,DmaUsePhaseAnchor=t.DmaUsePhaseAnchor,
                TitleStatus=t.TitleStatus,TitleEvidence=t.TitleEvidence,
                RuntimeLoopReviewFile=String.IsNullOrWhiteSpace(t.RuntimeLoopReviewFile)?null:Path.GetFullPath(t.RuntimeLoopReviewFile),
                CropStartFrame=cropStart,CropEndFrame=cropEnd,
                LoopStartFrame=a,LoopEndFrame=z,Loops=scope.SelectedIndex==1?(double?)t.Passes:null }); 
        }
        b.Tracks=outputTracks.ToArray();
        if(recording) {
            string legacy=Path.Combine(baseDir,"runtime","AdventureDSP.exe");
            b.Record=new RecordOptions { Exe=legacy,Wad=Path.GetFullPath(wad.Text),
                Directory=Path.Combine(b.Output,"recordings","capture-"+Guid.NewGuid().ToString("N")),Seconds=(int)seconds.Value,
                Plan=Path.Combine(baseDir,"resources",bank.SelectedIndex==3?"scene-intro-plan.json":"menu-hold-plan.json"),
                Select=bank.SelectedIndex==1?Path.Combine(baseDir,"resources","bank-b-select.txt"):null,
                Catalog=bank.SelectedIndex>=2?Path.Combine(baseDir,"resources","sequence-presets.json"):null,
                SongId=bank.SelectedIndex==3?"sys_map":bank.SelectedIndex==2?"sys_menu":null,
                SceneSource=bank.SelectedIndex>=2?Path.GetFullPath(sceneSource.Text):null,
                Trace=bank.SelectedIndex>0,AxPcm=bank.SelectedIndex>=2,CandidateCrop=autoCrop,
                VideoProbe=bank.SelectedIndex>=2 && videoProbe.Checked };
        }
        return b;
    }
    void WriteLog(string message) {
        if(IsDisposed) return;
        if(InvokeRequired) { BeginInvoke(new Action<string>(WriteLog),message); return; }
        log.AppendText(DateTime.Now.ToString("HH:mm:ss",Inv)+"  "+message+Environment.NewLine);
    }
    void EndPreview() {
        if(previewTimer!=null) { previewTimer.Stop(); previewTimer.Dispose(); previewTimer=null; }
        if(player!=null) { player.Stop(); player.Dispose(); player=null; }
        if(previewStream!=null) { previewStream.Dispose(); previewStream=null; }
        if(!running) { stop.Enabled=false; state.Text=Language.Get("idle"); }
    }
    void StartPreview() {
        if(running || active==null || !TryCommit()) return;
        if(String.IsNullOrWhiteSpace(active.Input) || !File.Exists(active.Input)) { WriteLog(Language.Get("attachnote")); return; }
        EndPreview();
        Track track=new Track { Input=active.Input,Member=active.Member };
        string ffmpeg=Path.Combine(baseDir,"tools","ffmpeg.exe");
        BeginOperation(); CancellationToken token=cancel.Token;
        start.Enabled=false; stop.Enabled=true; state.Text=Language.Get("running");
        Task.Factory.StartNew(delegate {
            try {
                byte[] bytes=Preview.Build(track,ffmpeg,Path.GetTempPath(),token);
                token.ThrowIfCancellationRequested();
                BeginInvoke(new Action(delegate {
                    Finish("done");
                    try {
                        previewStream=new MemoryStream(bytes); player=new SoundPlayer(previewStream); player.Load(); player.Play();
                        state.Text=Language.Get("playing"); stop.Enabled=true;
                        previewTimer=new System.Windows.Forms.Timer { Interval=12500 };
                        previewTimer.Tick+=delegate { EndPreview(); }; previewTimer.Start();
                    } catch(Exception ex) { WriteLog(ex.Message); EndPreview(); }
                }));
            } catch(OperationCanceledException) { BeginInvoke(new Action(delegate { Finish("cancelled"); })); }
              catch(Exception ex) { string m=ex.Message; BeginInvoke(new Action(delegate { WriteLog(m); Finish("failed"); })); }
        });
    }
    void FindPcmLoop() {
        if(running || active==null || !TryCommit()) return;
        if(active.OneShotVerified) { WriteLog("Clear verified one-shot status before searching for a loop."); return; }
        if(!String.IsNullOrWhiteSpace(active.Member) || !String.Equals(Path.GetExtension(active.Input),".wav",StringComparison.OrdinalIgnoreCase)) {
            WriteLog("PCM loop search requires a local PCM16 WAV track."); return;
        }
        long? startAt=scope.SelectedIndex==1?active.Start:Marker(commonStart.Text);
        long? endAt=scope.SelectedIndex==1?active.End:Marker(commonEnd.Text);
        if(!startAt.HasValue) { WriteLog("Enter the proposed loop start frame before searching."); return; }
        string path=active.Input; TrackRow row=active; long begin=startAt.Value;
        BeginOperation(); CancellationToken token=cancel.Token;
        start.Enabled=false; stop.Enabled=true; state.Text=Language.Get("running");
        Task.Factory.StartNew(delegate {
            try {
                LoopSearch found;
                using(PcmReader pcm=new PcmReader(path)) {
                    long low=endAt.HasValue?Math.Max(128,endAt.Value-begin-2L*pcm.Rate):Math.Max(128,pcm.Rate/2);
                    long high=endAt.HasValue?Math.Min(20000000,endAt.Value-begin+2L*pcm.Rate):Math.Min(20000000,180L*pcm.Rate);
                    found=pcm.FindLoop(begin,low,high,token);
                }
                BeginInvoke(new Action(delegate {
                    Finish("done");
                    if(!found.Found) { WriteLog("No exact PCM repetition found; candidates="+found.Candidates+", limited="+found.Limited); return; }
                    scope.SelectedIndex=1; row.Start=found.Proof.Start; row.End=found.Proof.End;
                    row.Evidence=(row.Evidence??"")+" | PCM exact repetition only; BGM identity and game loop unverified.";
                    active=row; RefreshGrid(); LoadDetails();
                    WriteLog("Exact PCM repetition: ["+row.Start+","+row.End+"); game loop unverified.");
                }));
            } catch(OperationCanceledException) { BeginInvoke(new Action(delegate { Finish("cancelled"); })); }
              catch(Exception ex) { string m=ex.Message; BeginInvoke(new Action(delegate { WriteLog(m); Finish("failed"); })); }
        });
    }
    void InspectDse() {
        if(running || active==null || !TryCommit()) return;
        if(String.IsNullOrWhiteSpace(active.Member) || String.IsNullOrWhiteSpace(active.Kind) ||
            !active.Kind.StartsWith("DSE",StringComparison.OrdinalIgnoreCase)) { WriteLog(Language.Get("inspect")); return; }
        string path=active.Input, member=active.Member;
        BeginOperation(); CancellationToken token=cancel.Token;
        start.Enabled=false; stop.Enabled=true; state.Text=Language.Get("running");
        Task.Factory.StartNew(delegate {
            try {
                DseHeaderInfo h=ContainerReader.Headers(path,token).FirstOrDefault(x=>x.Member==member);
                if(h==null) throw new FileNotFoundException(member);
                string text=h.Member+"\r\n"+h.Magic+" / "+h.ByteOrder+" / "+h.Version+"\r\n"+
                    h.DeclaredBytes+" / "+h.MemberBytes+" bytes\r\n"+h.HeaderName+"\r\n"+
                    "DS layout ticks: "+h.DsLayoutTicks+"; tracks: "+h.DsLayoutTracks+"\r\n"+
                    (h.TimingHypothesis==null?"":"DS timing hypothesis: tracks "+h.TimingHypothesis.TrackChunks+
                    ", incomplete "+h.TimingHypothesis.IncompleteTracks+", loop markers "+h.TimingHypothesis.CandidateLoopMarkers+
                    ", tick range "+h.TimingHypothesis.CandidateLoopTickMin+"–"+h.TimingHypothesis.CandidateLoopTickMax+"\r\n")+
                    (h.TimingLittleEndian==null?"":"DS timing hypotheses, end seconds (LE / BE): "+
                    (h.TimingLittleEndian.HypotheticalEndSeconds.HasValue?h.TimingLittleEndian.HypotheticalEndSeconds.Value.ToString("F3"):"—")+" / "+
                    (h.TimingBigEndian.HypotheticalEndSeconds.HasValue?h.TimingBigEndian.HypotheticalEndSeconds.Value.ToString("F3"):"—")+"\r\n")+
                    h.Note+"\r\n\r\n"+
                    String.Join("\r\n",h.Chunks.Select(c=>c.Id+"  "+c.Bytes).ToArray());
                BeginInvoke(new Action(delegate {
                    Finish("done");
                    using(Form dialog=new Form { Text=Language.Get("inspect"),Size=new Size(650,480),StartPosition=FormStartPosition.CenterParent }) {
                        TextBox box=new TextBox { Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,Dock=DockStyle.Fill,Text=text };
                        Button close=new Button { Text=Language.Get("close"),Dock=DockStyle.Bottom,Height=32,DialogResult=DialogResult.OK };
                        dialog.Controls.Add(box); dialog.Controls.Add(close); dialog.AcceptButton=close; dialog.ShowDialog(this);
                    }
                }));
            } catch(OperationCanceledException) { BeginInvoke(new Action(delegate { Finish("cancelled"); })); }
              catch(Exception ex) { string m=ex.Message; BeginInvoke(new Action(delegate { WriteLog(m); Finish("failed"); })); }
        });
    }
    void StartRun() {
        if(running) return;
        EndPreview();
        if(mode.SelectedIndex==1) { StartRomTrial(); return; }
        Batch b; try { b=BuildBatch(); SaveSettings(); } catch(Exception ex) { WriteLog(ex.Message); MessageBox.Show(this,ex.Message,Text); return; }
        BeginOperation(); CancellationToken token=cancel.Token;
        start.Enabled=false; stop.Enabled=true; progress.Value=0; state.Text=Language.Get("running");
        int done=0, total=b.Tracks.Length;
        Task.Factory.StartNew(delegate {
            try {
                Result[] results=GuiWorker.Run(b,token,delegate(Result r) {
                    int count=Interlocked.Increment(ref done);
                    BeginInvoke(new Action(delegate { progress.Value=Math.Min(100,count*100/total); WriteLog(r.Id+" "+r.State+" "+r.Detail); }));
                });
                BeginInvoke(new Action(delegate { Finish(results.Any(r=>r.State=="error")?"failed":(token.IsCancellationRequested?"cancelled":"done")); }));
            } catch(OperationCanceledException) { BeginInvoke(new Action(delegate { Finish("cancelled"); })); }
              catch(Exception ex) { string m=ex.Message; BeginInvoke(new Action(delegate { WriteLog(m); Finish("failed"); })); }
        });
    }

    // Explicit local experimental path; unsupported normal controls are disabled, not silently applied.
    static string RomArg(string value) {
        if(value==null) value="";
        var b=new System.Text.StringBuilder();b.Append('"'); int slashes=0;
        foreach(char c in value) {if(c=='\\') {slashes++;continue;} if(c=='"') {b.Append('\\',slashes*2+1);b.Append(c);slashes=0;continue;} b.Append('\\',slashes);slashes=0;b.Append(c);}
        b.Append('\\',slashes*2);b.Append('"');return b.ToString();
    }
    void StartRomTrial() {
        string root=Path.Combine(baseDir,"rom-trial"),tool=Path.Combine(root,"direct_export.py"),pythonExe=Path.Combine(root,"python-runtime","python.exe"),localWad,job,manifest;DirectEdit[] selected;
        try {
            
            if(!File.Exists(tool) || !File.Exists(pythonExe)) throw new FileNotFoundException(Language.Get("romtrial-missing"));
            localWad=Path.GetFullPath(wad.Text); EditionGuard.Check(Edition,localWad);
            if(!Directory.Exists(output.Text)) throw new DirectoryNotFoundException(Language.Get("output"));
            if(!TryCommit())throw new InvalidDataException("Invalid title.");
            selected=DirectEdits(true);if(selected.Length==0)throw new InvalidDataException("No tracks selected.");
            
            if(format.Text!="WAV"&&!String.IsNullOrWhiteSpace(cover.Text)&&!File.Exists(cover.Text))throw new FileNotFoundException(Language.Get("cover"));
            SaveSettings();
            job=Path.Combine(output.Text,"Adventure_ROM_"+DateTime.Now.ToString("yyyyMMdd_HHmmss",Inv));
            if(Directory.Exists(job)) throw new IOException(Language.Get("output"));
            manifest=Path.Combine(Path.GetTempPath(),"PA-title-"+Guid.NewGuid().ToString("N")+".json");
            File.WriteAllText(manifest,json.Serialize(selected),new System.Text.UTF8Encoding(false));
        } catch(Exception ex) {WriteLog(ex.Message);MessageBox.Show(this,ex.Message,Text);return;}
        string args="-B "+RomArg(tool)+" --rom "+RomArg(localWad)+" --edition "+RomArg(Edition)+" --out "+RomArg(job)+" --manifest "+RomArg(manifest)+" --format "+format.Text.ToLowerInvariant()+" --workers "+((int)workers.Value).ToString(Inv)+" --flac-level "+Math.Min(8,ParseItem(flac,5)).ToString(Inv)+" --genre "+RomArg(genre.Text)+" --artist "+RomArg(artist.Text)+" --album "+RomArg(album.Text)+" --composer "+RomArg(composer.Text);
        if(format.Text!="WAV"&&!String.IsNullOrWhiteSpace(cover.Text))args+=" --cover "+RomArg(cover.Text);
        if(passes.Value>1)args+=" --mode native --cycles "+((int)passes.Value).ToString(Inv);
        BeginOperation();CancellationToken token=cancel.Token;start.Enabled=false;stop.Enabled=true;progress.Value=0;state.Text=Language.Get("running");
        Task.Factory.StartNew(delegate {
            try {
                var psi=new ProcessStartInfo(pythonExe,args){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=root,RedirectStandardOutput=true,RedirectStandardError=true};
                using(var p=new Process {StartInfo=psi}) {
                    int done=0;
                    p.OutputDataReceived+=delegate(object sender,DataReceivedEventArgs e) {if(e.Data==null)return;if(System.Text.RegularExpressions.Regex.IsMatch(e.Data,@"^\d+: (verified|failed closed)")){int n=Interlocked.Increment(ref done);BeginInvoke(new Action(delegate{progress.Value=Math.Min(100,n*100/selected.Length);WriteLog(e.Data);}));}};
                    p.ErrorDataReceived+=delegate(object sender,DataReceivedEventArgs e) {if(e.Data==null)return;if(e.Data.StartsWith("Error: ",StringComparison.Ordinal))BeginInvoke(new Action(delegate{WriteLog(e.Data);}));};
                    if(!p.Start())throw new IOException(Language.Get("romtrial-missing"));p.BeginOutputReadLine();p.BeginErrorReadLine();
                    bool stopped=false;
                    while(!p.WaitForExit(150)) if(token.IsCancellationRequested && !stopped && Directory.Exists(job)){string signal=Path.Combine(job,"stop.request");using(var file=new FileStream(signal,FileMode.OpenOrCreate,FileAccess.Write,FileShare.ReadWrite)){} stopped=true;}
                    p.WaitForExit();string result=token.IsCancellationRequested?"cancelled":p.ExitCode==0?"done":"failed";BeginInvoke(new Action(delegate {WriteLog(Language.Get("romtrial-output")+" "+Path.GetFileName(job));LoadDirectOutputs(job);Finish(result);}));
                }
            } catch(Exception ex){string message=ex.Message;BeginInvoke(new Action(delegate{WriteLog(message);Finish("failed");}));}
            finally {try{File.Delete(manifest);}catch(Exception){}}
        });
    }

    void BeginOperation() {
        if(running) throw new InvalidOperationException("An operation is already running.");
        running=true; cancel=new CancellationTokenSource(); scroll.Enabled=false;
    }
    void RequestStop() {
        if(cancel==null) return;
        cancel.Cancel(); stop.Enabled=false; state.Text=Language.Get("stopping");
    }
    void Finish(string key) {
        running=false; scroll.Enabled=true; start.Enabled=true; stop.Enabled=false; state.Text=Language.Get(key);
        if(cancel!=null) { cancel.Dispose(); cancel=null; }
        if(closeAfterStop && !IsDisposed) BeginInvoke(new Action(Close));
    }
    void LoadSettings() {
        UiSettings s=null;
        try { if(File.Exists(settingsPath)) s=json.Deserialize<UiSettings>(File.ReadAllText(settingsPath)); } catch(Exception) {}
        if(s==null) {
            int lang=LanguageIndex(WindowsUiLanguage()); Language.Current=lang; uiLang.SelectedIndex=lang; titleLang.SelectedIndex=lang;
            output.Text=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),"Adventure Squad OST");
            genre.Text="Soundtrack"; composerAuto=true; ApplyComposerDefault(); return;
        }
        if(Array.IndexOf(EditionGuard.Editions,s.Edition)>=0) edition.SelectedIndex=Array.IndexOf(EditionGuard.Editions,s.Edition);
        script.SelectedIndex=s.Kanji?1:0; provenanceTmd.Text=s.ProvenanceTmd??""; provenanceApp.Text=s.ProvenanceApp??"";
        int u=Array.IndexOf(Language.Codes,s.Ui), t=Array.IndexOf(Language.Codes,s.Titles);
        if(u<0) u=LanguageIndex(WindowsUiLanguage()); if(t<0) t=u;
        Language.Current=u; uiLang.SelectedIndex=u; titleLang.SelectedIndex=t;
        input.Text=s.Input??""; output.Text=s.Output??""; wad.Text=s.Wad??""; album.Text=s.Album??"";
        artist.Text=s.Artist??""; composerAuto=s.Composer==null; if(composerAuto) ApplyComposerDefault(); else SetComposer(s.Composer); genre.Text=s.Genre??"Soundtrack"; cover.Text=s.Cover??"";
        int f=format.Items.IndexOf(s.Format); if(f>=0) format.SelectedIndex=f;
        rate.SelectedIndex=ClampIndex(s.Rate,rate); channels.SelectedIndex=ClampIndex(s.Channels,channels);
        depth.SelectedIndex=ClampIndex(s.Depth,depth); flac.SelectedIndex=ClampIndex(s.Flac,flac);
        mp3.SelectedIndex=ClampIndex(s.Mp3,mp3); kbps.SelectedIndex=ClampIndex(s.Kbps,kbps);
        passes.Value=Math.Max(1,Math.Min(10000,s.Passes)); minutes.Value=Math.Max(0,Math.Min(10000,s.Minutes));
        fade.Value=Math.Max(0,Math.Min(3600,s.Fade)); workers.Value=Math.Max(1,Math.Min(4,s.Workers));
        scope.SelectedIndex=ClampIndex(s.Scope,scope); nonLoop.SelectedIndex=ClampIndex(s.NonLoop,nonLoop);
        commonStart.Text=s.Start??""; commonEnd.Text=s.End??"";
        embedded.Checked=s.Embedded??true; bank.SelectedIndex=Math.Max(0,Math.Min(3,s.Filter??0));
        captureStart.Text=s.CaptureStart??""; captureEnd.Text=s.CaptureEnd??"";
        sceneSource.Text=s.SceneSource??"";
        candidateCrop.Checked=s.CandidateCrop;
        videoProbe.Checked=s.VideoProbe;
    }
    static int ClampIndex(int n,ComboBox b) { return n>=0 && n<b.Items.Count?n:0; }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool GetUserPreferredUILanguages(uint flags,out uint count,IntPtr buffer,ref uint length);
    static string WindowsUiLanguage() {
        IntPtr p=IntPtr.Zero;
        try {
            uint count, length=0;
            GetUserPreferredUILanguages(8,out count,IntPtr.Zero,ref length);
            if(length>0 && length<32768) {
                p=Marshal.AllocHGlobal(checked((int)length*2));
                if(GetUserPreferredUILanguages(8,out count,p,ref length)) return Marshal.PtrToStringUni(p);
            }
        } catch(Exception) {} finally { if(p!=IntPtr.Zero) Marshal.FreeHGlobal(p); }
        return CultureInfo.CurrentUICulture.Name;
    }
    static int LanguageIndex(string name) {
        if(name.StartsWith("ja",StringComparison.OrdinalIgnoreCase)) return 0;
        if(name.StartsWith("ko",StringComparison.OrdinalIgnoreCase)) return 2;
        if(name.StartsWith("zh",StringComparison.OrdinalIgnoreCase)) return name.IndexOf("TW",StringComparison.OrdinalIgnoreCase)>=0 || name.IndexOf("Hant",StringComparison.OrdinalIgnoreCase)>=0?4:3;
        return 1;
    }
    void SaveSettings() {
        UiSettings s=new UiSettings { Edition=Edition,ProvenanceTmd=provenanceTmd.Text,ProvenanceApp=provenanceApp.Text,Kanji=script.SelectedIndex==1,
            Ui=Language.Codes[uiLang.SelectedIndex],Titles=Language.Codes[titleLang.SelectedIndex],
            Input=input.Text,Output=output.Text,Wad=wad.Text,Format=format.Text,Album=album.Text,Artist=artist.Text,
            Composer=composerAuto?null:composer.Text,Genre=genre.Text,Cover=cover.Text,Rate=rate.SelectedIndex,Channels=channels.SelectedIndex,
            Depth=depth.SelectedIndex,Flac=flac.SelectedIndex,Mp3=mp3.SelectedIndex,Kbps=kbps.SelectedIndex,
            Passes=(int)passes.Value,Minutes=minutes.Value,Fade=fade.Value,Workers=(int)workers.Value,
            Scope=scope.SelectedIndex,NonLoop=nonLoop.SelectedIndex,Start=commonStart.Text,End=commonEnd.Text,Embedded=embedded.Checked,
            Filter=bank.SelectedIndex,CaptureStart=captureStart.Text,CaptureEnd=captureEnd.Text,SceneSource=sceneSource.Text,CandidateCrop=candidateCrop.Checked,VideoProbe=videoProbe.Checked };
        string dir=Path.GetDirectoryName(Path.GetFullPath(settingsPath)); Directory.CreateDirectory(dir);
        File.WriteAllText(settingsPath,json.Serialize(s),System.Text.Encoding.UTF8);
    }
    public void DiagnosticLoad(string path) {
        input.Text=Path.GetDirectoryName(Path.GetFullPath(path)); output.Text=Path.Combine(Path.GetDirectoryName(settingsPath),"output");
        AddPath(path);
        if(tracks.Count>0) {
            tracks[0].Id="ui-test-001"; tracks[0].Titles["ja"]="表示確認用"; tracks[0].Titles["en"]="UI layout test";
            tracks[0].Scene="UI test"; tracks[0].Evidence="Synthetic UI test; no game evidence.";
        }
        RefreshGrid(); allow.Checked=true; LoadDetails();
    }
    public bool DiagnosticFindLoop(string inputPath,long startAt,long endAt) {
        DiagnosticLoad(inputPath);
        if(active==null) return false;
        IntPtr handle=Handle; // Create a hidden message target for BeginInvoke.
        scope.SelectedIndex=0; commonStart.Text=startAt.ToString(Inv); commonEnd.Text=endAt.ToString(Inv);
        FindPcmLoop();
        Stopwatch timer=Stopwatch.StartNew();
        while(running && timer.Elapsed.TotalSeconds<30) { Application.DoEvents(); Thread.Sleep(10); }
        if(running) { if(cancel!=null) cancel.Cancel(); return false; }
        return scope.SelectedIndex==1 && active.Start==startAt && active.End==endAt;
    }
    public bool DiagnosticOneShot(string inputPath) {
        DiagnosticLoad(inputPath); if(active==null) return false;
        status.SelectedIndex=2; evidence.Text="Synthetic confirmation for UI test.";
        oneShot.Checked=true; oneShotEvidence.Text="Synthetic one-shot evidence.";
        Batch batch=BuildBatch();
        if(!batch.Tracks[0].OneShotVerified || batch.Tracks[0].OneShotEvidence!=oneShotEvidence.Text) return false;
        oneShotEvidence.Text="";
        try { BuildBatch(); return false; } catch(InvalidDataException) { }
        oneShotEvidence.Text="Synthetic one-shot evidence."; status.SelectedIndex=0;
        try { BuildBatch(); return false; } catch(InvalidDataException) { return true; }
    }
    public bool DiagnosticCatalogOneShot(string inputPath) {
        tracks.Clear(); active=null; RefreshGrid();
        SceneEntry confirmed=new SceneEntry { catalog_id="synthetic-confirmed",category="test",
            OneShotVerified=true,OneShotEvidence="Synthetic one-shot evidence.",
            usage=new[]{new SceneUsage { scene="Synthetic",scene_status="observed",music_status="confirmed",evidence="Synthetic confirmation." }} };
        AddScene(confirmed); active.Input=inputPath; active.Use=true; LoadDetails();
        Batch batch=BuildBatch();
        if(!batch.Tracks[0].OneShotVerified || batch.Tracks[0].OneShotEvidence!=confirmed.OneShotEvidence) return false;
        tracks.Clear(); active=null; RefreshGrid();
        confirmed.catalog_id="synthetic-inferred"; confirmed.usage[0].music_status="inferred";
        AddScene(confirmed); return !active.OneShotVerified;
    }
    public void DiagnosticLanguage(int n) { uiLang.SelectedIndex=n; titleLang.SelectedIndex=n; Application.DoEvents(); }
    public void DiagnosticTitleLanguage(int n) { titleLang.SelectedIndex=n; Application.DoEvents(); }
    public void DiagnosticScroll(int n) { scroll.AutoScrollPosition=new Point(0,n); Application.DoEvents(); }
    public string DiagnosticLanguages() { return Language.Codes[uiLang.SelectedIndex]+"/"+Language.Codes[titleLang.SelectedIndex]; }
    public void DiagnosticSave() { SaveSettings(); }
    public bool DiagnosticEditionCheck(string inputPath,string localWad,string localApp) {
        EditionGuard.Check("WPAJ",localWad); EditionGuard.Check("WPAJ",localApp);
        try { EditionGuard.Check("WPFJ",localWad); return false; } catch(InvalidDataException) { }
        try { EditionGuard.Check("WPHJ",localApp); return false; } catch(InvalidDataException) { }
        for(int i=0;i<3;i++) {
            tracks.Clear(); active=null; RefreshGrid(); edition.SelectedIndex=i;
            using(ScenePicker picker=new ScenePicker(Path.Combine(EditionRoot,"scene-catalog.json"))) {
                SceneEntry item=picker.FindEntry("sequence-ev_3");
                if(picker.EntryCount!=30 || item==null) return false;
                AddScene(item);
            }
            active.Input=Path.GetFullPath(inputPath); active.Use=true; RefreshGrid();
            titleLang.SelectedIndex=0; script.SelectedIndex=0;
            string kana=TitleOf(active); script.SelectedIndex=1; string kanji=TitleOf(active);
            if(String.IsNullOrWhiteSpace(kana) || String.IsNullOrWhiteSpace(kanji)) return false;
            if(Edition=="WPAJ" && (kana!="ヤドキングちょうろうたおれる" || kanji!="ヤドキング長老倒れる")) return false;
            if(Edition=="WPAJ" && (active.TitleStatus!="user" || titleStatus.SelectedIndex!=2 ||
                String.IsNullOrWhiteSpace(active.TitleEvidence))) return false;
            if(Edition!="WPAJ" && active.TitleStatus!="inferred") return false;
            title.Text="Synthetic title edit";
            if(titleStatus.SelectedIndex!=0 || !String.IsNullOrEmpty(titleEvidence.Text)) return false;
            titleStatus.SelectedIndex=2; titleEvidence.Text="Synthetic review";
            if(!TryCommit() || active.TitleStatus!="user") return false;
            int before=edition.SelectedIndex; edition.SelectedIndex=(i+1)%3;
            if(edition.SelectedIndex!=before) return false;
            allow.Checked=true; mode.SelectedIndex=0;
            if(BuildBatch().Edition!=Edition) return false;
        }
        tracks.Clear(); active=null; RefreshGrid(); return true;
    }
    public Batch DiagnosticCatalogTag(string localAudio,string newOutput) {
        titleLang.SelectedIndex=0; output.Text=newOutput; allow.Checked=true;
        using(ScenePicker picker=new ScenePicker(Path.Combine(baseDir,"resources","scene-catalog.json"))) {
            SceneEntry entry=picker.FindEntry("sequence-sys_map");
            if(entry==null) throw new InvalidDataException("Missing beach entry.");
            AddScene(entry);
        }
        active.Input=Path.GetFullPath(localAudio); active.Use=true; RefreshGrid();
        Batch b=BuildBatch();
        if(b.Tracks.Length!=1 || b.Tracks[0].Title!="ポケモンビーチ" || b.Tracks[0].Status!="inferred")
            throw new InvalidDataException("Catalog title or evidence status differs.");
        return b;
    }
    public Batch DiagnosticRecording(string localWad,string newOutput,int duration,bool sequence=false,bool crop=false,bool beach=false,string localSource=null,bool estimated=false) {
        output.Text=newOutput; wad.Text=localWad; sceneSource.Text=localSource??""; mode.SelectedIndex=1; seconds.Value=duration; allow.Checked=true;
        if(sequence) bank.SelectedIndex=beach?3:2;
        candidateCrop.Checked=estimated;
        videoProbe.Checked=beach;
        if(crop) { captureStart.Text="1792000"; captureEnd.Text="3520000"; }
        return BuildBatch();
    }
    public bool DiagnosticSequencePreset(string localWad,string newOutput,bool beach=false,string localSource=null) {
        output.Text=newOutput; wad.Text=localWad; sceneSource.Text=localSource??""; mode.SelectedIndex=1; allow.Checked=true;
        bank.SelectedIndex=beach?3:2; captureStart.Text="100"; captureEnd.Text="200";
        videoProbe.Checked=beach;
        Batch b=BuildBatch();
        if(b.Record==null || b.Record.SongId!=(beach?"sys_map":"sys_menu") || !b.Record.Trace || !b.Record.AxPcm || b.Record.Select!=null || b.Record.VideoProbe!=beach) return false;
        if(b.Tracks[0].CropStartFrame!=100 || b.Tracks[0].CropEndFrame!=200) return false;
        SongCatalog.Resolve(b.Record,b.AllowUnconfirmed);
        if(!File.Exists(b.Record.Select) || !File.Exists(b.Record.SelectionMetadata) || b.Tracks[0].Status!="unconfirmed") return false;
        if(b.Tracks[0].Title!=(beach?"ポケモンビーチ":"トップメニュー")) return false;
        TrackRow wrong=new TrackRow { Id="unrelated",Use=true };
        tracks.Add(wrong);
        try { BuildBatch(); return false; } catch(InvalidDataException) {} finally { tracks.Remove(wrong); }
        candidateCrop.Checked=true;
        try { BuildBatch(); return false; } catch(InvalidDataException) {}
        captureStart.Text=""; captureEnd.Text="";
        if(!BuildBatch().Record.CandidateCrop) return false;
        candidateCrop.Checked=false;
        SaveSettings();
        allow.Checked=false;
        try { BuildBatch(); return false; } catch(InvalidDataException) { return true; }
    }
    public void DiagnosticStartLongRender() {
        commonStart.Text="0"; commonEnd.Text="64000"; minutes.Value=30;
        start.PerformClick();
    }
    public bool DiagnosticRunning { get { return running; } }
    public string DiagnosticState { get { return state.Text; } }
    public void DiagnosticStop() { stop.PerformClick(); }
    public bool DiagnosticCheckCatalog(SceneEntry entry) {
        if(entry==null) return false;
        AddScene(entry);
        return active!=null && active.Id==entry.catalog_id && !active.Use &&
            String.IsNullOrEmpty(active.GameSongId) && active.Status=="inferred" &&
            !String.IsNullOrWhiteSpace(active.Evidence);
    }
}
}







