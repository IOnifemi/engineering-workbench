using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using System.Web.Script.Serialization;

class MotorChecks {
    static int n;
    static void Verify(bool ok,string title){
        if(!ok)throw new Exception(title);
        Console.WriteLine("PASS "+title);n++;
    }
    static void Reject(Action action,string label){
        try{action();}
        catch(InvalidDataException){Verify(true,label);return;}
        catch(ArgumentException){Verify(true,label);return;}
        throw new Exception(label);
    }
    static Capture Parse(string text,double counts=600,int sign=1){
        return Capture.Parse(Encoding.UTF8.GetBytes(text),counts,sign);
    }
    public static int RunTests(){
        string raw="time_ms,encoder_count,duty_pct\n";
        for(int i=0;i<40;i++)raw+=i*20+","+(i*15)+","+i+"\n";
        var c=Parse(raw);
        Verify(c.Time[0]==20 && c.Rpm[0]==75 && c.Duty[0]==0 && c.Rpm.Length==39,"15 counts / 20 ms at 600 counts/rev = 75 rpm");
        Verify(Parse(raw,600,-1).Rpm[12]==-75,"reverse encoder");
        Reject(()=>Parse(raw,0),"zero scale");
        Reject(()=>Parse(raw.Replace("time_ms","time_s")),"wrong time unit");
        Reject(()=>Parse(raw.Replace("20,15,1\n","")),"missing sample");
        Reject(()=>Parse(raw.Replace("20,15,1\n","20,15.5,1\n")),"fractional counts");
        Reject(()=>Parse(raw.Replace("20,15,1\n","20,15,NaN\n")),"invalid duty");
        string train="examples/Encoder-Estimate.csv",val="examples/Encoder-Validate.csv";
        var calibration=MotorStudy.Analyze(train,null,12000,1);
        Verify(calibration.Fit==null && calibration.Display.Rpm.Length==320,"single-record calibration");
        var study=MotorStudy.Analyze(train,val,12000,1);
        var fit=study.Fit;
        Console.WriteLine("Gain {0:F5} tau {1:F4} ms delay {2:F2} ms RMSE {3:F4} baseline {4:F4}",fit.Gain,fit.TauMs,fit.DelayMs,fit.ValidationRmse,fit.BaselineRmse);
        Verify(Math.Abs(fit.Gain-18)<.36 && Math.Abs(fit.TauMs-180)<9 && fit.DelayMs==40,"known motor parameters");
        var speed=study.Validation.Rpm;
        double baseline=Math.Sqrt(speed.Skip(1).Average(x=>Math.Pow(x-speed[0],2)));
        double error=Math.Sqrt(speed.Zip(fit.Predicted,(x,y)=>(x-y)*(x-y)).Skip(1).Average());
        Verify(Math.Abs(fit.BaselineRmse-baseline)<1e-8 && Math.Abs(fit.ValidationRmse-error)<1e-8 && error<2,"held-out errors exclude seed");
        var bad=MotorStudy.Analyze(train,"examples/Encoder-Mismatch.csv",12000,1).Fit;
        Verify(bad.Gain==fit.Gain && bad.TauMs==fit.TauMs && bad.DelayMs==fit.DelayMs && bad.ValidationRmse>bad.BaselineRmse,"mismatch loses to baseline without refitting");
        Reject(()=>MotorFit.Fit(study.Training,Parse(File.ReadAllText(train).Replace("\r","").Replace(",35\n",",35.00\n"),12000)),"duplicate observations");
        var other=Parse(raw);
        for(int i=0;i<other.Time.Length;i++)other.Time[i]*=2;
        Reject(()=>MotorFit.Fit(study.Training,other),"incompatible sample periods");
        Reject(()=>MotorFit.Fit(Parse(raw),study.Validation),"no speed variation");
        var json=new JavaScriptSerializer().DeserializeObject(study.Summary());
        Verify(json!=null && study.Summary().Contains(study.Training.Hash) && study.Summary().Contains(study.Validation.Hash),"source identity in report");
        var csv=new StringWriter();study.WriteSamples(csv);
        Verify(csv.ToString().Trim().Split('\n').Length==321 && csv.ToString().Contains("residual_rpm"),"exported validation samples");
        using(var w=new MotorWindow()){
            w.StartPosition=FormStartPosition.Manual;w.Location=new Point(-10000,-10000);w.ShowInTaskbar=false;
            w.Show();w.LoadExample();var task=w.Analyze();
            var timer=System.Diagnostics.Stopwatch.StartNew();
            while(!task.IsCompleted && timer.ElapsedMilliseconds<10000){Application.DoEvents();System.Threading.Thread.Sleep(5);}
            Verify(task.IsCompleted && !task.IsFaulted,"native analysis completes");
            var save=w.Controls.OfType<Button>().Single(b=>b.Text=="Export summary");
            Verify(save.Enabled,"reports available");
            using(var b=new Bitmap(w.Width,w.Height)){
                w.DrawToBitmap(b,new Rectangle(Point.Empty,w.Size));b.Save("bin/analysis.png");
                int trace=0;
                for(int x=130;x<950;x++)for(int y=400;y<610;y++)if(b.GetPixel(x,y).ToArgb()==Color.FromArgb(91,222,188).ToArgb())trace++;
                Verify(trace>100,"motor plot drawn");
            }
            var toggle=w.Controls.OfType<CheckBox>().Single(x=>x.Text=="Show residuals");
            toggle.Checked=true;
            using(var image=new Bitmap(w.Width,w.Height)){
                w.DrawToBitmap(image,new Rectangle(Point.Empty,w.Size));
                image.Save("bin/residual.png");
            }
            Verify(toggle.Enabled && toggle.Checked,"residual view available");
            w.Controls.OfType<NumericUpDown>().Single().Value=500;
            Verify(!save.Enabled && w.Controls.OfType<Label>().All(l=>!l.Text.Contains("Gain")),"calibration edit clears result");
        }
        return n;
    }
}
