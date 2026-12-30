using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Web.Script.Serialization;

public sealed class MotorStudy {
    public const string Version = "MOTOR-02 / 1.0";
    public Capture Training, Validation;
    public MotorFit Fit;
    public double Counts;
    public int Direction;
    public string TrainingName, ValidationName;
    public Capture Display { get { return Validation ?? Training; } }

    public static MotorStudy Analyze(string training, string validation, double counts, int direction) {
        var study = new MotorStudy {
            TrainingName = Path.GetFileName(training), ValidationName = Path.GetFileName(validation),
            Counts = counts, Direction = direction, Training = Read(training, counts, direction)
        };
        if (!String.IsNullOrEmpty(validation)) {
            study.Validation = Read(validation, counts, direction);
            study.Fit = MotorFit.Fit(study.Training, study.Validation);
        }
        return study;
    }

    static Capture Read(string path, double counts, int direction) {
        if (new FileInfo(path).Length > 16*1024*1024) throw new InvalidDataException("Maximum recording size is 16 MiB.");
        return Capture.Parse(File.ReadAllBytes(path), counts, direction);
    }

    public string Summary() {
        var f = Fit;
        return new JavaScriptSerializer().Serialize(new {
            revision = Version, counts_per_output_rev = Counts, direction = Direction,
            estimation = TrainingName, estimation_sha256 = Training.Hash,
            validation = ValidationName, validation_sha256 = Validation == null ? null : Validation.Hash,
            interval_ms = Training.Time[1]-Training.Time[0],
            estimation_duty_pct = new [] { Training.Duty.Min(), Training.Duty.Max() },
            validation_duty_pct = Validation == null ? null : new [] { Validation.Duty.Min(), Validation.Duty.Max() },
            response = f == null ? null : new {
                gain_rpm_per_duty_point = f.Gain, time_constant_ms = f.TauMs, delay_ms = f.DelayMs,
                validation_rmse_rpm = f.ValidationRmse, initial_speed_baseline_rmse_rpm = f.BaselineRmse,
                beats_baseline = f.ValidationRmse < f.BaselineRmse
            }
        });
    }

    public void WriteSamples(TextWriter writer) {
        var c = Display;
        writer.WriteLine("interval_end_ms,duty_pct,measured_rpm" + (Fit == null ? "" : ",predicted_rpm,residual_rpm"));
        for (int i=0; i<c.Time.Length; ++i) {
            writer.Write(String.Format(CultureInfo.InvariantCulture,"{0:R},{1:R},{2:R}",c.Time[i],c.Duty[i],c.Rpm[i]));
            if (Fit != null) writer.Write(String.Format(CultureInfo.InvariantCulture,",{0:R},{1:R}",Fit.Predicted[i],c.Rpm[i]-Fit.Predicted[i]));
            writer.WriteLine();
        }
    }
}

public sealed class MotorWindow : Form {
    static readonly Color Navy=Color.FromArgb(23,40,61), Teal=Color.FromArgb(0,119,110),
        Blue=Color.FromArgb(57,93,202), Grey=Color.FromArgb(78,97,118);
    readonly Button train, validate, analyze, summary, samples, example, clear;
    readonly NumericUpDown counts;
    readonly CheckBox reverse, residual;
    readonly Label feedback, metrics, source, legend;
    readonly Graph graph;
    string estimationPath, validationPath;
    MotorStudy study;
    bool busy, exampleActive;

