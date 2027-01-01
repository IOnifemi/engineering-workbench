using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

// Design tokens and shared drawing. Every screen takes its colours, type and metrics from here.
internal static class Studio {
    // Surfaces, darkest to lightest.
    internal static readonly Color Side=Color.FromArgb(13,13,15),Surface=Color.FromArgb(18,18,20),Card=Color.FromArgb(23,23,26),
        Bar=Color.FromArgb(32,32,36),Hover=Color.FromArgb(40,40,45),Selected=Color.FromArgb(38,40,52),
        Line=Color.FromArgb(39,39,44),Border=Color.FromArgb(56,56,63);
    // Text. Faint is decorative only.
    internal static readonly Color Ink=Color.FromArgb(236,236,240),Muted=Color.FromArgb(157,157,168),Faint=Color.FromArgb(108,108,118);
    // Action colour. Kept apart from the verdict colours so green always means a result.
    internal static readonly Color Primary=Color.FromArgb(78,96,224),PrimaryHover=Color.FromArgb(96,114,240),Accent=Color.FromArgb(146,162,255);
    // Verdicts and signals.
    internal static readonly Color Green=Color.FromArgb(91,222,188),Blue=Color.FromArgb(120,160,255),Red=Color.FromArgb(255,133,133),
        Gold=Color.FromArgb(240,194,102),Orange=Color.FromArgb(233,154,92),Violet=Color.FromArgb(200,150,235),
        PassBg=Color.FromArgb(22,50,44),FailBg=Color.FromArgb(62,30,34),WarnBg=Color.FromArgb(58,46,24),BandBg=Color.FromArgb(31,35,54);

    internal static readonly Font Body=Px("Segoe UI",13),Strong=Px("Segoe UI Semibold",13),Small=Px("Segoe UI",12),
        Label=Px("Segoe UI Semibold",11),Heading=Px("Segoe UI Semibold",15),Title=Px("Segoe UI Semibold",20),
        Value=Px("Segoe UI Semibold",17),Mono=Px("Consolas",13),Icons=Px("Segoe MDL2 Assets",14),IconsSmall=Px("Segoe MDL2 Assets",10);
    static Font Px(string family,float size){return new Font(family,size,GraphicsUnit.Pixel);}

    internal const int HeaderHeight=76,RailWidth=264,Gutter=24;
    const TextFormatFlags Plain=TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.SingleLine;

    internal static Color Tone(string verdict){return verdict=="PASS"?Green:verdict=="FAIL"?Red:verdict=="INCONCLUSIVE"?Gold:Muted;}
    internal static bool IsVerdict(string s){return s=="PASS" || s=="FAIL" || s=="INCONCLUSIVE";}

    // Older project strings pad separators with runs of spaces. Show them in one consistent form.
    internal static string Tidy(string s){
        if(s==null)return "";
        s=Regex.Replace(s,@"(?<=\S)[ ]{5,}(?=[^\s/|\u2022\u00b7])"," \u00b7 ");
        s=Regex.Replace(s,@"[ ]{2,}[/|\u2022\u00b7][ ]{2,}"," \u00b7 ");
        return Regex.Replace(s,@"[ ]{2,}"," ").Trim();
    }
    internal static string Join(params string[] parts){return String.Join("  \u00b7  ",parts.Where(p=>!String.IsNullOrEmpty(p)));}

