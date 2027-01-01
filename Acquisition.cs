using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

public sealed class Recording {
    public sealed class Frame {
        public long Seq,Count;
        public double Ms,Duty,Host;
    }
    readonly List<Frame> rows=new List<Frame>();
    static readonly CultureInfo C=CultureInfo.InvariantCulture;
    readonly Stopwatch watch=new Stopwatch();
    readonly Func<double> clock;
    EndReason end;
    double endedAt;
    string endDetail="";
    bool started;
    // Host wall clock when collection began. All later host times are monotonic offsets from it.
    public DateTime StartedUtc {get;private set;}
    public Recording(){clock=()=>watch.Elapsed.TotalMilliseconds;}
    // Supplies elapsed milliseconds from a controlled clock, for repeatable timing tests.
    public Recording(Func<double> elapsed){clock=elapsed;}
    public int Size { get { lock(rows)return rows.Count; } }
    public sealed class Batch {
        public Frame[] Rows;
        public double Now,EndedAt;
        public EndReason End;
        public string EndDetail;
        public bool Started;
    }
    // Frames from index onward with a clock reading taken under the same lock, so no frame received
    // before Now can be missing from Rows.
    public Batch Read(int index){
        lock(rows)return new Batch{Rows=rows.GetRange(index,rows.Count-index).ToArray(),Now=started?clock():0,Started=started,End=end,EndedAt=endedAt,EndDetail=endDetail};
    }
    void Start(){
        lock(rows){if(started)return;started=true;StartedUtc=DateTime.UtcNow;watch.Start();}
    }
    void Finish(EndReason reason,string detail){
        lock(rows){if(end!=EndReason.None)return;end=reason;endDetail=detail;endedAt=clock();}
    }
    static EndReason Reason(Exception ex){
        return ex is OperationCanceledException?EndReason.Stopped:
            ex is TimeoutException || ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException?EndReason.Disconnected:EndReason.Fault;
    }
    public Frame[] Tail(){
        lock(rows){
            int n=Math.Min(500,rows.Count);
            return rows.GetRange(rows.Count-n,n).ToArray();
        }
    }
    public void Collect(Func<ILineSource> open,CancellationToken token){
        ILineSource source;
        try{source=open();}
        catch(Exception ex){
            // Operating system messages can contain full paths, which must not reach exported evidence.
            Start();Finish(ex is OperationCanceledException?EndReason.Stopped:EndReason.Fault,ex is InvalidDataException?ex.Message:"The source could not be opened ("+ex.GetType().Name+").");
            throw;
        }
        Collect(source,token);
    }
    public void Collect(ILineSource source,CancellationToken token){
        Start();
        try{
            bool complete=false;
            using(source){
                while(!complete && Size<100001){
                    token.ThrowIfCancellationRequested();
                    string line=source.Next(token);
                    if(line!=null){Append(line);continue;}
                    if(Size==0)throw new InvalidDataException("Recording has no frames.");
                    complete=true;
                }
            }
            Finish(complete?EndReason.Complete:EndReason.FrameLimit,complete?"End of the recording.":"Capture stopped at 100,001 frames.");
        }catch(Exception ex){Finish(Reason(ex),ex is OperationCanceledException?"Stopped by the operator.":ex.Message);throw;}
    }
    void Append(string line){
        var p=line.Split(',');
        var f=new Frame();
        if(p.Length!=4 || !long.TryParse(p[0],NumberStyles.None,C,out f.Seq) ||
            !double.TryParse(p[1],NumberStyles.Float,C,out f.Ms) || !(Math.Abs(f.Ms)<=1e15) ||
            !long.TryParse(p[2],NumberStyles.Integer,C,out f.Count) || Math.Abs((double)f.Count)>9007199254740992d ||
            !double.TryParse(p[3],NumberStyles.Float,C,out f.Duty) || !(Math.Abs(f.Duty)<=100))
            throw new InvalidDataException("Invalid frame after "+Size+" accepted samples.");
        lock(rows){
            int n=rows.Count;
            if(n>0){
                Frame prev=rows[n-1];
                if(f.Seq!=prev.Seq+1)throw new InvalidDataException("Sequence discontinuity after "+prev.Seq+", received "+f.Seq+".");
                double step=f.Ms-prev.Ms;
                if(step<=0 || (n>1 && !global::Capture.SameStep(step,rows[1].Ms-rows[0].Ms,f.Ms)))
                    throw new InvalidDataException("Timestamp discontinuity at sequence "+f.Seq+".");
            }
            f.Host=clock();rows.Add(f);
        }
    }
    public void Write(TextWriter output,bool audit){lock(rows)Write(output,rows,audit);}
    public static void Write(TextWriter output,IEnumerable<Frame> frames,bool audit){
        output.WriteLine((audit?"seq,host_elapsed_ms,":"")+"time_ms,encoder_count,duty_pct");
        foreach(var f in frames){
            if(audit)output.Write(String.Format(C,"{0},{1:R},",f.Seq,f.Host));
            output.WriteLine(String.Format(C,"{0:R},{1},{2:R}",f.Ms,f.Count,f.Duty));
        }
    }
}

