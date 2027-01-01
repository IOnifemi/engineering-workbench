using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

// Exercises the real bundled interpreter. Builds without the runtime verify the unavailable state instead.
static class PythonChecks {
    static int n;
    static void Check(bool ok,string label){if(!ok)throw new Exception("Python: "+label);n++;Console.WriteLine("PASS python "+label);}
    static void Wait(Func<bool> done,int ms,string label){
        var clock=Stopwatch.StartNew();
        while(!done()){if(clock.ElapsedMilliseconds>ms)throw new Exception("Python timeout: "+label);Application.DoEvents();Thread.Sleep(5);}
    }
    static string State(PythonWindow w){
        string output=w.Output;
        return " [ready="+w.Ready+", failed="+w.Failed+", busy="+w.Busy+", console code page="+Console.InputEncoding.CodePage+"]\nCommand window:\n"+output.Substring(Math.Max(0,output.Length-4000));
    }
    // Interpreter startup includes a cold NumPy import, so it has its own limit, separate from the command limit.
    static void Started(PythonWindow w,string label){
        var clock=Stopwatch.StartNew();
        while(!w.Ready && !w.Failed && clock.ElapsedMilliseconds<60000){Application.DoEvents();Thread.Sleep(5);}
        if(!w.Ready)throw new Exception("Python did not become ready: "+label+State(w));
        Console.WriteLine("python ready in "+clock.ElapsedMilliseconds+" ms ("+label+")");
        Check(true,label);
    }
    static string Ask(PythonWindow w,string code){
        int from=w.Output.Length;w.Execute(code);
        try{Wait(()=>!w.Busy && !w.Failed,15000,code);}catch(Exception e){throw new Exception(e.Message+State(w));}
        return w.Output.Substring(from);
    }
    public static int Test(){
        // A UTF-8 console, as on hosted CI, makes .NET prefix the child's input with a byte order mark. Cover that and the plain case.
        var console=Console.InputEncoding;
        try{Console.InputEncoding=new UTF8Encoding(true);Interpreter();}
        finally{Console.InputEncoding=console;}
        return n;
    }
    static void Interpreter(){
        using(var shell=new ReviewWindow()){
            shell.StartPosition=FormStartPosition.Manual;shell.Location=new Point(-10000,-10000);shell.ShowInTaskbar=false;shell.Show();
            shell.Navigate(8);Application.DoEvents();
            Check(shell.ActivePage==8,"route");
            var w=shell.Controls.OfType<PythonWindow>().Single();
            var run=w.Controls.OfType<Button>().Single(b=>b.Text=="Run script");
            if(!PythonSession.Available){
                Check(!run.Enabled && w.Output.Contains("GetPython.ps1"),"missing runtime is explained");
                Console.WriteLine("SKIP python interpreter checks: runtime not fetched");return;
            }
            Started(w,"starts when input carries a byte order mark");
            Check(Ask(w,"2+3").Contains("\n5\n"),"expression echo");
            Check(Ask(w,"ans*2").Contains("\n10\n"),"ans holds the last result");
            Check(!Ask(w,"7*6;").Contains("42"),"semicolon suppresses echo");
            Check(Ask(w,"x=np.arange(5); x.sum()").Contains("10"),"numpy and state");
            Check(Ask(w,"run.name, len(runs), float(run.measured[6])").Contains("('Nominal.csv', 3, 957.0)"),"active recording data");
            var list=shell.Controls.OfType<Panel>().SelectMany(a=>a.Controls.OfType<ListBox>()).Single();
            list.SelectedIndex=0;
            Check(Ask(w,"run.name, run.speed_check").Contains("('Late.csv', 'FAIL')"),"follows recording selection");
            Check(Ask(w,"x[9]").Contains("IndexError") && Ask(w,"len(x)").Contains("5"),"error keeps session");
            Check(Ask(w,"def broken(").Contains("SyntaxError"),"syntax error");
            Check(Ask(w,"print('caf\\u00e9 \\u03c4')").Contains("caf\u00e9 \u03c4"),"unicode output");
            Check(Ask(w,"import sys; sys.flags.isolated, sys.flags.ignore_environment").Contains("(1, 1)"),"isolated from user packages");
            Ask(w,"plot([0,1,2],[1,float('nan'),3],[0,1,2],[2,2,2])");
            Check(w.FigureLines==2,"native figure");
            Check(Ask(w,"plot([1,2],[1])").Contains("x has 2 values but y has 1") && w.FigureLines==2,"invalid plot keeps figure");
            int length=w.Output.Length;
            Check(Ask(w,"for i in range(200000): print('0123456789')").Contains("[output truncated]") && w.Output.Length-length<420000,"bounded output");
            w.Execute("while True: pass");
            var clock=Stopwatch.StartNew();while(clock.ElapsedMilliseconds<200){Application.DoEvents();Thread.Sleep(5);}
            Check(w.Busy,"long command keeps the window responsive");
            w.StopRun();Wait(()=>!w.Busy,5000,"stop");
            Check(w.Output.TrimEnd().EndsWith("Stopped.") && Ask(w,"len(x)").Contains("5"),"stop keeps variables");
            run.PerformClick();Wait(()=>!w.Busy,15000,"script");
            Check(w.Output.Contains("Peak ") && w.FigureLines==2,"starter script");
            var variables=w.Controls.OfType<ListBox>().Single();
            Check(variables.Items.Cast<string>().Any(s=>s.StartsWith("x, ndarray")) && variables.Items.Cast<string>().Any(s=>s.StartsWith("t, ndarray") && s.Contains("min 0, max 1400")) && !variables.Items.Cast<string>().Any(s=>s.StartsWith("np")),"variables pane");
            using(var b=new Bitmap(shell.Width,shell.Height)){shell.DrawToBitmap(b,new Rectangle(Point.Empty,shell.Size));b.Save("bin/python.png");}
            Console.InputEncoding=new UTF8Encoding(false);
            w.Execute("import os; os._exit(3)");
            Wait(()=>w.Output.Contains("restarted"),15000,"restart");
            Check(w.Output.Contains("Exit code 3"),"exit code reported");
            Started(w,"restarts when input has no byte order mark");
            Check(Ask(w,"run.name").Contains("Late.csv") && Ask(w,"x").Contains("NameError"),"recovers from interpreter exit");
        }
    }
}
