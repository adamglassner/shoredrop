using System.Text.Json;
using System.Text.Json.Serialization;

namespace PortHawk.Desktop.Services;

/// <summary>Where PortHawk keeps its files: ~/Library/Application Support/PortHawk on macOS, ~/.config/PortHawk on Linux.</summary>
public static class Paths
{
    public static string Folder { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create), "PortHawk");

    internal static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static T Read<T>(string name) where T : new()
    {
        try
        {
            var p = Path.Combine(Folder, name);
            if (File.Exists(p)) return JsonSerializer.Deserialize<T>(File.ReadAllText(p), Json) ?? new T();
        }
        catch { }
        return new T();
    }

    /// <summary>Writes a file next to the old one, then swaps it in, so a crash never leaves half a file.</summary>
    public static void Write<T>(string name, T value)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var p = Path.Combine(Folder, name);
            var tmp = p + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(value, Json));
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(tmp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.Move(tmp, p, true);
        }
        catch { /* best effort */ }
    }
}

/// <summary>
/// PortHawk's settings. The file and its field names are the same as the native PortHawk apps use, so a Mac that
/// ran PortHawk 1.x keeps its settings, sites and trusted servers.
/// </summary>
public sealed class AppSettings
{
    public string Theme { get; set; } = "system";          // system, light, dark
    public string Interface { get; set; } = "hawkline";    // hawkline, classic
    public string DefaultProtocol { get; set; } = "sftp";
    public int TimeoutSec { get; set; } = 30;
    public int MaxTransfers { get; set; } = 4;
    public string FtpMode { get; set; } = "passive";       // passive, active
    public string DownloadDir { get; set; } = DefaultDownloads();
    public string UploadDir { get; set; } = "";
    public bool ResumeTransfers { get; set; } = true;
    public bool SyncByDefault { get; set; }
    public bool ShowHidden { get; set; }
    public bool ConfirmDelete { get; set; } = true;
    public bool WarnPlainFtp { get; set; } = true;
    public string ExistsAction { get; set; } = "overwrite"; // overwrite, resume, skip
    public bool KeepAlive { get; set; } = true;
    [JsonPropertyName("plainFtpAcknowledged")] public List<string> PlainFtpOk { get; set; } = new();
    public string LastHost { get; set; } = "";
    public string LastUser { get; set; } = "";
    public int LastPort { get; set; }
    public string LastProtocol { get; set; } = "";
    public string LastLocalDir { get; set; } = "";
    public WindowPlacement Window { get; set; } = new();
    public bool CheckForUpdates { get; set; } = true;
    public DateTime LastUpdateCheck { get; set; }

    public static string DefaultDownloads()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var dl = Path.Combine(home, "Downloads");
        return Directory.Exists(dl) ? dl : home;
    }

    public void Normalize()
    {
        if (Theme is not ("light" or "dark" or "system")) Theme = "system";
        if (Interface != "classic") Interface = "hawkline";
        if (MaxTransfers is < 1 or > 10) MaxTransfers = 4;
        if (TimeoutSec is < 5 or > 600) TimeoutSec = 30;
        if (FtpMode != "active") FtpMode = "passive";
        if (ExistsAction is not ("overwrite" or "resume" or "skip")) ExistsAction = "overwrite";
        if (string.IsNullOrWhiteSpace(DownloadDir)) DownloadDir = DefaultDownloads();
        if (Window.PaneSplit is < 0.2 or > 0.8) Window.PaneSplit = 0.5;
        if (Window.W < 900) Window.W = 1320;
        if (Window.H < 600) Window.H = 860;
    }
}

public sealed class WindowPlacement
{
    [JsonPropertyName("X")] public int X { get; set; }
    [JsonPropertyName("Y")] public int Y { get; set; }
    [JsonPropertyName("W")] public int W { get; set; } = 1320;
    [JsonPropertyName("H")] public int H { get; set; } = 860;
    [JsonPropertyName("Maximized")] public bool Maximized { get; set; }
    [JsonPropertyName("PaneSplit")] public double PaneSplit { get; set; } = 0.5;
    [JsonPropertyName("QueueHeight")] public int QueueHeight { get; set; } = 250;
}

public static class SettingsService
{
    public static AppSettings Current { get; private set; } = new();

    /// <summary>Raised after a setting changed (the window re-applies the theme, interface and so on).</summary>
    public static event Action? Changed;

    public static void Load()
    {
        Current = Paths.Read<AppSettings>("settings.json");
        Current.Normalize();
    }

    public static void Save() => Paths.Write("settings.json", Current);

    /// <summary>Saves and tells the window to apply the change.</summary>
    public static void Commit()
    {
        Save();
        Changed?.Invoke();
    }

    public static bool PlainFtpAcknowledged(string host) =>
        Current.PlainFtpOk.Any(h => string.Equals(h, host, StringComparison.OrdinalIgnoreCase));
}
