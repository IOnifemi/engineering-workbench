using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;
class MappingChecks {
    static int count;
    static void Test(bool ok,string label){
        if(!ok)throw new Exception(label);
        Console.WriteLine("PASS "+label);count++;
    }
    static void Reject(Action action,string label){
        try{action();}catch(FormatException){Test(true,label);return;}
        throw new Exception(label);
    }
    public static int RunTests(){
        var raw=File.ReadAllBytes("examples/Mapped-drive.csv");
        var map=new SignalMap{Separator=";",DecimalComma=true,Tags=new[]{"Clock","Interlock","RunCmd","SP","Motor","Output"},Modes=new[]{1,1,0,2,2,1}};
        var p=new ReviewProject{Title="Import test"};
        p.Add("input.csv",raw,map);
        var r=p.Runs.Single();
        Test(r.Sequence.Verdict=="PASS" && r.Tracking.Verdict=="PASS" && r.Samples[1].Duty==75 && r.Samples[6].Measured==1140,"decimal comma, flags, polarity and conversions");
        var restored=ReviewProject.Restore(p.Serialize());
        Test(restored.Runs[0].Source.SequenceEqual(raw) && restored.Report().Contains("Active low"),"raw bytes and mapping preserved");
        var c=Criteria.Default();c.Revision=2;c.Deadline=400;
        restored.Revise(c);
        Test(restored.Runs[0].Tracking.Verdict=="FAIL","mapped criteria re-evaluation");
        string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");
        try{
            File.WriteAllText(path,Workbench.Report(r,"file.csv",raw));
            Test(Workbench.Read(path).Hash==r.Hash,"mapped evidence round trip");
        }finally{File.Delete(path);}
        Test(SignalMap.Fields("\"a,b\",\"a\"\"b\"",",",1).SequenceEqual(new[]{"a,b","a\"b"}),"escaped CSV");
        Reject(()=>SignalMap.Header("a;b;c;d;e;A",";"),"duplicate header");
        Reject(()=>map.Normalize(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(raw).Replace("OFF","BAD"))),"unknown flag");
        using(var d=new MappingDialog(raw,"Mapped-drive.csv",Criteria.Default(),map)){
            d.StartPosition=FormStartPosition.Manual;d.Location=new Point(-10000,-10000);d.ShowInTaskbar=false;d.Show();d.Check();
            Test(d.Mapping!=null && d.Controls.OfType<ListView>().Single().Items.Count==10,"mapping reuse and preview");
            using(var bmp=new Bitmap(d.Width,d.Height)){d.DrawToBitmap(bmp,new Rectangle(Point.Empty,d.Size));bmp.Save("bin/mapping.png");}
            d.Controls.OfType<ComboBox>().First(x=>x.Text=="Active low").SelectedIndex=0;
            Test(d.Mapping==null,"changing polarity invalidates preview");
        }
        foreach(var sep in new[]{"\t","|"}){
            map.Separator=sep;map.Modes[0]=3;
            var lines=SignalMap.Lines(raw);
            for(int i=1;i<lines.Length;i++)lines[i]="2026-01-01T00:00:00."+(i-1)+"Z"+lines[i].Substring(lines[i].IndexOf(';'));
            var csv=map.Normalize(Encoding.UTF8.GetBytes(string.Join("\n",lines).Replace(";",sep)));
            Test(Run.FromBytes(csv).Samples.Last().Time==900,"ISO timestamp "+(sep=="|"?"pipe":"tab"));
        }
        return count;
    }
}
