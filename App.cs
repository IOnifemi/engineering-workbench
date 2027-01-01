using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Threading.Tasks;

public class Workbench : StudioForm {
    Run run;
    string file;
    int selected;
    bool targetCursor;
    StudioButton open,export,seq,track;
    Label title,meta,status;
    StatStrip readout;
    Plot plot;
    const string Revision = "DRIVE-01 / 1.0";
    // True when the viewer holds a file opened here rather than a project recording.
    public bool External {get;private set;}
    public bool Shows(Run r){return ReferenceEquals(run,r);}
    class Plot : Control {
        public Plot(){DoubleBuffered=true;BackColor=Studio.Card;TabStop=true;}
    }
    Label Caption(Font font,Color color){
        var l=new Label{ForeColor=color,Font=font,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,UseMnemonic=false};
        Controls.Add(l); return l;
    }
    StudioButton Act(string text,ButtonKind kind,EventHandler action){
        var b=new StudioButton{Text=text,Kind=kind};b.Click+=action;Controls.Add(b);return b;
    }
    public Workbench(){
        Text="Drive viewer | Engineering Workbench";
        MinimumSize=new Size(960,700); Size=new Size(1200,810); StartPosition=FormStartPosition.CenterScreen;
        Studio.HeaderRule(this);
        title=Caption(Studio.Title,Studio.Ink);title.Text="Drive viewer";
        meta=Caption(Studio.Small,Studio.Muted);meta.Text="Open a drive log to begin.";
        export=Act("Export evidence",ButtonKind.Secondary,Save);
        open=Act("Open run",ButtonKind.Primary,Open);
        seq=Act("Start permissive",ButtonKind.Tile,delegate{SelectSample(run.Sequence.Index);});
        track=Act("Speed tracking",ButtonKind.Tile,delegate{SelectSample(run.Tracking.Index);});
        plot=new Plot();Controls.Add(plot);plot.Paint+=Draw;
        plot.Cursor=Cursors.Cross;
        plot.MouseWheel+=(s,e)=>Zoom(e.X,e.Delta>0?.65:1.54);
        plot.DoubleClick+=delegate{Zoom(plot.Width/2,double.PositiveInfinity);};
        plot.MouseDown+=(s,e)=>{plot.Focus();if(run==null)return;if(e.Y<40){if(e.X<300){targetCursor=e.X>=130;Redraw();}}else Pick(e.X);};
        plot.MouseMove+=(s,e)=>{plot.Cursor=e.Y<40 && e.X<300?Cursors.Hand:Cursors.Cross;if(e.Button==MouseButtons.Left && e.Y>=40)Pick(e.X);};
        readout=new StatStrip();Controls.Add(readout);status=Caption(Studio.Small,Studio.Muted);
        readout.Message("Readings at the cursor appear here.");
        Resize+=delegate{Arrange();};Arrange();
        KeyPreview=true;
        KeyDown+=(s,e)=>{
            if(e.Control && e.KeyCode==Keys.O){Open(s,e);e.Handled=true;}
            if(run!=null && (e.KeyCode==Keys.Left || e.KeyCode==Keys.Right)){
                SelectSample(selected+(e.KeyCode==Keys.Left?-1:1));e.SuppressKeyPress=true;
            }
        };
        export.Enabled=seq.Enabled=track.Enabled=false;
    }
    void Redraw(){if(cache!=null){cache.Dispose();cache=null;}plot.Invalidate();}
    void Arrange(){
        int w=ClientSize.Width,h=ClientSize.Height;
        int left=Studio.Actions(w-24,20,export,open);
        title.SetBounds(24,14,left-40,28);meta.SetBounds(24,43,left-40,20);
        int half=(w-60)/2;
        seq.SetBounds(24,88,half,54);track.SetBounds(36+half,88,w-60-half,54);
        plot.SetBounds(24,154,w-48,h-154-110);
        readout.SetBounds(24,h-98,w-48,58);status.SetBounds(26,h-32,w-52,20);plot.Invalidate();
    }
    void Open(object sender,EventArgs e){
        using(var d=new OpenFileDialog{Filter="Drive logs and evidence|*.csv;*.json|Drive logs (*.csv)|*.csv|Evidence (*.json)|*.json",InitialDirectory=Examples}){
            if(d.ShowDialog()==DialogResult.OK)Import(d.FileName);
        }
    }
    static string Examples {get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"examples");}}
    public static string Demo {get{return Path.Combine(Examples,"Nominal.csv");}}
    System.Threading.CancellationTokenSource pending;
    public async void Import(string path){
        if(pending!=null){pending.Cancel();status.Text="Import cancelled. Finishing background read.";return;}
        open.Enabled=export.Enabled=false;status.Text="Reading "+Path.GetFileName(path)+" ...";
        try{
            var cancel=new System.Threading.CancellationTokenSource(); pending=cancel; open.Enabled=true; open.Text="Cancel"; Arrange(); Run next=await Task.Run(()=>Read(path,cancel.Token)); if(cancel.IsCancellationRequested)return;
            if(IsDisposed)return;
            SetRun(next,Path.GetFileName(path));External=true;
        }catch(OperationCanceledException){status.Text="Import cancelled.";}
        catch(Exception ex){
            status.Text=run==null?"No file loaded.":"Import failed. Previous run retained.";
            Studio.Tell(this,ex.Message,"Cannot open run");
        }finally{if(pending!=null)pending.Dispose();pending=null;open.Text="Open run";open.Enabled=true;export.Enabled=run!=null;if(!IsDisposed)Arrange();}
    }
    public static Run Read(string path,System.Threading.CancellationToken token=default(System.Threading.CancellationToken)){
        bool evidence=path.EndsWith(".json",StringComparison.OrdinalIgnoreCase);
        if(new FileInfo(path).Length>(evidence?64L:32L)*1024*1024)throw new InvalidDataException("Limit: 32 MiB CSV or 64 MiB JSON.");
        if(!evidence)return Run.FromBytes(File.ReadAllBytes(path),token);
        var data=new JavaScriptSerializer{MaxJsonLength=int.MaxValue}.Deserialize<Evidence>(File.ReadAllText(path));
        if(data==null || (data.Revision!=Revision && data.Revision!="DRIVE-02" && data.Revision!="MAPPED-01") || data.Source==null || data.Sequence==null || data.Tracking==null)throw new InvalidDataException("Unsupported evidence format.");

        var rule=data.Revision==Revision?Criteria.Default():data.Rule;
        if(rule==null || (data.Revision=="DRIVE-02" && rule.Revision<2))throw new InvalidDataException("Missing evidence criteria.");
        if((data.Revision=="MAPPED-01")!=(data.Mapping!=null))throw new InvalidDataException("Inconsistent signal map.");
        var r=Run.Evaluate(Convert.FromBase64String(data.Source),rule,token,data.Mapping);
        if(r.Hash!=data.Hash || r.Sequence.Verdict!=data.Sequence.Verdict || r.Tracking.Verdict!=data.Tracking.Verdict)
                throw new InvalidDataException("Source hash or verdict mismatch.");
        return r;

    }
    public class Evidence { public SignalMap Mapping; public Criteria Rule; public string Revision,Source,Hash,FileName; public Check Sequence,Tracking; }
    public static string Report(Run r,string name,byte[] bytes){
        return new JavaScriptSerializer{MaxJsonLength=int.MaxValue}.Serialize(new Evidence{
            Mapping=r.Mapping,Revision=r.Mapping!=null?"MAPPED-01":r.Rule.Revision==1?Revision:"DRIVE-02",Rule=r.Rule,Source=Convert.ToBase64String(bytes),Hash=r.Hash,FileName=name,Sequence=r.Sequence,Tracking=r.Tracking});
    }

    void SetRun(Run next,string name){
        run=next;file=name;
        First=run.Samples[0].Time;Span=run.Samples.Last().Time-First;
        High=run.Samples.Max(a=>Math.Max(a.Measured,a.Target*(1+(double)run.Rule.Band/100)))*1.1;
        Low=Math.Min(0,run.Samples.Min(a=>Math.Min(a.Measured,a.Target)));
        Redraw();targetCursor=false;
        seq.Enabled=track.Enabled=true;
        title.Text=name;
        meta.Text=Studio.Join(run.Rule.Label(),run.Samples.Count.ToString("N0")+" samples","100 ms interval","SHA-256 "+run.Hash.Substring(0,16)+"\u2026");
        seq.Badge=run.Sequence.Verdict;seq.Detail=run.Sequence.Reason;
        track.Badge=run.Tracking.Verdict;track.Detail=run.Tracking.Reason;
        SelectSample(run.Tracking.Index);
    }
    void Save(object sender,EventArgs e){
        using(var d=new SaveFileDialog{Filter="Evidence (*.json)|*.json",FileName=Path.GetFileNameWithoutExtension(file)+"-evidence.json"}){
            if(d.ShowDialog()!=DialogResult.OK)return;
            try{File.WriteAllText(d.FileName,Report(run,file,run.Source));status.Text="Evidence saved to "+d.FileName;}
            catch(Exception ex){Studio.Tell(this,ex.Message,"Export failed");}
        }
    }
    void SelectSample(int index){
        selected=Math.Max(0,Math.Min(run.Samples.Count-1,index));var a=run.Samples[selected];
        if(a.Time<First || a.Time>First+Span){
            First=Math.Max(run.Samples[0].Time,Math.Min(a.Time-Span/2,run.Samples.Last().Time-Span));
            Redraw();
        }
        readout.Set(new[]{"Source row","Time","Target","Measured","Duty","Ready","Start"},
            new[]{a.Row.ToString(),a.Time.ToString("g")+" ms",a.Target.ToString("g5")+" rpm",a.Measured.ToString("g5")+" rpm",a.Duty.ToString("g4")+"%",a.Ready?"1":"0",a.Start?"1":"0"},
            Color.Empty,Color.Empty,Studio.Blue,Studio.Green);
        status.Text="Drag or use the arrow keys to inspect. Scroll to zoom. Double-click to fit.";
        plot.Invalidate();
    }
    double First,Span,Low,High;
    void Zoom(int px,double factor){
        if(run==null)return;
        double min=run.Samples[0].Time,max=run.Samples.Last().Time;
        double fraction=Math.Max(0,Math.Min(1,(px-85.0)/(plot.Width-117)));
        double span=Math.Min(max-min,Math.Max(400,Span*factor));
        First=Math.Max(min,Math.Min(max-span,First+fraction*(Span-span)));Span=span;
        Redraw();Pick(px);
    }
    void Pick(int px){
        if(run==null)return;
        double t=First+(px-85)*Span/(plot.Width-117);
        int lo=0,hi=run.Samples.Count-1;
        while(lo<hi){int m=(lo+hi)/2;if(run.Samples[m].Time<t)lo=m+1;else hi=m;}
        if(lo>0 && t-run.Samples[lo-1].Time<run.Samples[lo].Time-t)lo--;
        SelectSample(lo);
    }

    Bitmap cache;
    float X(double t){return 85+(float)((t-First)/Span)*(plot.Width-117);}
    float Y(double rpm){return 50+(float)((High-rpm)/(High-Low))*(plot.Height-206);}
    void Draw(object sender,PaintEventArgs e){
        if(run==null){
            e.Graphics.Clear(Studio.Surface);Studio.Box(e.Graphics,plot.ClientRectangle,8,Studio.Card,Studio.Line);
            Studio.Empty(e.Graphics,plot.ClientRectangle,"No run loaded","Open a drive log or evidence file to inspect its signals.");return;
        }
        if(plot.Width<160 || plot.Height<230)return;
        if(cache==null || cache.Size!=plot.Size){
            if(cache!=null)cache.Dispose();
            cache=new Bitmap(plot.Width,plot.Height);
            using(var g=Graphics.FromImage(cache))Render(g);
        }
        var a=run.Samples[selected];var x=X(a.Time);
        e.Graphics.DrawImageUnscaled(cache,0,0);
        using(var p=new Pen(Studio.Muted))e.Graphics.DrawLine(p,x,42,x,plot.Height-41);
        float y=Y(targetCursor?a.Target:a.Measured);
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        using(var halo=new SolidBrush(Studio.Card))e.Graphics.FillEllipse(halo,x-6,y-6,12,12);
        using(var brush=new SolidBrush(targetCursor?Studio.Blue:Studio.Green))e.Graphics.FillEllipse(brush,x-4,y-4,8,8);
    }
    void Render(Graphics g){
        g.Clear(Studio.Surface);
        int h=plot.Height,w=plot.Width;
        Studio.Box(g,new Rectangle(0,0,w,h),8,Studio.Card,Studio.Line);
        var samples=run.Samples;
        using(var grid=new Pen(Studio.Line))
        using(var rpm=new Pen(Studio.Green,2.4f))
        using(var target=new Pen(Studio.Blue,1.8f))
        using(var duty=new Pen(Studio.Orange,1.8f))
        using(var bit=new Pen(Studio.Muted,1.8f))
        using(var gap=new SolidBrush(Studio.FailBg))
        using(var band=new SolidBrush(Studio.BandBg)){
            var start=samples.First(a=>a.Start);
            float top=Y(start.Target*(1+(double)run.Rule.Band/100)),bottom=Y(start.Target*(1-(double)run.Rule.Band/100));
            if(start.Time<First+Span){float edge=X(Math.Max(First,start.Time));g.FillRectangle(band,edge,top,w-32-edge,bottom-top);}
            target.DashStyle=DashStyle.Dash;
            Studio.Key(g,new Rectangle(12,8,112,26),Studio.Green,false,"Measured",!targetCursor);
            Studio.Key(g,new Rectangle(130,8,140,26),Studio.Blue,true,"Target \u00b1"+run.Rule.Band+"%",targetCursor);
            Studio.Text(g,"Speed in rpm, time in ms",Studio.Small,new Rectangle(w-232,8,200,26),Studio.Muted,TextFormatFlags.Right);
            foreach(double v in Studio.Ticks(Low,High,Math.Max(2,(h-206)/42))){
                Studio.Text(g,v.ToString("G5"),Studio.Small,new Rectangle(8,(int)Y(v)-9,68,18),Studio.Muted,TextFormatFlags.Right);
                g.DrawLine(grid,85,Y(v),w-32,Y(v));
            }
            foreach(double t in Studio.Ticks(First,First+Span,8)){
                g.DrawLine(grid,X(t),h-41,X(t),h-37);
                Studio.Text(g,t.ToString("G7"),Studio.Small,new Rectangle((int)X(t)-40,h-33,80,18),Studio.Muted,TextFormatFlags.HorizontalCenter);
            }
            string[] lanes={"Duty %","Ready","Start"};int[] centre={h-130,h-84,h-52};
            for(int i=0;i<3;i++)Studio.Text(g,lanes[i],Studio.Small,new Rectangle(8,centre[i]-9,68,18),i==0?Studio.Orange:Studio.Muted,TextFormatFlags.Right);
            g.DrawLine(grid,85,h-117,w-32,h-117);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.SetClip(new Rectangle(85,42,w-116,h-82));
            for(int i=1;i<samples.Count;i++){
                var a=samples[i-1];var b=samples[i];if(b.Time<First)continue;if(a.Time>First+Span)break;
                float l=Math.Max(-w,X(a.Time)),r=Math.Min(2*w,X(b.Time));
                if(b.Time-a.Time>100.000001){
                    g.FillRectangle(gap,l,46,r-l,h-87);
                    Studio.Text(g,"Gap",Studio.Small,(int)l+6,50,Studio.Red);continue;
                }
                g.DrawLine(rpm,l,Y(a.Measured),r,Y(b.Measured));
                StepLine(g,target,l,r,Y(a.Target),Y(b.Target));
                StepLine(g,duty,l,r,h-117-(float)a.Duty*.24f,h-117-(float)b.Duty*.24f);
                StepLine(g,bit,l,r,h-(a.Ready?92:76),h-(b.Ready?92:76));
                StepLine(g,bit,l,r,h-(a.Start?60:44),h-(b.Start?60:44));
            }
        }
    }
    static void StepLine(Graphics g,Pen p,float l,float r,float a,float b){
        g.DrawLine(p,l,a,r,a);if(a!=b)g.DrawLine(p,r,a,r,b);
    }
    protected override void Dispose(bool disposing){
        if(disposing && cache!=null)cache.Dispose();
        base.Dispose(disposing);
    }
    public void ShowRecording(Run r,string name){ SetRun(r,name);External=false;export.Enabled=true; }
    public void LoadDriveExample(){
        if(!File.Exists(Demo))return;
        try{SetRun(Read(Demo),"Synthetic example - Nominal.csv");export.Enabled=true;}
        catch(Exception ex){status.Text=ex.Message;}
    }
    [STAThread] static void Main(string[] args){
        Application.EnableVisualStyles();
        if(args.Length==0){
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            var store=new RecoveryStore(ReviewWindow.RecoveryFolder);
            var shell=new ReviewWindow();
            shell.EnableRecovery(store);
            Application.ThreadException+=delegate(object sender,System.Threading.ThreadExceptionEventArgs e){shell.Unexpected(e.Exception);};
            AppDomain.CurrentDomain.UnhandledException+=delegate(object sender,UnhandledExceptionEventArgs e){
                store.Log("fatal",e.ExceptionObject as Exception);
            };
            shell.Navigate(0);Application.Run(shell);return;
        }
        var app=new Workbench();
        app.Shown+=delegate{app.Import(args[0]);};
        Application.Run(app);
    }
}
