using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

/// Checks GitHub releases for a newer Meow Cursor, and on a yes downloads the zip,
/// swaps the .exe in place (the running one is renamed aside, never deleted under
/// itself) and restarts. Settings live in AppData, so they survive the swap.
static class Updater
{
    const string Repo = "RiseYagamiChan/cat-cursor-id", Asset = "Meow-Cursor-Windows.zip";
    static Model model; static System.Windows.Application app; static System.Threading.Timer timer;
    static int busy; static string asked;      // one check at a time; ask once per version per run

    public static Version Current { get { var v = Assembly.GetExecutingAssembly().GetName().Version; return new Version(v.Major, v.Minor, Math.Max(0, v.Build)); } }
    public static Version Parse(string tag)
    {
        var m = Regex.Match(tag ?? "", @"\d+(\.\d+){1,3}");
        if (!m.Success) return null;
        var p = m.Value.Split('.'); var n = new int[3];
        for (int i = 0; i < Math.Min(3, p.Length); i++) int.TryParse(p[i], out n[i]);
        return new Version(n[0], n[1], n[2]);
    }
    public static bool Newer(string tag) { var v = Parse(tag); return v != null && v > Current; }

    public static void Start(Model m, System.Windows.Application a)
    {
        model = m; app = a;
        ThreadPool.QueueUserWorkItem(_ => { Thread.Sleep(4000); CleanOld(); });   // leftovers from the last update
        timer = new System.Threading.Timer(_ => { if (model.set.autoUpdate) Check(false); }, null, 2000, 5 * 60 * 1000);   // popup soon after launch, then every 5 minutes
    }

