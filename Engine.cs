using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

// Time is in ms, Target and Measured in rpm, Duty in percent.
// Row is the 1-based line number in the source file (the header is line 1).
public class Sample
{
    public double Time, Target, Measured, Duty;
    public bool Ready, Start;
    public int Row;
}

// Index is a zero-based position in Run.Samples.
public class Check
{
    public string Verdict, Reason;
    public int Index;
}

public class Run
{
    public List<Sample> Samples;
    public Check Sequence, Tracking;
    public string Hash;
    public byte[] Source;
    public SignalMap Mapping;

    public Criteria Rule {get;private set;}
    const double PeriodMs=100;
    double DeadlineMs {get{return Rule.Deadline;}}
    double DwellMs {get{return Rule.Dwell;}}
    double BandPercent {get{return (double)Rule.Band;}}
    const double TimeToleranceMs = 1e-6;

    const string Pass = "PASS", Fail = "FAIL", Inconclusive = "INCONCLUSIVE";

    static readonly string[] Columns = { "time_ms", "ready", "start", "target_rpm", "measured_rpm", "duty_pct" };

    // Throws FormatException for invalid content; file access errors pass through.
    public static Run Load(string path)
    {
        return FromBytes(File.ReadAllBytes(path));
    }

    public static Run FromBytes(byte[] bytes, System.Threading.CancellationToken token=default(System.Threading.CancellationToken))
    {
        return Evaluate(bytes,Criteria.Default(),token);
    }

    public static Run Evaluate(byte[] bytes,Criteria rule,System.Threading.CancellationToken token=default(System.Threading.CancellationToken),SignalMap map=null){
        rule.Validate();
        Run run = new Run { Source = bytes, Rule=rule };
        using (SHA256 sha = SHA256.Create())
            run.Hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        run.Mapping=map;
        run.Samples = Parse(map==null?bytes:map.Normalize(bytes),token);
        int start = FindStart(run.Samples);
        run.Sequence = run.CheckSequence(run.Samples, start);
        run.Tracking = run.CheckTracking(run.Samples, start);
        return run;
    }

    static List<Sample> Parse(byte[] bytes, System.Threading.CancellationToken token)
    {
        string text;
        try { text = new UTF8Encoding(false, true).GetString(bytes); }
        catch (DecoderFallbackException) { throw new FormatException("File is not valid UTF-8 text."); }
        if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);

        string[] lines = text.Split('\n');
        int count = lines.Length;
        if (count > 0 && lines[count - 1].Length == 0) count--;
        for (int i = 0; i < count; i++)
            if (lines[i].EndsWith("\r", StringComparison.Ordinal)) lines[i] = lines[i].Substring(0, lines[i].Length - 1);
        if (count == 0) throw new FormatException("File is empty; expected a header row.");

        string[] header = lines[0].Split(',');
        int[] map = new int[Columns.Length];
        for (int c = 0; c < map.Length; c++) map[c] = -1;
        for (int h = 0; h < header.Length; h++)
        {
            int c = Array.IndexOf(Columns, header[h]);
            if (c < 0) throw Error(1, "unknown column '" + header[h] + "'; expected " + string.Join(", ", Columns) + ".");
            if (map[c] >= 0) throw Error(1, "duplicate column '" + header[h] + "'.");
            map[c] = h;
        }
        for (int c = 0; c < map.Length; c++)
            if (map[c] < 0) throw Error(1, "missing column '" + Columns[c] + "'.");

