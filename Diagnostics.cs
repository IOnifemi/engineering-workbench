using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

public enum EndReason {None,Complete,FrameLimit,Stopped,Disconnected,Fault}
public enum LinkState {Waiting,Healthy,Stale,Recovered,Complete,FrameLimit,Stopped,Disconnected,Fault}

public sealed class MonitorSettings {
    public double Counts=12000,High=1600,Band=50,DutyHigh=90,DutyBand=5,StaleMs=500;
    public MonitorSettings Copy(){return (MonitorSettings)MemberwiseClone();}
    public bool Same(MonitorSettings o){
        return Counts==o.Counts && High==o.High && Band==o.Band && DutyHigh==o.DutyHigh && DutyBand==o.DutyBand && StaleMs==o.StaleMs;
    }
    public void Validate(){
        if(!(Counts>0 && Counts<=1e9))throw new InvalidDataException("Counts per revolution must be positive.");
        if(!(High>0 && High<=1e9 && Band>=0 && Band<High))throw new InvalidDataException("The speed deadband must be below the speed limit.");
        if(!(DutyHigh>0 && DutyHigh<=100 && DutyBand>=0 && DutyBand<DutyHigh))throw new InvalidDataException("The duty deadband must be below the duty limit.");
        if(!(StaleMs>=50 && StaleMs<=60000))throw new InvalidDataException("The stale limit must be 50 to 60000 ms.");
    }
    public string Describe(){
        return String.Format(CultureInfo.InvariantCulture,"{0} counts/rev, speed {1} rpm (deadband {2}), duty {3}% (deadband {4}), stale after {5} ms",Counts,High,Band,DutyHigh,DutyBand,StaleMs);
    }
}

public sealed class MonitorEvent {
    // Revision 0 marks capture events that do not depend on the settings.
    public int Id,Revision,Index=-1;
    public string Kind,Direction="",Unit="",Detail="";
    public double HostMs;
    public double? DeviceMs,Value,Limit,Deadband;
    public long? Sequence;
}

// One complete pass over the recording under one set of settings.
public sealed class Evaluation {
    public int Number,Samples,AppliedAfter,StaleEpisodes;
    public double AppliedMs;
    public MonitorSettings Settings;
    public readonly SpeedWatch Speed=new SpeedWatch(),Duty=new SpeedWatch();
    internal List<double> Rpm=new List<double>();
    internal bool GapOpen;
    internal double? ResumedAt;
    internal double LastGap;
}

