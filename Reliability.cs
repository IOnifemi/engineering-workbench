using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

public partial class ReviewWindow {
    readonly Timer recoveryTimer=new Timer{Interval=30000};
    readonly string sessionId=Guid.NewGuid().ToString("N");
    RecoveryStore storage;
    bool needsSnapshot,crashing;
    public static string RecoveryFolder {
        get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"EngineeringWorkbench","Recovery");}
    }
    public void EnableRecovery(RecoveryStore store){
        storage=store;
        recoveryTimer.Tick+=delegate{Checkpoint();};
        FormClosed+=delegate{recoveryTimer.Dispose();if(!crashing)ClearSession();};
        Shown+=delegate{
            try{
                if(storage.List().Length>0)
                    overviewInfo.Text="Recovery copies available. Choose File, then Recover project.";
            }catch(Exception ex){LogFailure("list",ex);}
        };
    }
    void LogFailure(string operation,Exception ex){
        try{if(storage!=null)storage.Log(operation,ex);}catch{}
    }
    void ScheduleRecovery(){
        needsSnapshot=dirty;
        if(storage==null)return;
        if(dirty && !recoveryTimer.Enabled)recoveryTimer.Start();
        if(!dirty)recoveryTimer.Stop();
    }
    void ClearSession(){
        if(storage==null)return;
        try{storage.Clear(sessionId);}
        catch(Exception ex){LogFailure("clear",ex);status.Text="Recovery copy retained";}
    }
    public void Checkpoint(){
        if(storage==null || project==null || !dirty || !needsSnapshot || loading)return;
        try{
            storage.Snapshot(sessionId,project.Serialize());
            needsSnapshot=false;
            status.Text="Unsaved, copy kept at "+DateTime.Now.ToString("HH:mm:ss");
        }catch(Exception ex){
            status.ForeColor=Studio.Red;LogFailure("snapshot",ex);status.Text="Recovery failed. Save now.";
        }
    }
    public void Unexpected(Exception error){
        if(crashing)return;
        crashing=true;
        LogFailure("unexpected",error);
        Checkpoint();
        MessageBox.Show("Workbench must close. On restart, use File > Recover project to check for a recent copy. Unsaved acquisition data may be lost.",
            "Unexpected error",MessageBoxButtons.OK,MessageBoxIcon.Error);
        Environment.Exit(1);
    }
    public void RestoreCopy(string path){
        if(new FileInfo(path).Length>24000000)throw new InvalidDataException("Recovery copy exceeds project limit.");
        var restored=ReviewProject.Restore(File.ReadAllText(path));
        if(!Discard())return;
        LoadProject(restored,restored.Items.Count-1);Navigate(1);dirty=true;State();Checkpoint();
    }
    void RecoverProject(){
        if(storage==null)return;
        var files=storage.List();
        using(var d=Sheet("Recover project",720,440)){
            Caption(d,"Recover project",24,16,650,28,Studio.Heading,Studio.Ink);
            Caption(d,"Opens a copy for inspection. The original project is unchanged until you save.",24,44,670,20,Studio.Small,Studio.Muted);
            var list=Studio.Field(d,new StudioList{AccessibleName="Recovery copies"},24,80,672,284);
            list.Column("Saved locally",190);list.Column("Project",360);list.Column("Size",100);
            foreach(string path in files){
                try{
                    var f=new FileInfo(path);
                    string name="Unavailable";
                    if(f.Length<=24000000){
                        using(var reader=new StreamReader(path)){
                            var buffer=new char[4096];int length=reader.ReadBlock(buffer,0,buffer.Length);
                            var match=System.Text.RegularExpressions.Regex.Match(new string(buffer,0,length),"\\\"Title\\\"\\s*:\\s*(\\\"(?:[^\\\"\\\\]|\\\\.)*\\\")");
                            if(match.Success)name=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<string>(match.Groups[1].Value);
                        }
                    }
                    list.Items.Add(new ListViewItem(new[]{f.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss"),name,((f.Length+1023)/1024)+" KiB"}){Tag=path});
                }catch(Exception ex){LogFailure("inspect",ex);}
            }
            var open=Cmd(d,"Restore copy",0,0,0,delegate{
                if(list.SelectedItems.Count==0)return;
                RestoreCopy((string)list.SelectedItems[0].Tag);d.Close();
            },true);
            open.Enabled=list.Items.Count>0;
            if(open.Enabled)list.Items[0].Selected=true;
            list.DoubleClick+=delegate{open.PerformClick();};
            var remove=Cmd(d,"Delete copy",0,0,0,delegate{
                if(list.SelectedItems.Count!=1)return;
                var item=list.SelectedItems[0];
                string path=(string)item.Tag;
                if(path.EndsWith("-"+sessionId+".recovery.json",StringComparison.OrdinalIgnoreCase)){
                    Studio.Tell(d,"This copy belongs to the active project. Save the project to remove its recovery copies.","Copy in use");return;
                }
                if(!Studio.Ask(d,"This recovery copy will be permanently deleted.","Delete recovery copy?","Delete copy",true))return;
                File.Delete(path);item.Remove();open.Enabled=list.Items.Count>0;
            });
            remove.Kind=ButtonKind.Danger;
            var cancel=Cmd(d,"Cancel",0,0,0,d.Close);d.CancelButton=cancel;
            d.Footer(cancel,open);
            remove.SetBounds(24,d.FooterTop+14,remove.Fit(),32);remove.Visible=open.Enabled;
            if(!open.Enabled)Caption(d,"No recovery copies available.",24,d.FooterTop+14,330,32,Studio.Body,Studio.Muted);
            d.ShowDialog(this);
        }
    }
}
