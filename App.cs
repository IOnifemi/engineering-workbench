using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Threading.Tasks;

public class Workbench : Form {
    static readonly Color Ink = Color.FromArgb(23,40,61), Muted = Color.FromArgb(79,99,119),
        Teal = Color.FromArgb(0,119,110), Blue = Color.FromArgb(57,93,202);
    Run run;
    string file;
    int selected;
    bool targetCursor;
    Button open, export, seq, track;
    Label title, meta, cursor, status;
    Plot plot;
    Panel bar;
    const string Revision = "DRIVE-01 / 1.0";
    class Plot : Control {
        public Plot(){DoubleBuffered=true; BackColor=Color.White; TabStop=true;}
    }
    Label Caption(string text,float size,Color color,bool bold=false){
        var l=new Label{Text=text,ForeColor=color,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),
            TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,UseMnemonic=false};
        Controls.Add(l); return l;
    }
    Button ActionButton(string text,Color bg,Color fg,EventHandler action){
        var b=new Button{Text=text,BackColor=bg,ForeColor=fg,FlatStyle=FlatStyle.Flat,
            Font=new Font("Segoe UI",10,FontStyle.Bold),Cursor=Cursors.Hand,UseMnemonic=false};
        b.FlatAppearance.BorderSize=0; b.Click+=action; Controls.Add(b);return b;
    }
    public Workbench(){
        Text="Drive verification | Engineering Workbench";
        BackColor=Color.FromArgb(240,244,248); ForeColor=Ink; Font=new Font("Segoe UI",10);
        MinimumSize=new Size(960,700); Size=new Size(1200,810); StartPosition=FormStartPosition.CenterScreen;
        bar=new Panel{BackColor=Studio.Surface};Controls.Add(bar);
        title=Caption("Drive viewer",17,Ink,true);var brand=title;
        brand.Parent=bar;brand.SetBounds(26,0,278,66);
        open=ActionButton("Open run",Teal,Color.White,Open);
        export=ActionButton("Export evidence",Color.White,Ink,Save);
        open.Parent=export.Parent=bar;
        Studio.Style(open,true);Studio.Style(export);BackColor=Studio.Surface;
        meta=Caption("",10,Muted);
        seq=ActionButton("",Color.White,Ink,delegate{SelectSample(run.Sequence.Index);});
        track=ActionButton("",Color.White,Ink,delegate{SelectSample(run.Tracking.Index);});
        foreach(var b in new[]{seq,track}){
            b.TextAlign=ContentAlignment.MiddleLeft;b.Padding=new Padding(12,0,10,0);b.AutoEllipsis=true;
        }
        plot=new Plot();Controls.Add(plot);plot.Paint+=Draw;
        plot.Cursor=Cursors.Cross;
        plot.MouseWheel+=(s,e)=>Zoom(e.X,e.Delta>0?.65:1.54);
        plot.DoubleClick+=delegate{Zoom(plot.Width/2,double.PositiveInfinity);};
        plot.MouseDown+=(s,e)=>{plot.Focus();if(e.Y<40){targetCursor=e.X>=280;if(cache!=null){cache.Dispose();cache=null;}plot.Invalidate();}else Pick(e.X);};
        plot.MouseMove+=(s,e)=>{if(e.Button==MouseButtons.Left && e.Y>=40)Pick(e.X);};
        cursor=Caption("",10,Ink,true); status=Caption("",9,Muted);
        Resize+=delegate{Arrange();};Arrange();
        KeyPreview=true;
        KeyDown+=(s,e)=>{
            if(e.Control && e.KeyCode==Keys.O){Open(s,e);e.Handled=true;}
            if(run!=null && (e.KeyCode==Keys.Left || e.KeyCode==Keys.Right)){
                SelectSample(selected+(e.KeyCode==Keys.Left?-1:1));e.SuppressKeyPress=true;
            }
        };
        export.Enabled=seq.Enabled=track.Enabled=false;
        title.Text="Drive verification";meta.Text="Open a drive log to begin.";
    }
    void Arrange(){
        int w=ClientSize.Width,h=ClientSize.Height;
        bar.SetBounds(0,0,w,66); open.SetBounds(w-308,14,116,38);export.SetBounds(w-180,14,154,38);
        title.SetBounds(24,0,w-354,66);meta.SetBounds(24,64,w-48,26);
        seq.SetBounds(24,104,(w-62)/2,82);track.SetBounds((w+14)/2,104,(w-62)/2,82);
        plot.SetBounds(24,202,w-48,h-287);cursor.SetBounds(27,h-81,w-54,39);
        status.SetBounds(27,h-43,w-54,33);plot.Invalidate();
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
            var cancel=new System.Threading.CancellationTokenSource(); pending=cancel; open.Enabled=true; open.Text="Cancel"; Run next=await Task.Run(()=>Read(path,cancel.Token)); if(cancel.IsCancellationRequested)return;
            if(IsDisposed)return;
            SetRun(next,Path.GetFileName(path));
        }catch(OperationCanceledException){status.Text="Import cancelled.";}
        catch(Exception ex){
            status.Text=run==null?"No file loaded.":"Import failed. Previous run retained.";
            MessageBox.Show(this,ex.Message,"Cannot open run",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }finally{if(pending!=null)pending.Dispose();pending=null;open.Text="Open run";open.Enabled=true;export.Enabled=run!=null;}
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
        if(cache!=null){cache.Dispose();cache=null;}
        seq.Enabled=track.Enabled=true;
        title.Text="Drive viewer    /    "+name;
        meta.Text=run.Rule.Label()+"     |     "+run.Samples.Count+" samples     |     100 ms interval     |     "+run.Rule.Tracking();
        Describe(seq,"01   Start permissive",run.Sequence);Describe(track,"02   Speed tracking",run.Tracking);
        SelectSample(run.Tracking.Index);
    }
    void Describe(Button b,string label,Check c){
        b.ForeColor=c.Verdict=="PASS"?Teal:c.Verdict=="FAIL"?Color.Firebrick:Color.DarkGoldenrod;
        b.Text=label+"      "+c.Verdict+Environment.NewLine+c.Reason;
        b.AccessibleDescription=c.Reason;
    }
    void Save(object sender,EventArgs e){
        using(var d=new SaveFileDialog{Filter="Evidence (*.json)|*.json",FileName=Path.GetFileNameWithoutExtension(file)+"-evidence.json"}){
            if(d.ShowDialog()!=DialogResult.OK)return;
            try{File.WriteAllText(d.FileName,Report(run,file,run.Source));status.Text="Evidence saved to "+d.FileName;}
            catch(Exception ex){MessageBox.Show(this,ex.Message,"Export failed");}
        }
    }
    void SelectSample(int index){
        selected=Math.Max(0,Math.Min(run.Samples.Count-1,index));var a=run.Samples[selected];
        if(a.Time<First || a.Time>First+Span){
            First=Math.Max(run.Samples[0].Time,Math.Min(a.Time-Span/2,run.Samples.Last().Time-Span));
            if(cache!=null){cache.Dispose();cache=null;}
        }
        cursor.Text=String.Format("Row {0}     |     {1:g} ms     |     Target {2:g} rpm     |     Measured {3:g} rpm     |     Duty {4:g}%     |     Ready {5}     Start {6}",a.Row,a.Time,a.Target,a.Measured,a.Duty,a.Ready?1:0,a.Start?1:0);
        status.Text="Drag to inspect. Scroll to zoom. Double-click to fit.     |     SHA-256  "+run.Hash.Substring(0,16)+"...";
        plot.Invalidate();
    }
    double First,Span,Low,High;
    void Zoom(int px,double factor){
        if(run==null)return;
        double min=run.Samples[0].Time,max=run.Samples.Last().Time;
        double fraction=Math.Max(0,Math.Min(1,(px-85.0)/(plot.Width-117)));
        double span=Math.Min(max-min,Math.Max(400,Span*factor));
        First=Math.Max(min,Math.Min(max-span,First+fraction*(Span-span)));Span=span;
        if(cache!=null){cache.Dispose();cache=null;}
        Pick(px);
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
        if(run==null)return;
        if(cache==null || cache.Size!=plot.Size){
            if(cache!=null)cache.Dispose();
            cache=new Bitmap(plot.Width,plot.Height);
            using(var g=Graphics.FromImage(cache))Render(g);
        }
        var a=run.Samples[selected];var x=X(a.Time);
        e.Graphics.DrawImageUnscaled(cache,0,0);
        using(var p=new Pen(Ink,1)){p.DashStyle=DashStyle.Dot;e.Graphics.DrawLine(p,x,42,x,plot.Height-41);}
        e.Graphics.FillEllipse(Brushes.White,x-6,Y(targetCursor?a.Target:a.Measured)-6,12,12);
        using(var brush=new SolidBrush(targetCursor?Blue:Teal))e.Graphics.FillEllipse(brush,x-4,Y(targetCursor?a.Target:a.Measured)-4,8,8);
    }
    void Render(Graphics g){
        g.Clear(Color.White);
        int h=plot.Height,w=plot.Width;
        var samples=run.Samples;
        using(var grid=new Pen(Color.FromArgb(223,231,238)))
        using(var rpm=new Pen(Teal,2.7f))
        using(var target=new Pen(Blue,2))
        using(var duty=new Pen(Color.DarkOrange,2))
        using(var bit=new Pen(Ink,2))
        using(var muted=new SolidBrush(Muted))
        using(var small=new Font("Segoe UI",9))
        using(var band=new SolidBrush(Color.FromArgb(230,240,255))){
            var start=samples.First(a=>a.Start);
            float top=Y(start.Target*(1+(double)run.Rule.Band/100)),bottom=Y(start.Target*(1-(double)run.Rule.Band/100));
            if(start.Time<First+Span){float edge=X(Math.Max(First,start.Time));g.FillRectangle(band,edge,top,w-32-edge,bottom-top);}
            target.DashStyle=DashStyle.Dash;
            g.DrawString("Speed (rpm)",Font,muted,16,13);
            g.FillRectangle(Brushes.AliceBlue,targetCursor?282:146,6,145,33);
            g.DrawLine(rpm,155,23,182,23);g.DrawString("Measured",small,muted,188,14);
            g.DrawLine(target,290,23,319,23);g.DrawString("Target  +/- "+run.Rule.Band+"%",small,muted,325,14);
            g.DrawString("Time (ms)",small,muted,w-100,14);
            for(int i=0;i<=4;i++){
                double v=Low+(High-Low)*i/4;
                g.DrawString(v.ToString("0.#"),small,muted,16,Y(v)-8);
                g.DrawLine(grid,85,Y(v),w-32,Y(v));
            }
            for(int i=0;i<=7;i++){
                double t=First+Span*i/7;
                g.DrawLine(grid,X(t),45,X(t),h-41);
                var label=t.ToString("0.#");
                g.DrawString(label,small,muted,X(t)-g.MeasureString(label,small).Width/2,h-32);
            }
            g.DrawString("Duty %",small,muted,16,h-130);
            g.DrawString("Ready",small,muted,16,h-92);
            g.DrawString("Start",small,muted,16,h-60);
            g.DrawLine(grid,85,h-117,w-32,h-117);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.SetClip(new Rectangle(85,42,w-116,h-82));
            for(int i=1;i<samples.Count;i++){
                var a=samples[i-1];var b=samples[i];if(b.Time<First)continue;if(a.Time>First+Span)break;
                float l=Math.Max(-w,X(a.Time)),r=Math.Min(2*w,X(b.Time));
                if(b.Time-a.Time>100.000001){
                    g.FillRectangle(Brushes.MistyRose,l,46,r-l,h-87);continue;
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
    public void ShowRecording(Run r,string name){ SetRun(r,name);export.Enabled=true; }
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
