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
                    resume.Text="Recovery copies available. Select File > Recover project.";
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
            status.Text="Unsaved  /  Copy at "+DateTime.Now.ToString("HH:mm:ss");
        }catch(Exception ex){
            LogFailure("snapshot",ex);status.Text="Recovery failed. Save now.";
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
        using(var d=new Form{Text="Recover project  |  Workbench",Font=Font,BackColor=Studio.Surface,ForeColor=Navy,
            ClientSize=new Size(732,418),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,StartPosition=FormStartPosition.CenterParent}){
            Caption(d,"Project recovery",21,12,650,38,16,Navy,true);
            Caption(d,"Open a copy for inspection. The original project is unchanged until you explicitly save.",22,55,690,34,10,Slate);
            var list=Put(d,new ListView{View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,
                HeaderStyle=ColumnHeaderStyle.Nonclickable},22,100,688,234);
            list.Columns.Add("Saved locally",193);list.Columns.Add("Project",362);list.Columns.Add("Size",104);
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
            var open=Cmd(d,"Restore copy",548,357,162,delegate{
                if(list.SelectedItems.Count==0)return;
                RestoreCopy((string)list.SelectedItems[0].Tag);d.Close();
            },true);
            open.Enabled=list.Items.Count>0;
            if(open.Enabled)list.Items[0].Selected=true;
            else Caption(d,"No recovery copies available.",28,349,330,44,10,Slate);
            list.DoubleClick+=delegate{open.PerformClick();};
            var remove=Cmd(d,"Delete copy",22,357,143,delegate{
                if(list.SelectedItems.Count!=1)return;
                var item=list.SelectedItems[0];
                string path=(string)item.Tag;
                if(path.EndsWith("-"+sessionId+".recovery.json",StringComparison.OrdinalIgnoreCase)){
                    MessageBox.Show(d,"Save the active project to remove its recovery copies.");return;
                }
                if(MessageBox.Show(d,"Permanently delete this recovery copy?","Delete copy",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                File.Delete(path);item.Remove();open.Enabled=list.Items.Count>0;
            });
            remove.Visible=open.Enabled;
            Cmd(d,"Cancel",410,357,125,d.Close);
            d.ShowDialog(this);
        }
    }
}
