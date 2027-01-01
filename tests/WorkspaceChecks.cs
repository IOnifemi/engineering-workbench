using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Web.Script.Serialization;

static class WorkspaceChecks {
    static int count;
    static void Assert(bool ok,string name){
        if(!ok)throw new Exception("Workspace: "+name);
        count++;
    }
    static void Reject(Action<Registers> change){
        var reg=ReviewProject.Example().Register;
        change(reg);
        try{reg.Validate();}catch(InvalidDataException){count++;return;}
        throw new Exception("Invalid register accepted");
    }
    static Button Find(Control parent,string name){
        return parent.Controls.OfType<Button>().Single(b=>b.Text==name);
    }
    public static int RunTests(){
        Reject(r=>r.Assets.Add(new AssetRow{Id="p-204",Name="Other"}));
        Reject(r=>r.Requirements[0].Parent="CTL-02");
        Reject(r=>r.Requirements[1].Asset="other");
        Reject(r=>r.Documents.Add(r.Documents[0]));
        Reject(r=>r.TestAsset="missing");
        var p=ReviewProject.Example();
        var r1=p.Register;
        r1.Documents.Add(new DocumentRow{Id="FAT-204",Revision="02",Asset="P-204",Title="Procedure"});
        r1.Requirements[0].Title="=a,\"b\"";
        Assert(r1.ToCsv(p).Contains("\"'=a,\"\"b\"\"\""),"CSV text quoting");
        Assert(r1.Evidence(r1.Requirements[0],p.Runs[0])==null,"manual");
        r1.TestAsset="";
        Assert(r1.Evidence(r1.Requirements[1],p.Runs[0])==null,"unassigned");
        r1.Assets.Add(new AssetRow{Id="ALT",Name="Second"});
        r1.TestAsset="ALT";
        Assert(r1.ToCsv(p).Split(new[]{"UNVERIFIED"},StringSplitOptions.None).Length==1+p.Runs.Count*r1.Requirements.Count,"different asset");
        r1.TestAsset="P-204";
        var saved=p.Serialize();
        var copy=ReviewProject.Restore(saved);
        Assert(copy.Register.Documents.Count==2 && copy.Register.ToCsv(copy)==r1.ToCsv(p),"round trip");
        bool legacy;
        var js=new JavaScriptSerializer();
        var old=js.DeserializeObject(ProjectFile.Unpack(saved,out legacy)) as System.Collections.Generic.IDictionary<string,object>;
        old.Remove("Procedures");old.Remove("Executions");
        var prior=ReviewProject.Restore(ProjectFile.Pack(js.Serialize(old)).Replace("EWP-4","EWP-3"));
        Assert(prior.Register.Assets.Count==2 && prior.Procedures.Count==0,"EWP-3 registers preserved");
        old.Remove("Register");
        var previous=ProjectFile.Pack(js.Serialize(old)).Replace("EWP-4","EWP-2");
        Assert(ReviewProject.Restore(previous).Register.Assets.Count==0,"previous project");
        string dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString())).FullName;
        try{
            string path=Path.Combine(dir,"test.ewp");
            File.WriteAllText(path,previous);
            using(var w=new ReviewWindow()){
                w.StartPosition=FormStartPosition.Manual;w.Location=new Point(-10000,-10000);w.ShowInTaskbar=false;
                w.Show();w.Navigate(5);Application.DoEvents();
                var panel=w.Controls.OfType<Panel>().Single(a=>a.Controls.OfType<Button>().Any(b=>b.Text=="Traceability"));
                var host=panel.Controls.OfType<Panel>().Single();
                var list=host.Controls.OfType<ListView>().Single();
                Assert(panel.Visible && list.Items.Count==p.Runs.Count,"overview");
                foreach(var tab in new[]{"Assets","Requirements","Documents","Traceability"}){
                    Find(panel,tab).PerformClick();
                    Assert(list.Items.Count==(tab=="Assets" || tab=="Documents"?1:tab=="Requirements"?3:3*p.Runs.Count),tab);
                }
                using(var img=new Bitmap(w.Width,w.Height)){
                    w.DrawToBitmap(img,new Rectangle(Point.Empty,w.Size));img.Save("bin/workspace.png");
                }
                list.Items[p.Runs.Count].Selected=true;Application.DoEvents();
                Find(host,"View evidence").PerformClick();
                Assert(!panel.Visible && w.Text.StartsWith("Review"),"jump");
                w.OpenWorkspace(path);w.Navigate(5);
                Assert(list.Items.Count==0,"no evidence carried over");
                Find(panel,"Project files").PerformClick();
                Assert(list.Items.Count==1 && list.Items[0].Text=="test.ewp","folder");
            }
        }finally{File.Delete(Path.Combine(dir,"test.ewp"));Directory.Delete(dir);}
        return count;
    }
}
