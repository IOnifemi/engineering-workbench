using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Linq;
using System.Collections.Generic;

public sealed class Criteria {
    public string Id;
    public int Revision,Deadline,Dwell,ReadyLead;
    public decimal Band;
    public static Criteria Default(){
        return new Criteria{Id="DRIVE-01",Revision=1,Deadline=500,Dwell=300,ReadyLead=100,Band=5};
    }
    public string Label(){return Id+" / "+Revision+".0";}
    public string Tracking(){return "Within "+Band.ToString("0.##")+"% by "+Deadline+" ms, held for "+Dwell+" ms";}
    public string Sequence(){return "Ready high for "+ReadyLead+" ms before start and at the edge";}
    public bool Same(Criteria c){return Id==c.Id && Deadline==c.Deadline && Dwell==c.Dwell && ReadyLead==c.ReadyLead && Band==c.Band;}
    public void Validate(){
        if(Id==null || !System.Text.RegularExpressions.Regex.IsMatch(Id,@"\A[A-Za-z0-9][A-Za-z0-9_.-]{0,31}\z"))
            throw new InvalidDataException("Use 1-32 letters, digits, dots, underscores or hyphens. Begin with a letter or digit.");
        if(Revision<1 || Revision>101 || Band<0.01m || Band>99 || Decimal.Round(Band,2)!=Band)
            throw new InvalidDataException("Invalid revision or speed tolerance. Use 0.01 to 99 percent.");
        foreach(int ms in new[]{Deadline,Dwell,ReadyLead})
            if(ms<100 || ms>60000 || ms%100!=0)throw new InvalidDataException("Use 100 to 60000 ms in multiples of the 100 ms sampling period.");
    }
}
public sealed class PreviousCriteria {
    public Criteria Rule;
    public string[] Results;
    public string Author,When,Reason;
}
public sealed class CriteriaEditor:Form {
    TextBox id;
    NumericUpDown band,deadline,dwell,lead;
    ListBox prior;
    Button apply;
    Label message;
    ListView preview;
    ReviewProject p;
    public string Reason;
    public Criteria Proposal;
    public List<Run> Evaluated;
    T Add<T>(T c,int x,int y,int w,int h)where T:Control{
        c.SetBounds(x,y,w,h);Controls.Add(c);return c;
    }
    void TextAt(string t,int x,int y,int width){
        Add(new Label{Text=t,TextAlign=ContentAlignment.MiddleLeft},x,y,width,27);
    }
    NumericUpDown Number(string caption,int x,int y,bool percent=false){
        TextAt(caption,x,y,191);
        var v=Add(new NumericUpDown{Minimum=0,Maximum=percent?99:60000,DecimalPlaces=percent?2:0,Increment=percent?.25m:100},x,y+30,180,30);
        v.ValueChanged+=delegate{InvalidatePreview();};return v;
    }
    void InvalidatePreview(){
        if(apply==null)return;
        apply.Enabled=false;Evaluated=null;preview.Items.Clear();
        message.Text="Preview all recordings before applying changes.";
    }
    public CriteriaEditor(ReviewProject project){
        p=project;Text="Acceptance criteria  |  Workbench";BackColor=Studio.Surface;ForeColor=Studio.Ink;
        StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.FixedDialog;
        MaximizeBox=MinimizeBox=false;Font=new Font("Segoe UI",10);ClientSize=new Size(850,625);
        Add(new Label{Text="Acceptance criteria",Font=new Font("Segoe UI",16,FontStyle.Bold)},22,16,460,38);
        TextAt("Active rule     "+p.Rule.Label()+"     /     100 ms samples     /     Inclusive limits",24,56,810);
        TextAt("Requirement ID",24,93,185);
        id=Add(new TextBox{MaxLength=32},24,123,180,30);
        id.TextChanged+=delegate{InvalidatePreview();};
        band=Number("Tolerance (±%)",232,93,true);
        deadline=Number("Entry deadline (ms)",440,93);
        dwell=Number("Hold time (ms)",648,93);
        lead=Number("Ready lead time (ms)",24,163);
        TextAt("Revision history",24,238,190);
        prior=Add(new ListBox{IntegralHeight=false},24,269,180,178);
        prior.Items.Add(p.Rule.Label()+"  (active)");
        foreach(var h in p.History.AsEnumerable().Reverse())prior.Items.Add(h.Rule.Label());
        TextAt("Projected results     /     Current → proposed",232,183,580);
        preview=Add(new ListView{View=View.Details,FullRowSelect=true,HeaderStyle=ColumnHeaderStyle.Nonclickable},232,219,596,228);
        preview.Columns.Add("Recording",178);preview.Columns.Add("Start permissive",194);preview.Columns.Add("Speed tracking",198);
        message=Add(new Label{ForeColor=Studio.Muted},24,461,804,42);
        var cancel=Add(new Button{Text="Cancel",DialogResult=DialogResult.Cancel},428,507,105,36);CancelButton=cancel;
        var check=Add(new Button{Text="Preview"},545,507,112,36);
        apply=Add(new Button{Text="Apply revision"},669,507,159,36);
        Studio.Style(cancel);Studio.Style(check);Studio.Style(apply,true);
        prior.SelectedIndexChanged+=delegate{
            int i=prior.SelectedIndex;
            if(i<0)return;
            var c=i==0?p.Rule:p.History[p.History.Count-i].Rule;
            id.Text=c.Id;band.Value=c.Band;deadline.Value=c.Deadline;dwell.Value=c.Dwell;lead.Value=c.ReadyLead;
            InvalidatePreview();
            if(i>0){
                var h=p.History[p.History.Count-i];
                message.Text=h.When==null?"Previous limits loaded. Apply to create a new revision.":"Superseded by "+h.Author+"   /   "+h.When+"   /   "+h.Reason;
            }
        };
        prior.SelectedIndex=0;
        check.Click+=delegate{
            InvalidatePreview();
            try{
                Proposal=new Criteria{Id=id.Text.Trim(),Revision=p.Rule.Revision+1,Band=band.Value,Deadline=(int)deadline.Value,Dwell=(int)dwell.Value,ReadyLead=(int)lead.Value};
                Proposal.Validate();
                Evaluated=p.Evaluate(Proposal);
                int changes=0;
                for(int i=0;i<Evaluated.Count;i++){
                    Run a=p.Runs[i],b=Evaluated[i];
                    var row=new ListViewItem(p.Items[i].Name);
                    foreach(var pair in new[]{new[]{a.Sequence,b.Sequence},new[]{a.Tracking,b.Tracking}}){
                        bool changed=pair[0].Verdict!=pair[1].Verdict;
                        row.SubItems.Add(changed?pair[0].Verdict+" → "+pair[1].Verdict:pair[0].Verdict);
                        if(changed){changes++;row.ForeColor=Studio.Accent;}
                    }
                    preview.Items.Add(row);
                }
                apply.Enabled=!Proposal.Same(p.Rule);
                message.Text=apply.Enabled?changes+" check verdicts change. Apply "+Proposal.Label()+" to all runs, then save the project.":"No changes to the active criteria.";
            }catch(Exception ex){message.Text=ex.Message;}
        };
        cancel.Top=check.Top=apply.Top=567;
        TextAt("Change reason",24,511,165);
        var reason=Add(new TextBox{MaxLength=300},191,511,637,30);
        apply.Click+=delegate{
            Reason=reason.Text.Trim();
            if(Reason.Length==0){message.Text="Enter the reason for this revision.";reason.Focus();return;}
            DialogResult=DialogResult.OK;
        };
    }
}
