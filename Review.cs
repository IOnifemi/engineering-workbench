using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Web.Script.Serialization;

public sealed class ReviewProject {
    public class Item {public string Name,Hash,Content;}
    public string Title,Note="",Revision="DRIVE-01/1.0";
    public List<Item> Items=new List<Item>();
    [ScriptIgnore] public List<Run> Runs=new List<Run>();
    static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=24000000};}
    public void Add(string name,byte[] raw){
        if(raw.Length>1048576 || Runs.Count>=12)throw new InvalidDataException("Limit: 12 recordings, 1 MiB each.");
        var r=Run.FromBytes(raw);
        if(Runs.Any(a=>a.Hash==r.Hash))throw new InvalidDataException("This exact recording is already in the project.");
        Runs.Add(r);
        Items.Add(new Item{Name=name,Hash=r.Hash,Content=Convert.ToBase64String(raw)});
    }
    public string Serialize(){return Json().Serialize(this);}
    public static ReviewProject Restore(string json){
        var p=Json().Deserialize<ReviewProject>(json);
        if(p==null || p.Revision!="DRIVE-01/1.0" || p.Items==null || p.Items.Count<1 || p.Items.Count>12 ||
            String.IsNullOrWhiteSpace(p.Title) || p.Title.Length>100 || p.Note==null || p.Note.Length>2000)
            throw new InvalidDataException("Invalid project or unsupported rule revision.");
        var clean=new ReviewProject{Title=p.Title,Note=p.Note};
        foreach(var item in p.Items){
            if(item==null || String.IsNullOrWhiteSpace(item.Name) || item.Name.Length>260)throw new InvalidDataException("Invalid recording name.");
            clean.Add(item.Name,Convert.FromBase64String(item.Content));
            if(clean.Runs.Last().Hash!=item.Hash)throw new InvalidDataException("Recording hash mismatch.");
        }
        return clean;
    }
    public string Report(){return Appendix.Render(Title,Items.Select(x=>x.Name).ToArray(),Runs.ToArray(),Note);}
    public static ReviewProject Example(){
        var p=new ReviewProject{Title="P-204   /   Pump drive FAT   (synthetic)"};
        foreach(string f in new[]{"Late.csv","Nominal.csv","Gap.csv"})
            p.Add(f,File.ReadAllBytes(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"examples",f)));
        return p;
    }
}