    internal static GraphicsPath Round(RectangleF r,float radius){
        float d=Math.Max(1,Math.Min(radius*2,Math.Min(r.Width,r.Height)));
        var p=new GraphicsPath();
        p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);
        p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);
        p.CloseFigure();return p;
    }
    internal static void Box(Graphics g,Rectangle r,float radius,Color fill,Color border){
        var mode=g.SmoothingMode;g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var path=Round(new RectangleF(r.X+.5f,r.Y+.5f,r.Width-1,r.Height-1),radius)){
            if(fill.A>0)using(var b=new SolidBrush(fill))g.FillPath(b,path);
            if(border.A>0)using(var p=new Pen(border))g.DrawPath(p,path);
        }
        g.SmoothingMode=mode;
    }
    internal static void Dot(Graphics g,int x,int y,int size,Color c){
        var mode=g.SmoothingMode;g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var b=new SolidBrush(c))g.FillEllipse(b,x,y,size,size);
        g.SmoothingMode=mode;
    }
    internal static int Width(string s,Font f){return TextRenderer.MeasureText(s,f,new Size(4000,100),Plain).Width;}
    // Icon glyphs use greyscale smoothing. ClearType leaves coloured fringes on thin strokes.
    static void Icon(Graphics g,string s,Font f,Rectangle r,Color c,bool centre){
        var hint=g.TextRenderingHint;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAlias;
        using(var format=new StringFormat(StringFormat.GenericTypographic){LineAlignment=StringAlignment.Center,Alignment=centre?StringAlignment.Center:StringAlignment.Near,FormatFlags=StringFormatFlags.NoWrap|StringFormatFlags.NoClip})
        using(var b=new SolidBrush(c))g.DrawString(s,f,b,new RectangleF(r.X,r.Y+1,r.Width,r.Height),format);
        g.TextRenderingHint=hint;
    }
    // Round axis values inside a range: steps of 1, 2, 2.5 or 5 times a power of ten.
    internal static IEnumerable<double> Ticks(double low,double high,int count){
        double raw=(high-low)/Math.Max(1,count);
        if(!(raw>0) || Double.IsInfinity(raw))yield break;
        double unit=Math.Pow(10,Math.Floor(Math.Log10(raw))),step=new[]{1,2,2.5,5,10}.Select(m=>m*unit).First(v=>v>=raw*.999);
        for(double k=Math.Ceiling(low/step-1e-9);k*step<=high+step*1e-9;k++)yield return Math.Round(k*step,12);
    }
    internal static void Text(Graphics g,string s,Font f,Rectangle r,Color c,TextFormatFlags align=TextFormatFlags.Left){
        if(f==Icons || f==IconsSmall){Icon(g,s,f,r,c,align==TextFormatFlags.HorizontalCenter);return;}
        TextRenderer.DrawText(g,s,f,r,c,Plain|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|align);
    }
    internal static void Text(Graphics g,string s,Font f,int x,int y,Color c){TextRenderer.DrawText(g,s,f,new Point(x,y),c,Plain);}
    internal static int BadgeWidth(string s){return Width(s,Label)+14;}
    internal static void Badge(Graphics g,string s,int x,int middle){
        var back=s=="PASS"?PassBg:s=="FAIL"?FailBg:s=="INCONCLUSIVE"?WarnBg:Bar;
        var r=new Rectangle(x,middle-10,BadgeWidth(s),20);
        Box(g,r,4,back,Color.Empty);
        Text(g,s,Label,r,Tone(s),TextFormatFlags.HorizontalCenter);
    }
    internal static void Empty(Graphics g,Rectangle bounds,string title,string hint){
        int y=bounds.Y+bounds.Height/2;
        Text(g,"\uE9D9",Icons,new Rectangle(bounds.X,y-44,bounds.Width,22),Faint,TextFormatFlags.HorizontalCenter);
        Text(g,title,Strong,new Rectangle(bounds.X,y-14,bounds.Width,22),Ink,TextFormatFlags.HorizontalCenter);
        Text(g,hint,Small,new Rectangle(bounds.X,y+9,bounds.Width,22),Muted,TextFormatFlags.HorizontalCenter);
    }
    // Plot legend entry that doubles as the cursor selector.
    internal static void Key(Graphics g,Rectangle r,Color c,bool dashed,string text,bool active){
        if(active)Box(g,r,5,Bar,Color.Empty);
        int y=r.Y+r.Height/2;
        using(var p=new Pen(c,2)){if(dashed)p.DashPattern=new[]{3f,2f};g.DrawLine(p,r.X+10,y,r.X+28,y);}
        Text(g,text,Small,new Rectangle(r.X+36,r.Y,r.Width-38,r.Height),active?Ink:Muted);
    }
    internal static void HeaderRule(Control page){
        page.Paint+=delegate(object s,PaintEventArgs e){using(var p=new Pen(Line))e.Graphics.DrawLine(p,0,HeaderHeight-1,page.Width,HeaderHeight-1);};
    }
    internal static void RailRule(Control page){
        page.Paint+=delegate(object s,PaintEventArgs e){using(var p=new Pen(Line))e.Graphics.DrawLine(p,RailWidth,HeaderHeight,RailWidth,page.Height);};
    }
    internal static void Style(Button b,bool primary=false){
        var s=b as StudioButton;if(s!=null)s.Kind=primary?ButtonKind.Primary:ButtonKind.Secondary;
    }
    // Lays actions out from the right edge, last argument outermost. Returns the left edge used.
    internal static int Actions(int right,int top,params Button[] items){
        foreach(var b in items.Reverse()){
            if(!b.Visible && b.Tag as string=="hidden")continue;
            int w=((StudioButton)b).Fit();
            right-=w;b.SetBounds(right,top,w,32);right-=8;
        }
        return right;
    }

    sealed class Frame {public int X,Right,Y;}
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control,Frame> frames=new System.Runtime.CompilerServices.ConditionalWeakTable<Control,Frame>();
    static Rectangle FrameOf(Control c){
        Frame f;if(!frames.TryGetValue(c,out f))return c.Bounds;
        return new Rectangle(c.Left-f.X,c.Top-f.Y,c.Width+f.X+f.Right,c.Height+2*f.Y);
    }
    // Draws a rounded input frame around a borderless text, number or list control.
    internal static T Field<T>(Control parent,T c,int x,int y,int w,int h=32) where T:Control{
        var text=c as TextBoxBase;var number=c as NumericUpDown;
        if(text!=null && text.Multiline)text.KeyDown+=delegate(object s,KeyEventArgs e){if(e.Control && e.KeyCode==Keys.A){text.SelectAll();e.SuppressKeyPress=true;}};
        c.Font=c.Font.Name=="Consolas"?Mono:Body;c.BackColor=Card;c.ForeColor=Ink;
        if(text!=null)text.BorderStyle=BorderStyle.None;
        if(number!=null)number.BorderStyle=BorderStyle.None;
        var box=c as ListBox;var table=c as ListView;if(box!=null)box.BorderStyle=BorderStyle.None;
        if(table!=null)table.BorderStyle=BorderStyle.None;
        bool tall=c is ListControl || c is ListView || (text!=null && text.Multiline);
        frames.Remove(c);frames.Add(c,new Frame{X=tall?4:10,Right=tall?4:number!=null?4:10});
        parent.Controls.Add(c);
        PlaceField(c,x,y,w,h);
        Action refresh=delegate{if(c.Parent!=null){var r=FrameOf(c);r.Inflate(3,3);c.Parent.Invalidate(r);}};
        c.Enter+=delegate{refresh();};c.Leave+=delegate{refresh();};
        c.Resize+=delegate{if(c.Parent!=null)c.Parent.Invalidate();};c.Move+=delegate{if(c.Parent!=null)c.Parent.Invalidate();};
        c.VisibleChanged+=delegate{refresh();};c.EnabledChanged+=delegate{refresh();};
        parent.Paint+=delegate(object s,PaintEventArgs e){
            if(c.Parent!=parent || !c.Visible)return;
            Box(e.Graphics,FrameOf(c),6,Card,c.ContainsFocus && !(text!=null && text.ReadOnly)?Accent:c.Enabled?Border:Line);
        };
        parent.MouseDown+=delegate(object s,MouseEventArgs e){if(c.Visible && c.Enabled && c.Parent==parent && FrameOf(c).Contains(e.Location))c.Focus();};
        Native.Dark(c);
        return c;
    }
    internal static void PlaceField(Control c,int x,int y,int w,int h=32){
        Frame f;if(!frames.TryGetValue(c,out f)){c.SetBounds(x,y,w,h);return;}
        var text=c as TextBoxBase;
        bool tall=c is ListControl || c is ListView || (text!=null && text.Multiline);
        int inner=tall?h-10:text!=null?text.PreferredHeight:c.PreferredSize.Height;
        if(text!=null && text.Multiline){f.X=10;f.Right=4;}
        f.Y=(h-inner)/2;
        c.SetBounds(x+f.X,y+f.Y,w-f.X-f.Right,inner);
        if(!tall)f.Y=Math.Max(0,(h-c.Height)/2);
    }

    // Consistent header, row and selection treatment for every table.
    internal static void Table(DataGridView g){
        g.BackgroundColor=Card;g.BorderStyle=BorderStyle.None;g.GridColor=Line;g.EnableHeadersVisualStyles=false;
        g.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;g.ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None;
        g.RowHeadersVisible=false;g.MultiSelect=false;g.AllowUserToResizeRows=false;
        g.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
        g.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;g.ColumnHeadersHeight=32;
        g.ColumnHeadersDefaultCellStyle=new DataGridViewCellStyle{BackColor=Card,SelectionBackColor=Card,ForeColor=Muted,SelectionForeColor=Muted,Font=Small,Padding=new Padding(8,0,0,0),WrapMode=DataGridViewTriState.False};
        g.DefaultCellStyle=new DataGridViewCellStyle{BackColor=Card,ForeColor=Ink,SelectionBackColor=Selected,SelectionForeColor=Ink,Font=Body,Padding=new Padding(8,0,0,0),WrapMode=DataGridViewTriState.False,Alignment=DataGridViewContentAlignment.MiddleLeft};
        g.CellPainting+=delegate(object sender,DataGridViewCellPaintingEventArgs e){
            if(e.RowIndex>=0 && e.ColumnIndex>=0 && g[e.ColumnIndex,e.RowIndex] is DataGridViewComboBoxCell && !g[e.ColumnIndex,e.RowIndex].IsInEditMode){
                // The stock drop-down cell draws a light system button.
                e.PaintBackground(e.ClipBounds,true);var r=e.CellBounds;string v=Convert.ToString(e.Value);
                if(IsVerdict(v))Badge(e.Graphics,v,r.X+10,r.Y+r.Height/2);
                else Text(e.Graphics,v==""?"Choose":v,Body,new Rectangle(r.X+11,r.Y,r.Width-36,r.Height),v==""?Muted:Ink);
                Text(e.Graphics,"\uE70D",IconsSmall,new Rectangle(r.Right-22,r.Y,12,r.Height),Muted);
                e.Handled=true;return;
            }
            if(e.RowIndex<0 || e.ColumnIndex<0 || !IsVerdict(Convert.ToString(e.Value)) || g[e.ColumnIndex,e.RowIndex].IsInEditMode)return;
            e.PaintBackground(e.ClipBounds,true);
            Badge(e.Graphics,Convert.ToString(e.Value),e.CellBounds.X+10,e.CellBounds.Y+e.CellBounds.Height/2);
            e.Handled=true;
        };
        typeof(DataGridView).GetProperty("DoubleBuffered",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(g,true,null);
        foreach(Control bar in g.Controls)Native.Dark(bar);
    }

    static void Dialog(StudioForm d,Control owner,string message,string title,Button ok,Button cancel){
        int w=440,h=TextRenderer.MeasureText(message,Body,new Size(w-48,1000),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height+6;
        d.Text=title;d.Font=Body;d.ClientSize=new Size(w,h+128);d.FormBorderStyle=FormBorderStyle.FixedDialog;d.MaximizeBox=d.MinimizeBox=false;d.ShowInTaskbar=false;
        d.StartPosition=owner==null?FormStartPosition.CenterScreen:FormStartPosition.CenterParent;
        d.Controls.Add(new Label{Text=title,Font=Heading,ForeColor=Ink,Bounds=new Rectangle(24,18,w-48,24),UseMnemonic=false,AutoEllipsis=true});
        d.Controls.Add(new Label{Text=message,Font=Body,ForeColor=Muted,Bounds=new Rectangle(24,48,w-44,h),UseMnemonic=false});
        d.Controls.Add(ok);if(cancel!=null)d.Controls.Add(cancel);
        if(cancel==null)Actions(w-24,h+76,ok);else Actions(w-24,h+76,cancel,ok);
    }
    internal static void Tell(IWin32Window owner,string message,string title){
        using(var d=new StudioForm()){
            var ok=new StudioButton{Text="OK",Kind=ButtonKind.Primary,DialogResult=DialogResult.OK};
            Dialog(d,owner as Control,message,title,ok,null);
            d.AcceptButton=d.CancelButton=ok;d.ShowDialog(owner);
        }
    }
    // The safe choice always has initial focus.
    internal static bool Ask(IWin32Window owner,string message,string title,string confirm,bool danger=false){
        using(var d=new StudioForm()){
            var yes=new StudioButton{Text=confirm,Kind=danger?ButtonKind.Danger:ButtonKind.Primary,DialogResult=DialogResult.OK,TabIndex=1};
            var no=new StudioButton{Text="Cancel",DialogResult=DialogResult.Cancel,TabIndex=0};
            Dialog(d,owner as Control,message,title,yes,no);
            d.CancelButton=no;d.ActiveControl=no;
            return d.ShowDialog(owner)==DialogResult.OK;
        }
    }
}

// Dark window chrome and scroll bars. Older Windows builds silently keep the system appearance.
internal static class Native {
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int attribute,ref int value,int size);
    [DllImport("uxtheme.dll",CharSet=CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h,string app,string ids);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,string l);
    internal static void Cue(TextBox t,string text){
        Action set=delegate{SendMessage(t.Handle,0x1501,(IntPtr)1,text);};
        if(t.IsHandleCreated)set();t.HandleCreated+=delegate{set();};
    }
    internal static void Caption(Form f){
        try{int on=1;if(DwmSetWindowAttribute(f.Handle,20,ref on,4)!=0)DwmSetWindowAttribute(f.Handle,19,ref on,4);}
        catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
    }
    internal static void Dark(Control c){
        Action set=delegate{try{SetWindowTheme(c.Handle,"DarkMode_Explorer",null);}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}};
        if(c.IsHandleCreated)set();c.HandleCreated+=delegate{set();};
    }
}

