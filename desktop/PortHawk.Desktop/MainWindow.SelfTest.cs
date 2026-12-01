using System.Security.Cryptography;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using PortHawk.Desktop.Controls;
using PortHawk.Desktop.Dialogs;
using PortHawk.Desktop.Remote;
using PortHawk.Desktop.Services;

namespace PortHawk.Desktop;

/// <summary>
/// "PortHawk --self-test results.txt [screenshot folder]": checks settings compatibility with the native apps,
/// local browsing, both interfaces in light and dark, the dialogs, and — when CI provides test servers in
/// PORTHAWK_TEST_FTP / PORTHAWK_TEST_SFTP — real connections, transfers and file operations. Writes PASS/FAIL
/// lines and exits 0 only if everything passed.
/// </summary>
public partial class MainWindow
{
    private readonly StringBuilder _st = new();
    private int _failures;

    private void Pass(string name) => _st.AppendLine("PASS  " + name);

    private void Fail(string name, string why)
    {
        _failures++;
        _st.AppendLine("FAIL  " + name + " — " + why);
    }

    private void Expect(string name, bool ok, string? why = null) { if (ok) Pass(name); else Fail(name, why ?? "check failed"); }

    private async Task Settle(int ms = 150)
    {
        UpdateStatus();
        Dispatcher.UIThread.RunJobs();
        await Task.Delay(ms);
        Dispatcher.UIThread.RunJobs();
    }

    private async Task Step(string name, Func<Task> body)
    {
        try { await body(); }
        catch (Exception ex) { Fail(name, ex.GetType().Name + ": " + ex.Message + "\n" + ex.StackTrace); }
    }

    private void Shot(string name, TopLevel? of = null)
    {
        if (App.SelfTestShots == null) return;
        var v = of ?? this;
        try
        {
            Directory.CreateDirectory(App.SelfTestShots);
            var size = new PixelSize((int)Math.Max(1, v.Bounds.Width), (int)Math.Max(1, v.Bounds.Height));
            using var rtb = new RenderTargetBitmap(size);
            rtb.Render(v);
            rtb.Save(Path.Combine(App.SelfTestShots, name + ".png"));
        }
        catch (Exception ex) { Fail("screenshot " + name, ex.Message); }
    }

    private async Task ShotWindow(Window w, string name, int ms = 350)
    {
        w.Show(this);
        await Settle(ms);
        Shot(name, w);
        w.Close();
        await Settle(50);
    }

    private async Task<bool> WaitFor(Func<bool> cond, int seconds = 60)
    {
        var until = DateTime.Now.AddSeconds(seconds);
        while (DateTime.Now < until)
        {
            if (cond()) return true;
            await Settle(100);
        }
        return cond();
    }

