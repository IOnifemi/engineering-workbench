using System;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;

public partial class ReviewWindow {
    Panel desk;
    ComboBox plans,sources,journal;
    Label testTitle,testHint,inspection,testContext;
    DataGridView steps;
    Button execute,revise;
    bool filling;
    ReviewProject bound;
    const AnchorStyles Stretch=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top;
    const AnchorStyles RightTop=AnchorStyles.Right|AnchorStyles.Top;
    ComboBox Pick(Control parent,int x,int y,int width){
        return Put(parent,new ComboBox{FlatStyle=FlatStyle.Flat,BackColor=Studio.Surface,ForeColor=Navy,DropDownStyle=ComboBoxStyle.DropDownList,Font=new Font("Segoe UI",10),DropDownWidth=Math.Max(430,width)},x,y,width,30);
    }
    DataGridView Table(Control parent,int y,int height,bool edit){
        var g=Put(parent,new DataGridView{BackgroundColor=Color.White,BorderStyle=BorderStyle.None,GridColor=Studio.Line,
            CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal,ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None,
            ColumnHeadersHeight=39,EnableHeadersVisualStyles=false,RowHeadersVisible=false,MultiSelect=false,
            AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,AllowUserToResizeRows=false,AllowUserToAddRows=edit,
            AllowUserToDeleteRows=edit,ReadOnly=!edit,SelectionMode=edit?DataGridViewSelectionMode.CellSelect:DataGridViewSelectionMode.FullRowSelect},0,y,parent.Width,height);
        g.Anchor=Stretch|AnchorStyles.Bottom;
        g.RowTemplate.Height=46;
        g.ColumnHeadersDefaultCellStyle=new DataGridViewCellStyle{BackColor=Color.FromArgb(231,238,244),ForeColor=Slate,Font=new Font("Segoe UI Semibold",9),Padding=new Padding(8,0,0,0)};
        g.DefaultCellStyle=new DataGridViewCellStyle{ForeColor=Navy,SelectionBackColor=Color.FromArgb(225,245,241),SelectionForeColor=Navy,Padding=new Padding(8,0,0,0),Font=Font};
        if(!edit)g.CellPainting+=delegate(object sender,DataGridViewCellPaintingEventArgs e){
            if(e.RowIndex<0 || (g==steps?e.ColumnIndex!=4:e.ColumnIndex<2))return;
            string value=Convert.ToString(e.Value);
            if(value!="PASS" && value!="FAIL" && value!="INCONCLUSIVE")return;
            e.PaintBackground(e.ClipBounds,true);
            bool ok=value=="PASS",fail=value=="FAIL";
            var ink=ok?Teal:fail?Color.Firebrick:Color.FromArgb(129,78,5);
            var tint=ok?Color.FromArgb(211,244,233):fail?Color.FromArgb(255,230,229):Color.FromArgb(255,240,205);
            using(var f=new Font("Segoe UI Semibold",9))
            using(var brush=new SolidBrush(tint)){
                int width=TextRenderer.MeasureText(value,f).Width+16;
                var rect=new Rectangle(e.CellBounds.X+9,e.CellBounds.Y+(e.CellBounds.Height-24)/2,width,24);
                e.Graphics.FillRectangle(brush,rect);
                TextRenderer.DrawText(e.Graphics,value,f,rect,ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            }
            e.Handled=true;
        };
        return g;
    }
    void CreateDesk(){
        desk=Put(this,new Panel{BackColor=Studio.Surface,Visible=false},0,52,ClientSize.Width,ClientSize.Height-52);
        desk.Anchor=Stretch|AnchorStyles.Bottom;
        int w=desk.Width;
        Caption(desk,"Test execution",26,13,295,45,18,Navy,true);
        testContext=Caption(desk,"",28,59,w-510,24,10,Slate);testContext.Anchor=Stretch;
        var add=Cmd(desk,"New procedure",w-476,24,153,()=>EditPlan(false));
        revise=Cmd(desk,"Revise",w-312,24,100,()=>EditPlan(true));
        execute=Cmd(desk,"Run & sign off",w-201,24,175,SignOff,true);
        execute.UseMnemonic=false;
        foreach(var b in new[]{add,revise,execute}){b.Anchor=RightTop;Studio.Style(b,b==execute);}
        var bar=Put(desk,new Panel{BackColor=Color.White},26,103,w-52,94);bar.Anchor=Stretch;
        Caption(bar,"PROCEDURE",20,10,240,26,9,Slate,true);
        Caption(bar,"RECORDING",324,10,210,26,9,Slate,true);
        Caption(bar,"EXECUTION HISTORY",574,10,320,26,9,Slate,true);
        plans=Pick(bar,20,42,280);sources=Pick(bar,324,42,226);journal=Pick(bar,574,42,bar.Width-595);journal.Anchor=Stretch;
        var card=Put(desk,new Panel{BackColor=Color.White},26,216,w-52,desk.Height-242);card.Anchor=Stretch|AnchorStyles.Bottom;
        testTitle=Caption(card,"",19,12,card.Width-40,32,13,Navy,true);testTitle.Anchor=Stretch;
        testHint=Caption(card,"",20,45,card.Width-40,26,10,Slate);testHint.Anchor=Stretch;
        steps=Table(card,84,card.Height-186,false);
        string[] names={"STEP","INSTRUCTION","EXPECTED","METHOD","RESULT","COMPARISON"};
        int[] weights={7,27,24,11,15,16};
        for(int i=0;i<names.Length;i++)steps.Columns.Add(new DataGridViewTextBoxColumn{HeaderText=names[i],FillWeight=weights[i],SortMode=DataGridViewColumnSortMode.NotSortable});
        var foot=Put(card,new Panel{BackColor=Color.FromArgb(247,250,252)},0,card.Height-102,card.Width,102);
        foot.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Bottom;
        Caption(foot,"STEP EVIDENCE",20,8,200,24,9,Teal,true);
        inspection=Caption(foot,"",20,35,foot.Width-40,57,10,Navy);inspection.Anchor=Stretch;
        steps.SelectionChanged+=delegate{InspectStep();};
        steps.CellDoubleClick+=delegate(object sender,DataGridViewCellEventArgs e){
            if(e.RowIndex>=0)MessageBox.Show(this,(string)steps.Rows[e.RowIndex].Tag,"Step evidence");};
        journal.SelectedIndexChanged+=delegate{if(!filling)ShowSteps();};
        plans.SelectedIndexChanged+=delegate{if(!filling)HistoryList();};
        sources.SelectedIndexChanged+=delegate{if(!filling){journal.SelectedIndex=0;ShowSteps();}};
    }
    void InspectStep(){inspection.Text=steps.CurrentRow==null?"":Convert.ToString(steps.CurrentRow.Tag);}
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
    }
    List<Execution> logbook;
    void HistoryList(){
        filling=true;
        journal.Items.Clear();journal.Items.Add("New execution");
        logbook=project.Executions.Where(e=>e.Plan==plans.SelectedIndex).Reverse().ToList();
        foreach(var e in logbook)journal.Items.Add(e.Time.Substring(0,16).Replace("T"," ")+" UTC    /    "+e.Outcome()+"    /    "+e.Operator);
        journal.SelectedIndex=0;filling=false;ShowSteps();
    }
    void ShowSteps(){
        var p=plans.SelectedItem as Procedure;
        var e=journal.SelectedIndex>0?logbook[journal.SelectedIndex-1]:null;
        steps.Rows.Clear();inspection.Text="";
        testContext.Text=project.Title+(dirty?"   ·   Unsaved changes":"");
        sources.Enabled=e==null;
        revise.Enabled=p!=null && !project.Procedures.Any(q=>String.Equals(q.Name,p.Name,StringComparison.OrdinalIgnoreCase) && q.Revision>p.Revision);
        execute.Text=e==null?"Run & sign off":"New execution";
        execute.Enabled=e!=null || (p!=null && String.Equals(p.Asset,project.Register.TestAsset,StringComparison.OrdinalIgnoreCase));
        if(p==null){
            testTitle.Text="Create your first procedure";
            testHint.Text="Add equipment in Projects, set the asset under test, then choose New procedure.";return;
        }
        if(e!=null){filling=true;sources.SelectedIndex=project.Runs.FindIndex(r=>r.Hash==e.Hash);filling=false;}
        var rule=e==null || e.CriteriaRevision==project.Rule.Revision?project.Rule:project.History[e.CriteriaRevision-1].Rule;
        testTitle.Text=p.Asset+"    /    "+p+"     ·     "+(e==null?(execute.Enabled?"Ready for review":"Asset required"):e.Outcome());
        testHint.Text=e!=null?"Recorded by "+e.Operator+"    /    "+rule.Label()+(project.Comparison(e,0)=="Baseline"?"    /    Baseline execution":"    /    Compared with preceding execution"):
            execute.Enabled?rule.Label()+"    /    "+p.Steps.Count(s=>s.Mode=="Manual")+" manual    ·    Automated results use the selected recording.": "Set "+p.Asset+" as the asset under test in Projects > Overview.";
        for(int i=0;i<p.Steps.Count;i++){
            var s=p.Steps[i];string result=e==null?"Pending":e.Results[i];
            int n=steps.Rows.Add((i+1).ToString("00"),s.Instruction,s.Expected,s.Mode,result,e==null?"—":project.Comparison(e,i));
            var row=steps.Rows[n];
            string evidence=e==null?(s.Mode=="Manual"?"Operator observation required":"Evaluated against "+rule.Label()):e.Details[i];
            row.Tag=s.Instruction+"   /   "+s.Expected+Environment.NewLine+evidence+(e==null?"":Environment.NewLine+"SHA-256   "+e.Hash);
            row.Cells[4].Style.ForeColor=e==null?Slate:Tone(result);
            row.Cells[4].Style.SelectionForeColor=row.Cells[4].Style.ForeColor;
            if(row.Cells[5].Value.ToString()=="Regression")row.Cells[5].Style.ForeColor=Color.Firebrick;
        }
        InspectStep();
    }
    Form TestDialog(string name){
        return new Form{Text=name,ClientSize=new Size(920,550),StartPosition=FormStartPosition.CenterParent,Font=Font,BackColor=Studio.Surface,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false};
    }
    void EditPlan(bool revision){
        if(project.Register.Assets.Count==0){MessageBox.Show(this,"Add an asset in Projects first.");return;}
        var original=revision?(Procedure)plans.SelectedItem:null;
        using(var d=TestDialog(revision?"Revise procedure":"New procedure")){
            Caption(d,"Procedure name",20,10,400,25,10,Navy,true);
            Caption(d,"Asset",600,10,270,25,10,Navy,true);
            var name=Put(d,new TextBox{MaxLength=60,Text=revision?original.Name:"",ReadOnly=revision},20,39,550,30);
            var asset=Pick(d,600,39,295);
            foreach(var a in project.Register.Assets)asset.Items.Add(a.Id);
            asset.SelectedItem=revision?original.Asset:project.Register.TestAsset;
            Caption(d,"Start and Speed apply the project criteria. Expected text guides the operator. Clear an instruction to omit a step.",20,80,880,28,10,Slate);
            var g=Table(d,120,345,true);
            g.Columns.Add("instruction","INSTRUCTION");g.Columns.Add("expected","EXPECTED OUTCOME");
            g.Columns.Add(new DataGridViewComboBoxColumn{HeaderText="METHOD",Items={"Manual","Start","Speed"},FillWeight=40});
            foreach(DataGridViewColumn c in g.Columns)c.SortMode=DataGridViewColumnSortMode.NotSortable;
            g.DefaultValuesNeeded+=delegate(object sender,DataGridViewRowEventArgs args){args.Row.Cells[2].Value="Manual";};
            if(revision)foreach(var s in original.Steps)g.Rows.Add(s.Instruction,s.Expected,s.Mode);
            else g.Rows.Add("","","Manual");
            d.CancelButton=Cmd(d,"Cancel",612,488,110,d.Close);
            Cmd(d,"Save revision",736,488,160,delegate{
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
            d.ShowDialog(this);
        }
    }
    void SignOff(){
        if(journal.SelectedIndex>0){journal.SelectedIndex=0;return;}
        var plan=(Procedure)plans.SelectedItem;
        int selected=sources.SelectedIndex;
        var run=project.Runs[selected];
        using(var d=TestDialog("Review execution and sign off")){
            Caption(d,plan+"    /    "+plan.Asset,20,11,880,37,14,Navy,true);
            Caption(d,sources.Text+"    /    "+project.Rule.Label()+"    /    Enter a result and observation for each manual step.",20,54,880,30,10,Slate);
            var g=Table(d,99,321,true);
            g.AllowUserToAddRows=g.AllowUserToDeleteRows=false;
            g.Columns.Add("action","INSTRUCTION");g.Columns.Add("expected","EXPECTED");
            g.Columns.Add("result","RESULT");g.Columns.Add("note","EVIDENCE / OBSERVATION");
            g.Columns[2].FillWeight=71;g.Columns[3].FillWeight=135;
            foreach(DataGridViewColumn col in g.Columns)col.SortMode=DataGridViewColumnSortMode.NotSortable;
            g.AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.AllCells;
            g.DefaultCellStyle.WrapMode=DataGridViewTriState.True;
            g.DefaultCellStyle.Padding=new Padding(7,10,5,10);
            foreach(var step in plan.Steps){
                var row=g.Rows[g.Rows.Add(step.Instruction,step.Expected)];
                row.Cells[0].ReadOnly=row.Cells[1].ReadOnly=true;
                if(step.Mode=="Manual"){
                    row.Cells[2]=new DataGridViewComboBoxCell{Items={"PASS","FAIL","INCONCLUSIVE"}};
                    row.Cells[3].Style.BackColor=Color.LightYellow;
                }else{
                    var c=step.Mode=="Speed"?run.Tracking:run.Sequence;
                    row.Cells[2].Value=c.Verdict;row.Cells[3].Value="Row "+run.Samples[c.Index].Row+" / "+c.Reason;
                    row.ReadOnly=true;
                }
            }
            Caption(d,"Operator name    /    I confirm these results and observations",20,439,650,30,10,Navy,true);
            var person=Put(d,new TextBox{MaxLength=80},20,482,490,30);
            d.CancelButton=Cmd(d,"Cancel",616,476,110,d.Close);
            Cmd(d,"Record sign-off",738,476,160,delegate{
                g.EndEdit();
                var answers=new List<Observation>();
                foreach(DataGridViewRow r in g.Rows)answers.Add(r.ReadOnly?new Observation():new Observation{Result=Convert.ToString(r.Cells[2].Value),Note=Convert.ToString(r.Cells[3].Value).Trim()});
                project.Record(plans.SelectedIndex,selected,person.Text.Trim(),answers);
                dirty=true;State();HistoryList();journal.SelectedIndex=1;d.Close();
            },true);
            d.ShowDialog(this);
        }
    }
}