public enum ButtonKind {Secondary,Primary,Ghost,Nav,Tab,Segment,Tile,Row,Danger}

public sealed class StudioButton:Button {
    ButtonKind kind;
    bool hover,down,selected;
    string glyph="",detail="",badge="";
    Color dot=Color.Empty;
    public ButtonKind Kind {get{return kind;}set{kind=value;Invalidate();}}
    public bool Selected {get{return selected;}set{if(selected==value)return;selected=value;Invalidate();}}
    public string Glyph {get{return glyph;}set{glyph=value;Invalidate();}}
    public string Detail {get{return detail;}set{detail=value??"";AccessibleDescription=(badge+" "+detail).Trim();Invalidate();}}
    public string Badge {get{return badge;}set{badge=value??"";AccessibleDescription=(badge+" "+detail).Trim();Invalidate();}}
    public Color Dot {get{return dot;}set{dot=value;Invalidate();}}
    public StudioButton(){
        SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        Font=Studio.Body;ForeColor=Studio.Ink;UseMnemonic=false;Cursor=Cursors.Hand;Height=32;FlatStyle=FlatStyle.Flat;
    }
    public int Fit(){
        int w=Studio.Width(Text,Font)+28;
        if(glyph!="")w+=Text==""?6:22;
        if(detail!="" && (kind==ButtonKind.Tab || kind==ButtonKind.Secondary))w+=Studio.Width(detail,Studio.Small)+8;
        return Math.Max(32,w);
    }
    protected override void OnMouseEnter(EventArgs e){hover=true;base.OnMouseEnter(e);Invalidate();}
    protected override void OnMouseLeave(EventArgs e){hover=down=false;base.OnMouseLeave(e);Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){down=e.Button==MouseButtons.Left;base.OnMouseDown(e);Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){down=false;base.OnMouseUp(e);Invalidate();}
    protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
    protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        g.Clear(Parent==null?Studio.Surface:Parent.BackColor);
        bool on=Enabled,hot=on && hover;
        Color fill=Color.Empty,edge=Color.Empty,ink=on?ForeColor:Studio.Faint;
        var box=new Rectangle(0,0,Width,Height);
        switch(kind){
            case ButtonKind.Primary:
                fill=on?hot?Studio.PrimaryHover:Studio.Primary:Studio.Bar;ink=on?Color.White:Studio.Faint;break;
            case ButtonKind.Danger:
                fill=on?hot?Color.FromArgb(84,38,43):Studio.FailBg:Studio.Card;edge=on?Color.FromArgb(110,52,58):Studio.Line;ink=on?Studio.Red:Studio.Faint;break;
            case ButtonKind.Secondary:
                fill=hot?Studio.Hover:on?Studio.Bar:Studio.Card;edge=on?Studio.Border:Studio.Line;break;
            case ButtonKind.Ghost:
                fill=hot?Studio.Bar:Color.Empty;if(on)ink=hot?Studio.Ink:ForeColor==Studio.Ink?Studio.Muted:ForeColor;break;
            case ButtonKind.Nav:
                fill=selected?Studio.Selected:hot?Studio.Bar:Color.Empty;if(on)ink=selected || hot?Studio.Ink:Studio.Muted;break;
            case ButtonKind.Segment:
                fill=selected?Studio.Hover:Color.Empty;if(on)ink=selected || hot?Studio.Ink:Studio.Muted;break;
            case ButtonKind.Tab:
                if(on)ink=selected || hot?Studio.Ink:Studio.Muted;break;
            case ButtonKind.Tile:
                fill=selected?Studio.Selected:hot?Studio.Bar:Studio.Card;edge=selected?Studio.Accent:Studio.Line;break;
            case ButtonKind.Row:
                fill=hot?Studio.Bar:Color.Empty;break;
        }
        if(down && fill.A>0)fill=ControlPaint.Dark(fill,.02f);
        float radius=kind==ButtonKind.Tile?8:6;
        if(fill.A>0 || edge.A>0)Studio.Box(g,box,radius,fill,edge);
        if(kind==ButtonKind.Tile)PaintTile(g,ink);
        else if(kind==ButtonKind.Row)PaintRow(g,ink);
        else if(kind==ButtonKind.Nav || TextAlign==ContentAlignment.MiddleLeft)PaintLeft(g,ink);
        else PaintCentre(g,ink);
        if(kind==ButtonKind.Tab)using(var p=new SolidBrush(selected?Studio.Accent:Studio.Line))g.FillRectangle(p,0,Height-(selected?2:1),Width,2);
        if(Focused && ShowFocusCues)Studio.Box(g,new Rectangle(1,1,Width-2,Height-2),radius-1,Color.Empty,Studio.Accent);
    }
    void PaintLeft(Graphics g,Color ink){
        if(Width<60){Studio.Text(g,glyph,Studio.Icons,ClientRectangle,selected?Studio.Accent:ink,TextFormatFlags.HorizontalCenter);return;}
        int x=10;
        if(glyph!=""){Studio.Text(g,glyph,Studio.Icons,new Rectangle(x,0,18,Height),selected?Studio.Accent:ink);x+=26;}
        int right=Width-10;
        if(detail!=""){
            int w=Studio.Width(detail,Studio.Small);right-=w;
            Studio.Text(g,detail,Studio.Small,new Rectangle(right,0,w+2,Height),Studio.Faint);right-=6;
        }
        Studio.Text(g,Text,Font,new Rectangle(x,0,right-x,Height),ink);
    }
    void PaintCentre(Graphics g,Color ink){
        int text=Studio.Width(Text,Font),extra=detail==""?0:Studio.Width(detail,Studio.Small)+8,icon=glyph==""?0:Text==""?16:22;
        int x=Math.Max(8,(Width-text-extra-icon)/2);
        if(icon==0 && extra==0){Studio.Text(g,Text,Font,new Rectangle(4,0,Width-8,Height),ink,TextFormatFlags.HorizontalCenter);return;}
        if(Text=="" && glyph!=""){Studio.Text(g,glyph,Studio.Icons,ClientRectangle,ink,TextFormatFlags.HorizontalCenter);return;}
        if(icon>0)Studio.Text(g,glyph,Studio.Icons,new Rectangle(x,0,18,Height),ink);
        Studio.Text(g,Text,Font,new Rectangle(x+icon,0,Math.Min(text+2,Width-x-icon-4),Height),ink);
        if(extra>0)Studio.Text(g,detail,Studio.Small,new Rectangle(x+icon+text+8,0,extra,Height),Studio.Muted);
    }
    void PaintTile(Graphics g,Color ink){
        int right=Width-14;
        if(badge!=""){right-=Studio.BadgeWidth(badge);Studio.Badge(g,badge,right,Height/2);right-=12;}
        int middle=Height/2;
        Studio.Text(g,Text,Studio.Strong,new Rectangle(14,middle-20,right-14,20),ink);
        Studio.Text(g,detail,Studio.Small,new Rectangle(14,middle+1,right-14,18),Studio.Muted);
    }
    void PaintRow(Graphics g,Color ink){
        int middle=Height/2;
        if(dot.A>0)Studio.Dot(g,12,middle-14,8,dot);
        Studio.Text(g,Text,Font,new Rectangle(30,middle-20,Width-52,20),ink);
        Studio.Text(g,detail,Studio.Small,new Rectangle(30,middle+1,Width-52,18),Studio.Muted);
        Studio.Text(g,"\uE76C",Studio.IconsSmall,new Rectangle(Width-20,0,12,Height),Studio.Faint);
    }
}

