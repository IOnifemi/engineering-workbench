using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

// Owns one bundled interpreter process. Messages arrive on a reader thread, one JSON object per line.
public sealed class PythonSession:IDisposable {
    readonly Process process;
    bool closed;
    public static string Interpreter {get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"python","python.exe");}}
    public static bool Available {get{return File.Exists(Interpreter);}}
    static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=int.MaxValue};}
    public PythonSession(Action<Dictionary<string,object>> message,Action<string> exited){
        string bridge;
        using(var reader=new StreamReader(typeof(PythonSession).Assembly.GetManifestResourceStream("bridge.py")))bridge=reader.ReadToEnd();
        // -I ignores user site-packages and PYTHON* variables, so behaviour matches the bundled runtime everywhere.
        // With a UTF-8 console code page, .NET Framework puts a byte order mark on the child's input before anything we write, so the first line drops it.
        process=new Process{EnableRaisingEvents=true,StartInfo=new ProcessStartInfo(Interpreter,"-I -B -u -X utf8 -c \"import sys,json;exec(compile(json.loads(sys.stdin.readline().lstrip(chr(65279))),'bridge','exec'))\""){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8,
            RedirectStandardError=true,StandardErrorEncoding=Encoding.UTF8,
            WorkingDirectory=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)}};
        process.Start();
        // Only startup failures and native crashes reach stderr. Drain it, keep the tail for the window and pass it on to any console.
        var errors=new Queue<string>();
        var drain=new Thread(delegate(){
            try{
                string line;
                while((line=process.StandardError.ReadLine())!=null){
                    Console.Error.WriteLine(line);
                    lock(errors){errors.Enqueue(line.Length>500?line.Substring(0,500):line);if(errors.Count>20)errors.Dequeue();}
                }
            }catch(IOException){}
        }){IsBackground=true,Name="Python errors"};
        drain.Start();
        var thread=new Thread(delegate(){
            try{
                string line;
                while((line=process.StandardOutput.ReadLine())!=null){
                    var data=Json().DeserializeObject(line) as Dictionary<string,object>;
                    if(data!=null)message(data);
                }
            }catch(Exception e){if(!closed)message(new Dictionary<string,object>{{"t","err"},{"s",e.Message+"\n"}});}
            string status=process.WaitForExit(2000)?"Exit code "+process.ExitCode:"The process stopped responding";
            drain.Join(2000);
            lock(errors)exited(status+"\n"+string.Concat(errors.Select(x=>x+"\n")));
        }){IsBackground=true,Name="Python output"};
        thread.Start();
        Send(bridge);
    }
    // Never blocks the window on a busy interpreter: one worker writes queued lines in order.
    void Send(object data){
        var bytes=Encoding.UTF8.GetBytes(Json().Serialize(data)+"\n");
        lock(outbox){
            outbox.Enqueue(bytes);
            if(writing)return;
            writing=true;
        }
        ThreadPool.QueueUserWorkItem(delegate{
            while(true){
                byte[] next;
                lock(outbox){if(outbox.Count==0){writing=false;return;}next=outbox.Dequeue();}
                try{var s=process.StandardInput.BaseStream;s.Write(next,0,next.Length);s.Flush();}
                catch(IOException){}catch(InvalidOperationException){}
            }
        });
    }
    readonly Queue<byte[]> outbox=new Queue<byte[]>();
    bool writing;
    public void Run(string code,string name,bool show,string folder){Send(new{op="run",code=code,name=name,show=show,folder=folder});}
    public void Active(int index){Send(new{op="active",active=index});}
    public void Stop(){Send(new{op="stop"});}
    public void Recordings(IList<string> names,IList<Run> runs,int active){
        Send(new{op="data",active=active,runs=runs.Select((r,i)=>new{name=names[i],start_check=r.Sequence.Verdict,speed_check=r.Tracking.Verdict,
            time=r.Samples.Select(s=>s.Time).ToArray(),target=r.Samples.Select(s=>s.Target).ToArray(),measured=r.Samples.Select(s=>s.Measured).ToArray(),
            duty=r.Samples.Select(s=>s.Duty).ToArray(),ready=r.Samples.Select(s=>s.Ready?1:0).ToArray(),start=r.Samples.Select(s=>s.Start?1:0).ToArray()}).ToArray()});
    }
    public void Dispose(){
        if(closed)return;closed=true;
        try{if(!process.HasExited)process.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
    }
}

