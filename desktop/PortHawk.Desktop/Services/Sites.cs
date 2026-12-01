using System.Security.Cryptography;

namespace PortHawk.Desktop.Services;

/// <summary>A saved connection. Passwords are never stored here; they live in the system's secure store.</summary>
public sealed class Site
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Folder { get; set; } = "";       // "" for top level, "Work/Clients" for nested
    public string Protocol { get; set; } = "sftp";  // sftp, ftp, ftps (explicit), ftpsi (implicit)
    public string Host { get; set; } = "";
    public int Port { get; set; }
    public string Logon { get; set; } = "normal";   // normal, ask, anonymous, key
    public string User { get; set; } = "";
    public string? KeyFile { get; set; }
    public string? RemoteDir { get; set; }
    public string? LocalDir { get; set; }
    public string? TransferMode { get; set; }       // default, passive, active
    public string? Notes { get; set; }

    public string CredentialTarget => "PortHawk/site/" + Id;

    public Site Clone() => (Site)MemberwiseClone();
}

public sealed class SiteStore
{
    public List<string> Folders { get; set; } = new();
    public List<Site> Sites { get; set; } = new();

    public static string NewId() => Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();

    public static SiteStore Load()
    {
        var s = Paths.Read<SiteStore>("sites.json");
        s.Normalize();
        return s;
    }

    public void Save()
    {
        Normalize();
        Paths.Write("sites.json", this);
    }

    public static string CleanFolder(string? f) =>
        string.Join("/", (f ?? "").Split('/', '\\').Select(p => p.Trim()).Where(p => p.Length > 0));

    public void Normalize()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var folders = new List<string>();
        void Add(string f)
        {
            f = CleanFolder(f);
            while (f != "" && seen.Add(f))
            {
                folders.Add(f);
                int i = f.LastIndexOf('/');
                if (i < 0) break;
                f = f[..i];
            }
        }
        foreach (var f in Folders) Add(f);
        foreach (var s in Sites)
        {
            s.Folder = CleanFolder(s.Folder);
            Add(s.Folder);
            if (string.IsNullOrEmpty(s.Id)) s.Id = NewId();
        }
        folders.Sort(StringComparer.OrdinalIgnoreCase);
        Folders = folders;
        Sites = Sites.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public Site? Find(string id) => Sites.FirstOrDefault(s => s.Id == id);
}

/// <summary>Remembered SSH host keys and accepted FTPS certificates (trust.json, shared with the native apps).</summary>
public sealed class TrustStore
{
    public Dictionary<string, string> HostKeys { get; set; } = new(); // "host:port" -> "type SHA256:base64"
    public Dictionary<string, string> Certs { get; set; } = new();    // "host:port" -> sha256 hex of the certificate

    public static TrustStore Load() => Paths.Read<TrustStore>("trust.json");
    public void Save() => Paths.Write("trust.json", this);
}

public static class Protocols
{
    public static readonly (string Id, string Label, int Port)[] All =
    {
        ("sftp", "SFTP", 22), ("ftps", "FTPS (explicit)", 21), ("ftpsi", "FTPS (implicit)", 990), ("ftp", "FTP", 21),
    };

    public static string Label(string id) => All.FirstOrDefault(p => p.Id == id).Label ?? id.ToUpperInvariant();
    public static int DefaultPort(string id) => All.FirstOrDefault(p => p.Id == id) is { Port: > 0 } p ? p.Port : 22;
    public static string Scheme(string id) => id switch { "ftpsi" => "ftps", _ => id };
}