public sealed class AcquisitionWindow:StudioForm {
    readonly StudioButton replay,live,stop,save,audit;
    readonly TextBox port;
    readonly StudioDrop baud;
    readonly Label state,detail,note;
    readonly StatStrip readings;
    readonly Scope scope;
    readonly System.Windows.Forms.Timer refresh=new System.Windows.Forms.Timer{Interval=100};
    Recording session=new Recording();
    public Recording Session {get{return session;}}
    public string SourceName {get;private set;}
    CancellationTokenSource active;
    bool unsaved,journalPending,repeatable;
    LinkState shown;
    // Settings used for the next capture. The monitor holds the revisions of the current one.
    public MonitorSettings Limits=new MonitorSettings();
    public CaptureMonitor Monitor {get;private set;}
    T Add<T>(T c,int x,int y,int w,int h) where T:Control{
        c.SetBounds(x,y,w,h);Controls.Add(c);return c;
    }
    Label TextAt(string text,int x,int y,int w,int h,Font font,Color color){
        return Add(new Label{Text=text,Font=font,ForeColor=color,TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false,AutoEllipsis=true},x,y,w,h);
    }
    StudioButton Btn(string text,int x,int y,int w,ButtonKind kind,EventHandler click){
        var b=Add(new StudioButton{Text=text,Kind=kind},x,y,w,32);b.Click+=click;return b;
    }
    // Source selection on the left, live readings and trace on the right.
    public AcquisitionWindow(){
        Text="Acquisition | Engineering Workbench";StartPosition=FormStartPosition.CenterParent;
        ClientSize=new Size(980,610);MinimumSize=Size;
        Studio.HeaderRule(this);Studio.RailRule(this);
        TextAt("Acquisition",24,14,370,28,Studio.Title,Studio.Ink);
        state=TextAt("Offline. Replay an encoder CSV or specify a verified serial port.",24,43,500,20,Studio.Small,Studio.Muted);
        save=Btn("Save encoder CSV",0,0,0,ButtonKind.Secondary,delegate{Save(false);});
        audit=Btn("Save timing CSV",0,0,0,ButtonKind.Secondary,delegate{Save(true);});
        TextAt("Replay",24,92,216,20,Studio.Small,Studio.Muted);
        replay=Btn("Replay CSV",24,116,216,ButtonKind.Primary,delegate{
            using(var d=new OpenFileDialog{InitialDirectory=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"examples"),Filter="Encoder CSV|*.csv"}){
                if(d.ShowDialog(this)==DialogResult.OK){
                    string path=d.FileName;
                    Begin(()=>new ReplaySource(path),"Replay, "+Path.GetFileName(path),"CSV replay");
                }
            }
        });
        TextAt("Serial port",24,168,216,20,Studio.Small,Studio.Muted);
        TextAt("Port",24,192,60,32,Studio.Body,Studio.Muted);
        port=Studio.Field(this,new TextBox{MaxLength=10,AccessibleName="Port"},96,192,144);Native.Cue(port,"COM5");
        TextAt("Baud",24,232,60,32,Studio.Body,Studio.Muted);
        baud=Add(new StudioDrop{AccessibleName="Baud"},96,232,144,32);
        baud.Items.AddRange(new object[]{9600,19200,38400,57600,115200,230400,460800,921600});baud.SelectedIndex=4;
        live=Btn("Open serial",24,276,216,ButtonKind.Secondary,delegate{
            string name=port.Text.Trim().ToUpperInvariant();int rate=(int)baud.SelectedItem;
            if(!System.Text.RegularExpressions.Regex.IsMatch(name,"^COM[1-9][0-9]{0,4}$")){
                state.ForeColor=Studio.Gold;state.Text="Enter an explicitly verified port such as COM5.";port.Focus();return;
            }
            if(Studio.Ask(this,"Open "+name+" at "+rate+" baud, 8N1. Verify the device identity and disable actuators first. Opening a port may reset the board.","Confirm passive capture","Open "+name))
                Begin(()=>new SerialSource(name,rate),name+" at "+rate,"Serial capture");
        });
        stop=Btn("Stop",24,320,216,ButtonKind.Danger,delegate{StopCapture();});
        note=TextAt("Capture is passive: nothing is sent to the device. It stops at 100,001 frames.\n\nSave before closing. Encoder analysis needs at least 32 uniform samples.",24,368,216,150,Studio.Small,Studio.Muted);
        note.TextAlign=ContentAlignment.TopLeft;
        readings=Add(new StatStrip(),288,92,600,62);readings.Message("No active source");
        scope=Add(new Scope(),288,168,600,300);
        detail=TextAt("",288,560,600,20,Studio.Small,Studio.Muted);
        Resize+=delegate{Arrange();};Arrange();
        refresh.Tick+=delegate{UpdateView();};Toggle();
        FormClosing+=delegate(object sender,FormClosingEventArgs e){
            if(active!=null){active.Cancel();e.Cancel=true;state.Text="Stopping capture. Review the recording before closing.";return;}
            e.Cancel=!CanDiscard();
        };
    }
    void Arrange(){
        int x=Studio.RailWidth+Studio.Gutter,w=ClientSize.Width-x-24,h=ClientSize.Height;
        state.Width=Studio.Actions(ClientSize.Width-24,20,audit,save)-40;
        readings.SetBounds(x,92,w,62);scope.SetBounds(x,168,w,h-168-48);detail.SetBounds(x+2,h-36,w,20);
        note.Height=Math.Max(40,h-note.Top-16);
    }
    public event Action ActivityChanged;
    public bool RecordingActive {get{return active!=null;}}
    public bool HasRecording {get{return unsaved;}}
    public void StopCapture(){if(active!=null)active.Cancel();}
    public void EvidenceSaved(bool samples){journalPending=false;if(samples)unsaved=false;Toggle();}
    // New settings can add events after an earlier export.
    public void JournalChanged(){if(active==null)journalPending=!repeatable && session.Size>0 && Monitor.Notable;}
    public bool AllowExit(){
        if(active!=null){active.Cancel();return false;}
        return CanDiscard();
    }
    bool CanDiscard(){
        if(unsaved)return Studio.Ask(this,journalPending?"The captured samples and their event journal have not been saved to a file.":"The captured samples have not been saved to a file.","Discard unsaved recording?","Discard recording",true);
        return !journalPending || Studio.Ask(this,"The samples are saved, but the alarm and communications events are not. Use Export evidence in Control > Monitor to keep them.","Discard event journal?","Discard journal",true);
    }
    void Toggle(){
        replay.Enabled=live.Enabled=port.Enabled=baud.Enabled=active==null;
        if(ActivityChanged!=null)ActivityChanged();stop.Enabled=active!=null;save.Enabled=audit.Enabled=active==null && session.Size>0;
    }
    void UpdateView(){
        if(Monitor==null)return;
        Monitor.Advance();
        var link=Monitor.State;bool live=Monitor.Live;
        if(active!=null){
            state.ForeColor=link==LinkState.Stale?Studio.Gold:Studio.Ink;
            state.Text=Lead()+Monitor.Explain;
            if(link!=shown){shown=link;if(ActivityChanged!=null)ActivityChanged();}
        }
        var tail=session.Tail();scope.Set(tail);
        if(tail.Length==0){readings.Message(link==LinkState.Waiting || link==LinkState.Stale?"Waiting for the first frame":"No frames received");detail.Text="";return;}
        var f=tail.Last();
        var age=Monitor.AgeMs;
        readings.Set(new[]{"Frames","Data age","Device time",live?"Count":"Last count",live?"Duty":"Last duty"},
            new[]{session.Size.ToString("N0"),Monitor.Ended?"Ended":CaptureMonitor.Seconds(age.Value),f.Ms.ToString("g8")+" ms",f.Count.ToString(),f.Duty.ToString("g5")+"%"},
            Color.Empty,link==LinkState.Stale?Studio.Gold:Monitor.Ended?Studio.Muted:Color.Empty,Color.Empty,live?Studio.Green:Studio.Muted,live?Studio.Blue:Studio.Muted);
        detail.Text=Studio.Join(session.Size.ToString("N0")+" frames","Last sequence "+f.Seq,"Showing the last "+tail.Length,"Display updates at 10 Hz");
    }
    string Lead(){return Studio.Join(SourceName,Monitor.Headline.Substring(0,1)+Monitor.Headline.Substring(1).ToLowerInvariant())+". ";}
    // A synthetic source can always be replayed, so it never asks to be saved.
    public async void Begin(Func<ILineSource> factory,string name,string kind="Custom source",MonitorSettings settings=null,bool synthetic=false){
        if(active!=null || !CanDiscard())return;
        if(settings!=null)Limits=settings.Copy();
        active=new CancellationTokenSource();var token=active.Token;
        SourceName=name;session=new Recording();Monitor=new CaptureMonitor(session,Limits,name,kind);shown=LinkState.Waiting;
        repeatable=synthetic;unsaved=journalPending=false;Toggle();UpdateView();refresh.Start();
        try{
            await Task.Run(()=>session.Collect(factory,token));
            state.ForeColor=Studio.Ink;
            state.Text=name+(session.Size==100001?", frame limit reached":", complete");
        }catch(OperationCanceledException){state.ForeColor=Studio.Ink;state.Text=name+", stopped";}
        catch(Exception ex){state.ForeColor=Studio.Red;state.Text=(ex is TimeoutException || ex is IOException?"Signal lost. ":"Capture fault. ")+ex.Message+" Only preceding valid frames retained.";}
        finally{
            refresh.Stop();active.Dispose();active=null;Monitor.Advance();
            unsaved=session.Size>0 && !synthetic;JournalChanged();Toggle();UpdateView();
        }
    }
    void Save(bool timing){
        using(var d=new SaveFileDialog{Filter="CSV|*.csv",FileName=timing?"timing.csv":"encoder.csv"}){
            if(d.ShowDialog(this)!=DialogResult.OK)return;
            try{
                using(var file=new FileStream(d.FileName,FileMode.CreateNew,FileAccess.Write))
                using(var writer=new StreamWriter(file))session.Write(writer,timing);
                unsaved=false;Toggle();detail.Text="Saved "+d.FileName;
            }catch(Exception ex){Studio.Tell(this,ex.Message+" Choose a new filename.","Cannot save recording");}
        }
    }
    protected override void Dispose(bool disposing){if(disposing)refresh.Dispose();base.Dispose(disposing);}
    sealed class Scope:Control{
        Recording.Frame[] frames=new Recording.Frame[0];
        public Scope(){DoubleBuffered=true;BackColor=Studio.Card;}
        public void Set(Recording.Frame[] values){frames=values;Invalidate();}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            g.Clear(Parent.BackColor);Studio.Box(g,ClientRectangle,8,Studio.Card,Studio.Line);
            if(frames.Length<2){Studio.Empty(g,ClientRectangle,"Ready for input","Replay an encoder CSV or open a verified serial port.");return;}
            long min=frames.Min(f=>f.Count),max=frames.Max(f=>f.Count);
            int left=78,right=Width-24,split=Height*58/100,foot=Height-40;
            Studio.Text(g,"Encoder count",Studio.Small,new Rectangle(16,10,200,18),Studio.Green);
            Studio.Text(g,"Duty %",Studio.Small,new Rectangle(16,split+12,200,18),Studio.Blue);
            Func<int,float> x=i=>left+(right-left)*(float)i/(frames.Length-1);
            Func<double,float> count=v=>split-8-(float)((v-min)/Math.Max(1.0,max-min))*(split-50);
            Func<double,float> duty=v=>split+40+(float)((100-v)/200)*(foot-split-44);
            using(var grid=new Pen(Studio.Line)){
                foreach(double v in new[]{(double)min,(min+(double)max)/2,max}){
                    g.DrawLine(grid,left,count(v),right,count(v));
                    Studio.Text(g,v.ToString("0"),Studio.Small,new Rectangle(4,(int)count(v)-9,left-12,18),Studio.Muted,TextFormatFlags.Right);
                }
                foreach(double v in new[]{-100.0,0,100}){
                    g.DrawLine(grid,left,duty(v),right,duty(v));
                    Studio.Text(g,v.ToString("0"),Studio.Small,new Rectangle(4,(int)duty(v)-9,left-12,18),Studio.Muted,TextFormatFlags.Right);
                }
            }
            Studio.Text(g,frames.First().Ms.ToString("0.#")+" ms",Studio.Small,new Rectangle(left,foot+8,160,18),Studio.Muted);
            Studio.Text(g,frames.Last().Ms.ToString("0.#")+" ms",Studio.Small,new Rectangle(right-160,foot+8,160,18),Studio.Muted,TextFormatFlags.Right);
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using(var a=new Pen(Studio.Green,2))using(var b=new Pen(Studio.Blue,1.8f))
            for(int i=1;i<frames.Length;i++){
                var l=frames[i-1];var r=frames[i];
                g.DrawLine(a,x(i-1),count(l.Count),x(i),count(r.Count));
                g.DrawLine(b,x(i-1),duty(l.Duty),x(i),duty(l.Duty));
                if(l.Duty!=r.Duty)g.DrawLine(b,x(i),duty(l.Duty),x(i),duty(r.Duty));
            }
        }
    }
}
