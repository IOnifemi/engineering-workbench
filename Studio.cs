using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.IO;
using System.Linq;

internal static class Studio {
    internal static readonly Color Ink=Color.FromArgb(16,34,56),Muted=Color.FromArgb(76,96,119),
        Accent=Color.FromArgb(0,112,102),Surface=Color.FromArgb(239,243,248),Line=Color.FromArgb(208,219,227);
    internal static void Style(Button b,bool primary=false){
        b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=primary?0:1;
        b.FlatAppearance.BorderColor=Line;b.Cursor=Cursors.Hand;
        b.BackColor=primary?Accent:Color.White;b.ForeColor=primary?Color.White:Ink;
        b.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(0,91,85):Color.FromArgb(227,240,245);
        b.Font=new Font("Segoe UI",10,primary?FontStyle.Bold:FontStyle.Regular);
        b.EnabledChanged+=delegate{b.BackColor=!b.Enabled?Color.FromArgb(223,230,235):primary?Accent:Color.White;};
    }
    internal static void Empty(Graphics g,Rectangle bounds,string title,string hint){
        int x=bounds.Width/2,y=bounds.Height/2;
        using(var p=new Pen(Accent,2)){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.DrawLines(p,new[]{new Point(x-30,y-25),new Point(x-15,y-25),new Point(x-8,y-40),new Point(x+3,y-14),new Point(x+11,y-30),new Point(x+16,y-25),new Point(x+30,y-25)});
        }
        using(var heading=new Font("Segoe UI",12,FontStyle.Bold))
        using(var body=new Font("Segoe UI",10)){
            TextRenderer.DrawText(g,title,heading,new Rectangle(0,y,bounds.Width,28),Ink,TextFormatFlags.HorizontalCenter);
            TextRenderer.DrawText(g,hint,body,new Rectangle(0,y+30,bounds.Width,30),Muted,TextFormatFlags.HorizontalCenter);
        }
    }
}

