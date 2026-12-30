using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

// Offline DC motor identification from recorded encoder/duty captures.
public class Capture
{
    // One entry per sample interval: end time, mean speed over it, duty at its start.
    public double[] Time, Rpm, Duty;
    // SHA-256 of the raw file bytes.
    public string Hash;

    internal const int MinSamples = 32, MaxSamples = 100001;
    const int MaxBytes = 16 * 1024 * 1024;
    const long MaxCount = 9007199254740992L; // 2^53, exact in double
    const string Header = "time_ms,encoder_count,duty_pct";

    public static Capture Parse(byte[] bytes, double countsPerRev, int sign)
    {
        if (bytes == null) throw new ArgumentNullException("bytes");
        if (!Finite(countsPerRev) || countsPerRev <= 0)
            throw new ArgumentException("Counts per output shaft revolution must be a positive finite number.", "countsPerRev");
        if (sign != 1 && sign != -1) throw new ArgumentException("Encoder sign must be +1 or -1.", "sign");
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Capture file is larger than 16 MB.");

        string text;
        try { text = new UTF8Encoding(false, true).GetString(bytes); }
        catch (DecoderFallbackException) { throw new InvalidDataException("Capture file is not valid UTF-8 text."); }
        if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);

        string[] lines = text.Split('\n');
        int count = lines.Length;
        if (count > 0 && lines[count - 1].Length == 0) count--;
        if (count == 0 || lines[0].TrimEnd('\r') != Header)
            throw new InvalidDataException("First line must be exactly: " + Header);
        int n = count - 1;
        if (n < MinSamples || n > MaxSamples)
            throw new InvalidDataException("Capture needs " + MinSamples + " to " + MaxSamples + " samples; found " + n + ".");

        var time = new double[n];
        var counts = new long[n];
        var duty = new double[n];
        for (int i = 0; i < n; i++)
        {
            string[] f = lines[i + 1].TrimEnd('\r').Split(',');
            if (f.Length != 3) throw Row(i, "expected 3 comma-separated values");
            if (!Number(f[0], out time[i])) throw Row(i, "time_ms is not a finite number");
            if (!long.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out counts[i])
                || counts[i] > MaxCount || counts[i] < -MaxCount)
                throw Row(i, "encoder_count is not a whole number within range");
            if (!Number(f[2], out duty[i]) || duty[i] < -100 || duty[i] > 100)
                throw Row(i, "duty_pct must be a number from -100 to 100");
            if (i > 0 && !(time[i] > time[i - 1])) throw Row(i, "time_ms must increase");
        }

        double dt = (time[n - 1] - time[0]) / (n - 1);
        if (!Finite(dt) || dt <= 0) throw new InvalidDataException("Sample period is not usable.");
        for (int i = 1; i < n; i++)
            if (!SameStep(time[i] - time[i - 1], dt, time[i]))
                throw Row(i, "sample period is not fixed (missing, extra or jittered sample)");

        var capture = new Capture { Time = new double[n - 1], Rpm = new double[n - 1], Duty = new double[n - 1] };
        for (int i = 0; i < n - 1; i++)
        {
            capture.Time[i] = time[i + 1];
            capture.Rpm[i] = sign * (double)(counts[i + 1] - counts[i]) / countsPerRev * (60000.0 / dt);
            if (!Finite(capture.Rpm[i])) throw Row(i + 1, "speed is out of range");
            capture.Duty[i] = duty[i];
        }
        using (var sha = SHA256.Create())
            capture.Hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        return capture;
    }

    static InvalidDataException Row(int index, string problem)
    {
        return new InvalidDataException("Line " + (index + 2) + ": " + problem + ".");
    }

    static bool Number(string text, out double value)
    {
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && Finite(value);
    }

    internal static bool Finite(double v) { return !double.IsNaN(v) && !double.IsInfinity(v); }

    // Allows only decimal-to-binary rounding of the timestamps.
    internal static bool SameStep(double step, double dt, double time)
    {
        return Math.Abs(step - dt) <= dt * 1e-6 + Math.Abs(time) * 1e-15;
    }
}