    /// A fresh aside name every time, so a stale .old that Windows refuses to
    /// delete (read-only, locked, odd permissions) can never block an update.
    public static string AsideName(string path)
    {
        string name;
        do name = path + ".old-" + DateTime.Now.ToString("yyyyMMddHHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
        while (File.Exists(name));
        return name;
    }
    public static bool IsAside(string path, string candidate) =>
        candidate != null && Path.GetFileName(candidate).StartsWith(Path.GetFileName(path) + ".old", StringComparison.OrdinalIgnoreCase);

    static void ClearReadOnly(string f)
    {
        try { var a = File.GetAttributes(f); if ((a & FileAttributes.ReadOnly) != 0) File.SetAttributes(f, a & ~FileAttributes.ReadOnly); }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
    }
    static bool TryDelete(string f)
    {
        for (int i = 0; i < 3; i++)
        {
            try { if (!File.Exists(f)) return true; ClearReadOnly(f); File.Delete(f); return true; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Thread.Sleep(150); }
        }
        return !File.Exists(f);
    }
    static void MoveRetry(string from, string to)
    {
        for (int i = 0; ; i++)
        {
            try { ClearReadOnly(from); File.Move(from, to); return; }
            catch (Exception e) when ((e is IOException || e is UnauthorizedAccessException) && i < 4) { Thread.Sleep(200); }
        }
    }
    static void CopyRetry(string from, string to)
    {
        for (int i = 0; ; i++)
        {
            try { File.Copy(from, to); ClearReadOnly(to); return; }
            catch (Exception e) when ((e is IOException || e is UnauthorizedAccessException) && i < 4) { TryDelete(to); Thread.Sleep(200); }
        }
    }

    static void CleanOld()
    {
        try
        {
            string dir = Path.GetDirectoryName(Program.Exe);
            foreach (var path in new[] { Program.Exe, Program.Exe + ".config" })
                foreach (var f in Directory.GetFiles(dir, Path.GetFileName(path) + ".old*"))
                    if (IsAside(path, f)) TryDelete(f);   // best effort: leftovers never block anything
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
    }

    public static void Check(bool manual)
    {
        if (model == null || Interlocked.Exchange(ref busy, 1) == 1) return;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                var (tag, url) = Latest();
                if (!Newer(tag)) { if (manual) Say(Lang.L("update.latest", "version", Current.ToString(3))); return; }
                if (!manual && asked == tag) return;
                asked = tag;
                app.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (MessageBox.Show(Lang.L("update.available", "version", Parse(tag).ToString(3), "current", Current.ToString(3)),
                            "Meow Cursor", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                        ThreadPool.QueueUserWorkItem(__ => Apply(tag, url));
                }));
            }
            catch (Exception e) { if (manual) Say(Lang.L("update.failed", "reason", e.Message)); }
            finally { Interlocked.Exchange(ref busy, 0); }
        });
    }

    static void Say(string text) => app.Dispatcher.BeginInvoke(new Action(() =>
        MessageBox.Show(text, "Meow Cursor", MessageBoxButtons.OK, MessageBoxIcon.Information)));

    static HttpWebRequest Get(string url, bool follow = true)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var r = (HttpWebRequest)WebRequest.Create(url);
        r.UserAgent = "MeowCursor/" + Current.ToString(3); r.Timeout = 20000; r.AllowAutoRedirect = follow;
        return r;
    }

    /// The newest release's tag and zip address: the API first, then the plain
    /// releases/latest redirect, which has no rate limit.
    static (string, string) Latest()
    {
        try
        {
            using (var resp = Get("https://api.github.com/repos/" + Repo + "/releases/latest").GetResponse())
            using (var read = new StreamReader(resp.GetResponseStream()))
            {
                var j = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(read.ReadToEnd());
                string tag = j["tag_name"] as string;
                foreach (var a in (System.Collections.ArrayList)j["assets"])
                {
                    var asset = (Dictionary<string, object>)a;
                    if (asset["name"] as string == Asset) return (tag, asset["browser_download_url"] as string);
                }
                throw new InvalidOperationException(Asset);
            }
        }
        catch (Exception e) when (e is WebException || e is InvalidOperationException || e is KeyNotFoundException)
        {
            using (var resp = (HttpWebResponse)Get("https://github.com/" + Repo + "/releases/latest", false).GetResponse())
            {
                string to = resp.Headers["Location"] ?? "";
                var m = Regex.Match(to, @"/tag/([^/]+)$");
                if (!m.Success) throw;
                string tag = Uri.UnescapeDataString(m.Groups[1].Value);
                return (tag, "https://github.com/" + Repo + "/releases/download/" + tag + "/" + Asset);
            }
        }
    }

    static void Apply(string tag, string url)
    {
        string zip = Path.Combine(Path.GetTempPath(), "meowcursor-" + Parse(tag).ToString(3) + ".zip");
        string dir = Path.Combine(Path.GetTempPath(), "meowcursor-update-" + Guid.NewGuid().ToString("N"));
        string aside = null, configAside = null;
        try
        {
            using (var resp = Get(url).GetResponse())
            using (var from = resp.GetResponseStream())
            using (var to = File.Create(zip)) from.CopyTo(to);
            Directory.CreateDirectory(dir);
            using (var archive = ZipFile.OpenRead(zip))
                foreach (var entry in archive.Entries)
                {
                    string name = Path.GetFileName(entry.FullName);       // flat names only, nothing escapes the folder
                    if (name == "Meow Cursor.exe" || name == "Meow Cursor.exe.config" || name == "Cat Cursor.exe" || name == "Cat Cursor.exe.config") entry.ExtractToFile(Path.Combine(dir, name), true);
                }
            string fresh = Path.Combine(dir, "Meow Cursor.exe"); if (!File.Exists(fresh)) fresh = Path.Combine(dir, "Cat Cursor.exe");
            if (!File.Exists(fresh) || new FileInfo(fresh).Length < 100000) throw new InvalidOperationException(Asset);

            string freshConfig = Path.Combine(dir, Path.GetFileName(fresh) + ".config"), config = Program.Exe + ".config";
            aside = AsideName(Program.Exe);
            MoveRetry(Program.Exe, aside);                                // a running .exe can be renamed, not overwritten
            try
            {
                CopyRetry(fresh, Program.Exe);
                if (File.Exists(freshConfig))
                {
                    if (File.Exists(config)) { configAside = AsideName(config); MoveRetry(config, configAside); }
                    CopyRetry(freshConfig, config);
                }
            }
            catch
            {
                // Roll both files back so a half-swapped install never remains.
                if (configAside != null && File.Exists(configAside)) { TryDelete(config); try { MoveRetry(configAside, config); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } }
                TryDelete(Program.Exe);
                try { MoveRetry(aside, Program.Exe); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
                throw;
            }
            model.Save();
            Process.Start(new ProcessStartInfo(Program.Exe, "--after-update") { UseShellExecute = false });
            app.Dispatcher.BeginInvoke(new Action(app.Shutdown));
        }
        catch (Exception e) { Say(Lang.L("update.failed", "reason", e.Message)); }
        finally
        {
            TryDelete(zip);
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }
    }
}
