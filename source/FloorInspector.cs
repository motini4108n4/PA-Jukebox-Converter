using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace AdventureUnified {
public class FloorNameHint {
    public int slot { get; set; }
    public string label { get; set; }
    public string edition_candidate { get; set; }
    public bool placeholder { get; set; }
    public int paired_floor_count { get; set; }
    public FloorReferenceHint[] references { get; set; }
}
public class FloorReferenceHint {
    public string key { get; set; }
    public string title { get; set; }
    public int? start { get; set; }
    public int? end { get; set; }
}
public class FloorNameHints { public FloorNameHint[] entries { get; set; } }

// Names, pairing and edition groups remain hypotheses.
public sealed class FloorInspector : Form {
    readonly ComboBox lists=new ComboBox();
    readonly DataGridView grid=new DataGridView();
    readonly Dictionary<int,List<int[]>> rows=new Dictionary<int,List<int[]>>();
    readonly Dictionary<int,FloorNameHint> names=new Dictionary<int,FloorNameHint>();
    public int RecordCount { get; private set; }
    public int ListCount { get { return rows.Count; } }
    public int VisibleRows { get { return grid.Rows.Count; } }
    public string SelectedName {
        get {
            FloorNameHint hint;
            return lists.SelectedItem is int && names.TryGetValue((int)lists.SelectedItem,out hint)?hint.label:"";
        }
    }
    public int ReferenceRows {
        get { return grid.Rows.Cast<DataGridViewRow>().Count(r=>!String.IsNullOrEmpty(Convert.ToString(r.Cells[4].Value))); }
    }
    public bool SelectList(int index) {
        if(!rows.ContainsKey(index)) return false;
        lists.SelectedItem=index; return true;
    }
    public FloorInspector(string file) {
        foreach(string line in File.ReadLines(file).Skip(1)) {
            string[] c=line.Split(',');
            if(c.Length!=11) throw new InvalidDataException("Invalid floor candidate row.");
            int list=Int32.Parse(c[0],CultureInfo.InvariantCulture), ordinal=Int32.Parse(c[1],CultureInfo.InvariantCulture);
            int layout=Int32.Parse(c[3],CultureInfo.InvariantCulture), value=Int32.Parse(c[7],CultureInfo.InvariantCulture);
            if(!rows.ContainsKey(list)) rows[list]=new List<int[]>();
            rows[list].Add(new[]{ordinal,layout,value}); RecordCount++;
        }
        if(rows.Count==0) throw new InvalidDataException("Empty floor candidates.");
        string hints=Path.Combine(Path.GetDirectoryName(file),"dungeon-floor-hints.json");
        if(File.Exists(hints)) {
            var data=new JavaScriptSerializer { MaxJsonLength=4000000 }.Deserialize<FloorNameHints>(File.ReadAllText(hints));
            if(data==null || data.entries==null) throw new InvalidDataException("Invalid floor names.");
            foreach(FloorNameHint entry in data.entries) names.Add(entry.slot,entry);
            if(names.Keys.Except(rows.Keys).Any()) throw new InvalidDataException("Unknown floor list.");
        }
        Text=Language.Get("floor-candidates"); Size=new Size(930,590); StartPosition=FormStartPosition.CenterParent;
        TableLayoutPanel panel=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,Padding=new Padding(8) };
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute,64)); panel.RowStyles.Add(new RowStyle(SizeType.Absolute,36));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute,44));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent,100)); panel.RowStyles.Add(new RowStyle(SizeType.Absolute,38)); Controls.Add(panel);
        panel.Controls.Add(new Label { Dock=DockStyle.Fill,Text=Language.Get("floor-named-warning"),AutoEllipsis=true },0,0);
        FlowLayoutPanel filter=new FlowLayoutPanel { Dock=DockStyle.Fill };
        filter.Controls.Add(new Label { Text=Language.Get("floor-list"),AutoSize=true,Margin=new Padding(3,7,3,3) });
        lists.DropDownStyle=ComboBoxStyle.DropDownList; lists.Width=340; lists.FormattingEnabled=true;
        lists.Format+=delegate(object sender,ListControlConvertEventArgs e) {
            if(!(e.ListItem is int)) return;
            int index=(int)e.ListItem; FloorNameHint name;
            e.Value=names.TryGetValue(index,out name)?index+" · "+name.edition_candidate+" · "+name.label:index.ToString();
        };
        foreach(int index in rows.Keys.OrderBy(x=>x)) lists.Items.Add(index);
        filter.Controls.Add(lists); panel.Controls.Add(filter,0,1);
        Label detail=new Label { Dock=DockStyle.Fill,AutoEllipsis=true };
        panel.Controls.Add(detail,0,2);
        grid.Dock=DockStyle.Fill; grid.ReadOnly=true; grid.AllowUserToAddRows=false; grid.AllowUserToDeleteRows=false;
        grid.RowHeadersVisible=false; grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
        foreach(string key in new[]{"floor-ordinal","floor-layout","floor-music","floor-pair","floor-reference"})
            grid.Columns.Add(key,Language.Get(key));
        grid.Columns[4].FillWeight=180;
        panel.Controls.Add(grid,0,3);
        Button close=new Button { Text=Language.Get("close"),AutoSize=true,DialogResult=DialogResult.OK,Anchor=AnchorStyles.Right };
        panel.Controls.Add(close,0,4); AcceptButton=close;
        lists.SelectedIndexChanged+=delegate {
            if(lists.SelectedItem==null) return;
            grid.Rows.Clear();
            int index=(int)lists.SelectedItem; FloorNameHint name;
            names.TryGetValue(index,out name);
            detail.Text=name==null?"":name.label+" · "+name.edition_candidate+" · "+
                Language.Get("floor-pair")+" "+name.paired_floor_count;
            foreach(int[] r in rows[index]) {
                int pair=r[0]>=3 && r[0]%2==1?(r[0]-1)/2:0;
                string references=pair==0 || name==null || name.references==null?"":String.Join(" / ",
                    name.references.Where(x=>!x.start.HasValue || (pair>=x.start.Value && pair<=x.end.Value))
                        .Select(x=>x.key+" · "+x.title).ToArray());
                grid.Rows.Add(r[0],r[1],r[2],pair==0?"":pair.ToString(),references);
            }
        };
        lists.SelectedIndex=0;
    }
}
}
