// Offline per-user deployment for Engineering Workbench. Build (C# 5, .NET Framework):
//   csc /target:winexe /out:Setup.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll Setup.cs
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

public static class Deployment
{
    const string Marker = ".ewb-install";
    const string Header = "EngineeringWorkbench-Install-1";
    public const string Executable = "Workbench.exe";

    // Nothing outside this list is ever copied or deleted (apart from the marker).
    static readonly string[] Allowed = {
        Executable,
        @"examples\Encoder-Estimate.csv", @"examples\Encoder-Mismatch.csv", @"examples\Encoder-Validate.csv",
        @"examples\Gap.csv", @"examples\Late.csv", @"examples\Mapped-drive.csv", @"examples\Nominal.csv"
    };

    static readonly Dictionary<string,string> Runtime = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    static Deployment()
    {
        using (var stream = typeof(Deployment).Assembly.GetManifestResourceStream("runtime.sha256"))
        {
            if (stream == null) return;
            var names = new List<string>(Allowed);
            using (var reader = new StreamReader(stream))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var parts = line.Split('|');
                    Runtime.Add(parts[1],parts[0]);
                    names.Add(parts[1]);
                }
            }
            Allowed = names.ToArray();
        }
    }

    // Returns relative paths that were left alone because the user changed or created them.
    public static IList<string> Install(string source, string destination)
    {
        source = Normalize(source);
        destination = Normalize(destination);
        if (Within(source, destination) || Within(destination, source))
            throw new InvalidOperationException("The source and installation folders must be separate.");

        var fresh = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in Allowed)
        {
            string from = Path.Combine(source, name);
            RejectLinks(from);
            if (!File.Exists(from))
                throw new FileNotFoundException("Missing from the package: " + name + ". Extract the whole ZIP first.");
            fresh[name] = Hash(from);
            if (Runtime.ContainsKey(name) && fresh[name] != Runtime[name])
                throw new InvalidDataException("Runtime verification failed for " + name);
        }

        Dictionary<string, HashSet<string>> owned = Inspect(destination);
        var copy = new List<string>();
        var kept = new List<string>();
        foreach (string name in Allowed)
        {
            string to = Path.Combine(destination, name);
            RejectLinks(to);
            if (Directory.Exists(to))
                throw new InvalidOperationException("A folder is in the way of " + name + ". Nothing was changed.");
            if (!File.Exists(to)) { copy.Add(name); continue; }
            string current = Hash(to);
            if (current == fresh[name]) continue;
            if (Owns(owned, name, current)) copy.Add(name);
            else if (name == Executable)
                throw new InvalidOperationException("The installed Workbench.exe was changed outside Setup. Move it elsewhere, then retry. Nothing was changed.");
            else if (Runtime.ContainsKey(name))
                throw new InvalidOperationException("Modified runtime file. Move it before updating: " + name);
            else kept.Add(name);
        }
        if (copy.Contains(Executable)) RequireUnlocked(Path.Combine(destination, Executable));

        CreateDirectory(destination);
        CreateDirectory(Path.Combine(destination, "examples"));

        // Record old and new hashes before copying, so an interrupted run can be retried or removed.
        var record = owned ?? new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in Allowed)
            if (!kept.Contains(name)) Add(record, name, fresh[name]);
        WriteMarker(destination, record);

        foreach (string name in copy)
            if (Runtime.ContainsKey(name)) CreateDirectory(Path.GetDirectoryName(Path.Combine(destination,name)));

        foreach (string name in copy)
            Put(Path.Combine(destination, name), temp =>
            {
                File.Copy(Path.Combine(source, name), temp);
                File.SetAttributes(temp, FileAttributes.Normal);
                if (Hash(temp) != fresh[name]) throw new IOException("The package changed while copying: " + name);
            });

        foreach (string name in Allowed)
            if (!kept.Contains(name))
                record[name] = new HashSet<string> { fresh[name] };
        WriteMarker(destination, record);
        return kept;
    }

    // Deletes only unchanged installed files. Returns relative paths of files and folders left behind.
    public static IList<string> Remove(string destination)
    {
        destination = Normalize(destination);
        var left = new List<string>();
        Dictionary<string, HashSet<string>> owned = Inspect(destination);
        if (owned == null) return left; // Missing or empty: nothing is ours.

        var delete = new List<string>();
        foreach (string name in Allowed)
        {
            string path = Path.Combine(destination, name);
            RejectLinks(path);
            if (File.Exists(path) && Owns(owned, name, Hash(path))) delete.Add(name);
        }
        if (delete.Contains(Executable)) RequireUnlocked(Path.Combine(destination, Executable));

        foreach (string name in delete) // Workbench.exe is first.
        {
            string path = Path.Combine(destination, name);
            RejectLinks(path);
            File.SetAttributes(path, FileAttributes.Normal);
            File.Delete(path);
            owned.Remove(name);
        }

        string examples = Path.Combine(destination, "examples");
        RejectLinks(examples);
        DeleteIfEmpty(examples);
        var dirs = new HashSet<string>();
        foreach (string name in Runtime.Keys)
            for (var dir=Path.GetDirectoryName(name); !String.IsNullOrEmpty(dir); dir=Path.GetDirectoryName(dir))
                dirs.Add(Path.Combine(destination,dir));
        var ordered = new List<string>(dirs);
        ordered.Sort((a,b)=>b.Length.CompareTo(a.Length));
        foreach(var dir in ordered){ RejectLinks(dir); DeleteIfEmpty(dir); }

        foreach (string entry in Directory.GetFileSystemEntries(destination))
        {
            string name = Path.GetFileName(entry);
            if (!name.Equals(Marker, StringComparison.OrdinalIgnoreCase)) left.Add(name);
        }
        if (left.Count == 0)
        {
            File.Delete(Path.Combine(destination, Marker));
            DeleteIfEmpty(destination);
        }
        else WriteMarker(destination, owned); // Stay recognisable so reinstalling works.
        return left;
    }

    // Null means a missing or empty folder. Throws for anything Setup did not create.
    static Dictionary<string, HashSet<string>> Inspect(string destination)
    {
        RejectLinks(destination);
        if (File.Exists(destination)) throw Unrelated(destination);
        if (!Directory.Exists(destination)) return null;
        string marker = Path.Combine(destination, Marker);
        RejectLinks(marker);
        if (!File.Exists(marker))
        {
            if (Directory.GetFileSystemEntries(destination).Length == 0) return null;
            throw Unrelated(destination);
        }
        if (new FileInfo(marker).Length > 1048576) throw Unrelated(destination);
        string[] lines = File.ReadAllLines(marker, Encoding.UTF8);
        if (lines.Length == 0 || lines[0] != Header) throw Unrelated(destination);
        var owned = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i < lines.Length; i++)
        {
            string[] part = lines[i].Split('|');
            if (part.Length != 2 || Array.IndexOf(Allowed, part[1]) < 0) throw Unrelated(destination);
            Add(owned, part[1], part[0]);
        }
        return owned;
    }

    static Exception Unrelated(string destination)
    {
        return new InvalidOperationException("This location is not an Engineering Workbench installation made by Setup, so it was not touched:\n" + destination);
    }

    static void Add(Dictionary<string, HashSet<string>> map, string name, string hash)
    {
        HashSet<string> set;
        if (!map.TryGetValue(name, out set)) map[name] = set = new HashSet<string>();
        set.Add(hash);
    }

    static bool Owns(Dictionary<string, HashSet<string>> map, string name, string hash)
    {
        HashSet<string> set;
        return map != null && map.TryGetValue(name, out set) && set.Contains(hash);
    }

    static void WriteMarker(string destination, Dictionary<string, HashSet<string>> owned)
    {
        var lines = new List<string> { Header };
        foreach (var pair in owned)
            foreach (string hash in pair.Value) lines.Add(hash + "|" + pair.Key);
        Put(Path.Combine(destination, Marker), temp => File.WriteAllLines(temp, lines.ToArray(), Encoding.UTF8));
    }

    // Prepare beside the target, then swap in, so a failed copy never leaves a partial file.
    static void Put(string target, Action<string> prepare)
    {
        RejectLinks(target);
        string temp = Path.Combine(Path.GetDirectoryName(target), ".ewb-tmp-" + Guid.NewGuid().ToString("N"));
        try
        {
            prepare(temp);
            if (File.Exists(target))
            {
                File.SetAttributes(target, FileAttributes.Normal);
                File.Replace(temp, target, null);
            }
            else File.Move(temp, target);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    static void RequireUnlocked(string path)
    {
        if (!File.Exists(path)) return;
        try
        {
            File.SetAttributes(path, FileAttributes.Normal);
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        }
        catch (Exception e)
        {
            if (!(e is IOException) && !(e is UnauthorizedAccessException)) throw;
            throw new IOException("Workbench.exe is in use or cannot be written. Close Engineering Workbench and retry.", e);
        }
    }

    static string Normalize(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("A folder path is required.");
        string full = Path.GetFullPath(path).TrimEnd('\\', '/');
        if (full.Length <= Path.GetPathRoot(Path.GetFullPath(path)).TrimEnd('\\', '/').Length)
            throw new ArgumentException("A drive or share root cannot be used.");
        return full;
    }

    static bool Within(string path, string folder)
    {
        return (path + "\\").StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase);
    }

    // Rejects junctions and symbolic links in the path itself or any existing parent.
    internal static void RejectLinks(string path)
    {
        for (string p = path; !string.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
        {
            FileAttributes attributes;
            try { attributes = File.GetAttributes(p); }
            catch (FileNotFoundException) { continue; }
            catch (DirectoryNotFoundException) { continue; }
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Links and junctions are not supported: " + p);
        }
    }

    static void CreateDirectory(string path)
    {
        RejectLinks(path);
        Directory.CreateDirectory(path);
    }

    static void DeleteIfEmpty(string path)
    {
        if (Directory.Exists(path) && Directory.GetFileSystemEntries(path).Length == 0)
            Directory.Delete(path, false);
    }

    static string Hash(string path)
    {
        using (var sha = SHA256.Create())
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
    }
}

sealed class SetupForm : Form
{
    readonly string destination;
    readonly string link;
    readonly CheckBox shortcut = new CheckBox { Text = "Create a Start menu shortcut", Checked = true, AutoSize = true };

    SetupForm()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        if (local.Length == 0 || programs.Length == 0)
            throw new InvalidOperationException("Your user profile folders are unavailable.");
        destination = Path.Combine(local, @"Programs\EngineeringWorkbench");
        link = Path.Combine(programs, "Engineering Workbench.lnk");

        Text = "Engineering Workbench Setup";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Font = new Font("Segoe UI", 10);
        BackColor = Color.White;
        ForeColor = Color.FromArgb(16,34,56);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Font;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var layout = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Padding = new Padding(16) };
        layout.Controls.Add(new Label { Text="Engineering Workbench", AutoSize=true, Font=new Font("Segoe UI Semibold",16), Margin=new Padding(3,3,3,14) });
        layout.Controls.Add(new Label
        {
            Text = "Install for your account only. No administrator rights or network needed.\n\nLocation:\n" + destination,
            AutoSize = true,
            MaximumSize = new Size(480, 0),
            Margin = new Padding(3, 3, 3, 12)
        });
        layout.Controls.Add(shortcut);

        var buttons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 12, 0, 0) };
        var install = new Button { Text = "Install / Update", AutoSize = true };
        var remove = new Button { Text = "Remove", AutoSize = true };
        var close = new Button { Text = "Close", AutoSize = true };
        install.Click += delegate { Run(InstallNow); };
        remove.Click += delegate
        {
            if (MessageBox.Show(this, "Remove Engineering Workbench? Files you added or changed in its folder are kept.",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) Run(RemoveNow);
        };
        close.Click += delegate { Close(); };
        buttons.Controls.AddRange(new Control[] { install, remove, close });
        layout.Controls.Add(buttons);
        Controls.Add(layout);
        AcceptButton = install;
        CancelButton = close;
    }

    void Run(Func<string> action)
    {
        UseWaitCursor = true;
        Enabled = false;
        try
        {
            MessageBox.Show(this, action(), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception e)
        {
            Exception cause = e is TargetInvocationException && e.InnerException != null ? e.InnerException : e;
            MessageBox.Show(this, cause.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            Enabled = true;
            UseWaitCursor = false;
        }
    }

    string InstallNow()
    {
        IList<string> kept = Deployment.Install(AppDomain.CurrentDomain.BaseDirectory, destination);
        string message = "Engineering Workbench is installed.";
        if (kept.Count > 0) message += "\n\nYour changed files were kept:\n" + string.Join("\n", kept);
        if (shortcut.Checked)
        {
            try
            {
                if (!CreateShortcut()) message += "\n\nA different shortcut with this name already exists, so it was not replaced.";
            }
            catch (Exception e)
            {
                message += "\n\nThe Start menu shortcut could not be created: " + e.GetBaseException().Message;
            }
        }
        return message;
    }

    string RemoveNow()
    {
        IList<string> left = Deployment.Remove(destination);
        string message = "Removal finished.";
        if (left.Count > 0) message += "\n\nKept in " + destination + ":\n" + string.Join("\n", left);
        try
        {
            if (File.Exists(link))
            {
                Deployment.RejectLinks(link);
                if (WithShortcut((item, ours) => { }, false)) File.Delete(link);
            }
        }
        catch (Exception e)
        {
            message += "\n\nThe Start menu shortcut could not be removed: " + e.GetBaseException().Message;
        }
        return message;
    }

    bool CreateShortcut()
    {
        Deployment.RejectLinks(link);
        return WithShortcut((item, target) =>
        {
            Set(item, "TargetPath", target);
            Set(item, "WorkingDirectory", destination);
            Set(item, "Description", "Engineering Workbench");
            item.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, item, null);
        }, true);
    }

    // Runs the action only if the shortcut is absent (when allowed) or already points at this installation.
    bool WithShortcut(Action<object, string> action, bool allowMissing)
    {
        bool exists = File.Exists(link);
        if (!exists && !allowMissing) return false;
        Type type = Type.GetTypeFromProgID("WScript.Shell", true);
        object shell = Activator.CreateInstance(type);
        object item = null;
        try
        {
            item = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { link });
            string target = Path.Combine(destination, Deployment.Executable);
            string current = (string)item.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, item, null);
            if (exists && !string.Equals(current, target, StringComparison.OrdinalIgnoreCase)) return false;
            action(item, target);
            return true;
        }
        finally
        {
            if (item != null) Marshal.FinalReleaseComObject(item);
            Marshal.FinalReleaseComObject(shell);
        }
    }

    static void Set(object item, string property, string value)
    {
        item.GetType().InvokeMember(property, BindingFlags.SetProperty, null, item, new object[] { value });
    }

    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try { Application.Run(new SetupForm()); }
        catch (Exception e) { MessageBox.Show(e.Message, "Engineering Workbench Setup", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }
}
