using Avalonia.Controls;
using Avalonia.Input;
using PortHawk.Desktop.Controls;
using PortHawk.Desktop.Dialogs;
using PortHawk.Desktop.Services;

namespace PortHawk.Desktop;

/// <summary>A menu command, shared by the Classic menu bar, Hawkline's "…" menu, context menus and shortcuts.</summary>
public sealed record MI(string Label, Action? Run = null, string? Keys = null, string? Icon = null, bool Enabled = true, bool? Checked = null, bool Global = true)
{
    public static readonly MI Sep = new("-");
    public Func<List<MI>>? Sub { get; init; }
}

public partial class MainWindow
{
    private static readonly Dictionary<string, string> MacKeys = new()
    {
        ["Ctrl+S"] = "Cmd+Shift+S", ["Ctrl+Q"] = "Cmd+K", ["F7"] = "Cmd+Shift+N", ["Delete"] = "Cmd+Back", ["Ctrl+OemComma"] = "Cmd+OemComma",
        ["F5"] = "Cmd+R", ["Ctrl+H"] = "Cmd+Shift+OemPeriod", ["Ctrl+L"] = "Cmd+Shift+G", ["Ctrl+W"] = "Cmd+E", ["F1"] = "Cmd+Shift+OemQuestion",
    };

    /// <summary>Windows-style key names ("Ctrl+U", "F5") in this platform's form (⌘ on the Mac).</summary>
    private static string PlatformKeys(string keys) =>
        OperatingSystem.IsMacOS() ? MacKeys.TryGetValue(keys, out var m) ? m : keys.Replace("Ctrl+", "Cmd+") : keys;

    private static KeyGesture? Gesture(string? keys)
    {
        if (keys == null) return null;
        try { return KeyGesture.Parse(PlatformKeys(keys).Replace("Cmd+", "Meta+")); } catch { return null; }
    }

    /// <summary>"⇧⌘S" on the Mac, "Ctrl+S" elsewhere — for hints in the sidebar.</summary>
    internal static string ShortcutLabel(string keys)
    {
        var k = PlatformKeys(keys);
        if (!OperatingSystem.IsMacOS()) return k.Replace("OemComma", ",");
        var parts = k.Split('+');
        var key = parts[^1] switch { "OemComma" => ",", "OemPeriod" => ".", "OemQuestion" => "?", "Back" => "⌫", var x => x };
        string mods = (parts.Contains("Control") ? "⌃" : "") + (parts.Contains("Alt") ? "⌥" : "") + (parts.Contains("Shift") ? "⇧" : "") + (parts.Contains("Cmd") ? "⌘" : "");
        return mods + key;
    }

    internal List<(string Title, Func<List<MI>> Items)> MenuModel() => new()
    {
        ("File", FileMenu),
        ("View", ViewMenu),
        ("Transfer", TransferMenu),
        ("Server", ServerMenu),
        ("Sites", SitesMenu),
        ("Help", HelpMenu),
    };

    private List<MI> FileMenu() => new()
    {
        new("Site Manager…", () => _ = OpenSiteManager(), "Ctrl+S", "Server"),
        new("Quick Connect", FocusQuickConnect, "Ctrl+Q", "Plug"),
        new("Save Connection to Site Manager…", () => _ = SaveSessionAsSite(), null, "Bookmark", Connected),
        MI.Sep,
        new("New Folder", () => _ = NewFolder(_active), "F7", "FolderPlus", _active.IsAvailable),
        new("Rename", () => _ = Rename(_active), "F2", "Rename", _active.Selected.Count == 1, Global: false),
        new("Delete", () => _ = Delete(_active), "Delete", "Trash", _active.Selected.Count > 0, Global: false),
        new("Change Permissions…", () => _ = Chmod(), null, "Shield", Connected && _active == _remote && _remote.Selected.Count > 0),
        MI.Sep,
        new(OperatingSystem.IsMacOS() ? "Settings…" : "Settings", () => _ = OpenSettings(), "Ctrl+OemComma", "Settings"),
        MI.Sep,
        new(OperatingSystem.IsMacOS() ? "Quit PortHawk" : "Quit", Close, OperatingSystem.IsMacOS() ? "Cmd+Q" : null, null, Global: false),
    };

