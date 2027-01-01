using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

// Link states, alarm journal, settings revisions, evidence export and the monitor page.
// State and alarm checks run on a controlled clock. Nothing here opens a port.
static class MonitorChecks {
    static int n;
    const BindingFlags Any=BindingFlags.Instance|BindingFlags.NonPublic;
    static void Check(bool ok,string label){if(!ok)throw new Exception("Monitor: "+label);n++;Console.WriteLine("PASS monitor "+label);}
    static T Field<T>(object o,string name){return (T)o.GetType().GetField(name,Any).GetValue(o);}

    // Moves the clock to each due time, then runs the hook before the frame is delivered.
    sealed class Script:ILineSource {
        readonly IEnumerator<DemoSource.Step> steps;
        readonly Action<double> move;
        readonly Exception finish;
        public Script(IEnumerable<DemoSource.Step> s,Action<double> set,Exception last){steps=s.GetEnumerator();move=set;finish=last;}
        public string Next(CancellationToken token){
            if(!steps.MoveNext()){if(finish!=null)throw finish;return null;}
            move(steps.Current.DueMs);
            if(steps.Current.Line==null)throw finish;
            return steps.Current.Line;
        }
        public void Dispose(){}
    }
    sealed class Rig {
        public double Now;
        public Recording Rec;
        public CaptureMonitor Mon;
        public Rig(MonitorSettings s=null,string name="Fixture",string kind="Test"){Rec=new Recording(()=>Now);Mon=new CaptureMonitor(Rec,s??new MonitorSettings(),name,kind);}
        // poll receives each due time before its frame arrives. Time stops at every poll in between.
        public Rig Run(IEnumerable<DemoSource.Step> steps,Exception last=null,double pollEvery=0,Action<Rig> poll=null){
            try{
                Rec.Collect(new Script(steps,due=>{
                    if(pollEvery>0)while(Now+pollEvery<due){Now+=pollEvery;Mon.Advance();if(poll!=null)poll(this);}
                    Now=due;
                    if(pollEvery>0){Mon.Advance();if(poll!=null)poll(this);}
                },last),CancellationToken.None);
            }catch(Exception e){if(e!=last)throw;}
            Mon.Advance();return this;
        }
    }
    static DemoSource.Step At(double due,string line){return new DemoSource.Step{DueMs=due,Line=line};}
    static string Lines(MonitorEvent[] events){
        return String.Join("\n",events.Select(e=>String.Format(CultureInfo.InvariantCulture,"{0:R}|{1}|{2}|{3}|{4}|{5:R}|{6}",e.HostMs,e.DeviceMs,e.Sequence,e.Kind,e.Direction,e.Value,e.Revision)));
    }
    static string Kinds(CaptureMonitor m){return String.Join(",",m.Journal(false).Select(e=>e.Kind));}

