using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Globalization;

public sealed class SignalMap {
    public static readonly string[] Keys={"time_ms","ready","start","target_rpm","measured_rpm","duty_pct"};
    public static readonly string[][] Options={
        new[]{"ms","s","us","ISO 8601 (offset)"},new[]{"Active high","Active low"},new[]{"Active high","Active low"},
        new[]{"rpm","rad/s","rev/s"},new[]{"rpm","rad/s","rev/s"},new[]{"%","Fraction"}};
    public string Separator;
    public bool DecimalComma;
    public string[] Tags;
    public int[] Modes;
    static readonly CultureInfo C=CultureInfo.InvariantCulture;
    public static string[] Lines(byte[] raw){
        if(raw.Length>1048576)throw new InvalidDataException("Maximum recording size is 1 MiB.");
        var text=new UTF8Encoding(false,true).GetString(raw).TrimStart('\uFEFF').Replace("\r\n","\n").Replace('\r','\n');
        return text.TrimEnd('\n').Split('\n');
    }
    public static string[] Fields(string line,string separator,int row){
        if(separator!="," && separator!=";" && separator!="\t" && separator!="|")throw new FormatException("Choose a supported delimiter.");
        var result=new List<string>();int i=0;
        while(true){
            var s=new StringBuilder();
            if(i<line.Length && line[i]=='"'){
                i++;
                while(true){
                    if(i==line.Length)throw new FormatException("Unclosed quote on row "+row+".");
                    char ch=line[i++];
                    if(ch!='"'){s.Append(ch);continue;}
                    if(i==line.Length || line[i]!='"')break;
                    i++;s.Append('"');
                }
            }else{
                while(i<line.Length && line[i]!=separator[0] && line[i]!='"')s.Append(line[i++]);
            }
            result.Add(s.ToString().Trim());
            if(i==line.Length)break;
            if(line[i++]!=separator[0])throw new FormatException("Unexpected quote or delimiter on row "+row+".");
        }
        return result.ToArray();
    }
    public static string[] Header(string line,string sep){
        var h=Fields(line,sep,1);
        if(h.Length<6 || h.Length>512 || h.Any(x=>x.Length==0 || x.Length>160) || h.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=h.Length)
            throw new FormatException("Expected 6-512 unique column names in the first row. Check the delimiter.");
        return h;
    }
    public string Describe(){
        return "Delimiter "+(Separator=="\t"?"tab":Separator)+" / decimal "+(DecimalComma?"comma":"point")+" / "+
            string.Join(" · ",Keys.Select((k,i)=>k+" ← "+Tags[i]+" ("+Options[i][Modes[i]]+")"));
    }
    public byte[] Normalize(byte[] raw){
        var lines=Lines(raw);
        var header=Header(lines[0],Separator);
        if(Tags==null || Tags.Length!=6 || Tags.Distinct().Count()!=6 || Modes==null || Modes.Length!=6)
            throw new FormatException("Choose a distinct source column for each signal.");
        var indexes=Tags.Select(x=>Array.IndexOf(header,x)).ToArray();
        for(int i=0;i<6;i++)if(indexes[i]<0 || Modes[i]<0 || Modes[i]>=Options[i].Length)
            throw new FormatException("Invalid column or conversion for "+Keys[i]+".");
        var output=new StringBuilder(string.Join(",",Keys));
        DateTimeOffset origin=default(DateTimeOffset);
        for(int row=1;row<lines.Length;row++){
            var f=Fields(lines[row],Separator,row+1);
            if(f.Length!=header.Length)throw new FormatException("Row "+(row+1)+" has "+f.Length+" fields. Expected "+header.Length+".");
            output.Append('\n');
            for(int i=0;i<6;i++){
                if(i>0)output.Append(',');
                string s=f[indexes[i]];
                int mode=Modes[i];
                string error="Row "+(row+1)+", "+Tags[i]+": expected "+Options[i][mode]+".";
                if(i==1 || i==2){
                    bool flag;
                    switch(s.ToUpperInvariant()){
                        case "1":case "TRUE":case "ON":flag=true;break;
                        case "0":case "FALSE":case "OFF":flag=false;break;
                        default:throw new FormatException("Row "+(row+1)+", "+Tags[i]+": expected 0/1, TRUE/FALSE or ON/OFF.");
                    }
                    output.Append(flag^(mode==1)?"1":"0");continue;
                }
                double value;
                if(i==0 && mode==3){
                    DateTimeOffset stamp;
                    if(!DateTimeOffset.TryParseExact(s,new[]{"yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz","yyyy-MM-dd'T'HH:mm:sszzz","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'","yyyy-MM-dd'T'HH:mm:ss'Z'"},C,DateTimeStyles.AssumeUniversal,out stamp))
                        throw new FormatException(error);
                    if(row==1)origin=stamp;
                    value=(stamp-origin).TotalMilliseconds;
                }else{
                    if(s.Contains(DecimalComma?".":","))throw new FormatException(error+" Check decimal separator.");
                    if(!double.TryParse(s.Replace(',','.'),NumberStyles.Float,C,out value))throw new FormatException(error);
                    if(i==0)value*=mode==1?1000:mode==2?.001:1;
                    if(i==3 || i==4)value*=mode==1?30/Math.PI:mode==2?60:1;
                    if(i==5 && mode==1)value*=100;
                }
                if(Double.IsInfinity(value)||Double.IsNaN(value))throw new FormatException(error);
                output.Append(value.ToString("R",C));
            }
        }
        return Encoding.UTF8.GetBytes(output.ToString());
    }
}

