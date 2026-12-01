using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Threading;
using PortHawk.Desktop.Controls;
using PortHawk.Desktop.Dialogs;
using PortHawk.Desktop.Remote;
using PortHawk.Desktop.Services;

namespace PortHawk.Desktop;

public partial class MainWindow
{
    private bool _sync;
    private string _syncLocalBase = "", _syncRemoteBase = "";
    private bool _syncing;

    // ================================================================== connecting

    private void FocusQuickConnect()
    {
        if (S.Interface != "classic") ShowPage("files");
        _qcHost.Focus();
        _qcHost.SelectAll();
    }

    private async Task QuickConnect()
    {
        var host = (_qcHost.Text ?? "").Trim();
        if (host.Length == 0)
        {
            _qcHost.Focus();
            ShowInfo("Type a server name or address to connect, or pick a saved site.");
            return;
        }
        var t = new ConnectTarget
        {
            Protocol = Protocols.All[Math.Max(0, _qcProto.SelectedIndex)].Id,
            User = (_qcUser.Text ?? "").Trim(),
            Password = _qcPass.Text ?? "",
            Port = int.TryParse(_qcPort.Text, out var p) && p is > 0 and < 65536 ? p : 0,
        };
        // sftp://user@host:port pasted into the server box
        if (host.Contains("://") && Uri.TryCreate(host, UriKind.Absolute, out var u) && u.Host.Length > 0)
        {
            var scheme = u.Scheme.ToLowerInvariant();
            if (scheme is "sftp" or "ftp" or "ftps") t.Protocol = scheme;
            host = u.Host;
            if (!u.IsDefaultPort && u.Port > 0) t.Port = u.Port;
            if (u.UserInfo.Length > 0 && t.User.Length == 0) t.User = Uri.UnescapeDataString(u.UserInfo.Split(':')[0]);
            if (u.AbsolutePath.Length > 1) t.RemoteDir = Uri.UnescapeDataString(u.AbsolutePath);
            _qcHost.Text = host;
            _qcUser.Text = t.User;
            _qcPort.Text = t.Port > 0 ? t.Port.ToString() : "";
            _qcProto.SelectedIndex = Math.Max(0, Array.FindIndex(Protocols.All, x => x.Id == t.Protocol));
        }
        else if (host.Contains('@') && t.User.Length == 0)
        {
            t.User = host[..host.LastIndexOf('@')];
            host = host[(host.LastIndexOf('@') + 1)..];
            _qcHost.Text = host;
            _qcUser.Text = t.User;
        }
        int colon = host.LastIndexOf(':');
        if (colon > 0 && host.IndexOf(':') == colon && int.TryParse(host[(colon + 1)..], out var hp))
        {
            host = host[..colon];
            t.Port = hp;
            _qcHost.Text = host;
            _qcPort.Text = hp.ToString();
        }
        t.Host = host;
        if (t.Protocol == "sftp" && t.Password.Length == 0 && t.User.Length > 0)
        {
            var pw = await MessageDialog.Prompt(this, "Password", $"Password for {t.User}@{t.Host}", "", "Connect", password: true);
            if (pw == null) return;
            t.Password = pw;
        }
        _qcPass.Text = "";
        await ConnectAsync(t);
    }

    internal async Task ConnectSite(Site site)
    {
        var t = new ConnectTarget
        {
            Protocol = site.Protocol, Host = site.Host, Port = site.Port, User = site.User, SiteId = site.Id, SiteName = site.Name,
            RemoteDir = site.RemoteDir, LocalDir = site.LocalDir, FtpMode = site.TransferMode is "active" or "passive" ? site.TransferMode : S.FtpMode,
        };
        switch (site.Logon)
        {
            case "anonymous":
                t.User = "";
                break;
            case "key":
                t.KeyFile = site.KeyFile;
                break;
            case "ask":
            {
                var pw = await MessageDialog.Prompt(this, "Password", $"Password for {site.User}@{site.Host}", "", "Connect", password: true);
                if (pw == null) return;
                t.Password = pw;
                break;
            }
            default:
            {
                var pw = await Credentials.GetSitePasswordAsync(site);
                if (pw == null)
                {
                    pw = await MessageDialog.Prompt(this, "Password", $"No password is saved for {site.Name}. Password for {site.User}@{site.Host}:", "", "Connect", password: true);
                    if (pw == null) return;
                }
                t.Password = pw;
                break;
            }
        }
        await ConnectAsync(t);
    }

