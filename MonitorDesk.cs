using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

// Read-only monitor in Control. It displays what CaptureMonitor has evaluated and holds no evidence itself.
public partial class ReviewWindow {
    NumericUpDown cpr,high,band,dutyHigh,dutyBand,staleAfter;
    Label limitState;
    StudioButton playDemo,playLoss,exportEvidence,journalTab,factsTab,latest;
    StudioDrop axis,revisionView;
    LinkBanner banner;
    StatStrip monitorStats;
    TrendGraph trend;
    DataGridView journalGrid;
    StudioPanel journalArea;
    MonitorEvent[] journalRows=new MonitorEvent[0];
    List<string[]> factRows=new List<string[]>();
    CaptureMonitor journalOwner;
    int journalCount=-1,journalView=-1;
    int follow=-1;      // Sample held in view after choosing an event, or -1 for the latest samples.
    bool facts;
    void BuildMonitor(){
        Caption(watch,"Synthetic demo, no hardware",24,2,216,20,Studio.Small,Studio.Muted);
        playDemo=Cmd(watch,"Play demo",24,26,104,()=>PlayDemo(false),true);
        playLoss=Cmd(watch,"Signal loss",136,26,104,()=>PlayDemo(true));
        tips.SetToolTip(playDemo,"13 s replay with speed and duty alarms, a pause and a recovery");
        tips.SetToolTip(playLoss,"8 s replay that ends with a lost signal");
        Cmd(watch,"Open acquisition",24,66,216,()=>Navigate(4));
        limitState=Caption(watch,"",24,108,216,20,Studio.Small,Studio.Muted);
        cpr=Number(watch,"Counts / rev",132,12000,100000000,0,1);
        high=Number(watch,"High rpm",168,1600,1000000,0,1);
        band=Number(watch,"Deadband rpm",204,50,1000000);
        dutyHigh=Number(watch,"High duty %",240,90,100,0,1);
        dutyBand=Number(watch,"Deadband %",276,5,99);
        staleAfter=Number(watch,"Stale after ms",312,500,60000,0,50);
        Cmd(watch,"Apply settings",24,354,216,ApplyLimits);
        var help=Caption(watch,"Apply evaluates the whole recording again. Earlier events stay under their revision.\n\nRead only. Nothing is sent to the device.",24,394,216,100,Studio.Small,Studio.Muted);
        help.TextAlign=ContentAlignment.TopLeft;
        banner=Put(room,new LinkBanner{AccessibleName="Data state"},0,88,500,36);
        monitorStats=Put(room,new StatStrip(),0,132,500,58);
        trend=Put(room,new TrendGraph(),0,202,500,240);
        exportEvidence=Cmd(room,"Export evidence",0,0,0,ExportEvidence);
        axis=Put(room,new StudioDrop{AccessibleName="Time axis"},0,20,142,32);
        axis.Items.AddRange(new object[]{"Device time","Receipt time"});axis.SelectedIndex=0;
        tips.SetToolTip(axis,"Device timestamps, or the host clock when each sample was received");
        axis.SelectedIndexChanged+=delegate{MonitorData();};
        journalArea=Put(room,new StudioPanel(),0,0,500,180);
        journalTab=Nav(journalArea,"Event journal",()=>ShowFacts(false),ButtonKind.Tab);
        factsTab=Nav(journalArea,"Diagnostics",()=>ShowFacts(true),ButtonKind.Tab);
        revisionView=Put(journalArea,new StudioDrop{AccessibleName="Settings revision"},0,0,140,30);
        revisionView.Items.AddRange(new object[]{"Active revision","All revisions"});revisionView.SelectedIndex=0;
        revisionView.SelectedIndexChanged+=delegate{MonitorData();};
        latest=Cmd(journalArea,"Latest",0,0,0,()=>{follow=-1;MonitorData();ShowNewest();});
        journalGrid=Put(journalArea,new DataGridView{ReadOnly=true,VirtualMode=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect,AccessibleName="Event journal"},0,0,500,140);
        Studio.Table(journalGrid);journalGrid.RowTemplate.Height=26;journalGrid.ColumnHeadersHeight=28;
        journalGrid.BackgroundColor=journalGrid.DefaultCellStyle.BackColor=journalGrid.ColumnHeadersDefaultCellStyle.BackColor=journalGrid.ColumnHeadersDefaultCellStyle.SelectionBackColor=Studio.Surface;
        journalGrid.CellValueNeeded+=JournalCell;
        journalGrid.CellFormatting+=delegate(object s,DataGridViewCellFormattingEventArgs e){
            if(facts || e.RowIndex<0 || e.RowIndex>=journalRows.Length || e.ColumnIndex!=2)return;
            e.CellStyle.ForeColor=e.CellStyle.SelectionForeColor=EventTone(journalRows[e.RowIndex].Kind);
        };
        journalGrid.CellClick+=delegate(object s,DataGridViewCellEventArgs e){HoldEvent(e.RowIndex);};
        journalGrid.KeyUp+=delegate(object s,KeyEventArgs e){if((e.KeyCode==Keys.Up || e.KeyCode==Keys.Down) && journalGrid.CurrentRow!=null)HoldEvent(journalGrid.CurrentRow.Index);};
        journalArea.Paint+=delegate(object s,PaintEventArgs e){using(var p=new Pen(Studio.Line))e.Graphics.DrawLine(p,0,journalTab.Bottom-1,journalArea.Width,journalTab.Bottom-1);};
        monitorClock=new Timer{Interval=100};monitorClock.Tick+=delegate{MonitorData();};
        ShowFacts(false);LimitsEdited();
    }
    internal static Color EventTone(string kind){
        return kind.EndsWith("high") || kind=="Signal lost" || kind=="Capture fault"?Studio.Red:kind=="Data stale"?Studio.Gold:kind=="Data resumed"?Studio.Accent:kind.EndsWith("cleared")?Studio.Green:Studio.Muted;
    }
    void ArrangeMonitor(int x,int w,int h){
        banner.SetBounds(x,88,w,36);monitorStats.SetBounds(x,132,w,58);
        int plot=Math.Max(220,(h-202-46)*60/100);
        trend.SetBounds(x,202,w,plot);
        int y=202+plot+10;
        journalArea.SetBounds(x,y,w,h-y-10);
        journalTab.SetBounds(0,0,journalTab.Fit(),34);factsTab.SetBounds(journalTab.Right,0,factsTab.Fit(),34);
        revisionView.SetBounds(w-140,0,140,30);
        int held=latest.Fit();latest.SetBounds(w-148-held,0,held,30);
        journalGrid.SetBounds(0,36,w,journalArea.Height-36);ShowNewest();
    }
    void PaceMonitor(){if(monitorClock!=null)monitorClock.Enabled=room.Visible && monitoring && capture!=null && capture.RecordingActive;}
    void CaptureChanged(){PaceMonitor();if(monitoring && room.Visible)MonitorData();}

