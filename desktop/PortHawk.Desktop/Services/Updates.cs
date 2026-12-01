using System.Net.Http;
using System.Text.Json;
using PortHawk.Desktop.Dialogs;

namespace PortHawk.Desktop.Services;

/// <summary>
/// Looks for a newer PortHawk on GitHub. Windows, macOS and Linux share one version number and one release, so
/// "latest" is right for every platform; the download page opens in the browser.
/// </summary>
public static class Updates
{
    private const string LatestApi = "https://api.github.com/repos/adamglassner/shoredrop/releases/latest";

    private record Release(string Version, string Page, bool HasThisPlatform);

    private static async Task<Release?> FetchLatestAsync()
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("PortHawk/" + App.Version);
        using var doc = JsonDocument.Parse(await http.GetStringAsync(LatestApi));
        var root = doc.RootElement;
        string tag = root.GetProperty("tag_name").GetString() ?? "";
        string page = root.GetProperty("html_url").GetString() ?? "https://github.com/adamglassner/shoredrop/releases";
        string marker = OperatingSystem.IsMacOS() ? "-macOS-" : "-linux-";
        bool has = root.TryGetProperty("assets", out var assets) &&
                   assets.EnumerateArray().Any(a => (a.GetProperty("name").GetString() ?? "").Contains(marker, StringComparison.OrdinalIgnoreCase));
        return new Release(tag.TrimStart('v', 'V'), page, has);
    }

    public static bool IsNewer(string candidate, string current) =>
        System.Version.TryParse(candidate, out var a) && System.Version.TryParse(current, out var b) && a > b;

    /// <summary>At most once a day, quietly; shows the info bar when there's something newer.</summary>
    public static async Task CheckOnStartupAsync(MainWindow window)
    {
        var s = SettingsService.Current;
        if (!s.CheckForUpdates || App.IsSelfTest || DateTime.UtcNow - s.LastUpdateCheck < TimeSpan.FromHours(20)) return;
        try
        {
            var r = await FetchLatestAsync();
            s.LastUpdateCheck = DateTime.UtcNow;
            SettingsService.Save();
            if (r != null && r.HasThisPlatform && IsNewer(r.Version, App.Version))
                window.ShowInfo($"PortHawk {r.Version} is available.", "Download", () => _ = window.Launcher.LaunchUriAsync(new Uri(r.Page)));
        }
        catch { /* offline: try again next time */ }
    }

    public static async Task CheckNowAsync(MainWindow window)
    {
        Release? r = null;
        try { r = await FetchLatestAsync(); } catch { }
        SettingsService.Current.LastUpdateCheck = DateTime.UtcNow;
        SettingsService.Save();
        if (r == null)
            await MessageDialog.Show(window, "Updates", "PortHawk couldn't reach GitHub to check for updates. Check your internet connection and try again.", MessageKind.Warning);
        else if (r.HasThisPlatform && IsNewer(r.Version, App.Version))
        {
            if (await MessageDialog.Ask(window, "Updates", $"PortHawk {r.Version} is available (you have {App.Version}). Open the download page?",
                    new[] { "Download", "Not now" }, 0, 1) == 0)
                await window.Launcher.LaunchUriAsync(new Uri(r.Page));
        }
        else
            await MessageDialog.Show(window, "Updates", $"You have the latest version of PortHawk ({App.Version}).");
    }

    public static async Task<string> DescribeLatestAsync()
    {
        try
        {
            var r = await FetchLatestAsync();
            SettingsService.Current.LastUpdateCheck = DateTime.UtcNow;
            SettingsService.Save();
            if (r == null) return "Couldn't check.";
            return r.HasThisPlatform && IsNewer(r.Version, App.Version)
                ? $"PortHawk {r.Version} is available. Use Help › Check for updates to download it."
                : $"You have the latest version ({App.Version}).";
        }
        catch { return "PortHawk couldn't reach GitHub. Check your internet connection."; }
    }
}