// Evaluates every received frame once per settings revision. Results depend only on the frames, their
// host receipt times and the settings, never on how often or from which page the display refreshes.
public sealed class CaptureMonitor {
    public const string Schema="EWB-MON-1";
    public const double RecoveryMs=2000;
    public const int MaxRevisions=20;
    readonly Recording source;
    readonly List<Recording.Frame> rows=new List<Recording.Frame>();
    readonly List<MonitorEvent> events=new List<MonitorEvent>();
    readonly List<Evaluation> revisions=new List<Evaluation>();
    static readonly CultureInfo C=CultureInfo.InvariantCulture;
    double now,endedAt,longestGap;
    long longestAfter;
    EndReason end;
    string endDetail="";
    bool started;
    public readonly string Name,Kind;
    public CaptureMonitor(Recording recording,MonitorSettings settings,string name,string kind){
        settings.Validate();source=recording;Name=name;Kind=kind;
        revisions.Add(new Evaluation{Number=1,Settings=settings.Copy()});
    }
    public Evaluation Active {get{return revisions[revisions.Count-1];}}
    public int Revisions {get{return revisions.Count;}}
    public int Count {get{return rows.Count;}}
    public int EventCount {get{return events.Count;}}
    // True when the journal holds more than routine start, stop and settings entries.
    public bool Notable {get{return events.Any(e=>e.Revision>0) || end==EndReason.Disconnected || end==EndReason.Fault;}}
    public bool Ended {get{return end!=EndReason.None;}}
    public Recording.Frame Frame(int i){return rows[i];}
    public double Rpm(int i){return Active.Rpm[i];}
    public double NowMs {get{return Ended?endedAt:now;}}
    // Host time since the last sample was received. Null before the first sample.
    public double? AgeMs {get{return rows.Count==0?(double?)null:Math.Max(0,NowMs-rows[rows.Count-1].Host);}}
    public bool Live {get{return State==LinkState.Healthy || State==LinkState.Recovered;}}
    public LinkState State {
        get{
            switch(end){
                case EndReason.Complete:return LinkState.Complete;
                case EndReason.FrameLimit:return LinkState.FrameLimit;
                case EndReason.Stopped:return LinkState.Stopped;
                case EndReason.Disconnected:return LinkState.Disconnected;
                case EndReason.Fault:return LinkState.Fault;
            }
            var a=Active;
            if(a.GapOpen)return LinkState.Stale;
            if(rows.Count==0)return LinkState.Waiting;
            return a.ResumedAt.HasValue && now-a.ResumedAt.Value<RecoveryMs?LinkState.Recovered:LinkState.Healthy;
        }
    }
    public string Headline {
        get{
            switch(State){
                case LinkState.Complete:return "REPLAY COMPLETE";
                case LinkState.FrameLimit:return "FRAME LIMIT";
                default:return State.ToString().ToUpperInvariant();
            }
        }
    }
    public string Explain {
        get{
            switch(State){
                case LinkState.Waiting:return "No sample received yet.";
                case LinkState.Healthy:return "Samples are arriving within "+Active.Settings.StaleMs.ToString("0")+" ms.";
                case LinkState.Stale:return rows.Count==0?"No sample received for "+Seconds(now)+".":"No new sample for "+Seconds(AgeMs.Value)+". Readings are the last received values.";
                case LinkState.Recovered:return "Samples resumed after a "+Seconds(Active.LastGap)+" gap.";
                case LinkState.Complete:return "End of the recording. Readings are historical.";
                case LinkState.FrameLimit:return "Capture is full. Readings are historical.";
                case LinkState.Stopped:return "Stopped by the operator. Readings are historical.";
                default:return endDetail+" Readings are historical.";
            }
        }
    }
    public static string Seconds(double ms){return ms<1000?ms.ToString("0")+" ms":(ms/1000).ToString("0.0")+" s";}