    MonitorSettings Edited(){
        return new MonitorSettings{Counts=(double)cpr.Value,High=(double)high.Value,Band=(double)band.Value,DutyHigh=(double)dutyHigh.Value,DutyBand=(double)dutyBand.Value,StaleMs=(double)staleAfter.Value};
    }
    MonitorSettings applied=new MonitorSettings();
    void LimitsEdited(){
        if(staleAfter==null || limitState==null)return;
        bool pending=!Edited().Same(applied);
        limitState.ForeColor=pending?Studio.Gold:Studio.Muted;
        limitState.Text=pending?"Edited, not applied":"Scaling and limits"+(capture==null || capture.Monitor==null?"":", revision "+capture.Monitor.Revisions);
    }
    void ApplyLimits(){
        var next=Edited();next.Validate();
        if(capture!=null && capture.Monitor!=null){
            capture.Monitor.Apply(next);
            capture.JournalChanged();
        }
        applied=next;
        if(capture!=null)capture.Limits=next.Copy();
        LimitsEdited();MonitorData();
    }
    void PlayDemo(bool loss){
        EnsureCapture();
        if(capture.RecordingActive){capture.StopCapture();return;}
        var demo=new MonitorSettings();
        if(!Edited().Same(demo) && !Studio.Ask(this,"The demo needs its reference scaling and limits: "+demo.Describe()+". Your current settings will be replaced.","Use the demo settings?","Use demo settings"))return;
        follow=-1;
        capture.Begin(()=>new DemoSource(loss),loss?"Synthetic signal loss demo":"Synthetic alarm demo","Synthetic demo",demo,true);
        if(!capture.RecordingActive)return;
        applied=demo;loadingLoop=true;
        cpr.Value=(decimal)demo.Counts;high.Value=(decimal)demo.High;band.Value=(decimal)demo.Band;
        dutyHigh.Value=(decimal)demo.DutyHigh;dutyBand.Value=(decimal)demo.DutyBand;staleAfter.Value=(decimal)demo.StaleMs;
        loadingLoop=false;LimitsEdited();MonitorData();
    }

