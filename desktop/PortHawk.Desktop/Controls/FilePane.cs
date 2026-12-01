using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using PortHawk.Desktop.Remote;
using PortHawk.Desktop.Services;

namespace PortHawk.Desktop.Controls;

/// <summary>What was dropped on a pane: rows dragged from the other pane, or files from Finder / the file manager.</summary>
public sealed record PaneDrop(FilePane? Source, List<FileEntry> Entries, List<string> OsPaths, string TargetDir);

/// <summary>
/// A file list: this computer's files (left) or the server's (right). Folders first, sortable columns, a path box,
/// a filter, drag and drop between the panes and from the desktop, and a context menu supplied by the window.
/// </summary>
public sealed class FilePane : Border
{
    private static readonly DataFormat<string> PaneFormat = DataFormat.CreateInProcessFormat<string>("porthawk.pane");
    private static readonly Dictionary<string, FilePane> ById = new();

    public string Id { get; } = Guid.NewGuid().ToString("N");
    public bool IsRemote { get; }
    public string CurrentPath { get; private set; } = "";
    public List<FileEntry> Entries { get; private set; } = new();

    /// <summary>Lists a folder (the window supplies this: local disk or the server connection).</summary>
    public Func<string, CancellationToken, Task<List<FileEntry>>>? Lister { get; set; }
    public Func<FilePane, IEnumerable<object>>? MenuBuilder { get; set; }
    public string HomePath { get; set; } = "/";

    public event Action<FilePane>? Activated;
    public event Action<FilePane, FileEntry>? FileOpened;
    public event Action<FilePane, string>? Navigated;
    public event Action<FilePane, string>? Command;   // delete, rename, newfolder, transfer, refresh
    public event Action<FilePane, PaneDrop>? Dropped;

