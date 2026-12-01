using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using PortHawk.Desktop.Controls;
using PortHawk.Desktop.Services;

namespace PortHawk.Desktop.Dialogs;

/// <summary>Settings: the same pages as the Windows app. Changes apply straight away.</summary>
public sealed class SettingsWindow : Window
{
    public enum Page { General, Connection, Transfers, Appearance, Security, Updates, About }

    private static AppSettings S => SettingsService.Current;
    private readonly ContentControl _content = new();
    private readonly StackPanel _nav = new() { Spacing = 2 };
    private readonly MainWindow _main;

    public SettingsWindow() : this(null!, Page.General) { }

    public SettingsWindow(MainWindow main, Page page)
    {
        _main = main;
        Title = "Settings";
        Width = 780;
        Height = 560;
        MinWidth = 640;
        MinHeight = 440;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        MainWindow.Res(this, BackgroundProperty, "DialogBg");

        var navBorder = new Border
        {
            Width = 210, Padding = new Thickness(12, 18), BorderThickness = new Thickness(0, 0, 1, 0),
            Child = new StackPanel { Children = { new TextBlock { Text = "Settings", FontSize = 20, FontWeight = FontWeight.Bold, Margin = new Thickness(12, 4, 0, 14) }, _nav } },
        };
        MainWindow.Res(navBorder, Border.BackgroundProperty, "Surface2");
        MainWindow.Res(navBorder, Border.BorderBrushProperty, "Border");
        var grid = new DockPanel();
        DockPanel.SetDock(navBorder, Dock.Left);
        grid.Children.Add(navBorder);
        grid.Children.Add(new ScrollViewer { Content = _content, Padding = new Thickness(30, 24, 30, 24) });
        Content = grid;
        Show(page);
    }

