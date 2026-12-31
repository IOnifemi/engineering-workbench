using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

// API
//   project.Register.Assets / Requirements / Documents : editable lists.
//   project.Register.Validate() : throws InvalidDataException on the first problem.
//   project.Register.ToCsv(project) : validates, then returns the requirement-by-run matrix.
//     Save it with new UTF8Encoding(true) so spreadsheet programs detect UTF-8.
// Ids and references compare without regard to case. An empty Parent marks a top-level requirement.
// The project test series covers one explicitly assigned asset.
public sealed partial class ReviewProject {
    public Registers Register=new Registers();
}

public class AssetRow {
    public string Id {get;set;}
    public string Name {get;set;}
    public string Type {get;set;}
    public string Location {get;set;}
    public AssetRow(){Id=Name=Type=Location="";}
}

public class RequirementRow {
    public string Id {get;set;}
    public string Parent {get;set;}
    public string Title {get;set;}
    public string Asset {get;set;}
    public string Check {get;set;}      // "Start", "Speed" or "Manual"
    public string Revision {get;set;}
    public RequirementRow(){Id=Parent=Title=Asset=Revision="";Check="Manual";}
}

public class DocumentRow {
    public string Id {get;set;}
    public string Title {get;set;}
    public string Revision {get;set;}
    public string Asset {get;set;}
    public string Reference {get;set;}  // Recorded text only; never opened or resolved.
    public DocumentRow(){Id=Title=Revision=Asset=Reference="";}
}

public class Registers {
    const int MaxAssets=200,MaxRequirements=500,MaxDocuments=500;
    const int IdLength=64,RevisionLength=32,TextLength=200,ReferenceLength=500;

    public List<AssetRow> Assets=new List<AssetRow>();
    public List<RequirementRow> Requirements=new List<RequirementRow>();
    public List<DocumentRow> Documents=new List<DocumentRow>();

    public string TestAsset="";
    public Check Evidence(RequirementRow q,Run run){
        if(!String.Equals(TestAsset,q.Asset,StringComparison.OrdinalIgnoreCase))return null;
        return q.Check=="Start"?run.Sequence:q.Check=="Speed"?run.Tracking:null;
    }

    public void Validate(){
        Count(Assets,MaxAssets,"assets");
        Count(Requirements,MaxRequirements,"requirements");
        Count(Documents,MaxDocuments,"documents");

        var assets=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var a in Assets){
            Key(a.Id,IdLength,"Asset id");
            Field(a.Name,TextLength,true,"Asset name");
            Field(a.Type,TextLength,false,"Asset type");
            Field(a.Location,TextLength,false,"Asset location");
            if(!assets.Add(a.Id))Fail("Duplicate asset id: "+a.Id);
        }

