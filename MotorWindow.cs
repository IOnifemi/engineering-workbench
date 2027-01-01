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

public sealed class MotorWindow : StudioForm {
    readonly StudioButton train, validate, analyze, summary, samples, example, clear;
    readonly NumericUpDown counts;
    readonly StudioCheck reverse, residual;
    readonly Label heading, feedback, source, legend;
    readonly StatStrip metrics;
    readonly Graph graph;
    string estimationPath, validationPath;
    MotorStudy study;
    public MotorStudy CurrentStudy {get{return study;}}
    bool busy, exampleActive;

    T Place<T>(T control,int x,int y,int width,int height) where T:Control {
        control.SetBounds(x,y,width,height);
        Controls.Add(control);
        return control;
    }
    Label TextLine(string text,int x,int y,int width,int height,Font font,Color color) {
        return Place(new Label {Text=text,ForeColor=color,TextAlign=ContentAlignment.MiddleLeft,Font=font,UseMnemonic=false,AutoEllipsis=true},x,y,width,height);
    }
    StudioButton ButtonAt(string caption,int x,int y,int width,EventHandler click,bool primary=false) {
        var b=Place(new StudioButton{Text=caption,Kind=primary?ButtonKind.Primary:ButtonKind.Secondary},x,y,width,32);
        b.Click+=click;
        return b;
    }
    // Inputs on the left in the order they are needed, results on the right.
    public MotorWindow() {
        Text="Encoder analysis | Engineering Workbench";
        StartPosition=FormStartPosition.CenterParent;
        ClientSize=new Size(1070,700);
        MinimumSize=Size;
        Studio.HeaderRule(this);Studio.RailRule(this);
        heading=TextLine("Encoder analysis",24,14,330,28,Studio.Title,Studio.Ink);
        source=TextLine("",24,43,500,20,Studio.Small,Studio.Muted);
        example=ButtonAt("Synthetic example",0,0,0,delegate{LoadExample();});
        samples=ButtonAt("Export samples",0,0,0,delegate{Save(false);});
        summary=ButtonAt("Export summary",0,0,0,delegate{Save(true);});
        TextLine("1  Estimation recording",24,92,216,20,Studio.Small,Studio.Muted);
        train=ButtonAt("Choose recording",24,116,216,delegate{Choose(false);});
        TextLine("2  Validation recording, optional",24,160,216,20,Studio.Small,Studio.Muted);
        validate=ButtonAt("Choose recording",24,184,178,delegate{Choose(true);});
        clear=ButtonAt("",208,184,32,delegate{validationPath=null;ResetStudy();});
        clear.Glyph="\uE711";clear.Kind=ButtonKind.Ghost;clear.AccessibleName="Clear validation recording";
        foreach(var b in new[]{train,validate}){b.Glyph="\uE8E5";b.TextAlign=ContentAlignment.MiddleLeft;}
        TextLine("3  Counts per output revolution",24,228,216,20,Studio.Small,Studio.Muted);
        counts=Studio.Field(this,new StudioNumber{Minimum=0,Maximum=1000000000,DecimalPlaces=3,ThousandsSeparator=true,AccessibleName="Counts per output revolution"},24,252,216);
        reverse=Place(new StudioCheck{Text="Reverse polarity"},24,290,216,28);
        counts.ValueChanged+=delegate{ResetStudy();};
        reverse.CheckedChanged+=delegate{ResetStudy();};
        analyze=ButtonAt("Analyze",24,330,216,async delegate{await Analyze();},true);
        feedback=TextLine("",24,374,216,140,Studio.Small,Studio.Muted);feedback.TextAlign=ContentAlignment.TopLeft;
        metrics=Place(new StatStrip(),288,92,700,62);
        residual=Place(new StudioCheck{Text="Show residuals"},0,0,10,28);residual.Width=residual.Fit();
        residual.CheckedChanged+=delegate{graph.ShowError(residual.Checked);};
        graph=Place(new Graph(),288,168,700,400);
        legend=TextLine("",288,600,700,28,Studio.Small,Studio.Muted);
        Resize+=delegate{Arrange();};
        ResetStudy();Arrange();
    }
    void Arrange(){
        int x=Studio.RailWidth+Studio.Gutter,w=ClientSize.Width-x-24,h=ClientSize.Height;
        int left=Studio.Actions(ClientSize.Width-24,20,example,samples,summary);
        heading.Width=source.Width=left-40;
        metrics.SetBounds(x,92,w,62);
        graph.SetBounds(x,168,w,h-168-54);
        residual.SetBounds(x+w-residual.Width,h-44,residual.Width,28);
        legend.SetBounds(x+2,h-44,w-residual.Width-14,28);
        feedback.Height=Math.Max(60,h-feedback.Top-20);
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
        feedback.Text="Synthetic data selected. Choose Analyze to identify the reference motor.";
    }
    void ResetStudy() {
        study=null;residual.Checked=false;residual.Enabled=false;graph.Set(null);
        train.Text=Path.GetFileName(estimationPath)??"Choose recording";
        validate.Text=Path.GetFileName(validationPath)??"Choose recording";
        samples.Enabled=summary.Enabled=false;
        analyze.Enabled=estimationPath!=null && counts.Value>0 && !busy;
        feedback.ForeColor=Studio.Muted;
        feedback.Text="Use unwrapped cumulative counts at a fixed sample interval. Include quadrature decoding and gearing in the calibration.\n\nOne file converts counts to rpm. A second, independent file identifies and tests a motor model.";
        metrics.Message("Input columns: time_ms, encoder_count, duty_pct");
        source.Text="Convert encoder counts to shaft speed and identify a motor model";
        legend.Text="";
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
            source.Text=Studio.Join(exampleActive?"Synthetic data":"",fit==null?"Estimation recording":"Validation recording",data.Time.Length+" intervals",
                String.Format("{0:g6} ms per sample",data.Time[1]-data.Time[0]),String.Format("Duty {0:g4} to {1:g4}%",data.Duty.Min(),data.Duty.Max()));
            if(fit==null) {
                feedback.Text="Calibration applied. Confirm shaft speed against an independent reference.";
                metrics.Set(new[]{"Lowest speed","Highest speed","Intervals"},new[]{data.Rpm.Min().ToString("N1")+" rpm",data.Rpm.Max().ToString("N1")+" rpm",data.Time.Length.ToString("N0")});
                legend.Text="Speed is averaged over each count interval. Duty is sampled at its start.";
            } else {
                bool better=fit.ValidationRmse<fit.BaselineRmse;
                feedback.Text=better?"Lower error than holding the initial speed. Check residuals before using this model.":"Warning: prediction does not improve on holding the initial speed. Review calibration and operating range.";
                feedback.ForeColor=better?Studio.Muted:Studio.Red;
                metrics.Set(new[]{"Gain (rpm/%)","Time constant","Delay","RMSE (rpm)","Baseline (rpm)"},
                    new[]{fit.Gain.ToString("G5"),fit.TauMs.ToString("G4")+" ms",fit.DelayMs.ToString("G4")+" ms",fit.ValidationRmse.ToString("G4"),fit.BaselineRmse.ToString("G4")},
                    Color.Empty,Color.Empty,Color.Empty,better?Studio.Green:Studio.Red);
                legend.Text="Baseline holds the initial speed. First sample excluded.";
            }
        }catch(Exception ex){
            feedback.ForeColor=Studio.Red;feedback.Text=ex.Message;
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
                feedback.ForeColor=Studio.Muted;feedback.Text="Saved "+Path.GetFileName(d.FileName);
            }catch(Exception ex){Studio.Tell(this,ex.Message,"Cannot save results");}
        }
    }
    sealed class Graph : Control {
        MotorStudy data;
        int index;
        bool predicted;
        protected override void OnMouseDown(MouseEventArgs e){
            if(e.Y<45 && e.X<320 && data!=null && data.Fit!=null && error==null){
                predicted=e.X>=150;Invalidate();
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
        public Graph(){DoubleBuffered=true;ResizeRedraw=true;Cursor=Cursors.Cross;BackColor=Studio.Card;}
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
            g.Clear(Parent.BackColor);Studio.Box(g,ClientRectangle,8,Studio.Card,Studio.Line);
            if(data==null){
                Studio.Empty(g,ClientRectangle,"Ready for analysis","Choose a recording or load the synthetic example.");
                return;
            }
            var c=data.Display;var fit=data.Fit;
            using(var measured=new Pen(Studio.Green,2.2f))
            using(var model=new Pen(Studio.Blue,1.8f))
            using(var grid=new Pen(Studio.Line)){
                model.DashStyle=System.Drawing.Drawing2D.DashStyle.Dash;
                bool pair=fit!=null && error==null;
                Studio.Key(g,new Rectangle(12,9,132,26),Studio.Green,false,error==null?"Measured rpm":"Residual rpm",pair && !predicted);
                if(pair)Studio.Key(g,new Rectangle(150,9,136,26),Studio.Blue,true,"Predicted rpm",predicted);
                string readout=String.Format("{0:g6} ms  \u00b7  {1:g5} rpm  \u00b7  {2:g4}% duty",c.Time[index],predicted?fit.Predicted[index]:c.Rpm[index],c.Duty[index]);
                if(fit!=null)readout+=String.Format("  \u00b7  Error {0:g4}",c.Rpm[index]-fit.Predicted[index]);
                Studio.Text(g,readout,Studio.Small,new Rectangle(290,9,Width-330,26),Studio.Ink,TextFormatFlags.Right);
                foreach(double v in Studio.Ticks(lo,hi,6)){
                    Studio.Text(g,v.ToString("G5"),Studio.Small,new Rectangle(8,(int)Y(v)-9,74,18),Studio.Muted,TextFormatFlags.Right);
                    g.DrawLine(grid,92,Y(v),Width-40,Y(v));
                }
                double first=c.Time[0],last=c.Time[c.Time.Length-1];
                foreach(double t in Studio.Ticks(first,last,7)){
                    float tx=92+(Width-132)*(float)((t-first)/(last-first));
                    g.DrawLine(grid,tx,Height-48,tx,Height-44);
                    Studio.Text(g,t.ToString("G6"),Studio.Small,new Rectangle((int)tx-40,Height-40,80,18),Studio.Muted,TextFormatFlags.HorizontalCenter);
                }
                Studio.Text(g,"ms",Studio.Small,new Rectangle(Width-30,Height-24,24,18),Studio.Faint);
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                Trace(g,measured,error??c.Rpm);
                if(fit!=null && error==null)Trace(g,model,fit.Predicted);
                float py=Y(predicted?fit.Predicted[index]:(error??c.Rpm)[index]);
                using(var line=new Pen(Studio.Muted))g.DrawLine(line,X(index),53,X(index),Height-48);
                using(var halo=new SolidBrush(Studio.Card))g.FillEllipse(halo,X(index)-6,py-6,12,12);
                using(var mark=new SolidBrush(predicted?Studio.Blue:Studio.Green))g.FillEllipse(mark,X(index)-4,py-4,8,8);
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
