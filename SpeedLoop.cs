using System;
using System.IO;
using System.Linq;
using System.Globalization;

public sealed class LoopTrial {
    public double[] Speed,Output;
    public double Error,Peak,FinalError,Limited;
}
public sealed class SpeedLoop {
    public double Gain=20,Tau=.24,Dt=.01,Target=900,Limit=85,Load=15;
    public int Delay=2;
    public double P=.045,I=.23,D=0;
    public bool Manual;
    public double Duty=40;
    public SpeedLoop Copy(){return (SpeedLoop)MemberwiseClone();}
    public void Use(MotorStudy study){
        if(study==null || study.Fit==null)throw new InvalidDataException("Analyze two independent recordings in Encoder analysis first.");
        var f=study.Fit;
        if(!(f.ValidationRmse<f.BaselineRmse))throw new InvalidDataException("Validation did not beat the hold baseline. Review the fit first.");
        Gain=f.Gain;Tau=f.TauMs/1000;
        Dt=(study.Training.Time[1]-study.Training.Time[0])/1000;
        Delay=(int)Math.Round(f.DelayMs/1000/Dt);
        Validate();
    }
    void Validate(){
        if(!(Gain>0 && Gain<=100000 && Dt>=.00001 && Dt<=1 && Tau>0 && Tau<=100 && Delay>=0 && Delay<=100 &&
             Target>0 && Target<=100000 && Load>=0 && Load<=100 && Limit>0 && Limit<=100 && Duty>=0 && Duty<=100 &&
             P>=0 && P<=100 && I>=0 && I<=1000 && D>=0 && D<=10))
            throw new InvalidDataException("Check controller ranges and positive motor gain. Supported sample period is 0.01 to 1000 ms.");
    }
    public LoopTrial Run(){
        Validate();
        int n=(int)Math.Min(12000,Math.Max(400,Math.Ceiling(20*(Tau/Dt+Delay))));
        var t=new LoopTrial{Speed=new double[n],Output=new double[n]};
        double a=Math.Exp(-Dt/Tau),sum=0,y=0,prior=0;
        for(int k=0;k<n;k++){
            double error=Target-y;
            double raw=Manual?Duty:P*error+sum-D*(y-prior)/Dt;
            double u=Math.Max(0,Math.Min(Limit,raw));
            if(raw!=u)t.Limited++;
            if(!Manual && ((raw<Limit && error>0)||(raw>0 && error<0)))
                sum=Math.Max(-Limit,Math.Min(Limit,sum+I*Dt*error));
            t.Speed[k]=y;t.Output[k]=u;
            t.Error+=Math.Abs(error)*Dt;t.Peak=Math.Max(t.Peak,y);
            prior=y;
            double input=k<Delay?0:t.Output[k-Delay];
            y=a*y+(1-a)*Gain*(input-(k>=n/2?Load:0));
        }
        t.FinalError=Target-t.Speed[n-1];t.Limited/=n;return t;
    }
    public SpeedLoop Suggest(){
        Validate();
        SpeedLoop best=null;double score=double.MaxValue;
        foreach(double scale in new[]{.25,.5,1,2,4,8})
        foreach(double factor in new[]{.5,1,1.5}){
            var c=Copy();c.Manual=false;
            c.P=Math.Round(Math.Min(100,Tau/(Gain*(Math.Max(2*Dt,Tau*scale)+Delay*Dt))),6);
            c.I=Math.Round(Math.Min(1000,c.P*factor/Tau),6);c.D=0;
            var r=c.Run();
            double cost=r.Error+Math.Max(0,r.Peak-Target)*Tau*5+Math.Abs(r.FinalError)*Tau;
            if(cost<score){score=cost;best=c;}
        }
        return best;
    }
    public void Export(TextWriter writer){
        var t=Run();
        writer.WriteLine("time_s,target_rpm,speed_rpm,duty_pct,load_pct,kp,ki,kd,limit_pct,gain,tau_s,delay_samples,mode");
        for(int i=0;i<t.Speed.Length;i++)writer.WriteLine(string.Format(CultureInfo.InvariantCulture,
            "{0:R},{1:R},{2:R},{3:R},{4:R},{5:R},{6:R},{7:R},{8:R},{9:R},{10:R},{11},{12}",i*Dt,Target,t.Speed[i],t.Output[i],i>=t.Speed.Length/2?Load:0,P,I,D,Limit,Gain,Tau,Delay,Manual?"manual":"pid"));
    }
}
// Limit alarm with hysteresis. Each direction trips separately, so a reversal closes one event and opens the next.
public sealed class SpeedWatch {
    public bool High,Tripped,Cleared;
    public int Trips,Direction,ClearedDirection;
    public double Update(Recording.Frame first,Recording.Frame last,double counts,double threshold,double band){
        if(!(counts>0 && last.Ms>first.Ms && band>=0 && band<threshold))throw new ArgumentException("Check calibration, alarm and deadband.");
        double rpm=(last.Count-first.Count)*60000.0/counts/(last.Ms-first.Ms);
        Check(rpm,threshold,band);
        return rpm;
    }
    public void Check(double value,double threshold,double band){
        Cleared=High && value*Direction<threshold-band;
        if(Cleared){High=false;ClearedDirection=Direction;}
        Tripped=!High && Math.Abs(value)>=threshold;
        if(Tripped){High=true;Trips++;Direction=value<0?-1:1;}
    }
}
