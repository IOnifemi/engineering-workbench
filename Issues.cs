using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;

public sealed class IssueEvent {
    public int Id,RunIndex,Revision,Retest=-1;
    public bool Speed;
    public string Owner,Action,State,Author,When,Finding;
}
public sealed partial class ReviewProject {
    public List<IssueEvent> Issues=new List<IssueEvent>();
    public IEnumerable<IssueEvent> Latest(){return Issues.GroupBy(x=>x.Id).Select(g=>g.Last());}
    public int OpenCount(){return Latest().Count(x=>x.State!="Closed" || x.Revision!=Rule.Revision);}
    public string Status(IssueEvent e){return e.Revision!=Rule.Revision?"Review required":e.State;}
    public void Record(int id,int run,bool speed,string owner,string action,string state,int retest){
        var old=Issues.LastOrDefault(x=>x.Id==id);
        if(id!=0 && old==null)throw new InvalidDataException("Unknown issue.");
        if(old!=null){run=old.RunIndex;speed=old.Speed;}
        var check=speed?Runs[run].Tracking:Runs[run].Sequence;
        var entry=new IssueEvent{Id=id==0?Latest().Count()+1:id,RunIndex=run,Speed=speed,Owner=owner.Trim(),Action=action.Trim(),
            State=state,Retest=retest,Revision=Rule.Revision,When=DateTime.UtcNow.ToString("u"),Author=Environment.UserName,
            Finding=old==null?check.Verdict+" at row "+Runs[run].Samples[check.Index].Row:old.Finding};
        ValidateEvent(entry,old);
        Issues.Add(entry);Revision="CONTROL-01";
    }
    void ValidateEvent(IssueEvent e,IssueEvent old){
        if(Issues.Count>=500 || e==null || e.Revision<1 || e.Revision>Rule.Revision || e.RunIndex<0 || e.RunIndex>=Runs.Count ||
           String.IsNullOrWhiteSpace(e.Owner) || e.Owner.Length>80 || String.IsNullOrWhiteSpace(e.Action) || e.Action.Length>500 ||
           String.IsNullOrWhiteSpace(e.Author) || String.IsNullOrWhiteSpace(e.When))throw new InvalidDataException("Provide an owner and a finding or corrective action. Limit 500 entries.");
        if(old==null && (e.Id!=Latest().Count()+1 || e.State!="Open"))throw new InvalidDataException("New issues must start open.");
        if(old!=null && (old.Speed!=e.Speed || old.RunIndex!=e.RunIndex || e.Revision<old.Revision || e.Finding!=old.Finding))
            throw new InvalidDataException("Issue origin cannot change.");
        if(e.State=="Closed"){
            if(e.Retest<=e.RunIndex || e.Retest>=Runs.Count)throw new InvalidDataException("Choose a later retest for closure.");
            var r=Runs[e.Retest];
            if(e.Revision!=Rule.Revision){
                var h=History[e.Revision-1];
                if(e.Retest>=h.Results.Length)throw new InvalidDataException("Retest not present in this revision.");
                r=Run.Evaluate(r.Source,h.Rule,default(System.Threading.CancellationToken),r.Mapping);
            }
            if((e.Speed?r.Tracking:r.Sequence).Verdict!="PASS")throw new InvalidDataException("The linked check must pass on the retest.");
        }else if((e.State!="Open" && e.State!="In progress") || e.Retest!=-1)throw new InvalidDataException("Invalid issue status.");
    }
    public void RestoreIssues(List<IssueEvent> entries){
        if(entries==null)throw new InvalidDataException("Missing issue register.");
        foreach(var e in entries){
            ValidateEvent(e,Issues.LastOrDefault(x=>e!=null && e.Id==x.Id));Issues.Add(e);
        }
    }
    public string Describe(IssueEvent e){
        return "ISS-"+e.Id.ToString("000")+"   "+e.State+"   /   Rev "+e.Revision+"   /   "+e.When+"   /   "+e.Author+
            "\r\n"+Items[e.RunIndex].Name+"   •   "+(e.Speed?"Speed tracking":"Start permissive")+"   •   "+e.Finding+
            (e.Retest<0?"":"   →   "+Items[e.Retest].Name)+"\r\nOwner: "+e.Owner+"     "+e.Action;
    }
    public string IssueReport(){
        return string.Join("\r\n\r\n",Latest().Select(e=>"ISS-"+e.Id.ToString("000")+"    Current status: "+Status(e)+"\r\n"+
            string.Join("\r\n",Issues.Where(x=>x.Id==e.Id).Select(Describe))));
    }
}
public partial class ReviewWindow {
    void ShowIssues(){
        if(project==null)return;
        var p=project;
        int origin=chart.Original?0:index;
        using(var d=new Form{Text="Issue register  |  Workbench",StartPosition=FormStartPosition.CenterParent,
            BackColor=Studio.Surface,ForeColor=Navy,Font=Font,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ClientSize=new Size(922,574)}){
            Caption(d,"Issue register",22,12,420,44,17,Navy,true);
            Caption(d,p.Rule.Label()+"    /    "+p.Items[origin].Name+"    /    "+(speed?"Speed tracking":"Start permissive"),24,56,870,32,10,Slate);
            var list=Put(d,new ListBox{IntegralHeight=false},24,102,290,391);
            var log=Put(d,new TextBox{ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,BackColor=Color.White},334,102,564,158);
            Caption(d,"Owner",334,273,180,26,10,Slate);
            Caption(d,"Status",514,273,160,26,10,Slate);
            Caption(d,"Passing retest",674,273,205,26,10,Slate);
            var owner=Put(d,new TextBox{MaxLength=80},334,303,166,30);
            var state=Put(d,new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList},514,303,146,30);
            state.Items.AddRange(new[]{"Open","In progress","Closed"});
            var test=Put(d,new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList},674,303,224,30);
            var candidates=new List<int>();
            state.SelectedIndexChanged+=delegate{test.Enabled=state.SelectedIndex==2;};
            Caption(d,"Finding or corrective action",334,344,520,28,10,Slate);
            var text=Put(d,new TextBox{Multiline=true,MaxLength=500,ScrollBars=ScrollBars.Vertical},334,377,564,116);
            var done=Cmd(d,"Done",608,512,110,d.Close);
            d.CancelButton=done;
            var jump=Cmd(d,"Locate source",24,512,168,delegate{
                var item=p.Latest().Single(x=>x.Id==list.SelectedIndex);
                speed=item.Speed;attempts.SelectedIndex=item.RunIndex;RefreshReview();Page(1);d.Close();
            });
            Action<int> reload=id=>{
                list.Items.Clear();list.Items.Add("+   New issue");
                foreach(var e in p.Latest())list.Items.Add("ISS-"+e.Id.ToString("000")+"    "+p.Status(e)+"    "+e.Owner);
                list.SelectedIndex=id;
            };
            list.SelectedIndexChanged+=delegate{
                if(list.SelectedIndex<0)return;
                var item=p.Latest().FirstOrDefault(x=>x.Id==list.SelectedIndex);
                jump.Enabled=state.Enabled=item!=null;
                owner.Text=item==null?"":item.Owner;text.Clear();
                log.Text=item==null?"New issue for "+p.Items[origin].Name+"\r\n"+(speed?p.Runs[origin].Tracking:p.Runs[origin].Sequence).Reason:
                    string.Join("\r\n\r\n",p.Issues.Where(x=>x.Id==item.Id).Reverse().Select(p.Describe));
                state.SelectedItem=item==null?"Open":item.Revision==p.Rule.Revision?item.State:"In progress";
                candidates.Clear();test.Items.Clear();
                if(item!=null)for(int i=item.RunIndex+1;i<p.Runs.Count;i++){
                    if((item.Speed?p.Runs[i].Tracking:p.Runs[i].Sequence).Verdict!="PASS")continue;
                    candidates.Add(i);test.Items.Add("Retest "+i+" / "+p.Items[i].Name);
                }
                test.Enabled=state.SelectedIndex==2;
            };
            Cmd(d,"Record update",730,512,168,delegate{
                int id=list.SelectedIndex;
                p.Record(id,origin,speed,owner.Text,text.Text,state.Text,state.SelectedIndex==2 && test.SelectedIndex>=0?candidates[test.SelectedIndex]:-1);
                dirty=true;State();reload(p.Issues.Last().Id);
            },true);
            reload(0);d.ShowDialog(this);
        }
    }
}
