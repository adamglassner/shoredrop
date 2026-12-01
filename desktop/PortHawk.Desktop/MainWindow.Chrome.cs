using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using PortHawk.Desktop.Controls;
using PortHawk.Desktop.Services;
using AppTheme = PortHawk.Desktop.Services.Theme;

namespace PortHawk.Desktop;

/// <summary>The two looks: Hawkline (sidebar, pages) and Classic (menu bar, toolbar, panes over the queue).</summary>
public partial class MainWindow
{
    // quick connect
    private readonly ComboBox _qcProto = new() { Classes = { "qc" }, Width = 104, ItemsSource = Protocols.All.Select(p => p.Id == "ftpsi" ? "FTPS (implicit)" : p.Id == "ftps" ? "FTPS" : p.Label).ToList() };
    private readonly TextBox _qcHost = new() { Classes = { "qc" }, Watermark = "Server", MinWidth = 90 };
    private readonly TextBox _qcUser = new() { Classes = { "qc" }, Watermark = "User", MinWidth = 60 };
    private readonly TextBox _qcPass = new() { Classes = { "qc" }, Watermark = "Password", MinWidth = 60, PasswordChar = '•' };
    private readonly TextBox _qcPort = new() { Classes = { "qc" }, Watermark = "Port", Width = 66 };
    private readonly Button _qcConnect = new() { Classes = { "primary" }, Height = 32, Padding = new Thickness(14, 0), VerticalContentAlignment = VerticalAlignment.Center };
    private Grid? _qcRow;

    // classic
    private TextBlock? _statusLeft, _statusRight;
    private Ellipse? _statusDot;
    private ToggleButton? _tabTransfers, _tabLog;
    private ContentControl? _bottomContent;
    private Menu? _menuBar;

    // hawkline
    private StackPanel? _sidebar;
    private ContentControl? _pageHost;
    private TextBlock? _pageTitle, _pageSub;
    private Button? _syncButton, _disconnectButton;
    private Grid? _panes;
    private bool _sidebarQueued;

