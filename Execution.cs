using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Web.Script.Serialization;

public class ProcedureStep {
    public string Instruction,Expected,Mode;
    public bool Same(ProcedureStep s){return Instruction==s.Instruction && Expected==s.Expected && Mode==s.Mode;}
}
public class Procedure {
    public string Name,Asset;
    public int Revision;
    public List<ProcedureStep> Steps=new List<ProcedureStep>();
    public override string ToString(){return Name+"   /   Rev "+Revision;}
}
public class Observation {
    public string Result="",Note="";
}
public class Execution {
    public int Plan,CriteriaRevision;
    public string Hash,Operator,Time;
    public List<Observation> Observations=new List<Observation>();
    [ScriptIgnore] public string[] Results,Details;
    public string Outcome(){return Results.Contains("FAIL")?"FAIL":Results.Contains("INCONCLUSIVE")?"INCONCLUSIVE":"PASS";}
}
public sealed partial class ReviewProject {
    public List<Procedure> Procedures=new List<Procedure>();
    public List<Execution> Executions=new List<Execution>();
    static void Require(bool condition,string reason){if(!condition)throw new InvalidDataException(reason);}
    static bool Filled(string text,int max){return !String.IsNullOrWhiteSpace(text) && text.Length<=max && !text.Any(Char.IsControl);}
    public void CheckAssets(Registers reg){
        Require(Procedures.All(p=>reg.Assets.Any(a=>a.Id==p.Asset)),"A procedure references this asset. Keep its original ID.");
    }
    public void AddProcedure(Procedure plan){
        Require(plan!=null && Filled(plan.Name,60) && plan.Name==plan.Name.Trim() && Procedures.Count<100,"Enter a procedure name (60 characters maximum). Limit 100 revisions per project.");
        Require(plan.Revision==1+Procedures.Count(p=>String.Equals(p.Name,plan.Name,StringComparison.OrdinalIgnoreCase)),"This procedure name already exists. Revise the latest version.");
        Require(plan.Steps!=null && plan.Steps.Count>=1 && plan.Steps.Count<=32,"Include 1 to 32 steps.");
        foreach(var s in plan.Steps){
            Require(s!=null && Filled(s.Instruction,140) && Filled(s.Expected,140),"Each step needs an instruction and expectation of up to 140 characters.");
            Require(s.Mode=="Manual" || s.Mode=="Start" || s.Mode=="Speed","Choose a method for every step.");
        }
        Require(Register.Assets.Any(a=>a.Id==plan.Asset),"Select an existing asset.");
        Procedures.Add(plan);
    }
    public Execution Record(int plan,int run,string person,List<Observation> entries){
        Require(String.Equals(Register.TestAsset,Procedures[plan].Asset,StringComparison.OrdinalIgnoreCase),"Assign this asset in Projects > Overview before execution.");
        var e=new Execution{Plan=plan,Hash=Runs[run].Hash,Operator=person,Time=DateTime.UtcNow.ToString("o"),CriteriaRevision=Rule.Revision,Observations=entries};
        EvaluateExecution(e,Runs[run]);
        Executions.Add(e);
        try{Serialize();}catch{Executions.Remove(e);throw;}
        return e;
    }
    void EvaluateExecution(Execution e,Run run){
        DateTime time;
        Require(Executions.Count<200 && Filled(e.Operator,80) && DateTime.TryParseExact(e.Time,"o",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.RoundtripKind,out time) && time.Kind==DateTimeKind.Utc,"Operator and UTC timestamp required. Limit 200 executions.");
        Require(e.Plan>=0 && e.Plan<Procedures.Count && e.Observations!=null,"Invalid procedure reference.");
        var steps=Procedures[e.Plan].Steps;
        Require(e.Observations.Count==steps.Count,"Complete every step.");
        e.Results=new string[steps.Count];e.Details=new string[steps.Count];
        for(int i=0;i<steps.Count;i++){
            var s=steps[i];var o=e.Observations[i];
            Require(o!=null,"Missing observation.");
            if(s.Mode=="Manual"){
                Require(Filled(o.Note,500) && new[]{"PASS","FAIL","INCONCLUSIVE"}.Contains(o.Result),"Step "+(i+1)+" needs a result and evidence (up to 500 characters).");
                e.Results[i]=o.Result;e.Details[i]=o.Note;
            }else{
                Require(o.Note=="" && o.Result=="","Automatic results cannot be overridden.");
                var c=s.Mode=="Start"?run.Sequence:run.Tracking;
                e.Results[i]=c.Verdict;e.Details[i]="Row "+run.Samples[c.Index].Row+"   /   "+c.Reason;
            }
        }
    }
    void RestoreTests(ReviewProject source){
        Require(source.Procedures!=null && source.Executions!=null && source.Executions.Count<=200,"Invalid test library.");
        foreach(var p in source.Procedures)AddProcedure(p);
        foreach(var group in source.Executions.GroupBy(e=>e==null?null:e.Hash)){
            var r=Runs.SingleOrDefault(x=>x.Hash==group.Key);
            Require(r!=null,"Test recording missing.");
            foreach(var batch in group.GroupBy(e=>e.CriteriaRevision)){
                Require(batch.Key>0 && batch.Key<=Rule.Revision,"Unknown test criteria.");
                var evidence=batch.Key==Rule.Revision?r:Run.Evaluate(r.Source,History[batch.Key-1].Rule,default(System.Threading.CancellationToken),r.Mapping);
                foreach(var e in batch)EvaluateExecution(e,evidence);
            }
        }
        Executions=source.Executions;
    }
    public string Comparison(Execution current,int step){
        var p=Procedures[current.Plan];
        var prev=Executions.TakeWhile(e=>e!=current).LastOrDefault(e=>Procedures[e.Plan].Name==p.Name && Procedures[e.Plan].Asset==p.Asset);
        if(prev==null)return "Baseline";
        var old=Procedures[prev.Plan].Steps;
        if(step>=old.Count || !old[step].Same(p.Steps[step]))return "Changed step";
        string a=prev.Results[step],b=current.Results[step];
        if(a==b)return "Unchanged";
        return a=="PASS" && b=="FAIL"?"Regression":a+" → "+b;
    }
}