        if(TestAsset==null || (TestAsset.Length!=0 && !assets.Contains(TestAsset)))Fail("Reassign the asset under test before removing it.");
        var parents=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var r in Requirements){
            Key(r.Id,IdLength,"Requirement id");
            Field(r.Parent,IdLength,false,"Requirement parent");
            Field(r.Title,TextLength,true,"Requirement title");
            Key(r.Asset,IdLength,"Requirement asset");
            Key(r.Revision,RevisionLength,"Requirement revision");
            if(r.Check!="Start" && r.Check!="Speed" && r.Check!="Manual")Fail("Requirement "+r.Id+": check must be Start, Speed or Manual.");
            if(!assets.Contains(r.Asset))Fail("Requirement "+r.Id+": unknown asset "+r.Asset);
            if(parents.ContainsKey(r.Id))Fail("Duplicate requirement id: "+r.Id);
            parents.Add(r.Id,r.Parent);
        }
        foreach(var r in Requirements)
            if(r.Parent.Length>0 && !parents.ContainsKey(r.Parent))Fail("Requirement "+r.Id+": unknown parent "+r.Parent);
        foreach(var r in Requirements){
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for(string id=r.Id;id.Length>0;id=parents[id])
                if(!seen.Add(id))Fail("Requirement parent cycle at "+id);
        }

        // Fields cannot contain line breaks, so '\n' separates the two key parts unambiguously.
        var documents=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var d in Documents){
            Key(d.Id,IdLength,"Document id");
            Field(d.Title,TextLength,true,"Document title");
            Key(d.Revision,RevisionLength,"Document revision");
            Key(d.Asset,IdLength,"Document asset");
            Field(d.Reference,ReferenceLength,false,"Document reference",true);
            if(!assets.Contains(d.Asset))Fail("Document "+d.Id+": unknown asset "+d.Asset);
            if(!documents.Add(d.Id+"\n"+d.Revision))Fail("Duplicate document id and revision: "+d.Id+" / "+d.Revision);
        }
    }

    public string ToCsv(ReviewProject project){
        if(project==null)throw new ArgumentNullException("project");
        Validate();
        if(project.Runs.Count!=project.Items.Count)Fail("Project runs and recordings do not match.");
        var csv=new StringBuilder();
        Line(csv,"Requirement","Requirement revision","Parent","Title","Asset","Check",
            "Run","Recording","Verdict","Source row","SHA-256","Criteria revision");
        foreach(var q in Requirements){
            // A requirement stays visible even when nothing has been recorded.
            if(project.Runs.Count==0)
                Line(csv,q.Id,q.Revision,q.Parent,q.Title,q.Asset,q.Check,"","","UNVERIFIED","","","");
            for(int i=0;i<project.Runs.Count;i++){
                var run=project.Runs[i];
                var check=Evidence(q,run);
                Line(csv,q.Id,q.Revision,q.Parent,q.Title,q.Asset,q.Check,
                    (i+1).ToString(CultureInfo.InvariantCulture),project.Items[i].Name,
                    check==null?"UNVERIFIED":check.Verdict,
                    check==null?"":run.Samples[check.Index].Row.ToString(CultureInfo.InvariantCulture),
                    run.Hash,
                    check==null?"":run.Rule.Label());
            }
        }
        return csv.ToString();
    }

    static void Fail(string message){throw new InvalidDataException(message);}

    static void Count<T>(List<T> rows,int limit,string name) where T:class{
        if(rows==null || rows.Count>limit || rows.Any(x=>x==null))
            Fail("The "+name+" register is missing, has empty rows or exceeds "+limit+" rows.");
    }

    // Required value without surrounding spaces, so look-alike ids cannot evade duplicate checks.
    static void Key(string value,int limit,string name){
        Field(value,limit,true,name);
        if(value!=value.Trim())Fail(name+" cannot begin or end with spaces.");
    }

    static void Field(string value,int limit,bool required,string name,bool multiline=false){
        if(value==null || value.Length>limit || (required && String.IsNullOrWhiteSpace(value)))
            Fail(name+(required?" is required, up to ":" cannot be null or exceed ")+limit+" characters.");
        for(int i=0;i<value.Length;i++){
            char c=value[i];
            if(Char.IsSurrogatePair(value,i)){i++;continue;}
            if(Char.IsSurrogate(c) || (Char.IsControl(c) && !(multiline && (c=='\r' || c=='\n' || c=='\t'))))
                Fail(name+" contains an unsupported character.");
        }
    }

    static void Line(StringBuilder csv,params string[] cells){
        csv.Append(String.Join(",",cells.Select(Cell).ToArray())).Append("\r\n");
    }

    // Quote every cell and prefix formula-like text with an apostrophe.
    static string Cell(string value){
        string s=value??"";
        string start=s.TrimStart();
        if((start.Length>0 && "=+-@\uFF1D\uFF0B\uFF0D\uFF20".IndexOf(start[0])>=0) ||
           (s.Length>0 && (s[0]=='\t' || s[0]=='\r' || s[0]=='\n')))s="'"+s;
        return "\""+s.Replace("\"","\"\"")+"\"";
    }
}
