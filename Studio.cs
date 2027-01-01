using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

// Application shell: sidebar navigation, top bar, routing and the Home page.
public partial class ReviewWindow {
    static readonly string[] Pages={"Home","Review","Drive viewer","Encoder analysis","Acquisition","Projects","Tests","Control","Python"};
    static readonly string[] Glyphs={"\uE80F","\uE9D9","\uE9D2","\uE9F5","\uE7C8","\uE8B7","\uE9D5","\uE713","\uE943"};
    const int TopBar=44;
    Panel home,sidebar,header;
    StudioButton[] sideLinks;
    StudioButton collapse,search,save,fileButton,append;
    Label resume,liveState,breadcrumb,crumb,status,history;
    Workbench drive;
    MotorWindow encoder;
    AcquisitionWindow capture;
    PythonWindow python;
    readonly ToolTip tips=new ToolTip{InitialDelay=350};
    bool narrow;
    int route=1;
    public int ActivePage {get{return route;}}
    int Inset {get{return narrow?52:224;}}

    void BuildSidebar(){
        sidebar=Put(this,new StudioPanel{BackColor=Studio.Side},0,0,224,ClientSize.Height);
        Bitmap mark;
        using(var stream=typeof(ReviewWindow).Assembly.GetManifestResourceStream("Mark.png"))
        using(var source=new Bitmap(stream))mark=new Bitmap(source);
        sidebar.Disposed+=delegate{mark.Dispose();tips.Dispose();};
        sidebar.Paint+=delegate(object s,PaintEventArgs e){
            var g=e.Graphics;
            g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(mark,narrow?15:14,11,22,22);
            using(var p=new Pen(Studio.Line)){
                g.DrawLine(p,sidebar.Width-1,0,sidebar.Width-1,sidebar.Height);
                if(!narrow)g.DrawLine(p,0,history.Top-9,sidebar.Width,history.Top-9);
            }
            if(narrow)return;
            Studio.Text(g,"Workbench",Studio.Heading,44,12,Studio.Ink);
            Studio.Text(g,"Engineering",Studio.Small,new Rectangle(18,NavTop+4*32+8,150,20),Studio.Faint);
        };
        search=Put(sidebar,new StudioButton{Text="Search",Glyph="\uE721",Detail="Ctrl K",TextAlign=ContentAlignment.MiddleLeft,AccessibleName="Search and commands"},10,48,204,32);
        search.ForeColor=Studio.Muted;search.Click+=delegate{Guard(QuickSwitch);};
        sideLinks=new StudioButton[Pages.Length];
        int[] order={0,1,5,6,2,3,4,7,8};
        for(int i=0;i<order.Length;i++){
            int k=order[i];
            var b=sideLinks[k]=Nav(sidebar,Pages[k],()=>Navigate(k));
            b.Glyph=Glyphs[k];b.Tag=i;b.Height=30;
            b.MouseEnter+=delegate{b.Detail=narrow?"":"Ctrl "+(k+1);};b.MouseLeave+=delegate{b.Detail="";};
            tips.SetToolTip(b,Pages[k]+"  (Ctrl+"+(k+1)+")");
        }
        history=Caption(sidebar,"Recordings",18,0,130,24,Studio.Small,Studio.Muted);
        append=Put(sidebar,new StudioButton{Kind=ButtonKind.Ghost,Glyph="\uE710",AccessibleName="Add retest"},184,0,28,26);
        append.Click+=delegate{Guard(()=>Import(false));};
        tips.SetToolTip(append,"Add retest");
        attempts=Put(sidebar,new StudioListBox{BackColor=Studio.Side,AccessibleName="Run history"},10,0,204,100);
        attempts.Row=PaintItem;
        attempts.SelectedIndexChanged+=delegate{if(attempts.SelectedIndex>=0){index=attempts.SelectedIndex;RefreshReview();}};
        attempts.MouseUp+=delegate(object s,MouseEventArgs e){
            int i=attempts.IndexFromPoint(e.Location);
            if(e.Button==MouseButtons.Left && i>=0 && i<attempts.Items.Count && attempts.GetItemRectangle(i).Contains(e.Location))Guard(OpenRecording);
        };
        attempts.KeyDown+=delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.Handled=true;Guard(OpenRecording);}};
    }
    const int NavTop=92;
    // Opens the selected recording in the current tool when that tool can use it, otherwise in Review.
    void OpenRecording(){
        if(project==null || attempts.SelectedIndex<0)return;
        if(route==2){drive.ShowRecording(project.Runs[index],project.Items[index].Name);return;}
        if(route==8)return;
        if(route==6 && journal.SelectedIndex<=0 && sources.Items.Count>index){sources.SelectedIndex=index;return;}
        Navigate(1);
    }
    void BuildTopBar(){
        header=Put(this,new StudioPanel(),224,0,ClientSize.Width-224,TopBar);
        header.Paint+=delegate(object s,PaintEventArgs e){
            using(var p=new Pen(Studio.Line))e.Graphics.DrawLine(p,0,TopBar-1,header.Width,TopBar-1);
            Studio.Text(e.Graphics,"\uE76C",Studio.IconsSmall,new Rectangle(breadcrumb.Right+5,0,12,TopBar-1),Studio.Faint);
        };
        collapse=Put(header,new StudioButton{Kind=ButtonKind.Ghost,Glyph="\uE700",AccessibleName="Toggle sidebar"},8,7,30,30);
        collapse.Click+=delegate{ToggleSidebar();};tips.SetToolTip(collapse,"Toggle sidebar  (Ctrl+B)");
        breadcrumb=Caption(header,"",48,0,200,TopBar-1,Studio.Body,Studio.Muted);
        crumb=Caption(header,"",250,0,200,TopBar-1,Studio.Strong,Studio.Ink);
        liveState=Caption(header,"",0,0,10,TopBar-1,Studio.Small,Studio.Red);
        status=Caption(header,"",0,0,10,TopBar-1,Studio.Small,Studio.Muted);status.TextAlign=ContentAlignment.MiddleRight;
        status.TextChanged+=delegate{LayoutTop();};liveState.TextChanged+=delegate{LayoutTop();};
        save=Put(header,new StudioButton{Text="Save",Glyph="\uE74E"},0,7,80,30);
        save.Click+=delegate{Guard(SaveActive);};tips.SetToolTip(save,"Save project  (Ctrl+S)");
        fileButton=Put(header,new StudioButton{Text="File",Kind=ButtonKind.Ghost,Glyph="\uE8A5",AccessibleName="File menu"},0,7,80,30);
        fileButton.Click+=delegate{Guard(ShowFile);};tips.SetToolTip(fileButton,"File menu  (Alt+F)");
    }
    void LayoutTop(){
        if(header==null || fileButton==null)return;
        int right=Studio.Actions(header.Width-14,6,fileButton,save)-4;
        int room=right-460;
        int w=Math.Max(10,Math.Min(Math.Max(120,room),Studio.Width(status.Text,status.Font)+12));
        status.SetBounds(right-w,0,w,TopBar-1);right-=w+12;
        int live=liveState.Text==""?0:Studio.Width(liveState.Text,liveState.Font)+12;
        liveState.SetBounds(right-live,0,Math.Max(1,live),TopBar-1);right-=live+10;
        int page=Studio.Width(crumb.Text,crumb.Font)+12;
        breadcrumb.Width=Math.Max(40,Math.Min(right-48-page-24,Studio.Width(breadcrumb.Text,breadcrumb.Font)+8));
        crumb.SetBounds(breadcrumb.Right+20,0,page,TopBar-1);
        header.Invalidate();
    }
    void ToggleSidebar(){narrow=!narrow;LayoutShell();}
    void BuildShell(){
        BuildSidebar();BuildTopBar();
        home=Put(this,new StudioPanel(),Inset,TopBar,ClientSize.Width-Inset,ClientSize.Height-TopBar);
        BuildReview();BuildOverview();CreateProjects();CreateDesk();BuildRoom();
        Resize+=delegate{LayoutShell();};
        LayoutShell();
    }
    void LayoutShell(){
        if(room==null || ClientSize.Width<600 || ClientSize.Height<400)return;
        int h=ClientSize.Height,w=ClientSize.Width-Inset;
        SuspendLayout();
        sidebar.SetBounds(0,0,Inset,h);header.SetBounds(Inset,0,w,TopBar);
        search.SetBounds(narrow?9:10,48,narrow?34:204,32);
        search.Detail=narrow?"":"Ctrl K";
        foreach(var b in sideLinks){
            int i=(int)b.Tag;
            b.SetBounds(narrow?9:10,NavTop+i*32+(i>=4?30:0),narrow?34:204,30);
        }
        history.Visible=append.Visible=attempts.Visible=!narrow;
        history.Top=NavTop+Pages.Length*32+30+18;append.Top=history.Top-1;
        attempts.SetBounds(10,history.Bottom+6,204,Math.Max(64,h-history.Bottom-16));
        foreach(Control f in new Control[]{drive,encoder,capture,home,main,projects,desk,room,python})if(f!=null)f.SetBounds(Inset,TopBar,w,h-TopBar);
        LayoutTop();Arrange();ArrangeHome();
        ResumeLayout();sidebar.Invalidate();
    }
    T Embed<T>(T tool) where T:Form{
        tool.TopLevel=false;tool.MinimumSize=Size.Empty;tool.FormBorderStyle=FormBorderStyle.None;
        Controls.Add(tool);tool.SetBounds(Inset,TopBar,ClientSize.Width-Inset,ClientSize.Height-TopBar);
        return tool;
    }
    public void Navigate(int next){
        if(next<0 || next>=Pages.Length)return;
        if(next>=5 && next<=6 && project==null){Studio.Tell(this,"Open a project or import a log first.","No project loaded");return;}
        if(next==2){
            if(drive==null)drive=Embed(new Workbench());
            // Follow the active recording unless the viewer holds a separately opened file.
            if(project!=null && !drive.External && !drive.Shows(project.Runs[index]))drive.ShowRecording(project.Runs[index],project.Items[index].Name);
        }
        if(next==3 && encoder==null)encoder=Embed(new MotorWindow());
        if(next==4)EnsureCapture();
        if(next==8){if(python==null)python=Embed(new PythonWindow());ShareRecordings();}
        route=next;
        SuspendLayout();
        if(next==5)RefreshProjects();
        if(next==6)RefreshDesk();
        if(next==7 && monitoring)MonitorData();
        for(int i=0;i<sideLinks.Length;i++)sideLinks[i].Selected=i==next;
        if(next==0)UpdateOverview();
        Control[] views={home,main,drive,encoder,capture,projects,desk,room,python};
        for(int i=0;i<views.Length;i++)if(views[i]!=null)views[i].Visible=i==next;
        ShowPath();
        Text=Pages[next]+"   |   Engineering Workbench";
        ResumeLayout();
    }
    void EnsureCapture(){
        if(capture!=null)return;
        capture=Embed(new AcquisitionWindow{Limits=applied.Copy()});
        capture.ActivityChanged+=delegate{
            bool stale=capture.RecordingActive && capture.Monitor.State==LinkState.Stale;
            liveState.ForeColor=capture.RecordingActive && !stale?Studio.Red:Studio.Gold;
            liveState.Text=stale?"\u25CF  Stale data":capture.RecordingActive?"\u25CF  Recording":capture.HasRecording?"\u25CF  Unsaved capture":"";
            CaptureChanged();
        };
    }
    void ShareRecordings(){if(python!=null && project!=null)python.Use(project.Items.Select(x=>x.Name).ToList(),project.Runs,index);}
    void ShowPath(){
        breadcrumb.Text=project==null?"Local workspace":Studio.Tidy(project.Title);
        crumb.Text=Pages[route];LayoutTop();
    }

    // Home
    DataGridView overviewRuns;
    Label summaryLine,overviewInfo,queueCount;
    StatStrip counters;
    StudioCheck attention;
    StudioPanel runCard,queueCard,queue;
    StudioButton[] homeActions;
    void BuildOverview(){
        Studio.HeaderRule(home);
        resume=Caption(home,"",24,14,400,28,Studio.Title,Studio.Ink);
        overviewInfo=Caption(home,"",24,43,400,20,Studio.Small,Studio.Muted);
        homeActions=new[]{Cmd(home,"Import log",0,0,0,()=>Import(true)),Cmd(home,"Open project",0,0,0,OpenProject),Cmd(home,"Continue review",0,0,0,()=>Navigate(1),true)};
        counters=Put(home,new StatStrip(),24,92,800,68);
        runCard=Put(home,new StudioPanel{Framed=true,BackColor=Studio.Card},24,176,400,300);
        Caption(runCard,"Recordings",16,12,110,26,Studio.Heading,Studio.Ink);
        summaryLine=Caption(runCard,"",126,13,200,26,Studio.Small,Studio.Muted);
        attention=Put(runCard,new StudioCheck{Text="Needs attention"},0,11,10,28);attention.Width=attention.Fit();
        attention.CheckedChanged+=delegate{UpdateOverview();};
        overviewRuns=Table(runCard,48,200,false);
        foreach(string name in new[]{"Recording","Attempt","Start permissive","Speed tracking"})
            overviewRuns.Columns.Add(new DataGridViewTextBoxColumn{HeaderText=name,SortMode=DataGridViewColumnSortMode.NotSortable,FillWeight=name=="Recording"?125:95});
        Action<int> open=row=>{attempts.SelectedIndex=(int)overviewRuns.Rows[row].Tag;Navigate(1);};
        overviewRuns.CellDoubleClick+=delegate(object s,DataGridViewCellEventArgs e){if(e.RowIndex>=0)open(e.RowIndex);};
        overviewRuns.KeyDown+=delegate(object s,KeyEventArgs e){
            if(e.KeyCode==Keys.Enter && overviewRuns.CurrentRow!=null){e.Handled=true;open(overviewRuns.CurrentRow.Index);}
        };
        queueCard=Put(home,new StudioPanel{Framed=true,BackColor=Studio.Card},440,176,300,300);
        Caption(queueCard,"Next actions",16,12,140,26,Studio.Heading,Studio.Ink);
        queueCount=Caption(queueCard,"",160,12,100,26,Studio.Small,Studio.Muted);queueCount.TextAlign=ContentAlignment.MiddleRight;
        queue=Put(queueCard,new StudioPanel{BackColor=Studio.Card,AutoScroll=true},6,48,200,200);Native.Dark(queue);
        queue.Paint+=delegate(object s,PaintEventArgs e){
            if(queue.Controls.Count==0)Studio.Empty(e.Graphics,queue.ClientRectangle,"Nothing outstanding","Checks, issues and procedures are up to date.");
        };
    }
    void ArrangeHome(){
        if(queue==null)return;
        int w=home.Width,h=home.Height,side=w>=1000?352:308;
        int left=Studio.Actions(w-24,20,homeActions);
        resume.Width=overviewInfo.Width=left-32;
        counters.SetBounds(24,92,w-48,68);
        int bottom=h-176-24;
        runCard.SetBounds(24,176,w-48-side-16,bottom);queueCard.SetBounds(w-24-side,176,side,bottom);
        attention.Left=runCard.Width-attention.Width-12;
        summaryLine.Width=Math.Max(10,attention.Left-134);
        overviewRuns.SetBounds(1,48,runCard.Width-2,bottom-56);
        queueCount.Left=side-116;
        queue.SetBounds(6,48,side-12,bottom-56);
        foreach(Control c in queue.Controls)c.Width=queue.ClientSize.Width;
    }
    void UpdateOverview(){
        overviewRuns.Rows.Clear();
        if(project==null){resume.Text="No project loaded";counters.Message("Open a project or import a log to begin.");return;}
        resume.Text=Studio.Tidy(project.Title);
        overviewInfo.Text=Studio.Join(project.Rule.Label(),"Asset under test "+(project.Register.TestAsset==""?"unassigned":project.Register.TestAsset));
        var checks=project.Runs.SelectMany(r=>new[]{r.Sequence,r.Tracking}).ToList();
        int pass=checks.Count(c=>c.Verdict=="PASS"),fail=checks.Count(c=>c.Verdict=="FAIL"),unknown=checks.Count-pass-fail,issues=project.OpenCount();
        counters.Set(new[]{"Recordings","Checks passed","Failed","Inconclusive","Open issues","Signed runs"},
            new[]{project.Runs.Count,pass,fail,unknown,issues,project.Executions.Count}.Select(v=>v.ToString()).ToArray(),
            Color.Empty,pass>0?Studio.Green:Studio.Faint,fail>0?Studio.Red:Studio.Faint,unknown>0?Studio.Gold:Studio.Faint,issues>0?Color.Empty:Studio.Faint,project.Executions.Count>0?Color.Empty:Studio.Faint);
        for(int i=0;i<project.Runs.Count;i++){
            var r=project.Runs[i];
            if(attention.Checked && r.Sequence.Verdict=="PASS" && r.Tracking.Verdict=="PASS")continue;
            overviewRuns.Rows[overviewRuns.Rows.Add(project.Items[i].Name,Attempt(i),r.Sequence.Verdict,r.Tracking.Verdict)].Tag=i;
        }
        foreach(DataGridViewRow row in overviewRuns.Rows)if((int)row.Tag==index)overviewRuns.CurrentCell=row.Cells[0];
        if(overviewRuns.CurrentRow!=null)overviewRuns.CurrentRow.Selected=true;
        summaryLine.Text=!attention.Checked?"Double-click to review":overviewRuns.Rows.Count==0?"All checks passed":"Failed or inconclusive only";
        BuildQueue();
    }
    static string Attempt(int i){return i==0?"Original":"Retest "+i;}
    void Review(int run,bool tracking){speed=tracking;attempts.SelectedIndex=run;RefreshReview();Navigate(1);}
    // Derived from project state only. Each entry opens the place where it can be resolved.
    void BuildQueue(){
        var items=new List<StudioButton>();
        Action<string,string,Color,Action> add=(text,detail,tone,go)=>{
            var b=new StudioButton{Kind=ButtonKind.Row,Text=text,Detail=detail,Dot=tone,Height=52};
            b.Click+=delegate{Guard(go);};items.Add(b);
        };
        if(project.Register.TestAsset=="")add("Assign the asset under test","Automated requirements stay unverified",Studio.Gold,()=>{registerPage=0;Navigate(5);});
        var logged=project.Latest().ToList();
        foreach(var issue in logged.Where(x=>x.State!="Closed" || x.Revision!=project.Rule.Revision)){
            int id=issue.Id;
            add("ISS-"+id.ToString("000")+"  "+(issue.Speed?"Speed tracking":"Start permissive"),Studio.Join(project.Status(issue),issue.Owner),Studio.Accent,()=>ShowIssues(id));
        }
        for(int i=0;i<project.Runs.Count;i++)foreach(bool tracking in new[]{false,true}){
            int run=i;bool kind=tracking;
            var c=kind?project.Runs[i].Tracking:project.Runs[i].Sequence;
            if(c.Verdict=="PASS" || logged.Any(x=>x.RunIndex==run && x.Speed==kind))continue;
            add((kind?"Speed tracking":"Start permissive")+" "+(c.Verdict=="FAIL"?"failed":"inconclusive"),
                Studio.Join(project.Items[i].Name,"Row "+project.Runs[i].Samples[c.Index].Row,"No issue recorded"),Studio.Tone(c.Verdict),()=>Review(run,kind));
        }
        for(int i=0;i<project.Procedures.Count;i++){
            var p=project.Procedures[i];int plan=i;
            if(project.Procedures.Any(q=>String.Equals(q.Name,p.Name,StringComparison.OrdinalIgnoreCase) && q.Revision>p.Revision))continue;
            if(project.Executions.Any(e=>e.Plan==plan))continue;
            add("Run "+p.Name,Studio.Join("Revision "+p.Revision,"Not signed off"),Studio.Muted,()=>{Navigate(6);plans.SelectedIndex=plan;});
        }
        queue.SuspendLayout();
        foreach(var old in queue.Controls.Cast<Control>().ToArray())old.Dispose();
        int y=0;
        foreach(var b in items){b.SetBounds(0,y,queue.ClientSize.Width,52);queue.Controls.Add(b);y+=54;}
        queue.ResumeLayout();
        foreach(Control c in queue.Controls)c.Width=queue.ClientSize.Width;
        queueCount.Text=items.Count==0?"":items.Count+" open";queue.Invalidate();
    }
}
