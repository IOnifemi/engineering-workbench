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
        var p=new ReviewProject{Title="P-204   /   Pump drive FAT   (synthetic)"};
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

public partial class ReviewWindow:Form {
    static Color Navy=Color.FromArgb(16,34,56),Teal=Color.FromArgb(0,112,102),Slate=Color.FromArgb(76,96,119),
        Paper=Color.FromArgb(240,244,248),Blue=Color.FromArgb(66,85,183);
    ReviewProject project;
    bool dirty,loading;
    int index;
    bool speed=true;
    ListBox attempts;
    Label title,info,details,context;
    Button sequence,tracking,export,save,append;
    TextBox notes;
    Panel left,main;
    ReviewPlot chart;
    T Put<T>(Control parent,T c,int x,int y,int w,int h) where T:Control{
        c.SetBounds(x,y,w,h);parent.Controls.Add(c);return c;
    }
    Label Caption(Control p,string text,int x,int y,int w,int h,float size,Color color,bool bold=false){
        return Put(p,new Label{Text=text,ForeColor=color,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),
            TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,UseMnemonic=false},x,y,w,h);
    }
    Button Cmd(Control p,string label,int x,int y,int w,Action action,bool primary=false){
        var b=Put(p,new Button{Text=label,BackColor=primary?Teal:Color.White,ForeColor=primary?Color.White:Navy,
            FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,Font=new Font("Segoe UI",10,FontStyle.Bold)},x,y,w,38);
        b.FlatAppearance.BorderSize=0;
        b.Click+=delegate{try{action();}catch(Exception ex){LogFailure("review",ex);MessageBox.Show(this,ex.Message,"Evidence review",MessageBoxButtons.OK,MessageBoxIcon.Warning);}};
        return b;
    }
    Panel header,grip;
    int lowerHeight;
    Button issueButton;
    Button[] tabs;
    Label status,history,section;
    DataGridView grid;
    Button[] tools;
    int page;
    static Color Line=Color.FromArgb(215,222,228);
    static Color Accent=Color.FromArgb(0,93,157);
    Button Nav(Control parent,string text,Action action){
        var b=Cmd(parent,text,0,0,180,action);
        b.BackColor=parent.BackColor;b.Font=new Font("Segoe UI",10);
        b.TextAlign=ContentAlignment.MiddleLeft;b.Padding=new Padding(9,0,0,0);
        b.FlatAppearance.MouseOverBackColor=Color.FromArgb(222,233,241);
        return b;
    }
    public ReviewWindow(){
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Text="Evidence review   |   Engineering Workbench";Font=new Font("Segoe UI",10);BackColor=Line;ForeColor=Navy;
        StartPosition=FormStartPosition.CenterScreen;ClientSize=new Size(1240,780);MinimumSize=new Size(1090,750);
        header=Put(this,new Panel{BackColor=Navy},0,0,1240,52);
        using(var stream=typeof(ReviewWindow).Assembly.GetManifestResourceStream("Mark.png"))
        using(var mark=new Bitmap(stream)){
            var symbol=Put(header,new PictureBox{Image=new Bitmap(mark),SizeMode=PictureBoxSizeMode.Zoom},13,5,42,42);
            symbol.Disposed+=delegate{symbol.Image.Dispose();};
        }
        Caption(header,"Workbench",58,0,139,52,14,Color.White,true);
        var file=Cmd(header,"File   ▾",1135,8,87,ShowFile);file.Anchor=AnchorStyles.Top|AnchorStyles.Right;
        save=Cmd(header,"Save project",0,8,131,()=>Write(false));
        export=Cmd(header,"Create report",0,8,172,()=>Write(true),true);
        foreach(var b in new[]{file,save,export}){
            b.Height=36;b.ForeColor=Color.White;b.BackColor=b==export?Teal:Color.FromArgb(43,62,83);
            b.Font=new Font("Segoe UI",10);
        }
        status=Caption(header,"",312,0,420,52,9,Color.FromArgb(194,210,226));
        left=Put(this,new Panel{BackColor=Paper},0,52,245,728);
        history=Caption(left,"RUN HISTORY",18,19,209,26,9,Slate,true);
        attempts=Put(left,new ListBox{BackColor=Paper,ForeColor=Navy,BorderStyle=BorderStyle.None,
            DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=68,IntegralHeight=false,AccessibleName="Run history"},0,57,245,300);
        attempts.DrawItem+=PaintItem;
        attempts.SelectedIndexChanged+=delegate{if(attempts.SelectedIndex>=0){index=attempts.SelectedIndex;RefreshReview();}};
        issueButton=Nav(left,"Issues",ShowIssues);
        append=Nav(left,"＋   Add retest",()=>Import(false));append.ForeColor=Accent;
        section=Caption(left,"ENGINEERING TOOLS",18,0,215,24,9,Slate,true);
        tools=new[]{
            Nav(left,"Drive viewer",delegate{
                Navigate(2);if(project!=null)drive.ShowRecording(project.Runs[index],project.Items[index].Name);
            }),
            Nav(left,"Encoder analysis",()=>Navigate(3)),
            Nav(left,"Acquisition",()=>Navigate(4))};
        for(int i=0;i<3;i++){
            int k=i;
            tools[i].Padding=new Padding(38,0,0,0);
            tools[i].Paint+=delegate(object o,PaintEventArgs e){
                using(var pen=new Pen(Slate,1.6f)){
                    var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    if(k==0){g.DrawRectangle(pen,12,11,19,15);g.DrawLines(pen,new[]{new Point(14,20),new Point(18,20),new Point(21,15),new Point(24,22),new Point(28,18)});}
                    if(k==1){g.DrawEllipse(pen,13,10,17,17);g.DrawEllipse(pen,19,16,5,5);g.DrawLine(pen,21,10,21,14);}
                    if(k==2)g.DrawLines(pen,new[]{new Point(11,24),new Point(16,24),new Point(16,13),new Point(23,13),new Point(23,24),new Point(29,24),new Point(29,13),new Point(33,13)});
                }
            };
        }
        left.Paint+=delegate(object o,PaintEventArgs e){e.Graphics.DrawLine(Pens.LightGray,17,section.Top-14,225,section.Top-14);};
        main=Put(this,new Panel{BackColor=Color.White},246,52,994,728);
        save.Parent=export.Parent=main;save.Top=export.Top=15;Studio.Style(save);Studio.Style(export,true);
        status.Parent=left;status.ForeColor=Slate;status.SetBounds(16,4,214,25);
        history.Top=32;attempts.Top=67;
        title=Caption(main,"Evidence review",24,11,820,41,17,Navy,true);
        info=Caption(main,"File   /   Import log",25,51,840,24,10,Slate);
        tracking=Cmd(main,"Speed tracking",24,87,267,delegate{speed=true;RefreshReview();});
        sequence=Cmd(main,"Start permissive",291,87,267,delegate{speed=false;RefreshReview();});
        foreach(var b in new[]{sequence,tracking}){
            b.Height=40;b.TextAlign=ContentAlignment.MiddleLeft;b.Padding=new Padding(8,0,0,0);
            b.FlatAppearance.BorderColor=Accent;
        }
        var edit=Cmd(main,"Edit criteria",main.Width-181,87,157,delegate{
            if(project==null)return;
            using(var d=new CriteriaEditor(project)){
                if(d.ShowDialog(this)!=DialogResult.OK)return;
                project.Revise(d.Proposal,d.Reason);dirty=true;State();attempts.Invalidate();RefreshReview();
                if(drive!=null)drive.ShowRecording(project.Runs[index],project.Items[index].Name);
            }
        });
        edit.Anchor=AnchorStyles.Top|AnchorStyles.Right;Studio.Style(edit);
        context=Caption(main,"",26,134,850,47,10,Navy);
        chart=Put(main,new ReviewPlot(),10,182,965,287);
        details=Caption(main,"",24,526,900,100,10,Navy);
        notes=Put(main,new TextBox{Multiline=true,MaxLength=2000,ScrollBars=ScrollBars.Vertical,BorderStyle=BorderStyle.FixedSingle,AccessibleName="Project notes"},24,546,886,105);
        notes.TextChanged+=delegate{if(!loading && project!=null){project.Note=notes.Text;dirty=true;State();}};
        grid=Put(main,new DataGridView{ReadOnly=true,VirtualMode=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,
            RowHeadersVisible=false,BackgroundColor=Color.White,BorderStyle=BorderStyle.None,SelectionMode=DataGridViewSelectionMode.FullRowSelect,
            MultiSelect=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,GridColor=Line,EnableHeadersVisualStyles=false,
            CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal,ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None},24,510,912,166);
        grid.ColumnHeadersDefaultCellStyle.BackColor=Paper;grid.ColumnHeadersDefaultCellStyle.ForeColor=Slate;grid.ColumnHeadersHeight=29;
        grid.DefaultCellStyle.SelectionBackColor=Color.FromArgb(218,237,251);grid.DefaultCellStyle.SelectionForeColor=Navy;
        grid.DefaultCellStyle.Font=new Font("Consolas",10);grid.RowTemplate.Height=25;
        foreach(string s in new[]{"Row","Time (ms)","Target rpm","Actual rpm","Duty (%)","Ready","Start"}){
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
            tabs[0].Text=chart.Original?"Original data":"Source data";
        };
        tabs=new[]{Nav(main,"Source data",()=>Page(0)),Nav(main,"Finding",()=>Page(1)),Nav(main,"Project notes",()=>Page(2))};
        main.Paint+=delegate(object o,PaintEventArgs e){
            e.Graphics.DrawLine(Pens.Gainsboro,24,128,main.Width-24,128);
            var check=speed?tracking:sequence;
            using(var pen=new Pen(Accent,3))e.Graphics.DrawLine(pen,check.Left,129,check.Right,129);
            e.Graphics.DrawLine(Pens.Gainsboro,24,tabs[0].Top+38,main.Width-24,tabs[0].Top+38);
            using(var p=new Pen(Accent,3))e.Graphics.DrawLine(p,tabs[page].Left,tabs[page].Top+39,tabs[page].Right,tabs[page].Top+39);
        };
        grip=Put(main,new Panel{Cursor=Cursors.HSplit,BackColor=Paper},0,0,100,10);
        grip.Paint+=delegate(object o,PaintEventArgs e){
            using(var p=new Pen(Slate,2))e.Graphics.DrawLine(p,grip.Width/2-19,5,grip.Width/2+19,5);
        };
        grip.MouseMove+=delegate(object o,MouseEventArgs e){
            if(e.Button!=MouseButtons.Left)return;
            lowerHeight=main.Height-main.PointToClient(Cursor.Position).Y-5;
            Arrange();
        };
        grip.DoubleClick+=delegate{lowerHeight=0;Arrange();};
        Resize+=delegate{Arrange();};Arrange();Page(0);
        FormClosing+=delegate(object s,FormClosingEventArgs e){if(capture!=null && !capture.AllowExit()){e.Cancel=true;Navigate(4);return;}e.Cancel=!Discard();};
        append.Enabled=export.Enabled=save.Enabled=sequence.Enabled=tracking.Enabled=notes.Enabled=false;
        try{LoadProject(ReviewProject.Example(),1);}catch(Exception e){info.Text=e.Message;}
        BuildShell();Navigate(1);
    }
    void State(){
        ScheduleRecovery();
        if(project!=null)issueButton.Text="Issue register     ("+project.OpenCount()+" open)";
        status.Text=dirty?"Unsaved changes":project!=null && project.Legacy?"Legacy file - resave":"Pending human review";
    }
    void Page(int i){
        page=i;grid.Visible=i==0;details.Visible=i==1;notes.Visible=i==2;
        for(int j=0;j<3;j++)tabs[j].ForeColor=i==j?Accent:Slate;
        main.Invalidate();if(i==2)notes.Focus();
    }
    void SaveActive(){
        Write(false);
        if(route==5)RefreshProjects();
        if(route==6)testContext.Text=project.Title+(dirty?"   ·   Unsaved changes":"");
        if(route==0)Navigate(0);
    }
    void ShowFile(){
        var menu=new ContextMenuStrip{Font=Font};
        Action<string,Action> item=(name,action)=>menu.Items.Add(name,null,delegate{
            try{action();}catch(Exception e){LogFailure("project",e);MessageBox.Show(this,e.Message,"Project");}
        });
        item("Import log       Ctrl+N",()=>Import(true));item("Open project         Ctrl+O",OpenProject);
        item("Save project          Ctrl+S",()=>{SaveActive();});item("Create report   Ctrl+E",()=>{Navigate(1);export.PerformClick();});
        item("Recover project...",RecoverProject);
        item("Restore saved backup...",delegate{
            using(var f=new OpenFileDialog{Filter="Project backup|*.bak"})
                if(f.ShowDialog(this)==DialogResult.OK)RestoreCopy(f.FileName);
        });
        menu.Items.Add(new ToolStripSeparator());
        item("Load example",delegate{if(Discard()){LoadProject(ReviewProject.Example(),1);Navigate(1);}});
        item("About Workbench",delegate{MessageBox.Show(this,"Engineering Workbench  "+Application.ProductVersion+"\r\nLocal evaluation build\r\nProject format EWP-4","About Workbench");});
        item("Exit",Close);
        menu.Closed+=delegate{BeginInvoke(new Action(menu.Dispose));};
        menu.Show(header,header.Width-270,45);
    }
    protected override bool ProcessCmdKey(ref Message m,Keys k){
        try{
            if((k & Keys.Modifiers)==Keys.Control && (int)(k & Keys.KeyCode)>=(int)Keys.D1 && (int)(k & Keys.KeyCode)<=(int)Keys.D7)Navigate((int)(k & Keys.KeyCode)-(int)Keys.D1);
            else if(k==(Keys.Control|Keys.S)){SaveActive();}
            else if(k==(Keys.Control|Keys.O))OpenProject();
            else if(k==(Keys.Control|Keys.N))Import(true);
            else if(k==(Keys.Control|Keys.E)){Navigate(1);export.PerformClick();}
            else if(route==1 && k==(Keys.Control|Keys.Tab))Page((page+1)%3);
            else if(k==(Keys.Alt|Keys.F))ShowFile();
            else return base.ProcessCmdKey(ref m,k);
        }catch(Exception ex){LogFailure("project",ex);MessageBox.Show(this,ex.Message,"Project");}
        return true;
    }
    void Arrange(){
        int w=ClientSize.Width,h=ClientSize.Height;
        header.Width=w;export.Left=w-436;save.Left=w-578;status.Width=214;
        left.Height=h-52;main.SetBounds(246,52,w-246,h-52);w=main.Width;h=main.Height;
        section.Top=h-173;
        for(int i=0;i<3;i++)tools[i].SetBounds(6,h-143+i*42,228,38);
        attempts.Height=Math.Max(68,Math.Min(12,Math.Max(3,attempts.Items.Count))*68);
        attempts.Height=Math.Min(attempts.Height,(h-341)/68*68);
        append.SetBounds(5,attempts.Bottom+6,227,38);
        issueButton.SetBounds(5,append.Bottom,227,38);
        title.Width=w-367;info.Width=context.Width=w-48;
        int bottom=h-(lowerHeight==0?Math.Min(258,Math.Max(185,h/3)):Math.Max(160,Math.Min(h-376,lowerHeight)));
        grip.SetBounds(24,bottom-10,w-48,10);
        chart.SetBounds(8,182,w-16,bottom-192);
        for(int i=0;i<3;i++)tabs[i].SetBounds(24+i*140,bottom,140,37);
        foreach(Control c in new Control[]{grid,details,notes})c.SetBounds(24,bottom+49,w-48,h-bottom-60);
        main.Invalidate();left.Invalidate();
    }
    bool Discard(){return !dirty || MessageBox.Show(this,"Discard unsaved changes?","Evidence review",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes;}
    public void LoadProject(ReviewProject p,int selected){
        if(project!=p)ClearSession();
        grid.RowCount=0;project=p;loading=true;notes.Text=p.Note;loading=false;dirty=false;
        title.Text=p.Title;append.Enabled=export.Enabled=save.Enabled=sequence.Enabled=tracking.Enabled=notes.Enabled=true;
        attempts.Items.Clear();foreach(var entry in p.Items)attempts.Items.Add(entry.Name);
        if(drive!=null)drive.ShowRecording(p.Runs[selected],p.Items[selected].Name);
        history.Text="RUN HISTORY     /     "+p.Items.Count; Arrange();attempts.SelectedIndex=selected;State();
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
                if(!brief && MessageBox.Show(this,"Full reports may include operator names, filenames, notes, test observations, changes and issue details. Export this information?","Confirm disclosure",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            }
        }
        using(var d=new SaveFileDialog{Filter=report?"Printable HTML|*.html":"Workbench project|*.ewp",FileName=report?(brief?"Review-summary.html":"Verification-report.html"):"Review.ewp"}){
            if(d.ShowDialog(this)!=DialogResult.OK)return;
            string path=d.FileName;
            if(!path.EndsWith(report?".html":".ewp",StringComparison.OrdinalIgnoreCase))throw new IOException("Use the selected file type.");
            var content=report?(reduced?project.ReducedReport():project.Report(brief)):project.Serialize();
            if(!report){
                RecoveryStore.Save(path,content);libraryFolder=Path.GetDirectoryName(path);
                project.Legacy=false;dirty=false;State();ClearSession();return;
            }
            string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                File.WriteAllText(tmp,content);
                if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
                if(!report)dirty=false;State();if(!dirty)status.Text=(report?"Exported   /   ":"Saved   /   ")+Path.GetFileName(path);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
    }
    static Color Tone(string result){return result=="PASS"?Teal:result=="FAIL"?Color.Firebrick:Color.DarkGoldenrod;}
    void PaintItem(object sender,DrawItemEventArgs e){
        if(e.Index<0 || project==null)return;
        var box=e.Bounds;bool selected=e.Index==attempts.SelectedIndex;
        using(var fill=new SolidBrush(selected?Color.FromArgb(218,234,247):Paper))e.Graphics.FillRectangle(fill,box);
        if(selected)using(var marker=new SolidBrush(Accent))e.Graphics.FillRectangle(marker,box.Left,box.Top,4,box.Height);
        var run=project.Runs[e.Index];
        string v=new[]{run.Sequence.Verdict,run.Tracking.Verdict}.OrderBy(x=>x=="FAIL"?0:x=="PASS"?2:1).First();
        TextRenderer.DrawText(e.Graphics,project.Items[e.Index].Name,Font,new Rectangle(17,box.Top+8,box.Width-24,23),Navy,TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        using(var small=new Font("Segoe UI",9)){
            TextRenderer.DrawText(e.Graphics,e.Index==0?"Original":"Retest "+e.Index,small,new Point(17,box.Top+35),Slate);
            TextRenderer.DrawText(e.Graphics,v,small,new Rectangle(92,box.Top+35,box.Width-106,21),Tone(v),TextFormatFlags.Right);
        }
        if((e.State&DrawItemState.Focus)!=0 && attempts.Focused)e.DrawFocusRectangle();
    }
    static string AtDeadline(Run r){
        double t=r.Samples.First(a=>a.Start).Time+r.Rule.Deadline;
        var s=r.Samples.FirstOrDefault(a=>Math.Abs(a.Time-t)<.00001);
        return s==null?"no sample":s.Measured.ToString("G6")+" rpm";
    }
    void RefreshReview(){
        if(project==null)return;
        Run r=project.Runs[index],original=project.Runs[0];
        info.Text=r.Rule.Label()+"      •      "+project.Items[index].Name+"      •      "+r.Samples.Count+" samples      •      100 ms interval";
        sequence.Text="Start permissive      ·      "+r.Sequence.Verdict;
        tracking.Text="Speed tracking      ·      "+r.Tracking.Verdict;
        sequence.ForeColor=Tone(r.Sequence.Verdict);tracking.ForeColor=Tone(r.Tracking.Verdict);
        sequence.FlatAppearance.BorderColor=tracking.FlatAppearance.BorderColor=Blue;
            sequence.FlatAppearance.BorderSize=tracking.FlatAppearance.BorderSize=0;
        tracking.BackColor=speed?Color.FromArgb(231,241,249):Color.White;
        sequence.BackColor=speed?Color.White:Color.FromArgb(231,241,249);
        main.Invalidate();
        var c=speed?r.Tracking:r.Sequence;var sample=r.Samples[c.Index];
        context.Text=(speed?r.Rule.Tracking():r.Rule.Sequence())+"     /     "+(index==0?"Original":("Original "+(speed?original.Tracking:original.Sequence).Verdict+"   →   Retest "+index+" "+c.Verdict));
        if(speed){
            double target=r.Samples.First(a=>a.Start).Target;
            context.Text+="\r\nAt deadline:  "+AtDeadline(r)+"   /   Target "+target.ToString("G6")+" rpm";
            if(index!=0)context.Text+=target==original.Samples.First(a=>a.Start).Target
                ?"   /   Original "+AtDeadline(original):"   /   Different target: compare with caution";
        }
        details.Text=String.Format("Source row {0}   /   {1:g} ms   /   {2:g} rpm   /   Ready {3}   /   Start {4}     •     SHA-256  {5}…\r\n{6}",sample.Row,sample.Time,sample.Measured,sample.Ready?1:0,sample.Start?1:0,r.Hash.Substring(0,14),c.Reason);
        tabs[0].Text="Source data";chart.ShowRun(r,original,speed,c.Index);
        grid.RowCount=r.Samples.Count;
        grid.CurrentCell=grid.Rows[c.Index].Cells[0];
        grid.FirstDisplayedScrollingRowIndex=Math.Max(0,c.Index-2);
        grid.Invalidate();chart.Inspect(c.Index);
        details.Text+=Environment.NewLine+Environment.NewLine+"SHA-256   "+r.Hash;
        if(page==2)Page(0);
    }
}

public sealed class ReviewPlot:Control {
    Run current,baseline;
    bool alternate,drag;
    public bool Original {get{return alternate && speed;}}
    public Run Source {get{return Original?baseline:current;}}
    int at;
    bool speed;
    public ReviewPlot(){Cursor=Cursors.Cross;DoubleBuffered=true;BackColor=Color.White;}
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
    protected override void OnResize(EventArgs e){base.OnResize(e);Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        if(current==null)return;
        var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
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
        Func<double,float> x=t=>78+(float)((t-min)/(max-min))*(Width-119);
        Func<double,float> y=v=>52+(float)((high-v)/(high-low))*(Height-98);
        using(var active=new Pen(Color.FromArgb(0,119,110),3))
        using(var other=new Pen(Color.FromArgb(192,93,38),2))
        using(var guide=new Pen(Color.FromArgb(66,85,183),1))
        using(var grid=new Pen(Color.FromArgb(223,230,238)))
        using(var band=new SolidBrush(Color.FromArgb(220,244,239))){
            other.DashStyle=guide.DashStyle=System.Drawing.Drawing2D.DashStyle.Dash;
            g.FillRectangle(alternate?Brushes.Linen:Brushes.AliceBlue,alternate?181:10,5,164,34);
            g.DrawLine(active,20,23,48,23);g.DrawString(speed?"Selected rpm":"Ready",Font,Brushes.DarkSlateGray,54,12);
            if(!speed || current!=baseline){
                g.DrawLine(other,191,23,222,23);g.DrawString(speed?"Original rpm":"Start",Font,Brushes.DarkSlateGray,230,12);
            }
            var cursor=Source.Samples[at];g.DrawString(String.Format("Row {0}    {1:g6} ms from start    {2:g5} rpm",cursor.Row,focus,cursor.Measured),Font,Brushes.DarkSlateGray,353,12);
            if(Width>830 && speed){g.FillRectangle(band,Width-180,15,26,13);g.DrawString("Target ±"+current.Rule.Band+"%",Font,Brushes.SlateGray,Width-145,12);}
            if(speed)g.FillRectangle(band,x(0),y(target*(1+(double)current.Rule.Band/100)),x(max)-x(0),y(target*(1-(double)current.Rule.Band/100))-y(target*(1+(double)current.Rule.Band/100)));
            for(int i=0;i<=4;i++){
                double v=low+i*(high-low)/4;
                if(!speed){if(i>3)break;v=i;}
                g.DrawLine(grid,x(min),y(v),x(max),y(v));g.DrawString(speed?v.ToString("G4"):(i>=2?"Ready ":"Start ")+(i%2),Font,Brushes.SlateGray,9,y(v)-10);
            }
            for(int tick=0;tick<=5;tick++){
                double i=min==-100 && max==1000 ? tick*200 : min+(max-min)*tick/5;
                g.DrawLine(grid,x(i),52,x(i),Height-46);g.DrawString(i.ToString("G4"),Font,Brushes.SlateGray,x(i)-12,Height-36);
            }
            if(speed){g.DrawLine(guide,x(current.Rule.Deadline),48,x(current.Rule.Deadline),Height-46);if(x(current.Rule.Deadline)<Width-135)g.DrawString("Deadline",Font,Brushes.DarkSlateBlue,x(current.Rule.Deadline)+6,45);if(min==-100 && max==1000 && current.Rule.Deadline%200!=0)g.DrawString(current.Rule.Deadline.ToString(),Font,Brushes.DarkSlateBlue,x(current.Rule.Deadline)-12,Height-36);}
            Action<Run,double,Pen,Func<Sample,double>> trace=(run,edge,pen,value)=>{
                for(int i=1;i<run.Samples.Count;i++){
                    var a=run.Samples[i-1];var b=run.Samples[i];
                    double t=a.Time-edge,u=b.Time-edge;
                    if(t>=max)break;
                    if(u<=min)continue;
                    if(u-t>100.000001){
                        if(run==current && pen==active){
                            float l=x(Math.Max(min,t)),r=x(Math.Min(max,u));
                            using(var gap=new SolidBrush(Color.FromArgb(175,255,220,215)))g.FillRectangle(gap,l,52,r-l,Height-98);
                            g.DrawString("Gap",Font,Brushes.Maroon,l+3,54);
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
            if(focus<=max){g.DrawLine(Pens.SlateGray,px,52,px,Height-46);g.FillEllipse(Brushes.White,px-6,py-6,12,12);g.DrawEllipse(alternate?other:active,px-5,py-5,10,10);}
        }
    }
}