        List<Sample> samples = new List<Sample>(count - 1);
        for (int i = 1; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            int row = i + 1;
            string[] f = lines[i].Split(',');
            if (f.Length != header.Length)
                throw Error(row, "expected " + header.Length + " fields, found " + f.Length + ".");

            Sample s = new Sample();
            s.Row = row;
            s.Time = Number(f, map, 0, row);
            s.Ready = Flag(f, map, 1, row);
            s.Start = Flag(f, map, 2, row);
            s.Target = Number(f, map, 3, row);
            s.Measured = Number(f, map, 4, row);
            s.Duty = Number(f, map, 5, row);
            if (s.Duty < -100 || s.Duty > 100) throw Error(row, "duty_pct must be between -100 and 100.");
            if (samples.Count > 0 && s.Time <= samples[samples.Count - 1].Time)
                throw Error(row, "time_ms must strictly increase (duplicate or decreasing timestamp).");
            if (samples.Count > 0)
            {
                double delta = s.Time - samples[samples.Count-1].Time;
                if (delta < PeriodMs - TimeToleranceMs || Math.Abs(delta - Math.Round(delta / PeriodMs) * PeriodMs) > TimeToleranceMs)
                    throw Error(row, "expected a 100 ms sample interval or a whole number of missed samples.");
            }
            if (Math.Abs(s.Time) > 1e15 || Math.Abs(s.Measured) > 1e12 || Math.Abs(s.Target) > 1e12)
                throw Error(row, "time or speed outside supported plot range.");
            samples.Add(s);
        }
        if (samples.Count == 0) throw new FormatException("File has a header but no samples.");
        return samples;
    }

    static double Number(string[] fields, int[] map, int column, int row)
    {
        string text = fields[map[column]];
        NumberStyles style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;
        double value;
        if (!double.TryParse(text, style, CultureInfo.InvariantCulture, out value)
            || double.IsNaN(value) || double.IsInfinity(value))
            throw Error(row, Columns[column] + " must be a finite number with '.' as decimal point, found '" + text + "'.");
        return value;
    }

    static bool Flag(string[] fields, int[] map, int column, int row)
    {
        string text = fields[map[column]];
        if (text == "1") return true;
        if (text == "0") return false;
        throw Error(row, Columns[column] + " must be 0 or 1, found '" + text + "'.");
    }

    static FormatException Error(int row, string message)
    {
        return new FormatException("Row " + row + ": " + message);
    }

    static int FindStart(List<Sample> s)
    {
        if (s[0].Start) throw Error(s[0].Row, "start is already high in the first sample, so its rising edge was not recorded.");
        int start = -1;
        for (int i = 1; i < s.Count; i++)
        {
            if (!s[i].Start || s[i - 1].Start) continue;
            if (start >= 0) throw Error(s[i].Row, "second rising start edge; exactly one is allowed.");
            start = i;
        }
        if (start < 0) throw new FormatException("No rising start edge found.");

        double target = s[start].Target;
        if (target <= 0) throw Error(s[start].Row, "target_rpm must be positive from the start edge.");
        for (int i = start + 1; i < s.Count; i++)
            if (s[i].Target != target) throw Error(s[i].Row, "target_rpm must stay constant after the start edge.");
        return start;
    }

    // True when samples are missing between i - 1 and i.
    static bool GapBefore(List<Sample> s, int i)
    {
        return i > 0 && s[i].Time - s[i - 1].Time > PeriodMs + TimeToleranceMs;
    }

    Check CheckSequence(List<Sample> s, int start)
    {
        if (GapBefore(s, start))
            return Result(Inconclusive, "Samples are missing before the start edge, so ready at the edge is unknown.", start);
        if (!s[start].Ready)
            return Result(Fail, "Ready was low at the start edge.", start);
        if (!s[start - 1].Ready)
            return Result(Inconclusive, "Ready and start rose in the same sample, so their order is unknown.", start);
        for(int offset=2;offset<=Rule.ReadyLead/100;offset++){
            int i=start-offset;
            if(i<0 || GapBefore(s,i+1))return Result(Inconclusive,"Insufficient continuous pre-start data.",start);
            if(!s[i].Ready)return Result(Fail,"Ready was low during the required lead time.",i);
        }
        return Result(Pass, Rule.Sequence()+".", start);
    }

    Check CheckTracking(List<Sample> s, int start)
    {
        double target = s[start].Target;
        double tolerance = target * (BandPercent / 100);
        // With a gap before the start sample, the real edge may be earlier than observed.
        double earliestStart = GapBefore(s, start) ? s[start - 1].Time + PeriodMs : s[start].Time;
        double sureDeadline = earliestStart + DeadlineMs + TimeToleranceMs;
        double lastDeadline = s[start].Time + DeadlineMs + TimeToleranceMs;

        int entry = -1;                 // start of the current observed in-band interval
        int exit = -1;                  // first exit following an entry made in time
        int gap = -1;                   // first sample following missing data
        bool possible = false;          // could missing data hide a qualifying interval?
        double first = earliestStart;   // earliest possible entry since the last observed out-of-band sample

        for (int i = start; i < s.Count; i++)
        {
            if (GapBefore(s, i))
            {
                if (gap < 0) gap = i;
                entry = -1;
            }
            if (Math.Abs(s[i].Measured - target) <= tolerance)
            {
                if (entry < 0) entry = i;
                if (s[entry].Time <= sureDeadline && s[i].Time - s[entry].Time >= DwellMs - TimeToleranceMs)
                    return Result(Pass, "Entered the band by the deadline and held it for the required dwell.", entry);
            }
            else
            {
                double last = GapBefore(s, i) ? s[i].Time - PeriodMs : (i > 0 ? s[i - 1].Time : s[i].Time);
                possible |= CanQualify(first, last, lastDeadline);
                if (entry >= 0 && exit < 0 && s[entry].Time <= lastDeadline) exit = i;
                entry = -1;
                bool nextObserved = i + 1 < s.Count && !GapBefore(s, i + 1);
                first = nextObserved ? s[i + 1].Time : s[i].Time + PeriodMs;
            }
        }
        // Anything can follow the end of the recording.
        possible |= CanQualify(first, double.PositiveInfinity, lastDeadline);

        if (possible)
        {
            if (gap >= 0)
                return Result(Inconclusive, "Missing samples prevent confirming or ruling out entry and dwell.", gap);
            return Result(Inconclusive, "Recording ends before entry and dwell can be confirmed or ruled out.", s.Count - 1);
        }
        if (exit >= 0)
            return Result(Fail, "Left the band before completing the required dwell, with no other qualifying interval.", exit);

        int late = start;
        while (late < s.Count - 1 && s[late].Time < s[start].Time + DeadlineMs - TimeToleranceMs) late++;
        return Result(Fail, "No qualifying interval began by the deadline.", late);
    }

    bool CanQualify(double first, double last, double deadline)
    {
        return first <= deadline && last - first >= DwellMs - TimeToleranceMs;
    }

    static Check Result(string verdict, string reason, int index)
    {
        Check check = new Check();
        check.Verdict = verdict;
        check.Reason = reason;
        check.Index = index;
        return check;
    }
}
