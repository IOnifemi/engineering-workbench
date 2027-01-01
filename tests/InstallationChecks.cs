using System;
using System.IO;
using System.Linq;

class InstallationChecks {
    static int passed;
    static void Verify(bool ok,string name){
        if(!ok)throw new Exception("FAIL "+name);
        Console.WriteLine("PASS "+name);passed++;
    }
    static void Refused(Action action,string name){
        try{action();}
        catch(Exception ex){
            if(!(ex is IOException || ex is InvalidOperationException || ex is UnauthorizedAccessException))throw;
            Verify(true,name);return;
        }
        throw new Exception("Unexpected success: "+name);
    }
    static bool EqualFiles(string first,string second){
        return File.ReadAllBytes(first).SequenceEqual(File.ReadAllBytes(second));
    }
    public static void Main(){
        string temp=Path.Combine(Path.GetFullPath("bin"),"Workbench test "+Guid.NewGuid().ToString("N"));
        string source=Path.Combine(temp,"Release"),dest=Path.Combine(temp,"User app");
        string app=Path.Combine(dest,"Workbench.exe"),sample=Path.Combine(dest,"examples","Nominal.csv");
        Directory.CreateDirectory(Path.Combine(source,"examples"));
        File.Copy("bin/Workbench.exe",Path.Combine(source,"Workbench.exe"));
        foreach(var f in Directory.GetFiles("examples","*.csv"))File.Copy(f,Path.Combine(source,"examples",Path.GetFileName(f)));
        File.WriteAllText(Path.Combine(source,"examples","Customer.csv"),"private");
        File.WriteAllText(Path.Combine(source,"private.ewp"),"private");
        bool runtime=Directory.Exists(@"runtime\python");
        if(runtime)foreach(string line in File.ReadAllLines(@"python\runtime.sha256")){
            var name=line.Split('|')[1];var target=Path.Combine(source,name);
            Directory.CreateDirectory(Path.GetDirectoryName(target));File.Copy(Path.Combine("bin",name),target);
        }
        Deployment.Install(source,dest);
        if(runtime)Verify(EqualFiles(Path.Combine(dest,@"python\python.exe"),@"bin\python\python.exe"),"installed Python");
        Verify(EqualFiles(app,"bin/Workbench.exe"),"installed application bytes");
        Verify(Directory.GetFiles("examples","*.csv").All(f=>EqualFiles(f,Path.Combine(dest,f))),"bundled examples");
        Verify(!File.Exists(Path.Combine(dest,"private.ewp")) && !File.Exists(Path.Combine(dest,"examples","Customer.csv")),"unlisted files excluded");
        var user=Path.Combine(dest,"project.ewp");
        File.WriteAllText(user,"unique project");
        File.AppendAllText(Path.Combine(source,"examples","Nominal.csv"),"\r\n");
        Deployment.Install(source,dest);
        Verify(EqualFiles(sample,Path.Combine(source,"examples","Nominal.csv")) && File.ReadAllText(user)=="unique project","update preserves project");
        var personal=Path.Combine(dest,"examples","Gap.csv");
        File.WriteAllText(personal,"modified");
        Deployment.Install(source,dest);
        Verify(File.ReadAllText(personal)=="modified","upgrade preserves edited example");
        using(var locked=new FileStream(app,FileMode.Open,FileAccess.Read,FileShare.None)){
            Refused(()=>Deployment.Remove(dest),"locked executable stops removal");
        }
        Verify(File.Exists(sample),"locked removal preserves examples");
        File.Delete(Path.Combine(source,"Workbench.exe"));
        Refused(()=>Deployment.Install(source,dest),"incomplete release refused");
        Verify(EqualFiles(app,"bin/Workbench.exe"),"previous executable preserved");
        Deployment.Remove(dest);
        if(runtime)Verify(!Directory.Exists(Path.Combine(dest,"python")),"runtime removed");
        Verify(!File.Exists(app) && !File.Exists(sample) && File.ReadAllText(user)=="unique project","remove preserves project");
        Verify(File.ReadAllText(personal)=="modified","removal preserves edited example");
        string foreign=Path.Combine(temp,"Other");
        Directory.CreateDirectory(foreign);
        var existing=Path.Combine(foreign,"Workbench.exe");
        File.WriteAllText(existing,"unrelated");
        File.Copy("bin/Workbench.exe",Path.Combine(source,"Workbench.exe"));
        Refused(()=>Deployment.Install(source,foreign),"unrelated install refused");
        Refused(()=>Deployment.Remove(foreign),"unrelated removal refused");
        Verify(File.ReadAllText(existing)=="unrelated","unrelated content unchanged");
        Console.WriteLine(passed+" deployment checks passed");
        foreach(var path in Directory.GetFiles(temp,"*",SearchOption.AllDirectories))File.Delete(path);
        foreach(var path in Directory.GetDirectories(temp,"*",SearchOption.AllDirectories).OrderByDescending(p=>p.Length))Directory.Delete(path);
        Directory.Delete(temp);
    }
}
