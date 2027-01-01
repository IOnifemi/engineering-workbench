using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Web.Script.Serialization;

public sealed partial class ReviewProject {
    public class Item {public SignalMap Mapping; public string Name,Hash,Content;}
    public string Title,Note="",Revision="DRIVE-01/1.0";
    public Criteria Rule=Criteria.Default();
    public List<PreviousCriteria> History=new List<PreviousCriteria>();
    public List<Run> Evaluate(Criteria next){
        next.Validate();
        return Runs.Select(r=>Run.Evaluate(r.Source,next,default(System.Threading.CancellationToken),r.Mapping)).ToList();
    }
    public void Revise(Criteria next,string reason="Programmatic revision"){
        if(String.IsNullOrWhiteSpace(reason))throw new InvalidDataException("A change reason is required.");
        if(next.Revision!=Rule.Revision+1 || next.Same(Rule))throw new InvalidDataException("Expected a changed rule with the next revision.");
        var updated=Evaluate(next);
        History.Add(new PreviousCriteria{Rule=Rule,Reason=reason,Author=Environment.UserName,When=DateTime.UtcNow.ToString("u"),Results=Runs.Select((r,i)=>Items[i].Name+" ["+r.Hash+"]   Start "+r.Sequence.Verdict+" / Speed "+r.Tracking.Verdict).ToArray()});
        Rule=next;Runs=updated;Revision="CONTROL-01";
    }
    public List<Item> Items=new List<Item>();
    [ScriptIgnore] public List<Run> Runs=new List<Run>();
    static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=24000000};}
    public void Add(string name,byte[] raw,SignalMap mapping=null){
        if(raw.Length>1048576 || Runs.Count>=12)throw new InvalidDataException("Limit: 12 recordings, 1 MiB each.");
        var r=Run.Evaluate(raw,Rule,default(System.Threading.CancellationToken),mapping);
        if(Runs.Any(a=>a.Hash==r.Hash))throw new InvalidDataException("This exact recording is already in the project.");
        Runs.Add(r);
        Items.Add(new Item{Mapping=mapping,Name=name,Hash=r.Hash,Content=Convert.ToBase64String(raw)});
    }
    [ScriptIgnore] public bool Legacy;
    public string Serialize(){return ProjectFile.Pack(Json().Serialize(this));}
    public static ReviewProject Restore(string json){
        bool legacy;
        var p=Json().Deserialize<ReviewProject>(ProjectFile.Unpack(json,out legacy));
        if(p==null || (p.Revision!="DRIVE-01/1.0" && p.Revision!="DRIVE-02" && p.Revision!="CONTROL-01") || p.Items==null || p.Items.Count<1 || p.Items.Count>12 ||
            String.IsNullOrWhiteSpace(p.Title) || p.Title.Length>100 || p.Note==null || p.Note.Length>2000)
            throw new InvalidDataException("Invalid project or unsupported rule revision.");
        if(p.Rule==null || p.History==null || p.Rule.Revision!=p.History.Count+1 ||
            (p.Revision=="DRIVE-01/1.0" && (!p.Rule.Same(Criteria.Default()) || p.Rule.Revision!=1)) ||
            (p.Revision=="DRIVE-02" && p.Rule.Revision<2))throw new InvalidDataException("Invalid criteria history.");
        if(p.Revision=="CONTROL-01" && p.Rule.Revision==1 && !p.Rule.Same(Criteria.Default()))throw new InvalidDataException("Invalid initial rule.");
        p.Rule.Validate();
        for(int i=0;i<p.History.Count;i++){
            var h=p.History[i];
            if(h==null || h.Rule==null || h.Rule.Revision!=i+1 || h.Results==null || h.Results.Length>p.Items.Count)
                throw new InvalidDataException("Invalid historical results.");
            h.Rule.Validate();
        }
        var clean=new ReviewProject{Legacy=legacy,Title=p.Title,Note=p.Note,Rule=p.Rule,History=p.History,Revision=p.Revision};
        foreach(var item in p.Items){
            if(item==null || String.IsNullOrWhiteSpace(item.Name) || item.Name.Length>260)throw new InvalidDataException("Invalid recording name.");
            clean.Add(item.Name,Convert.FromBase64String(item.Content),item.Mapping);
            if(clean.Runs.Last().Hash!=item.Hash)throw new InvalidDataException("Recording hash mismatch.");
        }
        if(p.Register==null)throw new InvalidDataException("Missing registers.");
        p.Register.Validate();clean.Register=p.Register;clean.RestoreTests(p);
        clean.Branding=p.Branding??new ReportProfile();clean.Branding.Validate();
        clean.RestoreIssues(p.Issues);
        return clean;
    }
    public ReportProfile Branding=new ReportProfile();
    public string ReducedReport(){
        var labels=Items.Select((item,i)=>"Recording "+(i+1)).ToArray();
        var profile=new ReportProfile{Title="Acceptance results",Classification="Reduced disclosure",Edition=""};
        return Appendix.Render("Project withheld",labels,Runs.ToArray(),"",null,"",profile,true,OpenCount());
    }
    public string Report(bool brief=false){return Appendix.Render(Title,Items.Select(x=>x.Name).ToArray(),Runs.ToArray(),Note,History,IssueReport(),Branding,brief,OpenCount(),this);}
    public static ReviewProject Example(){
        var p=new ReviewProject{Title="P-204 Pump drive FAT (synthetic)"};
        p.Register.Assets.Add(new AssetRow{Id="P-204",Name="Transfer pump",Type="Motor drive",Location="Test bay 2"});
        p.Register.TestAsset="P-204";
        p.Register.Requirements.Add(new RequirementRow{Id="SYS-01",Title="Pump acceptance review",Check="Manual",Revision="A",Asset="P-204"});
        p.Register.Requirements.Add(new RequirementRow{Id="CTL-01",Parent="SYS-01",Title="Start permissive",Check="Start",Revision="A",Asset="P-204"});
        p.Register.Requirements.Add(new RequirementRow{Id="CTL-02",Parent="SYS-01",Title="Speed tracking",Check="Speed",Revision="B",Asset="P-204"});
        p.Register.Documents.Add(new DocumentRow{Id="FAT-204",Revision="01",Title="Pump acceptance procedure",Asset="P-204",Reference="Synthetic demonstration"});
        p.AddProcedure(new Procedure{Name="Pump acceptance",Asset="P-204",Revision=1,Steps={
            new ProcedureStep{Mode="Start",Instruction="Verify start permissive",Expected="Ready precedes start"},
            new ProcedureStep{Mode="Speed",Instruction="Check speed response",Expected="Speed settles inside tolerance"},
            new ProcedureStep{Mode="Manual",Instruction="Review calibration record",Expected="Valid on test date"}}});
        foreach(string f in new[]{"Late.csv","Nominal.csv","Gap.csv"})
            p.Add(f,File.ReadAllBytes(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"examples",f)));
        return p;
    }
}

