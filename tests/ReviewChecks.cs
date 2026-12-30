using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
class ReviewChecks{
    static int n;
    static void Verify(bool ok,string test){if(!ok)throw new Exception(test);Console.WriteLine("PASS "+test);n++;}
    public static int Test(){
        var p=ReviewProject.Example();
        Verify(p.Runs.Select(r=>r.Tracking.Verdict).SequenceEqual(new[]{"FAIL","PASS","INCONCLUSIVE"}),"retain separate outcomes");
        File.WriteAllText("bin/Sample-appendix.html",p.Report());
        p.Note="<script>invalid</script> & notes";
        var saved=p.Serialize();
        var q=ReviewProject.Restore(saved);
        Verify(q.Runs.Count==3 && q.Note==p.Note && p.Report()==q.Report(),"recompute project on reopen");
        Verify(q.Runs.All(r=>q.Report().Contains(r.Hash)) && !q.Report().Contains("<script>") && q.Report().Contains("PENDING"),"review state and safe notes");
        try{ReviewProject.Restore(saved.Replace(p.Items[1].Hash,"broken"));throw new Exception("hash failure");}catch(InvalidDataException){Verify(true,"hash rejection");}
        try{p.Add("copy.csv",p.Runs[0].Source);throw new Exception("duplicate");}catch(InvalidDataException){Verify(p.Items.Count==3,"duplicate rejection");}
        using(var w=new ReviewWindow()){
            w.StartPosition=FormStartPosition.Manual;w.Location=new Point(-10000,-10000);w.ShowInTaskbar=false;w.Show();Application.DoEvents();
            var list=w.Controls.OfType<Panel>().SelectMany(a=>a.Controls.OfType<ListBox>()).Single();
            Verify(list.SelectedIndex==1,"retest selected");
            foreach(int i in new[]{1,2,0}){
                list.SelectedIndex=i;
                using(var b=new Bitmap(w.Width,w.Height)){
                    w.DrawToBitmap(b,new Rectangle(Point.Empty,w.Size));b.Save("bin/review"+i+".png");
                }
            }
            var buttons=w.Controls.OfType<Panel>().SelectMany(a=>a.Controls.OfType<Button>());
            buttons.First(b=>b.Text.Contains("Start permissive")).PerformClick();
            Verify(buttons.First(b=>b.Text.Contains("Start permissive")).FlatAppearance.BorderSize==2,"navigate start evidence");
        }
        return n;
    }
}
