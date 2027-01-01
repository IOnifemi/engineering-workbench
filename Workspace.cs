using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Web.Script.Serialization;

public partial class ReviewWindow {
    Panel projects;
    Label workspaceName, workspaceStatus, metrics, selectionInfo;
    ListView records;
    Button[] projectTabs;
    Button addEntry,editEntry,removeEntry;
    int registerPage;
    string libraryFolder;
    readonly string[] sections={"Overview","Assets","Requirements","Traceability","Documents","Project files"};
    public void CreateProjects(){
        projects=Put(this,new Panel{BackColor=Studio.Surface,Visible=false},0,52,ClientSize.Width,ClientSize.Height-52);
        projects.Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Right;
        workspaceName=Caption(projects,"Project workspace",24,13,560,44,17,Navy,true);
        workspaceName.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
        workspaceStatus=Caption(projects,"",26,58,800,24,10,Slate);
        int w=projects.Width;
        Button[] actions={
            Cmd(projects,"Rename",w-476,21,110,RenameWorkspace),
            Cmd(projects,"Save project",w-355,21,140,()=>{Write(false);RefreshProjects();}),
            Cmd(projects,"Export matrix",w-204,21,180,ExportMatrix,true)};
        foreach(var action in actions){action.Anchor=RightTop;Studio.Style(action,action==actions[2]);}
        metrics=Caption(projects,"",24,97,w-48,65,11,Navy,true);
        metrics.BackColor=Color.White;metrics.Padding=new Padding(14,0,0,0);
        metrics.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
        projectTabs=new Button[sections.Length];
        for(int i=0;i<sections.Length;i++){
            int k=i;
            projectTabs[i]=Cmd(projects,sections[i],24+i*154,183,152,()=>{registerPage=k;RefreshProjects();});
            projectTabs[i].Paint+=delegate(object sender,PaintEventArgs e){
                if(registerPage==k)using(var line=new Pen(Teal,3))e.Graphics.DrawLine(line,0,1,152,1);
            };
        }
        var host=Put(projects,new Panel{BackColor=Color.White},24,221,w-48,projects.Height-245);
        host.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
        selectionInfo=Caption(host,"",15,12,host.Width-483,45,10,Slate);
        selectionInfo.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top;
        addEntry=Cmd(host,"Add",host.Width-447,15,151,AddRecord,true);
        editEntry=Cmd(host,"Edit",host.Width-285,15,133,EditRecord);
        removeEntry=Cmd(host,"Remove",host.Width-141,15,126,RemoveRecord);
        foreach(var b in new[]{addEntry,editEntry,removeEntry}){b.Anchor=RightTop;Studio.Style(b,b==addEntry);}
        records=Put(host,new ListView{View=View.Details,BorderStyle=BorderStyle.None,FullRowSelect=true,GridLines=false,
            MultiSelect=false,HideSelection=false,HeaderStyle=ColumnHeaderStyle.Nonclickable,ShowItemToolTips=true,AccessibleName="Project records"},
            14,70,host.Width-28,host.Height-84);
        records.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top|AnchorStyles.Bottom;
        records.SmallImageList=new ImageList{ImageSize=new Size(1,30)};
        records.SelectedIndexChanged+=delegate{editEntry.Enabled=records.SelectedItems.Count==1;removeEntry.Enabled=registerPage==0 || editEntry.Enabled;};
        records.DoubleClick+=delegate{editEntry.PerformClick();};
        records.KeyDown+=delegate(object o,KeyEventArgs e){if(e.KeyCode==Keys.Enter)editEntry.PerformClick();};
    }
    void Columns(params string[] cols){
        foreach(string c in cols){
            var parts=c.Split('|');records.Columns.Add(parts[0],int.Parse(parts[1]));
        }
    }
    void Row(object tag,params string[] values){
        var item=new ListViewItem(values){Tag=tag,ToolTipText=String.Join("   /   ",values)};
        item.UseItemStyleForSubItems=false;
        for(int i=0;i<values.Length;i++){
            if(values[i]=="PASS" || values[i]=="FAIL" || values[i]=="INCONCLUSIVE")item.SubItems[i].ForeColor=Tone(values[i]);
            if(records.Items.Count%2==1)item.SubItems[i].BackColor=Studio.Surface;
        }
        records.Items.Add(item);
    }
    static string Quantity(int n,string label){return n+" "+label+(n==1?"":"s");}
    void RefreshProjects(){
        if(projects==null || project==null)return;
        var p=project;var reg=p.Register;
        workspaceName.Text=p.Title;
        workspaceStatus.Text=p.Rule.Label()+"     /     "+(dirty?"Unsaved changes":"Local workspace")+"     /     "+Quantity(p.Items.Count,"recording");
        var checks=p.Runs.SelectMany(r=>new[]{r.Sequence,r.Tracking}).ToList();
        metrics.Text=String.Format("{0}      /      {1} ({2} manual)      /      {3}      /      Run checks:   {4} pass   ·   {5} fail   ·   {6} inconclusive",
            Quantity(reg.Assets.Count,"asset"),Quantity(reg.Requirements.Count,"requirement"),reg.Requirements.Count(r=>r.Check=="Manual"),Quantity(p.OpenCount(),"open issue"),
            checks.Count(c=>c.Verdict=="PASS"),checks.Count(c=>c.Verdict=="FAIL"),checks.Count(c=>c.Verdict=="INCONCLUSIVE"));
        for(int i=0;i<sections.Length;i++){
            projectTabs[i].BackColor=registerPage==i?Color.White:Studio.Surface;
            projectTabs[i].ForeColor=registerPage==i?Teal:Slate;
        }
        records.BeginUpdate();
        try{
            records.Clear();bool file=registerPage==5,overview=registerPage==0,matrix=registerPage==3;
            removeEntry.Visible=!file && !matrix;removeEntry.Text=overview?"Set asset":"Remove";
            addEntry.Visible=!matrix;
            addEntry.Text=file?"Choose folder":overview?"Add retest":"+   Add record";
            editEntry.Text=file?"Open project":matrix || overview?"View evidence":"Edit";
            editEntry.Enabled=false;removeEntry.Enabled=overview;
            if(overview){
                selectionInfo.Text="Asset under test: "+(reg.TestAsset==""?"Unassigned":reg.TestAsset)+"   /   One asset per test series.";
                Columns("Attempt|115","Source recording|280","Start permissive|175","Speed tracking|175","Samples|105","Duration (ms)|130");
                for(int i=0;i<p.Runs.Count;i++){
                    var r=p.Runs[i];Row(i,i==0?"Original":"Retest "+i,p.Items[i].Name,r.Sequence.Verdict,r.Tracking.Verdict,r.Samples.Count.ToString(),(r.Samples.Last().Time-r.Samples[0].Time).ToString("G8"));
                }
            }else if(registerPage==1){
                selectionInfo.Text="Physical assets referenced by requirements and documents.";
                Columns("Asset ID|155","Name|340","Type|220","Location|240");
                foreach(var a in reg.Assets)Row(a,a.Id,a.Name,a.Type,a.Location);
            }else if(registerPage==2){
                selectionInfo.Text="Parent IDs define hierarchy. Each automated link uses the project-wide check.";
                Columns("ID|140","Parent|120","Requirement|340","Asset|110","Check|120","Revision|95");
                foreach(var r in reg.Requirements)Row(r,r.Id,r.Parent,r.Title,r.Asset,r.Check,r.Revision);
            }else if(matrix){
                selectionInfo.Text="Select an automated result to inspect its source row. Manual checks are unverified.";
                Columns("Requirement|140","Rev|70","Asset|105","Check|110","Recording|210","Result|165","Source row|115");
                foreach(var req in reg.Requirements)for(int i=0;i<p.Runs.Count;i++){
                    var r=p.Runs[i];var c=reg.Evidence(req,r);
                    Row(new Tuple<int,string>(i,c==null?"Manual":req.Check),req.Id,req.Revision,req.Asset,req.Check,p.Items[i].Name,c==null?"UNVERIFIED":c.Verdict,c==null?"":r.Samples[c.Index].Row.ToString());
                }
            }else if(registerPage==4){
                selectionInfo.Text="One record per document revision. References are text only.";
                Columns("Document|155","Title|300","Revision|95","Asset|130","Reference|300");
                foreach(var d in reg.Documents)Row(d,d.Id,d.Title,d.Revision,d.Asset,d.Reference);
            }else{
                selectionInfo.Text=libraryFolder??"Choose a local folder containing saved Workbench projects.";
                Columns("Project file|470","Last modified|240","Size (KiB)|160");
                try{
                if(libraryFolder!=null && Directory.Exists(libraryFolder))
                    foreach(var f in new DirectoryInfo(libraryFolder).GetFiles("*.ewp").Where(x=>x.Extension.Equals(".ewp",StringComparison.OrdinalIgnoreCase)).OrderByDescending(x=>x.LastWriteTime))
                        Row(f.FullName,f.Name,f.LastWriteTime.ToString("yyyy-MM-dd HH:mm"),((f.Length+1023)/1024).ToString());
                }catch(IOException){selectionInfo.Text="Cannot read this folder. Choose another folder.";}
                catch(UnauthorizedAccessException){selectionInfo.Text="Access denied. Choose another folder.";}
            }
            if(records.Items.Count==0 && !file)selectionInfo.Text=matrix?"Add a requirement to populate the matrix.":"No records yet. Choose Add record to begin.";
        }finally{records.EndUpdate();}
    }
    void AddRecord(){
        if(registerPage==5){
            using(var d=new FolderBrowserDialog{Description="Select a project folder",ShowNewFolderButton=false}){
                if(d.ShowDialog(this)==DialogResult.OK){libraryFolder=d.SelectedPath;RefreshProjects();}
            }
        }else if(registerPage==0)Import(false);
        else EditRegister(-1,false);
    }
    void EditRecord(){
        if(records.SelectedItems.Count!=1)return;
        var entry=records.SelectedItems[0];
        if(registerPage==5){OpenWorkspace((string)entry.Tag);return;}
        if(registerPage==0 || registerPage==3){
            int i;
            if(registerPage==3){
                var link=(Tuple<int,string>)entry.Tag;
                if(link.Item2=="Manual"){MessageBox.Show(this,"No matching automated evidence. Check the asset assignment and requirement type.");return;}
                i=link.Item1;speed=link.Item2=="Speed";
            }else i=(int)entry.Tag;
            attempts.SelectedIndex=i;RefreshReview();Navigate(1);Page(0);return;
        }
        EditRegister(entry.Index,false);
    }
    void RemoveRecord(){
        if(registerPage==0){AssignAsset();return;}
        if(records.SelectedItems.Count==1 && MessageBox.Show(this,"Remove the selected record?","Project workspace",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes)
            EditRegister(records.SelectedItems[0].Index,true);
    }
    public void OpenWorkspace(string path){
        if(new FileInfo(path).Length>24000000)throw new IOException("Project exceeds size limit.");
        var next=ReviewProject.Restore(File.ReadAllText(path));
        if(!Discard())return;
        libraryFolder=Path.GetDirectoryName(Path.GetFullPath(path));LoadProject(next,next.Items.Count-1);Navigate(1);
    }
    void ChangedWorkspace(){
        dirty=true;State();title.Text=project.Title;RefreshProjects();
    }
    void RenameWorkspace(){
        using(var d=new Form{Text="Rename project",ClientSize=new Size(480,152),Font=Font,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog}){
            var name=Put(d,new TextBox{Text=project.Title,MaxLength=100},22,24,436,32);
            d.AcceptButton=Cmd(d,"Apply",323,87,135,delegate{
                if(string.IsNullOrWhiteSpace(name.Text))return;
                project.Title=name.Text.Trim();ChangedWorkspace();d.Close();
            },true);
            d.CancelButton=Cmd(d,"Cancel",183,87,126,d.Close);
            d.ShowDialog(this);
        }
    }
    void EditRegister(int row,bool remove){
        var json=new JavaScriptSerializer{MaxJsonLength=24000000};
        var draft=json.Deserialize<Registers>(json.Serialize(project.Register));
        System.Collections.IList collection=registerPage==1?(System.Collections.IList)draft.Assets:registerPage==2?(System.Collections.IList)draft.Requirements:draft.Documents;
        if(remove){
            collection.RemoveAt(row);draft.Validate();project.CheckAssets(draft);project.Register=draft;ChangedWorkspace();return;
        }
        if(registerPage!=1 && draft.Assets.Count==0){MessageBox.Show(this,"Add an asset first.");return;}
        if(row<0)row=collection.Add(Activator.CreateInstance(collection.GetType().GetGenericArguments()[0]));
        object obj=collection[row];
        var fields=obj.GetType().GetProperties();
        using(var d=new Form{Text=sections[registerPage]+"  |  Workbench",ClientSize=new Size(555,148+fields.Length*48),
            Font=Font,StartPosition=FormStartPosition.CenterParent,BackColor=Studio.Surface,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false}){
            Caption(d,sections[registerPage]+"   /   Record details",22,10,490,43,14,Navy,true);
            var edits=new List<Control>();
            int y=68;
            foreach(var f in fields){
                Caption(d,f.Name,24,y,118,28,10,Slate);
                string v=(string)f.GetValue(obj,null);
                string[] choices=null;
                if(f.Name=="Asset")choices=draft.Assets.Select(a=>a.Id).ToArray();
                if(f.Name=="Parent")choices=new[]{""}.Concat(draft.Requirements.Where(r=>r!=obj).Select(r=>r.Id)).ToArray();
                if(f.Name=="Check")choices=new[]{"Manual","Start","Speed"};
                Control edit;
                if(choices!=null){
                    var drop=Put(d,new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList},145,y,382,32);
                    drop.Items.AddRange(choices);drop.SelectedIndex=Array.FindIndex(choices,s=>String.Equals(s,v,StringComparison.OrdinalIgnoreCase));
                    edit=drop;
                }else edit=Put(d,new TextBox{Text=v},145,y,382,30);
                edits.Add(edit);y+=48;
            }
            d.CancelButton=Cmd(d,"Cancel",247,y+10,130,d.Close);
            d.AcceptButton=Cmd(d,"Apply",389,y+10,138,delegate{
                for(int i=0;i<fields.Length;i++)fields[i].SetValue(obj,edits[i].Text.Trim(),null);
                draft.Validate();project.CheckAssets(draft);project.Register=draft;ChangedWorkspace();d.Close();
            },true);
            d.ShowDialog(this);
        }
    }
    void AssignAsset(){
        using(var d=new Form{Text="Recording scope",ClientSize=new Size(510,190),StartPosition=FormStartPosition.CenterParent,Font=Font,FormBorderStyle=FormBorderStyle.FixedDialog}){
            Caption(d,"Asset under test for the original and all retests",20,15,475,32,11,Navy,true);
            var box=Put(d,new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList},24,60,460,32);
            box.Items.Add("(Unassigned)");
            foreach(var asset in project.Register.Assets)box.Items.Add(asset.Id);
            box.SelectedIndex=project.Register.Assets.FindIndex(a=>String.Equals(a.Id,project.Register.TestAsset,StringComparison.OrdinalIgnoreCase))+1;
            d.CancelButton=Cmd(d,"Cancel",195,125,135,d.Close);
            d.AcceptButton=Cmd(d,"Apply",343,125,140,delegate{
                project.Register.TestAsset=box.SelectedIndex==0?"":box.Text;ChangedWorkspace();d.Close();
            },true);
            d.ShowDialog(this);
        }
    }
    void ExportMatrix(){
        if(project.Register.Requirements.Count==0){MessageBox.Show(this,"Add requirements before exporting.");return;}
        using(var d=new SaveFileDialog{Filter="Traceability matrix|*.csv",FileName="Traceability.csv"}){
            if(d.ShowDialog(this)!=DialogResult.OK)return;
            if(!d.FileName.EndsWith(".csv",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Choose a CSV file.");
            string tmp=d.FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                File.WriteAllText(tmp,project.Register.ToCsv(project),new System.Text.UTF8Encoding(true));
                if(File.Exists(d.FileName))File.Replace(tmp,d.FileName,null);else File.Move(tmp,d.FileName);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
            selectionInfo.Text="Exported "+Path.GetFileName(d.FileName);
        }
    }
}