// Evidence review: two checks against one recording, a synchronised plot and its source rows.
public partial class ReviewWindow:StudioForm {
    ReviewProject project;
    bool dirty,loading;
    int index;
    bool speed=true;
    StudioListBox attempts;
    StudioDrop picker;
    Label title,info,details,context;
    StudioButton sequence,tracking,export,issueButton,criteria;
    TextBox notes;
    StudioPanel main;
    Panel grip;
    ReviewPlot chart;
    int lowerHeight,page;
    StudioButton[] tabs;
    DataGridView grid;
    T Put<T>(Control parent,T c,int x,int y,int w,int h) where T:Control{
        c.SetBounds(x,y,w,h);parent.Controls.Add(c);return c;
    }
    Label Caption(Control p,string text,int x,int y,int w,int h,Font font,Color color){
        return Put(p,new Label{Text=text,ForeColor=color,Font=font,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,UseMnemonic=false},x,y,w,h);
    }
    // Runs a user action and reports any failure without losing the current state.
    void Guard(Action action){
        try{action();}catch(Exception ex){LogFailure("review",ex);Studio.Tell(ActiveForm??this,ex.Message,"Cannot complete this action");}
    }
    StudioButton Cmd(Control p,string label,int x,int y,int w,Action action,bool primary=false){
        var b=Put(p,new StudioButton{Text=label,Kind=primary?ButtonKind.Primary:ButtonKind.Secondary},x,y,w,32);
        b.Click+=delegate{Guard(action);};
        return b;
    }
    StudioButton Nav(Control parent,string text,Action action,ButtonKind kind=ButtonKind.Nav){
        var b=Cmd(parent,text,0,0,100,action);b.Kind=kind;return b;
    }
    public ReviewWindow(){
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);ShowIcon=true;
        Text="Review   |   Engineering Workbench";
        StartPosition=FormStartPosition.CenterScreen;ClientSize=new Size(1240,780);MinimumSize=new Size(1090,720);
        BuildShell();
        FormClosing+=delegate(object s,FormClosingEventArgs e){if(capture!=null && !capture.AllowExit()){e.Cancel=true;Navigate(4);return;}if(python!=null && !python.AllowExit()){e.Cancel=true;Navigate(8);return;}e.Cancel=!Discard();};
        append.Enabled=export.Enabled=save.Enabled=sequence.Enabled=tracking.Enabled=notes.Enabled=false;
        try{LoadProject(ReviewProject.Example(),1);}catch(Exception e){info.Text=e.Message;}
        if(Screen.FromControl(this).WorkingArea.Width>=1450)Size=new Size(1440,Math.Min(900,Screen.FromControl(this).WorkingArea.Height-40));
        Navigate(1);
    }
    void BuildReview(){
        main=Put(this,new StudioPanel(),Inset,TopBar,900,700);
        Studio.HeaderRule(main);
        title=Caption(main,"Evidence review",24,14,400,28,Studio.Title,Studio.Ink);
        picker=Put(main,new StudioDrop{AccessibleName="Recording",Visible=false},24,10,260,32);
        picker.Describe=o=>{int i=project==null?-1:picker.Items.IndexOf(o);return i<0?"":project.Items[i].Name+"  \u00b7  "+Attempt(i);};
        picker.SelectedIndexChanged+=delegate{if(picker.SelectedIndex>=0 && picker.SelectedIndex!=attempts.SelectedIndex)attempts.SelectedIndex=picker.SelectedIndex;};
        info=Caption(main,"Import a log from the File menu",24,43,400,20,Studio.Small,Studio.Muted);
        issueButton=Cmd(main,"Issue register",0,0,100,()=>ShowIssues(0));
        criteria=Cmd(main,"Edit criteria",0,0,100,EditCriteria);
        export=Cmd(main,"Create report",0,0,100,()=>Write(true),true);
        tracking=Nav(main,"Speed tracking",delegate{speed=true;RefreshReview();},ButtonKind.Tile);
        sequence=Nav(main,"Start permissive",delegate{speed=false;RefreshReview();},ButtonKind.Tile);
        context=Caption(main,"",26,148,850,28,Studio.Small,Studio.Muted);
        chart=Put(main,new ReviewPlot(),24,180,900,260);
        details=Caption(main,"",24,526,900,100,Studio.Body,Studio.Ink);details.TextAlign=ContentAlignment.TopLeft;
        notes=Studio.Field(main,new TextBox{Multiline=true,MaxLength=2000,ScrollBars=ScrollBars.Vertical,AccessibleName="Project notes"},24,546,886,105);
        notes.TextChanged+=delegate{if(!loading && project!=null){project.Note=notes.Text;dirty=true;State();}};
        grid=Put(main,new DataGridView{ReadOnly=true,VirtualMode=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,
            SelectionMode=DataGridViewSelectionMode.FullRowSelect},24,510,912,166);
        Studio.Table(grid);grid.BackgroundColor=Studio.Surface;
        grid.DefaultCellStyle.BackColor=grid.ColumnHeadersDefaultCellStyle.BackColor=grid.ColumnHeadersDefaultCellStyle.SelectionBackColor=Studio.Surface;
        grid.DefaultCellStyle.Font=Studio.Mono;grid.RowTemplate.Height=26;
        foreach(string s in new[]{"Row","Time (ms)","Target (rpm)","Actual (rpm)","Duty (%)","Ready","Start"}){
            int col=grid.Columns.Add(s,s);grid.Columns[col].SortMode=DataGridViewColumnSortMode.NotSortable;
        }
        grid.CellValueNeeded+=delegate(object o,DataGridViewCellValueEventArgs e){
            if(project==null || e.RowIndex<0 || chart.Source==null || e.RowIndex>=chart.Source.Samples.Count)return;
            var a=chart.Source.Samples[e.RowIndex];
            e.Value=new object[]{a.Row,a.Time,a.Target,a.Measured,a.Duty,a.Ready?1:0,a.Start?1:0}[e.ColumnIndex];
        };
        grid.CurrentCellChanged+=delegate{if(grid.CurrentCell!=null)chart.Inspect(grid.CurrentCell.RowIndex);};
        chart.Picked+=delegate(int i){
            Page(0);
            int count=chart.Source.Samples.Count;
            if(grid.RowCount!=count)grid.RowCount=count;
            grid.CurrentCell=grid.Rows[i].Cells[0];grid.Invalidate();chart.Inspect(i);
            tabs[0].Text=chart.Original?"Original data":"Source data";ArrangeTabs();
        };
        tabs=new[]{Nav(main,"Source data",()=>Page(0),ButtonKind.Tab),Nav(main,"Finding",()=>Page(1),ButtonKind.Tab),Nav(main,"Project notes",()=>Page(2),ButtonKind.Tab)};
        main.Paint+=delegate(object o,PaintEventArgs e){
            using(var p=new Pen(Studio.Line))e.Graphics.DrawLine(p,24,tabs[0].Bottom-1,main.Width-24,tabs[0].Bottom-1);
        };
        grip=Put(main,new StudioPanel{Cursor=Cursors.HSplit},0,0,100,12);
        grip.Paint+=delegate(object o,PaintEventArgs e){Studio.Box(e.Graphics,new Rectangle(grip.Width/2-18,4,36,4),2,Studio.Border,Color.Empty);};
        grip.MouseMove+=delegate(object o,MouseEventArgs e){
            if(e.Button!=MouseButtons.Left)return;
            lowerHeight=main.Height-main.PointToClient(Cursor.Position).Y-5;
            Arrange();
        };
        grip.DoubleClick+=delegate{lowerHeight=0;Arrange();};
        Page(0);
    }
    void EditCriteria(){
        if(project==null)return;
        using(var d=new CriteriaEditor(project)){
            if(d.ShowDialog(this)!=DialogResult.OK)return;
            project.Revise(d.Proposal,d.Reason);dirty=true;State();attempts.Invalidate();RefreshReview();
            if(drive!=null && !drive.External)drive.ShowRecording(project.Runs[index],project.Items[index].Name);
        }
    }
    void State(){
        ScheduleRecovery();
        if(project!=null){issueButton.Detail=project.OpenCount()+" open";Arrange();}
        status.ForeColor=dirty?Studio.Gold:Studio.Muted;
        status.Text=dirty?"Unsaved changes":project!=null && project.Legacy?"Legacy file, save to update":"Pending human review";
    }
    void Page(int i){
        page=i;grid.Visible=i==0;details.Visible=i==1;notes.Visible=i==2;
        for(int j=0;j<3;j++)tabs[j].Selected=i==j;
        main.Invalidate();if(i==2)notes.Focus();
    }
    void SaveActive(){
        Write(false);
        if(route==5)RefreshProjects();
        if(route==6)DeskContext();
        if(route==0)Navigate(0);
    }
    void ShowFile(){
        var menu=new ContextMenuStrip{Font=Studio.Body,Renderer=new ToolStripProfessionalRenderer(new MenuColors()){RoundedEdges=false},ShowImageMargin=false,ForeColor=Studio.Ink,BackColor=Studio.Card};
        Action<string,string,Action> item=(name,keys,action)=>{
            var entry=new ToolStripMenuItem(name){ShortcutKeyDisplayString=keys,ForeColor=Studio.Ink,Padding=new Padding(0,4,0,4)};
            entry.Click+=delegate{Guard(action);};menu.Items.Add(entry);
        };
        item("Import log\u2026","Ctrl+N",()=>Import(true));item("Open project\u2026","Ctrl+O",OpenProject);
        item("Save project\u2026","Ctrl+S",SaveActive);item("Create report\u2026","Ctrl+E",CreateReport);
        menu.Items.Add(new ToolStripSeparator());
        item("Recover project\u2026","",RecoverProject);item("Restore saved backup\u2026","",RestoreBackup);item("Load example","",LoadDemo);
        menu.Items.Add(new ToolStripSeparator());
        item("About Workbench","",About);item("Exit","Alt+F4",Close);
        menu.Closed+=delegate{BeginInvoke(new Action(menu.Dispose));};
        menu.Show(fileButton,new Point(fileButton.Width-menu.GetPreferredSize(Size.Empty).Width,fileButton.Height+4));
    }
    void CreateReport(){Navigate(1);export.PerformClick();}
    void LoadDemo(){if(Discard()){LoadProject(ReviewProject.Example(),1);Navigate(route==0?0:1);}}
    void RestoreBackup(){
        using(var f=new OpenFileDialog{Filter="Project backup|*.bak"})
            if(f.ShowDialog(this)==DialogResult.OK)RestoreCopy(f.FileName);
    }
    void About(){Studio.Tell(this,"Version "+Application.ProductVersion+"\r\nLocal evaluation build\r\nProject format EWP-4","Engineering Workbench");}
    protected override bool ProcessCmdKey(ref Message m,Keys k){
        int digit=(int)(k & Keys.KeyCode)-(int)Keys.D1;
        Action go=null;
        if((k & Keys.Modifiers)==Keys.Control && digit>=0 && digit<Pages.Length)go=()=>Navigate(digit);
        else if(k==(Keys.Control|Keys.K))go=QuickSwitch;
        else if(k==(Keys.Control|Keys.B))go=ToggleSidebar;
        else if(k==(Keys.Control|Keys.S))go=SaveActive;
        else if(k==(Keys.Control|Keys.O))go=OpenProject;
        else if(k==(Keys.Control|Keys.N))go=()=>Import(true);
        else if(k==(Keys.Control|Keys.E))go=CreateReport;
        else if(route==1 && k==(Keys.Control|Keys.Tab))go=()=>Page((page+1)%3);
        else if(k==(Keys.Alt|Keys.F))go=ShowFile;
        if(go==null)return base.ProcessCmdKey(ref m,k);
        Guard(go);return true;
    }
    void ArrangeTabs(){
        int x=24;
        foreach(var t in tabs){t.SetBounds(x,t.Top,t.Fit(),34);x+=t.Width;}
    }
    void Arrange(){
        if(grip==null)return;
        int w=main.Width,h=main.Height;
        int edge=Studio.Actions(w-24,20,issueButton,criteria,export);
        picker.Visible=narrow;title.Visible=!narrow;picker.Width=Math.Min(300,edge-40);
        title.Width=info.Width=edge-32;
        int half=(w-48-12)/2;
        tracking.SetBounds(24,88,half,54);sequence.SetBounds(24+half+12,88,w-48-half-12,54);
        context.Width=w-52;
        int bottom=h-(lowerHeight==0?Math.Min(290,Math.Max(190,h/3)):Math.Max(170,Math.Min(h-368,lowerHeight)));
        grip.SetBounds(24,bottom-12,w-48,12);
        chart.SetBounds(24,180,w-48,bottom-194);
        foreach(var t in tabs)t.Top=bottom;
        ArrangeTabs();
        grid.SetBounds(24,bottom+36,w-48,h-bottom-44);
        details.SetBounds(26,bottom+48,w-52,h-bottom-56);
        Studio.PlaceField(notes,24,bottom+46,w-48,h-bottom-62);
        main.Invalidate();
    }
    bool Discard(){return !dirty || Studio.Ask(this,"Unsaved changes to "+(project==null?"this project":Studio.Tidy(project.Title))+" will be lost.","Discard unsaved changes?","Discard changes",true);}
    public void LoadProject(ReviewProject p,int selected){
        if(project!=p)ClearSession();
        grid.RowCount=0;project=p;loading=true;notes.Text=p.Note;loading=false;dirty=false;
        append.Enabled=export.Enabled=save.Enabled=sequence.Enabled=tracking.Enabled=notes.Enabled=true;
        attempts.Items.Clear();picker.Items.Clear();
        for(int i=0;i<p.Items.Count;i++){attempts.Items.Add(p.Items[i].Name);picker.Items.Add(new object());}
        if(drive!=null)drive.ShowRecording(p.Runs[selected],p.Items[selected].Name);
        history.Text="Recordings   "+p.Items.Count;attempts.SelectedIndex=selected;State();ShowPath();
        if(route==0)UpdateOverview();
    }
    void Import(bool first){
        if(first && !Discard())return;
        using(var d=new OpenFileDialog{Filter="Delimited logs|*.csv;*.tsv;*.txt;*.log;*.psv|All files|*.*"}){
            if(d.ShowDialog(this)!=DialogResult.OK)return;
            if(new FileInfo(d.FileName).Length>1048576)throw new IOException("Maximum CSV size is 1 MiB.");
            string name=Path.GetFileNameWithoutExtension(d.FileName);
            var p=first?new ReviewProject{Title=name.Substring(0,Math.Min(100,name.Length))}:project;
            var bytes=File.ReadAllBytes(d.FileName);
            using(var wizard=new MappingDialog(bytes,Path.GetFileName(d.FileName),p.Rule,first?null:p.Items.Last().Mapping)){
                if(wizard.ShowDialog(this)!=DialogResult.OK || wizard.Mapping==null)return;
                p.Add(Path.GetFileName(d.FileName),bytes,wizard.Mapping);
            }
            LoadProject(p,p.Items.Count-1);Navigate(1);dirty=true;State();
        }
    }
    void OpenProject(){
        if(!Discard())return;
        using(var d=new OpenFileDialog{Filter="Workbench project|*.ewp"}){
            if(d.ShowDialog(this)!=DialogResult.OK)return;
            if(new FileInfo(d.FileName).Length>24000000)throw new IOException("Project exceeds size limit.");
            var p=ReviewProject.Restore(File.ReadAllText(d.FileName));libraryFolder=Path.GetDirectoryName(d.FileName);LoadProject(p,p.Items.Count-1);Navigate(1);
        }
    }
    void Write(bool report){
        bool brief=false,reduced=false;
        if(report){
            using(var dialog=new ReportDialog(project.Branding)){
                var choice=dialog.ShowDialog(this);
                if(choice!=DialogResult.OK && choice!=DialogResult.Yes)return;
                if(project.Branding.Serialize()!=dialog.Profile.Serialize()){
                    project.Branding=dialog.Profile;dirty=true;State();
                }
                if(choice==DialogResult.Yes)return;
                brief=dialog.Brief;reduced=dialog.Reduced;
                if(!brief && !Studio.Ask(this,"Full reports may include operator names, filenames, notes, test observations, changes and issue details.","Export this information?","Export full report"))return;
            }
        }
        using(var d=new SaveFileDialog{Filter=report?"Printable HTML|*.html":"Workbench project|*.ewp",FileName=report?(brief?"Review-summary.html":"Verification-report.html"):"Review.ewp"}){
            if(d.ShowDialog(this)!=DialogResult.OK)return;
            string path=d.FileName;
            if(!path.EndsWith(report?".html":".ewp",StringComparison.OrdinalIgnoreCase))throw new IOException("Use the selected file type.");
            var content=report?(reduced?project.ReducedReport():project.Report(brief)):project.Serialize();
            if(!report){
                RecoveryStore.Save(path,content);libraryFolder=Path.GetDirectoryName(path);
                project.Legacy=false;dirty=false;State();status.Text="Saved "+Path.GetFileName(path);ClearSession();return;
            }
            string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                File.WriteAllText(tmp,content);
                if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
                State();if(!dirty)status.Text="Exported "+Path.GetFileName(path);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
    }
    static string Worst(Run run){return new[]{run.Sequence.Verdict,run.Tracking.Verdict}.OrderBy(x=>x=="FAIL"?0:x=="PASS"?2:1).First();}
    void PaintItem(Graphics g,Rectangle box,int i,bool selected){
        if(project==null || i>=project.Runs.Count)return;
        Studio.Dot(g,10,box.Height/2-4,8,Studio.Tone(Worst(project.Runs[i])));
        string attempt=Attempt(i);int w=Studio.Width(attempt,Studio.Small);
        Studio.Text(g,attempt,Studio.Small,new Rectangle(box.Width-w-10,0,w+2,box.Height),Studio.Faint);
        Studio.Text(g,project.Items[i].Name,Studio.Body,new Rectangle(28,0,box.Width-w-46,box.Height),selected?Studio.Ink:Studio.Muted);
    }
    static string AtDeadline(Run r){
        double t=r.Samples.First(a=>a.Start).Time+r.Rule.Deadline;
        var s=r.Samples.FirstOrDefault(a=>Math.Abs(a.Time-t)<.00001);
        return s==null?"no sample":s.Measured.ToString("G6")+" rpm";
    }
    void RefreshReview(){
        if(project==null)return;
        Run r=project.Runs[index],original=project.Runs[0];
        title.Text=project.Items[index].Name;
        if(picker.Items.Count>index)picker.SelectedIndex=index;
        info.Text=Studio.Join(Attempt(index),r.Rule.Label(),r.Samples.Count+" samples","100 ms interval");
        sequence.Badge=r.Sequence.Verdict;sequence.Detail=r.Rule.Sequence();
        tracking.Badge=r.Tracking.Verdict;tracking.Detail=r.Rule.Tracking();
        tracking.Selected=speed;sequence.Selected=!speed;
        main.Invalidate();
        var c=speed?r.Tracking:r.Sequence;var sample=r.Samples[c.Index];
        var facts=new List<string>();
        if(index!=0)facts.Add("Original "+(speed?original.Tracking:original.Sequence).Verdict+" \u2192 "+Attempt(index)+" "+c.Verdict);
        if(speed){
            double target=r.Samples.First(a=>a.Start).Target;
            facts.Add("At deadline "+AtDeadline(r)+" against target "+target.ToString("G6")+" rpm");
            if(index!=0)facts.Add(target==original.Samples.First(a=>a.Start).Target?"Original "+AtDeadline(original):"Different target, compare with caution");
        }
        if(facts.Count==0)facts.Add(c.Reason);
        context.Text=Studio.Join(facts.ToArray());
        details.Text=c.Reason+Environment.NewLine+Environment.NewLine+
            String.Format("Source row {0}  \u00b7  {1:g} ms  \u00b7  {2:g} rpm  \u00b7  Ready {3}  \u00b7  Start {4}",sample.Row,sample.Time,sample.Measured,sample.Ready?1:0,sample.Start?1:0)+
            Environment.NewLine+"SHA-256  "+r.Hash;
        tabs[0].Text="Source data";ArrangeTabs();chart.ShowRun(r,original,speed,c.Index);
        grid.RowCount=r.Samples.Count;
        grid.CurrentCell=grid.Rows[c.Index].Cells[0];
        grid.FirstDisplayedScrollingRowIndex=Math.Max(0,c.Index-2);
        grid.Invalidate();chart.Inspect(c.Index);
        if(page==2)Page(0);
        ShareRecordings();
    }
}