// First-order plus delay model y[k] = a*y[k-1] + b*u[k-d], with no offset term.
public class MotorFit
{
    // Gain is rpm per duty percent.
    public double Gain, TauMs, DelayMs, ValidationRmse, BaselineRmse;
    // Free-run validation speed, aligned with validation.Time; element 0 is the observed seed.
    public double[] Predicted;

    const int MaxDelay = 8, GridPoints = 121, Refinements = 50;
    const double MinDutyRange = 1.0; // percentage points

    public static MotorFit Fit(Capture training, Capture validation)
    {
        double dt = Check(training, "Training");
        double validationDt = Check(validation, "Validation");
        if (Math.Abs(dt - validationDt) > 1e-6 * Math.Max(dt, validationDt))
            throw new ArgumentException("Training and validation must use the same sample period.");
        if (SameData(training, validation))
            throw new ArgumentException("Validation holds the same data as training; record a separate run.");

        double[] y = training.Rpm, u = training.Duty;
        int m = y.Length;
        // Only duty that every candidate delay can see counts as excitation.
        if (Range(u, m - MaxDelay) < MinDutyRange)
            throw new ArgumentException("Training duty has no excitation: it must change by at least 1 percent before the last " + MaxDelay + " samples.");
        if (Range(y, m) == 0) throw new ArgumentException("Training speed never changes; the motor cannot be identified.");
        if (Range(validation.Rpm, validation.Rpm.Length) == 0)
            throw new ArgumentException("Validation speed never changes; it cannot test the model.");

        // Search s = ln(dt/tau), from tau = the record length down to tau = dt/10.
        double low = Math.Log(1.0 / m), high = Math.Log(10.0), step = (high - low) / (GridPoints - 1);
        double bestError = double.PositiveInfinity, bestS = 0, bestB = 0;
        int bestDelay = -1;
        for (int d = 0; d <= MaxDelay; d++)
        {
            double b, error = double.PositiveInfinity;
            int at = -1;
            for (int i = 0; i < GridPoints; i++)
            {
                double e = Error(y, u, d, low + i * step, out b);
                if (e < error) { error = e; at = i; }
            }
            if (at < 0) continue;

            double left = low + Math.Max(0, at - 1) * step, right = low + Math.Min(GridPoints - 1, at + 1) * step;
            for (int i = 0; i < Refinements; i++)
            {
                double p = left + (right - left) / 3, q = right - (right - left) / 3;
                if (Error(y, u, d, p, out b) < Error(y, u, d, q, out b)) right = q; else left = p;
            }
            double s = (left + right) / 2;
            error = Error(y, u, d, s, out b);
            // A longer delay must be measurably better, so ties keep the shorter one.
            if (error < bestError * (1 - 1e-9)) { bestError = error; bestS = s; bestB = b; bestDelay = d; }
        }

        if (bestDelay < 0) throw new ArgumentException("Training data is degenerate; no model could be estimated.");
        if (bestS <= low + step * 1e-3)
            throw new ArgumentException("Time constant is longer than the training record; record a longer run with more duty changes.");
        if (bestS >= high - step * 1e-3)
            throw new ArgumentException("Time constant is too short to resolve at this sample period.");

        double a = Math.Exp(-Math.Exp(bestS));
        var fit = new MotorFit
        {
            Gain = bestB / (1 - a),
            TauMs = dt / Math.Exp(bestS),
            DelayMs = bestDelay * dt
        };
        if (!(a > 0 && a < 1) || !Capture.Finite(fit.Gain) || fit.Gain == 0 || bestError >= HoldError(y))
            throw new ArgumentException("Training data is degenerate; duty does not explain the measured speed.");

        double[] actual = validation.Rpm, input = validation.Duty;
        var predicted = new double[actual.Length];
        predicted[0] = actual[0];
        double sum = 0;
        for (int k = 1; k < actual.Length; k++)
        {
            predicted[k] = a * predicted[k - 1] + bestB * input[Math.Max(0, k - bestDelay)];
            double e = actual[k] - predicted[k];
            sum += e * e;
        }
        fit.Predicted = predicted;
        fit.ValidationRmse = Math.Sqrt(sum / (actual.Length - 1));
        fit.BaselineRmse = Math.Sqrt(HoldError(actual) / (actual.Length - 1));
        if (!Capture.Finite(fit.ValidationRmse) || !Capture.Finite(fit.BaselineRmse))
            throw new ArgumentException("Validation error is out of numeric range.");
        return fit;
    }

