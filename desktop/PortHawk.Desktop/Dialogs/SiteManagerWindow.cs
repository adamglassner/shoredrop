using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using PortHawk.Desktop.Controls;
using PortHawk.Desktop.Services;

namespace PortHawk.Desktop.Dialogs;

/// <summary>
/// Saved sites: a searchable list on the left, the selected site's details on the right. Passwords go to the
/// Keychain / keyring, never into sites.json.
/// </summary>
public sealed class SiteManagerWindow : Window
{
    private readonly SiteStore _store;
    private readonly ListBox _list = new() { Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
    private readonly TextBox _search = new() { Watermark = "Search sites", Classes = { "qc" } };
    private readonly ContentControl _form = new();
    private Site? _site;
    private bool _dirty;

    // form fields
    private readonly TextBox _name = new(), _folder = new(), _host = new(), _port = new() { Width = 90 }, _user = new(), _pass = new() { PasswordChar = '•' };
    private readonly TextBox _key = new(), _remoteDir = new(), _localDir = new(), _notes = new() { AcceptsReturn = true, Height = 70, TextWrapping = TextWrapping.Wrap };
    private readonly ComboBox _proto = new() { ItemsSource = Protocols.All.Select(p => p.Label).ToList(), HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _logon = new() { ItemsSource = new[] { "Password", "Ask for password", "Anonymous", "Key file" }, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _mode = new() { ItemsSource = new[] { "Default", "Passive", "Active" }, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock _passNote = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private bool _hasSavedPassword;
    private bool _loading;

    /// <summary>The site to connect to when the window closes (Connect was clicked).</summary>
    public Site? ConnectTo { get; private set; }

    public SiteManagerWindow() : this(SiteStore.Load(), null) { }

    public SiteManagerWindow(SiteStore store, Site? select, Site? newFrom = null)
    {
        _store = store;
        Title = "Site Manager";
        Width = 860;
        Height = 600;
        MinWidth = 720;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        MainWindow.Res(this, BackgroundProperty, "DialogBg");

        _list.ItemTemplate = new FuncDataTemplate<object>((o, _) => o switch
        {
            Site s => SiteRow(s),
            string f => FolderRow(f),
            _ => new Panel(),
        }, supportsRecycling: false);
        _list.SelectionChanged += async (_, _) =>
        {
            if (_loading) return;
            if (_list.SelectedItem is Site s && s != _site) { await Commit(); Load(s); }
        };
        _list.DoubleTapped += async (_, _) => { if (_list.SelectedItem is Site) await Connect(); };
        _search.TextChanged += (_, _) => Fill();

        var newBtn = Btn("Plus", "New site", async () => { await Commit(); NewSite(); });
        var dupBtn = Btn("Copy", "Duplicate", async () =>
        {
            if (_site == null) return;
            await Commit();
            var c = _site.Clone();
            c.Id = SiteStore.NewId();
            c.Name += " copy";
            _store.Sites.Add(c);
            _store.Save();
            Fill();
            Load(c);
        });
        var delBtn = Btn("Trash", "Delete", async () =>
        {
            if (_site == null) return;
            if (await MessageDialog.Ask(this, "Delete site?", $"\"{_site.Name}\" will be removed from your saved sites, along with its saved password.", new[] { "Delete", "Cancel" }, 1, 1, MessageKind.Warning) != 0) return;
            await Credentials.Store.DeleteAsync(_site.CredentialTarget);
            _store.Sites.Remove(_site);
            _store.Save();
            _site = null;
            _dirty = false;
            Fill();
            if (_store.Sites.Count > 0) Load(_store.Sites[0]); else ShowEmpty();
        });
        var leftTools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { newBtn, dupBtn, delBtn } };

        var left = new DockPanel { Margin = new Thickness(14) };
        var leftHead = new StackPanel { Spacing = 10, Margin = new Thickness(0, 0, 0, 10), Children = { new TextBlock { Text = "Sites", FontSize = 20, FontWeight = FontWeight.Bold }, _search } };
        DockPanel.SetDock(leftHead, Dock.Top);
        DockPanel.SetDock(leftTools, Dock.Bottom);
        left.Children.Add(leftHead);
        left.Children.Add(leftTools);
        left.Children.Add(_list);
        var leftBorder = new Border { Width = 280, Child = left, BorderThickness = new Thickness(0, 0, 1, 0) };
        MainWindow.Res(leftBorder, Border.BackgroundProperty, "Surface2");
        MainWindow.Res(leftBorder, Border.BorderBrushProperty, "Border");

        var connect = new Button { Content = "Connect", Classes = { "primary" }, MinWidth = 100, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = true };
        connect.Click += async (_, _) => await Connect();
        var save = new Button { Content = "Save", Classes = { "card" }, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        save.Click += async (_, _) => { await Commit(); };
        var close = new Button { Content = "Close", Classes = { "card" }, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center, IsCancel = true };
        close.Click += async (_, _) => { await Commit(); Close(); };
        var bottom = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(24, 12, 24, 18), Children = { save, close, connect } };

        var right = new DockPanel();
        DockPanel.SetDock(bottom, Dock.Bottom);
        right.Children.Add(bottom);
        right.Children.Add(new ScrollViewer { Content = _form, Padding = new Thickness(26, 20, 26, 8) });

        var root = new DockPanel();
        DockPanel.SetDock(leftBorder, Dock.Left);
        root.Children.Add(leftBorder);
        root.Children.Add(right);
        Content = root;

        BuildForm();
        foreach (var tb in new[] { _name, _folder, _host, _port, _user, _pass, _key, _remoteDir, _localDir, _notes })
            tb.TextChanged += (_, _) => { if (!_loading) _dirty = true; };
        foreach (var cb in new[] { _proto, _logon, _mode })
            cb.SelectionChanged += (_, _) => { if (!_loading) { _dirty = true; UpdateVisibility(); } };
        _proto.SelectionChanged += (_, _) =>
        {
            if (_loading) return;
            var p = Protocols.All[Math.Max(0, _proto.SelectedIndex)];
            if (string.IsNullOrWhiteSpace(_port.Text) || Protocols.All.Any(x => x.Port.ToString() == _port.Text)) _port.Text = p.Port.ToString();
        };

        Fill();
        if (newFrom != null) { _store.Sites.Add(newFrom); _store.Normalize(); Fill(); Load(newFrom); _dirty = true; }
        else if (select != null && _store.Find(select.Id) is { } sel) Load(sel);
        else if (_store.Sites.Count > 0) Load(_store.Sites[0]);
        else ShowEmpty();
        Closing += async (_, _) => { if (_dirty) await Commit(); };
    }

    private static Button Btn(string icon, string tip, Action run)
    {
        var b = new Button { Classes = { "flat", "tool" }, Content = new Icon(icon, 16) };
        ToolTip.SetTip(b, tip);
        b.Click += (_, _) => run();
        return b;
    }

    private Control SiteRow(Site s)
    {
        var icon = new Icon(s.Protocol == "ftp" ? "Unlock" : "Server", 16) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(s.Folder.Length > 0 ? 14 : 0, 0, 10, 0) };
        MainWindow.Res(icon, TextBlock.ForegroundProperty, "Accent");
        var sub = new TextBlock { Text = $"{Protocols.Label(s.Protocol)} · {s.Host}", FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis };
        MainWindow.Res(sub, TextBlock.ForegroundProperty, "TextSecondary");
        var d = new DockPanel { Margin = new Thickness(0, 3) };
        DockPanel.SetDock(icon, Dock.Left);
        d.Children.Add(icon);
        d.Children.Add(new StackPanel { Children = { new TextBlock { Text = s.Name.Length > 0 ? s.Name : s.Host, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }, sub } });
        return d;
    }

    private static Control FolderRow(string f)
    {
        var t = new TextBlock { Text = f.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeight.Bold, Margin = new Thickness(0, 6, 0, 0) };
        MainWindow.Res(t, TextBlock.ForegroundProperty, "TextTertiary");
        return t;
    }

    private void Fill()
    {
        _loading = true;
        var q = _search.Text?.Trim() ?? "";
        var sites = _store.Sites.Where(s => q.Length == 0 || $"{s.Name} {s.Host} {s.User} {s.Folder}".Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        var items = new List<object>();
        items.AddRange(sites.Where(s => s.Folder.Length == 0));
        foreach (var g in sites.Where(s => s.Folder.Length > 0).GroupBy(s => s.Folder).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            items.Add(g.Key);
            items.AddRange(g);
        }
        _list.ItemsSource = items;
        _list.SelectedItem = _site != null && items.Contains(_site) ? _site : null;
        _loading = false;
    }

    private void ShowEmpty()
    {
        var b = new Button { Content = "Add a site", Classes = { "primary" }, HorizontalAlignment = HorizontalAlignment.Center };
        b.Click += (_, _) => NewSite();
        _form.Content = new StackPanel
        {
            Spacing = 10, Margin = new Thickness(0, 80, 0, 0), HorizontalAlignment = HorizontalAlignment.Center,
            Children =
            {
                new Icon("Server", 40) { StrokeWidth = 1.5, HorizontalAlignment = HorizontalAlignment.Center },
                new TextBlock { Text = "No saved sites yet", FontSize = 16, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center },
                new TextBlock { Text = "Save the servers you use so you can connect with one click.", HorizontalAlignment = HorizontalAlignment.Center },
                b,
            },
        };
    }

    private void NewSite()
    {
        var s = new Site { Id = SiteStore.NewId(), Name = "New site", Protocol = SettingsService.Current.DefaultProtocol, Port = Protocols.DefaultPort(SettingsService.Current.DefaultProtocol) };
        _store.Sites.Add(s);
        Fill();
        Load(s);
        _dirty = true;
        _name.Focus();
        _name.SelectAll();
    }

    private Control _formContent = null!;
    private StackPanel _passRow = null!, _keyRow = null!, _userRow = null!, _modeRow = null!;

    private void BuildForm()
    {
        static Control L(string text) { var t = new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 10, 0, 4) }; MainWindow.Res(t, TextBlock.ForegroundProperty, "TextSecondary"); return t; }
        StackPanel Field(string label, Control c) => new() { Children = { L(label), c } };
        var browseKey = new Button { Content = "Choose…", Classes = { "card" }, Margin = new Thickness(6, 0, 0, 0) };
        browseKey.Click += async (_, _) =>
        {
            var start = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Choose a private key", AllowMultiple = false,
                SuggestedStartLocation = Directory.Exists(start) ? await StorageProvider.TryGetFolderFromPathAsync(start) : null,
            });
            if (files.Count > 0 && files[0].TryGetLocalPath() is { } p) _key.Text = p;
        };
        var browseLocal = new Button { Content = "Choose…", Classes = { "card" }, Margin = new Thickness(6, 0, 0, 0) };
        browseLocal.Click += async (_, _) =>
        {
            var f = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Local folder", AllowMultiple = false });
            if (f.Count > 0 && f[0].TryGetLocalPath() is { } p) _localDir.Text = p;
        };
        static DockPanel WithButton(Control box, Button b) { var d = new DockPanel(); DockPanel.SetDock(b, Dock.Right); d.Children.Add(b); d.Children.Add(box); return d; }

