// Right-click "Zip" helper. Usage: ZipMenu.exe here|each|ask "path"
// Explorer starts one process per selected item. Each drops its path in a queue
// folder; one process becomes leader, collects them all, and does the zipping.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows.Forms;

[assembly: TargetFramework(".NETFramework,Version=v4.7.2")]
[assembly: AssemblyTitle("Zip")]

static class Program
{
    static volatile bool cancel;
    static volatile string status = "";

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length < 2 || !new[] { "here", "each", "ask" }.Contains(args[0])) return 2;
        Application.EnableVisualStyles();
        try
        {
            List<string> items = Collect(args[0], args.Skip(1));
            return items == null ? 0 : Run(args[0], items);
        }
        catch (Exception ex) { Error(ex.Message); return 1; }
    }

    // Returns null when another process has taken this item.
    static List<string> Collect(string mode, IEnumerable<string> paths)
    {
        string dir = Path.Combine(Path.GetTempPath(), "ZipMenuQueue", mode);
        Directory.CreateDirectory(dir);
        string id = Guid.NewGuid().ToString("N");
        string mine = Path.Combine(dir, id + ".txt");
        File.WriteAllLines(mine + ".tmp", paths);
        File.Move(mine + ".tmp", mine);

        using (var leader = new Mutex(false, "Local\\ZipMenu-" + mode))
        {
            while (true)
            {
                bool owned;
                try { owned = leader.WaitOne(100); }
                catch (AbandonedMutexException) { owned = true; }
                if (!owned) { if (!File.Exists(mine)) return null; continue; }
                try
                {
                    if (!File.Exists(mine)) return null;
                    int count = -1;
                    DateTime quiet = DateTime.UtcNow;
                    while ((DateTime.UtcNow - quiet).TotalMilliseconds < 600)
                    {
                        int now = Directory.GetFiles(dir, "*.txt").Length;
                        if (now != count) { count = now; quiet = DateTime.UtcNow; }
                        Thread.Sleep(50);
                    }
                    var result = new List<string>();
                    foreach (string f in Directory.GetFiles(dir, "*.txt"))
                    {
                        // Ignore leftovers from a crashed run.
                        if (f == mine || (DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalMinutes < 1)
                            result.AddRange(File.ReadAllLines(f));
                        File.Delete(f);
                    }
                    return result.Distinct(StringComparer.OrdinalIgnoreCase)
                                 .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
                }
                finally { leader.ReleaseMutex(); }
            }
        }
    }

    static int Run(string mode, List<string> items)
    {
        var jobs = new List<KeyValuePair<string, List<string>>>();
        if (mode == "each")
        {
            foreach (string i in items)
                jobs.Add(new KeyValuePair<string, List<string>>(DefaultTarget(new List<string> { i }), new List<string> { i }));
        }
        else
        {
            string target = DefaultTarget(items);
            if (mode == "ask")
            {
                using (var d = new SaveFileDialog())
                {
                    d.Filter = "Zip archive (*.zip)|*.zip";
                    d.DefaultExt = "zip";
                    d.InitialDirectory = Path.GetDirectoryName(target);
                    d.FileName = Path.GetFileName(target);
                    if (d.ShowDialog() != DialogResult.OK) return 0;
                    target = d.FileName;
                }
                if (items.Contains(target, StringComparer.OrdinalIgnoreCase))
                    throw new IOException("The zip cannot replace one of the files being zipped.");
            }
            jobs.Add(new KeyValuePair<string, List<string>>(target, items));
        }

        Exception error = null;
        var worker = new Thread(() =>
        {
            try
            {
                foreach (var j in jobs)
                    // Recheck names so "a.txt" and "a.pdf" zipped separately do not collide.
                    Zip(mode == "ask" ? j.Key : Unique(j.Key), j.Value, mode == "ask");
            }
            catch (Exception ex) { error = ex; }
        });
        worker.Start();
        if (!worker.Join(1000)) ShowProgress(worker);
        worker.Join();
        if (error is OperationCanceledException) return 0;
        if (error != null) { Error(error.Message); return 1; }
        return 0;
    }

    static string DefaultTarget(List<string> items)
    {
        string first = items[0];
        string parent = Path.GetDirectoryName(first);
        string name;
        if (items.Count > 1) name = Path.GetFileName(parent);
        else name = Directory.Exists(first) ? Path.GetFileName(first) : Path.GetFileNameWithoutExtension(first);
        if (string.IsNullOrEmpty(name)) name = "Archive";
        return Unique(Path.Combine(parent, name + ".zip"));
    }

    static string Unique(string path)
    {
        string stem = Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path));
        string p = path;
        for (int n = 2; File.Exists(p) || Directory.Exists(p); n++) p = stem + " (" + n + ").zip";
        return p;
    }

    // Writes to a temporary name first, so a failure never leaves a broken zip.
    static void Zip(string target, List<string> items, bool overwrite)
    {
        string part = target + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".part";
        try
        {
            using (var fs = new FileStream(part, FileMode.CreateNew))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string item in items)
                {
                    string name = Path.GetFileName(item);
                    string stem = Path.GetFileNameWithoutExtension(name), ext = Path.GetExtension(name);
                    for (int n = 2; !used.Add(name); n++) name = stem + " (" + n + ")" + ext;
                    Add(zip, item, name, part);
                }
            }
            if (overwrite && File.Exists(target)) File.Replace(part, target, null);
            else File.Move(part, target);
        }
        catch
        {
            try { File.Delete(part); } catch { }
            throw;
        }
    }

    static void Add(ZipArchive zip, string path, string name, string part)
    {
        if (cancel) throw new OperationCanceledException();
        if (Directory.Exists(path))
        {
            string[] children = Directory.GetFileSystemEntries(path);
            if (children.Length == 0) zip.CreateEntry(name + "/");
            foreach (string c in children)
            {
                if (string.Equals(c, part, StringComparison.OrdinalIgnoreCase)) continue;
                // Junctions and folder links can loop forever; do not follow them.
                if (Directory.Exists(c) && IsLink(c)) continue;
                Add(zip, c, name + "/" + Path.GetFileName(c), part);
            }
            return;
        }
        status = Path.GetFileName(path);
        using (var src = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            ZipArchiveEntry e = zip.CreateEntry(name, CompressionLevel.Optimal);
            DateTime t = File.GetLastWriteTime(path);
            if (t.Year >= 1980 && t.Year <= 2107) e.LastWriteTime = t;
            using (Stream dst = e.Open())
            {
                var buf = new byte[1 << 17];
                int n;
                while ((n = src.Read(buf, 0, buf.Length)) > 0)
                {
                    if (cancel) throw new OperationCanceledException();
                    dst.Write(buf, 0, n);
                }
            }
        }
    }

    // OneDrive folders are reparse points too, so test for real links only.
    [System.Runtime.InteropServices.DllImport("kernel32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern IntPtr FindFirstFileW(string p, IntPtr d);
    [System.Runtime.InteropServices.DllImport("kernel32")]
    static extern bool FindClose(IntPtr h);

    static bool IsLink(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0) return false;
        IntPtr mem = System.Runtime.InteropServices.Marshal.AllocHGlobal(1024);
        try
        {
            IntPtr h = FindFirstFileW(path, mem);
            if (h == new IntPtr(-1)) return true;
            FindClose(h);
            // WIN32_FIND_DATAW.dwReserved0 (offset 36) holds the reparse tag.
            uint tag = (uint)System.Runtime.InteropServices.Marshal.ReadInt32(mem, 36);
            return tag == 0xA0000003 || tag == 0xA000000C;
        }
        finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(mem); }
    }

    static void ShowProgress(Thread worker)
    {
        using (var f = new Form { Text = "Zipping...", ClientSize = new Size(380, 100), FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, StartPosition = FormStartPosition.CenterScreen })
        {
            var label = new Label { Left = 12, Top = 10, Width = 356, Height = 18, AutoEllipsis = true };
            var bar = new ProgressBar { Left = 12, Top = 34, Width = 356, Height = 16, Style = ProgressBarStyle.Marquee };
            var btn = new Button { Text = "Cancel", Left = 293, Top = 62, Width = 75 };
            btn.Click += (s, e) => { cancel = true; btn.Enabled = false; };
            f.FormClosing += (s, e) => { if (worker.IsAlive) { cancel = true; e.Cancel = true; } };
            f.Controls.AddRange(new Control[] { label, bar, btn });
            var timer = new System.Windows.Forms.Timer { Interval = 100 };
            timer.Tick += (s, e) => { label.Text = status; if (!worker.IsAlive) { timer.Stop(); f.Close(); } };
            timer.Start();
            f.ShowDialog();
        }
    }

    static void Error(string message)
    {
        MessageBox.Show("Could not create the zip.\n\n" + message, "Zip", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}