    private async Task<bool> PlainFtpOk(ConnectTarget t)
    {
        if (t.Protocol != "ftp" || !S.WarnPlainFtp || SettingsService.PlainFtpAcknowledged(t.Host) || t.User.Length == 0) return true;
        var dont = new CheckBox { Content = "Don't warn me again for this server" };
        int r = await MessageDialog.AskWith(this, "Plain FTP isn't encrypted",
            $"Your password and files will travel to {t.Host} as readable text that anyone on the network path could see. Use FTPS or SFTP if the server supports it.",
            dont, new[] { "Try FTPS", "Connect anyway", "Cancel" }, 0, 2, MessageKind.Warning);
        if (r == 0) { t.Protocol = "ftps"; return true; }
        if (r != 1) return false;
        if (dont.IsChecked == true) { S.PlainFtpOk.Add(t.Host); SettingsService.Save(); }
        return true;
    }

    internal async Task<bool> ConnectAsync(ConnectTarget t)
    {
        if (_connecting) return false;
        if (!await PlainFtpOk(t)) return false;
        t.TimeoutSec = S.TimeoutSec;
        t.KeepAlive = S.KeepAlive;
        if (t.SiteId == null) t.FtpMode = S.FtpMode;
        if (Connected) await Disconnect(quiet: true);

        _connecting = true;
        _target = t;
        _connectCts = new CancellationTokenSource();
        _remote.SetUnavailable($"Connecting to {t.Host}…", $"{Protocols.Label(t.Protocol)} · port {t.EffectivePort}", "Plug");
        RefreshChrome();
        UpdateStatus();
        var fs = RemoteFactory.Create(t, _trust, _prompts, _log);
        try
        {
            await fs.ConnectAsync(_connectCts.Token);
        }
        catch (Exception e)
        {
            _connecting = false;
            _target = null;
            await fs.DisposeAsync();
            _remote.SetUnavailable("Not connected", "Pick a saved site or type a server above to connect.");
            RefreshChrome();
            UpdateStatus();
            if (e is OperationCanceledException) { _log.Info("Connection cancelled."); return false; }
            _log.Error($"Couldn't connect to {t.Host}: {Friendly.Message(e)}");
            await ShowError($"Couldn't connect to {t.Host}", e);
            return false;
        }
        _fs = fs;
        _connecting = false;
        _lastTarget = t.Clone();
        _lastTarget.Password = t.Password; // kept in memory only, for Reconnect

        // remember the connection (never the password)
        if (t.SiteId == null)
        {
            S.LastHost = t.Host;
            S.LastUser = t.User;
            S.LastPort = t.Port;
            S.LastProtocol = t.Protocol;
            SettingsService.Save();
        }

        _remote.Title = t.SiteName ?? t.Host;
        _remote.HomePath = fs.Home;
        _remote.SetBadge(fs.IsSecure ? (t.Protocol == "sftp" ? "SFTP · encrypted" : "FTPS · encrypted") : "FTP · not encrypted",
            fs.IsSecure ? "SuccessSoft" : "WarningSoft", fs.IsSecure ? "Success" : "Warning");
        if (!string.IsNullOrEmpty(t.LocalDir) && Directory.Exists(t.LocalDir)) await SafeNavigate(_local, t.LocalDir);
        try { await _remote.Navigate(string.IsNullOrEmpty(t.RemoteDir) ? fs.Home : t.RemoteDir); }
        catch (Exception e)
        {
            _log.Warn($"Couldn't open {t.RemoteDir}: {Friendly.Message(e)}");
            await SafeNavigate(_remote, fs.Home);
        }
        _active = _remote;
        SetSync(S.SyncByDefault);
        if (S.Interface != "classic") ShowPage("files");
        RefreshChrome();
        UpdateStatus();
        return true;
    }