    private void BuildQuickConnect()
    {
        _qcProto.SelectedIndex = Math.Max(0, Array.FindIndex(Protocols.All, p => p.Id == (S.LastProtocol.Length > 0 ? S.LastProtocol : S.DefaultProtocol)));
        _qcHost.Text = S.LastHost;
        _qcUser.Text = S.LastUser;
        _qcPort.Text = S.LastPort > 0 ? S.LastPort.ToString() : "";
        _qcConnect.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new Icon("Plug", 15) { VerticalAlignment = VerticalAlignment.Center }, new TextBlock { Text = "Connect", VerticalAlignment = VerticalAlignment.Center } } };
        _qcConnect.Click += (_, _) => _ = QuickConnect();
        foreach (var tb in new[] { _qcHost, _qcUser, _qcPass, _qcPort })
            tb.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; _ = QuickConnect(); } };
        _qcProto.SelectionChanged += (_, _) => _qcPort.Watermark = Protocols.All[Math.Max(0, _qcProto.SelectedIndex)].Port.ToString();
        _qcPort.Watermark = Protocols.All[Math.Max(0, _qcProto.SelectedIndex)].Port.ToString();
        ToolTip.SetTip(_qcHost, "Server name or address — you can paste sftp://user@host:port");
        _qcRow = new Grid { ColumnSpacing = 6, VerticalAlignment = VerticalAlignment.Center };
        _qcRow.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        _qcRow.ColumnDefinitions.Add(new ColumnDefinition(2.2, GridUnitType.Star));
        _qcRow.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star) { MaxWidth = 170 });
        _qcRow.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star) { MaxWidth = 170 });
        _qcRow.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        _qcRow.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        int c = 0;
        foreach (var ctl in new Control[] { _qcProto, _qcHost, _qcUser, _qcPass, _qcPort, _qcConnect })
        {
            Grid.SetColumn(ctl, c++);
            _qcRow.Children.Add(ctl);
        }
    }

    private void BuildChrome()
    {
        _appliedInterface = S.Interface;
        foreach (var c in new Control[] { _local, _remote, _queueView, _logView, _qcRow! }) Detach(c);
        if (_panes != null) _panes.Children.Clear();
        _statusLeft = _statusRight = null;
        _statusDot = null;
        _sidebar = null;
        _menuBar = null;
        _panes = PanesGrid();
        Content = S.Interface == "classic" ? Classic() : Hawkline();
        RefreshChrome();
        UpdateStatus();
    }

    private void RefreshChrome()
    {
        _qcConnect.IsEnabled = !_connecting;
        if (_disconnectButton != null) _disconnectButton.IsVisible = Connected || _connecting;
        if (_syncButton != null)
        {
            _syncButton.IsEnabled = Connected;
            if (_syncButton is ToggleButton tb) tb.IsChecked = _sync;
        }
        if (S.Interface == "classic") RefreshClassic();
        else RefreshHawkline();
    }

    private Grid PanesGrid()
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions($"{S.Window.PaneSplit.ToString(System.Globalization.CultureInfo.InvariantCulture)}*,10,{(1 - S.Window.PaneSplit).ToString(System.Globalization.CultureInfo.InvariantCulture)}*") };
        var split = new GridSplitter { ResizeDirection = GridResizeDirection.Columns, Background = Brushes.Transparent };
        split.DragCompleted += (_, _) =>
        {
            var a = g.ColumnDefinitions[0].ActualWidth;
            var b = g.ColumnDefinitions[2].ActualWidth;
            if (a + b > 0) { S.Window.PaneSplit = Math.Clamp(a / (a + b), 0.2, 0.8); SettingsService.Save(); }
        };
        Grid.SetColumn(_local, 0);
        Grid.SetColumn(split, 1);
        Grid.SetColumn(_remote, 2);
        g.Children.Add(_local);
        g.Children.Add(split);
        g.Children.Add(_remote);
        return g;
    }

    // ================================================================== Classic

    private Control Classic()
    {
        var root = new DockPanel();

        _menuBar = new Menu { Padding = new Thickness(4, 2) };
        Res(_menuBar, BackgroundProperty, "Surface");
        foreach (var (title, items) in MenuModel())
        {
            var top = new MenuItem { Header = title };
            top.Items.Add(new MenuItem { Header = "…" }); // filled when opened
            top.SubmenuOpened += (_, _) =>
            {
                top.Items.Clear();
                foreach (var o in ToAvalonia(items())) top.Items.Add(o);
            };
            _menuBar.Items.Add(top);
        }
        DockPanel.SetDock(_menuBar, Dock.Top);
        root.Children.Add(_menuBar);

        // toolbar: site manager, quick connect, connection buttons
        var sites = ToolButton("Server", "Sites", "Site Manager", () => _ = OpenSiteManager());
        _disconnectButton = ToolButton("Unplug", null, "Disconnect", () => _ = Disconnect());
        var sync = new ToggleButton { Classes = { "flat", "tool" }, Content = new Icon("Sync", 16) };
        ToolTip.SetTip(sync, "Synchronized browsing");
        sync.Click += (_, _) => SetSync(sync.IsChecked == true);
        _syncButton = sync;
        var settings = ToolButton("Settings", null, "Settings", () => _ = OpenSettings());
        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Thickness(10, 8), ColumnSpacing = 10 };
        bar.Children.Add(sites);
        Grid.SetColumn(_qcRow!, 1);
        bar.Children.Add(_qcRow!);
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Children = { _disconnectButton, sync, settings } };
        Grid.SetColumn(right, 2);
        bar.Children.Add(right);
        var barBorder = new Border { Child = bar, BorderThickness = new Thickness(0, 1, 0, 1) };
        Res(barBorder, Border.BackgroundProperty, "Surface");
        Res(barBorder, Border.BorderBrushProperty, "Border");
        DockPanel.SetDock(barBorder, Dock.Top);
        root.Children.Add(barBorder);

        // status bar
        _statusDot = new Ellipse { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        _statusLeft = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        _statusRight = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        var status = new DockPanel { Margin = new Thickness(12, 4) };
        DockPanel.SetDock(_statusRight, Dock.Right);
        status.Children.Add(_statusRight);
        status.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { _statusDot, _statusLeft } });
        var statusBorder = new Border { Child = status, BorderThickness = new Thickness(0, 1, 0, 0) };
        Res(statusBorder, Border.BackgroundProperty, "Surface");
        Res(statusBorder, Border.BorderBrushProperty, "Border");
        Res(_statusLeft, TextBlock.ForegroundProperty, "TextSecondary");
        Res(_statusRight, TextBlock.ForegroundProperty, "TextSecondary");
        DockPanel.SetDock(statusBorder, Dock.Bottom);
        root.Children.Add(statusBorder);

        // panes over the queue / log
        _tabTransfers = BottomTab("Transfers", "transfers");
        _tabLog = BottomTab("Activity log", "log");
        _bottomContent = new ContentControl();
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(8, 6), Children = { _tabTransfers, _tabLog } };
        var bottomDock = new DockPanel();
        var tabsBorder = new Border { Child = tabs, BorderThickness = new Thickness(0, 0, 0, 1) };
        Res(tabsBorder, Border.BorderBrushProperty, "Border");
        DockPanel.SetDock(tabsBorder, Dock.Top);
        bottomDock.Children.Add(tabsBorder);
        bottomDock.Children.Add(_bottomContent);
        var bottom = new Border { Child = bottomDock, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), ClipToBounds = true };
        Res(bottom, Border.BackgroundProperty, "Surface");
        Res(bottom, Border.BorderBrushProperty, "Border");

        var main = new Grid { RowDefinitions = new RowDefinitions($"Auto,*,10,{Math.Clamp(S.Window.QueueHeight, 120, 600)}"), Margin = new Thickness(10, 10, 10, 10) };
        main.Children.Add(InfoBar());
        Grid.SetRow(_panes!, 1);
        main.Children.Add(_panes!);
        var split = new GridSplitter { ResizeDirection = GridResizeDirection.Rows, Background = Brushes.Transparent };
        split.DragCompleted += (_, _) => { S.Window.QueueHeight = (int)main.RowDefinitions[3].ActualHeight; SettingsService.Save(); };
        Grid.SetRow(split, 2);
        main.Children.Add(split);
        Grid.SetRow(bottom, 3);
        main.Children.Add(bottom);
        root.Children.Add(main);
        ShowBottom(_bottomTab);
        return root;
    }

    private ToggleButton BottomTab(string text, string key)
    {
        var b = new ToggleButton { Classes = { "flat" }, Padding = new Thickness(12, 5), Content = new TextBlock { Text = text } };
        b.Click += (_, _) => ShowBottom(key);
        return b;
    }

    private void ShowBottom(string key)
    {
        _bottomTab = key;
        if (_bottomContent == null) return;
        Detach(_queueView);
        Detach(_logView);
        _bottomContent.Content = key == "log" ? _logView : _queueView;
        _tabTransfers!.IsChecked = key == "transfers";
        _tabLog!.IsChecked = key == "log";
    }

    private void RefreshClassic() => UpdateTransferBadges();

    private void UpdateTransferBadges()
    {
        int n = _queue.Active;
        if (_tabTransfers?.Content is TextBlock t) t.Text = n > 0 ? $"Transfers ({n})" : "Transfers";
    }

    private Button ToolButton(string icon, string? text, string tip, Action run)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new Icon(icon, 16) { VerticalAlignment = VerticalAlignment.Center } } };
        if (text != null) content.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        var b = new Button { Classes = { "flat", text == null ? "tool" : "toolText" }, Content = content };
        ToolTip.SetTip(b, tip);
        b.Click += (_, _) => run();
        return b;
    }

    // ================================================================== Hawkline

    private Control Hawkline()
    {
        _sidebar = new StackPanel { Spacing = 2 };
        var sideScroll = new ScrollViewer { Content = _sidebar, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        var side = new Border { Width = 256, Padding = new Thickness(14, 16, 14, 14), Child = sideScroll };
        Res(side, Border.BackgroundProperty, "HawkSidebar");

        _pageTitle = new TextBlock { FontSize = 22, FontWeight = FontWeight.Bold };
        _pageSub = new TextBlock { FontSize = 12.5 };
        Res(_pageSub, TextBlock.ForegroundProperty, "TextSecondary");
        var sync = new ToggleButton { Classes = { "flat" }, Padding = new Thickness(10, 6), Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new Icon("Sync", 15) { VerticalAlignment = VerticalAlignment.Center }, new TextBlock { Text = "Sync browsing" } } } };
        sync.Click += (_, _) => SetSync(sync.IsChecked == true);
        ToolTip.SetTip(sync, "Open the matching folder on the other side when you change folders");
        _syncButton = sync;
        _disconnectButton = new Button { Classes = { "card" }, Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new Icon("Unplug", 15) { VerticalAlignment = VerticalAlignment.Center }, new TextBlock { Text = "Disconnect" } } } };
        _disconnectButton.Click += (_, _) => _ = Disconnect();
        var more = new Button { Classes = { "flat", "tool" }, Content = new Icon("More", 18) };
        ToolTip.SetTip(more, "More");
        var flyout = new MenuFlyout();
        flyout.Opening += (_, _) =>
        {
            flyout.Items.Clear();
            foreach (var (title, items) in MenuModel())
            {
                var sub = new MenuItem { Header = title };
                foreach (var o in ToAvalonia(items())) sub.Items.Add(o);
                flyout.Items.Add(sub);
            }
        };
        more.Flyout = flyout;
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center, Children = { sync, _disconnectButton, more } };
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        DockPanel.SetDock(actions, Dock.Right);
        header.Children.Add(actions);
        header.Children.Add(new StackPanel { Spacing = 2, Children = { _pageTitle, _pageSub } });

        _pageHost = new ContentControl();
        var main = new DockPanel { Margin = new Thickness(22, 18, 22, 18) };
        DockPanel.SetDock(header, Dock.Top);
        main.Children.Add(header);
        var info = InfoBar();
        DockPanel.SetDock(info, Dock.Top);
        main.Children.Add(info);
        main.Children.Add(_pageHost);

        var root = new DockPanel();
        DockPanel.SetDock(side, Dock.Left);
        root.Children.Add(side);
        root.Children.Add(main);
        ShowPage(_page);
        return root;
    }

    internal void ShowPage(string page)
    {
        _page = page;
        if (S.Interface == "classic")
        {
            if (page is "transfers" or "log") ShowBottom(page);
            return;
        }
        if (_pageHost == null) return;
        Detach(_queueView);
        Detach(_logView);
        if (_qcRow != null) Detach(_qcRow);
        Control content;
        if (page == "files")
        {
            var qcCard = new Border { Padding = new Thickness(10), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 12), Child = _qcRow };
            Res(qcCard, Border.BackgroundProperty, "Surface");
            Res(qcCard, Border.BorderBrushProperty, "Border");
            Detach(_panes!);
            var d = new DockPanel();
            DockPanel.SetDock(qcCard, Dock.Top);
            d.Children.Add(qcCard);
            d.Children.Add(_panes!);
            content = d;
        }
        else
        {
            Control inner = page == "log" ? _logView : _queueView;
            content = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), ClipToBounds = true, Child = inner };
            Res(content, Border.BackgroundProperty, "Surface");
            Res(content, Border.BorderBrushProperty, "Border");
        }
        _pageHost.Content = content;
        RefreshHawkline();
    }

    private void RefreshSidebarSoon()
    {
        if (_sidebarQueued) return;
        _sidebarQueued = true;
        Dispatcher.UIThread.Post(() => { _sidebarQueued = false; RefreshChrome(); }, DispatcherPriority.Background);
    }

    private (string Title, string Sub) PageTitle() => _page switch
    {
        "transfers" => ("Transfers", _queue.Items.Count == 0 ? "Uploads and downloads appear here" : $"{_queue.Active} in progress · {_queue.Items.Count(i => i.State == TransferState.Done)} done"),
        "log" => ("Activity log", "Connections, commands and transfers, with passwords hidden"),
        _ => ("Files", Connected ? $"{_target!.Display} · {_fs!.Description}" : _connecting ? "Connecting…" : "Connect to a server to see its files next to yours"),
    };

    private void RefreshHawkline()
    {
        if (_sidebar == null) return;
        var (title, sub) = PageTitle();
        _pageTitle!.Text = title;
        _pageSub!.Text = sub;

        _sidebar.Children.Clear();
        // logo
        var logo = new Image { Width = 30, Height = 30, Source = new Bitmap(AssetLoader.Open(new Uri("avares://PortHawk/Assets/porthawk-256.png"))) };
        var name = new TextBlock { Text = "PortHawk", FontSize = 19, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center };
        Res(name, TextBlock.ForegroundProperty, "HawkSidebarText");
        _sidebar.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(6, 0, 0, 16), Children = { logo, name } });

        var newConn = new Button { Classes = { "hawkPrimary" }, Content = SideContent("Plus", Connected ? "New connection" : "Quick Connect", null) };
        newConn.Click += (_, _) => { ShowPage("files"); _qcHost.Focus(); _qcHost.SelectAll(); };
        _sidebar.Children.Add(newConn);
        var search = new Button { Classes = { "hawkNav" }, Margin = new Thickness(0, 6, 0, 10), Content = SideContent("Search", "Site Manager", ShortcutLabel("Ctrl+S")) };
        Res(search, BackgroundProperty, "HawkSidebarCard");
        search.Click += (_, _) => _ = OpenSiteManager();
        _sidebar.Children.Add(search);

        int active = _queue.Active;
        foreach (var (key, icon, label, badge) in new[]
                 {
                     ("files", "Folder", "Files", (string?)null),
                     ("transfers", "Transfer", "Transfers", active > 0 ? active.ToString() : null),
                     ("log", "List", "Activity log", null),
                 })
        {
            var b = new Button { Classes = { "hawkNav" }, Content = SideContent(icon, label, badge, badge != null) };
            if (_page == key) b.Classes.Add("selected");
            b.Click += (_, _) => ShowPage(key);
            _sidebar.Children.Add(b);
        }

        // saved sites
        var head = new DockPanel { Margin = new Thickness(12, 18, 4, 4) };
        var headText = new TextBlock { Text = "SITES", FontSize = 11, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center };
        Res(headText, TextBlock.ForegroundProperty, "HawkSidebarMuted");
        var add = new Button { Classes = { "hawkNav" }, Padding = new Thickness(4), HorizontalAlignment = HorizontalAlignment.Right, Content = new Icon("Plus", 14) };
        ToolTip.SetTip(add, "Add a site");
        add.Click += (_, _) => _ = OpenSiteManager(newSite: true);
        DockPanel.SetDock(add, Dock.Right);
        head.Children.Add(add);
        head.Children.Add(headText);
        _sidebar.Children.Add(head);
        if (_sites.Sites.Count == 0)
        {
            var empty = new TextBlock { Text = "No saved sites yet", FontSize = 12.5, Margin = new Thickness(12, 4, 0, 4) };
            Res(empty, TextBlock.ForegroundProperty, "HawkSidebarMuted");
            _sidebar.Children.Add(empty);
        }
        foreach (var site in _sites.Sites.Take(30))
        {
            var s = site;
            bool current = Connected && _target?.SiteId == s.Id;
            var b = new Button { Classes = { "hawkNav" }, Padding = new Thickness(12, 7), Content = SideContent(s.Protocol == "ftp" ? "Unlock" : "Server", s.Name.Length > 0 ? s.Name : s.Host, null, small: true) };
            if (current) b.Classes.Add("selected");
            ToolTip.SetTip(b, $"{Protocols.Label(s.Protocol)} · {(s.User.Length > 0 ? s.User + "@" : "")}{s.Host}");
            b.Click += (_, _) => _ = ConnectSite(s);
            var menu = new ContextMenu();
            menu.Items.Add(new MenuItem { Header = "Connect" });
            ((MenuItem)menu.Items[0]!).Click += (_, _) => _ = ConnectSite(s);
            var edit = new MenuItem { Header = "Edit in Site Manager…" };
            edit.Click += (_, _) => _ = OpenSiteManager(select: s);
            menu.Items.Add(edit);
            b.ContextMenu = menu;
            _sidebar.Children.Add(b);
        }

        // connection card
        var card = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 10), Margin = new Thickness(0, 18, 0, 8) };
        Res(card, Border.BackgroundProperty, "HawkSidebarCard");
        var dot = new Ellipse { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        Res(dot, Shape.FillProperty, _connecting ? "Warning" : Connected ? (_fs!.IsSecure ? "Success" : "Warning") : "HawkSidebarMuted");
        var state = new TextBlock { Text = _connecting ? "Connecting…" : Connected ? "Connected" : "Not connected", FontWeight = FontWeight.SemiBold, FontSize = 13 };
        Res(state, TextBlock.ForegroundProperty, Connected ? "HawkHighlight" : "HawkSidebarText");
        var detail = new TextBlock
        {
            Text = Connected ? $"{_target!.Display}\n{(_fs!.IsSecure ? "Encrypted" : "Not encrypted")}" : "Pick a saved site or start a new connection",
            FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16, 2, 0, 0),
        };
        Res(detail, TextBlock.ForegroundProperty, "HawkSidebarMuted");
        card.Child = new StackPanel { Children = { new StackPanel { Orientation = Orientation.Horizontal, Children = { dot, state } }, detail } };
        _sidebar.Children.Add(card);

        var classic = new Button { Classes = { "hawkNav" }, Content = SideContent("Classic", "Classic interface", null) };
        classic.Click += (_, _) => SetInterface("classic");
        var theme = new Button { Classes = { "hawkNav" }, Content = SideContent(AppTheme.IsDark ? "Sun" : "Moon", AppTheme.IsDark ? "Light mode" : "Dark mode", null) };
        theme.Click += (_, _) => ToggleTheme();
        var settings = new Button { Classes = { "hawkNav" }, Content = SideContent("Settings", "Settings", ShortcutLabel("Ctrl+,")) };
        settings.Click += (_, _) => _ = OpenSettings();
        _sidebar.Children.Add(classic);
        _sidebar.Children.Add(theme);
        _sidebar.Children.Add(settings);
    }

    private static Control SideContent(string icon, string text, string? hint, bool badge = false, bool small = false)
    {
        var d = new DockPanel();
        var i = new Icon(icon, small ? 15 : 17) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 11, 0) };
        DockPanel.SetDock(i, Dock.Left);
        d.Children.Add(i);
        if (hint != null)
        {
            Control h;
            if (badge)
            {
                var bt = new TextBlock { Text = hint, FontSize = 11, FontWeight = FontWeight.Bold };
                Res(bt, TextBlock.ForegroundProperty, "AccentText");
                var bb = new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(7, 1), Child = bt, VerticalAlignment = VerticalAlignment.Center };
                Res(bb, Border.BackgroundProperty, "Accent");
                h = bb;
            }
            else
            {
                var ht = new TextBlock { Text = hint, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.75 };
                h = ht;
            }
            DockPanel.SetDock(h, Dock.Right);
            d.Children.Add(h);
        }
        d.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = small ? 13 : 14 });
        return d;
    }
}
