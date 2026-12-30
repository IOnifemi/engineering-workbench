using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Net;
using System.Text.RegularExpressions;

public sealed class ReportProfile {
    public string Customer="",Company="",Prepared="",Number="",Edition="01",Classification="For review",
        Title="Factory acceptance test",Accent="#006C64",Logo="",Date="";
    public void Validate(){
        foreach(var s in new[]{Customer,Company,Prepared,Number,Edition,Classification,Title,Date})
            if(s==null || s.Length>120 || s.Any(char.IsControl))throw new InvalidDataException("Invalid report field.");
        if(String.IsNullOrWhiteSpace(Title) || Accent==null || !Regex.IsMatch(Accent,@"\A#[0-9A-Fa-f]{6}\z"))
            throw new InvalidDataException("Enter a report title and a six-digit hex colour.");
        if(Logo==null || Logo.Length>1400000)throw new InvalidDataException("Logo exceeds size limit.");
        if(Logo.Length>0)using(var img=Decode()){}
    }
    public Bitmap Decode(){
        using(var stream=new MemoryStream(Convert.FromBase64String(Logo)))
        using(var img=Image.FromStream(stream,true,true)){
            if(img.Width>4096 || img.Height>4096 || img.Width*img.Height>8000000 ||
                img.RawFormat.Guid!=System.Drawing.Imaging.ImageFormat.Png.Guid)
                throw new InvalidDataException("Use a PNG under 8 megapixels and 4096 pixels per side.");
            return new Bitmap(img);
        }
    }
    public string Serialize(){Validate();return new JavaScriptSerializer().Serialize(this);}
    public static ReportProfile Load(string json){
        var p=new JavaScriptSerializer().Deserialize<ReportProfile>(json);
        if(p==null)throw new InvalidDataException("Empty profile.");
        p.Validate();return p;
    }
    static string E(string s){return WebUtility.HtmlEncode(s);}
    public string Heading(bool brief){
        Validate();
        string mark=Logo.Length==0?"":"<img alt='Customer logo' style='max-width:155px;max-height:60px;' src='data:image/png;base64,"+Convert.ToBase64String(Convert.FromBase64String(Logo))+"'>";
        return "<header style='border-top:6px solid "+Accent+";padding:16px 0 8px'><div style='float:right'>"+mark+"</div>"+
            "<strong style='letter-spacing:1px'>"+(brief?"REVIEW SUMMARY":"VERIFICATION REPORT")+"</strong>"+
            "<h1 style='margin-top:10px;max-width:70%'>"+E(Title)+"</h1><div style='clear:both'></div>"+
            "<table><tr><th>Customer</th><td>"+E(Customer)+"</td><th>Document</th><td>"+E(Number)+"</td></tr>"+
            "<tr><th>Prepared by</th><td>"+E(Prepared)+"</td><th>Issue</th><td>"+E(Edition)+"</td></tr>"+
            "<tr><th>Organisation</th><td>"+E(Company)+"</td><th>Date</th><td>"+E(Date)+"</td></tr></table>"+
            "<p style='color:#475569'>"+E(Classification)+"</p></header>";
    }
}