    private List<MI> ViewMenu() => new()
    {
        new("Light Mode", () => SetTheme("light"), null, "Sun", Checked: S.Theme == "light"),
        new("Dark Mode", () => SetTheme("dark"), null, "Moon", Checked: S.Theme == "dark"),
        new($"Follow {App.PlatformName}", () => SetTheme("system"), Checked: S.Theme == "system"),
        new("Toggle Light / Dark", ToggleTheme, "Ctrl+T"),
        MI.Sep,
        new("Refresh", RefreshAll, "F5", "Refresh"),
        new("Show Hidden Files", ToggleHidden, "Ctrl+H", Checked: S.ShowHidden),
        new("Filter Files", () => _active.FocusFilter(), "Ctrl+F", "Search"),
        new("Go to Folder", () => _active.FocusPath(), "Ctrl+L", "Folder"),
        MI.Sep,
        new("Files", () => ShowPage("files"), "Ctrl+D1", Checked: S.Interface != "classic" ? _page == "files" : null),
        new("Transfers", () => ShowPage("transfers"), "Ctrl+D2", Checked: S.Interface != "classic" ? _page == "transfers" : _bottomTab == "transfers"),
        new("Activity Log", () => ShowPage("log"), "Ctrl+D3", Checked: S.Interface != "classic" ? _page == "log" : _bottomTab == "log"),
        MI.Sep,
        new("Hawkline Interface", () => SetInterface("hawkline"), Checked: S.Interface != "classic"),
        new("Classic Interface", () => SetInterface("classic"), Checked: S.Interface == "classic"),
    };

    private List<MI> TransferMenu() => new()
    {
        new("Upload Selected", UploadSelected, "Ctrl+U", "Upload", Connected && _local.Selected.Count > 0),
        new("Download Selected", DownloadSelected, "Ctrl+D", "Download", Connected && _remote.Selected.Count > 0),
        MI.Sep,
        new("Pause All", _queue.PauseAll, "Ctrl+P", "Pause"),
        new("Resume All", _queue.ResumeAll, "Ctrl+Shift+P", "Play"),
        new("Retry Failed", _queue.RetryFailed, null, "Retry"),
        new("Clear Finished", _queue.ClearFinished, null, "Check"),
        new("Cancel All", _queue.CancelAll, null, "Close"),
    };

    private List<MI> ServerMenu() => new()
    {
        new("Disconnect", () => _ = Disconnect(), "Ctrl+W", "Unplug", Connected || _connecting),
        new("Reconnect", () => _ = Reconnect(), "Ctrl+Shift+R", "Refresh", _lastTarget != null && !_connecting),
        new("Synchronized Browsing", () => SetSync(!_sync), "Ctrl+Y", "Sync", Connected, Checked: _sync),
        MI.Sep,
        new("Copy Server Address", () => _ = CopyText(_target == null ? "" : $"{Protocols.Scheme(_target.Protocol)}://{(_target.User.Length > 0 ? _target.User + "@" : "")}{_target.Host}:{_target.EffectivePort}"), null, "Copy", Connected),
    };

    private List<MI> SitesMenu()
    {
        var items = _sites.Sites.Take(25).Select(s => new MI(s.Name.Length > 0 ? s.Name : s.Host, () => _ = ConnectSite(s), null, "Server")).ToList();
        if (items.Count == 0) items.Add(new MI("No saved sites yet", Enabled: false));
        items.Add(MI.Sep);
        items.Add(new MI("Bookmark Current Connection…", () => _ = SaveSessionAsSite(), null, "Bookmark", Connected));
        items.Add(new MI("Site Manager…", () => _ = OpenSiteManager(), null, "Server", Global: false));
        return items;
    }

    private List<MI> HelpMenu() => new()
    {
        new("Keyboard Shortcuts", () => _ = ShowShortcuts(), "F1", "Info"),
        new("What's New", () => _ = MessageDialog.ShowChangelog(this), null, "Zap"),
        new("Check for Updates…", () => _ = Updates.CheckNowAsync(this), null, "Update"),
        new("Open Settings Folder", () => _ = OpenSettingsFolder(), null, "Folder"),
        MI.Sep,
        new("About PortHawk", () => _ = OpenSettings(SettingsWindow.Page.About), null, "Info"),
    };