public sealed class ReviewPlot:Control {
    Run current,baseline;
    bool alternate,drag;
    public bool Original {get{return alternate && speed;}}
    public Run Source {get{return Original?baseline:current;}}
    int at;
    bool speed;
    public ReviewPlot(){Cursor=Cursors.Cross;DoubleBuffered=true;ResizeRedraw=true;BackColor=Studio.Card;}
    public void ShowRun(Run r,Run first,bool tracking,int index){
        alternate=false;current=r;baseline=first;speed=tracking;at=index;Invalidate();
    }
    public event Action<int> Picked;
    public int SelectedRow {get{return at;}}
    protected override void OnMouseDown(MouseEventArgs e){
        base.OnMouseDown(e);
        if(current==null || Picked==null || e.Button!=MouseButtons.Left)return;
        drag=false;
        if(e.Y<42){
            if(e.X<350 && (e.X<180 || !speed || current!=baseline)){
                double t=FocusTime();
                alternate=e.X>=180;
                Seek(t);
            }
            return;
        }
        drag=true;Capture=true;Slide(e.X);
    }
    protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);
        Cursor=e.Y<42 && e.X<350?Cursors.Hand:Cursors.Cross;
        if(drag && e.Button==MouseButtons.Left)Slide(e.X);
    }
    protected override void OnMouseUp(MouseEventArgs e){drag=false;Capture=false;base.OnMouseUp(e);}
    double FocusTime(){return Source.Samples[at].Time-Source.Samples.First(s=>s.Start).Time;}
    void Slide(int px){
        double focus=FocusTime();
        double min=Math.Min(speed?-100:-current.Rule.ReadyLead,focus),max=Math.Max(speed?Math.Max(1000,current.Rule.Deadline+current.Rule.Dwell+100):1000,focus);
        Seek(min+(max-min)*Math.Max(0,Math.Min(1,(px-78.0)/(Width-119))));
    }
    void Seek(double relative){
        var rows=Source.Samples;
        double t=rows.First(s=>s.Start).Time+relative;
        int a=0,b=rows.Count-1;
        while(a<b){int m=(a+b)/2;if(rows[m].Time<t)a=m+1;else b=m;}
        if(a>0 && t-rows[a-1].Time<rows[a].Time-t)a--;
        at=a;Picked(a);Invalidate();
    }
    public void Inspect(int row){if(Source!=null && row>=0 && row<Source.Samples.Count){at=row;Invalidate();}}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        g.Clear(Parent.BackColor);Studio.Box(g,ClientRectangle,8,Studio.Card,Studio.Line);
        if(current==null){Studio.Empty(g,ClientRectangle,"No recording loaded","Import a log to evaluate it against the criteria.");return;}
        double start=current.Samples.First(s=>s.Start).Time;
        double target=current.Samples.First(s=>s.Start).Target;
        double reference=baseline.Samples.First(s=>s.Start).Time;
        double focus=FocusTime();
        double min=Math.Min(speed?-100:-current.Rule.ReadyLead,focus),max=Math.Max(speed?Math.Max(1000,current.Rule.Deadline+current.Rule.Dwell+100):1000,focus);
        double low=0,high=3.2;
        if(speed){
            high=target*(1.11+(double)current.Rule.Band/100);
            foreach(var run in new[]{current,baseline}){
                double edge=run==current?start:reference;
                foreach(var s in run.Samples.Where(a=>a.Time-edge>=min && a.Time-edge<=max)){
                    high=Math.Max(high,s.Measured*1.1);low=Math.Min(low,s.Measured*1.1);
                }
            }
        }
        int top=52,bottom=Height-46;
        Func<double,float> x=t=>78+(float)((t-min)/(max-min))*(Width-119);
        Func<double,float> y=v=>52+(float)((high-v)/(high-low))*(Height-98);
        bool pair=!speed || current!=baseline;
        Studio.Key(g,new Rectangle(12,9,150,26),Studio.Green,false,speed?"Selected rpm":"Ready",!alternate && pair);
        if(pair)Studio.Key(g,new Rectangle(180,9,140,26),Studio.Orange,true,speed?"Original rpm":"Start",alternate);
        var cursor=Source.Samples[at];
        Studio.Text(g,String.Format("Row {0}  \u00b7  {1:g6} ms from start  \u00b7  {2:g5} rpm",cursor.Row,focus,cursor.Measured),Studio.Small,new Rectangle(340,9,Width-381,26),Studio.Ink,TextFormatFlags.Right);
        using(var active=new Pen(Studio.Green,2.4f))
        using(var other=new Pen(Studio.Orange,1.8f))
        using(var guide=new Pen(Studio.Accent,1))
        using(var gridPen=new Pen(Studio.Line))
        using(var band=new SolidBrush(Studio.BandBg)){
            other.DashStyle=guide.DashStyle=System.Drawing.Drawing2D.DashStyle.Dash;
            if(speed){
                float upper=y(target*(1+(double)current.Rule.Band/100)),lower=y(target*(1-(double)current.Rule.Band/100));
                g.FillRectangle(band,x(0),upper,x(max)-x(0),lower-upper);
                string note="Target \u00b1"+current.Rule.Band+"%";
                Studio.Text(g,note,Studio.Small,(int)x(0)+8,(int)lower+4,Studio.Muted);
            }
            foreach(double v in speed?Studio.Ticks(low,high,Math.Max(2,(Height-98)/36)):new[]{0.0,1,2,3}){
                int i=(int)v;
                g.DrawLine(gridPen,x(min),y(v),x(max),y(v));
                Studio.Text(g,speed?v.ToString("G5"):(i>=2?"Ready ":"Start ")+(i%2),Studio.Small,new Rectangle(8,(int)y(v)-9,60,18),Studio.Muted,TextFormatFlags.Right);
            }
            foreach(double i in Studio.Ticks(min,max,5)){
                g.DrawLine(gridPen,x(i),bottom,x(i),bottom+4);
                if(speed && current.Rule.Deadline!=i && Math.Abs(x(i)-x(current.Rule.Deadline))<34)continue;
                Studio.Text(g,i.ToString("G4"),Studio.Small,new Rectangle((int)x(i)-35,bottom+8,70,18),Studio.Muted,TextFormatFlags.HorizontalCenter);
            }
            Studio.Text(g,"ms",Studio.Small,new Rectangle(Width-34,bottom+22,24,18),Studio.Faint);
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            if(speed){
                float d=x(current.Rule.Deadline);
                g.DrawLine(guide,d,top-4,d,bottom);
                if(d<Width-135)Studio.Text(g,"Deadline",Studio.Small,(int)d+7,bottom-22,Studio.Accent);
                Studio.Text(g,current.Rule.Deadline.ToString(),Studio.Small,new Rectangle((int)d-35,bottom+8,70,18),Studio.Accent,TextFormatFlags.HorizontalCenter);
            }
            Action<Run,double,Pen,Func<Sample,double>> trace=(run,edge,pen,value)=>{
                for(int i=1;i<run.Samples.Count;i++){
                    var a=run.Samples[i-1];var b=run.Samples[i];
                    double t=a.Time-edge,u=b.Time-edge;
                    if(t>=max)break;
                    if(u<=min)continue;
                    if(u-t>100.000001){
                        if(run==current && pen==active){
                            float l=x(Math.Max(min,t)),r=x(Math.Min(max,u));
                            using(var gap=new SolidBrush(Studio.FailBg))g.FillRectangle(gap,l,52,r-l,Height-98);
                            Studio.Text(g,"Gap",Studio.Small,(int)l+6,56,Studio.Red);
                        }
                        continue;
                    }
                    float ya=y(value(a)),yb=y(value(b));
                    g.DrawLine(pen,x(t),ya,x(u),speed?yb:ya);
                    if(!speed)g.DrawLine(pen,x(u),ya,x(u),yb);
                }
            };
            if(speed && baseline!=current)trace(baseline,reference,other,s=>s.Measured);
            if(!speed)trace(current,start,other,s=>s.Start?1:0);
            trace(current,start,active,s=>speed?s.Measured:(s.Ready?3:2));
            var point=Source.Samples[at];
            float px=x(focus),py=y(speed?point.Measured:alternate?(point.Start?1:0):(point.Ready?3:2));
            if(focus<=max){
                using(var line=new Pen(Studio.Muted))g.DrawLine(line,px,top,px,bottom);
                using(var halo=new SolidBrush(Studio.Card))g.FillEllipse(halo,px-6,py-6,12,12);
                using(var mark=new SolidBrush(alternate?Studio.Orange:Studio.Green))g.FillEllipse(mark,px-4,py-4,8,8);
            }
        }
    }
}