    public void Show(Page page)
    {
        _nav.Children.Clear();
        foreach (var (p, icon) in new[]
                 {
                     (Page.General, "Settings"), (Page.Connection, "Plug"), (Page.Transfers, "Transfer"), (Page.Appearance, "Sun"),
                     (Page.Security, "Shield"), (Page.Updates, "Update"), (Page.About, "Info"),
                 })
        {
            var b = new Button
            {
                Classes = { "flat" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 8),
                Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { new Icon(icon, 16), new TextBlock { Text = p.ToString() } } },
            };
            if (p == page)
            {
                MainWindow.Res(b, BackgroundProperty, "AccentSoft");
                b.FontWeight = FontWeight.SemiBold;
            }
            b.Click += (_, _) => Show(p);
            _nav.Children.Add(b);
        }
        _content.Content = page switch
        {
            Page.General => GeneralPage(),
            Page.Connection => ConnectionPage(),
            Page.Transfers => TransfersPage(),
            Page.Appearance => AppearancePage(),
            Page.Security => SecurityPage(),
            Page.Updates => UpdatesPage(),
            _ => AboutPage(),
        };
    }

    private static TextBlock Heading(string t) => new() { Text = t, FontSize = 22, FontWeight = FontWeight.Bold, Margin = new Thickness(0, 0, 0, 6) };

    private static TextBlock Sub(string t) => new() { Text = t, FontSize = 14, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 18, 0, 6) };

    private static TextBlock Note(string t)
    {
        var n = new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Margin = new Thickness(0, 4, 0, 0), MaxWidth = 500, HorizontalAlignment = HorizontalAlignment.Left };
        MainWindow.Res(n, TextBlock.ForegroundProperty, "TextSecondary");
        return n;
    }

    private static Control Radios<T>(string group, (T Value, string Label)[] options, T current, Action<T> set)
    {
        var p = new StackPanel { Spacing = 4 };
        foreach (var (v, l) in options)
        {
            var r = new RadioButton { Content = l, GroupName = group + Guid.NewGuid(), IsChecked = Equals(v, current) };
            p.Children.Add(r);
        }
        var name = "g" + Guid.NewGuid().ToString("N");
        int i = 0;
        foreach (RadioButton r in p.Children)
        {
            var v = options[i++].Value;
            r.GroupName = name;
            r.IsCheckedChanged += (_, _) => { if (r.IsChecked == true) set(v); };
        }
        return p;
    }

    private static CheckBox Check(string text, bool value, Action<bool> set)
    {
        var c = new CheckBox { Content = text, IsChecked = value };
        c.IsCheckedChanged += (_, _) => set(c.IsChecked == true);
        return c;
    }

    private static NumericUpDown Number(int value, int min, int max, Action<int> set)
    {
        var n = new NumericUpDown { Value = value, Minimum = min, Maximum = max, Increment = 1, FormatString = "0", Width = 140, HorizontalAlignment = HorizontalAlignment.Left };
        n.ValueChanged += (_, _) => { if (n.Value is { } v) set((int)v); };
        return n;
    }

    private Control GeneralPage()
    {
        var protos = Protocols.All.Select(p => p.Label).ToList();
        var proto = new ComboBox { ItemsSource = protos, SelectedIndex = Math.Max(0, Array.FindIndex(Protocols.All, p => p.Id == S.DefaultProtocol)), Width = 240 };
        proto.SelectionChanged += (_, _) => { S.DefaultProtocol = Protocols.All[Math.Max(0, proto.SelectedIndex)].Id; SettingsService.Commit(); };
        var dl = new TextBox { Text = S.DownloadDir, IsReadOnly = true, Width = 340 };
        var browse = new Button { Content = "Choose…", Classes = { "card" }, Margin = new Thickness(8, 0, 0, 0) };
        browse.Click += async (_, _) =>
        {
            var f = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Download folder", AllowMultiple = false });
            if (f.Count > 0 && f[0].TryGetLocalPath() is { } p) { S.DownloadDir = p; dl.Text = p; SettingsService.Commit(); }
        };
        return new StackPanel
        {
            Children =
            {
                Heading("General"),
                Sub("New connections"),
                proto,
                Note("The protocol Quick Connect and new sites start with. SFTP is encrypted and works with most hosts."),
                Sub("This computer"),
                new StackPanel { Orientation = Orientation.Horizontal, Children = { dl, browse } },
                Note("Where the local pane opens when PortHawk starts for the first time."),
                Sub("Browsing"),
                Check("Show hidden files (names starting with a dot)", S.ShowHidden, v => { S.ShowHidden = v; SettingsService.Commit(); }),
                Check("Ask before deleting", S.ConfirmDelete, v => { S.ConfirmDelete = v; SettingsService.Commit(); }),
                Check("Turn on synchronized browsing when connecting", S.SyncByDefault, v => { S.SyncByDefault = v; SettingsService.Commit(); }),
                Note("Synchronized browsing opens the matching folder on the other side whenever you change folders."),
            },
        };
    }

    private Control ConnectionPage() => new StackPanel
    {
        Children =
        {
            Heading("Connection"),
            Sub("Time-out (seconds)"),
            Number(S.TimeoutSec, 5, 600, v => { S.TimeoutSec = v; SettingsService.Commit(); }),
            Note("How long PortHawk waits for a server to answer."),
            Sub("FTP transfer mode"),
            Radios("ftp", new[] { ("passive", "Passive (recommended)"), ("active", "Active") }, S.FtpMode, v => { S.FtpMode = v; SettingsService.Commit(); }),
            Note("Passive works through firewalls and home routers. Sites can override this."),
            Sub("Staying connected"),
            Check("Keep connections alive while idle", S.KeepAlive, v => { S.KeepAlive = v; SettingsService.Commit(); }),
            Check("Warn before connecting with plain (unencrypted) FTP", S.WarnPlainFtp, v => { S.WarnPlainFtp = v; SettingsService.Commit(); }),
        },
    };

    private Control TransfersPage() => new StackPanel
    {
        Children =
        {
            Heading("Transfers"),
            Sub("Simultaneous transfers"),
            Number(S.MaxTransfers, 1, 10, v => { S.MaxTransfers = v; SettingsService.Commit(); }),
            Note("Each runs on its own connection. Some servers limit how many connections you may open."),
            Sub("When a file already exists"),
            Radios("exists", new[] { ("overwrite", "Overwrite it"), ("resume", "Resume (continue a partial file)"), ("skip", "Skip it") }, S.ExistsAction,
                v => { S.ExistsAction = v; SettingsService.Commit(); }),
            Sub("Interrupted transfers"),
            Check("Resume paused or interrupted transfers where they stopped", S.ResumeTransfers, v => { S.ResumeTransfers = v; SettingsService.Commit(); }),
        },
    };

    private Control AppearancePage() => new StackPanel
    {
        Children =
        {
            Heading("Appearance"),
            Sub("Theme"),
            Radios("theme", new[] { ("system", $"Follow {App.PlatformName}"), ("light", "Light"), ("dark", "Dark") }, S.Theme, v => { S.Theme = v; SettingsService.Commit(); }),
            Sub("Interface"),
            Radios("ui", new[] { ("hawkline", "Hawkline — the Bytehawk sidebar look"), ("classic", "Classic — menus, toolbar and panes") }, S.Interface,
                v => { S.Interface = v; SettingsService.Commit(); }),
        },
    };

    private Control SecurityPage()
    {
        var trust = TrustStore.Load();
        var status = Note("");
        var forgetTrust = new Button { Content = "Forget trusted servers", Classes = { "card" }, Margin = new Thickness(0, 8, 0, 0) };
        forgetTrust.Click += async (_, _) =>
        {
            if (await MessageDialog.Ask(this, "Forget trusted servers?", "PortHawk will ask you to confirm each server's identity again on the next connection.", new[] { "Forget", "Cancel" }, 1, 1, MessageKind.Warning) != 0) return;
            new TrustStore().Save();
            _main?.ReloadTrust();
            status.Text = "Trusted servers forgotten.";
        };
        var removePw = new Button { Content = "Remove saved passwords", Classes = { "card" }, Margin = new Thickness(0, 8, 0, 0) };
        removePw.Click += async (_, _) =>
        {
            var sites = SiteStore.Load();
            if (await MessageDialog.Ask(this, "Remove saved passwords?", $"All passwords saved for your {sites.Sites.Count} site(s) will be deleted from {Credentials.Store.Name}.", new[] { "Remove", "Cancel" }, 1, 1, MessageKind.Warning) != 0) return;
            foreach (var s in sites.Sites)
            {
                await Credentials.Store.DeleteAsync(s.CredentialTarget);
                await Credentials.Store.DeleteAsync("ShoreDrop/site/" + s.Id);
            }
            status.Text = "Saved passwords removed.";
        };
        return new StackPanel
        {
            Children =
            {
                Heading("Security"),
                Sub("Passwords"),
                Note(Credentials.Store.Available
                    ? $"Saved passwords are kept in {Credentials.Store.Name}, never in PortHawk's own files."
                    : "No keyring is available, so PortHawk keeps passwords only until it closes. Install GNOME Keyring or KWallet (with secret-tool) to save them."),
                removePw,
                Sub("Trusted servers"),
                Note($"You've trusted {trust.HostKeys.Count} SSH server key(s) and {trust.Certs.Count} certificate(s). PortHawk warns you if a server's identity changes."),
                forgetTrust,
                status,
            },
        };
    }

    private Control UpdatesPage()
    {
        var status = Note(S.LastUpdateCheck == default ? "Not checked yet." : $"Last checked {S.LastUpdateCheck.ToLocalTime():MMMM d, yyyy h:mm tt}.");
        var check = new Button { Content = "Check now", Classes = { "card" }, Margin = new Thickness(0, 10, 0, 0) };
        check.Click += async (_, _) =>
        {
            check.IsEnabled = false;
            status.Text = "Checking…";
            status.Text = await Updates.DescribeLatestAsync();
            check.IsEnabled = true;
        };
        return new StackPanel
        {
            Children =
            {
                Heading("Updates"),
                Check("Check for updates when PortHawk starts", S.CheckForUpdates, v => { S.CheckForUpdates = v; SettingsService.Save(); }),
                Note($"You have PortHawk {App.Version} for {App.PlatformName}."),
                check,
                status,
            },
        };
    }

    private Control AboutPage()
    {
        var logo = new Image { Source = new Bitmap(AssetLoader.Open(new Uri("avares://PortHawk/Assets/porthawk-256.png"))), Width = 72, Height = 72, HorizontalAlignment = HorizontalAlignment.Left };
        var notes = new Button { Content = "What's new", Classes = { "card" }, Margin = new Thickness(0, 12, 0, 0) };
        notes.Click += (_, _) => _ = MessageDialog.ShowChangelog(this);
        var folder = new Button { Content = "Open settings folder", Classes = { "card" }, Margin = new Thickness(8, 12, 0, 0) };
        folder.Click += async (_, _) =>
        {
            Directory.CreateDirectory(Paths.Folder);
            await Launcher.LaunchUriAsync(new Uri("file://" + Paths.Folder));
        };
        return new StackPanel
        {
            Spacing = 2,
            Children =
            {
                logo,
                new TextBlock { Text = "PortHawk", FontSize = 24, FontWeight = FontWeight.Bold, Margin = new Thickness(0, 10, 0, 0) },
                Note($"Version {App.Version} for {App.PlatformName}"),
                Note("A file transfer app for SFTP, FTPS and FTP by Bytehawk Studio."),
                new StackPanel { Orientation = Orientation.Horizontal, Children = { notes, folder } },
                Sub("Open-source software"),
                Note("Avalonia UI — MIT licence, © The Avalonia Project."),
                Note("SSH.NET — MIT licence, © the SSH.NET contributors."),
                Note("FluentFTP — MIT licence, © Robin Rodricks and contributors."),
                Note("Lucide icons — ISC licence, © Lucide Contributors."),
                Note("Inter typeface — SIL Open Font Licence."),
            },
        };
    }
}