public sealed class StudioCheck:CheckBox {
    public StudioCheck(){
        SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        Font=Studio.Body;ForeColor=Studio.Ink;Cursor=Cursors.Hand;AutoSize=false;
    }
    public int Fit(){return Studio.Width(Text,Font)+30;}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(Parent.BackColor);
        int y=(Height-16)/2;
        var r=new Rectangle(1,y,16,16);
        Studio.Box(g,r,4,Checked?Enabled?Studio.Primary:Studio.Bar:Studio.Card,Checked && Enabled?Studio.Primary:Focused && ShowFocusCues?Studio.Accent:Enabled?Studio.Border:Studio.Line);
        if(Checked)Studio.Text(g,"\uE73E",Studio.IconsSmall,new Rectangle(1,y,17,17),Enabled?Color.White:Studio.Faint,TextFormatFlags.HorizontalCenter);
        Studio.Text(g,Text,Font,new Rectangle(25,0,Width-25,Height),Enabled?ForeColor:Studio.Faint);
    }
}

public sealed class StudioDrop:ComboBox {
    bool hover;
    public Func<object,string> Describe;
    public StudioDrop(){
        SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        DropDownStyle=ComboBoxStyle.DropDownList;DrawMode=DrawMode.OwnerDrawFixed;ItemHeight=26;MaxDropDownItems=12;
        Font=Studio.Body;BackColor=Studio.Card;ForeColor=Studio.Ink;FlatStyle=FlatStyle.Flat;Cursor=Cursors.Hand;
        Native.Dark(this);
    }
    string Label(object item){return item==null?"":Describe!=null?Describe(item):Studio.Tidy(GetItemText(item));}
    protected override void OnMouseEnter(EventArgs e){hover=true;base.OnMouseEnter(e);Invalidate();}
    protected override void OnMouseLeave(EventArgs e){hover=false;base.OnMouseLeave(e);Invalidate();}
    protected override void OnSelectedIndexChanged(EventArgs e){base.OnSelectedIndexChanged(e);Invalidate();}
    protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
    protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
    protected override void OnDropDownClosed(EventArgs e){base.OnDropDownClosed(e);Invalidate();}
    protected override void OnEnabledChanged(EventArgs e){base.OnEnabledChanged(e);Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(Parent.BackColor);
        Studio.Box(g,ClientRectangle,6,hover && Enabled?Studio.Bar:Studio.Card,Focused || DroppedDown?Studio.Accent:Enabled?Studio.Border:Studio.Line);
        Studio.Text(g,Label(SelectedItem),Font,new Rectangle(10,0,Width-36,Height),Enabled?ForeColor:Studio.Faint);
        Studio.Text(g,"\uE70D",Studio.IconsSmall,new Rectangle(Width-22,0,12,Height),Enabled?Studio.Muted:Studio.Faint);
    }
    protected override void OnDrawItem(DrawItemEventArgs e){
        if(e.Index<0)return;
        bool active=(e.State&DrawItemState.Selected)!=0;
        using(var b=new SolidBrush(active?Studio.Selected:Studio.Card))e.Graphics.FillRectangle(b,e.Bounds);
        Studio.Text(e.Graphics,Label(Items[e.Index]),Font,new Rectangle(e.Bounds.X+10,e.Bounds.Y,e.Bounds.Width-14,e.Bounds.Height),Studio.Ink);
    }
}

