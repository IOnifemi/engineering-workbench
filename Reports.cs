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

public sealed class ReportDialog:StudioForm {
    ReportProfile draft;
    readonly TextBox[] fields=new TextBox[9];
    readonly PictureBox logo;
    readonly Label preview,customer,reference,strip;
    readonly StudioDrop type;
    public bool Brief {get{return type.SelectedIndex!=0;}}
    public bool Reduced {get{return type.SelectedIndex==2;}}
    public ReportProfile Profile {get{return draft;}}
    T Put<T>(T c,int x,int y,int w,int h)where T:Control{
        c.SetBounds(x,y,w,h);Controls.Add(c);return c;
    }
    Label Caption(string text,int x,int y,int w,int h,Font font,Color color){
        return Put(new Label{Text=text,UseMnemonic=false,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,Font=font,ForeColor=color},x,y,w,h);
    }
    StudioButton Command(string text,int x,int y,int width,Action action,bool primary=false){
        var b=Put(new StudioButton{Text=text,Kind=primary?ButtonKind.Primary:ButtonKind.Secondary},x,y,width,32);
        b.Click+=delegate{try{action();}catch(Exception ex){Studio.Tell(this,ex.Message,"Check the report details");}};
        return b;
    }
    public ReportDialog(ReportProfile original){
        Text="Create report";StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.FixedDialog;
        MaximizeBox=MinimizeBox=false;ShowInTaskbar=false;ClientSize=new Size(900,578);
        Caption("Create report",24,16,350,28,Studio.Heading,Studio.Ink);
        Caption("Header details are saved with the project.",24,44,420,20,Studio.Small,Studio.Muted);
        var load=Command("Load profile",0,0,0,()=>ProfileFile(false));
        var store=Command("Save profile",0,0,0,()=>ProfileFile(true));
        Studio.Actions(876,22,load,store);
        string[] labels={"Report title","Customer","Prepared by","Organisation","Document ID","Issue","Date","Classification","Accent colour"};
        for(int i=0;i<labels.Length;i++){
            int y=88+44*i;
            Caption(labels[i],24,y,120,32,Studio.Body,Studio.Muted);
            fields[i]=Studio.Field(this,new TextBox{MaxLength=120,AccessibleName=labels[i]},148,y,i==8?196:292);
            fields[i].TextChanged+=delegate{UpdateHeader();};
        }
        Command("Choose",352,440,88,delegate{
            using(var d=new ColorDialog{FullOpen=true})if(d.ShowDialog(this)==DialogResult.OK)
                fields[8].Text=String.Format("#{0:X2}{1:X2}{2:X2}",d.Color.R,d.Color.G,d.Color.B);
        });
        Caption("Document type",472,84,390,20,Studio.Small,Studio.Muted);
        type=Put(new StudioDrop{AccessibleName="Document type"},472,108,404,32);
        type.Items.AddRange(new[]{"Full report with evidence and history","Review summary with open issue count","Reduced disclosure, no customer or file names"});type.SelectedIndex=1;
        var heading=Caption("Header preview",472,158,400,20,Studio.Small,Studio.Muted);
        type.SelectedIndexChanged+=delegate{
            heading.Text=Reduced?"Branding omitted. Rule ID and verdicts are kept.":"Header preview";
            foreach(Control control in new Control[]{strip,logo,preview,customer,reference})control.Visible=!Reduced;
        };
        var ink=Color.FromArgb(24,32,44);
        strip=Caption("",472,184,404,6,Studio.Small,ink);
        logo=Put(new PictureBox{SizeMode=PictureBoxSizeMode.Zoom,BackColor=Color.White},472,190,404,68);
        preview=Caption("",472,258,404,46,Studio.Heading,ink);
        customer=Caption("",472,304,404,30,Studio.Body,ink);reference=Caption("",472,334,404,40,Studio.Small,Color.FromArgb(84,94,110));
        foreach(var l in new[]{preview,customer,reference}){l.BackColor=Color.White;l.Padding=new Padding(16,0,16,0);}
        var pick=Command("Choose logo",472,390,0,delegate{
            using(var d=new OpenFileDialog{Filter="PNG logo|*.png"}){
                if(d.ShowDialog(this)!=DialogResult.OK)return;
                if(new FileInfo(d.FileName).Length>1048576)throw new InvalidDataException("Maximum logo size is 1 MiB.");
                var temp=new ReportProfile{Logo=Convert.ToBase64String(File.ReadAllBytes(d.FileName))};
                temp.Validate();draft.Logo=temp.Logo;RefreshLogo();
            }
        });
        pick.Width=pick.Fit();
        var drop=Command("Remove logo",480+pick.Width,390,0,delegate{draft.Logo="";RefreshLogo();});drop.Width=drop.Fit();
        Caption("PNG up to 1 MiB. Profiles hold header details and logo only.",472,430,404,20,Studio.Small,Studio.Muted);
        var cancel=Command("Cancel",0,0,0,()=>Close());CancelButton=cancel;
        Footer(cancel,Command("Save details",0,0,0,()=>Finish(DialogResult.Yes)),Command("Export HTML",0,0,0,()=>Finish(DialogResult.OK),true));
        Caption("Print the exported HTML to PDF with your local viewer.",24,FooterTop+14,420,32,Studio.Small,Studio.Muted);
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
        reference.Text=Studio.Join(fields[4].Text,fields[5].Text==""?"":"Issue "+fields[5].Text,fields[6].Text);
        strip.BackColor=Regex.IsMatch(fields[8].Text,@"\A#[0-9A-Fa-f]{6}\z")?ColorTranslator.FromHtml(fields[8].Text):Studio.Red;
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
