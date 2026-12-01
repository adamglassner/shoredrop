using PortHawk.Desktop.Services;

namespace PortHawk.Desktop.Remote;

/// <summary>A file or folder on the server (or on this computer, for the local pane).</summary>
public sealed class FileEntry
{
    public string Name { get; init; } = "";
    public string Path { get; init; } = "";
    public bool IsDir { get; init; }
    public bool IsLink { get; init; }
    public long Size { get; init; }
    public DateTime? Modified { get; init; }
    public int Mode { get; init; } = -1;     // unix permission bits, -1 if unknown
    public bool IsParent { get; init; }      // the ".." row

    public string Perms => Mode < 0 ? "" : PermString(Mode, IsDir);

    public static string PermString(int mode, bool dir)
    {
        var c = new char[10];
        c[0] = dir ? 'd' : '-';
        const string rwx = "rwxrwxrwx";
        for (int i = 0; i < 9; i++) c[i + 1] = (mode & (1 << (8 - i))) != 0 ? rwx[i] : '-';
        return new string(c);
    }
}

/// <summary>Everything that can go wrong talking to a server, in words a person can act on.</summary>
public sealed class RemoteException : Exception
{
    public RemoteException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>Where to connect and how to sign in.</summary>
public sealed class ConnectTarget
{
    public string Protocol { get; set; } = "sftp";
    public string Host { get; set; } = "";
    public int Port { get; set; }
    public string User { get; set; } = "";
    public string Password { get; set; } = "";
    public string? KeyFile { get; set; }
    public string? KeyPassphrase { get; set; }
    public string FtpMode { get; set; } = "passive";
    public int TimeoutSec { get; set; } = 30;
    public bool KeepAlive { get; set; } = true;
    public string? SiteId { get; set; }
    public string? SiteName { get; set; }
    public string? RemoteDir { get; set; }
    public string? LocalDir { get; set; }

    public int EffectivePort => Port > 0 ? Port : Protocols.DefaultPort(Protocol);
    public string TrustKey => $"{Host}:{EffectivePort}";
    public string Display => $"{(User.Length > 0 ? User + "@" : "")}{Host}{(Port > 0 && Port != Protocols.DefaultPort(Protocol) ? ":" + Port : "")}";
    public ConnectTarget Clone() => (ConnectTarget)MemberwiseClone();
}

/// <summary>The questions a connection may need answered while it signs in (unknown host key, certificate…).</summary>
public interface IConnectPrompts
{
    /// <summary>An SSH server we have not seen before, or whose key changed. Returns true to trust it.</summary>
    Task<bool> TrustHostKeyAsync(string hostPort, string keyType, string fingerprint, string? previous);
    /// <summary>A TLS certificate the system does not trust. Returns true to accept it (and remember it).</summary>
    Task<bool> TrustCertificateAsync(string hostPort, string subject, string issuer, string sha256, DateTime notAfter, string problem, bool changed);
    /// <summary>The key file is protected by a passphrase. Null cancels.</summary>
    Task<string?> KeyPassphraseAsync(string keyFile);
}

/// <summary>One connection to a server. Not thread-safe: the browser and each transfer worker get their own.</summary>
public interface IRemoteFs : IAsyncDisposable
{
    string Home { get; }
    bool IsSecure { get; }
    string Description { get; }
    Task ConnectAsync(CancellationToken ct);
    Task<List<FileEntry>> ListAsync(string path, CancellationToken ct);
    Task<FileEntry?> StatAsync(string path, CancellationToken ct);
    Task MakeDirAsync(string path, CancellationToken ct);
    Task DeleteFileAsync(string path, CancellationToken ct);
    Task DeleteDirAsync(string path, CancellationToken ct);
    Task RenameAsync(string from, string to, CancellationToken ct);
    Task ChmodAsync(string path, int mode, CancellationToken ct);
    /// <summary>Copies the file at remote, from offset, into dest. progress gets the bytes copied so far (this call).</summary>
    Task DownloadAsync(string remote, Stream dest, long offset, Action<long> progress, CancellationToken ct);
    /// <summary>Writes src (from its current position) to remote; append continues a partial file.</summary>
    Task UploadAsync(Stream src, string remote, bool append, Action<long> progress, CancellationToken ct);
    Task NoopAsync(CancellationToken ct);
}

public static class RemoteFactory
{
    public static IRemoteFs Create(ConnectTarget t, TrustStore trust, IConnectPrompts prompts, ActivityLog log) =>
        t.Protocol == "sftp" ? new SftpFs(t, trust, prompts, log) : new FtpFs(t, trust, prompts, log);
}

public static class RemotePath
{
    public static string Combine(string dir, string name) =>
        dir.EndsWith('/') ? dir + name : dir + "/" + name;

    public static string Parent(string path)
    {
        if (path is "/" or "") return "/";
        path = path.TrimEnd('/');
        int i = path.LastIndexOf('/');
        return i <= 0 ? "/" : path[..i];
    }

    public static string Name(string path)
    {
        path = path.TrimEnd('/');
        int i = path.LastIndexOf('/');
        return i < 0 ? path : path[(i + 1)..];
    }

    public static string Normalize(string path, string cwd)
    {
        if (string.IsNullOrWhiteSpace(path)) return cwd;
        if (!path.StartsWith('/')) path = Combine(cwd, path);
        var parts = new List<string>();
        foreach (var p in path.Split('/'))
        {
            if (p is "" or ".") continue;
            if (p == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); continue; }
            parts.Add(p);
        }
        return "/" + string.Join("/", parts);
    }
}

/// <summary>Plain-language messages for the errors people actually meet.</summary>
public static class Friendly
{
    public static string Message(Exception e)
    {
        while (e is AggregateException { InnerException: { } inner }) e = inner;
        if (e is RemoteException) return e.Message;
        for (var i = e.InnerException; i != null; i = i.InnerException)
            if (i is System.Net.Sockets.SocketException) { e = i; break; }
        if (e is OperationCanceledException) return "Cancelled.";
        var m = e.Message;
        return e switch
        {
            System.Net.Sockets.SocketException se => se.SocketErrorCode switch
            {
                System.Net.Sockets.SocketError.HostNotFound or System.Net.Sockets.SocketError.NoData => "That server name couldn't be found. Check the spelling, or your internet connection.",
                System.Net.Sockets.SocketError.ConnectionRefused => "The server refused the connection. Check the port, and that the server is running.",
                System.Net.Sockets.SocketError.TimedOut => "The server didn't answer in time.",
                System.Net.Sockets.SocketError.NetworkUnreachable or System.Net.Sockets.SocketError.HostUnreachable => "The server can't be reached from this network.",
                _ => m,
            },
            TimeoutException => "The server didn't answer in time.",
            UnauthorizedAccessException => "Permission denied: " + m,
            IOException when m.Contains("No space", StringComparison.OrdinalIgnoreCase) => "There isn't enough disk space.",
            _ => m,
        };
    }
}