    private async Task RunSelfTestAsync()
    {
        _st.AppendLine($"PortHawk {App.Version} self-test on {App.PlatformName} ({Environment.OSVersion}), {DateTime.Now:h:mm tt}");
        MessageDialog.AutoAnswer = text =>
            text.Contains("readable text") ? 1 :   // plain FTP: Connect anyway
            0;                                     // trust, delete, apply…
        MessageDialog.AutoText = text => text.StartsWith("Name for the new folder") ? "made by self-test" : text.StartsWith("New name") ? "renamed.bin" : null;
        Width = 1320;
        Height = 840;
        WindowState = WindowState.Normal;
        await Settle(600);
        var dir = Path.Combine(Path.GetTempPath(), "porthawk-selftest-files-" + Environment.ProcessId);
        Directory.CreateDirectory(dir);

        await Step("icons", async () =>
        {
            var bad = Icons.Names.Where(n => Icons.Get(n) == null).ToList();
            Expect("all icons parse", bad.Count == 0, string.Join(", ", bad));
            foreach (var n in new[] { "Folder", "File", "Server", "Upload", "Download", "Refresh", "Transfer", "Lock", "Plug", "Unplug", "Trash", "Sync", "Key", "Shield" })
                if (!Icons.Has(n)) Fail("icon " + n, "missing");
            await Task.CompletedTask;
        });

        await Step("settings compatible with PortHawk 1.x", async () =>
        {
            Directory.CreateDirectory(Paths.Folder);
            // The file the native (Go) app writes.
            File.WriteAllText(Path.Combine(Paths.Folder, "settings.json"), """
            {
              "theme": "dark", "interface": "classic", "defaultProtocol": "ftps", "timeoutSec": 45, "maxTransfers": 3,
              "ftpMode": "active", "downloadDir": "/tmp", "uploadDir": "", "resumeTransfers": true, "syncByDefault": false,
              "showHidden": true, "confirmDelete": true, "warnPlainFtp": true, "existsAction": "skip", "keepAlive": true,
              "window": {"X": 10, "Y": 20, "W": 1400, "H": 900, "Maximized": false, "PaneSplit": 0.4, "QueueHeight": 260},
              "plainFtpAcknowledged": ["old.example.com"], "lastHost": "files.example.com", "lastUser": "adam", "lastPort": 2222,
              "lastProtocol": "sftp", "lastLocalDir": "/tmp"
            }
            """);
            SettingsService.Load();
            var s = SettingsService.Current;
            Expect("settings: keys read", s.Theme == "dark" && s.Interface == "classic" && s.DefaultProtocol == "ftps" && s.TimeoutSec == 45 && s.MaxTransfers == 3
                && s.FtpMode == "active" && s.ExistsAction == "skip" && s.ShowHidden && s.Window.W == 1400 && Math.Abs(s.Window.PaneSplit - 0.4) < 0.001
                && s.PlainFtpOk.Contains("old.example.com") && s.LastPort == 2222, File.ReadAllText(Path.Combine(Paths.Folder, "settings.json")));
            SettingsService.Save();
            var json = File.ReadAllText(Path.Combine(Paths.Folder, "settings.json"));
            Expect("settings: written with the same names", json.Contains("\"plainFtpAcknowledged\"") && json.Contains("\"existsAction\"") && json.Contains("\"PaneSplit\"") && json.Contains("\"timeoutSec\""), json);

            File.WriteAllText(Path.Combine(Paths.Folder, "sites.json"), """
            {"folders": ["Work"], "sites": [
              {"id": "a1b2c3", "name": "Web server", "folder": "Work", "protocol": "sftp", "host": "web.example.com", "port": 22, "logon": "key", "user": "deploy", "keyFile": "~/.ssh/id_ed25519", "remoteDir": "/var/www"},
              {"id": "d4e5f6", "name": "Old FTP", "folder": "", "protocol": "ftp", "host": "ftp.example.com", "port": 21, "logon": "normal", "user": "me", "transferMode": "passive"}
            ]}
            """);
            var sites = SiteStore.Load();
            Expect("sites: read", sites.Sites.Count == 2 && sites.Find("a1b2c3") is { Logon: "key", KeyFile: "~/.ssh/id_ed25519", RemoteDir: "/var/www", Folder: "Work" }
                && sites.Find("d4e5f6") is { TransferMode: "passive" }, string.Join(",", sites.Sites.Select(x => x.Id)));
            Expect("sites: no passwords in the file", !File.ReadAllText(Path.Combine(Paths.Folder, "sites.json")).Contains("password", StringComparison.OrdinalIgnoreCase));
            File.WriteAllText(Path.Combine(Paths.Folder, "trust.json"), """{"hostKeys": {"web.example.com:22": "ssh-ed25519 SHA256:abc"}, "certs": {}}""");
            Expect("trust: read", TrustStore.Load().HostKeys["web.example.com:22"] == "ssh-ed25519 SHA256:abc");

            // Passwords saved by ShoreDrop (PortHawk before 1.1) are found and moved.
            await Credentials.Store.SetAsync("ShoreDrop/site/d4e5f6", "me", "old-secret");
            var pw = await Credentials.GetSitePasswordAsync(sites.Find("d4e5f6")!);
            Expect("credentials: ShoreDrop password migrated", pw == "old-secret" && await Credentials.Store.GetAsync("PortHawk/site/d4e5f6") == "old-secret"
                && await Credentials.Store.GetAsync("ShoreDrop/site/d4e5f6") == null);

            // Back to defaults for the rest of the test.
            foreach (var f in new[] { "settings.json", "trust.json" }) File.Delete(Path.Combine(Paths.Folder, f));
            SettingsService.Load();
            _sites = SiteStore.Load();
            ReloadTrust();
            SettingsService.Commit();
            await Settle();
        });

        await Step("formatting", async () =>
        {
            Expect("size", Format.Size(0) == "0 B" && Format.Size(1536) == "1.5 KB" && Format.Size(5L << 30) == "5 GB", Format.Size(1536));
            var d = DateTime.Today.AddHours(15).AddMinutes(41);
            Expect("12-hour time", Format.Date(d) == d.ToString("h:mm tt") && Format.Date(d).EndsWith("PM"), Format.Date(d));
            Expect("permissions", FileEntry.PermString(0x1ED, true) == "drwxr-xr-x" && FileEntry.PermString(0x1A4, false) == "-rw-r--r--");
            Expect("remote paths", RemotePath.Normalize("../b/./c", "/home/a") == "/home/b/c" && RemotePath.Parent("/a/b") == "/a" && RemotePath.Parent("/a") == "/" && RemotePath.Combine("/", "x") == "/x");
            Expect("version", App.Version == "5.0.0", App.Version);
            Expect("changelog embedded", MessageDialog.Changelog().Contains(App.Version), "no entry for " + App.Version);
            Expect("update compare", Updates.IsNewer("5.0.1", "5.0.0") && !Updates.IsNewer("5.0.0", "5.0.0") && !Updates.IsNewer("1.2.0", "5.0.0"));
            Expect("shortcut labels", OperatingSystem.IsMacOS() ? ShortcutLabel("Ctrl+S") == "⇧⌘S" && ShortcutLabel("Ctrl+OemComma") == "⌘," : ShortcutLabel("Ctrl+U") == "Ctrl+U",
                ShortcutLabel("Ctrl+S"));
            Expect("shortcuts parse", AllMenuItems().Where(i => i.Keys != null && !i.Keys.StartsWith("Cmd+Q")).All(i => Gesture(i.Keys) != null),
                string.Join(", ", AllMenuItems().Where(i => i.Keys != null && Gesture(i.Keys) == null).Select(i => i.Keys)));
            await Task.CompletedTask;
        });

        await Step("local browsing", async () =>
        {
            Directory.CreateDirectory(Path.Combine(dir, "Photos"));
            Directory.CreateDirectory(Path.Combine(dir, "Documents"));
            File.WriteAllText(Path.Combine(dir, "notes.txt"), "hello");
            File.WriteAllBytes(Path.Combine(dir, "big.bin"), RandomNumberGenerator.GetBytes(3 << 20));
            File.WriteAllText(Path.Combine(dir, ".hidden"), "x");
            await _local.Navigate(dir);
            await Settle();
            var names = _local.Entries.Select(e => e.Name).ToList();
            Expect("local: lists the folder", names.Count == 5 && names.Contains("Photos") && names.Contains(".hidden"), string.Join(",", names));
            Expect("local: path", _local.CurrentPath == dir, _local.CurrentPath);
            await _local.Navigate(Path.Combine(dir, "Photos"));
            Expect("local: into a folder", _local.CurrentPath.EndsWith("Photos"));
            _local.GoUp();
            await WaitFor(() => _local.CurrentPath == dir, 5);
            Expect("local: up a folder", _local.CurrentPath == dir, _local.CurrentPath);
            await NewFolder(_local);
            Expect("local: new folder", Directory.Exists(Path.Combine(dir, "made by self-test")));
        });

        await Step("interfaces", async () =>
        {
            foreach (var ui in new[] { "hawkline", "classic" })
                foreach (var theme in new[] { "light", "dark" })
                {
                    S.Interface = ui;
                    S.Theme = theme;
                    SettingsService.Commit();
                    await Settle(400);
                    Expect($"{ui} {theme}: panes shown", _local.IsEffectivelyVisible && _remote.IsEffectivelyVisible);
                    Shot($"{ui}-{theme}");
                }
            S.Interface = "hawkline"; S.Theme = "light"; SettingsService.Commit();
            await Settle(300);
            foreach (var page in new[] { "transfers", "log" })
            {
                ShowPage(page);
                await Settle(300);
                Shot("hawkline-" + page + "-empty");
            }
            ShowPage("files");
        });

        await Step("dialogs", async () =>
        {
            foreach (var page in Enum.GetValues<SettingsWindow.Page>())
                await ShotWindow(new SettingsWindow(this, page), "settings-" + page.ToString().ToLowerInvariant());
            await ShotWindow(new SiteManagerWindow(SiteStore.Load(), null), "site-manager");
            await ShotWindow(new MessageDialog("Trust this server?", "This is the first time PortHawk has connected to files.example.com:22. To be sure it's the right server, compare this fingerprint with the one your host gave you.",
                MessageKind.Security, new[] { "Trust and connect", "Cancel" }, 0, 1, null, "ssh-ed25519\nSHA256:47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFU"), "dialog-host-key");
            S.Theme = "dark"; SettingsService.Commit();
            await ShotWindow(new SettingsWindow(this, SettingsWindow.Page.Appearance), "settings-appearance-dark");
            S.Theme = "light"; SettingsService.Commit();
            Pass("dialogs");
        });

        if (Environment.GetEnvironmentVariable("PORTHAWK_TEST_FTP") is { Length: > 0 } ftp)
        {
            var p = ftp.Split(':');
            foreach (var proto in new[] { "ftps", "ftp" })
                await Step(proto, () => ExerciseServer(proto, new ConnectTarget { Protocol = proto, Host = p[0], Port = int.Parse(p[1]), User = p[2], Password = p[3] }, dir));
        }
        else _st.AppendLine("SKIP  FTP/FTPS (PORTHAWK_TEST_FTP not set)");

        if (Environment.GetEnvironmentVariable("PORTHAWK_TEST_SFTP") is { Length: > 0 } sftp)
        {
            var p = sftp.Split(':', 4);
            await Step("sftp", () => ExerciseServer("sftp", new ConnectTarget { Protocol = "sftp", Host = p[0], Port = int.Parse(p[1]), User = p[2], KeyFile = p[3] }, dir));
        }
        else _st.AppendLine("SKIP  SFTP (PORTHAWK_TEST_SFTP not set)");

        await Step("bad server", async () =>
        {
            MessageDialog.Shown.Clear();
            bool ok = await ConnectAsync(new ConnectTarget { Protocol = "sftp", Host = "127.0.0.1", Port = 1, User = "x", Password = "y" });
            Expect("refused connection reported", !ok && !Connected && MessageDialog.Shown.Any(m => m.Contains("refused", StringComparison.OrdinalIgnoreCase)),
                string.Join(" | ", MessageDialog.Shown));
        });

        _log.Info("Self-test finished.");
        S.Interface = "classic"; SettingsService.Commit();
        ShowBottom("log");
        await Settle(300);
        Shot("classic-log");

        _st.AppendLine(_failures == 0 ? "RESULT: PASS" : $"RESULT: FAIL ({_failures} failed)");
        _st.AppendLine();
        _st.AppendLine("Activity log:");
        _st.AppendLine(_log.Text());
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(App.SelfTestOutput!)!);
            File.WriteAllText(App.SelfTestOutput!, _st.ToString());
        }
        catch { }
        Console.WriteLine(_st.ToString());
        try { Directory.Delete(dir, true); Directory.Delete(Paths.Folder, true); } catch { }
        if (Connected) await Disconnect(true);
        _closing = true;
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime life)
            life.Shutdown(_failures == 0 ? 0 : 1);
    }

    /// <summary>Connect, browse, upload, download, rename, chmod and delete against a real server.</summary>
    private async Task ExerciseServer(string name, ConnectTarget t, string localDir)
    {
        MessageDialog.Shown.Clear();
        bool ok = await ConnectAsync(t);
        Expect($"{name}: connected", ok && Connected, string.Join(" | ", MessageDialog.Shown) + " | " + _log.Text().Split('\n').LastOrDefault());
        if (!ok) return;
        if (name == "ftp") Expect("ftp: plain FTP warning shown", MessageDialog.Shown.Any(m => m.Contains("readable text")));
        if (name == "ftps") Expect("ftps: certificate question shown", MessageDialog.Shown.Any(m => m.Contains("certificate", StringComparison.OrdinalIgnoreCase) || m.Contains("authority")),
            string.Join(" | ", MessageDialog.Shown));
        if (name == "sftp") Expect("sftp: host key question shown", MessageDialog.Shown.Any(m => m.Contains("first time")), string.Join(" | ", MessageDialog.Shown));
        await Settle(300);
        Expect($"{name}: remote pane lists", _remote.IsAvailable && _remote.CurrentPath.Length > 0, _remote.CurrentPath);

        // a folder of our own
        var work = RemotePath.Combine(_remote.HomePath, $"ph-selftest-{name}-{Environment.ProcessId}");
        await WithFs(fs => fs.MakeDirAsync(work, CancellationToken.None));
        await _remote.Navigate(work);
        Expect($"{name}: new folder opened", _remote.CurrentPath == work && _remote.Entries.Count == 0, _remote.CurrentPath);

        // upload two files and a folder through the queue
        await _local.Navigate(localDir);
        _local.SelectNames(new[] { "big.bin", "notes.txt", "Photos" });
        File.WriteAllText(Path.Combine(localDir, "Photos", "cat.txt"), "meow");
        UploadSelected();
        Expect($"{name}: uploads queued", await WaitFor(() => _queue.Items.Count(i => i.Dir == TransferDir.Upload && i.Target.Protocol == name) >= 3, 20));
        Expect($"{name}: uploads finished", await WaitFor(() => _queue.Active == 0, 120), string.Join("; ", _queue.Items.Select(i => $"{i.Name} {i.State} {i.Error}")));
        Expect($"{name}: uploads succeeded", _queue.Items.Where(i => i.Target.Protocol == name).All(i => i.State == TransferState.Done),
            string.Join("; ", _queue.Items.Select(i => $"{i.Name} {i.State} {i.Error}")));
        if (name == "sftp" || name == "ftps") { S.Interface = "hawkline"; SettingsService.Commit(); ShowPage("transfers"); await Settle(400); Shot($"{name}-transfers"); ShowPage("files"); }
        await _remote.Refresh();
        await Settle(300);
        var remoteNames = _remote.Entries.Select(e => e.Name).ToList();
        Expect($"{name}: remote has the files", remoteNames.Contains("big.bin") && remoteNames.Contains("notes.txt") && remoteNames.Contains("Photos"), string.Join(",", remoteNames));
        Expect($"{name}: sizes", _remote.Entries.FirstOrDefault(e => e.Name == "big.bin")?.Size == 3 << 20);
        Shot($"{name}-connected");

        // download into a fresh local folder and compare
        var back = Path.Combine(localDir, "back-" + name);
        Directory.CreateDirectory(back);
        await _local.Navigate(back);
        _remote.SelectNames(new[] { "big.bin", "Photos" });
        DownloadSelected();
        Expect($"{name}: downloads finished", await WaitFor(() => _queue.Active == 0 && File.Exists(Path.Combine(back, "big.bin")), 120),
            string.Join("; ", _queue.Items.Select(i => $"{i.Name} {i.State} {i.Error}")));
        Expect($"{name}: download matches", File.Exists(Path.Combine(back, "big.bin")) &&
            File.ReadAllBytes(Path.Combine(back, "big.bin")).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(localDir, "big.bin"))));
        Expect($"{name}: folder downloaded", File.Exists(Path.Combine(back, "Photos", "cat.txt")) && File.ReadAllText(Path.Combine(back, "Photos", "cat.txt")) == "meow");

        // resume: a partial local file is completed, not restarted
        S.ExistsAction = "resume";
        var partial = Path.Combine(back, "big.bin");
        var full = File.ReadAllBytes(partial);
        File.WriteAllBytes(partial, full.AsSpan(0, 1 << 20).ToArray());
        _remote.SelectNames(new[] { "big.bin" });
        DownloadSelected();
        await WaitFor(() => _queue.Active == 0, 60);
        Expect($"{name}: resumed download matches", File.ReadAllBytes(partial).AsSpan().SequenceEqual(full), new FileInfo(partial).Length.ToString());
        S.ExistsAction = "overwrite";

        // rename, permissions and delete
        _remote.SelectNames(new[] { "notes.txt" });
        await Rename(_remote);
        Expect($"{name}: renamed", _remote.Entries.Any(e => e.Name == "renamed.bin") && _remote.Entries.All(e => e.Name != "notes.txt"),
            string.Join(",", _remote.Entries.Select(e => e.Name)));
        if (name == "sftp")
        {
            _remote.SelectNames(new[] { "renamed.bin" });
            await WithFs(fs => fs.ChmodAsync(RemotePath.Combine(work, "renamed.bin"), 0x180, CancellationToken.None));
            await _remote.Refresh();
            Expect("sftp: chmod", _remote.Entries.FirstOrDefault(e => e.Name == "renamed.bin")?.Mode == 0x180, _remote.Entries.FirstOrDefault(e => e.Name == "renamed.bin")?.Perms);
        }
        await _remote.Navigate(_remote.HomePath);
        _remote.SelectNames(new[] { RemotePath.Name(work) });
        await Delete(_remote);
        Expect($"{name}: deleted folder and contents", _remote.Entries.All(e => e.Name != RemotePath.Name(work)), string.Join(",", _remote.Entries.Select(e => e.Name)));

        await Disconnect();
        Expect($"{name}: disconnected", !Connected && !_remote.IsAvailable);
        _queue.ClearFinished();
    }
}
