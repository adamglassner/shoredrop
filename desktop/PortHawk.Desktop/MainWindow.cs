using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.Threading;
using PortHawk.Desktop.Controls;
using PortHawk.Desktop.Dialogs;
using PortHawk.Desktop.Remote;
using PortHawk.Desktop.Services;

namespace PortHawk.Desktop;

/// <summary>
/// PortHawk's window: this computer on the left, the server on the right, the transfer queue and activity log.
/// Two looks share the same parts: Hawkline (the Bytehawk sidebar) and Classic (menus, toolbar, panes).
/// </summary>
public partial class MainWindow : Window
{
    private static AppSettings S => SettingsService.Current;

    private readonly ActivityLog _log = new();
    private TrustStore _trust = TrustStore.Load();
    private SiteStore _sites = SiteStore.Load();
    private readonly UiPrompts _prompts;
    private readonly TransferQueue _queue;
    private readonly FilePane _local = new(false), _remote = new(true);
    private readonly QueueView _queueView;
    private readonly LogView _logView;
    private readonly DispatcherTimer _statusTimer, _keepAlive;

    private IRemoteFs? _fs;
    private ConnectTarget? _target, _lastTarget;
    private readonly SemaphoreSlim _fsLock = new(1, 1);
    private CancellationTokenSource? _connectCts;
    private bool _connecting;
    private FilePane _active;
    private string _page = "files";          // Hawkline page: files, transfers, log
    private string _bottomTab = "transfers"; // Classic bottom panel
    private bool _closing;

    /// <summary>Cmd on macOS, Ctrl elsewhere.</summary>
    internal static readonly KeyModifiers Primary = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