// Script editor, command window, variables and a native figure around the bundled interpreter.
public sealed class PythonWindow:StudioForm {
    const string Starter="# The active recording is `run`. All recordings are in `runs`.\r\nt = run.time - run.time[0]\r\nplot(t, run.target, t, run.measured)\r\ntitle(run.name); xlabel(\"ms\"); ylabel(\"rpm\")\r\nlegend(\"Target\", \"Measured\")\r\n\r\nprint(\"Peak\", run.measured.max(), \"rpm\")\r\n";
    readonly StudioButton execute,stop,open,save,reset,scriptTab,figureTab;
    readonly Label heading,about,variablesTitle,consoleTitle,prompt;
    readonly TextBox editor,input;
    readonly RichTextBox console;
    readonly StudioListBox variables;
    readonly FigureView figure;
    readonly List<string[]> rows=new List<string[]>();
    readonly List<string> past=new List<string>();
    readonly System.Windows.Forms.Timer patience=new System.Windows.Forms.Timer{Interval=2000};
    PythonSession session;
    IList<Run> runs=new List<Run>();
    IList<string> names=new List<string>();
    int active,recall,generation;
    string path;
    bool busy,edited,loading,showFigure;
    public bool Busy {get{return busy;}}
    public bool Ready {get{return started;}}
    public bool Failed {get{return failed;}}
    public string Output {get{return console.Text;}}
    public int FigureLines {get{return figure.Count;}}
    T Add<T>(T c) where T:Control{Controls.Add(c);return c;}
    Label TextAt(string text,Font font,Color color){return Add(new Label{Text=text,Font=font,ForeColor=color,TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false,AutoEllipsis=true});}
    StudioButton Act(string text,ButtonKind kind,Action action){
        var b=Add(new StudioButton{Text=text,Kind=kind});
        b.Click+=delegate{try{action();}catch(Exception e){Studio.Tell(this,e.Message,"Cannot complete this action");}};return b;
    }
    public PythonWindow(){
        Text="Python | Engineering Workbench";ClientSize=new Size(1070,700);MinimumSize=Size;
        Studio.HeaderRule(this);Studio.RailRule(this);
        heading=TextAt("Python",Studio.Title,Studio.Ink);heading.SetBounds(24,14,300,28);
        about=TextAt("",Studio.Small,Studio.Muted);about.SetBounds(24,43,300,20);
        open=Act("Open script",ButtonKind.Secondary,OpenScript);save=Act("Save script",ButtonKind.Secondary,delegate{SaveScript();});
        stop=Act("Stop",ButtonKind.Danger,StopRun);execute=Act("Run script",ButtonKind.Primary,RunScript);execute.Glyph="\uE768";
        variablesTitle=TextAt("Variables",Studio.Small,Studio.Muted);variablesTitle.SetBounds(24,90,120,22);
        reset=Act("Reset",ButtonKind.Ghost,Restart);reset.SetBounds(Studio.RailWidth-82,86,68,28);
        variables=Add(new StudioListBox{ItemHeight=46,AccessibleName="Variables"});
        variables.Row=(g,r,i,on)=>{
            var v=rows[i];string kind=v[1]+(v[2]=="1" || v[2]==""?"":"  "+v[2]);int w=Studio.Width(kind,Studio.Small);
            Studio.Text(g,v[0],Studio.Mono,new Rectangle(10,5,r.Width-w-30,18),Studio.Ink);
            Studio.Text(g,kind,Studio.Small,new Rectangle(r.Width-w-10,5,w+2,18),Studio.Muted);
            Studio.Text(g,v[3],Studio.Small,new Rectangle(10,24,r.Width-16,17),Studio.Muted);
        };
        variables.DoubleClick+=delegate{if(variables.SelectedIndex>=0 && !busy)Execute(rows[variables.SelectedIndex][0]);};
        scriptTab=Act("Script",ButtonKind.Tab,delegate{ShowPane(false);});figureTab=Act("Figure",ButtonKind.Tab,delegate{ShowPane(true);});
        editor=Studio.Field(this,new TextBox{Multiline=true,AcceptsTab=true,AcceptsReturn=true,WordWrap=false,ScrollBars=ScrollBars.Both,MaxLength=2000000,Font=Studio.Mono,AccessibleName="Script"},0,0,300,200);
        editor.TextChanged+=delegate{if(!loading){edited=true;Describe();}};
        editor.KeyDown+=delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Tab && !e.Shift){editor.SelectedText="    ";e.SuppressKeyPress=true;}};
        editor.KeyPress+=delegate(object s,KeyPressEventArgs e){if(e.KeyChar=='\t')e.Handled=true;else if(e.KeyChar=='\r'){e.Handled=true;NewLine();}};
        figure=Add(new FigureView());
        consoleTitle=TextAt("Command window",Studio.Small,Studio.Muted);
        console=Add(new RichTextBox{ReadOnly=true,BorderStyle=BorderStyle.None,BackColor=Studio.Card,ForeColor=Studio.Ink,Font=Studio.Mono,DetectUrls=false,WordWrap=true,HideSelection=false,ScrollBars=RichTextBoxScrollBars.Vertical,AccessibleName="Command window"});
        Native.Dark(console);
        prompt=TextAt(">>>",Studio.Mono,Studio.Accent);prompt.BackColor=Studio.Card;
        input=Add(new TextBox{BorderStyle=BorderStyle.None,BackColor=Studio.Card,ForeColor=Studio.Ink,Font=Studio.Mono,AccessibleName="Python command"});
        Native.Cue(input,"Type a command and press Enter");
        input.KeyDown+=Typed;
        Paint+=delegate(object s,PaintEventArgs e){
            var r=Rectangle.FromLTRB(console.Left-12,console.Top-8,console.Right+6,input.Bottom+10);
            Studio.Box(e.Graphics,r,8,Studio.Card,input.Focused?Studio.Accent:Studio.Line);
            using(var p=new Pen(Studio.Line))e.Graphics.DrawLine(p,r.Left+1,input.Top-9,r.Right-2,input.Top-9);
        };
        input.GotFocus+=delegate{Invalidate();};input.LostFocus+=delegate{Invalidate();};
        patience.Tick+=delegate{patience.Stop();if(busy){Write("The command did not respond, so the interpreter was restarted. Variables were cleared.\n",Studio.Gold);Launch();}};
        loading=true;editor.Text=Starter;loading=false;editor.Select(0,0);
        Resize+=delegate{Arrange();};
        if(!PythonSession.Available){
            about.Text="Runtime not included in this build";
            Write("The Python runtime is missing from this build.\nRun GetPython.ps1 in the source folder, then rebuild.\n",Studio.Gold);
        }else Launch();
        Toggle();Arrange();
    }
    void Arrange(){
        int w=ClientSize.Width,h=ClientSize.Height,x=Studio.RailWidth+Studio.Gutter,cw=w-x-24;
        about.Width=heading.Width=Studio.Actions(w-24,20,open,save,stop,execute)-40;
        variables.SetBounds(14,118,Studio.RailWidth-28,Math.Max(40,h-132));
        int top=128,lower=Math.Max(190,(h-Studio.HeaderHeight)*42/100),upper=h-top-lower-14;
        bool wide=cw>=820;
        scriptTab.SetBounds(x,Studio.HeaderHeight+6,scriptTab.Fit(),34);
        int half=wide?(cw-16)*52/100:cw,right=wide?x+half+16:x;
        figureTab.SetBounds(wide?right:scriptTab.Right,Studio.HeaderHeight+6,figureTab.Fit(),34);
        scriptTab.Selected=wide || !showFigure;figureTab.Selected=wide || showFigure;
        editor.Visible=wide || !showFigure;figure.Visible=wide || showFigure;
        Studio.PlaceField(editor,x,top,half,upper);
        figure.SetBounds(right,top,wide?cw-half-16:cw,upper);
        int y=top+upper+8;
        consoleTitle.SetBounds(x+2,y,300,20);
        input.SetBounds(x+46,h-24-26,cw-60,input.PreferredHeight);prompt.SetBounds(x+12,input.Top-1,32,18);
        console.SetBounds(x+12,y+32,cw-18,Math.Max(30,input.Top-9-(y+32)-4));
        Invalidate();
    }
    void ShowPane(bool plot){showFigure=plot;Arrange();}
    // Keeps the indentation of the current line, one level deeper after a colon.
    void NewLine(){
        int start=editor.GetFirstCharIndexOfCurrentLine(),end=editor.SelectionStart;
        string line=editor.Text.Substring(start,Math.Max(0,end-start));
        string indent=new string(line.TakeWhile(c=>c==' ').ToArray());
        editor.SelectedText="\r\n"+indent+(line.TrimEnd().EndsWith(":")?"    ":"");
    }
    void Describe(){save.Text=edited?"Save script *":"Save script";scriptTab.Text=path==null?"Script":Path.GetFileName(path);Arrange();}
    void Launch(){
        if(session!=null)session.Dispose();
        int mine=++generation;busy=started=failed=false;patience.Stop();rows.Clear();variables.Items.Clear();about.Text="Starting";
        if(!IsHandleCreated)CreateHandle();
        Action<Action> post=a=>{try{if(!IsDisposed)BeginInvoke(new Action(delegate{if(mine==generation && !IsDisposed)a();}));}catch(InvalidOperationException){}};
        session=new PythonSession(m=>post(()=>Receive(m)),detail=>post(()=>Exited(detail)));
        if(runs.Count>0)session.Recordings(names,runs,active);
        Toggle();
    }
    void Exited(string detail){
        if(started){Write("The interpreter closed and was restarted. Variables were cleared.\n"+detail,Studio.Gold);Launch();return;}
        // Never ready: do not restart in a loop, and do not accept commands that nothing will answer.
        session.Dispose();session=null;failed=true;busy=false;patience.Stop();about.Text="The Python runtime did not start";
        Write("The Python runtime did not start. Select Reset to try again.\n"+detail,Studio.Red);Toggle();
    }
    bool started,failed;
    void Receive(Dictionary<string,object> m){
        switch((string)m["t"]){
            case "ready":
                started=true;
                about.Text=Studio.Join("Python "+m["python"],(string)m["numpy"]==""?"":"NumPy "+m["numpy"],"Bundled, offline","Scripts run with your Windows permissions");break;
            case "out":Write((string)m["s"],Studio.Ink);break;
            case "err":Write((string)m["s"],Studio.Red);break;
            case "vars":
                string keep=variables.SelectedIndex>=0?rows[variables.SelectedIndex][0]:null;
                rows.Clear();rows.AddRange(((IEnumerable)m["rows"]).Cast<object[]>().Select(r=>r.Select(v=>Convert.ToString(v)).ToArray()));
                variables.BeginUpdate();variables.Items.Clear();
                foreach(var r in rows)variables.Items.Add(r[0]+", "+r[1]+", "+r[3]);
                variables.SelectedIndex=rows.FindIndex(r=>r[0]==keep);variables.EndUpdate();break;
            case "plot":
                figure.Set(m);if(figure.Count>0 && !showFigure){showFigure=true;Arrange();}break;
            case "done":
                busy=false;patience.Stop();Toggle();break;
        }
    }
    void Toggle(){
        bool ready=session!=null && !busy;
        execute.Enabled=ready;stop.Enabled=busy;reset.Enabled=PythonSession.Available;input.ReadOnly=!ready;
        execute.Text=busy?"Running":"Run script";Arrange();
    }
    void Write(string text,Color color){
        if(console.TextLength>600000){console.ReadOnly=false;console.Select(0,300000);console.SelectedText="";console.ReadOnly=true;}
        console.Select(console.TextLength,0);console.SelectionColor=color;console.AppendText(text);console.ScrollToCaret();
    }
    void Typed(object sender,KeyEventArgs e){
        if(e.KeyCode==Keys.Enter){
            e.SuppressKeyPress=true;string code=input.Text;
            if(busy || session==null || code.Trim()=="")return;
            if(past.Count==0 || past.Last()!=code)past.Add(code);recall=past.Count;input.Clear();Execute(code);
        }else if((e.KeyCode==Keys.Up || e.KeyCode==Keys.Down) && past.Count>0){
            recall=Math.Max(0,Math.Min(past.Count,recall+(e.KeyCode==Keys.Up?-1:1)));
            input.Text=recall<past.Count?past[recall]:"";input.Select(input.TextLength,0);e.SuppressKeyPress=true;
        }
    }
    public void Execute(string code){
        if(busy || session==null)return;
        Write(">>> "+code+"\n",Studio.Muted);Begin(code,"<command>",true);
    }
    public void RunScript(){
        if(busy || session==null)return;
        Write("Running "+(path==null?"script":Path.GetFileName(path))+"\n",Studio.Muted);
        Begin(editor.Text,path==null?"<script>":Path.GetFileName(path),false);
    }
    void Begin(string code,string name,bool show){busy=true;Toggle();session.Run(code.Replace("\r\n","\n"),name,show,path==null?null:Path.GetDirectoryName(path));}
    // Asks Python to stop first. Native code that ignores the request is ended after two seconds.
    public void StopRun(){if(!busy)return;session.Stop();patience.Start();}
    void Restart(){
        if(!Studio.Ask(this,"All variables and the current figure will be cleared. The script is kept.","Reset the interpreter?","Reset"))return;
        figure.Clear();console.Clear();Launch();
    }
    // Keeps `run` and `runs` in step with the open project.
    public void Use(IList<string> labels,IList<Run> recordings,int index){
        bool same=runs.SequenceEqual(recordings) && names.SequenceEqual(labels);
        if(same && active==index)return;
        names=labels.ToList();runs=recordings.ToList();active=index;
        if(session==null)return;
        if(same)session.Active(index);else session.Recordings(names,runs,active);
    }
    bool KeepScript(){return !edited || Studio.Ask(this,"Changes to "+(path==null?"this script":Path.GetFileName(path))+" have not been saved.","Discard script changes?","Discard changes",true);}
    public bool AllowExit(){return KeepScript();}
    void OpenScript(){
        if(!KeepScript())return;
        using(var d=new OpenFileDialog{Filter="Python script|*.py|All files|*.*"}){
            if(d.ShowDialog(this)!=DialogResult.OK)return;
            if(new FileInfo(d.FileName).Length>1000000)throw new IOException("Scripts can be up to 1 MB.");
            string text=File.ReadAllText(d.FileName).Replace("\r\n","\n").Replace("\n","\r\n");
            loading=true;editor.Text=text;loading=false;path=d.FileName;edited=false;showFigure=false;Describe();
        }
    }
    void SaveScript(){
        string next=path;
        if(next==null)using(var d=new SaveFileDialog{Filter="Python script|*.py",FileName="analysis.py"}){if(d.ShowDialog(this)!=DialogResult.OK)return;next=d.FileName;}
        File.WriteAllText(next,editor.Text,new UTF8Encoding(false));path=next;edited=false;Describe();
    }
    protected override bool ProcessCmdKey(ref Message m,Keys k){
        if(k==Keys.F5){RunScript();return true;}
        if(k==(Keys.Control|Keys.C) && busy && !(ActiveControl==console && console.SelectionLength>0) && !(ActiveControl==editor && editor.SelectionLength>0)){StopRun();return true;}
        return base.ProcessCmdKey(ref m,k);
    }
    protected override void Dispose(bool disposing){
        if(disposing){generation++;patience.Dispose();if(session!=null)session.Dispose();}
        base.Dispose(disposing);
    }

    sealed class FigureView:Control {
        sealed class Line {public string Name;public double[] X;public double?[] Y;}
        static readonly Color[] Palette={Studio.Blue,Studio.Green,Studio.Orange,Studio.Violet,Studio.Gold,Studio.Red};
        readonly List<Line> lines=new List<Line>();
        string title="",x="",y="";
        int cursor=-1;
        public int Count {get{return lines.Count;}}
        public FigureView(){DoubleBuffered=true;ResizeRedraw=true;BackColor=Studio.Card;}
        public void Clear(){lines.Clear();title=x=y="";Invalidate();}
        static double Number(object o){return Convert.ToDouble(o,System.Globalization.CultureInfo.InvariantCulture);}
        public void Set(Dictionary<string,object> m){
            lines.Clear();title=(string)m["title"];x=(string)m["x"];y=(string)m["y"];
            foreach(Dictionary<string,object> s in (IEnumerable)m["series"])
                lines.Add(new Line{Name=(string)s["label"],X=((object[])s["x"]).Select(Number).ToArray(),Y=((object[])s["y"]).Select(v=>v==null?(double?)null:Number(v)).ToArray()});
            Invalidate();
        }
        protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);cursor=e.X;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);cursor=-1;Invalidate();}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(Parent.BackColor);Studio.Box(g,ClientRectangle,8,Studio.Card,Studio.Line);
            var values=lines.SelectMany(l=>l.Y).Where(v=>v.HasValue).Select(v=>v.Value).ToList();
            if(values.Count==0){Studio.Empty(g,ClientRectangle,"No figure yet","Call plot(x, y) in a script or command.");return;}
            int left=70,right=Width-22,top=68,bottom=Height-46;
            if(right-left<60 || bottom-top<40)return;
            double x0=lines.Min(l=>l.X.Min()),x1=lines.Max(l=>l.X.Max()),y0=values.Min(),y1=values.Max();
            if(x0==x1){x0-=.5;x1+=.5;}
            double pad=y1==y0?Math.Max(.5,Math.Abs(y1)*.05):(y1-y0)*.06;y0-=pad;y1+=pad;
            Func<double,float> px=v=>left+(float)((v-x0)/(x1-x0)*(right-left)),py=v=>bottom-(float)((v-y0)/(y1-y0)*(bottom-top));
            Studio.Text(g,title==""?"Figure":title,Studio.Strong,new Rectangle(16,8,Width-32,22),Studio.Ink);
            int kx=12;
            for(int i=0;i<lines.Count;i++){
                string name=lines[i].Name==""?(lines.Count==1?"":"Line "+(i+1)):lines[i].Name;
                int w=Studio.Width(name,Studio.Small)+52;
                if(name=="" || kx+w>Width-12)break;
                Studio.Key(g,new Rectangle(kx,32,w,24),Palette[i%Palette.Length],i>=Palette.Length,name,false);kx+=w;
            }
            using(var grid=new Pen(Studio.Line)){
                foreach(double v in Studio.Ticks(y0,y1,Math.Max(2,(bottom-top)/45))){
                    g.DrawLine(grid,left,py(v),right,py(v));
                    Studio.Text(g,v.ToString("G6"),Studio.Small,new Rectangle(4,(int)py(v)-9,left-12,18),Studio.Muted,TextFormatFlags.Right);
                }
                foreach(double v in Studio.Ticks(x0,x1,Math.Max(2,(right-left)/90))){
                    g.DrawLine(grid,px(v),bottom,px(v),bottom+4);
                    Studio.Text(g,v.ToString("G6"),Studio.Small,new Rectangle((int)px(v)-40,bottom+6,80,16),Studio.Muted,TextFormatFlags.HorizontalCenter);
                }
                g.DrawLine(grid,left,bottom,right,bottom);
            }
            Studio.Text(g,x,Studio.Small,new Rectangle(left,bottom+22,right-left,16),Studio.Muted,TextFormatFlags.HorizontalCenter);
            if(y!="")Studio.Text(g,y,Studio.Small,new Rectangle(Width-196,8,180,22),Studio.Muted,TextFormatFlags.Right);
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            for(int i=0;i<lines.Count;i++)using(var pen=new Pen(Palette[i%Palette.Length],1.8f)){
                if(i>=Palette.Length)pen.DashStyle=System.Drawing.Drawing2D.DashStyle.Dash;
                var l=lines[i];var part=new List<PointF>();
                Action flush=delegate{
                    if(part.Count>1)g.DrawLines(pen,part.ToArray());
                    else if(part.Count==1)using(var b=new SolidBrush(pen.Color))g.FillEllipse(b,part[0].X-2,part[0].Y-2,4,4);
                    part.Clear();
                };
                for(int k=0;k<l.X.Length;k++){if(l.Y[k].HasValue)part.Add(new PointF(px(l.X[k]),py(l.Y[k].Value)));else flush();}
                flush();
            }
            if(cursor>=left && cursor<=right){
                double at=x0+(cursor-left)*(x1-x0)/(right-left);
                var l=lines[0];int best=0;
                for(int k=1;k<l.X.Length;k++)if(l.Y[k].HasValue && Math.Abs(l.X[k]-at)<Math.Abs(l.X[best]-at))best=k;
                if(!l.Y[best].HasValue)return;
                using(var p=new Pen(Studio.Muted))g.DrawLine(p,px(l.X[best]),top,px(l.X[best]),bottom);
                using(var b=new SolidBrush(Palette[0]))g.FillEllipse(b,px(l.X[best])-4,py(l.Y[best].Value)-4,8,8);
                Studio.Text(g,l.X[best].ToString("G6")+", "+l.Y[best].Value.ToString("G6"),Studio.Small,new Rectangle(Width-196,32,180,24),Studio.Ink,TextFormatFlags.Right);
            }
        }
    }
}