    // Training free-run squared error for one delay and pole, with the best b for them.
    static double Error(double[] y, double[] u, int d, double s, out double b)
    {
        double a = Math.Exp(-Math.Exp(s));
        double free = y[0], forced = 0, xx = 0, xr = 0, rr = 0;
        for (int k = 1; k < y.Length; k++)
        {
            free *= a;
            if (Math.Abs(free) < 1e-200) free = 0; // avoid slow denormals
            forced = a * forced + u[Math.Max(0, k - d)];
            if (Math.Abs(forced) < 1e-200) forced = 0;
            double r = y[k] - free;
            xx += forced * forced;
            xr += forced * r;
            rr += r * r;
        }
        b = xx > 0 ? xr / xx : 0;
        double error = xx > 0 ? Math.Max(0, rr - b * xr) : double.PositiveInfinity;
        return Capture.Finite(error) ? error : double.PositiveInfinity;
    }

    // Squared error of holding the first observed speed.
    static double HoldError(double[] y)
    {
        double sum = 0;
        for (int k = 1; k < y.Length; k++) sum += (y[k] - y[0]) * (y[k] - y[0]);
        return sum;
    }

    static double Range(double[] values, int count)
    {
        double min = values[0], max = values[0];
        for (int i = 1; i < count; i++)
        {
            min = Math.Min(min, values[i]);
            max = Math.Max(max, values[i]);
        }
        return max - min;
    }

    // Captures are mutable, so check them again and return the sample period.
    static double Check(Capture c, string name)
    {
        if (c == null) throw new ArgumentNullException(name.ToLowerInvariant());
        if (c.Time == null || c.Rpm == null || c.Duty == null
            || c.Rpm.Length != c.Time.Length || c.Duty.Length != c.Time.Length
            || c.Time.Length < Capture.MinSamples - 1 || c.Time.Length > Capture.MaxSamples - 1)
            throw new ArgumentException(name + " capture arrays are missing or have invalid lengths.");
        int m = c.Time.Length;
        double dt = (c.Time[m - 1] - c.Time[0]) / (m - 1);
        if (!Capture.Finite(dt) || dt <= 0) throw new ArgumentException(name + " capture has an invalid sample period.");
        for (int i = 0; i < m; i++)
        {
            if (!Capture.Finite(c.Time[i]) || !Capture.Finite(c.Rpm[i]) || !(c.Duty[i] >= -100 && c.Duty[i] <= 100)
                || (i > 0 && !Capture.SameStep(c.Time[i] - c.Time[i - 1], dt, c.Time[i])))
                throw new ArgumentException(name + " capture has invalid values at interval " + i + ".");
        }
        return dt;
    }

    // Compares values, so reformatting, shifted time or shifted count origin do not hide a duplicate.
    static bool SameData(Capture x, Capture y)
    {
        if (x.Rpm.Length != y.Rpm.Length) return false;
        for (int i = 0; i < x.Rpm.Length; i++)
            if (Math.Abs(x.Rpm[i] - y.Rpm[i]) > 1e-6 * Math.Max(1, Math.Abs(x.Rpm[i]))
                || Math.Abs(x.Duty[i] - y.Duty[i]) > 1e-9)
                return false;
        return true;
    }
}
