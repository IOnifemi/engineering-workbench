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
public sealed class CriteriaEditor:StudioForm {
    TextBox id;
    NumericUpDown band,deadline,dwell,lead;
    StudioListBox prior;
    StudioButton apply;
    Label message;
    StudioList preview;
    ReviewProject p;
    public string Reason;
    public Criteria Proposal;
    public List<Run> Evaluated;
    Label TextAt(string t,int x,int y,int width,Font font,Color color){
        var l=new Label{Text=t,Font=font,ForeColor=color,TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false,AutoEllipsis=true};
        l.SetBounds(x,y,width,20);Controls.Add(l);return l;
    }
    NumericUpDown Number(string caption,int x,int y,bool percent=false){
        TextAt(caption,x,y,196,Studio.Small,Studio.Muted);
        var v=Studio.Field(this,new StudioNumber{Minimum=0,Maximum=percent?99:60000,DecimalPlaces=percent?2:0,Increment=percent?.25m:100,AccessibleName=caption},x,y+24,196);
        v.ValueChanged+=delegate{InvalidatePreview();};return v;
    }
    StudioButton Act(string text,ButtonKind kind){var b=new StudioButton{Text=text,Kind=kind};Controls.Add(b);return b;}
    void InvalidatePreview(){
        if(apply==null)return;
        apply.Enabled=false;Evaluated=null;preview.Items.Clear();
        message.Text="Preview all recordings before applying changes.";
    }
    public CriteriaEditor(ReviewProject project){
        p=project;Text="Acceptance criteria";
        StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.FixedDialog;
        MaximizeBox=MinimizeBox=false;ShowInTaskbar=false;ClientSize=new Size(880,600);
        TextAt("Acceptance criteria",24,18,460,Studio.Heading,Studio.Ink).Height=24;
        TextAt(Studio.Join("Active rule "+p.Rule.Label(),"100 ms samples","Inclusive limits"),24,44,830,Studio.Small,Studio.Muted);
        TextAt("Requirement ID",24,82,196,Studio.Small,Studio.Muted);
        id=Studio.Field(this,new TextBox{MaxLength=32,AccessibleName="Requirement ID"},24,106,196);
        id.TextChanged+=delegate{InvalidatePreview();};
        band=Number("Tolerance (\u00b1%)",236,82,true);
        deadline=Number("Entry deadline (ms)",448,82);
        dwell=Number("Hold time (ms)",660,82);
        lead=Number("Ready lead time (ms)",24,152);
        TextAt("Revision history",24,222,196,Studio.Small,Studio.Muted);
        prior=Studio.Field(this,new StudioListBox{ItemHeight=30,AccessibleName="Revision history"},24,246,196,170);
        prior.Items.Add(p.Rule.Label()+", active");
        foreach(var h in p.History.AsEnumerable().Reverse())prior.Items.Add(h.Rule.Label());
        TextAt("Projected results, current \u2192 proposed",236,152,580,Studio.Small,Studio.Muted);
        preview=Studio.Field(this,new StudioList{AccessibleName="Projected results"},236,176,620,240);
        preview.Column("Recording",190);preview.Column("Start permissive",200);preview.Column("Speed tracking",220);
        message=TextAt("",24,426,832,Studio.Small,Studio.Muted);
        TextAt("Change reason",24,456,196,Studio.Small,Studio.Muted);
        var reason=Studio.Field(this,new TextBox{MaxLength=300,AccessibleName="Change reason"},24,480,832);
        var cancel=Act("Cancel",ButtonKind.Secondary);cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
        var check=Act("Preview",ButtonKind.Secondary);apply=Act("Apply revision",ButtonKind.Primary);
        Footer(cancel,check,apply);
        prior.SelectedIndexChanged+=delegate{
            int i=prior.SelectedIndex;
            if(i<0)return;
            var c=i==0?p.Rule:p.History[p.History.Count-i].Rule;
            id.Text=c.Id;band.Value=c.Band;deadline.Value=c.Deadline;dwell.Value=c.Dwell;lead.Value=c.ReadyLead;
            InvalidatePreview();
            if(i>0){
                var h=p.History[p.History.Count-i];
                message.Text=h.When==null?"Previous limits loaded. Apply to create a new revision.":Studio.Join("Superseded by "+h.Author,h.When,h.Reason);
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
        apply.Click+=delegate{
            Reason=reason.Text.Trim();
            if(Reason.Length==0){message.Text="Enter the reason for this revision.";reason.Focus();return;}
            DialogResult=DialogResult.OK;
        };
    }
}