public sealed class StudioNumber:NumericUpDown {
    public StudioNumber(){
        BorderStyle=BorderStyle.None;BackColor=Studio.Card;ForeColor=Studio.Ink;
        Controls[0].Paint+=delegate(object s,PaintEventArgs e){
            var c=(Control)s;e.Graphics.Clear(Studio.Card);
            var ink=Enabled?Studio.Muted:Studio.Faint;
            Studio.Text(e.Graphics,"\uE70E",Studio.IconsSmall,new Rectangle(0,0,c.Width,c.Height/2),ink,TextFormatFlags.HorizontalCenter);
            Studio.Text(e.Graphics,"\uE70D",Studio.IconsSmall,new Rectangle(0,c.Height/2,c.Width,c.Height/2),ink,TextFormatFlags.HorizontalCenter);
        };
    }
}

// A single row of labelled readings. Text mirrors the content for assistive technology.
public sealed class StatStrip:Label {
    string[] labels=new string[0],values=new string[0];
    Color[] tones;
    public StatStrip(){DoubleBuffered=true;ResizeRedraw=true;UseMnemonic=false;AutoSize=false;}
    public void Message(string text){labels=new string[0];Text=text;Invalidate();}
    public void Set(string[] names,string[] readings,params Color[] colors){
        labels=names;values=readings;tones=colors;
        Text=String.Join(", ",names.Select((n,i)=>n+" "+readings[i]));Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(Parent.BackColor);
        Studio.Box(g,ClientRectangle,8,Studio.Card,Studio.Line);
        if(labels.Length==0){Studio.Text(g,Text,Studio.Body,new Rectangle(16,0,Width-32,Height),Studio.Muted);return;}
        int middle=Height/2;
        using(var pen=new Pen(Studio.Line))
        for(int i=0;i<labels.Length;i++){
            int x=i*Width/labels.Length,w=Width/labels.Length;
            if(i>0)g.DrawLine(pen,x,14,x,Height-15);
            Studio.Text(g,labels[i],Studio.Small,new Rectangle(x+16,middle-21,w-20,18),Studio.Muted);
            Studio.Text(g,values[i],Studio.Value,new Rectangle(x+16,middle-3,w-20,24),i<tones.Length && !tones[i].IsEmpty?tones[i]:Studio.Ink);
        }
    }
}