    static void States(){
        var seen=new List<LinkState>();double stalest=0;
        var rig=new Rig();
        Check(rig.Mon.State==LinkState.Waiting && rig.Mon.AgeMs==null,"waits without inventing an age");
        rig.Run(DemoSource.Steps(false),null,7,r=>{
            var m=r.Mon;if(seen.Count==0 || seen[seen.Count-1]!=m.State)seen.Add(m.State);
            if(m.State==LinkState.Stale){stalest=Math.Max(stalest,m.AgeMs.Value);if(m.Live || !m.Explain.Contains("last received"))throw new Exception("Stale data presented as live");}
            else if(m.AgeMs>500)throw new Exception("Old data not marked stale");
        });
        seen.Add(rig.Mon.State);
        Check(seen.SequenceEqual(new[]{LinkState.Waiting,LinkState.Healthy,LinkState.Stale,LinkState.Recovered,LinkState.Healthy,LinkState.Complete}),"pause moves through stale, recovered and healthy to replay complete");
        Check(stalest==DemoSource.PauseMs+20,"data age follows the host clock through the pause");
        var stale=rig.Mon.Journal(false).Single(e=>e.Kind=="Data stale");var back=rig.Mon.Journal(false).Single(e=>e.Kind=="Data resumed");
        Check(stale.HostMs==6500 && stale.DeviceMs==6000 && stale.Sequence==300 && back.HostMs==7620 && back.DeviceMs==6020 && back.Value==1620,"stale and resumed events keep host and device times apart");
        double age=rig.Mon.NowMs;rig.Now+=60000;rig.Mon.Advance();
        Check(rig.Mon.State==LinkState.Complete && rig.Mon.NowMs==age && rig.Mon.Active.StaleEpisodes==1,"finished recording never turns stale");

        rig=new Rig().Run(DemoSource.Steps(true),new IOException("Synthetic signal loss."));
        Check(rig.Mon.State==LinkState.Disconnected && Kinds(rig.Mon).EndsWith("Data stale,Signal lost"),"lost signal is disconnected after stale");
        rig=new Rig().Run(new[]{At(0,"0,0,0,0"),At(20,"1,20,0,0")},new TimeoutException("No complete serial line within 2000 ms."));
        Check(rig.Mon.State==LinkState.Disconnected,"receive timeout is disconnected");
        rig=new Rig().Run(new[]{At(0,"0,0,0,0"),At(20,"1,20,0,0")},new OperationCanceledException());
        Check(rig.Mon.State==LinkState.Stopped && Kinds(rig.Mon)=="Capture started,Capture stopped","operator stop is not a fault");
        rig=new Rig();
        try{rig.Run(new[]{At(0,"0,0,0,0"),At(20,"2,20,0,0")});}catch(InvalidDataException){}
        rig.Mon.Advance();
        Check(rig.Mon.State==LinkState.Fault && rig.Mon.Explain.Contains("Sequence discontinuity"),"invalid data is a fault with its reason");
        rig=new Rig().Run(new[]{At(900,"0,0,0,0"),At(920,"1,20,0,0")},null,100);
        Check(Kinds(rig.Mon)=="Capture started,Data stale,Data resumed,Replay complete" && rig.Mon.Journal(false)[1].Index==-1,"late first sample is reported");
        rig=new Rig().Run(new[]{At(0,"0,0,0,0"),At(500,"1,20,0,0"),At(1000.5,"2,40,0,0")});
        Check(rig.Mon.Active.StaleEpisodes==1,"stale limit itself is still current");
        rig=new Rig();
        try{rig.Rec.Collect(()=>{throw new FileNotFoundException(@"Could not find C:\Users\private\run.csv");},CancellationToken.None);}catch(FileNotFoundException){}
        rig.Mon.Advance();
        Check(rig.Mon.State==LinkState.Fault && !rig.Mon.Evidence().Contains("private"),"open failure is a fault and its path stays out of evidence");
        rig=new Rig().Run(Enumerable.Range(0,100005).Select(i=>At(i,i+","+i+",0,0")));
        Check(rig.Mon.State==LinkState.FrameLimit && rig.Mon.Active.Samples==100001,"frame limit evaluates every sample");
    }

