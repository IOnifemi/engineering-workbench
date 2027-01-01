using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
class ReviewChecks{
    static int n;
    static void Verify(bool ok,string test){if(!ok)throw new Exception(test);Console.WriteLine("PASS "+test);n++;}
    public static int Test(){
        var p=ReviewProject.Example();
        Verify(p.Runs.Select(r=>r.Tracking.Verdict).SequenceEqual(new[]{"FAIL","PASS","INCONCLUSIVE"}),"retain separate outcomes");
        p.Branding=new ReportProfile{Customer="Example Water Systems",Company="Demo Controls",Number="FAT-P204-001",Prepared="Engineering team",Classification="Synthetic example",Accent="#164F83"};
        File.WriteAllText("bin/Sample-appendix.html",p.Report());
        File.WriteAllText("bin/Sample-summary.html",p.Report(true));
        var demo=ReviewProject.Example();
        demo.Branding=ReportProfile.Load(p.Branding.Serialize());
        demo.Branding.Customer="Client <A> & B";
        demo.Note="Internal project note";
        demo.Record(0,0,true,"Internal team","Internal action","Open",-1);
        using(var bmp=new Bitmap(30,20))using(var stream=new MemoryStream()){
            bmp.Save(stream,System.Drawing.Imaging.ImageFormat.Png);
            demo.Branding.Logo=Convert.ToBase64String(stream.ToArray());
        }
        var brief=demo.Report(true);
        Verify(brief.Contains("Client &lt;A&gt; &amp; B") && brief.Contains("data:image/png;base64,") && brief.Contains("#164F83"),"embedded branding and escaped customer");
        Verify(!brief.Contains("Internal") && !brief.Contains("SHA-256:</b>") && brief.Contains("pending issues:</b> 1"),"summary excludes internal history");
        Verify(ReviewProject.Restore(demo.Serialize()).Report().Contains("Internal action"),"branded full report round trip");
        var reduced=demo.ReducedReport();
        Verify(!reduced.Contains("Client") && !reduced.Contains("Internal") && !reduced.Contains("Late.csv") && !reduced.Contains("P-204") && !reduced.Contains("data:image") && reduced.Contains("INCONCLUSIVE"),"reduced disclosure strips identifiers");
        File.WriteAllText("bin/Sample-reduced.html",reduced);
        var protectedFile=demo.Serialize();
        foreach(var text in new[]{"Internal project note","Internal action","Demo Controls"}){
            try{ReviewProject.Restore(protectedFile.Replace(text,"changed"));throw new Exception("Changed metadata accepted");}
            catch(InvalidDataException){Verify(true,"detect changed project metadata");}
        }
        try{ReviewProject.Restore(protectedFile.Substring(0,protectedFile.Length-1));throw new Exception("truncation accepted");}
        catch(InvalidDataException){Verify(true,"reject truncated envelope");}
        using(var window=new ReportDialog(p.Branding)){
            window.StartPosition=FormStartPosition.Manual;window.Location=new Point(-10000,-10000);window.ShowInTaskbar=false;window.Show();Application.DoEvents();
            using(var image=new Bitmap(window.Width,window.Height)){
                window.DrawToBitmap(image,new Rectangle(Point.Empty,window.Size));image.Save("bin/report-setup.png");
            }
            window.Controls.OfType<ComboBox>().Single().SelectedIndex=1;
            Verify(window.Brief,"report type selection");
        }
        demo.Branding.Accent="red;display:none";
        try{demo.Report();throw new Exception("unsafe style");}catch(InvalidDataException){Verify(true,"invalid accent rejected");}
        p.Note="<script>invalid</script> & notes";
        var saved=p.Serialize();
        var q=ReviewProject.Restore(saved);
        Verify(q.Runs.Count==3 && q.Note==p.Note && p.Report()==q.Report(),"recompute project on reopen");
        Verify(q.Runs.All(r=>q.Report().Contains(r.Hash)) && !q.Report().Contains("<script>") && q.Report().Contains("PENDING"),"review state and safe notes");
        try{ReviewProject.Restore(saved.Replace(p.Items[1].Hash,"broken"));throw new Exception("hash failure");}catch(InvalidDataException){Verify(true,"hash rejection");}
        try{p.Add("copy.csv",p.Runs[0].Source);throw new Exception("duplicate");}catch(InvalidDataException){Verify(p.Items.Count==3,"duplicate rejection");}
        var rules=ReviewProject.Example();
        var legacy=new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new {rules.Title,rules.Note,rules.Items,rules.Revision});
        Verify(ReviewProject.Restore(legacy).Legacy && !ReviewProject.Restore(ReviewProject.Restore(legacy).Serialize()).Legacy && ReviewProject.Restore(legacy).Rule.Same(Criteria.Default()),"legacy project loads original criteria");
        var proposed=Criteria.Default();proposed.Revision=2;proposed.Id="PUMP-17";proposed.Deadline=600;
        Verify(rules.Evaluate(proposed)[0].Tracking.Verdict=="PASS" && rules.Runs[0].Tracking.Verdict=="FAIL","preview preserves original");
        rules.Revise(proposed);
        var restored=ReviewProject.Restore(rules.Serialize());
        Verify(restored.History[0].Results[0].Contains("Speed FAIL") && restored.Runs[0].Tracking.Verdict=="PASS","saved revision retains prior failure");
        Verify(restored.Report().Contains("PUMP-17 / 2.0") && restored.Report().Contains("600 ms") && restored.Report().Contains("Superseded revisions"),"revision in appendix");
        var tighter=Criteria.Default();tighter.Band=4; tighter.Revision=3;
        Verify(restored.Evaluate(tighter)[1].Tracking.Verdict=="FAIL","narrow band");
        tighter.Band=5;tighter.ReadyLead=200;tighter.Dwell=900;
        var longer=restored.Evaluate(tighter)[1];
        Verify(longer.Sequence.Verdict=="INCONCLUSIVE" && longer.Tracking.Verdict=="INCONCLUSIVE","missing lead and dwell evidence");
        tighter.Dwell=550;
        try{restored.Revise(tighter);throw new Exception("accepted invalid time");}catch(InvalidDataException){Verify(restored.Rule.Revision==2,"reject off-grid time atomically");}
        string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");
        try{
            var r=restored.Runs[0];File.WriteAllText(path,Workbench.Report(r,"Late.csv",r.Source));
            Verify(Workbench.Read(path).Rule.Deadline==600 && Workbench.Read(path).Tracking.Verdict=="PASS","custom evidence reopens");
        }finally{File.Delete(path);}
        using(var editor=new CriteriaEditor(rules)){
            editor.StartPosition=FormStartPosition.Manual;editor.Location=new Point(-10000,-10000);editor.ShowInTaskbar=false;
            editor.Show();Application.DoEvents();
            editor.Controls.OfType<NumericUpDown>().First(c=>c.Value==600).Value=400;
            editor.Controls.OfType<Button>().Single(b=>b.Text=="Preview").PerformClick();
            Verify(editor.Controls.OfType<Button>().Single(b=>b.Text=="Apply revision").Enabled,"preview enables apply");
            using(var image=new Bitmap(editor.Width,editor.Height)){
                editor.DrawToBitmap(image,new Rectangle(Point.Empty,editor.Size));image.Save("bin/criteria.png");
            }
            editor.Controls.OfType<NumericUpDown>().First(c=>c.Value==400).Value=300;
            Verify(!editor.Controls.OfType<Button>().Single(b=>b.Text=="Apply revision").Enabled,"edit invalidates preview");
        }
        var register=ReviewProject.Example();
        register.Record(0,0,true,"QA","Late start <test>","Open",-1);
        try{register.Record(1,0,true,"QA","Missing evidence","Closed",2);throw new Exception("closed on gap");}
        catch(InvalidDataException){Verify(register.OpenCount()==1,"reject inconclusive closure");}
        register.Record(1,0,true,"QA","Adjusted timing","Closed",1);
        Verify(register.OpenCount()==0 && register.Report().Contains("&lt;test&gt;"),"close against pass and encode report");
        var changed=Criteria.Default();changed.Revision=2;changed.Deadline=400;
        register.Revise(changed,"Updated acceptance window");
        var loaded=ReviewProject.Restore(register.Serialize());
        Verify(loaded.OpenCount()==1 && loaded.Report().Contains("Review required") && loaded.Report().Contains("Updated acceptance window"),"retain previous closure and flag revision");
        loaded.Record(1,0,true,"QA","New investigation","Open",-1);
        Verify(loaded.Issues.Count==3,"reopen without losing history");
        using(var w=new ReviewWindow()){
            w.StartPosition=FormStartPosition.Manual;w.Location=new Point(-10000,-10000);w.ShowInTaskbar=false;w.Show();Application.DoEvents();
            foreach(int route in new[]{0,2,3,4,1}){
                w.Navigate(route);Application.DoEvents();
                using(var bmp=new Bitmap(w.Width,w.Height)){
                    w.DrawToBitmap(bmp,new Rectangle(Point.Empty,w.Size));
                    bmp.Save("bin/studio"+route+".png");
                }
                Verify(w.ActivePage==route,"workspace route "+route);
            }
            var viewer=w.Controls.OfType<Workbench>().Single();
            var flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
            var zoom=typeof(Workbench).GetMethod("Zoom",flags);
            var span=typeof(Workbench).GetField("Span",flags);
            var full=(double)span.GetValue(viewer);
            zoom.Invoke(viewer,new object[]{500,.65});
            Verify((double)span.GetValue(viewer)<full,"drive plot zoom");
            zoom.Invoke(viewer,new object[]{500,double.PositiveInfinity});
            Verify((double)span.GetValue(viewer)==full,"drive plot fit");
            var originalSize=w.Size;
            w.Size=w.MinimumSize;
            foreach(int route in new[]{0,2,3,4,1}){
                w.Navigate(route);Application.DoEvents();
                using(var bmp=new Bitmap(w.Width,w.Height)){
                    w.DrawToBitmap(bmp,new Rectangle(Point.Empty,w.Size));bmp.Save("bin/small"+route+".png");
                }
                if(route>=2){
                    var pane=w.Controls.OfType<Form>().Single(a=>a.Visible);
                    Verify(pane.Controls.OfType<Button>().Where(b=>b.Visible).All(b=>pane.ClientRectangle.Contains(b.Bounds)),"compact tool controls "+route);
                }
            }
            w.Navigate(3);
            var scale=w.Controls.OfType<MotorWindow>().Single().Controls.OfType<NumericUpDown>().Single();
            scale.Value=1234;w.Navigate(4);w.Navigate(3);
            Verify(scale.Value==1234,"retain analysis settings");
            w.Navigate(1);w.Size=originalSize;
            var list=w.Controls.OfType<Panel>().SelectMany(a=>a.Controls.OfType<ListBox>()).Single();
            Verify(list.SelectedIndex==1,"retest selected");
            var controls=w.Controls.OfType<Panel>().SelectMany(a=>a.Controls.OfType<Control>());
            var chart=controls.OfType<ReviewPlot>().Single();
            var grid=controls.OfType<DataGridView>().Single();
            Verify(chart.SelectedRow==6 && grid.CurrentCell.RowIndex==6,"deadline cursor and grid agree");
            grid.CurrentCell=grid.Rows[10].Cells[0];
            Verify(chart.SelectedRow==10,"source grid drives plot");
            typeof(ReviewPlot).GetMethod("OnMouseDown",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)
                .Invoke(chart,new object[]{new MouseEventArgs(MouseButtons.Left,1,78,105,0)});
            Verify(grid.CurrentCell.RowIndex==0 && chart.SelectedRow==0,"plot drives source grid");
            var click=typeof(ReviewPlot).GetMethod("OnMouseDown",flags);
            click.Invoke(chart,new object[]{new MouseEventArgs(MouseButtons.Left,1,230,20,0)});
            Verify(chart.Original && chart.Source.Tracking.Verdict=="FAIL","activate original cursor");
            click.Invoke(chart,new object[]{new MouseEventArgs(MouseButtons.Left,1,80,105,0)});
            typeof(ReviewPlot).GetMethod("OnMouseMove",flags).Invoke(chart,new object[]{new MouseEventArgs(MouseButtons.Left,1,78+(chart.Width-119)*6/11,100,0)});
            Verify(chart.SelectedRow==6 && grid.CurrentCell.RowIndex==6 && chart.Source.Samples[6].Measured==924,"drag original and synchronize evidence");
            click.Invoke(chart,new object[]{new MouseEventArgs(MouseButtons.Left,1,55,20,0)});
            Verify(!chart.Original && chart.Source.Samples[chart.SelectedRow].Measured==957,"switch cursor at same relative time");
            list.SelectedIndex=0;
            foreach(int i in new[]{1,2,0}){
                list.SelectedIndex=i;
                using(var b=new Bitmap(w.Width,w.Height)){
                    w.DrawToBitmap(b,new Rectangle(Point.Empty,w.Size));b.Save("bin/review"+i+".png");
                }
            }
            var buttons=w.Controls.OfType<Panel>().SelectMany(a=>a.Controls.OfType<Button>());
            using(var timer=new System.Windows.Forms.Timer{Interval=100}){
                bool seen=false;
                timer.Tick+=delegate{
                    var dialog=Application.OpenForms.Cast<Form>().FirstOrDefault(f=>f.Text.StartsWith("Issue register"));
                    if(dialog==null)return;
                    timer.Stop();
                    using(var bmp=new Bitmap(dialog.Width,dialog.Height)){
                        dialog.DrawToBitmap(bmp,new Rectangle(Point.Empty,dialog.Size));bmp.Save("bin/issues.png");
                    }
                    seen=dialog.Controls.OfType<Button>().Any(b=>b.Text=="Record update");
                    dialog.Close();
                };
                timer.Start();buttons.First(b=>b.Text.StartsWith("Issue register")).PerformClick();
                Verify(seen,"issue register navigation");
            }
            buttons.First(b=>b.Text.Contains("Start permissive")).PerformClick();
            Verify(((StudioButton)buttons.First(b=>b.Text.Contains("Start permissive"))).Selected && !((StudioButton)buttons.First(b=>b.Text.Contains("Speed tracking"))).Selected,"navigate start evidence");
            buttons.First(b=>b.Text=="Finding").PerformClick();
            Verify(!grid.Visible && controls.OfType<Label>().Any(l=>l.Visible && l.Text.Contains("SHA-256")),"finding tab");
            buttons.First(b=>b.Text=="Project notes").PerformClick();
            Verify(controls.OfType<TextBox>().Single().Visible,"notes tab");
            buttons.First(b=>b.Text=="Source data").PerformClick();
            w.Size=w.MinimumSize;
            Verify(grid.Visible && grid.Height>=120 && chart.Height>=170,"compact workspace");
            using(var b=new Bitmap(w.Width,w.Height)){
                w.DrawToBitmap(b,new Rectangle(Point.Empty,w.Size));b.Save("bin/compact.png");
            }
        }
        return n;
    }
}
