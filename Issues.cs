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
    void ShowIssues(int focus){
        if(project==null)return;
        var p=project;
        int origin=chart.Original?0:index;
        string subject=Studio.Join(p.Items[origin].Name,speed?"Speed tracking":"Start permissive",p.Rule.Label());
        using(var d=Sheet("Issue register",920,600)){
            Caption(d,"Issue register",24,16,420,28,Studio.Heading,Studio.Ink);
            Caption(d,"New issues are raised against "+subject,24,44,872,20,Studio.Small,Studio.Muted);
            var list=Studio.Field(d,new StudioListBox{ItemHeight=46,BackColor=Studio.Card,AccessibleName="Issues"},24,80,284,444);
            list.BackColor=Studio.Card;
            var latest=new List<IssueEvent>();
            list.Row=(g,r,i,on)=>{
                if(i==0){
                    Studio.Text(g,"\uE710",Studio.IconsSmall,new Rectangle(10,0,14,r.Height),Studio.Accent);
                    Studio.Text(g,"New issue",Studio.Body,new Rectangle(28,0,r.Width-30,r.Height),Studio.Ink);return;
                }
                var e=latest[i-1];string status=p.Status(e);
                Studio.Dot(g,10,10,8,status=="Closed"?Studio.Green:status=="Review required"?Studio.Gold:Studio.Accent);
                Studio.Text(g,"ISS-"+e.Id.ToString("000")+"  "+(e.Speed?"Speed tracking":"Start permissive"),Studio.Body,new Rectangle(28,5,r.Width-34,18),Studio.Ink);
                Studio.Text(g,Studio.Join(status,e.Owner),Studio.Small,new Rectangle(28,23,r.Width-34,18),Studio.Muted);
            };
            Caption(d,"History",328,76,300,20,Studio.Small,Studio.Muted);
            var log=Studio.Field(d,new TextBox{ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,AccessibleName="Issue history"},328,100,568,170);
            Caption(d,"Owner",328,284,180,20,Studio.Small,Studio.Muted);
            Caption(d,"Status",510,284,160,20,Studio.Small,Studio.Muted);
            Caption(d,"Passing retest",672,284,205,20,Studio.Small,Studio.Muted);
            var owner=Studio.Field(d,new TextBox{MaxLength=80,AccessibleName="Owner"},328,308,170);
            var state=Put(d,new StudioDrop{AccessibleName="Status"},510,308,150,32);
            state.Items.AddRange(new[]{"Open","In progress","Closed"});
            var test=Put(d,new StudioDrop{AccessibleName="Passing retest"},672,308,224,32);
            var candidates=new List<int>();
            state.SelectedIndexChanged+=delegate{test.Enabled=state.SelectedIndex==2;};
            Caption(d,"Finding or corrective action",328,354,520,20,Studio.Small,Studio.Muted);
            var text=Studio.Field(d,new TextBox{Multiline=true,MaxLength=500,ScrollBars=ScrollBars.Vertical,AccessibleName="Finding or corrective action"},328,378,568,146);
            var done=Cmd(d,"Done",0,0,0,d.Close);
            d.CancelButton=done;
            var jump=Cmd(d,"Locate source",0,0,0,delegate{
                var item=p.Latest().Single(x=>x.Id==list.SelectedIndex);
                d.Close();Review(item.RunIndex,item.Speed);Page(1);
            });
            Action<int> reload=id=>{
                latest=p.Latest().ToList();
                list.Items.Clear();list.Items.Add("New issue");
                foreach(var e in latest)list.Items.Add("ISS-"+e.Id.ToString("000")+", "+p.Status(e)+", "+e.Owner);
                list.SelectedIndex=Math.Min(id,latest.Count);
            };
            list.SelectedIndexChanged+=delegate{
                if(list.SelectedIndex<0)return;
                var item=p.Latest().FirstOrDefault(x=>x.Id==list.SelectedIndex);
                jump.Enabled=state.Enabled=item!=null;
                owner.Text=item==null?"":item.Owner;text.Clear();
                log.Text=item==null?"New issue for "+p.Items[origin].Name+"\r\n"+(speed?p.Runs[origin].Tracking:p.Runs[origin].Sequence).Reason:
                    string.Join("\r\n\r\n",p.Issues.Where(x=>x.Id==item.Id).Reverse().Select(x=>string.Join("\r\n",p.Describe(x).Replace("\r\n","\n").Split('\n').Select(Studio.Tidy))));
                state.SelectedItem=item==null?"Open":item.Revision==p.Rule.Revision?item.State:"In progress";
                candidates.Clear();test.Items.Clear();
                if(item!=null)for(int i=item.RunIndex+1;i<p.Runs.Count;i++){
                    if((item.Speed?p.Runs[i].Tracking:p.Runs[i].Sequence).Verdict!="PASS")continue;
                    candidates.Add(i);test.Items.Add("Retest "+i+", "+p.Items[i].Name);
                }
                test.Enabled=state.SelectedIndex==2;
            };
            var record=Cmd(d,"Record update",0,0,0,delegate{
                int id=list.SelectedIndex;
                p.Record(id,origin,speed,owner.Text,text.Text,state.Text,state.SelectedIndex==2 && test.SelectedIndex>=0?candidates[test.SelectedIndex]:-1);
                dirty=true;State();reload(p.Issues.Last().Id);if(route==0)UpdateOverview();
            },true);
            d.Footer(done,record);
            jump.SetBounds(24,d.FooterTop+14,jump.Fit(),32);
            reload(focus);d.ShowDialog(this);
        }
    }
}