    // Written separately from the product logic. Speeds come from the encoder importer.
    static List<string> Expected(byte[] csv,double limit,double band){
        var c=Capture.Parse(csv,12000,1);var list=new List<string>();int side=0;
        for(int i=0;i<c.Rpm.Length;i++){
            double v=c.Rpm[i];
            if(side>0 && v<limit-band){list.Add("Speed cleared|Forward|"+c.Time[i].ToString("R",CultureInfo.InvariantCulture));side=0;}
            if(side<0 && v>band-limit){list.Add("Speed cleared|Reverse|"+c.Time[i].ToString("R",CultureInfo.InvariantCulture));side=0;}
            if(side==0 && v>=limit){side=1;list.Add("Speed high|Forward|"+c.Time[i].ToString("R",CultureInfo.InvariantCulture));}
            if(side==0 && v<=-limit){side=-1;list.Add("Speed high|Reverse|"+c.Time[i].ToString("R",CultureInfo.InvariantCulture));}
        }
        return list;
    }
    static List<string> Actual(CaptureMonitor m){
        return m.Journal(false).Where(e=>e.Kind.StartsWith("Speed")).Select(e=>e.Kind+"|"+e.Direction+"|"+e.DeviceMs.Value.ToString("R",CultureInfo.InvariantCulture)).ToList();
    }
    static IEnumerable<DemoSource.Step> Csv(string path){return File.ReadLines(path).Skip(1).Select((line,i)=>At(i*20,i+","+line));}
    static void Alarms(){
        var once=new Rig().Run(DemoSource.Steps(false));
        string journal=Lines(once.Mon.Journal(false));
        foreach(double every in new[]{3.0,100,999})
            if(Lines(new Rig().Run(DemoSource.Steps(false),null,every).Mon.Journal(false))!=journal)throw new Exception("Journal depends on refresh rate");
        Check(true,"journal is identical for any refresh rate");
        once.Mon.Advance();once.Mon.Advance();
        Check(Lines(once.Mon.Journal(false))==journal,"repeated refresh adds no duplicate events");
        var a=once.Mon.Active;
        Check(a.Speed.Trips==2 && a.Duty.Trips==2 && a.Samples==551,"demo trips forward and reverse");
        var text=new StringWriter();once.Rec.Write(text,false);
        var expected=Expected(Encoding.UTF8.GetBytes(text.ToString()),1600,50);
        Check(expected.Count==4 && Actual(once.Mon).SequenceEqual(expected),"demo trip and clear times match the independent reference");

        const string file="examples/Encoder-Validate.csv";
        var replay=new Rig(new MonitorSettings{High=250,Band=20}).Run(Csv(file));
        expected=Expected(File.ReadAllBytes(file),250,20);
        Check(expected.Count>=6 && expected.Any(e=>e.Contains("Reverse")) && Actual(replay.Mon).SequenceEqual(expected),"calibrated replay matches event count, direction, trip and clear times");
        double first=replay.Mon.Journal(false).First(e=>e.Kind=="Speed high").Value.Value;
        Check(first>=250,"trip records the measured value");

        // 60 counts per revolution over one second gives one rpm per count.
        var steps=new List<DemoSource.Step>();long total=0;int k=0;
        foreach(int rpm in new[]{0,100,95,90,89,100,-100,-90,-89}){total+=rpm;steps.Add(At(k*1000,k+","+k*1000+","+total+",0"));k++;}
        var exact=new Rig(new MonitorSettings{Counts=60,High=100,Band=10,StaleMs=5000}).Run(steps);
        Check(Actual(exact.Mon).SequenceEqual(new[]{"Speed high|Forward|1000","Speed cleared|Forward|4000","Speed high|Forward|5000","Speed cleared|Forward|6000","Speed high|Reverse|6000","Speed cleared|Reverse|8000"}),"limits are inclusive, hysteresis holds and a reversal is two events");
    }
    static void Revisions(){
        var rig=new Rig().Run(DemoSource.Steps(false));var m=rig.Mon;
        string before=Lines(m.Journal(false).Where(e=>e.Revision==1).ToArray());
        Check(!m.Apply(new MonitorSettings()) && m.Revisions==1,"unchanged settings create no revision");
        bool refused=false;try{m.Apply(new MonitorSettings{High=50,Band=50});}catch(InvalidDataException){refused=true;}
        Check(refused && m.Revisions==1 && Lines(m.Journal(false).Where(e=>e.Revision==1).ToArray())==before,"invalid settings leave the record unchanged");
        Check(m.Apply(new MonitorSettings{High=800}) && m.Active.Samples==551,"new settings evaluate the whole recording");
        Check(Lines(m.Journal(true).Where(e=>e.Revision==1).ToArray())==before && m.Journal(true).Count(e=>e.Kind=="Settings applied")==1,"earlier events and the change itself are kept");
        Check(!m.Journal(false).Any(e=>e.Revision==1) && m.Journal(true).Select(e=>e.Id).Distinct().Count()==m.EventCount,"active view excludes superseded events without reusing IDs");
        for(int i=m.Revisions;i<CaptureMonitor.MaxRevisions;i++)m.Apply(new MonitorSettings{High=800+i});
        refused=false;try{m.Apply(new MonitorSettings{High=5000});}catch(InvalidOperationException){refused=true;}
        Check(refused && Lines(m.Journal(true).Where(e=>e.Revision==1).ToArray())==before,"revision limit refuses instead of dropping history");

        var live=new Rig();bool changed=false;
        live.Run(DemoSource.Steps(false),null,50,r=>{if(!changed && r.Now>=5000){changed=true;r.Mon.Apply(new MonitorSettings{High=1000});}});
        Check(live.Mon.Active.Samples==551 && live.Mon.Active.AppliedAfter>0 && live.Mon.Active.AppliedAfter<551 &&
            live.Mon.Journal(true).Count(e=>e.Revision==1 && e.Kind=="Speed high")==1 && live.Mon.Active.Speed.Trips==2,"change during capture keeps earlier trips and misses no samples");
    }
    static void Evidence(){
        var rig=new Rig(null,"Replay, \"bench\" run.csv","CSV replay").Run(DemoSource.Steps(false));var m=rig.Mon;
        m.Apply(new MonitorSettings{High=800});
        var d=(Dictionary<string,object>)new JavaScriptSerializer{MaxJsonLength=int.MaxValue}.DeserializeObject(m.Evidence());
        Func<object,string,object> get=(o,k)=>((Dictionary<string,object>)o)[k];
        Check((string)d["schema"]=="EWB-MON-1" && (string)d["version"]=="0.7.0-preview" && (string)get(d["capture"],"state")=="Complete" && (bool)get(d["capture"],"finished"),"evidence names its format, version and outcome");
        Check(((string)get(d["timebase"],"host_elapsed_ms")).Contains("Monotonic") && (string)get(d["units"],"speed")=="rpm","evidence states clocks and units");
        var settings=(object[])d["settings"];
        Check(settings.Length==2 && Convert.ToDouble(get(settings[0],"speed_limit_rpm"))==1600 && (int)get(settings[0],"speed_trips")==2 && (bool)get(settings[1],"active"),"evidence keeps every settings revision");
        var samples=(object[])d["samples"];var events=(object[])d["events"];
        Check(samples.Length==551 && events.Length==m.EventCount && ((object[])samples[0])[5]==null,"evidence embeds all samples and events");
        // Rebuild the alarm result from the exported numbers alone.
        var again=new Rig(new MonitorSettings{High=800}).Run(samples.Cast<object[]>().Select(s=>At(Convert.ToDouble(s[2]),String.Join(",",new[]{s[0],s[1],s[3],s[4]}.Select(v=>Convert.ToString(v,CultureInfo.InvariantCulture))))));
        Check(Actual(again.Mon).SequenceEqual(Actual(m)) && again.Mon.Active.StaleEpisodes==1,"exported samples reproduce the journal");
        string path=Path.Combine("bin","monitor-"+Guid.NewGuid().ToString("N")+".csv");
        try{
            using(var w=new StreamWriter(path))rig.Rec.Write(w,false);
            using(var sha=SHA256.Create())Check((string)get(d["source"],"encoder_csv_sha256")==BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-",""),"evidence hash matches the saved encoder CSV");
        }finally{File.Delete(path);}
        var table=new StringWriter();m.WriteJournal(table);var lines=table.ToString().TrimEnd().Split('\n');
        Check(lines.Length==m.EventCount+1 && lines[0].StartsWith("event_id,settings_revision,superseded,utc,host_elapsed_ms,device_time_ms") && lines[1].Contains("\"Replay, \"\"bench\"\" run.csv\""),"journal CSV has one quoted row per event");
        var old=System.Threading.Thread.CurrentThread.CurrentCulture;
        try{
            System.Threading.Thread.CurrentThread.CurrentCulture=new CultureInfo("de-DE");
            var other=new StringWriter();m.WriteJournal(other);Check(other.ToString()==table.ToString(),"journal CSV ignores the regional decimal comma");
        }finally{System.Threading.Thread.CurrentThread.CurrentCulture=old;}
    }

    // Delivers scripted frames immediately and blocks at a gate, so UI states do not depend on machine speed.
    sealed class Gate:ILineSource {
        readonly string[] lines;readonly int hold;readonly ManualResetEvent open;int i;
        public Gate(int count,int at,ManualResetEvent gate){lines=DemoSource.Steps(false).Select(s=>s.Line).Take(count).ToArray();hold=at;open=gate;}
        public string Next(CancellationToken token){
            if(i==hold)WaitHandle.WaitAny(new[]{open,token.WaitHandle});
            token.ThrowIfCancellationRequested();
            return i==lines.Length?null:lines[i++];
        }
        public void Dispose(){}
    }
    static void Until(Func<bool> done,string what,int ms=30000){
        var t=Stopwatch.StartNew();
        while(!done()){if(t.ElapsedMilliseconds>ms)throw new Exception("Monitor: timed out waiting for "+what);Application.DoEvents();Thread.Sleep(5);}
        Application.DoEvents();
    }
    static void Shot(Form w,string name){
        Application.DoEvents();
        using(var b=new Bitmap(w.Width,w.Height)){w.DrawToBitmap(b,new Rectangle(Point.Empty,w.Size));b.Save("bin/"+name+".png");}
    }
    // Starting a capture outside a message loop needs the UI context that Application.Run provides in the product.
    static void OnUi(Action start){SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());start();}
    static ReviewWindow Open(){
        var w=new ReviewWindow{StartPosition=FormStartPosition.Manual,Location=new Point(-10000,-10000),ShowInTaskbar=false};
        w.Show();w.Size=w.MinimumSize;w.Navigate(7);Field<StudioButton>(w,"monitorTab").PerformClick();Application.DoEvents();return w;
    }
    static Label Banner(ReviewWindow w){return Field<Panel>(w,"room").Controls.OfType<Label>().Single(c=>c.AccessibleName=="Data state");}
    static void Page(){
        using(var w=Open())using(var gate=new ManualResetEvent(false)){
            var room=Field<Panel>(w,"room");
            ShellChecks.Layout(room,"monitor compact");Shot(w,"monitor-empty");
            w.ClientSize=new Size(1380,790);Application.DoEvents();ShellChecks.Layout(room,"monitor");
            w.Size=w.MinimumSize;
            var banner=Banner(w);
            var stats=Field<StatStrip>(w,"monitorStats");var live=Field<Label>(w,"liveState");
            Check(banner.Text.StartsWith("NO SOURCE"),"opens without a source");
            // Settings chosen before the first capture must be the ones it uses.
            Field<NumericUpDown>(w,"high").Value=1500;
            Check(Field<Label>(w,"limitState").Text=="Edited, not applied","edits wait for Apply");
            room.Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<Panel>()).SelectMany(p=>p.Controls.OfType<Button>()).Single(b=>b.Text=="Apply settings").PerformClick();
            w.Navigate(4);w.Navigate(7);
            var capture=Field<AcquisitionWindow>(w,"capture");
            OnUi(()=>capture.Begin(()=>new Gate(551,300,gate),"Gated fixture"));
            Until(()=>capture.Monitor.State==LinkState.Stale && banner.Text.StartsWith("STALE"),"stale");
            Check(capture.Monitor.Active.Settings.High==1500 && capture.Monitor.Count==300,"first capture uses the applied limits");
            Check(stats.Text.Contains("Last speed") && !stats.Text.Contains(", Speed") && live.Text.Contains("Stale"),"stale readings are labelled as last values on every page");
            Field<ComboBox>(w,"axis").SelectedIndex=1;Shot(w,"monitor-stale");
            w.Navigate(4);Application.DoEvents();
            Until(()=>capture.Controls.OfType<Label>().Any(l=>l.Text.Contains("Stale")),"acquisition stale state");
            Check(capture.Controls.OfType<StatStrip>().Single().Text.Contains("Last count"),"acquisition shows data age and stale state");
            Shot(w,"acquisition-stale");
            w.Navigate(0);gate.Set();
            Until(()=>!capture.RecordingActive,"completion away from the monitor");
            w.Navigate(7);Application.DoEvents();
            var m=capture.Monitor;
            Check(m.Active.Samples==551 && m.Active.Speed.Trips==2 && m.Active.StaleEpisodes==1,"no sample or event is lost while another page is open");
            Check(banner.Text.StartsWith("REPLAY COMPLETE") && stats.Text.Contains("Data age Ended"),"completed replay is shown as historical");
            var grid=Field<DataGridView>(w,"journalGrid");
            Check(grid.RowCount==m.Journal(false).Length && (string)grid.Rows[0].Cells[2].Value=="Capture started","journal lists capture events");
            Field<NumericUpDown>(w,"high").Value=800;
            typeof(ReviewWindow).GetMethod("ApplyLimits",Any).Invoke(w,null);
            Check(grid.RowCount==m.Journal(false).Length && m.Revisions==2,"applying settings refreshes the journal");
            Field<ComboBox>(w,"revisionView").SelectedIndex=1;
            Check(grid.RowCount==m.EventCount,"all revisions stay available");
            Field<ComboBox>(w,"revisionView").SelectedIndex=0;
            int trip=Enumerable.Range(0,grid.RowCount).First(i=>(string)grid.Rows[i].Cells[2].Value=="Speed high");
            typeof(ReviewWindow).GetMethod("HoldEvent",Any).Invoke(w,new object[]{trip});
            var latest=Field<StudioButton>(w,"latest");
            Check(latest.Visible,"event selection holds the trend");ShellChecks.Layout(room,"monitor held");latest.PerformClick();Check(!latest.Visible,"Latest releases it");
            Field<StudioButton>(w,"factsTab").PerformClick();Check(grid.ColumnCount==3 && grid.RowCount>=10,"diagnostics list timing and gaps");Shot(w,"monitor-diagnostics");
            Field<StudioButton>(w,"journalTab").PerformClick();
            string path=Path.Combine("bin","evidence-"+Guid.NewGuid().ToString("N")+".json");
            try{
                Check(capture.HasRecording,"unsaved capture is flagged");
                w.SaveEvidence(m,path);string first=File.ReadAllText(path);
                Check(first.Contains("EWB-MON-1") && !capture.HasRecording && capture.AllowExit(),"evidence export saves the capture");
                bool refused=false;try{w.SaveEvidence(m,path);}catch(IOException){refused=true;}
                Check(refused && File.ReadAllText(path)==first,"export never replaces evidence");
            }finally{File.Delete(path);}
        }
    }
    // The bundled demos at their real pace, as a user would run them.
    static void Demo(){
        using(var w=Open()){
            var banner=Banner(w);var stats=Field<StatStrip>(w,"monitorStats");var grid=Field<DataGridView>(w,"journalGrid");
            w.ClientSize=new Size(1380,790);
            var play=Field<StudioButton>(w,"playDemo");OnUi(play.PerformClick);var capture=Field<AcquisitionWindow>(w,"capture");
            Check(capture.RecordingActive && play.Text=="Stop","demo starts with one click");
            Until(()=>capture.Monitor.Active.Speed.Trips==1,"demo alarm");Application.DoEvents();
            Until(()=>stats.Text.Contains("SP"),"demo alarm display");Shot(w,"monitor-alarm");
            Until(()=>!capture.RecordingActive,"demo end");
            Check(capture.Monitor.State==LinkState.Complete && capture.Monitor.Active.Speed.Trips==2 && capture.Monitor.Active.Duty.Trips==2 && capture.Monitor.Active.StaleEpisodes>=1,"demo finishes with its alarms and pause");
            Check(!capture.HasRecording && capture.AllowExit(),"repeatable demo does not ask to be saved");
            Shot(w,"monitor-complete");
            OnUi(Field<StudioButton>(w,"playLoss").PerformClick);
            Until(()=>!capture.RecordingActive,"signal loss demo end");Application.DoEvents();
            Check(banner.Text.StartsWith("DISCONNECTED") && grid.RowCount==capture.Monitor.EventCount,"signal loss demo ends disconnected");
            w.Size=w.MinimumSize;Shot(w,"monitor-lost");
            OnUi(play.PerformClick);Until(()=>capture.Monitor.Count>5,"demo restart");play.PerformClick();Until(()=>!capture.RecordingActive,"demo stop");
            Check(banner.Text.StartsWith("STOPPED"),"Stop ends the demo");
        }
    }
    public static int Test(){n=0;States();Alarms();Revisions();Evidence();Page();Demo();return n;}
}
