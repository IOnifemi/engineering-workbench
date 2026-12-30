using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

// Recovery snapshots, a sanitized operation log, and atomic saves with rotating backups.
// Pruning and Clear only ever delete files whose names match the patterns this class generates.
public sealed class RecoveryStore
{
    const int PerId = 3, Total = 24, Backups = 3;
    const string LogName = "recovery-operations.log";

    static readonly object Gate = new object();
    static readonly Encoding Utf8 = new UTF8Encoding(false);
    static readonly Regex SnapshotName = new Regex(@"^snapshot-([0-9]{19})-([0-9a-f]{32})\.recovery\.json\z");
    static readonly Regex BackupName = new Regex(@"^backup-[0-9]{19}-[0-9a-f]{32}\.bak\z");
    static readonly Regex OperationName = new Regex(@"^[A-Za-z0-9 _-]{1,64}\z");

    readonly string root;

    public RecoveryStore(string directory)
    {
        if (string.IsNullOrEmpty(directory)) throw new ArgumentException("A directory is required.", "directory");
        root = Path.GetFullPath(directory);
    }

    public void Snapshot(string id, string json)
    {
        string key = Key(id);
        if (json == null) throw new ArgumentNullException("json");
        lock (Gate)
        {
            Directory.CreateDirectory(root);
            string name = "snapshot-" + NextStamp(root, SnapshotName) + "-" + key + ".recovery.json";
            string target = Path.Combine(root, name);
            string temp = WriteTemp(root, json);
            try { File.Move(temp, target); }
            finally { TryDelete(temp); }

            var perId = new Dictionary<string, int>();
            int kept = 0;
            foreach (string path in List())
            {
                string owner = SnapshotName.Match(Path.GetFileName(path)).Groups[2].Value;
                int count;
                perId.TryGetValue(owner, out count);
                if (count < PerId && kept < Total) { perId[owner] = count + 1; kept++; }
                else TryDelete(path);
            }
        }
    }

    public string[] List()
    {
        return Matching(root, SnapshotName);
    }

    public void Clear(string id)
    {
        string key = Key(id);
        lock (Gate)
        {
            foreach (string path in List())
                if (SnapshotName.Match(Path.GetFileName(path)).Groups[2].Value == key) File.Delete(path);
        }
    }

    public void Log(string operation, Exception error)
    {
        // Anything that could carry a path or message is replaced, not partially scrubbed.
        string safe = operation != null && OperationName.IsMatch(operation) ? operation : "unknown";
        string line = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + "\t" + safe + "\t" +
            (error == null ? "None" : error.GetType().FullName) + Environment.NewLine;
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(root);
                string log=Path.Combine(root,LogName);
                if(File.Exists(log) && new FileInfo(log).Length>=262144)File.WriteAllText(log,line,Utf8);
                else File.AppendAllText(log,line,Utf8);
            }
        }
        // Logging is best effort so it never hides the error being reported.
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public static void Save(string path, string json)
    {
        if (string.IsNullOrEmpty(path)) throw new ArgumentException("A file path is required.", "path");
        if (json == null) throw new ArgumentNullException("json");
        string target = Path.GetFullPath(path);
        string folder = Path.GetDirectoryName(target);
        lock (Gate)
        {
            string temp = WriteTemp(folder, json);
            try
            {
                if (!File.Exists(target)) { File.Move(temp, target); return; }

                string backups = target + ".backups";
                Directory.CreateDirectory(backups);
                string copy = Path.Combine(backups,
                    "backup-" + NextStamp(backups, BackupName) + "-" + Guid.NewGuid().ToString("N") + ".bak");
                File.Replace(temp, target, copy);
                // The save has succeeded; a pruning failure must not report otherwise.
                try
                {
                    string[] old = Matching(backups, BackupName);
                    for (int i = Backups; i < old.Length; i++) TryDelete(old[i]);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            finally { TryDelete(temp); }
        }
    }

    static string Key(string id)
    {
        Guid value;
        if (!Guid.TryParseExact(id, "N", out value)) throw new ArgumentException("The id must be a GUID in N format.", "id");
        return value.ToString("N");
    }

    // Full paths of matching files, newest first (names begin with a fixed-width UTC tick stamp).
    static string[] Matching(string folder, Regex pattern)
    {
        if (!Directory.Exists(folder)) return new string[0];
        var found = new List<string>();
        foreach (string path in Directory.GetFiles(folder))
            if (pattern.IsMatch(Path.GetFileName(path))) found.Add(path);
        found.Sort(delegate(string a, string b) { return string.CompareOrdinal(Path.GetFileName(b), Path.GetFileName(a)); });
        return found.ToArray();
    }

    // Stays strictly increasing even if the clock repeats a tick or moves backwards.
    static string NextStamp(string folder, Regex pattern)
    {
        long ticks = DateTime.UtcNow.Ticks;
        string[] existing = Matching(folder, pattern);
        if (existing.Length > 0)
        {
            string name = Path.GetFileName(existing[0]);
            long newest = long.Parse(name.Substring(name.IndexOf('-') + 1, 19), CultureInfo.InvariantCulture);
            ticks = Math.Max(ticks, newest + 1);
        }
        return ticks.ToString("D19", CultureInfo.InvariantCulture);
    }

    // Written beside the destination so the following move or replace stays on one volume.
    static string WriteTemp(string folder, string text)
    {
        string temp = Path.Combine(folder, "." + Guid.NewGuid().ToString("N") + ".tmp");
        bool written = false;
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                byte[] bytes = Utf8.GetBytes(text);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            written = true;
        }
        finally { if (!written) TryDelete(temp); }
        return temp;
    }

    static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