public class StudioPanel:Panel {
    public bool Framed;
    public StudioPanel(){DoubleBuffered=true;ResizeRedraw=true;BackColor=Studio.Surface;}
    protected override void OnPaint(PaintEventArgs e){
        if(Framed){e.Graphics.Clear(Parent.BackColor);Studio.Box(e.Graphics,ClientRectangle,8,BackColor,Studio.Line);}
        base.OnPaint(e);
    }
}

public sealed class StudioListBox:ListBox {
    public Action<Graphics,Rectangle,int,bool> Row;
    public StudioListBox(){
        DrawMode=DrawMode.OwnerDrawFixed;BorderStyle=BorderStyle.None;IntegralHeight=false;BackColor=Studio.Surface;ForeColor=Studio.Ink;
        Font=Studio.Body;ItemHeight=32;Native.Dark(this);
    }
    protected override void OnDrawItem(DrawItemEventArgs e){
        if(e.Index<0 || e.Index>=Items.Count)return;
        bool on=e.Index==SelectedIndex;
        using(var buffer=new Bitmap(Math.Max(1,e.Bounds.Width),Math.Max(1,e.Bounds.Height)))
        using(var g=Graphics.FromImage(buffer)){
            var r=new Rectangle(0,0,buffer.Width,buffer.Height);
            g.Clear(BackColor);
            if(on)Studio.Box(g,new Rectangle(0,1,r.Width,r.Height-2),6,Studio.Selected,Focused?Studio.Border:Color.Empty);
            if(Row!=null)Row(g,r,e.Index,on);
            else Studio.Text(g,Studio.Tidy(GetItemText(Items[e.Index])),Font,new Rectangle(10,0,r.Width-14,r.Height),Studio.Ink);
            e.Graphics.DrawImageUnscaled(buffer,e.Bounds.Location);
        }
    }
    protected override void OnSelectedIndexChanged(EventArgs e){base.OnSelectedIndexChanged(e);Invalidate();}
    protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
    protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
}

