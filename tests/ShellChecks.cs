using System;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

// Navigation shell, next actions, command palette and record filtering.
static class ShellChecks {
    static int n;
    const BindingFlags Any=BindingFlags.Instance|BindingFlags.NonPublic;
    static void Check(bool ok,string label){if(!ok)throw new Exception("Shell: "+label);n++;Console.WriteLine("PASS shell "+label);}
    static T Field<T>(object o,string name){return (T)o.GetType().GetField(name,Any).GetValue(o);}
    static void Call(object o,string name,params object[] args){o.GetType().GetMethod(name,Any).Invoke(o,args);}
    static void Dialog(Action open,Action<Form> act){
        bool seen=false;Exception failure=null;
        using(var timer=new Timer{Interval=50}){
            timer.Tick+=delegate{
                var d=Application.OpenForms.Cast<Form>().LastOrDefault(f=>f.Modal);if(d==null)return;
                timer.Stop();seen=true;try{act(d);}catch(Exception e){failure=e;}if(d.Visible)d.Close();
            };
            timer.Start();open();
        }
        if(failure!=null)throw failure;
        Check(seen,"dialog opened");
    }
    // Interactive siblings must stay inside their parent and never cover each other.
    internal static void Layout(Control root,string where){
        var items=root.Controls.Cast<Control>().Where(c=>c.Visible).ToArray();
        foreach(var c in items.Where(c=>c is Button || c is ComboBox || c is NumericUpDown || c is TextBox || c is CheckBox)){
            if(!(root is ScrollableControl && ((ScrollableControl)root).AutoScroll) && !root.ClientRectangle.Contains(c.Bounds))throw new Exception("Outside parent on "+where+": "+c.GetType().Name+" "+c.Text+" "+c.Bounds+" in "+root.ClientRectangle);
            foreach(var o in items)if(o!=c && !(o is Label && o.Text=="") && o.Bounds.IntersectsWith(c.Bounds))throw new Exception("Overlap on "+where+": "+c.Text+c.Bounds+" / "+o.GetType().Name+" "+o.Text+o.Bounds);
        }
        foreach(var c in items)if(c is Panel || c is Form)Layout(c,where);
    }
    public static int Test(){
        using(var w=new ReviewWindow()){
            w.StartPosition=FormStartPosition.Manual;w.Location=new Point(-10000,-10000);w.ShowInTaskbar=false;w.Show();
            foreach(bool compact in new[]{false,true}){
                if(compact)w.Size=w.MinimumSize;
                for(int page=0;page<9;page++){w.Navigate(page);Application.DoEvents();Layout(w,"page "+page+(compact?" compact":""));}
                n++;Console.WriteLine("PASS shell nine pages without clipped or overlapping controls"+(compact?" at minimum size":""));
            }
            w.Navigate(1);
            var review=Field<Panel>(w,"main");int wide=review.Width;
            Call(w,"ToggleSidebar");
            Check(review.Width>wide && Field<ComboBox>(w,"picker").Visible,"collapsed sidebar widens the page and exposes the recording picker");
            Field<ComboBox>(w,"picker").SelectedIndex=2;
            Check(Field<ListBox>(w,"attempts").SelectedIndex==2,"picker selects recording");
            Call(w,"ToggleSidebar");

            w.Navigate(0);
            var queue=Field<Panel>(w,"queue");
            Check(queue.Controls.Count==3,"failed, inconclusive and unsigned work is queued");
            queue.Controls.OfType<Button>().First(b=>b.Text=="Speed tracking failed").PerformClick();
            Check(w.ActivePage==1 && Field<ListBox>(w,"attempts").SelectedIndex==0,"queue opens the failing recording");
            Field<ReviewProject>(w,"project").Record(0,0,true,"QA","Investigate","Open",-1);
            w.Navigate(0);
            Check(queue.Controls.OfType<Button>().Any(b=>b.Text.StartsWith("ISS-001")) && !queue.Controls.OfType<Button>().Any(b=>b.Text=="Speed tracking failed"),"recorded issue replaces the raw finding");

            Dialog(()=>Call(w,"QuickSwitch"),d=>{
                var box=d.Controls.OfType<TextBox>().Single();var list=d.Controls.OfType<ListBox>().Single();
                box.Text="gap";Check(list.Items.Count==1,"palette finds recordings");
                box.Text="control";typeof(Control).GetMethod("OnKeyDown",Any).Invoke(d,new object[]{new KeyEventArgs(Keys.Enter)});
            });
            Check(w.ActivePage==7,"palette command runs");

            // A filtered list must still edit the record that is shown, not the one at the same position.
            w.Navigate(5);
            Field<StudioButton[]>(w,"projectTabs")[2].PerformClick();
            Field<TextBox>(w,"filter").Text="CTL-02";
            var records=Field<ListView>(w,"records");
            Check(records.Items.Count==1,"record filter");
            records.Items[0].Selected=true;
            Dialog(()=>Call(w,"EditRecord"),d=>{
                var id=d.Controls.OfType<TextBox>().First();Check(id.Text=="CTL-02","filtered edit opens the matching record");
                d.Controls.OfType<TextBox>().ElementAt(1).Text="Speed response";
                d.Controls.OfType<Button>().Single(b=>b.Text=="Apply").PerformClick();
            });
            var saved=Field<ReviewProject>(w,"project").Register.Requirements;
            Check(saved[2].Title=="Speed response" && saved[0].Title=="Pump acceptance review","filtered edit changes only that record");
        }
        return n;
    }
}