        var hostRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,Auto") };
        var hostField = Field("Server", _host);
        var portField = Field("Port", _port);
        Grid.SetColumn(portField, 2);
        hostRow.Children.Add(hostField);
        hostRow.Children.Add(portField);
        _host.Watermark = "example.com";
        _user.Watermark = "user name";
        _remoteDir.Watermark = "Home folder";
        _localDir.Watermark = "Use the current folder";
        _folder.Watermark = "None (e.g. Work/Clients)";
        MainWindow.Res(_passNote, TextBlock.ForegroundProperty, "TextSecondary");

        _userRow = Field("User", _user);
        var forget = new Button { Content = "Forget saved password", Classes = { "flat" }, Padding = new Thickness(0, 4), FontSize = 12 };
        MainWindow.Res(forget, ForegroundProperty, "Accent");
        forget.Click += async (_, _) =>
        {
            if (_site == null) return;
            await Credentials.Store.DeleteAsync(_site.CredentialTarget);
            _hasSavedPassword = false;
            UpdatePassNote();
        };
        _passRow = new StackPanel { Children = { L("Password"), _pass, _passNote, forget } };
        _keyRow = Field("Key file", WithButton(_key, browseKey));
        _modeRow = Field("FTP transfer mode", _mode);

        _formContent = new StackPanel
        {
            MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 420,
            Children =
            {
                Field("Name", _name),
                Field("Protocol", _proto),
                hostRow,
                Field("Sign in with", _logon),
                _userRow,
                _passRow,
                _keyRow,
                new TextBlock { Text = "Advanced", FontSize = 14, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 22, 0, 0) },
                Field("Folder in the site list", _folder),
                Field("Open this server folder", _remoteDir),
                Field("Open this local folder", WithButton(_localDir, browseLocal)),
                _modeRow,
                Field("Notes", _notes),
            },
        };
    }

    private void UpdateVisibility()
    {
        int logon = _logon.SelectedIndex;
        _userRow.IsVisible = logon != 2;
        _passRow.IsVisible = logon is 0;
        _keyRow.IsVisible = logon == 3;
        _modeRow.IsVisible = _proto.SelectedIndex > 0;
    }

    private void UpdatePassNote()
    {
        _pass.Watermark = _hasSavedPassword ? "•••••••• (saved)" : "";
        _passNote.Text = Credentials.Store.Available
            ? (_hasSavedPassword ? $"A password is saved in {Credentials.Store.Name}. Type a new one to replace it." : $"Saved in {Credentials.Store.Name}, never in PortHawk's own files.")
            : "No keyring is available, so PortHawk keeps the password only until it closes.";
    }

    private async void Load(Site s)
    {
        _loading = true;
        _site = s;
        _name.Text = s.Name;
        _folder.Text = s.Folder;
        _proto.SelectedIndex = Math.Max(0, Array.FindIndex(Protocols.All, p => p.Id == s.Protocol));
        _host.Text = s.Host;
        _port.Text = s.Port > 0 ? s.Port.ToString() : Protocols.DefaultPort(s.Protocol).ToString();
        _logon.SelectedIndex = s.Logon switch { "ask" => 1, "anonymous" => 2, "key" => 3, _ => 0 };
        _user.Text = s.User;
        _pass.Text = "";
        _key.Text = s.KeyFile ?? "";
        _remoteDir.Text = s.RemoteDir ?? "";
        _localDir.Text = s.LocalDir ?? "";
        _mode.SelectedIndex = s.TransferMode switch { "passive" => 1, "active" => 2, _ => 0 };
        _notes.Text = s.Notes ?? "";
        _form.Content = _formContent;
        _list.SelectedItem = s;
        UpdateVisibility();
        _dirty = false;
        _loading = false;
        _hasSavedPassword = false;
        UpdatePassNote();
        try { _hasSavedPassword = await Credentials.GetSitePasswordAsync(s) != null; } catch { }
        if (_site == s) UpdatePassNote();
    }

    /// <summary>Saves the form into the site (and its password into the secure store).</summary>
    private async Task Commit()
    {
        if (_site == null || !_dirty) return;
        var s = _site;
        s.Name = (_name.Text ?? "").Trim();
        s.Folder = SiteStore.CleanFolder(_folder.Text);
        s.Protocol = Protocols.All[Math.Max(0, _proto.SelectedIndex)].Id;
        var host = (_host.Text ?? "").Trim();
        // "sftp://user@host:2222" pasted into the server box
        if (Uri.TryCreate(host, UriKind.Absolute, out var u) && u.Host.Length > 0 && host.Contains("://"))
        {
            host = u.Host;
            if (!u.IsDefaultPort) _port.Text = u.Port.ToString();
            if (u.UserInfo.Length > 0 && string.IsNullOrWhiteSpace(_user.Text)) _user.Text = Uri.UnescapeDataString(u.UserInfo.Split(':')[0]);
        }
        s.Host = host;
        s.Port = int.TryParse(_port.Text, out var port) && port is > 0 and < 65536 ? port : Protocols.DefaultPort(s.Protocol);
        s.Logon = _logon.SelectedIndex switch { 1 => "ask", 2 => "anonymous", 3 => "key", _ => "normal" };
        s.User = s.Logon == "anonymous" ? "" : (_user.Text ?? "").Trim();
        s.KeyFile = s.Logon == "key" && !string.IsNullOrWhiteSpace(_key.Text) ? _key.Text.Trim() : null;
        s.RemoteDir = string.IsNullOrWhiteSpace(_remoteDir.Text) ? null : _remoteDir.Text.Trim();
        s.LocalDir = string.IsNullOrWhiteSpace(_localDir.Text) ? null : _localDir.Text.Trim();
        s.TransferMode = _mode.SelectedIndex switch { 1 => "passive", 2 => "active", _ => null };
        s.Notes = string.IsNullOrWhiteSpace(_notes.Text) ? null : _notes.Text;
        if (s.Name.Length == 0) s.Name = s.Host.Length > 0 ? s.Host : "New site";
        var pw = _pass.Text ?? "";
        if (s.Logon == "normal" && pw.Length > 0)
        {
            if (await Credentials.Store.SetAsync(s.CredentialTarget, s.User, pw)) { _hasSavedPassword = true; _pass.Text = ""; }
        }
        else if (s.Logon != "normal") await Credentials.Store.DeleteAsync(s.CredentialTarget);
        _store.Save();
        _dirty = false;
        Fill();
        UpdatePassNote();
    }

    private async Task Connect()
    {
        if (_site == null) return;
        await Commit();
        if (string.IsNullOrWhiteSpace(_site.Host))
        {
            await MessageDialog.Show(this, "Server needed", "Type the server's address first.", MessageKind.Warning);
            return;
        }
        ConnectTo = _site;
        Close();
    }
}