public sealed class StudioList:ListView {
    readonly List<int> weights=new List<int>();
    public StudioList(){
        DoubleBuffered=true;View=View.Details;BorderStyle=BorderStyle.None;FullRowSelect=true;MultiSelect=false;HideSelection=false;
        HeaderStyle=ColumnHeaderStyle.Nonclickable;ShowItemToolTips=true;OwnerDraw=true;BackColor=Studio.Card;ForeColor=Studio.Ink;Font=Studio.Body;
        SmallImageList=new ImageList{ImageSize=new Size(1,32)};
        Native.Dark(this);
    }
    // Columns share the available width, so there is never an unpainted header gap.
    public void Column(string name,int weight){weights.Add(weight);Columns.Add(name,60);Spread();}
    public void Reset(){weights.Clear();Clear();}
    public void Spread(){
        if(Columns.Count==0 || weights.Count!=Columns.Count)return;
        int total=weights.Sum(),left=ClientSize.Width;
        if(left<80)return;
        for(int i=0;i<Columns.Count;i++){
            int w=i==Columns.Count-1?left:ClientSize.Width*weights[i]/total;
            if(Columns[i].Width!=w)Columns[i].Width=w;left-=w;
        }
    }
    protected override void OnResize(EventArgs e){base.OnResize(e);Spread();}
    protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);Spread();}
    protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e){
        using(var b=new SolidBrush(Studio.Card))e.Graphics.FillRectangle(b,e.Bounds);
        using(var p=new Pen(Studio.Line))e.Graphics.DrawLine(p,e.Bounds.X,e.Bounds.Bottom-1,e.Bounds.Right,e.Bounds.Bottom-1);
        Studio.Text(e.Graphics,e.Header.Text,Studio.Small,new Rectangle(e.Bounds.X+10,e.Bounds.Y,e.Bounds.Width-12,e.Bounds.Height),Studio.Muted);
    }
    protected override void OnDrawItem(DrawListViewItemEventArgs e){}
    protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e){
        var r=e.Bounds;if(e.ColumnIndex==0)r.Width=Columns[0].Width;
        using(var b=new SolidBrush(e.Item.Selected?Studio.Selected:Studio.Card))e.Graphics.FillRectangle(b,r);
        using(var p=new Pen(Studio.Line))e.Graphics.DrawLine(p,r.X,r.Bottom-1,r.Right,r.Bottom-1);
        string s=e.SubItem.Text;
        if(Studio.IsVerdict(s))Studio.Badge(e.Graphics,s,r.X+10,r.Y+r.Height/2);
        else Studio.Text(e.Graphics,s,Font,new Rectangle(r.X+10,r.Y,r.Width-14,r.Height-1),s=="UNVERIFIED"?Studio.Muted:e.Item.UseItemStyleForSubItems?e.Item.ForeColor:e.SubItem.ForeColor);
    }
}

