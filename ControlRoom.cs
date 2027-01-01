using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Collections.Generic;

// Offline speed-loop tuning and a read-only monitor of the acquisition stream.
public partial class ReviewWindow {
    StudioPanel room,roomRail,tune,watch;
    Label roomTitle,roomSource,roomNote,modelLabel;
    StatStrip roomStats;
    StudioButton modelTab,monitorTab,exportTrial;
    NumericUpDown kp,ki,kd,sp,limit,load,duty,cpr,high,band;
    StudioCheck manual;
    LoopGraph graph;
    SpeedLoop loop=new SpeedLoop(),reference;
    string modelName="Reference motor";
    Timer monitorClock;
    Recording observed;
    int processed;
    SpeedWatch alarm=new SpeedWatch();
    bool monitoring,loadingLoop;
    NumericUpDown Number(Control area,string text,int y,decimal value,decimal max,int places=0,decimal min=0){
        Caption(area,text,24,y,96,32,Studio.Body,Studio.Muted);
        var f=Studio.Field(area,new StudioNumber{Minimum=min,Maximum=max,DecimalPlaces=places,Increment=places>0?.001m:1,Value=value,
            Font=Studio.Mono,TextAlign=HorizontalAlignment.Right,AccessibleName=text},124,y,116);
        f.ValueChanged+=delegate{if(loadingLoop)return;if(area==watch){observed=null;MonitorData();}else RenderLoop();};
        return f;
    }
    void BuildRoom(){
        room=Put(this,new StudioPanel{Visible=false},Inset,TopBar,900,700);
        Studio.HeaderRule(room);Studio.RailRule(room);
        roomTitle=Caption(room,"",24,14,400,28,Studio.Title,Studio.Ink);
        roomSource=Caption(room,"",24,43,400,20,Studio.Small,Studio.Muted);
        exportTrial=Cmd(room,"Export trial",0,0,0,ExportTrial);
        roomRail=Put(room,new StudioPanel(),0,Studio.HeaderHeight,Studio.RailWidth,600);
        roomRail.Paint+=delegate(object s,PaintEventArgs e){Studio.Box(e.Graphics,new Rectangle(24,16,216,36),8,Studio.Card,Studio.Line);};
        modelTab=Nav(roomRail,"Tune",()=>RoomMode(false),ButtonKind.Segment);modelTab.SetBounds(27,19,104,30);
        monitorTab=Nav(roomRail,"Monitor",()=>RoomMode(true),ButtonKind.Segment);monitorTab.SetBounds(133,19,104,30);
        tune=Put(roomRail,new StudioPanel(),0,62,Studio.RailWidth,520);
        watch=Put(roomRail,new StudioPanel(),0,62,Studio.RailWidth,520);
        modelLabel=Caption(tune,"Motor model",24,2,216,20,Studio.Small,Studio.Muted);
        Cmd(tune,"Use encoder fit",24,26,134,ImportFit);
        Cmd(tune,"Reset",166,26,74,delegate{loop=new SpeedLoop();modelName="Reference motor";reference=null;SyncLoop();});
        Caption(tune,"Operating point",24,68,216,20,Studio.Small,Studio.Muted);
        sp=Number(tune,"Target rpm",92,900,100000,0,1);
        limit=Number(tune,"Limit %",128,85,100,0,1);
        load=Number(tune,"Load step %",164,15,100);
        Caption(tune,"Controller",24,206,216,20,Studio.Small,Studio.Muted);
        kp=Number(tune,"Kp",230,.045m,100,6);
        ki=Number(tune,"Ki / s",266,.23m,1000,6);
        kd=Number(tune,"Kd \u00b7 s",302,0,10,6);
        manual=Put(tune,new StudioCheck{Text="Manual output"},24,342,216,28);
        manual.CheckedChanged+=delegate{if(!loadingLoop)RenderLoop();};
        duty=Number(tune,"Duty %",374,40,100);
        Cmd(tune,"Suggest PI",24,422,104,delegate{reference=loop.Copy();loop=loop.Suggest();SyncLoop();},true);
        Cmd(tune,"Pin current",136,422,104,delegate{reference=loop.Copy();RenderLoop();});
        Caption(watch,"Source",24,2,216,20,Studio.Small,Studio.Muted);
        Cmd(watch,"Open acquisition",24,26,216,()=>Navigate(4),true);
        Caption(watch,"Scaling and alarm",24,74,216,20,Studio.Small,Studio.Muted);
        cpr=Number(watch,"Counts / rev",98,12000,100000000,0,1);
        high=Number(watch,"High rpm",134,1600,1000000,0,1);
        band=Number(watch,"Deadband",170,50,1000000);
        var help=Caption(watch,"Use effective encoder counts per output revolution. The alarm applies to absolute shaft speed.\n\nRead-only display. No commands or trips are sent to the device.",24,214,216,130,Studio.Small,Studio.Muted);
        help.TextAlign=ContentAlignment.TopLeft;
        roomStats=Put(room,new StatStrip(),0,92,500,62);
        graph=Put(room,new LoopGraph(),0,168,500,300);
        roomNote=Caption(room,"",0,0,500,20,Studio.Small,Studio.Muted);
        monitorClock=new Timer{Interval=100};monitorClock.Tick+=delegate{MonitorData();};
        room.VisibleChanged+=delegate{monitorClock.Enabled=room.Visible && monitoring;};
        room.Disposed+=delegate{monitorClock.Dispose();};
        room.Resize+=delegate{ArrangeRoom();};
        RoomMode(false);
    }
    void ArrangeRoom(){
        if(roomNote==null)return;
        int x=Studio.RailWidth+Studio.Gutter,w=room.Width-x-24,h=room.Height;
        int left=Studio.Actions(room.Width-24,20,exportTrial);
        roomTitle.Width=roomSource.Width=left-32;
        roomRail.Height=h-Studio.HeaderHeight;tune.Height=watch.Height=roomRail.Height-62;
        roomStats.SetBounds(x,92,w,62);
        graph.SetBounds(x,168,w,h-168-58);
        roomNote.SetBounds(x+2,h-50,w,36);
    }
    void RoomMode(bool live){
        monitoring=live;tune.Visible=!live;watch.Visible=live;exportTrial.Visible=!live;
        modelTab.Selected=!live;monitorTab.Selected=live;
        monitorClock.Enabled=live && room.Visible;
        if(live){observed=null;MonitorData();}else RenderLoop();
    }
    void ImportFit(){
        var s=encoder==null?null:encoder.CurrentStudy;
        var candidate=loop.Copy();candidate.Use(s);
        modelName="Encoder fit, "+s.TrainingName;loop=candidate;reference=null;RenderLoop();
    }
    void SyncLoop(){
        loadingLoop=true;
        kp.Value=(decimal)loop.P;ki.Value=(decimal)loop.I;kd.Value=(decimal)loop.D;manual.Checked=loop.Manual;
        duty.Value=(decimal)loop.Duty;sp.Value=(decimal)loop.Target;limit.Value=(decimal)loop.Limit;load.Value=(decimal)loop.Load;
        loadingLoop=false;RenderLoop();
    }
    void RenderLoop(){
        loop.P=(double)kp.Value;loop.I=(double)ki.Value;loop.D=(double)kd.Value;
        loop.Manual=manual.Checked;loop.Duty=(double)duty.Value;loop.Target=(double)sp.Value;
        loop.Load=(double)load.Value;loop.Limit=(double)limit.Value;
        duty.Enabled=loop.Manual;kp.Enabled=ki.Enabled=kd.Enabled=!loop.Manual;
        var r=loop.Run();LoopTrial compare=null;
        if(reference!=null){
            var b=loop.Copy();b.P=reference.P;b.I=reference.I;b.D=reference.D;b.Manual=reference.Manual;b.Duty=reference.Duty;compare=b.Run();
        }
        roomTitle.Text="Speed loop";
        roomSource.Text=Studio.Join("Offline model",loop.Manual?"Manual output":"PID control",String.Format("{0:G4} rpm/%",loop.Gain),String.Format("\u03c4 {0:G4} ms",1000*loop.Tau),String.Format("Delay {0:G4} ms",loop.Delay*loop.Dt*1000),String.Format("Sample {0:G4} ms",loop.Dt*1000));
        modelLabel.Text="Motor model: "+modelName;
        bool better=compare!=null && r.Error<compare.Error;
        roomStats.Set(compare==null?new[]{"Tracking error (IAE)","Peak","End error","Limited"}:new[]{"IAE","Pinned IAE","Peak","End error","Limited"},
            compare==null?new[]{r.Error.ToString("F1")+" rpm\u00b7s",r.Peak.ToString("F0")+" rpm",r.FinalError.ToString("F1")+" rpm",r.Limited.ToString("P1")}:
                new[]{r.Error.ToString("F1"),compare.Error.ToString("F1"),r.Peak.ToString("F0")+" rpm",r.FinalError.ToString("F1")+" rpm",r.Limited.ToString("P1")},
            better?Studio.Green:Color.Empty);
        graph.ShowData(r.Speed,r.Output,loop.Dt,loop.Target,compare==null?null:compare.Speed,false);
        bool over=loop.Target>loop.Gain*(loop.Limit-loop.Load);
        roomNote.ForeColor=over?Studio.Gold:Studio.Muted;
        roomNote.Text=(over?"Target exceeds the estimated loaded capacity. ":compare==null?"Pin a controller to compare it under the same conditions. ":better?"Lower tracking error than the pinned controller. ":"Equal or higher tracking error than the pinned controller. ")+"Model only. Verify gains before deployment.";
    }
    void ExportTrial(){
        using(var d=new SaveFileDialog{Filter="Trial CSV|*.csv",FileName="Speed-loop.csv"}){
            if(d.ShowDialog(this)!=DialogResult.OK)return;
            using(var f=new FileStream(d.FileName,FileMode.CreateNew,FileAccess.Write))
            using(var w=new StreamWriter(f))loop.Export(w);
        }
    }
    void MonitorData(){
        roomTitle.Text="Shaft speed monitor";
        var rec=capture==null?null:capture.Session;
        roomSource.Text=rec==null || capture.SourceName==null?"Read only  \u00b7  No recording selected":Studio.Join("Read only",capture.SourceName,capture.RecordingActive?"Acquiring":"Stopped");
        roomNote.ForeColor=Studio.Muted;
        roomNote.Text="Display updates at 10 Hz. Counts and alarm settings are local to this view.";
        if(rec==null || rec.Size<2 || band.Value>=high.Value){
            roomStats.Message(band.Value>=high.Value?"Deadband must be below the alarm threshold.":"Waiting for data. Replay a CSV or connect a verified serial source in Acquisition.");
            graph.Clear();return;
        }
        if(observed!=rec){observed=rec;processed=0;alarm=new SpeedWatch();rpm.Clear();outputs.Clear();}
        var rows=rec.From(processed);
        if(rows.Length<2)return;
        double dt=rows[1].Ms-rows[0].Ms;
        for(int i=1;i<rows.Length;i++){
            rpm.Enqueue(alarm.Update(rows[i-1],rows[i],(double)cpr.Value,(double)high.Value,(double)band.Value));
            outputs.Enqueue(rows[i-1].Duty);
            if(rpm.Count>500){rpm.Dequeue();outputs.Dequeue();}
        }
        processed+=rows.Length-1;
        roomStats.Set(new[]{"Alarm","Speed","Duty","High events","Sequence"},
            new[]{alarm.High?"HIGH":"Normal",rpm.Last().ToString("F1")+" rpm",outputs.Last().ToString("F1")+"%",alarm.Trips.ToString(),rows.Last().Seq.ToString()},
            alarm.High?Studio.Red:Studio.Green);
        graph.ShowData(rpm.ToArray(),outputs.ToArray(),dt/1000,(double)high.Value,null,true);
    }
    readonly Queue<double> rpm=new Queue<double>(),outputs=new Queue<double>();
}
sealed class LoopGraph:Control {
    double[] speed,duty,baseline;
    double dt,level;
    bool live;
    int cursor=-1;
    public LoopGraph(){DoubleBuffered=true;ResizeRedraw=true;BackColor=Studio.Card;}
    public void Clear(){speed=null;Invalidate();}
    public void ShowData(double[] y,double[] u,double step,double target,double[] other,bool monitor){
        speed=y;duty=u;dt=step;level=target;baseline=other;live=monitor;Invalidate();
    }
    protected override void OnMouseMove(MouseEventArgs e){cursor=e.X;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){cursor=-1;Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        g.Clear(Parent.BackColor);Studio.Box(g,ClientRectangle,8,Studio.Card,Studio.Line);
        if(speed==null || speed.Length==0 || Width<180 || Height<180){Studio.Empty(g,ClientRectangle,"No live data","Speed and duty appear here while a recording plays or is acquired.");return;}
        int w=Width-98,h=Height-100,n=speed.Length;
        double lo=Math.Min(live?-level:0,speed.Min()),hi=Math.Max(level,speed.Max());
        if(baseline!=null){lo=Math.Min(lo,baseline.Min());hi=Math.Max(hi,baseline.Max());}
        hi+=(hi-lo)*.04;
        float split=h*.72f;
        Func<int,float> x=i=>70+(float)i*w/Math.Max(1,n-1);
        Func<double,float> y=v=>52+(float)((hi-v)*split/(hi-lo));
        Func<double,float> u=v=>52+h-(float)((v+(live?100:0))*h*.19/(live?200:100));
        Studio.Key(g,new Rectangle(12,9,100,26),Studio.Green,false,"Speed",false);
        Studio.Key(g,new Rectangle(100,9,100,26),Studio.Blue,false,"Duty",false);
        Studio.Key(g,new Rectangle(182,9,110,26),Studio.Gold,true,live?"High limit":"Target",false);
        if(baseline!=null)Studio.Key(g,new Rectangle(278,9,100,26),Studio.Violet,false,"Pinned",false);
        using(var pen=new Pen(Studio.Line)){
            foreach(double v in Studio.Ticks(lo,hi,Math.Max(2,(int)split/48))){
                float b=y(v);g.DrawLine(pen,70,b,70+w,b);
                Studio.Text(g,v.ToString("G5"),Studio.Small,new Rectangle(8,(int)b-9,54,18),Studio.Muted,TextFormatFlags.Right);
            }
            foreach(double t in Studio.Ticks(0,(n-1)*dt,6)){
                float a=70+(float)(t/((n-1)*dt))*w;g.DrawLine(pen,a,52+h,a,56+h);
                Studio.Text(g,t.ToString("G4")+" s",Studio.Small,new Rectangle((int)a-35,58+h,70,18),Studio.Muted,TextFormatFlags.HorizontalCenter);
            }
            g.DrawLine(pen,70,u(0),70+w,u(0));
            Studio.Text(g,"0%",Studio.Small,new Rectangle(8,(int)u(0)-9,54,18),Studio.Muted,TextFormatFlags.Right);
            Studio.Text(g,"100%",Studio.Small,new Rectangle(8,(int)u(100)-9,54,18),Studio.Muted,TextFormatFlags.Right);
            g.DrawLine(pen,70,u(100),70+w,u(100));
            pen.DashStyle=System.Drawing.Drawing2D.DashStyle.Dash;pen.Color=Studio.Gold;
            g.DrawLine(pen,70,y(level),70+w,y(level));
            if(live)g.DrawLine(pen,70,y(-level),70+w,y(-level));
            else{
                pen.Color=Studio.Faint;g.DrawLine(pen,x(n/2),52,x(n/2),52+h);
                Studio.Text(g,"Load applied",Studio.Small,(int)x(n/2)+7,(int)(52+split)-22,Studio.Muted);
            }
        }
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        Action<double[],Func<double,float>,Color,float> trace=(data,scale,c,size)=>{
            using(var pen=new Pen(c,size)){
                var points=new PointF[n];for(int i=0;i<n;i++)points[i]=new PointF(x(i),scale(data[i]));
                if(n>1)g.DrawLines(pen,points);
            }
        };
        if(baseline!=null)trace(baseline,y,Studio.Violet,1.6f);
        trace(duty,u,Studio.Blue,1.6f);trace(speed,y,Studio.Green,2.2f);
        if(cursor>=70 && cursor<=70+w){
            int i=(int)Math.Round((cursor-70.0)*(n-1)/w);
            using(var pen=new Pen(Studio.Muted))g.DrawLine(pen,x(i),52,x(i),52+h);
            using(var b=new SolidBrush(Studio.Green))g.FillEllipse(b,x(i)-4,y(speed[i])-4,8,8);
            Studio.Text(g,String.Format("{0:F3} s  \u00b7  {1:F1} rpm  \u00b7  {2:F1}%",i*dt,speed[i],duty[i]),Studio.Small,new Rectangle(Width-260,9,232,26),Studio.Ink,TextFormatFlags.Right);
        }
    }
}