    /// <summary>Every command (for keyboard shortcuts).</summary>
    private IEnumerable<MI> AllMenuItems()
    {
        foreach (var (_, f) in MenuModel())
            foreach (var i in f())
                if (i != MI.Sep) yield return i;
    }

    internal static List<object> ToAvalonia(IEnumerable<MI> items)
    {
        var list = new List<object>();
        foreach (var i in items)
        {
            if (i == MI.Sep)
            {
                if (list.Count > 0 && list[^1] is not Separator) list.Add(new Separator());
                continue;
            }
            var m = new MenuItem { Header = i.Label, IsEnabled = i.Enabled };
            if (i.Checked is { } c)
            {
                m.ToggleType = MenuItemToggleType.CheckBox;
                m.IsChecked = c;
            }
            else if (i.Icon != null) m.Icon = new Icon(i.Icon, 16);
            if (Gesture(i.Keys) is { } g) m.InputGesture = g;
            if (i.Sub != null) foreach (var o in ToAvalonia(i.Sub())) m.Items.Add(o);
            else if (i.Run != null)
            {
                var run = i.Run;
                m.Click += (_, e) => { e.Handled = true; run(); };
            }
            list.Add(m);
        }
        if (list.Count > 0 && list[^1] is Separator) list.RemoveAt(list.Count - 1);
        return list;
    }

    /// <summary>Right-click menu of a file pane.</summary>
    private IEnumerable<object> PaneMenu(FilePane pane)
    {
        var sel = pane.Selected;
        bool remote = pane.IsRemote;
        var items = new List<MI>();
        if (!pane.IsAvailable)
        {
            items.Add(new("Site Manager…", () => _ = OpenSiteManager(), null, "Server"));
            items.Add(new("Quick Connect", FocusQuickConnect, null, "Plug"));
            return ToAvalonia(items);
        }
        if (sel.Count > 0)
        {
            if (remote) items.Add(new("Download", () => TransferEntries(pane, sel, _local.CurrentPath), null, "Download", _local.IsAvailable));
            else items.Add(new("Upload", () => TransferEntries(pane, sel, _remote.CurrentPath), null, "Upload", Connected));
            if (sel.Count == 1 && sel[0].IsDir) items.Add(new("Open", () => _ = pane.Navigate(sel[0].Path), null, "Folder"));
            if (!remote && sel.Count == 1)
            {
                items.Add(new("Open with Default App", () => _ = OpenLocal(sel[0].Path), null, "External"));
                items.Add(new(OperatingSystem.IsMacOS() ? "Show in Finder" : "Show in File Manager", () => _ = OpenLocal(Path.GetDirectoryName(sel[0].Path)!), null, "Folder"));
            }
            items.Add(MI.Sep);
            items.Add(new("Rename", () => _ = Rename(pane), "F2", "Rename", sel.Count == 1, Global: false));
            items.Add(new("Delete", () => _ = Delete(pane), "Delete", "Trash", Global: false));
            if (remote) items.Add(new("Change Permissions…", () => _ = Chmod(), null, "Shield"));
            items.Add(new("Copy Path", () => _ = CopyText(string.Join("\n", sel.Select(e => e.Path))), null, "Copy"));
            items.Add(MI.Sep);
        }
        items.Add(new("New Folder", () => _ = NewFolder(pane), "F7", "FolderPlus"));
        items.Add(new("Refresh", () => _ = pane.Refresh(), "F5", "Refresh"));
        items.Add(new("Select All", pane.SelectAll, null, "SelectAll"));
        items.Add(new("Show Hidden Files", ToggleHidden, Checked: S.ShowHidden));
        return ToAvalonia(items);
    }

    private async Task ShowShortcuts()
    {
        var lines = AllMenuItems().Where(i => i.Keys != null).Select(i => $"{ShortcutLabel(i.Keys!),-14}  {i.Label}");
        var extra = new[]
        {
            $"{"Enter",-14}  Open folder / transfer file",
            $"{(OperatingSystem.IsMacOS() ? "⌫" : "Backspace"),-14}  Up one folder",
            $"{(OperatingSystem.IsMacOS() ? "⌘⌫" : "Delete"),-14}  Delete",
            $"{"F2",-14}  Rename",
        };
        await MessageDialog.Show(this, "Keyboard shortcuts", "Shortcuts work in both interfaces.", MessageKind.Info, string.Join("\n", lines.Concat(extra)));
    }
}