public class ReviewWindow:Form {
    static Color Navy=Color.FromArgb(22,37,57),Teal=Color.FromArgb(0,112,102),Slate=Color.FromArgb(76,96,119),
        Paper=Color.FromArgb(240,244,248),Blue=Color.FromArgb(66,85,183);
    ReviewProject project;
    bool dirty,loading;
    int index;
    bool speed=true;
    ListBox attempts;
    Label title,info,details,context;
    Button sequence,tracking,export,save,append;
    TextBox notes;
    Panel left,main;
    ReviewPlot chart;
    T Put<T>(Control parent,T c,int x,int y,int w,int h) where T:Control{
        c.SetBounds(x,y,w,h);parent.Controls.Add(c);return c;
    }
    Label Caption(Control p,string text,int x,int y,int w,int h,float size,Color color,bool bold=false){
        return Put(p,new Label{Text=text,ForeColor=color,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),
            TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,UseMnemonic=false},x,y,w,h);
    }
    Button Cmd(Control p,string label,int x,int y,int w,Action action,bool primary=false){
        var b=Put(p,new Button{Text=label,BackColor=primary?Teal:Color.White,ForeColor=primary?Color.White:Navy,
            FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,Font=new Font("Segoe UI",10,FontStyle.Bold)},x,y,w,38);
        b.FlatAppearance.BorderSize=0;
        b.Click+=delegate{try{action();}catch(Exception ex){MessageBox.Show(this,ex.Message,"Evidence review",MessageBoxButtons.OK,MessageBoxIcon.Warning);}};
        return b;
    }
    public ReviewWindow(){
        Text="Evidence review  |  Engineering Workbench";Font=new Font("Segoe UI",10);BackColor=Paper;ForeColor=Navy;
        StartPosition=FormStartPosition.CenterScreen;ClientSize=new Size(1200,758);MinimumSize=new Size(1070,720);
        left=Put(this,new Panel{BackColor=Navy},0,0,264,758);
        left.Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Bottom;
        Caption(left,"Engineering Workbench",18,13,240,38,13,Color.White,true);
        Caption(left,"ACCEPTANCE REVIEW",19,53,230,24,9,Color.LightSteelBlue,true);
        Cmd(left,"New from CSV",16,94,134,()=>Import(true));
        Cmd(left,"Open",158,94,90,OpenProject);
        Caption(left,"RUN HISTORY",18,160,220,24,9,Color.LightSteelBlue,true);
        attempts=Put(left,new ListBox{BackColor=Navy,ForeColor=Color.White,BorderStyle=BorderStyle.None,
            DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=62,IntegralHeight=false},10,197,244,285);
        attempts.DrawItem+=PaintItem;
        attempts.SelectedIndexChanged+=delegate{if(attempts.SelectedIndex>=0){index=attempts.SelectedIndex;RefreshReview();}};
        append=Cmd(left,"+   Add retest",16,496,232,()=>Import(false),true);
        Cmd(left,"Engineering tools",16,553,232,delegate{using(var w=new Workbench()){w.LoadDriveExample();w.ShowDialog(this);}});
        Cmd(left,"Load example",16,605,232,delegate{if(Discard())LoadProject(ReviewProject.Example(),1);});
        main=Put(this,new Panel(),264,0,936,758);
        main.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
        title=Caption(main,"Evidence review",24,15,530,40,16,Navy,true);
        info=Caption(main,"Start a project from a drive CSV.",25,57,800,26,10,Slate);
        save=Cmd(main,"Save project",580,19,134,()=>Write(false));
        export=Cmd(main,"Export appendix",726,19,184,()=>Write(true),true);
        sequence=Cmd(main,"Start permissive",24,99,430,delegate{speed=false;RefreshReview();});
        tracking=Cmd(main,"Speed tracking",466,99,444,delegate{speed=true;RefreshReview();});
        foreach(var b in new[]{sequence,tracking}){b.Height=60;b.TextAlign=ContentAlignment.MiddleLeft;b.Padding=new Padding(10,0,0,0);}
        context=Caption(main,"",24,167,890,44,10,Navy,true);
        chart=Put(main,new ReviewPlot(),24,216,886,300);
        details=Caption(main,"",24,523,880,54,10,Slate);

        var label=Caption(main,"Reviewer notes   /   Applies to the whole project",24,588,790,28,10,Navy,true);
        notes=Put(main,new TextBox{Multiline=true,MaxLength=2000,ScrollBars=ScrollBars.Vertical,BorderStyle=BorderStyle.FixedSingle},24,624,886,105);
        notes.TextChanged+=delegate{if(!loading && project!=null){project.Note=notes.Text;dirty=true;}};
        main.Resize+=delegate{Arrange(label);};Arrange(label);
        FormClosing+=delegate(object s,FormClosingEventArgs e){e.Cancel=!Discard();};
        append.Enabled=export.Enabled=save.Enabled=sequence.Enabled=tracking.Enabled=notes.Enabled=false;
        try{LoadProject(ReviewProject.Example(),1);}catch(Exception e){info.Text=e.Message;}
    }
    void Arrange(Label label){
        int w=main.Width,h=main.Height;
        title.Width=w-400;save.Left=w-356;export.Left=w-210;info.Width=w-48;
        sequence.Width=tracking.Width=(w-60)/2;tracking.Left=36+sequence.Width;
        chart.Width=details.Width=context.Width=notes.Width=w-48;
        chart.Height=h-447;details.Top=h-226;label.Top=h-166;notes.Top=h-133;
    }
    bool Discard(){return !dirty || MessageBox.Show(this,"Discard unsaved changes?","Evidence review",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes;}
    public void LoadProject(ReviewProject p,int selected){
        project=p;loading=true;notes.Text=p.Note;loading=false;dirty=false;
        title.Text=p.Title;append.Enabled=export.Enabled=save.Enabled=sequence.Enabled=tracking.Enabled=notes.Enabled=true;
        attempts.Items.Clear();foreach(var entry in p.Items)attempts.Items.Add(entry.Name);
        attempts.SelectedIndex=selected;
    }
    void Import(bool first){
        if(first && !Discard())return;
        using(var d=new OpenFileDialog{Filter="Drive CSV|*.csv"}){
            if(d.ShowDialog(this)!=DialogResult.OK)return;
            if(new FileInfo(d.FileName).Length>1048576)throw new IOException("Maximum CSV size is 1 MiB.");
            string name=Path.GetFileNameWithoutExtension(d.FileName);
            var p=first?new ReviewProject{Title=name.Substring(0,Math.Min(100,name.Length))}:project;
            p.Add(Path.GetFileName(d.FileName),File.ReadAllBytes(d.FileName));
            LoadProject(p,p.Items.Count-1);dirty=true;
        }
    }
    void OpenProject(){
        if(!Discard())return;
        using(var d=new OpenFileDialog{Filter="Workbench project|*.ewp"}){
            if(d.ShowDialog(this)!=DialogResult.OK)return;
            if(new FileInfo(d.FileName).Length>24000000)throw new IOException("Project exceeds size limit.");
            var p=ReviewProject.Restore(File.ReadAllText(d.FileName));LoadProject(p,p.Items.Count-1);
        }
    }
    void Write(bool report){
        using(var d=new SaveFileDialog{Filter=report?"Review appendix|*.html":"Workbench project|*.ewp",FileName=report?"Appendix.html":"Review.ewp"}){
            if(d.ShowDialog(this)!=DialogResult.OK)return;
            string path=d.FileName;
            if(!path.EndsWith(report?".html":".ewp",StringComparison.OrdinalIgnoreCase))throw new IOException("Use the selected file type.");
            var content=report?project.Report():project.Serialize();
            string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                File.WriteAllText(tmp,content);
                if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
                if(!report)dirty=false;
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
    }
    static Color Tone(string result){return result=="PASS"?Teal:result=="FAIL"?Color.Firebrick:Color.DarkGoldenrod;}
    void PaintItem(object sender,DrawItemEventArgs e){
        if(e.Index<0 || project==null)return;
        var box=e.Bounds;
        using(var fill=new SolidBrush(e.Index==attempts.SelectedIndex?Color.FromArgb(44,68,95):Navy))
            e.Graphics.FillRectangle(fill,box);
        var run=project.Runs[e.Index];
        string line=(e.Index==0?"Original":"Attempt "+(e.Index+1))+"   /   "+project.Items[e.Index].Name;
        TextRenderer.DrawText(e.Graphics,line,Font,new Rectangle(box.X+9,box.Y+5,box.Width-14,25),Color.White,TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        string v=new[]{run.Sequence.Verdict,run.Tracking.Verdict}.OrderBy(x=>x=="FAIL"?0:x=="PASS"?2:1).First();
        TextRenderer.DrawText(e.Graphics,v,Font,new Point(box.X+9,box.Y+32),v=="PASS"?Color.Aquamarine:v=="FAIL"?Color.LightSalmon:Color.Khaki);
    }
    static string AtDeadline(Run r){
        double t=r.Samples.First(a=>a.Start).Time+500;
        var s=r.Samples.FirstOrDefault(a=>Math.Abs(a.Time-t)<.00001);
        return s==null?"no sample":s.Measured.ToString("G6")+" rpm";
    }
    void RefreshReview(){
        if(project==null)return;
        Run r=project.Runs[index],original=project.Runs[0];
        info.Text="DRIVE-01    /    Rev 1.0      •      "+project.Items[index].Name+"      •      Pending human review";
        sequence.Text="01    Start permissive     /     "+r.Sequence.Verdict;
        tracking.Text="02    Speed tracking     /     "+r.Tracking.Verdict;
        sequence.ForeColor=Tone(r.Sequence.Verdict);tracking.ForeColor=Tone(r.Tracking.Verdict);
        sequence.FlatAppearance.BorderColor=tracking.FlatAppearance.BorderColor=Blue;
        sequence.FlatAppearance.BorderSize=speed?0:2;tracking.FlatAppearance.BorderSize=speed?2:0;
        var c=speed?r.Tracking:r.Sequence;var sample=r.Samples[c.Index];
        context.Text=(speed?"Speed within 5% by 500 ms, held for 300 ms":"Ready high before and at the start edge")+"     /     "+(index==0?"Original":("Original "+(speed?original.Tracking:original.Sequence).Verdict+"   →   Attempt "+(index+1)+" "+c.Verdict));
        if(speed){
            double target=r.Samples.First(a=>a.Start).Target;
            context.Text+="\r\nAt deadline:  "+AtDeadline(r)+"   /   Target "+target.ToString("G6")+" rpm";
            if(index!=0)context.Text+=target==original.Samples.First(a=>a.Start).Target
                ?"   /   Original "+AtDeadline(original):"   /   Different target: compare with caution";
        }
        details.Text=String.Format("Source row {0}   /   {1:g} ms   /   {2:g} rpm   /   Ready {3}   /   Start {4}     •     SHA-256  {5}…\r\n{6}",sample.Row,sample.Time,sample.Measured,sample.Ready?1:0,sample.Start?1:0,r.Hash.Substring(0,14),c.Reason);
        chart.ShowRun(r,original,speed,c.Index);
    }
}

sealed class ReviewPlot:Control {
    Run current,baseline;
    int at;
    bool speed;
    public ReviewPlot(){DoubleBuffered=true;BackColor=Color.White;}
    public void ShowRun(Run r,Run first,bool tracking,int index){
        current=r;baseline=first;speed=tracking;at=index;Invalidate();
    }
    protected override void OnResize(EventArgs e){base.OnResize(e);Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        if(current==null)return;
        var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        double start=current.Samples.First(s=>s.Start).Time;
        double target=current.Samples.First(s=>s.Start).Target;
        double reference=baseline.Samples.First(s=>s.Start).Time;
        double min=-100,max=1000;
        double low=0,high=1.2;
        if(speed){
            high=target*1.16;
            foreach(var run in new[]{current,baseline}){
                double edge=run==current?start:reference;
                foreach(var s in run.Samples.Where(a=>a.Time-edge>=min && a.Time-edge<=max)){
                    high=Math.Max(high,s.Measured*1.1);low=Math.Min(low,s.Measured*1.1);
                }
            }
        }
        Func<double,float> x=t=>78+(float)((t-min)/(max-min))*(Width-119);
        Func<double,float> y=v=>52+(float)((high-v)/(high-low))*(Height-98);
        using(var active=new Pen(Color.FromArgb(0,119,110),3))
        using(var other=new Pen(Color.FromArgb(192,93,38),2))
        using(var guide=new Pen(Color.FromArgb(66,85,183),1))
        using(var grid=new Pen(Color.FromArgb(223,230,238)))
        using(var band=new SolidBrush(Color.FromArgb(220,244,239))){
            other.DashStyle=guide.DashStyle=System.Drawing.Drawing2D.DashStyle.Dash;
            g.DrawLine(active,20,23,48,23);g.DrawString(speed?"Selected rpm":"Ready",Font,Brushes.DarkSlateGray,54,12);
            if(!speed || current!=baseline){
                g.DrawLine(other,191,23,222,23);g.DrawString(speed?"Original rpm":"Start",Font,Brushes.DarkSlateGray,230,12);
            }
            g.DrawString("Time from start (ms)",Font,Brushes.SlateGray,Width-185,12);
            if(speed)g.FillRectangle(band,x(0),y(target*1.05),x(max)-x(0),y(target*.95)-y(target*1.05));
            for(int i=0;i<=4;i++){
                double v=low+i*(high-low)/4;
                if(!speed){if(i>1)break;v=i;}
                g.DrawLine(grid,x(min),y(v),x(max),y(v));g.DrawString(v.ToString("G4"),Font,Brushes.SlateGray,9,y(v)-10);
            }
            for(int i=0;i<=1000;i+=200){
                g.DrawLine(grid,x(i),52,x(i),Height-46);g.DrawString(i.ToString(),Font,Brushes.SlateGray,x(i)-12,Height-36);
            }
            if(speed){g.DrawLine(guide,x(500),48,x(500),Height-46);g.DrawString("500",Font,Brushes.DarkSlateBlue,x(500)-12,Height-36);}
            Action<Run,double,Pen,Func<Sample,double>> trace=(run,edge,pen,value)=>{
                for(int i=1;i<run.Samples.Count;i++){
                    var a=run.Samples[i-1];var b=run.Samples[i];
                    double t=a.Time-edge,u=b.Time-edge;
                    if(t>=max)break;
                    if(u<=min)continue;
                    if(u-t>100.000001){
                        if(run==current && pen==active){
                            float l=x(Math.Max(min,t)),r=x(Math.Min(max,u));
                            using(var gap=new SolidBrush(Color.FromArgb(175,255,220,215)))g.FillRectangle(gap,l,52,r-l,Height-98);
                            g.DrawString("Gap",Font,Brushes.Maroon,l+3,54);
                        }
                        continue;
                    }
                    float ya=y(value(a)),yb=y(value(b));
                    g.DrawLine(pen,x(t),ya,x(u),speed?yb:ya);
                    if(!speed)g.DrawLine(pen,x(u),ya,x(u),yb);
                }
            };
            if(speed && baseline!=current)trace(baseline,reference,other,s=>s.Measured);
            if(!speed)trace(current,start,other,s=>s.Start?1:0);
            trace(current,start,active,s=>speed?s.Measured:(s.Ready?1:0));
            var point=current.Samples[at];
            float px=x(point.Time-start),py=y(speed?point.Measured:(point.Ready?1:0));
            if(point.Time-start<=max){g.FillEllipse(Brushes.White,px-6,py-6,12,12);g.DrawEllipse(active,px-5,py-5,10,10);}
        }
    }
}