// Command palette: pages, actions and recordings in one keyboard-first list.
public partial class ReviewWindow {
    sealed class Command {public string Name,Hint,Glyph;public Action Run;}
    List<Command> Commands(){
        var all=new List<Command>();
        for(int i=0;i<Pages.Length;i++){int k=i;all.Add(new Command{Name=Pages[i],Hint="Ctrl "+(i+1),Glyph=Glyphs[i],Run=()=>Navigate(k)});}
        Action<string,string,string,Action> add=(n,h,g,a)=>all.Add(new Command{Name=n,Hint=h,Glyph=g,Run=a});
        add("Import log","Ctrl N","\uE8B5",()=>Import(true));
        add("Open project","Ctrl O","\uE8E5",OpenProject);
        if(project!=null){
            add("Save project","Ctrl S","\uE74E",SaveActive);
            add("Create report","Ctrl E","\uE9F9",CreateReport);
            add("Add retest","","\uE710",()=>Import(false));
            add("Issue register",project.OpenCount()+" open","\uE7BA",()=>ShowIssues(0));
            add("Edit acceptance criteria",project.Rule.Label(),"\uE70F",EditCriteria);
            for(int i=0;i<project.Items.Count;i++){int k=i;add(project.Items[i].Name,Studio.Join("Recording",Attempt(i)),"\uE8A5",()=>{attempts.SelectedIndex=k;OpenRecording();});}
        }
        add("Toggle sidebar","Ctrl B","\uE700",ToggleSidebar);
        add("Recover project","","\uE777",RecoverProject);
        return all;
    }
    void QuickSwitch(){
        Command chosen=null;
        using(var d=new StudioForm{Text="Search and commands",BackColor=Studio.Card,ClientSize=new Size(560,436),FormBorderStyle=FormBorderStyle.None,ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,KeyPreview=true}){
            d.Location=PointToScreen(new Point((ClientSize.Width-560)/2,72));
            d.Paint+=delegate(object s,PaintEventArgs e){
                Studio.Text(e.Graphics,"\uE721",Studio.Icons,new Rectangle(18,0,20,52),Studio.Muted);
                using(var p=new Pen(Studio.Line)){e.Graphics.DrawLine(p,0,52,d.Width,52);e.Graphics.DrawLine(p,0,d.Height-34,d.Width,d.Height-34);}
                using(var p=new Pen(Studio.Border))e.Graphics.DrawRectangle(p,0,0,d.Width-1,d.Height-1);
                Studio.Text(e.Graphics,"\u2191 \u2193 to move    Enter to open    Esc to close",Studio.Small,new Rectangle(18,d.Height-34,500,33),Studio.Faint);
            };
            var box=Put(d,new TextBox{BorderStyle=BorderStyle.None,BackColor=Studio.Card,ForeColor=Studio.Ink,Font=Studio.Heading,AccessibleName="Search"},46,16,496,22);
            Native.Cue(box,"Search pages, commands and recordings");
            var list=Put(d,new StudioListBox{BackColor=Studio.Card,ItemHeight=36,AccessibleName="Results"},8,60,544,334);
            var all=Commands();
            list.Row=(g,r,i,on)=>{
                var c=(Command)list.Items[i];
                int w=Studio.Width(c.Hint,Studio.Small);
                Studio.Text(g,c.Glyph,Studio.Icons,new Rectangle(10,0,20,r.Height),on?Studio.Accent:Studio.Muted);
                Studio.Text(g,c.Name,Studio.Body,new Rectangle(38,0,r.Width-w-60,r.Height),Studio.Ink);
                Studio.Text(g,c.Hint,Studio.Small,new Rectangle(r.Width-w-12,0,w+2,r.Height),Studio.Faint);
            };
            Action search=delegate{
                string find=box.Text.Trim();
                list.BeginUpdate();list.Items.Clear();
                foreach(var c in all.Where(c=>(c.Name+" "+c.Hint).IndexOf(find,StringComparison.OrdinalIgnoreCase)>=0))list.Items.Add(c);
                if(list.Items.Count>0)list.SelectedIndex=0;
                list.EndUpdate();
            };
            Action accept=delegate{if(list.SelectedItem!=null){chosen=(Command)list.SelectedItem;d.DialogResult=DialogResult.OK;}};
            box.TextChanged+=delegate{search();};search();
            d.KeyDown+=delegate(object s,KeyEventArgs e){
                if(e.KeyCode==Keys.Escape)d.DialogResult=DialogResult.Cancel;
                else if(e.KeyCode==Keys.Enter)accept();
                else if(e.KeyCode==Keys.Down && list.SelectedIndex<list.Items.Count-1)list.SelectedIndex++;
                else if(e.KeyCode==Keys.Up && list.SelectedIndex>0)list.SelectedIndex--;
                else if(e.KeyCode!=Keys.Down && e.KeyCode!=Keys.Up)return;
                e.SuppressKeyPress=true;
            };
            list.MouseMove+=delegate(object s,MouseEventArgs e){int i=list.IndexFromPoint(e.Location);if(i>=0 && i<list.Items.Count && i!=list.SelectedIndex)list.SelectedIndex=i;};
            list.MouseClick+=delegate{accept();};
            d.Deactivate+=delegate{if(d.DialogResult==DialogResult.None)d.DialogResult=DialogResult.Cancel;};
            d.ActiveControl=box;
            d.ShowDialog(this);
        }
        if(chosen!=null)chosen.Run();
    }
}