public partial class ReviewWindow {
    Button[] routes;
    Panel home;
    Label resume,liveState;
    Workbench drive;
    MotorWindow encoder;
    AcquisitionWindow capture;
    int route=1;
    public int ActivePage {get{return route;}}
    void BuildShell(){
        string[] names={"Home","Review","Drive viewer","Encoder analysis","Acquisition","Projects","Tests"};
        int[] widths={65,73,107,135,101,84,65};
        routes=new Button[names.Length];
        int x=185;
        for(int i=0;i<names.Length;i++){
            int n=i;
            Button b=routes[i]=Cmd(header,names[i],x,0,widths[i],()=>Navigate(n));
            b.Height=52;b.Font=new Font("Segoe UI",10);
            b.FlatAppearance.MouseOverBackColor=Color.FromArgb(46,66,87);
            b.Paint+=delegate(object s,PaintEventArgs e){
                if(route==n)using(var pen=new Pen(Color.FromArgb(91,223,196),4))e.Graphics.DrawLine(pen,0,51,b.Width,51);
            };
            x+=widths[i];
        }
        liveState=Caption(header,"",822,0,165,52,9,Color.Aquamarine,true);
        home=Put(this,new Panel{BackColor=Studio.Surface},0,52,ClientSize.Width,ClientSize.Height-52);
        home.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
        BuildOverview();
        CreateProjects();CreateDesk();
        Resize+=delegate{LayoutShell();};
        LayoutShell();
    }
    void LayoutShell(){
        if(routes==null)return;
        if(ClientSize.Width<800 || ClientSize.Height<440)return;
        foreach(Form f in new Form[]{drive,encoder,capture})if(f!=null)f.SetBounds(0,52,ClientSize.Width,ClientSize.Height-52);
        liveState.Width=Math.Max(10,ClientSize.Width-930);
    }
    T Embed<T>(T tool) where T:Form{
        tool.TopLevel=false;tool.MinimumSize=Size.Empty;tool.FormBorderStyle=FormBorderStyle.None;
        Controls.Add(tool);tool.SetBounds(0,52,ClientSize.Width,ClientSize.Height-52);
        return tool;
    }
    public void Navigate(int next){
        if(next<0 || next>6)return;
        if(next==2 && drive==null){
            drive=Embed(new Workbench());
            if(project!=null)drive.ShowRecording(project.Runs[index],project.Items[index].Name);
        }
        if(next==3 && encoder==null)encoder=Embed(new MotorWindow());
        if(next==4 && capture==null){
            capture=Embed(new AcquisitionWindow());
            capture.ActivityChanged+=delegate{liveState.Text=capture.RecordingActive?"●  Recording":capture.HasRecording?"●  Unsaved capture":"";};
        }
        if(next>=5 && project==null){MessageBox.Show(this,"Open a project or import a log first.");return;}
        if(next==5)RefreshProjects();
        projects.Visible=next==5;
        if(next==6)RefreshDesk();
        desk.Visible=next==6;
        route=next;
        SuspendLayout();
        for(int i=0;i<routes.Length;i++){
            routes[i].BackColor=i==next?Color.FromArgb(43,65,86):Navy;
            routes[i].ForeColor=i==next?Color.White:Color.FromArgb(198,213,228);
            routes[i].Invalidate();
        }
        resume.Text=project==null?"No project loaded":project.Title+(dirty?"   •   Unsaved changes":"");
        if(next==0)UpdateOverview();
        home.Visible=next==0;left.Visible=main.Visible=next==1;
        Form[] views={drive,encoder,capture};
        for(int i=0;i<views.Length;i++)if(views[i]!=null)views[i].Visible=next==i+2;
        Text=routes[next].Text+"   |   Engineering Workbench";
        ResumeLayout();
    }
    DataGridView overviewRuns;
    Label summaryLine,overviewInfo;
    Panel counters;
    CheckBox attention;
    void BuildOverview(){
        int w=home.Width;
        resume=Caption(home,"",26,14,w-510,43,17,Navy,true);resume.Anchor=Stretch;
        overviewInfo=Caption(home,"",28,59,w-510,26,10,Slate);overviewInfo.Anchor=Stretch;
        var open=Cmd(home,"Open project",w-462,24,135,OpenProject);
        var import=Cmd(home,"Import log",w-316,24,125,()=>Import(true));
        var review=Cmd(home,"Continue review",w-180,24,154,()=>Navigate(1),true);
        foreach(var b in new[]{open,import,review}){b.Anchor=RightTop;Studio.Style(b,b==review);}
        counters=Put(home,new Panel{BackColor=Color.White},26,105,w-52,111);counters.Anchor=Stretch;
        counters.Paint+=delegate(object sender,PaintEventArgs args){PaintCounts(args.Graphics,counters);};
        counters.SizeChanged+=delegate{counters.Invalidate();};
        var card=Put(home,new Panel{BackColor=Color.White},26,237,w-404,home.Height-263);
        card.Anchor=Stretch|AnchorStyles.Bottom;
        Caption(card,"Recording history",20,13,350,33,14,Navy,true);
        summaryLine=Caption(card,"",21,49,card.Width-42,26,10,Slate);summaryLine.Anchor=Stretch;
        attention=Put(card,new CheckBox{Text="Needs attention",ForeColor=Slate,AutoSize=true,Cursor=Cursors.Hand},card.Width-165,20,150,25);
        attention.Anchor=RightTop;
        attention.CheckedChanged+=delegate{UpdateOverview();};
        overviewRuns=Table(card,90,card.Height-100,false);
        foreach(string name in new[]{"RECORDING","ATTEMPT","START","SPEED"})
            overviewRuns.Columns.Add(new DataGridViewTextBoxColumn{HeaderText=name,SortMode=DataGridViewColumnSortMode.NotSortable,FillWeight=name=="RECORDING"?125:85});
        overviewRuns.CellDoubleClick+=delegate(object s,DataGridViewCellEventArgs e){
            if(e.RowIndex>=0){attempts.SelectedIndex=(int)overviewRuns.Rows[e.RowIndex].Tag;Navigate(1);}
        };
        overviewRuns.KeyDown+=delegate(object s,KeyEventArgs e){
            if(e.KeyCode==Keys.Enter && overviewRuns.CurrentRow!=null){e.Handled=true;attempts.SelectedIndex=(int)overviewRuns.CurrentRow.Tag;Navigate(1);}
        };
        var rail=Put(home,new Panel{BackColor=Color.White},w-357,237,331,home.Height-263);
        rail.Anchor=RightTop|AnchorStyles.Bottom;
        Caption(rail,"Project tools",20,13,265,34,14,Navy,true);
        string[] labels={"Test execution","Project registers","Issue register","Drive viewer","Encoder analysis","Acquisition"};
        Action[] go={()=>Navigate(6),()=>Navigate(5),ShowIssues,()=>Navigate(2),()=>Navigate(3),()=>Navigate(4)};
        for(int i=0;i<labels.Length;i++){
            var b=Nav(rail,labels[i],go[i]);b.SetBounds(11,58+47*i,309,45);
            int glyph=i;
            b.Padding=new Padding(42,0,0,0);
            b.Paint+=delegate(object sender,PaintEventArgs e){
                DrawTool(e.Graphics,glyph);
                using(var pen=new Pen(Slate,1.5f))e.Graphics.DrawLines(pen,new[]{new Point(284,17),new Point(289,22),new Point(284,27)});
                e.Graphics.DrawLine(Pens.Gainsboro,13,44,292,44);
            };
        }
        var demo=Nav(rail,"Load example",delegate{if(Discard()){LoadProject(ReviewProject.Example(),1);Navigate(0);}});
        demo.SetBounds(11,348,309,41);demo.ForeColor=Teal;
    }
    static void DrawTool(Graphics g,int id){
        var state=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TranslateTransform(13,13);
        using(var p=new Pen(Teal,1.65f)){
            p.LineJoin=LineJoin.Round;
            if(id==0){g.DrawEllipse(p,1,1,17,17);g.DrawLines(p,new[]{new Point(6,9),new Point(9,12),new Point(14,6)});}
            if(id==1){g.DrawRectangle(p,1,2,17,15);g.DrawLine(p,1,7,18,7);g.DrawLine(p,7,7,7,17);}
            if(id==2){g.DrawEllipse(p,1,1,17,17);g.DrawLine(p,9,5,9,11);g.DrawLine(p,9,13,9,15);}
            if(id==3){g.DrawRectangle(p,0,2,19,15);g.DrawLines(p,new[]{new Point(2,11),new Point(6,11),new Point(9,6),new Point(12,13),new Point(16,8)});}
            if(id==4){g.DrawEllipse(p,1,1,17,17);g.DrawEllipse(p,7,7,5,5);g.DrawLine(p,10,1,10,5);}
            if(id==5)g.DrawLines(p,new[]{new Point(0,15),new Point(4,15),new Point(4,4),new Point(10,4),new Point(10,15),new Point(16,15),new Point(16,4),new Point(20,4)});
        }
        g.Restore(state);
    }
    void UpdateOverview(){
        counters.Invalidate();overviewRuns.Rows.Clear();
        if(project==null)return;
        overviewInfo.Text=project.Rule.Label()+"    /    Asset under test   "+(project.Register.TestAsset==""?"Unassigned":project.Register.TestAsset);
        summaryLine.Text="Double-click a recording to inspect its signals and findings.";
        for(int i=0;i<project.Runs.Count;i++){
            var r=project.Runs[i];
            if(attention.Checked && r.Sequence.Verdict=="PASS" && r.Tracking.Verdict=="PASS")continue;
            var row=overviewRuns.Rows[overviewRuns.Rows.Add(project.Items[i].Name,i==0?"Original":"Retest "+i,r.Sequence.Verdict,r.Tracking.Verdict)];
            row.Tag=i;
            foreach(int j in new[]{2,3})row.Cells[j].Style.ForeColor=row.Cells[j].Style.SelectionForeColor=Tone(row.Cells[j].Value.ToString());
        }
        foreach(DataGridViewRow row in overviewRuns.Rows)if((int)row.Tag==index)overviewRuns.CurrentCell=row.Cells[0];
        if(attention.Checked)summaryLine.Text=overviewRuns.Rows.Count==0?"All recorded checks passed.":"Showing failed or inconclusive recordings.";
        if(overviewRuns.CurrentRow!=null)overviewRuns.CurrentRow.Selected=true;
    }
    void PaintCounts(Graphics g,Panel panel){
        if(project==null)return;
        var checks=project.Runs.SelectMany(r=>new[]{r.Sequence,r.Tracking}).ToList();
        string[] labels={"RECORDINGS","CHECKS PASSED","FAILED","INCONCLUSIVE","OPEN ISSUES","SIGNED RUNS"};
        int[] values={project.Runs.Count,checks.Count(c=>c.Verdict=="PASS"),checks.Count(c=>c.Verdict=="FAIL"),checks.Count(c=>c.Verdict=="INCONCLUSIVE"),project.OpenCount(),project.Executions.Count};
        Color[] colors={Navy,Teal,Color.Firebrick,Color.FromArgb(150,90,9),Navy,Navy};
        using(var small=new Font("Segoe UI Semibold",9))
        using(var large=new Font("Segoe UI Semibold",22))
        using(var pen=new Pen(Studio.Line))
        for(int i=0;i<labels.Length;i++){
            int x=i*panel.Width/labels.Length;
            if(i>0)g.DrawLine(pen,x,23,x,87);
            TextRenderer.DrawText(g,labels[i],small,new Point(x+18,20),Slate);
            TextRenderer.DrawText(g,values[i].ToString(),large,new Point(x+15,44),values[i]==0?Slate:colors[i]);
        }
    }
}