    void MonitorData(){
        if(!monitoring || banner==null)return;
        var m=capture==null?null:capture.Monitor;
        bool active=capture!=null && capture.RecordingActive;
        if(m!=null)m.Advance();
        playDemo.Text=active?"Stop":"Play demo";playDemo.Kind=active?ButtonKind.Danger:ButtonKind.Primary;playLoss.Enabled=!active;
        if(journalOwner!=m){journalOwner=m;journalCount=-1;follow=-1;LimitsEdited();}
        exportEvidence.Enabled=m!=null && m.Count>0;
        roomTitle.Text="Shaft speed monitor";
        roomSource.Text=m==null?"Read only  \u00b7  No source selected":Studio.Join("Read only",m.Name,m.Name.StartsWith(m.Kind.Split(' ')[0])?"":m.Kind,m.Count.ToString("N0")+" samples");
        latest.Visible=follow>=0;
        if(m==null){
            banner.Set("NO SOURCE","Play the demo, or replay a CSV in Acquisition.",Studio.Muted);
            monitorStats.Message("No readings");trend.Clear();RefreshRows(null);return;
        }
        banner.Set(m.Headline,m.StaleLimitTooShort && !m.Ended?"The stale limit is not above the sample interval. Increase it.":m.Explain,StateTone(m.State));
        if(m.Count==0){monitorStats.Message("No samples received");trend.Clear();RefreshRows(m);return;}
        bool live=m.Live,wide=monitorStats.Width>=720;
        var a=m.Active;var f=m.Frame(m.Count-1);
        string alarm=a.Speed.High && a.Duty.High?"SPD + DUTY":a.Speed.High?a.Speed.Direction<0?"SPEED REV":"SPEED FWD":a.Duty.High?"DUTY":"Normal";
        string prefix=live?"":"Last ";
        Func<string,string> label=s=>live?s:"Last "+s.ToLowerInvariant();
        monitorStats.Set(new[]{"Data age",label("Speed"),label("Duty"),label("Alarm"),"Trips spd / duty"},
            new[]{m.Ended?"Ended":CaptureMonitor.Seconds(m.AgeMs.Value),m.Count<2?"Waiting":m.Rpm(m.Count-1).ToString(wide?"F1":"F0")+" rpm",f.Duty.ToString(wide?"F1":"G4")+"%",alarm,a.Speed.Trips+" / "+a.Duty.Trips},
            m.State==LinkState.Stale?Studio.Gold:m.Ended?Studio.Muted:Color.Empty,live?Studio.Green:Studio.Muted,live?Studio.Blue:Studio.Muted,
            alarm!="Normal"?Studio.Red:live?Studio.Green:Studio.Muted);
        int last=follow<0?m.Count-1:Math.Min(m.Count-1,follow+TrendGraph.Window/2),first=Math.Max(1,last-TrendGraph.Window+1);
        trend.ShowData(m,first,last,axis.SelectedIndex==1,follow);
        RefreshRows(m);
    }
    static Color StateTone(LinkState s){
        return s==LinkState.Healthy?Studio.Green:s==LinkState.Stale?Studio.Gold:s==LinkState.Recovered?Studio.Accent:s==LinkState.Disconnected || s==LinkState.Fault?Studio.Red:Studio.Muted;
    }
    void ShowFacts(bool on){
        facts=on;journalTab.Selected=!on;factsTab.Selected=on;revisionView.Enabled=!on;
        journalGrid.RowCount=0;journalGrid.Columns.Clear();journalCount=-1;
        var names=on?new[]{"Measurement","Value","Basis"}:new[]{"Receipt s","Device ms","Event","Value","Detail","Rev"};
        var weights=on?new[]{100,150,170}:new[]{80,82,114,86,154,56};
        for(int i=0;i<names.Length;i++)journalGrid.Columns.Add(new DataGridViewTextBoxColumn{HeaderText=names[i],FillWeight=weights[i],MinimumWidth=30,SortMode=DataGridViewColumnSortMode.NotSortable});
        MonitorData();
    }
    void RefreshRows(CaptureMonitor m){
        if(facts){
            factRows=m==null?new List<string[]>():m.Facts();
            if(journalGrid.RowCount!=factRows.Count)journalGrid.RowCount=factRows.Count;
            journalGrid.Invalidate();return;
        }
        int count=m==null?0:m.EventCount,view=revisionView.SelectedIndex;
        if(count==journalCount && view==journalView)return;
        journalCount=count;journalView=view;
        journalRows=m==null?new MonitorEvent[0]:m.Journal(view==1);
        // Assigning zero first prevents a stale current cell from requesting a removed row.
        if(journalGrid.RowCount>journalRows.Length)journalGrid.RowCount=0;
        journalGrid.RowCount=journalRows.Length;
        ShowNewest();journalGrid.Invalidate();
    }
    void ShowNewest(){
        if(facts || follow>=0 || journalGrid.RowCount==0 || !journalGrid.IsHandleCreated || journalGrid.DisplayedRowCount(false)==0)return;
        journalGrid.FirstDisplayedScrollingRowIndex=journalGrid.RowCount-1;journalGrid.ClearSelection();
    }
    void JournalCell(object sender,DataGridViewCellValueEventArgs e){
        if(facts){if(e.RowIndex<factRows.Count)e.Value=factRows[e.RowIndex][e.ColumnIndex];return;}
        if(e.RowIndex>=journalRows.Length)return;
        var v=journalRows[e.RowIndex];
        e.Value=new object[]{(v.HostMs/1000).ToString("0.000"),v.DeviceMs.HasValue?v.DeviceMs.Value.ToString("0.###"):"",v.Kind,v.Value.HasValue?v.Value.Value.ToString("0.#")+(v.Unit=="%"?"%":" "+v.Unit):"",(v.Direction==""?"":v.Direction+", ")+v.Detail.Replace("At or above ","\u2265 ").Replace("Below ","< "),v.Revision==0?"":v.Revision.ToString()}[e.ColumnIndex];
    }
    // Holds the trend on the selected event so new samples cannot scroll it away.
    void HoldEvent(int row){
        if(facts || row<0 || row>=journalRows.Length || journalRows[row].Index<0)return;
        follow=Math.Max(1,journalRows[row].Index);MonitorData();
    }
    void ExportEvidence(){
        var m=capture.Monitor;
        using(var d=new SaveFileDialog{Title="Export monitoring evidence",Filter="Evidence with all samples (JSON)|*.json|Event journal (CSV)|*.csv",FileName="Monitoring-evidence"}){
            if(d.ShowDialog(this)!=DialogResult.OK)return;
            SaveEvidence(m,d.FileName);
        }
    }
    public void SaveEvidence(CaptureMonitor m,string path){
        m.Advance();
        bool ended=m.Ended;
        bool journal=String.Equals(Path.GetExtension(path),".csv",StringComparison.OrdinalIgnoreCase);
        string text;
        if(journal)using(var w=new StringWriter()){m.WriteJournal(w);text=w.ToString();}
        else text=m.Evidence();
        // A new file only, so earlier evidence is never replaced.
        using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write))
        using(var w=new StreamWriter(f,new UTF8Encoding(false)))w.Write(text);
        if(ended && capture!=null && m==capture.Monitor)capture.EvidenceSaved(!journal);
        roomSource.Text="Saved "+Path.GetFileName(path)+(ended?"":". Capture is still running, so this is a partial record.");
    }
}

