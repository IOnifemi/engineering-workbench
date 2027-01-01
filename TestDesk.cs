using System;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;

public partial class ReviewWindow {
    StudioPanel desk,deskRail,stepCard;
    StudioListBox plans,journal;
    StudioDrop sources;
    Label testTitle,testHint,inspection,evidenceTitle;
    DataGridView steps;
    StudioButton execute,revise,addPlan;
    string outcome="";
    bool filling;
    ReviewProject bound;
    DataGridView Table(Control parent,int y,int height,bool edit){
        var g=Put(parent,new DataGridView{AllowUserToAddRows=edit,AllowUserToDeleteRows=edit,ReadOnly=!edit,
            SelectionMode=edit?DataGridViewSelectionMode.CellSelect:DataGridViewSelectionMode.FullRowSelect},0,y,parent.Width,height);
        Studio.Table(g);g.RowTemplate.Height=40;
        return g;
    }
    // Procedures and signed executions on the left, the selected run step by step on the right.
    void CreateDesk(){
        desk=Put(this,new StudioPanel{Visible=false},Inset,TopBar,900,700);
        Studio.HeaderRule(desk);Studio.RailRule(desk);
        testTitle=Caption(desk,"Test execution",24,14,400,28,Studio.Title,Studio.Ink);
        testHint=Caption(desk,"",24,43,400,20,Studio.Small,Studio.Muted);
        addPlan=Cmd(desk,"New procedure",0,0,0,()=>EditPlan(false));
        revise=Cmd(desk,"Revise",0,0,0,()=>EditPlan(true));
        execute=Cmd(desk,"Run & sign off",0,0,0,SignOff,true);
        desk.Paint+=delegate(object s,PaintEventArgs e){
            if(outcome!="")Studio.Badge(e.Graphics,outcome,testTitle.Left+Math.Min(testTitle.Width-4,Studio.Width(testTitle.Text,testTitle.Font)+12),29);
        };
        deskRail=Put(desk,new StudioPanel(),0,Studio.HeaderHeight,Studio.RailWidth,500);
        Caption(deskRail,"Procedures",24,14,200,22,Studio.Small,Studio.Muted);
        plans=Put(deskRail,new StudioListBox{ItemHeight=46,AccessibleName="Procedures"},14,40,Studio.RailWidth-28,140);
        plans.Row=(g,r,i,on)=>{
            var p=(Procedure)plans.Items[i];
            Studio.Text(g,p.Name,Studio.Body,new Rectangle(10,5,r.Width-16,18),Studio.Ink);
            Studio.Text(g,Studio.Join(p.Asset,"Rev "+p.Revision,Quantity(p.Steps.Count,"step")),Studio.Small,new Rectangle(10,23,r.Width-16,18),Studio.Muted);
        };
        Caption(deskRail,"Executions",24,190,200,22,Studio.Small,Studio.Muted).Name="executions";
        journal=Put(deskRail,new StudioListBox{ItemHeight=46,AccessibleName="Execution history"},14,216,Studio.RailWidth-28,200);
        journal.Row=(g,r,i,on)=>{
            if(i==0){
                Studio.Text(g,"\uE710",Studio.IconsSmall,new Rectangle(10,0,14,r.Height),Studio.Accent);
                Studio.Text(g,"New execution",Studio.Body,new Rectangle(28,0,r.Width-30,r.Height),on?Studio.Ink:Studio.Muted);return;
            }
            var run=logbook[i-1];
            Studio.Dot(g,10,10,8,Studio.Tone(run.Outcome()));
            Studio.Text(g,run.Time.Substring(0,16).Replace("T"," ")+" UTC",Studio.Body,new Rectangle(28,5,r.Width-34,18),Studio.Ink);
            Studio.Text(g,Studio.Join(run.Operator,RecordingName(run)),Studio.Small,new Rectangle(28,23,r.Width-34,18),Studio.Muted);
        };
        Caption(desk,"Recording",0,92,70,32,Studio.Body,Studio.Muted).Name="recording";
        sources=Put(desk,new StudioDrop{AccessibleName="Recording under test"},0,92,260,32);
        stepCard=Put(desk,new StudioPanel{Framed=true,BackColor=Studio.Card},0,140,500,400);
        steps=Table(stepCard,6,200,false);
        string[] names={"#","Instruction","Expected","Method","Result","Comparison"};
        int[] fixedWidth={40,0,0,76,124,112};
        for(int i=0;i<names.Length;i++){
            var column=new DataGridViewTextBoxColumn{HeaderText=names[i],SortMode=DataGridViewColumnSortMode.NotSortable};
            if(fixedWidth[i]>0){column.AutoSizeMode=DataGridViewAutoSizeColumnMode.None;column.Width=fixedWidth[i];}
            steps.Columns.Add(column);
        }
        steps.DefaultCellStyle.WrapMode=DataGridViewTriState.True;steps.DefaultCellStyle.Padding=new Padding(8,10,4,10);
        steps.AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.AllCells;
        evidenceTitle=Caption(stepCard,"Step evidence",17,0,300,20,Studio.Small,Studio.Muted);
        inspection=Caption(stepCard,"",17,0,300,60,Studio.Small,Studio.Ink);inspection.TextAlign=ContentAlignment.TopLeft;
        stepCard.Paint+=delegate(object s,PaintEventArgs e){using(var p=new Pen(Studio.Line))e.Graphics.DrawLine(p,1,evidenceTitle.Top-10,stepCard.Width-2,evidenceTitle.Top-10);};
        steps.SelectionChanged+=delegate{InspectStep();};
        steps.CellDoubleClick+=delegate(object sender,DataGridViewCellEventArgs e){
            if(e.RowIndex>=0)Studio.Tell(this,(string)steps.Rows[e.RowIndex].Tag,"Step evidence");};
        journal.SelectedIndexChanged+=delegate{if(!filling)ShowSteps();};
        plans.SelectedIndexChanged+=delegate{if(!filling)HistoryList();};
        sources.SelectedIndexChanged+=delegate{if(!filling){journal.SelectedIndex=0;ShowSteps();}};
        desk.Resize+=delegate{ArrangeDesk();};
    }
    string RecordingName(Execution e){int i=project.Runs.FindIndex(r=>r.Hash==e.Hash);return i<0?"":project.Items[i].Name;}
    void ArrangeDesk(){
        if(inspection==null)return;
        int w=desk.Width,h=desk.Height,x=Studio.RailWidth+Studio.Gutter;
        int left=Studio.Actions(w-24,20,addPlan,revise,execute);
        testTitle.Width=testHint.Width=left-32;
        deskRail.Height=h-Studio.HeaderHeight;
        int split=Math.Max(100,Math.Min(Math.Max(1,plans.Items.Count)*46+6,(deskRail.Height-110)/2));
        plans.Height=split;
        deskRail.Controls["executions"].Top=split+52;
        journal.SetBounds(14,split+78,Studio.RailWidth-28,Math.Max(60,deskRail.Height-split-92));
        desk.Controls["recording"].Left=x;sources.SetBounds(x+76,92,Math.Min(320,w-x-100),32);
        stepCard.SetBounds(x,140,w-x-24,h-164);
        steps.SetBounds(1,6,stepCard.Width-2,stepCard.Height-126);
        evidenceTitle.SetBounds(17,stepCard.Height-100,stepCard.Width-34,20);
        inspection.SetBounds(17,stepCard.Height-76,stepCard.Width-34,70);
        desk.Invalidate();
    }
    void InspectStep(){inspection.Text=steps.CurrentRow==null?"":Convert.ToString(steps.CurrentRow.Tag);}
    void DeskContext(){ShowPath();}
    void RefreshDesk(){
        bool same=bound==project;bound=project;
        int last=same?plans.SelectedIndex:-1;
        int prior=same?journal.SelectedIndex:0;
        filling=true;
        plans.Items.Clear();sources.Items.Clear();
        foreach(var p in project.Procedures)plans.Items.Add(p);
        foreach(var r in project.Items)sources.Items.Add(r.Name);
        plans.SelectedIndex=last>=0?last:plans.Items.Count-1;
        sources.SelectedIndex=index;filling=false;
        HistoryList();
        if(prior>0 && prior<journal.Items.Count)journal.SelectedIndex=prior;
        ArrangeDesk();
    }
    List<Execution> logbook;
    void HistoryList(){
        filling=true;
        logbook=project.Executions.Where(e=>e.Plan==plans.SelectedIndex).Reverse().ToList();
        journal.Items.Clear();journal.Items.Add("New execution");
        foreach(var e in logbook)journal.Items.Add(e.Time.Substring(0,16).Replace("T"," ")+" UTC, "+e.Outcome()+", "+e.Operator);
        journal.SelectedIndex=0;filling=false;ShowSteps();
    }
    void ShowSteps(){
        var p=plans.SelectedItem as Procedure;
        var e=journal.SelectedIndex>0?logbook[journal.SelectedIndex-1]:null;
        steps.Rows.Clear();inspection.Text="";outcome="";
        sources.Enabled=e==null;
        revise.Enabled=p!=null && !project.Procedures.Any(q=>String.Equals(q.Name,p.Name,StringComparison.OrdinalIgnoreCase) && q.Revision>p.Revision);
        execute.Text=e==null?"Run & sign off":"New execution";
        execute.Enabled=e!=null || (p!=null && String.Equals(p.Asset,project.Register.TestAsset,StringComparison.OrdinalIgnoreCase));
        if(p==null){
            testTitle.Text="Create your first procedure";
            testHint.Text="Add equipment in Projects, set the asset under test, then choose New procedure.";ArrangeDesk();return;
        }
        if(e!=null){filling=true;sources.SelectedIndex=project.Runs.FindIndex(r=>r.Hash==e.Hash);filling=false;}
        var rule=e==null || e.CriteriaRevision==project.Rule.Revision?project.Rule:project.History[e.CriteriaRevision-1].Rule;
        testTitle.Text=p.Name;outcome=e==null?"":e.Outcome();
        testHint.Text=e!=null?Studio.Join(p.Asset,"Rev "+p.Revision,"Recorded by "+e.Operator,rule.Label(),project.Comparison(e,0)=="Baseline"?"Baseline execution":"Compared with preceding execution"):
            execute.Enabled?Studio.Join(p.Asset,"Rev "+p.Revision,rule.Label(),Quantity(p.Steps.Count(s=>s.Mode=="Manual"),"manual step"),"Ready to run"):"Set "+p.Asset+" as the asset under test in Projects, Overview.";
        for(int i=0;i<p.Steps.Count;i++){
            var s=p.Steps[i];string result=e==null?"Pending":e.Results[i];
            var row=steps.Rows[steps.Rows.Add((i+1).ToString(),s.Instruction,s.Expected,s.Mode,result,e==null?"\u2014":project.Comparison(e,i))];
            string evidence=e==null?(s.Mode=="Manual"?"Operator observation required":"Evaluated against "+rule.Label()):Studio.Tidy(e.Details[i]);
            row.Tag=Studio.Join(s.Instruction,s.Expected)+Environment.NewLine+evidence+(e==null?"":Environment.NewLine+"SHA-256  "+e.Hash);
            if(e==null)row.Cells[4].Style.ForeColor=row.Cells[4].Style.SelectionForeColor=Studio.Muted;
            if(row.Cells[5].Value.ToString()=="Regression")row.Cells[5].Style.ForeColor=row.Cells[5].Style.SelectionForeColor=Studio.Red;
        }
        InspectStep();ArrangeDesk();
    }
    static void Choices(DataGridView g){
        g.EditingControlShowing+=delegate(object sender,DataGridViewEditingControlShowingEventArgs e){
            e.Control.BackColor=Studio.Bar;e.Control.ForeColor=Studio.Ink;
            var drop=e.Control as ComboBox;if(drop!=null)drop.FlatStyle=FlatStyle.Flat;
        };
        g.EditMode=DataGridViewEditMode.EditOnEnter;
    }
    void EditPlan(bool revision){
        if(project.Register.Assets.Count==0){Studio.Tell(this,"A procedure belongs to an asset. Add one in Projects first.","No assets");return;}
        var original=revision?(Procedure)plans.SelectedItem:null;
        using(var d=Sheet(revision?"Revise procedure":"New procedure",900,560)){
            Caption(d,revision?"Revision "+(original.Revision+1)+" of "+original.Name:"New procedure",24,16,840,28,Studio.Heading,Studio.Ink);
            Caption(d,"Name",24,54,300,20,Studio.Small,Studio.Muted);
            Caption(d,"Asset",604,54,270,20,Studio.Small,Studio.Muted);
            var name=Studio.Field(d,new TextBox{MaxLength=60,Text=revision?original.Name:"",ReadOnly=revision},24,78,564);
            var asset=Put(d,new StudioDrop{AccessibleName="Asset"},604,78,272,32);
            foreach(var a in project.Register.Assets)asset.Items.Add(a.Id);
            asset.SelectedItem=revision?original.Asset:project.Register.TestAsset;
            Caption(d,"Start and Speed steps apply the project criteria. Manual steps need an operator observation. Clear an instruction to omit its step.",24,120,852,24,Studio.Small,Studio.Muted);
            var card=Put(d,new StudioPanel{Framed=true,BackColor=Studio.Card},24,152,852,332);
            var g=Table(card,4,322,true);g.SetBounds(1,4,850,322);Choices(g);
            g.Columns.Add("instruction","Instruction");g.Columns.Add("expected","Expected outcome");
            g.Columns.Add(new DataGridViewComboBoxColumn{HeaderText="Method",Items={"Manual","Start","Speed"},FillWeight=40,FlatStyle=FlatStyle.Flat,DisplayStyle=DataGridViewComboBoxDisplayStyle.ComboBox});
            foreach(DataGridViewColumn c in g.Columns)c.SortMode=DataGridViewColumnSortMode.NotSortable;
            g.DefaultValuesNeeded+=delegate(object sender,DataGridViewRowEventArgs args){args.Row.Cells[2].Value="Manual";};
            if(revision)foreach(var s in original.Steps)g.Rows.Add(s.Instruction,s.Expected,s.Mode);
            else g.Rows.Add("","","Manual");
            var cancel=Cmd(d,"Cancel",0,0,0,d.Close);d.CancelButton=cancel;
            var keep=Cmd(d,revision?"Save revision":"Save procedure",0,0,0,delegate{
                g.EndEdit();
                var plan=new Procedure{Name=name.Text.Trim(),Asset=asset.Text,Revision=revision?original.Revision+1:1};
                foreach(DataGridViewRow row in g.Rows){
                    string instruction=Convert.ToString(row.Cells[0].Value).Trim();
                    if(row.IsNewRow || instruction=="")continue;
                    plan.Steps.Add(new ProcedureStep{Instruction=instruction,Expected=Convert.ToString(row.Cells[1].Value).Trim(),Mode=Convert.ToString(row.Cells[2].Value)});
                }
                project.AddProcedure(plan);
                try{project.Serialize();}catch{project.Procedures.Remove(plan);throw;}
                dirty=true;State();RefreshDesk();plans.SelectedIndex=plans.Items.Count-1;d.Close();
            },true);
            d.Footer(cancel,keep);
            d.ShowDialog(this);
        }
    }
    void SignOff(){
        if(journal.SelectedIndex>0){journal.SelectedIndex=0;return;}
        var plan=(Procedure)plans.SelectedItem;
        int selected=sources.SelectedIndex;
        var run=project.Runs[selected];
        using(var d=Sheet("Review execution and sign off",920,560)){
            Caption(d,plan.Name,24,16,860,28,Studio.Heading,Studio.Ink);
            Caption(d,Studio.Join(plan.Asset,"Rev "+plan.Revision,sources.Text,project.Rule.Label(),"Enter a result and observation for each manual step"),24,44,872,22,Studio.Small,Studio.Muted);
            var g=Table(d,82,330,true);g.SetBounds(24,82,872,330);Choices(g);
            g.AllowUserToAddRows=g.AllowUserToDeleteRows=false;
            g.Columns.Add("action","Instruction");g.Columns.Add("expected","Expected");
            g.Columns.Add("result","Result");g.Columns.Add("note","Evidence or observation");
            g.Columns[2].FillWeight=68;g.Columns[3].FillWeight=140;
            foreach(DataGridViewColumn col in g.Columns)col.SortMode=DataGridViewColumnSortMode.NotSortable;
            g.AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.AllCells;
            g.DefaultCellStyle.WrapMode=DataGridViewTriState.True;
            g.DefaultCellStyle.Padding=new Padding(8,11,6,11);
            foreach(var step in plan.Steps){
                var row=g.Rows[g.Rows.Add(step.Instruction,step.Expected)];
                row.Cells[0].ReadOnly=row.Cells[1].ReadOnly=true;
                if(step.Mode=="Manual"){
                    row.Cells[2]=new DataGridViewComboBoxCell{Items={"PASS","FAIL","INCONCLUSIVE"},FlatStyle=FlatStyle.Flat};
                    row.Cells[2].Style.BackColor=row.Cells[3].Style.BackColor=Studio.Bar;
                }else{
                    var c=step.Mode=="Speed"?run.Tracking:run.Sequence;
                    row.Cells[2].Value=c.Verdict;row.Cells[3].Value="Row "+run.Samples[c.Index].Row+" \u00b7 "+c.Reason;
                    row.ReadOnly=true;
                }
            }
            Caption(d,"Operator name. By recording this, I confirm these results and observations.",24,424,860,22,Studio.Small,Studio.Muted);
            var person=Studio.Field(d,new TextBox{MaxLength=80,AccessibleName="Operator name"},24,450,420);
            var cancel=Cmd(d,"Cancel",0,0,0,d.Close);d.CancelButton=cancel;
            var sign=Cmd(d,"Record sign-off",0,0,0,delegate{
                g.EndEdit();
                var answers=new List<Observation>();
                foreach(DataGridViewRow r in g.Rows)answers.Add(r.ReadOnly?new Observation():new Observation{Result=Convert.ToString(r.Cells[2].Value),Note=Convert.ToString(r.Cells[3].Value).Trim()});
                project.Record(plans.SelectedIndex,selected,person.Text.Trim(),answers);
                dirty=true;State();HistoryList();journal.SelectedIndex=1;d.Close();
            },true);
            d.Footer(cancel,sign);
            d.ShowDialog(this);
        }
    }
}