public sealed class MappingDialog:Form {
    ComboBox delimiter,decimalMark;
    ComboBox[] tags=new ComboBox[6],units=new ComboBox[6];
    string[] separators={",",";","\t","|"};
    Label status;
    Button accept;
    ListView preview;
    byte[] raw;
    string first;
    Criteria rule;
    public SignalMap Mapping;
    T Add<T>(T control,int x,int y,int w,int h) where T:Control{
        control.SetBounds(x,y,w,h);Controls.Add(control);return control;
    }
    ComboBox SelectFrom(string[] values,int x,int y,int width){
        var c=Add(new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,DropDownWidth=Math.Max(220,width)},x,y,width,30);
        c.Items.AddRange(values);if(values.Length>0)c.SelectedIndex=0;
        c.SelectedIndexChanged+=delegate{ResetPreview();};return c;
    }
    void LabelAt(string text,int x,int y,int width){
        Add(new Label{Text=text,ForeColor=Studio.Muted,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,UseMnemonic=false},x,y,width,27);
    }
    public MappingDialog(byte[] bytes,string file,Criteria criteria,SignalMap prior){
        raw=bytes;first=SignalMap.Lines(bytes)[0];rule=criteria;
        Text="Signal mapping  |  Workbench";ClientSize=new Size(974,544);BackColor=Studio.Surface;
        Font=new Font("Segoe UI",10);ForeColor=Studio.Ink;StartPosition=FormStartPosition.CenterParent;
        FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=MinimizeBox=false;
        Add(new Label{Text="Map recording signals",Font=new Font("Segoe UI",16,FontStyle.Bold)},22,16,460,40);
        LabelAt(file+"    /    "+rule.Label(),24,58,450);
        LabelAt("Delimiter",506,12,180);LabelAt("Decimal separator",739,12,210);
        delimiter=SelectFrom(new[]{"Comma","Semicolon","Tab","Pipe"},506,43,212);
        decimalMark=SelectFrom(new[]{"Point","Comma"},739,43,209);
        LabelAt("Signal",24,109,120);LabelAt("Source column",142,109,180);LabelAt("Interpretation",342,109,155);
        string[] names={"Time","Ready","Start","Target speed","Actual speed","Duty"};
        for(int i=0;i<6;i++){
            int y=147+43*i;LabelAt(names[i],24,y,115);
            tags[i]=SelectFrom(new string[0],142,y,188);
            units[i]=SelectFrom(SignalMap.Options[i],342,y,151);
        }
        LabelAt("Converted samples   /   First 10 rows",507,109,438);
        preview=Add(new ListView{View=View.Details,HeaderStyle=ColumnHeaderStyle.Nonclickable,FullRowSelect=true},507,147,441,245);
        foreach(string h in new[]{"ms","Ready","Start","Set rpm","rpm","Duty %"})preview.Columns.Add(h,70);
        status=Add(new Label{ForeColor=Studio.Muted,UseMnemonic=false},24,415,923,62);
        var cancel=Add(new Button{Text="Cancel",DialogResult=DialogResult.Cancel},535,483,110,38);
        var check=Add(new Button{Text="Preview"},657,483,126,38);
        accept=Add(new Button{Text="Import run",DialogResult=DialogResult.OK},795,483,153,38);
        Studio.Style(cancel);Studio.Style(check);Studio.Style(accept,true);CancelButton=cancel;
        check.Click+=delegate{Check();};
        foreach(var sep in separators){
            try{SignalMap.Header(first,sep);delimiter.SelectedIndex=Array.IndexOf(separators,sep);break;}
            catch(FormatException){}
        }
        Populate(prior);
        delimiter.SelectedIndexChanged+=delegate{Populate(null);};
    }
    void ResetPreview(){
        if(accept==null)return;
        Mapping=null;preview.Items.Clear();accept.Enabled=false;status.ForeColor=Studio.Muted;
        status.Text="Confirm each source and unit, then preview. Extra columns are ignored. The review requires a 100 ms sample grid.";
    }
    void Populate(SignalMap prior){
        ResetPreview();
        foreach(var c in tags)c.Items.Clear();
        try{
            string separator=separators[delimiter.SelectedIndex];
            var h=SignalMap.Header(first,separator);
            bool reuse=prior!=null && prior.Separator==separator && prior.Tags.All(t=>h.Contains(t));
            decimalMark.SelectedIndex=reuse && prior.DecimalComma?1:0;
            for(int i=0;i<6;i++){
                tags[i].Items.AddRange(h);
                tags[i].SelectedIndex=Array.IndexOf(h,reuse?prior.Tags[i]:SignalMap.Keys[i]);
                units[i].SelectedIndex=reuse?prior.Modes[i]:0;
            }
            if(reuse)status.Text="Matched the previous recording's mapping. Verify units and polarity before previewing.";
        }catch(Exception ex){status.Text=ex.Message;status.ForeColor=Color.Firebrick;}
    }
    public void Check(){
        ResetPreview();
        try{
            var map=new SignalMap{Separator=separators[delimiter.SelectedIndex],DecimalComma=decimalMark.SelectedIndex==1,
                Tags=tags.Select(c=>c.SelectedItem as string).ToArray(),Modes=units.Select(c=>c.SelectedIndex).ToArray()};
            var r=Run.Evaluate(raw,rule,default(System.Threading.CancellationToken),map);
            foreach(var a in r.Samples.Take(10))preview.Items.Add(new ListViewItem(new[]{a.Time.ToString("G6"),a.Ready?"1":"0",a.Start?"1":"0",a.Target.ToString("G5"),a.Measured.ToString("G5"),a.Duty.ToString("G5")}));
            int gaps=r.Samples.Skip(1).Where((a,i)=>a.Time-r.Samples[i].Time>100.000001).Count();
            status.Text=String.Format("{0} samples    /    {1} gaps    /    Ready: {2}    /    Speed: {3}",r.Samples.Count,gaps,r.Sequence.Verdict,r.Tracking.Verdict);
            Mapping=map;accept.Enabled=true;
        }catch(Exception ex){status.Text=ex.Message;status.ForeColor=Color.Firebrick;}
    }
}