    public MainWindow()
    {
        Title = "PortHawk";
        Width = S.Window.W;
        Height = S.Window.H;
        MinWidth = 900;
        MinHeight = 600;
        if (S.Window.Maximized) WindowState = WindowState.Maximized;
        try { Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://PortHawk/Assets/porthawk-256.png"))); } catch { }

        _prompts = new UiPrompts(this);
        _queue = new TransferQueue(_log, _trust, _prompts);
        _queueView = new QueueView(_queue);
        _logView = new LogView(_log);
        _active = _remote;
        _queue.Finished += OnTransferFinished;
        _queue.Items.CollectionChanged += (_, _) => RefreshSidebarSoon();

        SetupPanes();
        BuildQuickConnect();

        AddHandler(KeyDownEvent, Window_KeyDown, RoutingStrategies.Tunnel);
        SettingsService.Changed += ApplySettings;
        Closing += MainWindow_Closing;

        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _statusTimer.Tick += (_, _) => UpdateStatus();
        _statusTimer.Start();
        _keepAlive = new DispatcherTimer { Interval = TimeSpan.FromSeconds(45) };
        _keepAlive.Tick += async (_, _) =>
        {
            if (_fs == null || !S.KeepAlive || !_fsLock.Wait(0)) return;
            try { await _fs.NoopAsync(CancellationToken.None); }
            catch (Exception e) { _log.Warn("Keep-alive failed: " + Friendly.Message(e)); }
            finally { _fsLock.Release(); }
        };
        _keepAlive.Start();

        BuildChrome();
        _log.Info($"PortHawk {App.Version} for {App.PlatformName}. Passwords are kept in {Credentials.Store.Name}.");

        Opened += async (_, _) =>
        {
            var start = S.LastLocalDir.Length > 0 && Directory.Exists(S.LastLocalDir) ? S.LastLocalDir : S.DownloadDir;
            try { await _local.Navigate(start); } catch { await SafeNavigate(_local, AppSettings.DefaultDownloads()); }
            if (App.IsSelfTest) { await RunSelfTestAsync(); return; }
            _ = Updates.CheckOnStartupAsync(this);
        };
    }

    /// <summary>Binds a property to one of the theme's colours, so it follows light/dark and Hawkline.</summary>
    internal static T Res<T>(T target, AvaloniaProperty property, string key) where T : AvaloniaObject
    {
        target.Bind(property, Application.Current!.GetResourceObservable(key));
        return target;
    }

    private bool Connected => _fs != null;

    // ================================================================== panes

    private void SetupPanes()
    {
        _local.Title = OperatingSystem.IsMacOS() ? "This Mac" : "This computer";
        _local.HomePath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        _local.Lister = FilePane.ListLocal;
        _remote.Title = "Server";
        _remote.Lister = async (path, ct) => await WithFs(fs => fs.ListAsync(path, ct));
        _remote.SetUnavailable("Not connected", "Pick a saved site or type a server above to connect.");

        foreach (var p in new[] { _local, _remote })
        {
            p.Activated += pane => _active = pane;
            p.FileOpened += (pane, e) => TransferEntries(pane, new List<FileEntry> { e }, pane == _local ? _remote.CurrentPath : _local.CurrentPath);
            p.Navigated += OnPaneNavigated;
            p.Command += (pane, cmd) => _ = PaneCommand(pane, cmd);
            p.Dropped += OnPaneDrop;
            p.MenuBuilder = PaneMenu;
        }
    }

    private static async Task SafeNavigate(FilePane pane, string path)
    {
        try { await pane.Navigate(path); } catch { }
    }

    /// <summary>Runs an operation on the browsing connection (one at a time; it isn't thread-safe).</summary>
    private async Task<T> WithFs<T>(Func<IRemoteFs, Task<T>> op)
    {
        var fs = _fs ?? throw new RemoteException("Not connected.");
        await _fsLock.WaitAsync();
        try { return await Task.Run(() => op(fs)); }
        finally { _fsLock.Release(); }
    }

    private Task WithFs(Func<IRemoteFs, Task> op) => WithFs(async fs => { await op(fs); return 0; });

    // ================================================================== settings

    private string _appliedInterface = "";

    private void ApplySettings()
    {
        if (_appliedInterface != S.Interface) BuildChrome();
        else RefreshChrome();
        _local.Fill();
        if (_remote.IsAvailable) _remote.Fill();
    }

    public void ReloadTrust()
    {
        var t = TrustStore.Load();
        _trust.HostKeys = t.HostKeys;
        _trust.Certs = t.Certs;
    }

    internal void SetInterface(string mode)
    {
        S.Interface = mode;
        SettingsService.Commit();
    }

    internal void SetTheme(string theme)
    {
        S.Theme = theme;
        SettingsService.Commit();
    }

    internal void ToggleTheme() => SetTheme(Services.Theme.IsDark ? "light" : "dark");

    private void ToggleHidden()
    {
        S.ShowHidden = !S.ShowHidden;
        SettingsService.Commit();
    }

    // ================================================================== info bar and status

    private readonly Border _infoBar = new() { IsVisible = false, Padding = new Thickness(14, 8), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBlock _infoText = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly Button _infoAction = new() { Classes = { "primary" }, Padding = new Thickness(12, 4), Margin = new Thickness(10, 0, 0, 0) };
    private Action? _infoRun;

    private Control InfoBar()
    {
        if (_infoBar.Child != null) { Detach(_infoBar); return _infoBar; }
        var close = new Button { Classes = { "flat", "tool" }, Width = 26, Height = 26, Content = new Icon("Close", 13), Margin = new Thickness(6, 0, 0, 0) };
        close.Click += (_, _) => _infoBar.IsVisible = false;
        _infoAction.Click += (_, _) => { _infoBar.IsVisible = false; _infoRun?.Invoke(); };
        var icon = new Icon("Info", 16) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        Res(icon, TextBlock.ForegroundProperty, "Accent");
        var d = new DockPanel();
        DockPanel.SetDock(icon, Dock.Left);
        DockPanel.SetDock(close, Dock.Right);
        DockPanel.SetDock(_infoAction, Dock.Right);
        d.Children.Add(icon);
        d.Children.Add(close);
        d.Children.Add(_infoAction);
        d.Children.Add(_infoText);
        _infoBar.Child = d;
        Res(_infoBar, Border.BackgroundProperty, "AccentSoft");
        return _infoBar;
    }

    public void ShowInfo(string text, string? actionLabel = null, Action? action = null)
    {
        _infoText.Text = text;
        _infoRun = action;
        _infoAction.IsVisible = action != null;
        _infoAction.Content = actionLabel;
        _infoBar.IsVisible = true;
    }

    private Task ShowError(string title, Exception e) =>
        MessageDialog.Show(this, title, Friendly.Message(e), MessageKind.Error);

    private void UpdateStatus()
    {
        Title = _target != null ? $"{_target.Display} — PortHawk" : "PortHawk";
        if (_statusLeft != null)
        {
            _statusLeft.Text = _connecting ? $"Connecting to {_target?.Host ?? S.LastHost}…" :
                _fs != null ? $"Connected to {_target!.Display} · {_fs.Description}" : "Not connected";
            int active = _queue.Active;
            var speed = _queue.TotalSpeed;
            _statusRight!.Text = active == 0 ? "No transfers" : $"{active} transfer{(active == 1 ? "" : "s")}" + (speed > 0 ? $" · {Format.Size((long)speed)}/s" : "");
            Res(_statusDot!, Shape.FillProperty, _connecting ? "Warning" : _fs != null ? (_fs.IsSecure ? "Success" : "Warning") : "TextDisabled");
        }
        UpdateTransferBadges();
    }

    // ================================================================== keyboard

    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled) return;
        foreach (var item in AllMenuItems())
        {
            if (item.Keys == null || !item.Global || item.Run == null || !item.Enabled) continue;
            var g = Gesture(item.Keys);
            if (g != null && g.Matches(e))
            {
                e.Handled = true;
                item.Run();
                return;
            }
        }
    }

    // ================================================================== closing

    private async void MainWindow_Closing(object? sender, WindowClosingEventArgs e)
    {
        if (_closing) return;
        if (_queue.Active > 0 && !App.IsSelfTest)
        {
            e.Cancel = true;
            int r = await MessageDialog.Ask(this, "Transfers are still running", $"{_queue.Active} transfer(s) haven't finished. Quit anyway?", new[] { "Quit", "Keep running" }, 1, 1, MessageKind.Warning);
            if (r != 0) return;
            _queue.CancelAll();
            _closing = true;
            SaveWindowState();
            Close();
            return;
        }
        _closing = true;
        SaveWindowState();
        _queue.CloseIdle();
        if (_fs != null) _ = _fs.DisposeAsync();
    }

    private void SaveWindowState()
    {
        if (App.IsSelfTest) return;
        S.Window.Maximized = WindowState == WindowState.Maximized;
        if (WindowState == WindowState.Normal)
        {
            S.Window.W = (int)Width;
            S.Window.H = (int)Height;
            S.Window.X = Position.X;
            S.Window.Y = Position.Y;
        }
        if (_local.CurrentPath.Length > 0) S.LastLocalDir = _local.CurrentPath;
        SettingsService.Save();
    }

    /// <summary>Takes a control out of whatever it's in, so the other layout can use it.</summary>
    internal static void Detach(Control c)
    {
        switch (c.Parent)
        {
            case Panel p: p.Children.Remove(c); break;
            case Decorator d: d.Child = null; break;
            case ContentControl cc: cc.Content = null; break;
            case ContentPresenter cp: cp.Content = null; break;
        }
    }
}
