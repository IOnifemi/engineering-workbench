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
    public int Size { get { lock(rows)return rows.Count; } }
    public Frame[] Tail(){
        lock(rows){
            int n=Math.Min(500,rows.Count);
            return rows.GetRange(rows.Count-n,n).ToArray();
        }
    }
    public void Collect(ILineSource source,CancellationToken token){
        using(source){
            var clock=Stopwatch.StartNew();
            while(Size<100001){
                token.ThrowIfCancellationRequested();
                string line=source.Next(token);
                if(line==null){
                    if(Size==0)throw new InvalidDataException("Recording has no frames.");
                    return;
                }
                Append(line,clock.Elapsed.TotalMilliseconds);
            }
        }
    }
    void Append(string line,double elapsed){
        var p=line.Split(',');
        var f=new Frame{Host=elapsed};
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
            rows.Add(f);
        }
    }
    public void Write(TextWriter output,bool audit){
        output.WriteLine((audit?"seq,host_elapsed_ms,":"")+"time_ms,encoder_count,duty_pct");
        lock(rows)foreach(var f in rows){
            if(audit)output.Write(String.Format(C,"{0},{1:R},",f.Seq,f.Host));
            output.WriteLine(String.Format(C,"{0:R},{1},{2:R}",f.Ms,f.Count,f.Duty));
        }
    }
}

