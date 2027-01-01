using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Web.Script.Serialization;

public partial class ReviewWindow {
    StudioPanel projects,host;
    Label workspaceName,workspaceStatus,selectionInfo;
    StudioList records;
    TextBox filter;
    StudioButton[] projectTabs,projectActions;
    StudioButton addEntry,editEntry,removeEntry;
    int registerPage;
    string libraryFolder;
    readonly string[] sections={"Overview","Assets","Requirements","Traceability","Documents","Project files"};
    public void CreateProjects(){
        projects=Put(this,new StudioPanel{Visible=false},Inset,TopBar,900,700);
        Studio.HeaderRule(projects);
        workspaceName=Caption(projects,"Project workspace",24,14,560,28,Studio.Title,Studio.Ink);
        workspaceStatus=Caption(projects,"",24,43,800,20,Studio.Small,Studio.Muted);
        projectActions=new[]{Cmd(projects,"Rename",0,0,0,RenameWorkspace),Cmd(projects,"Export matrix",0,0,0,ExportMatrix,true)};
        projectTabs=new StudioButton[sections.Length];
        for(int i=0;i<sections.Length;i++){
            int k=i;
            projectTabs[i]=Nav(projects,sections[i],()=>{registerPage=k;loading=true;filter.Text="";loading=false;RefreshProjects();},ButtonKind.Tab);
        }
        projects.Paint+=delegate(object s,PaintEventArgs e){using(var p=new Pen(Studio.Line))e.Graphics.DrawLine(p,0,projectTabs[0].Bottom-1,projects.Width,projectTabs[0].Bottom-1);};
        host=Put(projects,new StudioPanel(),24,132,800,500);
        filter=Studio.Field(host,new TextBox{AccessibleName="Filter records"},0,0,220);Native.Cue(filter,"Filter records");
        filter.TextChanged+=delegate{if(!loading)RefreshProjects();};
        selectionInfo=Caption(host,"",236,0,300,32,Studio.Small,Studio.Muted);
        removeEntry=Cmd(host,"Remove",0,0,0,RemoveRecord);
        editEntry=Cmd(host,"Edit",0,0,0,EditRecord);
        addEntry=Cmd(host,"Add record",0,0,0,AddRecord);
        records=Studio.Field(host,new StudioList{AccessibleName="Project records"},0,46,700,400);
        records.SelectedIndexChanged+=delegate{editEntry.Enabled=records.SelectedItems.Count==1;removeEntry.Enabled=registerPage==0 || editEntry.Enabled;};
        records.DoubleClick+=delegate{editEntry.PerformClick();};
        records.KeyDown+=delegate(object o,KeyEventArgs e){
            if(e.KeyCode==Keys.Enter)editEntry.PerformClick();
            if(e.KeyCode==Keys.Delete && removeEntry.Visible && registerPage!=0)removeEntry.PerformClick();
        };
        projects.Resize+=delegate{ArrangeProjects();};
    }
    void ArrangeProjects(){
        if(records==null)return;
        int left=Studio.Actions(projects.Width-24,20,projectActions);
        workspaceName.Width=workspaceStatus.Width=left-32;
        int x=16;
        foreach(var t in projectTabs){int w=t.Fit()-6;t.SetBounds(x,Studio.HeaderHeight,w,40);x+=w;}
        host.SetBounds(24,132,projects.Width-48,projects.Height-156);
        foreach(var b in new[]{addEntry,editEntry,removeEntry})b.Tag=b==addEntry && registerPage==3 || b==removeEntry && (registerPage==5 || registerPage==3)?"hidden":null;
        int edge=Studio.Actions(host.Width,0,removeEntry,editEntry,addEntry);
        selectionInfo.Width=Math.Max(10,edge-244);
        Studio.PlaceField(records,0,46,host.Width,host.Height-46);
        records.Spread();host.Invalidate();
    }
    void Columns(params string[] cols){
        foreach(string c in cols){var parts=c.Split('|');records.Column(parts[0],int.Parse(parts[1]));}
    }
    void Row(object tag,params string[] values){
        string find=filter.Text.Trim();
        if(find!="" && !values.Any(v=>v!=null && v.IndexOf(find,StringComparison.OrdinalIgnoreCase)>=0))return;
        records.Items.Add(new ListViewItem(values){Tag=tag,ToolTipText=Studio.Join(values)});
    }
    static string Quantity(int n,string label){return n+" "+label+(n==1?"":"s");}
    void RefreshProjects(){
        if(projects==null || project==null)return;
        var p=project;var reg=p.Register;
        workspaceName.Text=Studio.Tidy(p.Title);
        workspaceStatus.Text=Studio.Join(p.Rule.Label(),Quantity(p.Items.Count,"recording"),Quantity(reg.Requirements.Count(r=>r.Check=="Manual"),"manual requirement"),Quantity(p.OpenCount(),"open issue"));
        int[] counts={-1,reg.Assets.Count,reg.Requirements.Count,-1,reg.Documents.Count,-1};
        for(int i=0;i<sections.Length;i++){projectTabs[i].Selected=registerPage==i;projectTabs[i].Detail=counts[i]<0?"":counts[i].ToString();}
        records.BeginUpdate();
        try{
            records.Reset();bool file=registerPage==5,overview=registerPage==0,matrix=registerPage==3;
            removeEntry.Visible=!file && !matrix;removeEntry.Text=overview?"Set asset":"Remove";
            addEntry.Visible=!matrix;
            addEntry.Text=file?"Choose folder":overview?"Add retest":"Add record";
            editEntry.Text=file?"Open project":matrix || overview?"View evidence":"Edit";
            editEntry.Enabled=false;removeEntry.Enabled=overview;
            if(overview){
                selectionInfo.Text="Asset under test: "+(reg.TestAsset==""?"unassigned":reg.TestAsset)+". One asset per test series.";
                Columns("Attempt|100","Source recording|240","Start permissive|150","Speed tracking|150","Samples|90","Duration (ms)|110");
                for(int i=0;i<p.Runs.Count;i++){
                    var r=p.Runs[i];Row(i,Attempt(i),p.Items[i].Name,r.Sequence.Verdict,r.Tracking.Verdict,r.Samples.Count.ToString(),(r.Samples.Last().Time-r.Samples[0].Time).ToString("G8"));
                }
            }else if(registerPage==1){
                selectionInfo.Text="Physical assets referenced by requirements and documents.";
                Columns("Asset ID|130","Name|300","Type|200","Location|220");
                foreach(var a in reg.Assets)Row(a,a.Id,a.Name,a.Type,a.Location);
            }else if(registerPage==2){
                selectionInfo.Text="Parent IDs define hierarchy. Automated links use the project check.";
                Columns("ID|110","Parent|110","Requirement|330","Asset|110","Check|100","Revision|90");
                foreach(var r in reg.Requirements)Row(r,r.Id,r.Parent,r.Title,r.Asset,r.Check,r.Revision);
            }else if(matrix){
                selectionInfo.Text="Open an automated result to inspect its source row.";
                Columns("Requirement|120","Rev|60","Asset|100","Check|90","Recording|180","Result|140","Source row|100");
                foreach(var req in reg.Requirements)for(int i=0;i<p.Runs.Count;i++){
                    var r=p.Runs[i];var c=reg.Evidence(req,r);
                    Row(new Tuple<int,string>(i,c==null?"Manual":req.Check),req.Id,req.Revision,req.Asset,req.Check,p.Items[i].Name,c==null?"UNVERIFIED":c.Verdict,c==null?"":r.Samples[c.Index].Row.ToString());
                }
            }else if(registerPage==4){
                selectionInfo.Text="One record per document revision. References are text only.";
                Columns("Document|130","Title|280","Revision|90","Asset|110","Reference|260");
                foreach(var d in reg.Documents)Row(d,d.Id,d.Title,d.Revision,d.Asset,d.Reference);
            }else{
                selectionInfo.Text=libraryFolder??"Choose a local folder containing saved Workbench projects.";
                Columns("Project file|400","Last modified|220","Size (KiB)|120");
                try{
                if(libraryFolder!=null && Directory.Exists(libraryFolder))
                    foreach(var f in new DirectoryInfo(libraryFolder).GetFiles("*.ewp").Where(x=>x.Extension.Equals(".ewp",StringComparison.OrdinalIgnoreCase)).OrderByDescending(x=>x.LastWriteTime))
                        Row(f.FullName,f.Name,f.LastWriteTime.ToString("yyyy-MM-dd HH:mm"),((f.Length+1023)/1024).ToString());
                }catch(IOException){selectionInfo.Text="Cannot read this folder. Choose another folder.";}
                catch(UnauthorizedAccessException){selectionInfo.Text="Access denied. Choose another folder.";}
            }
            if(records.Items.Count==0 && filter.Text.Trim()!="")selectionInfo.Text="No records match this filter.";
            else if(records.Items.Count==0 && !file)selectionInfo.Text=matrix?"Add a requirement to populate the matrix.":"No records yet. Choose Add record to begin.";
        }finally{records.EndUpdate();}
        ArrangeProjects();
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
                if(link.Item2=="Manual"){Studio.Tell(this,"No matching automated evidence. Check the asset assignment and requirement type.","Manual requirement");return;}
                i=link.Item1;speed=link.Item2=="Speed";
            }else i=(int)entry.Tag;
            attempts.SelectedIndex=i;RefreshReview();Navigate(1);Page(0);return;
        }
        EditRegister(RegisterRow(entry),false);
    }
    // Filtering changes list positions, so resolve the record by identity.
    int RegisterRow(ListViewItem entry){
        var list=registerPage==1?(System.Collections.IList)project.Register.Assets:registerPage==2?(System.Collections.IList)project.Register.Requirements:project.Register.Documents;
        return list.IndexOf(entry.Tag);
    }
    void RemoveRecord(){
        if(registerPage==0){AssignAsset();return;}
        if(records.SelectedItems.Count!=1)return;
        var entry=records.SelectedItems[0];
        if(Studio.Ask(this,entry.Text+" will be removed from this project.","Remove record?","Remove",true))EditRegister(RegisterRow(entry),true);
    }
    public void OpenWorkspace(string path){
        if(new FileInfo(path).Length>24000000)throw new IOException("Project exceeds size limit.");
        var next=ReviewProject.Restore(File.ReadAllText(path));
        if(!Discard())return;
        libraryFolder=Path.GetDirectoryName(Path.GetFullPath(path));LoadProject(next,next.Items.Count-1);Navigate(1);
    }
    void ChangedWorkspace(){
        dirty=true;State();ShowPath();RefreshProjects();
    }
    StudioForm Sheet(string caption,int width,int height){
        return new StudioForm{Text=caption,ClientSize=new Size(width,height),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false};
    }
    void RenameWorkspace(){
        using(var d=Sheet("Rename project",460,170)){
            Caption(d,"Project name",24,18,400,22,Studio.Small,Studio.Muted);
            var name=Studio.Field(d,new TextBox{Text=project.Title,MaxLength=100},24,44,412);
            var apply=Cmd(d,"Rename",0,0,0,delegate{
                if(string.IsNullOrWhiteSpace(name.Text))return;
                project.Title=name.Text.Trim();ChangedWorkspace();d.Close();
            },true);
            var cancel=Cmd(d,"Cancel",0,0,0,d.Close);
            d.AcceptButton=apply;d.CancelButton=cancel;d.Footer(cancel,apply);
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
        if(registerPage!=1 && draft.Assets.Count==0){Studio.Tell(this,"Requirements and documents refer to an asset. Add one on the Assets tab first.","No assets");return;}
        if(row<0)row=collection.Add(Activator.CreateInstance(collection.GetType().GetGenericArguments()[0]));
        object obj=collection[row];
        var fields=obj.GetType().GetProperties();
        string noun=registerPage==1?"Asset":registerPage==2?"Requirement":"Document";
        using(var d=Sheet(noun+" record",520,152+fields.Length*44)){
            Caption(d,noun+" details",24,16,470,28,Studio.Heading,Studio.Ink);
            var edits=new List<Control>();
            int y=60;
            foreach(var f in fields){
                Caption(d,f.Name=="Id"?"ID":f.Name,24,y,110,32,Studio.Body,Studio.Muted);
                string v=(string)f.GetValue(obj,null);
                string[] choices=null;
                if(f.Name=="Asset")choices=draft.Assets.Select(a=>a.Id).ToArray();
                if(f.Name=="Parent")choices=new[]{""}.Concat(draft.Requirements.Where(r=>r!=obj).Select(r=>r.Id)).ToArray();
                if(f.Name=="Check")choices=new[]{"Manual","Start","Speed"};
                Control edit;
                if(choices!=null){
                    var drop=Put(d,new StudioDrop{AccessibleName=f.Name},140,y,356,32);
                    drop.Items.AddRange(choices);drop.SelectedIndex=Array.FindIndex(choices,s=>String.Equals(s,v,StringComparison.OrdinalIgnoreCase));
                    if(f.Name=="Parent")drop.Describe=o=>(string)o==""?"None":(string)o;
                    edit=drop;
                }else edit=Studio.Field(d,new TextBox{Text=v,AccessibleName=f.Name},140,y,356);
                edits.Add(edit);y+=44;
            }
            var cancel=Cmd(d,"Cancel",0,0,0,d.Close);
            var apply=Cmd(d,"Apply",0,0,0,delegate{
                for(int i=0;i<fields.Length;i++)fields[i].SetValue(obj,edits[i].Text.Trim(),null);
                draft.Validate();project.CheckAssets(draft);project.Register=draft;ChangedWorkspace();d.Close();
            },true);
            d.CancelButton=cancel;d.AcceptButton=apply;d.Footer(cancel,apply);
            d.ShowDialog(this);
        }
    }
    void AssignAsset(){
        using(var d=Sheet("Asset under test",460,196)){
            Caption(d,"Asset under test",24,16,410,28,Studio.Heading,Studio.Ink);
            Caption(d,"Applies to the original recording and every retest.",24,44,410,20,Studio.Small,Studio.Muted);
            var box=Put(d,new StudioDrop{AccessibleName="Asset"},24,76,412,32);
            box.Items.Add("(Unassigned)");
            foreach(var asset in project.Register.Assets)box.Items.Add(asset.Id);
            box.SelectedIndex=project.Register.Assets.FindIndex(a=>String.Equals(a.Id,project.Register.TestAsset,StringComparison.OrdinalIgnoreCase))+1;
            var cancel=Cmd(d,"Cancel",0,0,0,d.Close);
            var apply=Cmd(d,"Apply",0,0,0,delegate{
                project.Register.TestAsset=box.SelectedIndex==0?"":box.Text;ChangedWorkspace();d.Close();
            },true);
            d.CancelButton=cancel;d.AcceptButton=apply;d.Footer(cancel,apply);
            d.ShowDialog(this);
        }
    }
    void ExportMatrix(){
        if(project.Register.Requirements.Count==0){Studio.Tell(this,"Add requirements before exporting the matrix.","Nothing to export");return;}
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
