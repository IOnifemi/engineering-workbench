using System;
using System.IO;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Drawing;
using System.Linq;
static class ExecutionChecks {
    static int count;
    static void Assert(bool ok,string title){if(!ok)throw new Exception(title);count++;}
    static void Reject(Action a){
        try{a();}catch(InvalidDataException){count++;return;}
        throw new Exception("Invalid execution accepted");
    }
    static List<Observation> Answers(){
        return new List<Observation>{new Observation(),new Observation(),new Observation{Note="Calibration certificate 12",Result="PASS"}};
    }
    public static int Test(){
        var p=ReviewProject.Example();
        Reject(()=>p.Record(0,1,"",Answers()));
        p.Register.TestAsset="";
        Reject(()=>p.Record(0,1,"QA",Answers()));
        p.Register.TestAsset="P-204";
        var a=Answers();a[0].Result="PASS";
        Reject(()=>p.Record(0,1,"QA",a));
        a=Answers();a[2].Note="";
        Reject(()=>p.Record(0,1,"QA",a));
        Assert(p.Executions.Count==0,"no incomplete executions");
        var baseline=p.Record(0,1,"QA",Answers());
        Assert(baseline.Outcome()=="PASS","baseline");
        var plan=p.Procedures[0];
        p.AddProcedure(new Procedure{Name=plan.Name,Revision=2,Asset=plan.Asset,Steps=plan.Steps});
        var failure=p.Record(1,0,"QA",Answers());
        Assert(p.Comparison(failure,1)=="Regression" && failure.Outcome()=="FAIL","regression");
        var c=Criteria.Default();c.Revision=2;c.Deadline=5000;p.Revise(c);
        var loaded=ReviewProject.Restore(p.Serialize());
        Assert(loaded.Executions[1].Outcome()=="FAIL" && loaded.Executions[1].Details[2]==Answers()[2].Note,"historical results");
        Assert(loaded.Report().Contains("Calibration certificate 12") && loaded.Report().Contains("Regression"),"execution report");
        Assert(!loaded.Report(true).Contains("Calibration certificate 12") && !loaded.ReducedReport().Contains("Calibration certificate 12"),"execution privacy");
        failure.Hash="wrong";Reject(()=>ReviewProject.Restore(p.Serialize()));
        using(var w=new ReviewWindow()){
            w.StartPosition=FormStartPosition.Manual;w.Location=new Point(-10000,-10000);w.ShowInTaskbar=false;
            w.Show();w.Size=w.MinimumSize;w.Navigate(6);Application.DoEvents();
            w.Navigate(0);
            var card=w.Controls.OfType<Panel>().SelectMany(x=>x.Controls.OfType<Panel>()).Single(x=>x.Controls.OfType<CheckBox>().Any(b=>b.Text=="Needs attention"));
            card.Controls.OfType<CheckBox>().Single().Checked=true;
            var filtered=card.Controls.OfType<DataGridView>().Single();
            Assert(filtered.Rows.Count==2 && (int)filtered.Rows[1].Tag==2,"filter keeps source identity");
            w.Navigate(6);
            var desk=w.Controls.OfType<Panel>().Single(x=>x.Controls.OfType<Button>().Any(b=>b.Text=="Run & sign off"));
            var run=desk.Controls.OfType<Button>().Single(b=>b.Text=="Run & sign off");
            Assert(desk.Visible && run.Enabled,"test desk");
            bool complete=false;
            using(var timer=new Timer{Interval=150}){
                timer.Tick+=delegate{
                    timer.Stop();
                    var d=Application.OpenForms.Cast<Form>().Single(f=>f.Text=="Review execution and sign off");
                    var grid=d.Controls.OfType<DataGridView>().Single();
                    Assert(grid.Rows.Count==3 && grid.Rows[0].ReadOnly && !grid.Rows[2].ReadOnly,"manual cells");
                    grid.Rows[2].Cells[2].Value="PASS";grid.Rows[2].Cells[3].Value="Checked sample";
                    d.Controls.OfType<TextBox>().Single().Text="QA";
                    d.Controls.OfType<Button>().Single(b=>b.Text=="Record sign-off").PerformClick();
                    complete=true;
                };
                timer.Start();run.PerformClick();
            }
            Assert(complete && run.Text=="New execution","signed execution");
            w.Navigate(0);w.Navigate(6);
            Assert(run.Text=="New execution","retain history selection");
            using(var bmp=new Bitmap(w.Width,w.Height)){w.DrawToBitmap(bmp,new Rectangle(Point.Empty,w.Size));bmp.Save("bin/tests.png");}
            run.PerformClick();
            Assert(run.Text=="Run & sign off","rerun");
        }
        return count;
    }
}