// Link state in words and colour. Text carries the same content for assistive technology.
sealed class LinkBanner:Label {
    string head="",body="";
    Color tone=Studio.Muted;
    public LinkBanner(){DoubleBuffered=true;ResizeRedraw=true;UseMnemonic=false;AutoSize=false;}
    public void Set(string title,string detail,Color color){head=title;body=detail;tone=color;Text=title+". "+detail;Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(Parent.BackColor);
        Studio.Box(g,ClientRectangle,8,tone==Studio.Gold?Studio.WarnBg:tone==Studio.Red?Studio.FailBg:tone==Studio.Green?Studio.PassBg:Studio.Card,Studio.Line);
        Studio.Dot(g,14,Height/2-4,8,tone);
        int w=Studio.Width(head,Studio.Strong);
        Studio.Text(g,head,Studio.Strong,new Rectangle(30,0,w+4,Height),tone==Studio.Muted?Studio.Ink:tone);
        Studio.Text(g,body,Studio.Small,new Rectangle(42+w,0,Width-w-52,Height),Studio.Ink);
    }
}

// Speed and duty against either clock. Gaps in reception are drawn as gaps, never bridged.
sealed class TrendGraph:Control {
    public const int Window=500;
    double[] time,speed,duty;
    bool[] gap;
    int[] marks;
    Color[] tones;
    double limit,dutyLimit,right;
    bool stale,receipt,held;
    int chosen=-1,cursor=-1;
    public TrendGraph(){DoubleBuffered=true;ResizeRedraw=true;BackColor=Studio.Card;AccessibleName="Speed and duty trend";}
    public void Clear(){speed=null;Invalidate();}
    public void ShowData(CaptureMonitor m,int first,int last,bool host,int hold){
        int n=last-first+1;
        if(n<2){Clear();return;}
        time=new double[n];speed=new double[n];duty=new double[n];gap=new bool[n];
        double origin=m.Frame(0).Ms;
        var s=m.Active.Settings;
        for(int i=0;i<n;i++){
            var f=m.Frame(first+i);
            time[i]=(host?f.Host:f.Ms-origin)/1000;speed[i]=m.Rpm(first+i);duty[i]=f.Duty;
            gap[i]=i>0 && f.Host-m.Frame(first+i-1).Host>s.StaleMs;
        }
        var shown=m.Journal(false).Where(e=>e.Index>=first && e.Index<=last && (e.Kind.EndsWith("high") || e.Kind.EndsWith("cleared"))).ToArray();
        marks=shown.Select(e=>e.Index-first).ToArray();tones=shown.Select(e=>ReviewWindow.EventTone(e.Kind)).ToArray();
        limit=s.High;dutyLimit=s.DutyHigh;receipt=host;held=hold>=0;chosen=held?hold-first:-1;
        stale=m.State==LinkState.Stale;
        // On the receipt axis the right edge is the present, so silence is visible as empty time.
        right=host && !held && !m.Ended?Math.Max(time[n-1],m.NowMs/1000):time[n-1];
        Invalidate();
    }
    protected override void OnMouseMove(MouseEventArgs e){cursor=e.X;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){cursor=-1;Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        g.Clear(Parent.BackColor);Studio.Box(g,ClientRectangle,8,Studio.Card,Studio.Line);
        if(speed==null || Width<180 || Height<160){Studio.Empty(g,ClientRectangle,"No trend yet","Speed and duty appear here while a source is running.");return;}
        const int left=70,top=42;
        int w=Width-98,h=Height-82,n=speed.Length;
        double lo=Math.Min(-limit,speed.Min()),hi=Math.Max(limit,speed.Max()),pad=(hi-lo)*.05;lo-=pad;hi+=pad;
        float split=h*.66f,dutyTop=top+split+10,dutyHeight=h-split-10;
        double start=time[0],span=Math.Max(1e-9,right-start);
        Func<int,float> x=i=>left+(float)((time[i]-start)/span*w);
        Func<double,float> y=v=>top+(float)((hi-v)*split/(hi-lo));
        Func<double,float> u=v=>dutyTop+(float)((100-v)*dutyHeight/200);
        Studio.Key(g,new Rectangle(12,8,104,24),Studio.Green,false,"Speed rpm",false);
        Studio.Key(g,new Rectangle(120,8,90,24),Studio.Blue,false,"Duty %",false);
        Studio.Key(g,new Rectangle(206,8,80,24),Studio.Gold,true,"Limits",false);
        using(var fill=new SolidBrush(Studio.WarnBg))
        using(var line=new Pen(Studio.Line))
        using(var dash=new Pen(Studio.Gold)){
            if(receipt){
                for(int i=1;i<n;i++)if(gap[i])g.FillRectangle(fill,x(i-1),top,x(i)-x(i-1),h);
                if(stale && !held)g.FillRectangle(fill,x(n-1),top,left+w-x(n-1),h);
            }
            foreach(double v in Studio.Ticks(lo,hi,Math.Max(4,(int)split/26))){
                g.DrawLine(line,left,y(v),left+w,y(v));
                Studio.Text(g,v.ToString("G5"),Studio.Small,new Rectangle(8,(int)y(v)-9,54,18),Studio.Muted,TextFormatFlags.Right);
            }
            g.DrawLine(line,left,u(0),left+w,u(0));
            Studio.Text(g,"0%",Studio.Small,new Rectangle(8,(int)u(0)-9,54,18),Studio.Muted,TextFormatFlags.Right);
            foreach(double t in Studio.Ticks(start,right,5)){
                float a=left+(float)((t-start)/span*w);g.DrawLine(line,a,top+h,a,top+h+4);
                if(a<left+w-70)Studio.Text(g,t.ToString("G5"),Studio.Small,new Rectangle((int)a-35,top+h+6,70,18),Studio.Muted,TextFormatFlags.HorizontalCenter);
            }
            Studio.Text(g,receipt?"Receipt s":"Device s",Studio.Small,new Rectangle(left+w-60,top+h+6,80,18),Studio.Muted,TextFormatFlags.Right);
            dash.DashStyle=DashStyle.Dash;
            foreach(double v in new[]{limit,-limit})g.DrawLine(dash,left,y(v),left+w,y(v));
            foreach(double v in new[]{dutyLimit,-dutyLimit})g.DrawLine(dash,left,u(v),left+w,u(v));
            if(!receipt)for(int i=1;i<n;i++)if(gap[i])g.DrawLine(dash,x(i),top,x(i),top+h);
        }
        g.SmoothingMode=SmoothingMode.AntiAlias;
        int alpha=stale && !held?110:255;
        Action<double[],Func<double,float>,Color,float,bool> trace=(data,scale,c,size,step)=>{
            using(var pen=new Pen(Color.FromArgb(alpha,c),size)){
                var run=new List<PointF>();
                for(int i=0;i<=n;i++){
                    if(i==n || gap[i]){if(run.Count>1)g.DrawLines(pen,run.ToArray());run.Clear();if(i==n)break;}
                    if(step && run.Count>0)run.Add(new PointF(x(i),run[run.Count-1].Y));
                    run.Add(new PointF(x(i),scale(data[i])));
                }
            }
        };
        trace(duty,u,Studio.Blue,1.6f,true);trace(speed,y,Studio.Green,2.2f,false);
        for(int i=0;i<marks.Length;i++)using(var b=new SolidBrush(tones[i])){
            float a=x(marks[i]);g.FillPolygon(b,new[]{new PointF(a-5,top-7),new PointF(a+5,top-7),new PointF(a,top)});
        }
        int at=cursor>=left && cursor<=left+w?Nearest(start+(cursor-left)*span/w):chosen;
        string note=stale && !held?"STALE":held?"Held on selected event":"";
        if(at>=0 && at<n){
            using(var pen=new Pen(Studio.Muted))g.DrawLine(pen,x(at),top,x(at),top+h);
            using(var b=new SolidBrush(Studio.Green))g.FillEllipse(b,x(at)-4,y(speed[at])-4,8,8);
            note=String.Format("{0:F3} s  \u00b7  {1:F1} rpm  \u00b7  {2:F1}%",time[at],speed[at],duty[at]);
        }
        Studio.Text(g,note,Studio.Small,new Rectangle(Math.Max(288,Width-270),8,Math.Min(250,Width-308),24),stale && at<0?Studio.Gold:Studio.Ink,TextFormatFlags.Right);
    }
    int Nearest(double t){
        int i=Array.BinarySearch(time,t);if(i>=0)return i;
        i=~i;if(i==0)return 0;if(i>=time.Length)return time.Length-1;
        return t-time[i-1]<time[i]-t?i-1:i;
    }
}