    private readonly TextBlock _title = new() { FontSize = 13.5, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly Icon _titleIcon;
    private readonly Border _badge = new() { CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 2), VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
    private readonly TextBlock _badgeText = new() { FontSize = 11.5, FontWeight = FontWeight.SemiBold };
    private readonly TextBox _path = new() { Classes = { "path" } };
    private readonly TextBox _filter = new() { Classes = { "path" }, Width = 150, Watermark = "Filter" };
    private readonly ListBox _list = new() { Classes = { "files" }, SelectionMode = SelectionMode.Multiple };
    private readonly TextBlock _footer = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _overlay = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Spacing = 8, IsVisible = false, MaxWidth = 360 };
    private readonly Icon _overlayIcon = new("Server", 40) { HorizontalAlignment = HorizontalAlignment.Center, StrokeWidth = 1.5 };
    private readonly TextBlock _overlayHead = new() { FontSize = 15, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _overlayText = new() { FontSize = 12.5, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly Grid _header;
    private readonly DockPanel _pathRow = new() { Margin = new Thickness(10, 0, 10, 8) };
    private readonly List<Button> _toolButtons = new();
    private string _sortKey = "name";
    private bool _sortAsc = true;
    private CancellationTokenSource? _loadCts;
    private bool _available = true;
    private PointerPressedEventArgs? _press;
    private Point _pressAt;
    private readonly HashSet<string> _restoreSelection = new();

    private static string Columns(bool remote) => remote ? "*,86,150,96" : "*,86,150,0";

    public FilePane(bool remote)
    {
        IsRemote = remote;
        ById[Id] = this;
        _titleIcon = new Icon(remote ? "Server" : "HardDrive", 16) { VerticalAlignment = VerticalAlignment.Center };
        MainWindow.Res(this, BackgroundProperty, "Surface");
        MainWindow.Res(this, BorderBrushProperty, "Border");
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(10);
        ClipToBounds = true;

        _badge.Child = _badgeText;
        MainWindow.Res(_titleIcon, TextBlock.ForegroundProperty, "Accent");
        var titleRow = new DockPanel { Margin = new Thickness(12, 10, 10, 6), LastChildFill = false };
        var titleLeft = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _titleIcon, _title, _badge } };
        titleRow.Children.Add(titleLeft);
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        DockPanel.SetDock(tools, Dock.Right);
        tools.Children.Add(Tool("ParentDir", "Up one folder", () => GoUp()));
        tools.Children.Add(Tool("Home", "Home folder", () => _ = Navigate(HomePath)));
        tools.Children.Add(Tool("Refresh", "Refresh", () => _ = Refresh()));
        tools.Children.Add(Tool("FolderPlus", "New folder", () => Command?.Invoke(this, "newfolder")));
        titleRow.Children.Add(tools);

        var pathRow = _pathRow;
        DockPanel.SetDock(_filter, Dock.Right);
        _filter.Margin = new Thickness(6, 0, 0, 0);
        pathRow.Children.Add(_filter);
        pathRow.Children.Add(_path);
        _path.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; _ = Navigate(_path.Text ?? ""); _list.Focus(); }
            else if (e.Key == Key.Escape) { _path.Text = CurrentPath; _list.Focus(); }
        };
        _filter.TextChanged += (_, _) => Fill();
        _filter.KeyDown += (_, e) => { if (e.Key == Key.Escape) { _filter.Text = ""; _list.Focus(); } };

        _header = new Grid { ColumnDefinitions = new ColumnDefinitions(Columns(remote)), Height = 26, Margin = new Thickness(0) };
        MainWindow.Res(_header, Panel.BackgroundProperty, "Surface2");
        BuildHeader();

        _list.ItemTemplate = new FuncDataTemplate<FileEntry>((e, _) => e == null ? new Panel() : Row(e), supportsRecycling: false);
        _list.DoubleTapped += (_, e) =>
        {
            if (e.Source is Visual v && v.FindAncestorOfType<ListBoxItem>() is { DataContext: FileEntry fe }) Open(fe);
        };
        _list.SelectionChanged += (_, _) => UpdateFooter();
        _list.KeyDown += List_KeyDown;
        _list.GotFocus += (_, _) => Activated?.Invoke(this);
        _path.GotFocus += (_, _) => Activated?.Invoke(this);
        _list.ContextMenu = new ContextMenu();
        _list.ContextMenu.Opening += (_, _) =>
        {
            Activated?.Invoke(this);
            _list.ContextMenu.Items.Clear();
            foreach (var i in MenuBuilder?.Invoke(this) ?? Array.Empty<object>()) _list.ContextMenu.Items.Add(i);
        };

        // Drag rows to the other pane; drop rows or desktop files here.
        _list.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.GetCurrentPoint(_list).Properties.IsLeftButtonPressed) { _press = e; _pressAt = e.GetPosition(_list); }
            Activated?.Invoke(this);
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        _list.AddHandler(PointerReleasedEvent, (_, _) => _press = null, RoutingStrategies.Tunnel, handledEventsToo: true);
        _list.AddHandler(PointerMovedEvent, async (_, e) =>
        {
            if (_press == null) return;
            var p = e.GetPosition(_list);
            if (Math.Abs(p.X - _pressAt.X) + Math.Abs(p.Y - _pressAt.Y) < 8 || Selected.Count == 0) return;
            var press = _press;
            _press = null;
            var dt = new DataTransfer();
            dt.Add(DataTransferItem.Create(PaneFormat, Id));
            try { await DragDrop.DoDragDropAsync(press, dt, DragDropEffects.Copy); } catch { }
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        DragDrop.SetAllowDrop(_list, true);
        _list.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            e.DragEffects = CanAccept(e) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        });
        _list.AddHandler(DragDrop.DropEvent, (_, e) => { OnDrop(e); e.Handled = true; });

        _overlay.Children.Add(_overlayIcon);
        _overlay.Children.Add(_overlayHead);
        _overlay.Children.Add(_overlayText);
        MainWindow.Res(_overlayIcon, TextBlock.ForegroundProperty, "TextTertiary");
        MainWindow.Res(_overlayText, TextBlock.ForegroundProperty, "TextSecondary");
        MainWindow.Res(_footer, TextBlock.ForegroundProperty, "TextSecondary");

        var footerBar = new Border { Padding = new Thickness(12, 5), Child = _footer, BorderThickness = new Thickness(0, 1, 0, 0) };
        MainWindow.Res(footerBar, Border.BorderBrushProperty, "Border");
        MainWindow.Res(footerBar, Border.BackgroundProperty, "Surface2");

        var listHost = new Panel { Children = { _list, _overlay } };
        var dock = new DockPanel();
        DockPanel.SetDock(titleRow, Dock.Top);
        DockPanel.SetDock(pathRow, Dock.Top);
        DockPanel.SetDock(_header, Dock.Top);
        DockPanel.SetDock(footerBar, Dock.Bottom);
        dock.Children.Add(titleRow);
        dock.Children.Add(pathRow);
        dock.Children.Add(_header);
        dock.Children.Add(footerBar);
        dock.Children.Add(listHost);
        Child = dock;
    }

    private Button Tool(string icon, string tip, Action run)
    {
        var b = new Button { Classes = { "flat", "tool" }, Width = 28, Height = 28, Content = new Icon(icon, 15) };
        ToolTip.SetTip(b, tip);
        b.Click += (_, _) => run();
        _toolButtons.Add(b);
        return b;
    }

    public string Title { get => _title.Text ?? ""; set => _title.Text = value; }

    /// <summary>The small label beside the title ("SFTP · encrypted", "FTP · not encrypted").</summary>
    public void SetBadge(string? text, string bg = "SuccessSoft", string fg = "Success")
    {
        _badge.IsVisible = text != null;
        _badgeText.Text = text;
        MainWindow.Res(_badge, Border.BackgroundProperty, bg);
        MainWindow.Res(_badgeText, TextBlock.ForegroundProperty, fg);
    }

    public void FocusList() => _list.Focus();
    public void FocusPath() { _path.Focus(); _path.SelectAll(); }
    public void FocusFilter() { _filter.Focus(); _filter.SelectAll(); }
    public bool IsAvailable => _available;
    public Control ListControl => _list;

    public List<FileEntry> Selected => _list.SelectedItems?.Cast<FileEntry>().Where(e => !e.IsParent).ToList() ?? new();

    public void SelectAll() => _list.SelectAll();

    public void SelectNames(IEnumerable<string> names)
    {
        var set = names.ToHashSet();
        _list.SelectedItems?.Clear();
        foreach (var e in _list.ItemsSource?.Cast<FileEntry>() ?? Enumerable.Empty<FileEntry>())
            if (set.Contains(e.Name)) _list.SelectedItems?.Add(e);
    }

    /// <summary>Not connected (remote pane): shows a message instead of the list.</summary>
    public void SetUnavailable(string head, string text, string icon = "Server")
    {
        _available = false;
        _loadCts?.Cancel();
        Entries = new();
        _list.ItemsSource = null;
        CurrentPath = "";
        _path.Text = "";
        _path.IsEnabled = _filter.IsEnabled = false;
        _pathRow.IsVisible = _header.IsVisible = false;
        foreach (var b in _toolButtons) b.IsEnabled = false;
        ShowOverlay(icon, head, text);
        _footer.Text = "";
    }

    private void ShowOverlay(string icon, string head, string text)
    {
        _overlayIcon.Kind = icon;
        _overlayHead.Text = head;
        _overlayText.Text = text;
        _overlayText.IsVisible = text.Length > 0;
        _overlay.IsVisible = true;
    }

    public async Task<bool> Navigate(string path, bool keepSelection = false)
    {
        if (Lister == null) return false;
        if (!_available)
        {
            _available = true;
            _path.IsEnabled = _filter.IsEnabled = true;
            _pathRow.IsVisible = _header.IsVisible = true;
            foreach (var b in _toolButtons) b.IsEnabled = true;
        }
        path = IsRemote ? RemotePath.Normalize(path, CurrentPath.Length > 0 ? CurrentPath : HomePath) : LocalPath(path);
        _loadCts?.Cancel();
        var cts = _loadCts = new CancellationTokenSource();
        _restoreSelection.Clear();
        if (keepSelection) foreach (var e in Selected) _restoreSelection.Add(e.Name);
        _footer.Text = "Loading…";
        try
        {
            var list = await Lister(path, cts.Token);
            if (cts.IsCancellationRequested) return false;
            bool changed = path != CurrentPath;
            CurrentPath = path;
            _path.Text = path;
            Entries = list;
            if (changed) _filter.Text = "";
            Fill();
            if (changed) Navigated?.Invoke(this, path);
            return true;
        }
        catch (OperationCanceledException) { return false; }
        catch (Exception e)
        {
            if (cts.IsCancellationRequested) return false;
            _path.Text = CurrentPath;
            _footer.Text = Friendly.Message(e);
            if (CurrentPath.Length == 0) ShowOverlay("Warning", "Couldn't open this folder", Friendly.Message(e));
            throw;
        }
    }

    private string LocalPath(string path)
    {
        if (path.StartsWith('~')) path = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + path[1..];
        if (!Path.IsPathRooted(path)) path = Path.Combine(CurrentPath.Length > 0 ? CurrentPath : HomePath, path);
        var full = Path.GetFullPath(path);
        return full.Length > 1 ? full.TrimEnd(Path.DirectorySeparatorChar) : full;
    }

    public Task Refresh() => CurrentPath.Length == 0 ? Task.CompletedTask : SafeNav(CurrentPath, true);

    private async Task SafeNav(string path, bool keep = false)
    {
        try { await Navigate(path, keep); } catch { }
    }

    public async void GoUp()
    {
        if (CurrentPath.Length == 0) return;
        var parent = IsRemote ? RemotePath.Parent(CurrentPath) : Path.GetDirectoryName(CurrentPath) ?? CurrentPath;
        if (parent == CurrentPath) return;
        var child = IsRemote ? RemotePath.Name(CurrentPath) : Path.GetFileName(CurrentPath);
        if (await SafeNavResult(parent)) SelectNames(new[] { child });
    }

    private async Task<bool> SafeNavResult(string path)
    {
        try { return await Navigate(path); } catch { return false; }
    }

    private void Open(FileEntry e)
    {
        if (e.IsParent) GoUp();
        else if (e.IsDir) _ = SafeNav(e.Path);
        else FileOpened?.Invoke(this, e);
    }

    private void List_KeyDown(object? sender, KeyEventArgs e)
    {
        bool cmd = e.KeyModifiers.HasFlag(OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control);
        switch (e.Key)
        {
            case Key.Enter when _list.SelectedItem is FileEntry fe:
                Open(fe); e.Handled = true; break;
            case Key.Back when !cmd:
            case Key.Up when cmd:
                GoUp(); e.Handled = true; break;
            case Key.Down when cmd && _list.SelectedItem is FileEntry fd:
                Open(fd); e.Handled = true; break;
            case Key.Delete:
            case Key.Back when cmd:
                Command?.Invoke(this, "delete"); e.Handled = true; break;
            case Key.F2:
                Command?.Invoke(this, "rename"); e.Handled = true; break;
        }
    }

    // ------------------------------------------------------------------ list contents

    private void BuildHeader()
    {
        _header.Children.Clear();
        var cols = new[] { ("name", "Name"), ("size", "Size"), ("date", "Modified"), ("perm", "Permissions") };
        for (int i = 0; i < cols.Length; i++)
        {
            if (i == 3 && !IsRemote) continue;
            var (key, label) = cols[i];
            var text = new TextBlock { Text = label, FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            MainWindow.Res(text, TextBlock.ForegroundProperty, "TextSecondary");
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { text } };
            if (_sortKey == key) content.Children.Add(new Icon(_sortAsc ? "ArrowUp" : "ChevronDown", 11) { VerticalAlignment = VerticalAlignment.Center });
            var b = new Button
            {
                Classes = { "flat" }, Content = content, CornerRadius = new CornerRadius(0), Padding = new Thickness(i == 0 ? 36 : 8, 0, 8, 0),
                HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalContentAlignment = i == 1 ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            };
            b.Click += (_, _) =>
            {
                if (_sortKey == key) _sortAsc = !_sortAsc; else { _sortKey = key; _sortAsc = true; }
                BuildHeader();
                Fill();
            };
            Grid.SetColumn(b, i);
            _header.Children.Add(b);
        }
    }

    public void Fill()
    {
        var filter = _filter.Text?.Trim() ?? "";
        bool hidden = SettingsService.Current.ShowHidden;
        IEnumerable<FileEntry> items = Entries;
        if (!hidden) items = items.Where(e => !e.Name.StartsWith('.'));
        if (filter.Length > 0) items = items.Where(e => e.Name.Contains(filter, StringComparison.OrdinalIgnoreCase));
        Func<FileEntry, IComparable> key = _sortKey switch
        {
            "size" => e => e.Size,
            "date" => e => e.Modified ?? DateTime.MinValue,
            "perm" => e => e.Mode,
            _ => e => e.Name.ToLowerInvariant(),
        };
        var dirs = items.Where(e => e.IsDir);
        var files = items.Where(e => !e.IsDir);
        dirs = _sortAsc ? dirs.OrderBy(key).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase) : dirs.OrderByDescending(key).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase);
        files = _sortAsc ? files.OrderBy(key).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase) : files.OrderByDescending(key).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase);
        var list = new List<FileEntry>();
        bool root = IsRemote ? CurrentPath == "/" : Path.GetDirectoryName(CurrentPath) == null;
        if (!root && filter.Length == 0) list.Add(new FileEntry { Name = "..", IsDir = true, IsParent = true, Path = "" });
        list.AddRange(dirs);
        list.AddRange(files);
        _list.ItemsSource = list;
        if (_restoreSelection.Count > 0)
        {
            SelectNames(_restoreSelection.ToList());
            _restoreSelection.Clear();
        }
        bool empty = list.Count(e => !e.IsParent) == 0;
        if (empty) ShowOverlay("Folder", filter.Length > 0 ? "No matches" : "This folder is empty", filter.Length > 0 ? $"Nothing here matches \"{filter}\"." : IsRemote ? "Drag files here to upload them." : "");
        else _overlay.IsVisible = false;
        if (empty && list.Count > 0) _overlay.Margin = new Thickness(0, 40, 0, 0); else _overlay.Margin = default;
        UpdateFooter();
    }

    private void UpdateFooter()
    {
        if (!_available) return;
        var sel = Selected;
        var all = Entries.Where(e => SettingsService.Current.ShowHidden || !e.Name.StartsWith('.')).ToList();
        if (sel.Count > 0)
        {
            long bytes = sel.Where(e => !e.IsDir).Sum(e => e.Size);
            _footer.Text = $"{sel.Count} of {all.Count} selected" + (bytes > 0 ? $" · {Format.Size(bytes)}" : "");
        }
        else
        {
            int d = all.Count(e => e.IsDir), f = all.Count - d;
            long bytes = all.Where(e => !e.IsDir).Sum(e => e.Size);
            _footer.Text = $"{Plural(d, "folder")}, {Plural(f, "file")}" + (bytes > 0 ? $" · {Format.Size(bytes)}" : "");
        }
    }

    private static string Plural(int n, string w) => $"{n} {w}{(n == 1 ? "" : "s")}";

    private Control Row(FileEntry e)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions(Columns(IsRemote)), Height = 28, Background = Brushes.Transparent };
        var icon = new Icon(e.IsParent ? "ParentDir" : e.IsDir ? "Folder" : "File", 16) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 8, 0) };
        MainWindow.Res(icon, TextBlock.ForegroundProperty, e.IsDir && !e.IsParent ? "Folder" : "FileLine");
        var name = new TextBlock { Text = e.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        if (e.IsLink) name.FontStyle = FontStyle.Italic;
        var nameCell = new DockPanel { Children = { icon, name } };
        DockPanel.SetDock(icon, Dock.Left);
        g.Children.Add(nameCell);
        if (!e.IsParent)
        {
            g.Children.Add(Cell(e.IsDir ? "" : Format.Size(e.Size), 1, HorizontalAlignment.Right));
            g.Children.Add(Cell(Format.Date(e.Modified), 2, HorizontalAlignment.Left));
            if (IsRemote) g.Children.Add(Cell(e.Perms, 3, HorizontalAlignment.Left, mono: true));
        }
        ToolTip.SetTip(g, e.IsParent ? "Up one folder" : e.Path);
        return g;
    }

    private static TextBlock Cell(string text, int col, HorizontalAlignment align, bool mono = false)
    {
        var t = new TextBlock { Text = text, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = align, Margin = new Thickness(8, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        if (mono) t.FontFamily = new FontFamily("Menlo, DejaVu Sans Mono, Consolas, monospace");
        MainWindow.Res(t, TextBlock.ForegroundProperty, "TextSecondary");
        Grid.SetColumn(t, col);
        return t;
    }

    // ------------------------------------------------------------------ drag and drop

    private bool CanAccept(DragEventArgs e)
    {
        if (!_available) return false;
        if (e.DataTransfer.TryGetValue(PaneFormat) is { } id) return id != Id && ById.ContainsKey(id);
        return IsRemote && e.DataTransfer.Contains(DataFormat.File);
    }

    private void OnDrop(DragEventArgs e)
    {
        if (!CanAccept(e)) return;
        string target = CurrentPath;
        if (e.Source is Visual v && v.FindAncestorOfType<ListBoxItem>() is { DataContext: FileEntry { IsDir: true, IsParent: false } dir }) target = dir.Path;
        if (e.DataTransfer.TryGetValue(PaneFormat) is { } id && ById.TryGetValue(id, out var src))
            Dropped?.Invoke(this, new PaneDrop(src, src.Selected, new(), target));
        else if (e.DataTransfer.TryGetFiles() is { } files)
            Dropped?.Invoke(this, new PaneDrop(null, new(), files.Select(f => f.TryGetLocalPath()).Where(p => p != null).Cast<string>().ToList(), target));
    }

    // ------------------------------------------------------------------ this computer

    /// <summary>Lists a folder on this computer.</summary>
    public static Task<List<FileEntry>> ListLocal(string path, CancellationToken ct) => Task.Run(() =>
    {
        var di = new DirectoryInfo(path);
        if (!di.Exists) throw new RemoteException($"The folder {path} doesn't exist.");
        var list = new List<FileEntry>();
        foreach (var fi in di.EnumerateFileSystemInfos())
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                bool isDir = fi is DirectoryInfo;
                bool link = fi.LinkTarget != null;
                if (link && fi.ResolveLinkTarget(true) is DirectoryInfo) isDir = true;
                int mode = -1;
                if (!OperatingSystem.IsWindows()) mode = (int)fi.UnixFileMode & 0x1FF;
                list.Add(new FileEntry
                {
                    Name = fi.Name, Path = fi.FullName, IsDir = isDir, IsLink = link, Mode = mode,
                    Size = fi is FileInfo f && !isDir ? f.Length : 0, Modified = fi.LastWriteTime,
                });
            }
            catch { /* unreadable entry */ }
        }
        return list;
    }, ct);
}
