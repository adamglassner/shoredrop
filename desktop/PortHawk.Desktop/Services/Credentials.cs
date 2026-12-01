using System.Diagnostics;
using System.Text;

namespace PortHawk.Desktop.Services;

/// <summary>Saved passwords live in the system's secure store, never in PortHawk's own files.</summary>
public interface ICredentialStore
{
    string Name { get; }
    bool Available { get; }
    Task<bool> SetAsync(string target, string user, string secret);
    Task<string?> GetAsync(string target);
    Task DeleteAsync(string target);
}

public static class Credentials
{
    public static ICredentialStore Store { get; set; } =
        OperatingSystem.IsMacOS() ? new MacKeychain() : SecretTool.Exists() ? new SecretTool() : new MemoryCredentialStore();

    /// <summary>
    /// PortHawk was called ShoreDrop before 1.1.0: a password saved under the old name is found and moved.
    /// </summary>
    public static async Task<string?> GetSitePasswordAsync(Site site)
    {
        var pw = await Store.GetAsync(site.CredentialTarget);
        if (pw != null) return pw;
        var old = "ShoreDrop/site/" + site.Id;
        pw = await Store.GetAsync(old);
        if (pw != null && await Store.SetAsync(site.CredentialTarget, site.User, pw)) await Store.DeleteAsync(old);
        return pw;
    }

    internal static async Task<(int Code, string Out)> RunAsync(string file, IEnumerable<string> args, string? stdin = null)
    {
        var psi = new ProcessStartInfo(file)
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            UseShellExecute = false, CreateNoWindow = true,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        if (stdin != null) await p.StandardInput.WriteAsync(stdin);
        p.StandardInput.Close();
        var output = await p.StandardOutput.ReadToEndAsync();
        await p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        return (p.ExitCode, output);
    }
}

/// <summary>
/// The macOS login Keychain, through the system's security tool. Passwords are passed on its standard input
/// (interactive mode), never on a command line where other programs could see them.
/// </summary>
public sealed class MacKeychain : ICredentialStore
{
    public string Name => "the macOS Keychain";
    public bool Available => true;

    private static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    public async Task<bool> SetAsync(string target, string user, string secret)
    {
        var cmd = $"add-generic-password -U -s {Quote(target)} -a {Quote(user)} -l {Quote(target)} -w {Quote(secret)}\n";
        var (code, _) = await Credentials.RunAsync("/usr/bin/security", new[] { "-i" }, cmd);
        return code == 0;
    }

    public async Task<string?> GetAsync(string target)
    {
        var (code, output) = await Credentials.RunAsync("/usr/bin/security", new[] { "find-generic-password", "-s", target, "-w" });
        return code == 0 ? output.TrimEnd('\n') : null;
    }

    public async Task DeleteAsync(string target) =>
        await Credentials.RunAsync("/usr/bin/security", new[] { "delete-generic-password", "-s", target });
}

/// <summary>The desktop keyring on Linux (GNOME Keyring, KWallet…) through libsecret's secret-tool.</summary>
public sealed class SecretTool : ICredentialStore
{
    public string Name => "your keyring";
    public bool Available => true;

    public static bool Exists() =>
        new[] { "/usr/bin/secret-tool", "/usr/local/bin/secret-tool", "/bin/secret-tool" }.Any(File.Exists);

    private static string Tool => new[] { "/usr/bin/secret-tool", "/usr/local/bin/secret-tool", "/bin/secret-tool" }.First(File.Exists);

    public async Task<bool> SetAsync(string target, string user, string secret)
    {
        try
        {
            var (code, _) = await Credentials.RunAsync(Tool, new[] { "store", "--label", target, "service", "PortHawk", "target", target, "user", user }, secret);
            return code == 0;
        }
        catch { return false; }
    }

    public async Task<string?> GetAsync(string target)
    {
        try
        {
            var (code, output) = await Credentials.RunAsync(Tool, new[] { "lookup", "service", "PortHawk", "target", target });
            return code == 0 && output.Length > 0 ? output.TrimEnd('\n') : null;
        }
        catch { return null; }
    }

    public async Task DeleteAsync(string target)
    {
        try { await Credentials.RunAsync(Tool, new[] { "clear", "service", "PortHawk", "target", target }); } catch { }
    }
}

/// <summary>
/// No secure store (Linux without a keyring): passwords are kept only while PortHawk runs, never written to disk.
/// </summary>
public sealed class MemoryCredentialStore : ICredentialStore
{
    private readonly Dictionary<string, string> _m = new();
    public string Name => "memory (until PortHawk closes)";
    public bool Available => false;
    public Task<bool> SetAsync(string target, string user, string secret) { _m[target] = secret; return Task.FromResult(true); }
    public Task<string?> GetAsync(string target) => Task.FromResult(_m.TryGetValue(target, out var v) ? v : null);
    public Task DeleteAsync(string target) { _m.Remove(target); return Task.CompletedTask; }
}