    T Place<T>(T control,int x,int y,int width,int height) where T:Control {
        control.SetBounds(x,y,width,height);
        Controls.Add(control);
        return control;
    }
    Label TextLine(string text,int x,int y,int width,int height,float size,Color color,bool bold=false) {
        return Place(new Label {Text=text,ForeColor=color,TextAlign=ContentAlignment.MiddleLeft,
            Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),UseMnemonic=false,AutoEllipsis=true},x,y,width,height);
    }
    Button ButtonAt(string caption,int x,int y,int width,EventHandler click,bool primary=false) {
        var b=Place(new Button{Text=caption,FlatStyle=FlatStyle.Flat,BackColor=primary?Teal:Color.White,
            ForeColor=primary?Color.White:Navy,Cursor=Cursors.Hand,AutoEllipsis=true,UseMnemonic=false},x,y,width,36);
        Studio.Style(b,primary);
        b.Click+=click;
        return b;
    }
    public MotorWindow() {
        Text="Encoder analysis | Engineering Workbench";
        Font=new Font("Segoe UI",10);
        BackColor=Color.FromArgb(240,244,248);
        StartPosition=FormStartPosition.CenterParent;
        ClientSize=new Size(1070,700);
        MinimumSize=Size;
        TextLine("Encoder analysis",24,10,400,44,18,Navy,true);
        example=ButtonAt("Synthetic example",456,16,176,delegate{LoadExample();});
        samples=ButtonAt("Export samples",646,16,180,delegate{Save(false);});
        summary=ButtonAt("Export summary",840,16,206,delegate{Save(true);});
        TextLine("01    Estimation CSV",24,65,285,26,10,Grey,true);
        TextLine("02    Validation CSV (optional)",330,65,310,26,10,Grey,true);
        TextLine("Counts / output revolution",680,65,260,26,10,Grey,true);
        train=ButtonAt("Choose recording",24,96,290,delegate{Choose(false);});
        validate=ButtonAt("Choose recording",330,96,256,delegate{Choose(true);});
        clear=ButtonAt("Clear",594,96,69,delegate{validationPath=null;ResetStudy();});
        counts=Place(new NumericUpDown{Minimum=0,Maximum=1000000000,DecimalPlaces=3,ThousandsSeparator=true},680,100,174,32);
        reverse=Place(new CheckBox{Text="Reverse polarity"},866,96,180,36);
        counts.ValueChanged+=delegate{ResetStudy();};
        reverse.CheckedChanged+=delegate{ResetStudy();};
        analyze=ButtonAt("Analyze",24,149,150,async delegate{await Analyze();},true);
        feedback=TextLine("",190,142,856,51,10,Grey);
        metrics=TextLine("",24,199,1022,55,12,Navy,true);
        metrics.BackColor=Color.White;
        source=TextLine("",24,260,1010,30,10,Grey);
        residual=Place(new CheckBox{Text="Show residuals",BackColor=BackColor},871,260,170,30);
        residual.BringToFront();
        residual.CheckedChanged+=delegate{graph.ShowError(residual.Checked);};
        graph=Place(new Graph(),24,296,1022,338);
        graph.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
        legend=TextLine("",24,644,1022,44,10,Grey);
        legend.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Bottom;
        BackColor=Studio.Surface;
        example.Anchor=samples.Anchor=summary.Anchor=residual.Anchor=AnchorStyles.Top|AnchorStyles.Right;
        metrics.Anchor=feedback.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top;
        metrics.ForeColor=Studio.Ink;
        source.Width=832;
        residual.BackColor=Studio.Surface;
        legend.Font=new Font("Segoe UI",10);
        ResetStudy();
    }
    void Choose(bool second) {
        using(var d=new OpenFileDialog{Title=second?"Select independent validation data":"Select estimation data",
            Filter="Encoder recordings (*.csv)|*.csv",InitialDirectory=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"examples")}) {
            if(d.ShowDialog(this)!=DialogResult.OK)return;
            if(second){
                validationPath=d.FileName;
            }else{
                if(exampleActive){
                    counts.Value=0;
                    reverse.Checked=false;
                    validationPath=null;
                    exampleActive=false;
                }
                estimationPath=d.FileName;
            }
            ResetStudy();
        }
    }
    public void LoadExample() {
        string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"examples");
        estimationPath=Path.Combine(dir,"Encoder-Estimate.csv");
        validationPath=Path.Combine(dir,"Encoder-Validate.csv");
        exampleActive=true; counts.Value=12000; reverse.Checked=false;
        ResetStudy();
        feedback.Text="Synthetic data selected. Choose Analyze to check the reference motor model.";
    }
    void ResetStudy() {
        study=null;residual.Checked=false;residual.Enabled=false;graph.Set(null);
        train.Text=Path.GetFileName(estimationPath)??"Choose recording";
        validate.Text=Path.GetFileName(validationPath)??"Choose recording";
        samples.Enabled=summary.Enabled=false;
        analyze.Enabled=estimationPath!=null && counts.Value>0 && !busy;
        feedback.ForeColor=Grey;
        feedback.Text="Select an estimation file and enter effective counts per output revolution. Add a second file to identify the model.";
        metrics.Text="    Input columns     time_ms, encoder_count, duty_pct";
        source.Text="Use unwrapped cumulative counts at a fixed sample interval. Include quadrature decoding and gearing in calibration.";
        legend.Text="One file converts counts to rpm. Two files test a model against an independent recording.";
    }
    public async Task Analyze() {
        if(busy || !analyze.Enabled)return;
        ResetStudy();
        busy=true;
        Control[] inputs={train,validate,clear,counts,reverse,example,analyze};
        foreach(var c in inputs)c.Enabled=false;
        double scale=(double)counts.Value;
        int sign=reverse.Checked?-1:1;
        feedback.Text="Processing recordings...";
        try {
            var result=await Task.Run(()=>MotorStudy.Analyze(estimationPath,validationPath,scale,sign));
            if(IsDisposed)return;
            study=result;
            var fit=study.Fit;
            var data=study.Display;
            graph.Set(study);residual.Enabled=fit!=null;
            samples.Enabled=summary.Enabled=true;
            source.Text=String.Format((exampleActive?"Synthetic estimation   /   ":"")+"{0}    /    {1} intervals    /    {2:g6} ms per sample    /    Duty {3:g4} to {4:g4}%",
                fit==null?"Estimation recording":"Validation recording",data.Time.Length,data.Time[1]-data.Time[0],data.Duty.Min(),data.Duty.Max());
            if(fit==null) {
                feedback.Text="Calibration applied. Confirm shaft speed against an independent reference.";
                metrics.Text=String.Format("    Speed range   {0:N2} to {1:N2} rpm",data.Rpm.Min(),data.Rpm.Max());
                legend.Text="Speed is averaged over each count interval. Duty is sampled at its start.";
            } else {
                bool better=fit.ValidationRmse<fit.BaselineRmse;
                feedback.Text=better?"Lower error than holding the initial speed. Check residuals before using this model.":"Warning: prediction does not improve on holding the initial speed. Review calibration and operating range.";
                feedback.ForeColor=better?Teal:Color.Firebrick;
                metrics.Text=String.Format("    Gain   {0:G5} rpm/%      |      Time constant   {1:G5} ms      |      Delay   {2:G5} ms",fit.Gain,fit.TauMs,fit.DelayMs);
                legend.Text=String.Format("Validation RMSE    {0:G5} rpm       |       Initial-speed baseline    {1:G5} rpm       |       First sample seeds prediction and is excluded.",fit.ValidationRmse,fit.BaselineRmse);
            }
        }catch(Exception ex){
            feedback.ForeColor=Color.Firebrick;feedback.Text=ex.Message;
        }finally{
            busy=false;if(!IsDisposed)foreach(var c in inputs)c.Enabled=true;
        }
    }
    void Save(bool asSummary) {
        using(var d=new SaveFileDialog{Filter=asSummary?"JSON (*.json)|*.json":"CSV (*.csv)|*.csv",FileName=asSummary?"motor-summary.json":"motor-samples.csv"}){
            if(d.ShowDialog(this)!=DialogResult.OK)return;
            try{
                if(String.Equals(d.FileName,estimationPath,StringComparison.OrdinalIgnoreCase) || String.Equals(d.FileName,validationPath,StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Choose a new file to preserve the input recording.");
                if(asSummary)File.WriteAllText(d.FileName,study.Summary());
                else using(var output=new StreamWriter(d.FileName))study.WriteSamples(output);
                feedback.ForeColor=Grey;feedback.Text="Saved "+d.FileName;
            }catch(Exception ex){MessageBox.Show(this,ex.Message,"Cannot save results");}
        }
    }
    sealed class Graph : Control {
        MotorStudy data;
        int index;
        bool predicted;
        protected override void OnMouseDown(MouseEventArgs e){
            if(e.Y<45 && e.X<408 && data!=null && data.Fit!=null && error==null){
                predicted=e.X>=193;Invalidate();
            }
        }
        double lo,hi;
        double[] error;
        public void ShowError(bool enabled){
            Set(data);
            if(enabled && data!=null && data.Fit!=null){
                error=data.Display.Rpm.Zip(data.Fit.Predicted,(a,b)=>a-b).ToArray();
                hi=Math.Max(1e-6,error.Max(v=>Math.Abs(v))*1.08);
                lo=-hi;
            }
            Invalidate();
        }
        public Graph(){DoubleBuffered=true;BackColor=Color.White;}
        public void Set(MotorStudy result){
            data=result;predicted=false;index=0;error=null;
            if(data!=null){
                lo=Math.Min(0,data.Display.Rpm.Min());
                hi=Math.Max(0,data.Display.Rpm.Max());
                if(data.Fit!=null){
                    lo=Math.Min(lo,data.Fit.Predicted.Min());
                    hi=Math.Max(hi,data.Fit.Predicted.Max());
                }
                double pad=Math.Max(1,(hi-lo)*.07);
                lo-=pad;hi+=pad;
            }
            Invalidate();
        }
        protected override void OnMouseMove(MouseEventArgs e){
            if(data==null)return;
            if(e.Y<45)return;
            int last=data.Display.Time.Length-1;
            index=Math.Max(0,Math.Min(last,(int)Math.Round((e.X-92.0)*last/(Width-132))));
            Invalidate();
        }
        float Y(double value){return 55+(float)((hi-value)/(hi-lo))*(Height-103);}
        float X(int i){return 92+(Width-132)*(float)i/(data.Display.Time.Length-1);}
        protected override void OnPaint(PaintEventArgs e){
            Graphics g=e.Graphics;
            if(data==null){
                Studio.Empty(g,ClientRectangle,"Ready for analysis","Choose a recording or load the synthetic example.");
                return;
            }
            var c=data.Display;var fit=data.Fit;
            using(var measured=new Pen(Teal,2.6f))
            using(var model=new Pen(Blue,1.8f))
            using(var grid=new Pen(Color.FromArgb(224,231,238)))
            using(var text=new SolidBrush(Grey)){
                model.DashStyle=System.Drawing.Drawing2D.DashStyle.Dash;
                g.FillRectangle(Brushes.AliceBlue,predicted?195:12,6,184,34);
                g.DrawLine(measured,22,24,51,24);g.DrawString(error==null?"Measured rpm":"Residual rpm",Font,text,59,14);
                if(fit!=null && error==null){
                    g.DrawLine(model,205,24,237,24);g.DrawString("Predicted rpm",Font,text,243,14);
                }
                string readout=String.Format("{0:g6} ms    {1:g5} rpm    {2:g4}% duty",c.Time[index],predicted?fit.Predicted[index]:c.Rpm[index],c.Duty[index]);
                if(fit!=null)readout+=String.Format("    Error {0:g4} rpm",c.Rpm[index]-fit.Predicted[index]);
                g.DrawString(readout,Font,text,425,14);
                for(int i=0;i<=4;i++){
                    double v=lo+(hi-lo)*i/4;
                    g.DrawString(v.ToString("G4"),Font,text,12,Y(v)-9);
                    g.DrawLine(grid,92,Y(v),Width-40,Y(v));
                }
                for(int i=0;i<=6;i++){
                    int k=i*(c.Time.Length-1)/6;
                    g.DrawLine(grid,X(k),55,X(k),Height-48);
                    g.DrawString(c.Time[k].ToString("g5")+" ms",Font,text,X(k)-32,Height-35);
                }
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                Trace(g,measured,error??c.Rpm);
                if(fit!=null && error==null)Trace(g,model,fit.Predicted);
                g.DrawLine(Pens.SlateGray,X(index),53,X(index),Height-48);
                g.FillEllipse(predicted?Brushes.RoyalBlue:Brushes.Teal,X(index)-4,Y(predicted?fit.Predicted[index]:(error??c.Rpm)[index])-4,8,8);
            }
        }
        // Keep both extrema in time order for each pixel column.
        void Trace(Graphics g,Pen pen,double[] values){
            var points=new System.Collections.Generic.List<PointF>();
            for(int i=0;i<values.Length;){
                int min=i,max=i,x=(int)X(i);
                while(i<values.Length && (int)X(i)==x){
                    if(values[i]<values[min])min=i;
                    if(values[i]>values[max])max=i;
                    i++;
                }
                int a=Math.Min(min,max),b=Math.Max(min,max);
                points.Add(new PointF(X(a),Y(values[a])));
                if(a!=b)points.Add(new PointF(X(b),Y(values[b])));
            }
            g.DrawLines(pen,points.ToArray());
        }
    }
}
