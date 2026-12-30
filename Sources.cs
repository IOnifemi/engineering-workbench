using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Text;
using System.Threading;

// Construct, read and dispose a source on the same worker thread.
public interface ILineSource : IDisposable
{
    // Returns the next "seq,time_ms,encoder_count,duty_pct" line, or null at end of input.
    // Throws OperationCanceledException when the token is cancelled.
    string Next(CancellationToken token);
}

public class ReplaySource : ILineSource
{
    const string Header = "time_ms,encoder_count,duty_pct";

    readonly StreamReader reader;
    readonly Stopwatch clock = new Stopwatch();
    long seq;
    double first, previous;

    public ReplaySource(string path)
    {
        reader = new StreamReader(path);
        try
        {
            if (reader.ReadLine() != Header)
                throw new InvalidDataException("Replay header must be exactly " + Header);
        }
        catch
        {
            reader.Dispose();
            throw;
        }
    }

    public string Next(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string line = reader.ReadLine();
        if (line == null) return null;

        int comma = line.IndexOf(',');
        double time;
        if (comma < 0 ||
            !double.TryParse(line.Substring(0, comma), NumberStyles.Float, CultureInfo.InvariantCulture, out time) ||
            double.IsNaN(time) || double.IsInfinity(time))
            throw new InvalidDataException("Replay row " + (seq + 2) + " has no finite time_ms.");

        if (seq == 0)
        {
            first = time;
            clock.Start();
        }
        else if (time < previous)
            throw new InvalidDataException("Replay row " + (seq + 2) + " time_ms goes backwards.");
        previous = time;

        // Scheduled from the first row, so timer overshoot does not accumulate.
        double due = time - first;
        double remaining;
        while ((remaining = due - clock.Elapsed.TotalMilliseconds) > 0)
        {
            int wait = (int)Math.Ceiling(Math.Min(remaining, 1000.0));
            if (token.WaitHandle.WaitOne(wait)) break;
        }
        token.ThrowIfCancellationRequested();

        return (seq++).ToString(CultureInfo.InvariantCulture) + "," + line;
    }

    public void Dispose()
    {
        reader.Dispose();
    }
}

public class SerialSource : ILineSource
{

    const int TimeoutMs = 2000;   // to receive a complete line
    const int PollMs = 10;

    readonly SerialPort serial;
    readonly byte[] input = new byte[256];
    readonly FrameDecoder decoder = new FrameDecoder();
    int inputPos, inputCount;

    public SerialSource(string port, int baud)
    {
        serial = new SerialPort(port, baud, Parity.None, 8, StopBits.One);
        try
        {
            serial.Handshake = Handshake.None;
            serial.DtrEnable = false;
            serial.RtsEnable = false;
            serial.ReadTimeout = TimeoutMs;
            serial.Open();
        }
        catch
        {
            serial.Dispose();
            throw;
        }
    }

    public string Next(CancellationToken token)
    {
        Stopwatch waited = Stopwatch.StartNew();
        while (true)
        {
            token.ThrowIfCancellationRequested();

            while (inputPos < inputCount)
            {
                string line=decoder.Push(input[inputPos++]);
                if(line!=null)return line;
            }

            if (waited.ElapsedMilliseconds >= TimeoutMs)
                throw new TimeoutException("No complete serial line within " + TimeoutMs + " ms.");

            // Polling keeps cancellation responsive; Read is only called when bytes are waiting.
            int available = serial.BytesToRead;
            if (available > 0)
            {
                inputCount = serial.Read(input, 0, Math.Min(available, input.Length));
                inputPos = 0;
            }
            else token.WaitHandle.WaitOne(PollMs);
        }
    }

    public void Dispose()
    {
        serial.Dispose();
    }
}

public sealed class FrameDecoder {
    const int MaxLine=160;
    readonly byte[] frame=new byte[MaxLine];
    int frameCount;
    public string Push(byte b){
        if (b == '\n')
        {
            int length = frameCount;
            if (length > 0 && frame[length - 1] == '\r') length--;
            frameCount = 0;
            return Encoding.ASCII.GetString(frame, 0, length);
        }
        if (b > 127) throw new InvalidDataException("Serial input is not ASCII.");
        if (frameCount == MaxLine)
            throw new InvalidDataException("Serial line exceeds " + MaxLine + " bytes.");
        frame[frameCount++] = b;
        return null;
    }
}