internal sealed class MenuColors:ProfessionalColorTable {
    public override Color ToolStripDropDownBackground {get{return Studio.Card;}}
    public override Color ImageMarginGradientBegin {get{return Studio.Card;}}
    public override Color ImageMarginGradientMiddle {get{return Studio.Card;}}
    public override Color ImageMarginGradientEnd {get{return Studio.Card;}}
    public override Color MenuBorder {get{return Studio.Border;}}
    public override Color MenuItemBorder {get{return Studio.Hover;}}
    public override Color MenuItemSelected {get{return Studio.Hover;}}
    public override Color SeparatorDark {get{return Studio.Line;}}
    public override Color SeparatorLight {get{return Studio.Line;}}
}

public class StudioForm:Form {
    int footer;
    public StudioForm(){BackColor=Studio.Surface;ForeColor=Studio.Ink;Font=Studio.Body;DoubleBuffered=true;ResizeRedraw=true;ShowIcon=false;}
    protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);if(TopLevel)Native.Caption(this);}
    // Shared dialog footer: a hairline with right-aligned actions beneath it.
    internal void Footer(params Button[] actions){
        footer=ClientSize.Height-60;
        Studio.Actions(ClientSize.Width-24,footer+14,actions);
    }
    internal int FooterTop {get{return footer;}}
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        if(footer>0)using(var p=new Pen(Studio.Line))e.Graphics.DrawLine(p,0,footer,Width,footer);
    }
}
