using System;
using System.Drawing;
using System.Linq;
using System.IO;
using System.Windows.Forms;

static class LoopChecks {
    static int n;
    static void Check(bool ok){if(!ok)throw new Exception("Control check "+n);n++;}
    public static int Test(){
        var p=new SpeedLoop{Manual=true,Duty=100,Limit=50,Load=10};
        var a=p.Run();
        Check(a.Output.All(v=>v==50) && a.Limited==1);
        Check(a.Speed[p.Delay]==0 && a.Speed[p.Delay+1]>0);
        Check(Math.Abs(a.Speed.Last()-800)<1);
        var study=MotorStudy.Analyze("examples/Encoder-Estimate.csv","examples/Encoder-Validate.csv",12000,1);
        p.Use(study);Check(p.Delay==2 && Math.Abs(p.Gain-18)<.5);
        p.Limit=95;
        var best=p.Suggest();Check(!best.Manual && best.Run().Error<p.Run().Error);
        var writer=new StringWriter();best.Export(writer);
        Check(writer.ToString().Contains("target_rpm") && writer.ToString().Trim().Split('\n').Length==best.Run().Speed.Length+1);
        var watch=new SpeedWatch();
        foreach(int count in new[]{101,98,92})watch.Update(new Recording.Frame(),new Recording.Frame{Ms=1000,Count=count},60,100,10);
        Check(watch.High && watch.Trips==1);
        watch.Update(new Recording.Frame(),new Recording.Frame{Ms=1000,Count=89},60,100,10);
        Check(!watch.High);
        watch.Update(new Recording.Frame(),new Recording.Frame{Ms=1000,Count=-120},60,100,10);
        Check(watch.High && watch.Trips==2);
        using(var w=new ReviewWindow()){
            w.StartPosition=FormStartPosition.Manual;w.Location=new Point(-10000,-10000);w.ShowInTaskbar=false;
            w.Show();w.Size=w.MinimumSize;w.Navigate(7);Application.DoEvents();
            Check(w.ActivePage==7);
            w.ClientSize=new Size(1380,790);w.Navigate(0);Application.DoEvents();
            using(var bmp=new Bitmap(w.Width,w.Height)){w.DrawToBitmap(bmp,new Rectangle(Point.Empty,w.Size));bmp.Save("bin/sidebar.png");}
            w.Size=w.MinimumSize;w.Navigate(7);Application.DoEvents();
            var rail=w.Controls.OfType<Panel>().SelectMany(c=>c.Controls.OfType<Panel>()).Single(c=>c.Controls.OfType<Button>().Any(b=>b.Text=="Monitor"));
            var buttons=rail.Controls.OfType<Panel>().SelectMany(c=>c.Controls.OfType<Button>());
            buttons.Single(b=>b.Text=="Suggest PI").PerformClick();
            using(var bmp=new Bitmap(w.Width,w.Height)){w.DrawToBitmap(bmp,new Rectangle(Point.Empty,w.Size));bmp.Save("bin/control.png");}
            rail.Controls.OfType<Button>().Single(b=>b.Text=="Monitor").PerformClick();
            buttons.Single(b=>b.Text=="Open acquisition").PerformClick();
            Check(w.ActivePage==4);
        }
        return n;
    }
}
