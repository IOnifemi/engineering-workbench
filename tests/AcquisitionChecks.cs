using System;
using System.IO;
using System.Threading;
using System.Diagnostics;
using System.Text;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;

class AcquisitionChecks {
    class Fake:ILineSource {
        string[] lines;int i;
        public bool Closed;
        public Fake(params string[] input){lines=input;}
        public string Next(CancellationToken token){
            if(i==lines.Length)return null;
            if(lines[i]=="timeout")throw new TimeoutException();
            if(lines[i]=="disconnect")throw new IOException();
            return lines[i++];
        }
        public void Dispose(){Closed=true;}
    }
    static int n;
    static void Check(bool pass,string label){
        if(!pass)throw new Exception(label);n++;Console.WriteLine("PASS "+label);
    }
    static void Fault(string line,Type expected,string label){
        var source=new Fake("4,0,0,0","5,20,7,3",line);
        var r=new Recording();
        try{r.Collect(source,CancellationToken.None);}
        catch(Exception ex){Check(ex.GetType()==expected && source.Closed && r.Size==2,label);return;}
        throw new Exception(label);
    }
    public static int RunTests(){
        var decoder=new FrameDecoder();
        var decoded=Encoding.ASCII.GetBytes("0,0,0,0\r\n1,20,-1,5\n").Select(b=>decoder.Push(b)).Where(line=>line!=null).ToArray();
        Check(decoded.SequenceEqual(new[]{"0,0,0,0","1,20,-1,5"}),"serial CRLF and LF framing");
        try{decoder.Push(255);throw new Exception("ASCII");}catch(InvalidDataException){Check(true,"non-ASCII rejected");}
        try{for(int i=0;i<161;i++)decoder.Push(65);throw new Exception("overflow");}catch(InvalidDataException){Check(true,"serial frame limit");}
        string path=Path.GetTempFileName();
        try{
            File.WriteAllLines(path,File.ReadLines("examples/Encoder-Estimate.csv").Take(45));
            var record=new Recording();var clock=Stopwatch.StartNew();
            record.Collect(new ReplaySource(path),CancellationToken.None);
            Check(record.Size==44 && clock.ElapsedMilliseconds>=840,"paced playback and EOF");
            var output=new StringWriter();record.Write(output,false);
            var capture=Capture.Parse(Encoding.UTF8.GetBytes(output.ToString()),12000,1);
            Check(capture.Time.Length==43 && capture.Rpm.Last()==66.25,"recording imports into encoder analysis");
            output=new StringWriter();record.Write(output,true);
            Check(output.ToString().StartsWith("seq,host_elapsed_ms,") && record.Tail().Last().Host>=840,"host and device timing");
            using(var cancel=new CancellationTokenSource()){
                cancel.CancelAfter(100);var partial=new Recording();
                try{partial.Collect(new ReplaySource(path),cancel.Token);throw new Exception("Cancellation ignored");}
                catch(OperationCanceledException){Check(partial.Size<44,"stop during replay");}
            }
            using(var window=new AcquisitionWindow()){
                window.StartPosition=FormStartPosition.Manual;window.Location=new Point(-10000,-10000);window.ShowInTaskbar=false;
                window.Show();window.Begin(()=>new ReplaySource(path),"Fixture");
                var timer=Stopwatch.StartNew();
                while(!window.Controls.OfType<Button>().Single(b=>b.Text=="Save encoder CSV").Enabled && timer.ElapsedMilliseconds<4000){
                    Application.DoEvents();Thread.Sleep(10);
                }
                Check(window.Controls.OfType<Label>().Any(l=>l.Text.Contains("44 frames")),"native replay display");
                using(var image=new Bitmap(window.Width,window.Height)){
                    window.DrawToBitmap(image,new Rectangle(Point.Empty,window.Size));image.Save("bin/acquisition.png");
                }
            }
        }finally{File.Delete(path);}
        Fault("7,40,10,0",typeof(InvalidDataException),"lost frame");
        Fault("5,40,10,0",typeof(InvalidDataException),"duplicate frame");
        Fault("6,20,10,0",typeof(InvalidDataException),"duplicate time");
        Fault("6,41,10,0",typeof(InvalidDataException),"period change");
        Fault("6,40,10,NaN",typeof(InvalidDataException),"invalid duty");
        Fault("",typeof(InvalidDataException),"empty frame");
        Fault("timeout",typeof(TimeoutException),"timeout preserves prefix");
        Fault("disconnect",typeof(IOException),"disconnect preserves prefix");
        var full=new Recording();
        full.Collect(new Fake(Enumerable.Range(0,100002).Select(i=>i+","+i+",0,0").ToArray()),CancellationToken.None);
        Check(full.Size==100001 && full.Tail().Length==500,"bounded capture and plot");
        return n;
    }
}