    internal async Task Disconnect(bool quiet = false)
    {
        _connectCts?.Cancel();
        var fs = _fs;
        _fs = null;
        _sync = false;
        _queue.CloseIdle();
        if (fs != null)
        {
            await _fsLock.WaitAsync();
            try { await fs.DisposeAsync(); } catch { }
            finally { _fsLock.Release(); }
            if (!quiet) _log.Info($"Disconnected from {_target?.Host}.");
        }
        _target = null;
        _remote.Title = "Server";
        _remote.SetBadge(null);
        _remote.SetUnavailable("Not connected", "Pick a saved site or type a server above to connect.");
        RefreshChrome();
        UpdateStatus();
    }

    private async Task Reconnect()
    {
        if (_lastTarget == null) return;
        var t = _lastTarget.Clone();
        if (_remote.CurrentPath.Length > 0) t.RemoteDir = _remote.CurrentPath;
        await ConnectAsync(t);
    }

    // ================================================================== sites and settings

    internal async Task OpenSiteManager(Site? select = null, bool newSite = false)
    {
        _sites = SiteStore.Load();
        Site? fresh = null;
        if (newSite) fresh = new Site { Id = SiteStore.NewId(), Name = "New site", Protocol = S.DefaultProtocol, Port = Protocols.DefaultPort(S.DefaultProtocol) };
        var w = new SiteManagerWindow(_sites, select, fresh);
        await w.ShowDialog(this);
        _sites = SiteStore.Load();
        RefreshChrome();
        if (w.ConnectTo is { } s) await ConnectSite(s);
    }

    private async Task SaveSessionAsSite()
    {
        if (_target == null) return;
        _sites = SiteStore.Load();
        var site = new Site
        {
            Id = SiteStore.NewId(), Name = _target.Host, Protocol = _target.Protocol, Host = _target.Host, Port = _target.EffectivePort,
            User = _target.User, Logon = _target.User.Length == 0 ? "anonymous" : _target.KeyFile != null ? "key" : "normal",
            KeyFile = _target.KeyFile, RemoteDir = _remote.CurrentPath.Length > 0 ? _remote.CurrentPath : null,
        };
        if (site.Logon == "normal" && _target.Password.Length > 0) await Credentials.Store.SetAsync(site.CredentialTarget, site.User, _target.Password);
        var w = new SiteManagerWindow(_sites, null, site);
        await w.ShowDialog(this);
        _sites = SiteStore.Load();
        var saved = _sites.Find(site.Id);
        if (saved != null && _target != null)
        {
            _target.SiteId = saved.Id;
            _target.SiteName = saved.Name;
            _remote.Title = saved.Name;
        }
        RefreshChrome();
        if (w.ConnectTo is { } s && s.Id != _target?.SiteId) await ConnectSite(s);
    }

    internal async Task OpenSettings(SettingsWindow.Page page = SettingsWindow.Page.General)
    {
        await new SettingsWindow(this, page).ShowDialog(this);
        _sites = SiteStore.Load();
        RefreshChrome();
    }

    private async Task OpenSettingsFolder()
    {
        Directory.CreateDirectory(Paths.Folder);
        await OpenLocal(Paths.Folder);
    }

    private async Task OpenLocal(string path)
    {
        try { await Launcher.LaunchUriAsync(new Uri("file://" + path)); }
        catch (Exception e) { _log.Warn($"Couldn't open {path}: {e.Message}"); }
    }

    private async Task CopyText(string text)
    {
        if (Clipboard is { } cb) await cb.SetValueAsync(DataFormat.Text, text);
    }

    // ================================================================== browsing

