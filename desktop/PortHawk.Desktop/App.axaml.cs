using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using PortHawk.Desktop.Services;

namespace PortHawk.Desktop;

public partial class App : Application
{
    /// <summary>Set by --self-test: where the results go.</summary>
    public static string? SelfTestOutput { get; private set; }
    public static string? SelfTestShots { get; private set; }
    public static bool IsSelfTest => SelfTestOutput != null;

    /// <summary>"5.0.0".</summary>
    public static string Version { get; } = typeof(App).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "0.0.0";
    public static string PlatformName => OperatingSystem.IsMacOS() ? "macOS" : OperatingSystem.IsLinux() ? "Linux" : "Windows";

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var args = desktop.Args ?? Array.Empty<string>();
            int st = Array.IndexOf(args, "--self-test");
            if (st >= 0 && st + 1 < args.Length)
            {
                SelfTestOutput = Path.GetFullPath(args[st + 1]);
                if (st + 2 < args.Length && !args[st + 2].StartsWith("--")) SelfTestShots = Path.GetFullPath(args[st + 2]);
                // The self-test never touches the user's own settings, sites or passwords.
                Paths.Folder = Path.Combine(Path.GetTempPath(), "PortHawk-selftest-" + Environment.ProcessId);
                if (Directory.Exists(Paths.Folder)) Directory.Delete(Paths.Folder, true);
                Credentials.Store = new MemoryCredentialStore();
            }
            SettingsService.Load();
            Theme.Apply(SettingsService.Current);
            SettingsService.Changed += () => Theme.Apply(SettingsService.Current);
            if (PlatformSettings != null)
                PlatformSettings.ColorValuesChanged += (_, _) =>
                {
                    if (SettingsService.Current.Theme == "system") SettingsService.Commit();
                };
            var window = new MainWindow();
            desktop.MainWindow = window;

            // macOS: About and Settings in the application menu.
            if (OperatingSystem.IsMacOS())
            {
                var about = new NativeMenuItem("About PortHawk");
                about.Click += (_, _) => _ = window.OpenSettings(Dialogs.SettingsWindow.Page.About);
                var settings = new NativeMenuItem("Settings…");
                settings.Click += (_, _) => _ = window.OpenSettings();
                var menu = new NativeMenu();
                menu.Items.Add(about);
                menu.Items.Add(new NativeMenuItemSeparator());
                menu.Items.Add(settings);
                NativeMenu.SetMenu(this, menu);
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}