    // Takes in everything received since the last call and updates the stale state.
    public void Advance(){
        var batch=source.Read(rows.Count);
        if(!batch.Started)return;
        if(!started){started=true;Log(new MonitorEvent{Kind="Capture started",Detail=Name});}
        now=batch.Now;
        foreach(var f in batch.Rows){
            double gap=f.Host-(rows.Count==0?0:rows[rows.Count-1].Host);
            if(rows.Count>0 && gap>longestGap){longestGap=gap;longestAfter=rows[rows.Count-1].Seq;}
            rows.Add(f);
        }
        if(batch.End!=EndReason.None && end==EndReason.None){end=batch.End;endedAt=batch.EndedAt;endDetail=batch.EndDetail;Evaluate();LogEnd();}
        else Evaluate();
    }
    // Starts a new revision over the whole recording. Events from earlier revisions are kept.
    public bool Apply(MonitorSettings settings){
        settings.Validate();
        Advance();
        if(settings.Same(Active.Settings))return false;
        if(revisions.Count==MaxRevisions)throw new InvalidOperationException("This recording already has "+MaxRevisions+" settings revisions. Export the evidence, then start a new capture to change limits again.");
        // The operator can change settings after the capture ends, so this uses the running clock.
        double at=started?source.Read(rows.Count).Now:0;
        Active.Rpm=null;
        revisions.Add(new Evaluation{Number=revisions.Count+1,Settings=settings.Copy(),AppliedMs=at,AppliedAfter=rows.Count});
        Log(new MonitorEvent{Kind="Settings applied",HostMs=at,Detail="Revision "+Active.Number+": "+settings.Describe()});
        Evaluate();
        return true;
    }
    void Evaluate(){
        var a=Active;var s=a.Settings;
        while(a.Samples<rows.Count){
            int i=a.Samples;var f=rows[i];
            double last=i==0?0:rows[i-1].Host,gap=f.Host-last;
            if(!a.GapOpen && gap>s.StaleMs)OpenGap(a,i-1,last);
            if(a.GapOpen){
                a.GapOpen=false;a.ResumedAt=f.Host;a.LastGap=gap;
                Log(At(f,i,new MonitorEvent{Revision=a.Number,Kind="Data resumed",Value=gap,Unit="ms",Limit=s.StaleMs,Detail="After a "+Seconds(gap)+" gap"}));
            }
            double rpm=Double.NaN;
            if(i>0){
                rpm=a.Speed.Update(rows[i-1],f,s.Counts,s.High,s.Band);
                Alarm(a,a.Speed,"Speed",f,i,rpm,"rpm",s.High,s.Band);
            }
            a.Duty.Check(f.Duty,s.DutyHigh,s.DutyBand);
            Alarm(a,a.Duty,"Duty",f,i,f.Duty,"%",s.DutyHigh,s.DutyBand);
            a.Rpm.Add(rpm);a.Samples++;
        }
        double since=rows.Count==0?0:rows[rows.Count-1].Host;
        if(!a.GapOpen && started && NowMs-since>s.StaleMs)OpenGap(a,rows.Count-1,since);
    }
    void OpenGap(Evaluation a,int index,double last){
        a.GapOpen=true;a.StaleEpisodes++;
        var e=new MonitorEvent{Revision=a.Number,Kind="Data stale",Value=a.Settings.StaleMs,Unit="ms",Limit=a.Settings.StaleMs,Detail=index<0?"No first sample in time":"No new sample in time"};
        if(index>=0)At(rows[index],index,e);
        e.HostMs=last+a.Settings.StaleMs;Log(e);
    }
    void Alarm(Evaluation a,SpeedWatch w,string name,Recording.Frame f,int i,double value,string unit,double limit,double band){
        if(w.Cleared)Log(At(f,i,new MonitorEvent{Revision=a.Number,Kind=name+" cleared",Direction=Way(w.ClearedDirection),Value=value,Unit=unit,Limit=limit,Deadband=band,Detail="Below "+(limit-band).ToString("G7",C)+(unit=="%"?"%":" "+unit)}));
        if(w.Tripped)Log(At(f,i,new MonitorEvent{Revision=a.Number,Kind=name+" high",Direction=Way(w.Direction),Value=value,Unit=unit,Limit=limit,Deadband=band,Detail="At or above "+limit.ToString("G7",C)+(unit=="%"?"%":" "+unit)}));
    }
    static string Way(int d){return d<0?"Reverse":"Forward";}
    static MonitorEvent At(Recording.Frame f,int i,MonitorEvent e){e.HostMs=f.Host;e.DeviceMs=f.Ms;e.Sequence=f.Seq;e.Index=i;return e;}
    void Log(MonitorEvent e){e.Id=events.Count+1;events.Add(e);}
    void LogEnd(){
        string kind=end==EndReason.Complete?"Replay complete":end==EndReason.FrameLimit?"Frame limit":end==EndReason.Stopped?"Capture stopped":end==EndReason.Disconnected?"Signal lost":"Capture fault";
        var e=new MonitorEvent{Kind=kind,Detail=endDetail};
        if(rows.Count>0)At(rows[rows.Count-1],rows.Count-1,e);
        e.HostMs=endedAt;Log(e);
    }
    // In host time order. The short form holds capture events and the active revision.
    public MonitorEvent[] Journal(bool all){
        int active=Active.Number;
        return events.Where(e=>all || e.Revision==0 || e.Revision==active).OrderBy(e=>e.HostMs).ThenBy(e=>e.Id).ToArray();
    }
    public DateTime Utc(double hostMs){return source.StartedUtc.AddTicks((long)(hostMs*TimeSpan.TicksPerMillisecond));}
    static string Stamp(DateTime t){return t.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'",C);}

    double Interval {get{return rows.Count<2?0:rows[1].Ms-rows[0].Ms;}}
    double DeviceSpan {get{return rows.Count==0?0:rows[rows.Count-1].Ms-rows[0].Ms;}}
    double HostSpan {get{return rows.Count==0?0:rows[rows.Count-1].Host-rows[0].Host;}}
    // A limit at or below the sample interval would report every sample as stale.
    public bool StaleLimitTooShort {get{return rows.Count>1 && Active.Settings.StaleMs<=Interval;}}
    public List<string[]> Facts(){
        var list=new List<string[]>();
        Action<string,string,string> add=(a,b,c)=>list.Add(new[]{a,b,c});
        add("Source",Name,Kind);
        add("Started",started?Stamp(Utc(0)):"Not started","Host wall clock at start, UTC");
        add("Samples evaluated",Active.Samples.ToString("N0"),"Every accepted frame, revision "+Active.Number);
        if(rows.Count>1){
            add("Sample interval",Interval.ToString("G6")+" ms","Device timestamps");
            add("Device time covered",Seconds(DeviceSpan),"First to last device timestamp");
            add("Receipt time covered",Seconds(HostSpan),"First to last sample, host monotonic clock");
            add("Receipt minus device",(HostSpan-DeviceSpan).ToString("+0.0;-0.0;0.0")+" ms","Accumulated delay and clock difference");
            add("Mean receipt rate",HostSpan>0?((rows.Count-1)*1000/HostSpan).ToString("0.0")+" samples/s":"Not available","Host monotonic clock");
            add("Longest receipt gap",Seconds(longestGap),"After sequence "+longestAfter);
        }
        add("Stale episodes",Active.StaleEpisodes.ToString(),"More than "+Active.Settings.StaleMs.ToString("0")+" ms without a sample");
        add("Settings",revisions.Count+(revisions.Count==1?" revision":" revisions"),Active.Settings.Describe());
        return list;
    }

    public void WriteJournal(TextWriter w){
        w.WriteLine("event_id,settings_revision,superseded,utc,host_elapsed_ms,device_time_ms,sequence,event,direction,value,unit,limit,deadband,detail,source,source_type,counts_per_rev");
        foreach(var e in Journal(true)){
            var s=e.Revision==0?null:revisions[e.Revision-1].Settings;
            w.WriteLine(String.Join(",",new[]{e.Id.ToString(C),e.Revision==0?"":e.Revision.ToString(C),e.Revision==0 || e.Revision==Active.Number?"0":"1",Stamp(Utc(e.HostMs)),
                Text(e.HostMs),Text(e.DeviceMs),e.Sequence.HasValue?e.Sequence.Value.ToString(C):"",e.Kind,e.Direction,Text(e.Value),e.Unit,Text(e.Limit),Text(e.Deadband),
                e.Detail,Name,Kind,s==null?"":Text(s.Counts)}.Select(Quote)));
        }
    }
    static string Text(double? v){return v.HasValue?v.Value.ToString("R",C):"";}
    static string Quote(string s){return s.IndexOfAny(new[]{',','"','\r','\n'})<0?s:"\""+s.Replace("\"","\"\"")+"\"";}

    // Self-contained evidence. It states the units and clock behind every number, and embeds all samples.
    public string Evidence(){
        var csv=new StringWriter(C){NewLine="\r\n"};
        Recording.Write(csv,rows,false);
        string hash;
        using(var sha=SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(csv.ToString()))).Replace("-","");
        var info=(AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(typeof(CaptureMonitor).Assembly,typeof(AssemblyInformationalVersionAttribute));
        var active=Active;
        return new JavaScriptSerializer{MaxJsonLength=int.MaxValue}.Serialize(new {
            schema=Schema,product="Engineering Workbench",version=info.InformationalVersion,exported_utc=Stamp(DateTime.UtcNow),
            scope="Read-only diagnostic record. Not a protective function, calibration certificate or signed record.",
            source=new {name=Name,type=Kind,samples=rows.Count,encoder_csv_sha256=hash},
            capture=new {
                started_utc=started?Stamp(Utc(0)):null,finished=Ended,state=State.ToString(),detail=endDetail,
                host_elapsed_ms=NowMs,sample_interval_device_ms=Interval,device_span_ms=DeviceSpan,host_span_ms=HostSpan,
                longest_host_gap_ms=longestGap
            },
            timebase=new {
                device_time_ms="Timestamp supplied by the device or recording. Used for speed.",
                host_elapsed_ms="Monotonic host clock from capture start, taken when a complete sample was received. Used for data age and stale events.",
                utc="Host wall clock at capture start plus host_elapsed_ms. Not synchronized to the device."
            },
            units=new {speed="rpm",duty="percent, signed",encoder_count="cumulative counts, signed",time="ms"},
            method=new {
                speed="Mean over each interval from adjacent counts and device timestamps, assigned to the later sample",
                alarm="Trips when magnitude is at or above the limit. Clears below limit minus deadband, or on reversal",
                stale="Host time since the last sample exceeds the stale limit"
            },
            settings=revisions.Select(r=>new {
                revision=r.Number,active=r==active,applied_host_ms=r.AppliedMs,applied_after_samples=r.AppliedAfter,evaluated_samples=r.Samples,
                counts_per_output_rev=r.Settings.Counts,speed_limit_rpm=r.Settings.High,speed_deadband_rpm=r.Settings.Band,
                duty_limit_pct=r.Settings.DutyHigh,duty_deadband_pct=r.Settings.DutyBand,stale_limit_ms=r.Settings.StaleMs,
                speed_trips=r.Speed.Trips,duty_trips=r.Duty.Trips,stale_episodes=r.StaleEpisodes,
                speed_high_at_last_sample=r.Speed.High,duty_high_at_last_sample=r.Duty.High
            }).ToArray(),
            events=Journal(true).Select(e=>new {
                id=e.Id,settings_revision=e.Revision==0?(int?)null:e.Revision,utc=Stamp(Utc(e.HostMs)),host_elapsed_ms=e.HostMs,device_time_ms=e.DeviceMs,sequence=e.Sequence,
                kind=e.Kind,direction=e.Direction,value=e.Value,unit=e.Unit,limit=e.Limit,deadband=e.Deadband,detail=e.Detail
            }).ToArray(),
            sample_columns=new[]{"sequence","device_time_ms","host_elapsed_ms","encoder_count","duty_pct","speed_rpm"},
            samples=rows.Select((f,i)=>new object[]{f.Seq,f.Ms,f.Host,f.Count,f.Duty,i==0?null:(object)active.Rpm[i]}).ToArray()
        });
    }
}

// Deterministic synthetic stream for trying the monitor without hardware. The plant matches the encoder
// fixtures: 18 rpm per percent duty, 180 ms lag, 12000 counts per revolution and a 20 ms sample interval.
public sealed class DemoSource:ILineSource {
    public sealed class Step {public double DueMs;public string Line;}
    public const double PauseMs=1600;
    const int PauseAt=300;
    // Due times include the pause. The lost-signal version ends at the pause with a null line.
    public static IEnumerable<Step> Steps(bool loss){
        double pole=Math.Exp(-20.0/180),rpm=0,count=0;
        for(int i=0;i<=550;i++){
            double due=i*20+(i>PauseAt?PauseMs:0);
            if(loss && i>PauseAt){yield return new Step{DueMs=due};yield break;}
            int duty=Duty(i);
            yield return new Step{DueMs=due,Line=String.Format(CultureInfo.InvariantCulture,"{0},{1},{2},{3}",i,i*20,(long)Math.Round(count),duty)};
            rpm=pole*rpm+(1-pole)*18*duty;
            count+=rpm*12000*20/60000;
        }
    }
    static int Duty(int i){return i<25?0:i<150?50:i<225?94:i<350?50:i<425?-92:40;}
    readonly IEnumerator<Step> steps;
    readonly Stopwatch clock=new Stopwatch();
    public DemoSource(bool loss){steps=Steps(loss).GetEnumerator();}
    public string Next(CancellationToken token){
        token.ThrowIfCancellationRequested();
        if(!steps.MoveNext())return null;
        clock.Start();
        double left;
        while((left=steps.Current.DueMs-clock.Elapsed.TotalMilliseconds)>0)
            if(token.WaitHandle.WaitOne((int)Math.Ceiling(left)))break;
        token.ThrowIfCancellationRequested();
        if(steps.Current.Line==null)throw new IOException("Synthetic signal loss.");
        return steps.Current.Line;
    }
    public void Dispose(){steps.Dispose();}
}