    private void RefreshAll()
    {
        _ = _local.Refresh();
        if (Connected) _ = _remote.Refresh();
    }

    private void SetSync(bool on)
    {
        _sync = on && Connected;
        if (_sync)
        {
            _syncLocalBase = _local.CurrentPath;
            _syncRemoteBase = _remote.CurrentPath;
            _log.Info($"Synchronized browsing on: {_syncLocalBase} ↔ {_syncRemoteBase}");
        }
        RefreshChrome();
    }

    private async void OnPaneNavigated(FilePane pane, string path)
    {
        if (pane == _local && !App.IsSelfTest) S.LastLocalDir = path;
        if (!_sync || _syncing || !Connected) return;
        string? other;
        if (pane == _local)
        {
            var rel = Path.GetRelativePath(_syncLocalBase, path);
            if (rel.StartsWith("..")) { SetSync(false); ShowInfo("Synchronized browsing turned off: you left the folder it started in."); return; }
            other = rel == "." ? _syncRemoteBase : RemotePath.Combine(_syncRemoteBase, rel.Replace(Path.DirectorySeparatorChar, '/'));
        }
        else
        {
            if (!(path == _syncRemoteBase || path.StartsWith(_syncRemoteBase.TrimEnd('/') + "/"))) { SetSync(false); ShowInfo("Synchronized browsing turned off: you left the folder it started in."); return; }
            var rel = path.Length > _syncRemoteBase.Length ? path[_syncRemoteBase.TrimEnd('/').Length..].TrimStart('/') : "";
            other = rel.Length == 0 ? _syncLocalBase : Path.Combine(_syncLocalBase, rel.Replace('/', Path.DirectorySeparatorChar));
        }
        var target = pane == _local ? _remote : _local;
        _syncing = true;
        try { await target.Navigate(other); }
        catch { ShowInfo($"Synchronized browsing: {other} doesn't exist on the other side."); }
        finally { _syncing = false; }
    }

    // ================================================================== file operations

    private async Task PaneCommand(FilePane pane, string cmd)
    {
        switch (cmd)
        {
            case "delete": await Delete(pane); break;
            case "rename": await Rename(pane); break;
            case "newfolder": await NewFolder(pane); break;
        }
    }