public sealed class ReportDialog:Form {
    ReportProfile draft;
    readonly TextBox[] fields=new TextBox[9];
    readonly PictureBox logo;
    readonly Label preview,customer,reference,strip;
    readonly ComboBox type;
    public bool Brief {get{return type.SelectedIndex!=0;}}
    public bool Reduced {get{return type.SelectedIndex==2;}}
    public ReportProfile Profile {get{return draft;}}
    T Put<T>(T c,int x,int y,int w,int h)where T:Control{
        c.SetBounds(x,y,w,h);Controls.Add(c);return c;
    }
    Label Caption(string text,int x,int y,int w,int h,float size=10,bool bold=false){
        return Put(new Label{Text=text,UseMnemonic=false,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,
            Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular)},x,y,w,h);
    }
    Button Command(string text,int x,int y,int width,Action action,bool primary=false){
        var b=Put(new Button{Text=text},x,y,width,36);Studio.Style(b,primary);
        b.Click+=delegate{try{action();}catch(Exception ex){MessageBox.Show(this,ex.Message,"Report setup");}};
        return b;
    }
    public ReportDialog(ReportProfile original){
        Text="Report setup  |  Workbench";Font=new Font("Segoe UI",10);BackColor=Studio.Surface;ForeColor=Studio.Ink;
        StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.FixedDialog;
        MaximizeBox=MinimizeBox=false;ClientSize=new Size(900,586);
        Caption("Customer report",24,14,350,42,17,true);
        Command("Load profile",564,18,145,()=>ProfileFile(false));
        Command("Save profile",723,18,151,()=>ProfileFile(true));
        string[] labels={"Report title","Customer","Prepared by","Organisation","Document ID","Issue","Date","Classification","Accent colour"};
        for(int i=0;i<labels.Length;i++){
            int y=79+46*i;
            Caption(labels[i],24,y,130,29);
            fields[i]=Put(new TextBox{MaxLength=120,AccessibleName=labels[i]},159,y, i==8?138:277,28);
            fields[i].TextChanged+=delegate{UpdateHeader();};
        }
        Command("Choose",307,442,129,delegate{
            using(var d=new ColorDialog{FullOpen=true})if(d.ShowDialog(this)==DialogResult.OK)
                fields[8].Text=String.Format("#{0:X2}{1:X2}{2:X2}",d.Color.R,d.Color.G,d.Color.B);
        });
        Caption("Document type",473,76,390,26);
        type=Put(new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList},473,108,401,32);
        type.Items.AddRange(new[]{"Full report with evidence and history","Review summary with open issue count","Reduced disclosure - no customer or file names"});type.SelectedIndex=1;
        var heading=Caption("Header preview",473,154,380,28);
        type.SelectedIndexChanged+=delegate{
            heading.Text=Reduced?"Branding omitted. Rule ID and verdicts retained.":"Header preview";
            foreach(Control control in new Control[]{strip,logo,preview,customer,reference})control.Visible=!Reduced;
        };
        strip=Caption("",473,192,401,6);
        logo=Put(new PictureBox{SizeMode=PictureBoxSizeMode.Zoom,BackColor=Color.White},473,198,401,68);
        preview=Caption("",473,266,401,54,13,true);
        customer=Caption("",473,320,401,35);reference=Caption("",473,355,401,34,9);
        foreach(var l in new[]{preview,customer,reference}){l.BackColor=Color.White;l.Padding=new Padding(12,0,12,0);}
        Command("Choose PNG",473,401,172,delegate{
            using(var d=new OpenFileDialog{Filter="PNG logo|*.png"}){
                if(d.ShowDialog(this)!=DialogResult.OK)return;
                if(new FileInfo(d.FileName).Length>1048576)throw new InvalidDataException("Maximum logo size is 1 MiB.");
                var temp=new ReportProfile{Logo=Convert.ToBase64String(File.ReadAllBytes(d.FileName))};
                temp.Validate();draft.Logo=temp.Logo;RefreshLogo();
            }
        });
        Command("Remove logo",658,401,151,delegate{draft.Logo="";RefreshLogo();});
        Caption("Profiles contain header details and logo only.",473,445,401,34,9);
        Caption("Print the exported HTML to PDF using your local viewer.",24,520,432,40,9);
        CancelButton=Command("Cancel",478,521,106,()=>Close());
        Command("Apply",596,521,110,()=>Finish(DialogResult.Yes));
        Command("Export HTML",718,521,156,()=>Finish(DialogResult.OK),true);
        Fill(ReportProfile.Load(original.Serialize()));
    }
    void Finish(DialogResult result){Read();DialogResult=result;}
    void Read(){
        var f=fields.Select(t=>t.Text.Trim()).ToArray();
        draft.Title=f[0];draft.Customer=f[1];draft.Prepared=f[2];draft.Company=f[3];draft.Number=f[4];
        draft.Edition=f[5];draft.Date=f[6];draft.Classification=f[7];draft.Accent=f[8];draft.Validate();
    }
    void RefreshLogo(){
        var old=logo.Image;logo.Image=draft.Logo.Length==0?null:draft.Decode();if(old!=null)old.Dispose();
    }
    void Fill(ReportProfile p){
        draft=p;
        string[] f={p.Title,p.Customer,p.Prepared,p.Company,p.Number,p.Edition,p.Date,p.Classification,p.Accent};
        for(int i=0;i<f.Length;i++)fields[i].Text=f[i];
        RefreshLogo();UpdateHeader();
    }
    void UpdateHeader(){
        preview.Text=fields[0].Text;customer.Text=fields[1].Text;
        reference.Text=fields[4].Text+"     /     Issue "+fields[5].Text+"     /     "+fields[6].Text;
        strip.BackColor=Regex.IsMatch(fields[8].Text,@"\A#[0-9A-Fa-f]{6}\z")?ColorTranslator.FromHtml(fields[8].Text):Color.Firebrick;
    }
    void ProfileFile(bool save){
        using(FileDialog d=save?(FileDialog)new SaveFileDialog():new OpenFileDialog()){
            d.Filter="Workbench branding|*.ewbrand";
            if(d.ShowDialog(this)!=DialogResult.OK)return;
            if(save){
                if(!d.FileName.EndsWith(".ewbrand",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Use .ewbrand");
                Read();File.WriteAllText(d.FileName,draft.Serialize());
            }else{
                if(new FileInfo(d.FileName).Length>2000000)throw new InvalidDataException("Profile too large.");
                Fill(ReportProfile.Load(File.ReadAllText(d.FileName)));
            }
        }
    }
    protected override void Dispose(bool disposing){if(disposing && logo!=null && logo.Image!=null)logo.Image.Dispose();base.Dispose(disposing);}
}
