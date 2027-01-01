using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Diagnostics;
using System.Reflection;
using System.Windows.Forms;

class Tests {
    static int n;
    static void Assert(bool ok,string label){
        if(!ok)throw new Exception(label);
        Console.WriteLine("PASS "+label);n++;
    }
    static Run Load(string csv){return Run.FromBytes(Encoding.UTF8.GetBytes(csv));}
    static void Invalid(string csv,string label){
        try{Load(csv);}catch(FormatException){Assert(true,label);return;}
        throw new Exception(label);
    }
    [STAThread] static void Main(string[] args){
        Application.EnableVisualStyles();
        if(args.Length==2 && args[0]=="--simulate-exit"){RecoveryChecks.SimulateExit(args[1]);return;}
        var csv=File.ReadAllText(Workbench.Demo).Replace("\r","");
        var a=Load(csv);
        Assert(a.Sequence.Verdict=="PASS" && a.Tracking.Verdict=="PASS" && a.Tracking.Index==6,"deadline and dwell");
        Assert(Load(csv.Replace("957","950").Replace("1040","1050")).Tracking.Verdict=="PASS","inclusive limits");
        Assert(Load(csv.Replace("100,1,1,1000,0,","100,0,1,1000,0,")).Sequence.Verdict=="FAIL","permissive low");
        Assert(Load(csv.Replace("0,1,0,0,0,0","0,0,0,0,0,0")).Sequence.Verdict=="INCONCLUSIVE","simultaneous events");
        Assert(Load(csv.Replace("1033","1051")).Tracking.Verdict=="FAIL","early exit");
        Assert(Load(csv.Substring(0,csv.IndexOf("\n900,"))).Tracking.Verdict=="INCONCLUSIVE","truncated dwell");
        Assert(Run.Load("examples/Late.csv").Tracking.Verdict=="FAIL","late");
        Assert(Run.Load("examples/Gap.csv").Tracking.Verdict=="INCONCLUSIVE","gap");
        Invalid(csv.Replace("time_ms","time_s"),"units");
        Invalid(csv.Replace("\n700,","\n600,"),"duplicate time");
        Invalid(csv.Replace("\n700,","\n750,"),"off-grid timestamp");
        Invalid(csv.Replace("957","NaN"),"nonfinite");
        var path=Path.GetFullPath("bin/test-result.json");
        try{
            var json=Workbench.Report(a,"fixture",a.Source);
            File.WriteAllText(path,json);
            Assert(Workbench.Read(path).Hash==a.Hash,"reopen evidence");
            File.WriteAllText(path,json.Replace(a.Hash,"invalid"));
            bool rejected=false;
            try{Workbench.Read(path);}catch(InvalidDataException){rejected=true;}
            Assert(rejected,"hash mismatch");
        }finally{File.Delete(path);}
        using(var w=new Workbench()){
            w.StartPosition=FormStartPosition.Manual;w.Location=new Point(-10000,-10000);w.ShowInTaskbar=false;w.Show();Application.DoEvents();var set=typeof(Workbench).GetMethod("SetRun",BindingFlags.Instance|BindingFlags.NonPublic);
            set.Invoke(w,new object[]{a,"Synthetic example - Nominal.csv"});
            using(var b=new Bitmap(w.Width,w.Height)){
                w.DrawToBitmap(b,new Rectangle(Point.Empty,w.Size));b.Save("bin/window.png");int pixels=0;for(int x=100;x<b.Width-100;x++)for(int y=350;y<565;y++)if(b.GetPixel(x,y).ToArgb()==Color.FromArgb(91,222,188).ToArgb())pixels++;Assert(pixels>100,"measured trace visible");
            }
            Assert(w.Text.Contains("Drive"),"native window render");
            var sb=new StringBuilder(csv.TrimEnd());
            for(int i=15;i<100000;i++)sb.Append("\n").Append(i*100).Append(",1,1,1000,1000,46");
            var watch=Stopwatch.StartNew();
            var big=Load(sb.ToString());
            set.Invoke(w,new object[]{big,"100k"});
            using(var b=new Bitmap(w.Width,w.Height))w.DrawToBitmap(b,new Rectangle(Point.Empty,w.Size));
            Console.WriteLine("100k parse + render: "+watch.ElapsedMilliseconds+" ms, peak process MiB "+Process.GetCurrentProcess().PeakWorkingSet64/1048576);
        }
        n+=MotorChecks.RunTests(); n+=AcquisitionChecks.RunTests(); n+=ReviewChecks.Test(); n+=RecoveryChecks.RunTests(); n+=WorkspaceChecks.RunTests(); n+=ExecutionChecks.Test();n+=LoopChecks.Test(); n+=MonitorChecks.Test(); n+=ShellChecks.Test(); n+=PythonChecks.Test(); n+=MappingChecks.RunTests(); Console.WriteLine(n+" checks passed");
    }
}