    private async Task NewFolder(FilePane pane)
    {
        if (!pane.IsAvailable) return;
        var name = await MessageDialog.Prompt(this, "New folder", $"Name for the new folder in {pane.CurrentPath}:", "New folder", "Create");
        if (string.IsNullOrWhiteSpace(name)) return;
        name = name.Trim();
        if (name.Contains('/') || (!pane.IsRemote && name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
        {
            await MessageDialog.Show(this, "New folder", "A folder name can't contain a slash.", MessageKind.Warning);
            return;
        }
        try
        {
            if (pane.IsRemote)
            {
                var path = RemotePath.Combine(pane.CurrentPath, name);
                await WithFs(fs => fs.MakeDirAsync(path, CancellationToken.None));
                _log.Success($"Created {path}.");
            }
            else Directory.CreateDirectory(Path.Combine(pane.CurrentPath, name));
            await pane.Refresh();
            pane.SelectNames(new[] { name });
        }
        catch (Exception e) { await ShowError("Couldn't create the folder", e); }
    }

    private async Task Rename(FilePane pane)
    {
        var sel = pane.Selected;
        if (sel.Count != 1) return;
        var e = sel[0];
        int dot = e.IsDir ? -1 : e.Name.LastIndexOf('.');
        var name = await MessageDialog.Prompt(this, "Rename", $"New name for \"{e.Name}\":", e.Name, "Rename", selectLength: dot > 0 ? dot : e.Name.Length);
        if (string.IsNullOrWhiteSpace(name) || name == e.Name) return;
        name = name.Trim();
        try
        {
            if (pane.IsRemote)
            {
                var to = RemotePath.Combine(RemotePath.Parent(e.Path), name);
                await WithFs(fs => fs.RenameAsync(e.Path, to, CancellationToken.None));
                _log.Success($"Renamed {e.Path} to {name}.");
            }
            else
            {
                var to = Path.Combine(Path.GetDirectoryName(e.Path)!, name);
                if (e.IsDir) Directory.Move(e.Path, to); else File.Move(e.Path, to);
            }
            await pane.Refresh();
            pane.SelectNames(new[] { name });
        }
        catch (Exception ex) { await ShowError("Couldn't rename", ex); }
    }

    private async Task Delete(FilePane pane)
    {
        var sel = pane.Selected;
        if (sel.Count == 0) return;
        string what = sel.Count == 1 ? $"\"{sel[0].Name}\"" + (sel[0].IsDir ? " and everything in it" : "") : $"these {sel.Count} items";
        if (S.ConfirmDelete)
        {
            string where = pane.IsRemote ? $"from {_target?.Host}. This can't be undone." : OperatingSystem.IsMacOS() ? "from this Mac. This can't be undone." : "from this computer. This can't be undone.";
            if (await MessageDialog.Ask(this, "Delete?", $"Delete {what} {where}", new[] { "Delete", "Cancel" }, 1, 1, MessageKind.Warning) != 0) return;
        }
        try
        {
            if (pane.IsRemote)
            {
                foreach (var e in sel) await WithFs(fs => DeleteRemote(fs, e));
            }
            else
            {
                foreach (var e in sel)
                {
                    if (e.IsDir && !e.IsLink) Directory.Delete(e.Path, true); else File.Delete(e.Path);
                }
            }
            _log.Success($"Deleted {(sel.Count == 1 ? sel[0].Path : sel.Count + " items")}.");
        }
        catch (Exception ex) { await ShowError("Couldn't delete everything", ex); }
        await pane.Refresh();
    }

    private async Task DeleteRemote(IRemoteFs fs, FileEntry e)
    {
        if (e.IsDir && !e.IsLink)
        {
            foreach (var c in await fs.ListAsync(e.Path, CancellationToken.None)) await DeleteRemote(fs, c);
            await fs.DeleteDirAsync(e.Path, CancellationToken.None);
        }
        else await fs.DeleteFileAsync(e.Path, CancellationToken.None);
    }

    private async Task Chmod()
    {
        var sel = _remote.Selected;
        if (sel.Count == 0 || !Connected) return;
        int mode = sel[0].Mode >= 0 ? sel[0].Mode : sel[0].IsDir ? 0x1ED : 0x1A4;
        var v = await ChmodDialog.Show(this, sel.Count == 1 ? $"\"{sel[0].Name}\"" : $"{sel.Count} items", mode);
        if (v == null) return;
        try
        {
            foreach (var e in sel) await WithFs(fs => fs.ChmodAsync(e.Path, v.Value, CancellationToken.None));
            _log.Success($"Changed permissions to {Convert.ToString(v.Value, 8)} on {sel.Count} item(s).");
        }
        catch (Exception ex) { await ShowError("Couldn't change permissions", ex); }
        await _remote.Refresh();
    }

    // ================================================================== transfers

    private void UploadSelected()
    {
        if (Connected) TransferEntries(_local, _local.Selected, _remote.CurrentPath);
    }

    private void DownloadSelected()
    {
        if (Connected) TransferEntries(_remote, _remote.Selected, _local.CurrentPath);
    }

    private void OnPaneDrop(FilePane target, PaneDrop drop)
    {
        if (drop.Source != null)
        {
            if (drop.Source == target) return;
            TransferEntries(drop.Source, drop.Entries, drop.TargetDir);
        }
        else if (target.IsRemote && drop.OsPaths.Count > 0)
        {
            var entries = drop.OsPaths.Select(p => new FileEntry { Name = Path.GetFileName(p), Path = p, IsDir = Directory.Exists(p) }).ToList();
            TransferEntries(_local, entries, drop.TargetDir);
        }
    }

    /// <summary>Queues files and folders from one pane into a folder on the other side.</summary>
    private async void TransferEntries(FilePane from, List<FileEntry> entries, string targetDir)
    {
        if (!Connected || entries.Count == 0 || targetDir.Length == 0) return;
        var t = _target!.Clone();
        var items = new List<TransferItem>();
        try
        {
            if (from.IsRemote)
            {
                foreach (var e in entries)
                {
                    if (e.IsDir) await WithFs(fs => CollectDownloads(fs, t, e.Path, Path.Combine(targetDir, e.Name), items));
                    else items.Add(new TransferItem { Dir = TransferDir.Download, RemotePath = e.Path, LocalPath = Path.Combine(targetDir, e.Name), Size = e.Size, Target = t });
                }
            }
            else
            {
                foreach (var e in entries)
                {
                    if (e.IsDir) await CollectUploads(t, e.Path, RemotePath.Combine(targetDir, e.Name), items);
                    else items.Add(new TransferItem { Dir = TransferDir.Upload, LocalPath = e.Path, RemotePath = RemotePath.Combine(targetDir, e.Name), Size = e.Size, Target = t });
                }
            }
        }
        catch (Exception ex)
        {
            await ShowError("Couldn't prepare the transfer", ex);
            return;
        }
        if (items.Count == 0)
        {
            await from.Refresh();
            if (from.IsRemote) await _local.Refresh(); else await _remote.Refresh();
            return;
        }
        _queue.Add(items);
        _log.Info($"Queued {items.Count} file(s), {Format.Size(items.Sum(i => i.Size))}.");
        if (S.Interface == "classic") ShowBottom("transfers");
    }

    private static async Task CollectDownloads(IRemoteFs fs, ConnectTarget t, string remoteDir, string localDir, List<TransferItem> items)
    {
        Directory.CreateDirectory(localDir);
        foreach (var e in await fs.ListAsync(remoteDir, CancellationToken.None))
        {
            var local = Path.Combine(localDir, e.Name);
            if (e.IsDir) { if (!e.IsLink) await CollectDownloads(fs, t, e.Path, local, items); }
            else items.Add(new TransferItem { Dir = TransferDir.Download, RemotePath = e.Path, LocalPath = local, Size = e.Size, Target = t });
        }
    }

    private async Task CollectUploads(ConnectTarget t, string localDir, string remoteDir, List<TransferItem> items)
    {
        await WithFs(async fs =>
        {
            var st = await fs.StatAsync(remoteDir, CancellationToken.None);
            if (st == null) await fs.MakeDirAsync(remoteDir, CancellationToken.None);
        });
        foreach (var d in new DirectoryInfo(localDir).EnumerateDirectories())
            if (d.LinkTarget == null) await CollectUploads(t, d.FullName, RemotePath.Combine(remoteDir, d.Name), items);
        foreach (var f in new DirectoryInfo(localDir).EnumerateFiles())
            items.Add(new TransferItem { Dir = TransferDir.Upload, LocalPath = f.FullName, RemotePath = RemotePath.Combine(remoteDir, f.Name), Size = f.Length, Target = t });
    }

    private readonly HashSet<FilePane> _refreshQueued = new();

    private void OnTransferFinished(TransferItem item)
    {
        RefreshSidebarSoon();
        if (item.State is not (TransferState.Done or TransferState.Skipped)) return;
        FilePane pane;
        if (item.Dir == TransferDir.Upload)
        {
            if (!Connected || !item.RemotePath.StartsWith(_remote.CurrentPath.TrimEnd('/') + "/")) return;
            pane = _remote;
        }
        else
        {
            if (!item.LocalPath.StartsWith(_local.CurrentPath)) return;
            pane = _local;
        }
        if (!_refreshQueued.Add(pane)) return;
        DispatcherTimer.RunOnce(async () =>
        {
            _refreshQueued.Remove(pane);
            await pane.Refresh();
        }, TimeSpan.FromMilliseconds(600));
    }
}