public sealed class AcquisitionWindow:Form {
    readonly Button replay,live,stop,save,audit;
    readonly TextBox port;
    readonly ComboBox baud;
    readonly Label state,detail;
    readonly Scope scope;
    readonly System.Windows.Forms.Timer refresh=new System.Windows.Forms.Timer{Interval=100};
    Recording session=new Recording();
    CancellationTokenSource active;
    bool unsaved;
    static readonly Color Navy=Color.FromArgb(23,40,61),Teal=Color.FromArgb(0,119,110);
    T Add<T>(T c,int x,int y,int w,int h) where T:Control{
        c.SetBounds(x,y,w,h);Controls.Add(c);return c;
    }
    Button Btn(string text,int x,int y,int w,EventHandler click){
        var b=Add(new Button{Text=text,FlatStyle=FlatStyle.Flat,BackColor=Teal,ForeColor=Color.White},x,y,w,38);
        Studio.Style(b,text=="Replay CSV");b.Click+=click;return b;
    }
    public AcquisitionWindow(){
        Text="Acquisition | Engineering Workbench";StartPosition=FormStartPosition.CenterParent;
        Font=new Font("Segoe UI",10);ForeColor=Navy;BackColor=Color.FromArgb(240,244,248);
        ClientSize=new Size(980,610);MinimumSize=Size;
        Add(new Label{Text="Encoder acquisition",Font=new Font("Segoe UI",17,FontStyle.Bold)},22,14,370,42);
        save=Btn("Save encoder CSV",574,14,180,delegate{Save(false);});
        audit=Btn("Save timing CSV",764,14,190,delegate{Save(true);});
        replay=Btn("Replay CSV",24,78,150,delegate{
            using(var d=new OpenFileDialog{InitialDirectory=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"examples"),Filter="Encoder CSV|*.csv"}){
                if(d.ShowDialog(this)==DialogResult.OK){
                    string path=d.FileName;
                    Begin(()=>new ReplaySource(path),"Replay / "+Path.GetFileName(path));
                }
            }
        });
        Add(new Label{Text="Port"},212,86,43,28);
        port=Add(new TextBox{MaxLength=10},256,83,92,30);
        Add(new Label{Text="Baud"},368,86,53,28);
        baud=Add(new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList},422,83,123,30);
        baud.Items.AddRange(new object[]{9600,19200,38400,57600,115200,230400,460800,921600});baud.SelectedIndex=4;
        live=Btn("Open serial",565,78,187,delegate{
            string name=port.Text.Trim().ToUpperInvariant();int rate=(int)baud.SelectedItem;
            if(!System.Text.RegularExpressions.Regex.IsMatch(name,"^COM[1-9][0-9]{0,4}$")){
                state.Text="Enter an explicitly verified port such as COM5.";return;
            }
            if(MessageBox.Show(this,"Open "+name+" at "+rate+" baud, 8N1? Verify device identity and disable actuators first. Opening a port may reset the board.","Confirm passive capture",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.OK)
                Begin(()=>new SerialSource(name,rate),name+" / "+rate);
        });
        stop=Btn("Stop",764,78,190,delegate{if(active!=null)active.Cancel();});
        state=Add(new Label{Text="Offline. Replay an Encoder CSV or specify a verified serial port.",UseMnemonic=false,AutoEllipsis=true},24,135,930,45);
        detail=Add(new Label{Text="No active source"},24,166,932,54);
        scope=Add(new Scope(),24,220,932,317);
        scope.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
        var note=Add(new Label{Text="Last 500 frames   /   Device time in ms   /   Display refresh 10 Hz   /   Capture stops at 100,001 frames.\nSave before closing. Encoder analysis requires at least 32 uniform samples."},24,553,930,52);
        note.Anchor=AnchorStyles.Bottom|AnchorStyles.Left;
                save.Anchor=audit.Anchor=AnchorStyles.Top|AnchorStyles.Right;
        stop.ForeColor=Color.Firebrick;state.ForeColor=Studio.Muted;
        detail.Font=new Font("Consolas",10);detail.ForeColor=Navy;
        note.ForeColor=Studio.Muted;
        BackColor=Studio.Surface;
        state.ForeColor=Studio.Muted;
        live.Anchor=stop.Anchor=AnchorStyles.Top|AnchorStyles.Right;
        detail.Anchor=state.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
        detail.BackColor=Color.White;
        detail.TextAlign=ContentAlignment.MiddleLeft;
        detail.Padding=new Padding(14,0,0,0);
        refresh.Tick+=delegate{UpdateView();};Toggle();
        FormClosing+=delegate(object sender,FormClosingEventArgs e){
            if(active!=null){active.Cancel();e.Cancel=true;state.Text="Stopping capture. Review the recording before closing.";return;}
            e.Cancel=!CanDiscard();
        };
    }
    public event Action ActivityChanged;
    public bool RecordingActive {get{return active!=null;}}
    public bool HasRecording {get{return unsaved;}}
    public bool AllowExit(){
        if(active!=null){active.Cancel();return false;}
        return CanDiscard();
    }
    bool CanDiscard(){
        return !unsaved || MessageBox.Show(this,"Discard the unsaved recording?","Recording",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
    }
    void Toggle(){
        replay.Enabled=live.Enabled=port.Enabled=baud.Enabled=active==null;
        if(ActivityChanged!=null)ActivityChanged();stop.Enabled=active!=null;save.Enabled=audit.Enabled=active==null && session.Size>0;
    }
    void UpdateView(){
        var tail=session.Tail();scope.Set(tail);
        if(tail.Length==0){detail.Text="Waiting for first frame";return;}
        var f=tail.Last();
        detail.Text=String.Format("{0:N0} frames     |     Seq {1}     |     {2:g8} ms     |     Count {3}     |     Duty {4:g5}%",session.Size,f.Seq,f.Ms,f.Count,f.Duty);
    }
    public async void Begin(Func<ILineSource> factory,string name){
        if(active!=null || !CanDiscard())return;
        active=new CancellationTokenSource();var token=active.Token;
        session=new Recording();Toggle();UpdateView();refresh.Start();
        state.ForeColor=Navy;state.Text=name+"   /   Acquiring";
        try{
            await Task.Run(()=>session.Collect(factory(),token));
            state.Text=name+(session.Size==100001?"   /   Frame limit reached":"   /   Complete");
        }catch(OperationCanceledException){state.Text=name+"   /   Stopped";}
        catch(Exception ex){state.ForeColor=Color.Firebrick;state.Text="Capture fault. "+ex.Message+" Only preceding valid frames retained.";}
        finally{
            refresh.Stop();active.Dispose();active=null;unsaved=session.Size>0;Toggle();UpdateView();
        }
    }
    void Save(bool timing){
        using(var d=new SaveFileDialog{Filter="CSV|*.csv",FileName=timing?"timing.csv":"encoder.csv"}){
            if(d.ShowDialog(this)!=DialogResult.OK)return;
            try{
                using(var file=new FileStream(d.FileName,FileMode.CreateNew,FileAccess.Write))
                using(var writer=new StreamWriter(file))session.Write(writer,timing);
                unsaved=false;Toggle();detail.Text="Saved "+d.FileName;
            }catch(Exception ex){MessageBox.Show(this,ex.Message+" Choose a new filename.");}
        }
    }
    protected override void Dispose(bool disposing){if(disposing)refresh.Dispose();base.Dispose(disposing);}
    sealed class Scope:Control{
        Recording.Frame[] frames=new Recording.Frame[0];
        public Scope(){DoubleBuffered=true;BackColor=Color.White;}
        public void Set(Recording.Frame[] values){frames=values;Invalidate();}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            if(frames.Length<2){Studio.Empty(g,ClientRectangle,"Ready for input","Replay an encoder CSV or open a verified serial port.");return;}
            long min=frames.Min(f=>f.Count),max=frames.Max(f=>f.Count);
            int mid=Height/2;
            g.DrawString("Encoder counts   "+min+" to "+max,Font,Brushes.Teal,16,9);
            g.DrawString("Duty   -100 to +100%",Font,Brushes.RoyalBlue,16,mid+2);
            g.DrawLine(Pens.LightGray,18,mid+mid/2,Width-18,mid+mid/2);
            g.DrawString(frames.First().Ms+" ms",Font,Brushes.SlateGray,16,Height-28);
            g.DrawString(frames.Last().Ms+" ms",Font,Brushes.SlateGray,Width-160,Height-28);
            using(var a=new Pen(Teal,2))using(var b=new Pen(Color.RoyalBlue,2)){
                for(int i=1;i<frames.Length;i++){
                    float step=(Width-36f)/(frames.Length-1),x=18+step*i;
                    var l=frames[i-1];var r=frames[i];
                    float scale=(mid-55f)/Math.Max(1L,max-min);
                    g.DrawLine(a,x-step,mid-14-(l.Count-min)*scale,x,mid-14-(r.Count-min)*scale);
                    float y=mid+mid/2,dy=(mid-70f)/200;
                    g.DrawLine(b,x-step,y-(float)l.Duty*dy,x,y-(float)l.Duty*dy);
                    g.DrawLine(b,x,y-(float)l.Duty*dy,x,y-(float)r.Duty*dy);
                }
            }
        }
    }
}
