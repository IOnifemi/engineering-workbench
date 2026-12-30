using System;
using System.Linq;
using System.IO;
using System.Windows.Forms;

class RecoveryChecks{
    static int n;
    static void Check(bool result,string name){
        if(!result)throw new Exception(name);
        Console.WriteLine("PASS "+name);n++;
    }
    public static void SimulateExit(string dir){
        var store=new RecoveryStore(dir);
        var w=new ReviewWindow{ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,Location=new System.Drawing.Point(-10000,-10000)};
        w.EnableRecovery(store);
        var timer=(Timer)typeof(ReviewWindow).GetField("recoveryTimer",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(w);
        if(timer.Interval!=30000)throw new Exception("Unexpected checkpoint interval");
        timer.Interval=100;
        w.Show();
        w.Controls.OfType<Panel>().SelectMany(panel=>panel.Controls.OfType<TextBox>()).Single().Text="Unsaved session";
        var clock=System.Diagnostics.Stopwatch.StartNew();
        while(store.List().Length==0 && clock.ElapsedMilliseconds<5000){Application.DoEvents();System.Threading.Thread.Sleep(10);}
        Environment.Exit(store.List().Length==1?27:28);
    }
    public static int RunTests(){
        string dir=Path.GetFullPath(Path.Combine("bin","recovery-"+Guid.NewGuid().ToString("N")));
        var store=new RecoveryStore(dir);
        string id=Guid.NewGuid().ToString("N"),path=Path.Combine(dir,"Report.ewp");
        var p=ReviewProject.Example();
        Directory.CreateDirectory(dir);
        using(var child=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
            Application.ExecutablePath,"--simulate-exit \""+dir+"\""){UseShellExecute=false,CreateNoWindow=true})){
            Check(child.WaitForExit(15000) && child.ExitCode==27 && ReviewProject.Restore(File.ReadAllText(store.List().Single())).Note=="Unsaved session","timer snapshot survives abrupt process exit");
        }
        File.Delete(store.List().Single());
        for(int i=0;i<6;i++){
            p.Note="Version "+i;
            store.Snapshot(id,p.Serialize());RecoveryStore.Save(path,p.Serialize());
        }
        Check(store.List().Length==3 && ReviewProject.Restore(File.ReadAllText(store.List()[0])).Note=="Version 5","three recovery copies newest first");
        var backups=Directory.GetFiles(path+".backups","*.bak").OrderByDescending(s=>s).ToArray();
        Check(backups.Length==3 && ReviewProject.Restore(File.ReadAllText(backups[0])).Note=="Version 4","previous saved versions");
        using(var locked=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.None)){
            try{RecoveryStore.Save(path,"bad");throw new Exception("locked save succeeded");}
            catch(IOException){}
        }
        Check(File.ReadAllText(path)==p.Serialize() && Directory.GetFiles(dir,"*.tmp").Length==0,"failed save keeps original and removes temp");
        File.WriteAllText(Path.Combine(dir,"unrelated.txt"),"keep");
        store.Clear(id);
        Check(store.List().Length==0 && File.Exists(Path.Combine(dir,"unrelated.txt")),"targeted cleanup");
        for(int i=0;i<26;i++)store.Snapshot(Guid.NewGuid().ToString("N"),p.Serialize());
        Check(store.List().Length==24,"global retention cap");
        store.Log("C:\\sensitive\\private.csv",new IOException("CUSTOMER"));
        var log=File.ReadAllText(Directory.GetFiles(dir,"*.log").Single());
        Check(!log.Contains("private") && !log.Contains("CUSTOMER") && log.Contains("IOException"),"sanitized log");
        using(var w=new ReviewWindow()){
            w.EnableRecovery(store);
            w.StartPosition=FormStartPosition.Manual;w.Location=new System.Drawing.Point(-10000,-10000);w.ShowInTaskbar=false;w.Show();
            w.RestoreCopy(backups[0]);
            Check(ReviewProject.Restore(File.ReadAllText(store.List()[0])).Note=="Version 4","recovered copy becomes unsaved project");
            var latest=store.List()[0];
            w.Checkpoint();Check(store.List()[0]==latest,"unchanged project not rewritten");
            File.WriteAllText(Path.Combine(dir,"broken.json"),"{broken");
            bool rejected=false;
            try{w.RestoreCopy(Path.Combine(dir,"broken.json"));}catch(Exception){rejected=true;}
            Check(rejected && store.List()[0]==latest,"invalid copy rejected before replacement");
            w.LoadProject(p,0);
        }
        foreach(string f in Directory.GetFiles(dir))File.Delete(f);
        foreach(string f in backups)File.Delete(f);
        Directory.Delete(path+".backups");Directory.Delete(dir);
        return n;
    }
}
