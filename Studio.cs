using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.IO;

internal static class Studio {
    internal static readonly Color Ink=Color.FromArgb(22,37,57),Muted=Color.FromArgb(76,96,119),
        Accent=Color.FromArgb(0,112,102),Surface=Color.FromArgb(241,245,248),Line=Color.FromArgb(208,219,227);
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
        string[] names={"Home","Review","Drive viewer","Encoder analysis","Acquisition","Projects"};
        int[] widths={78,86,120,144,112,96};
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
        liveState=Caption(header,"",831,0,165,52,9,Color.Aquamarine,true);
        home=Put(this,new Panel{BackColor=Studio.Surface},0,52,ClientSize.Width,ClientSize.Height-52);
        home.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
        var intro=Put(home,new SignalBanner(),32,28,home.Width-64,238);
        intro.Anchor=AnchorStyles.Top|AnchorStyles.Right|AnchorStyles.Left;
        var actions=Put(home,new Panel{BackColor=Color.White},32,287,home.Width-64,home.Height-317);
        actions.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
        Caption(actions,"Project workspace",26,14,400,38,14,Navy,true);
        resume=Caption(actions,"",27,56,550,30,10,Slate);
        string[] labels={"Continue review","Open project","Import log","Load example"};
        string[] desc={"Return to your current run and findings","Restore a local .ewp project","Map a CSV, TSV or delimited text recording","Explore a synthetic pump acceptance test"};
        Action[] commands={delegate{Navigate(1);},OpenProject,()=>Import(true),delegate{if(Discard()){LoadProject(ReviewProject.Example(),1);Navigate(1);}}};
        for(int i=0;i<4;i++){
            int y=98+i*53;
            var b=Cmd(actions,labels[i],26,y,185,commands[i],i==0);Studio.Style(b,i==0);
            Caption(actions,desc[i],228,y,370,38,9,Slate);
        }
        var shortcuts=Put(actions,new Panel{BackColor=Color.White},actions.Width-336,13,320,298);
        shortcuts.Anchor=AnchorStyles.Top|AnchorStyles.Right;
        shortcuts.Paint+=delegate(object s,PaintEventArgs e){e.Graphics.DrawLine(Pens.Gainsboro,0,12,0,278);};
        Caption(shortcuts,"Engineering tools",24,0,274,40,14,Navy,true);
        string[] hints={"Inspect signals and check timing","Fit a motor model from CSV data","Replay a log or capture serial data"};
        for(int i=0;i<3;i++){
            int n=i+2,y=48+i*78;
            var b=Nav(shortcuts,names[n]+"     →",()=>Navigate(n));b.Location=new Point(17,y);
            b.Width=275;b.ForeColor=Accent;
            Caption(shortcuts,hints[i],30,y+36,284,27,9,Slate);
        }
        CreateProjects();
        Resize+=delegate{LayoutShell();};
        LayoutShell();
    }
    void LayoutShell(){
        if(routes==null)return;
        if(ClientSize.Width<800 || ClientSize.Height<440)return;
        foreach(Form f in new Form[]{drive,encoder,capture})if(f!=null)f.SetBounds(0,52,ClientSize.Width,ClientSize.Height-52);
        liveState.Width=Math.Max(10,ClientSize.Width-948);
    }
    T Embed<T>(T tool) where T:Form{
        tool.TopLevel=false;tool.MinimumSize=Size.Empty;tool.FormBorderStyle=FormBorderStyle.None;
        Controls.Add(tool);tool.SetBounds(0,52,ClientSize.Width,ClientSize.Height-52);
        return tool;
    }
    public void Navigate(int next){
        if(next<0 || next>5)return;
        if(next==2 && drive==null){
            drive=Embed(new Workbench());
            if(project!=null)drive.ShowRecording(project.Runs[index],project.Items[index].Name);
        }
        if(next==3 && encoder==null)encoder=Embed(new MotorWindow());
        if(next==4 && capture==null){
            capture=Embed(new AcquisitionWindow());
            capture.ActivityChanged+=delegate{liveState.Text=capture.RecordingActive?"●  Recording":capture.HasRecording?"●  Unsaved capture":"";};
        }
        if(next==5 && project==null){MessageBox.Show(this,"Open a project or import a log first.");return;}
        if(next==5)RefreshProjects();
        projects.Visible=next==5;
        route=next;
        SuspendLayout();
        for(int i=0;i<routes.Length;i++){
            routes[i].BackColor=i==next?Color.FromArgb(43,65,86):Navy;
            routes[i].ForeColor=i==next?Color.White:Color.FromArgb(198,213,228);
            routes[i].Invalidate();
        }
        resume.Text=project==null?"No project loaded":project.Title+(dirty?"   •   Unsaved changes":"");
        home.Visible=next==0;left.Visible=main.Visible=next==1;
        Form[] views={drive,encoder,capture};
        for(int i=0;i<views.Length;i++)if(views[i]!=null)views[i].Visible=next==i+2;
        Text=routes[next].Text+"   |   Engineering Workbench";
        ResumeLayout();
    }
    sealed class SignalBanner:Control{
        public SignalBanner(){DoubleBuffered=true;ResizeRedraw=true;BackColor=Studio.Ink;}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            int x0=Width/2+12,w=Width-x0-32;
            using(var line=new Pen(Color.FromArgb(42,62,83)))
            using(var trace=new Pen(Color.FromArgb(86,222,196),2.6f))
            using(var refLine=new Pen(Color.FromArgb(151,179,207),1.5f)){
                for(int i=0;i<=12;i++)g.DrawLine(line,x0+i*w/12,30,x0+i*w/12,202);
                for(int y=32;y<=202;y+=34)g.DrawLine(line,x0,y,x0+w,y);
                refLine.DashStyle=DashStyle.Dash;
                g.DrawLines(refLine,new[]{new Point(x0,184),new Point(x0+w/9,184),new Point(x0+w/9,82),new Point(x0+w,82)});
                var points=new PointF[w+1];
                for(int i=0;i<=w;i++){
                    double t=Math.Max(0,(i-w/9.0)/w);
                    points[i]=new PointF(x0+i,82+(float)(102*Math.Exp(-6*t)*(Math.Cos(22*t)+6.0/22*Math.Sin(22*t))));
                }
                g.DrawLines(trace,points);
                int k=(int)(w*.254);g.FillEllipse(Brushes.White,points[k].X-4,points[k].Y-4,8,8);
            }
            using(var eyebrow=new Font("Segoe UI",9,FontStyle.Bold))
            using(var heading=new Font("Segoe UI",23,FontStyle.Bold))
            using(var body=new Font("Segoe UI",11))
            using(var mint=new SolidBrush(Color.FromArgb(105,226,201))){
                g.DrawString("ENGINEERING WORKBENCH",eyebrow,mint,30,39);
                g.DrawString("Test & measurement",heading,Brushes.White,27,74);
                g.DrawString("Review acceptance runs, compare signals\nand prepare evidence for your customer.",body,Brushes.LightSteelBlue,30,142);
            }
        }
    }
}
