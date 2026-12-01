using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using FluentFTP;
using FluentFTP.Exceptions;
using PortHawk.Desktop.Services;

namespace PortHawk.Desktop.Remote;

/// <summary>FTP and FTPS (explicit or implicit TLS) with FluentFTP.</summary>
public sealed class FtpFs : IRemoteFs
{
    private readonly ConnectTarget _t;
    private readonly TrustStore _trust;
    private readonly IConnectPrompts _prompts;
    private readonly ActivityLog _log;
    private AsyncFtpClient? _c;
    private string? _certProblem;

    public FtpFs(ConnectTarget t, TrustStore trust, IConnectPrompts prompts, ActivityLog log)
    {
        _t = t; _trust = trust; _prompts = prompts; _log = log;
    }

    public string Home { get; private set; } = "/";
    public bool IsSecure => _t.Protocol != "ftp";
    public string Description { get; private set; } = "FTP";

    private static readonly System.Text.RegularExpressions.Regex Timing = new(@"\s*\[(<?\d+(\.\d+)?\s*(ms|s|m|h|d)|[\d.]+d)\]$");

    private static string Tls(SslProtocols p) => p switch
    {
        SslProtocols.Tls13 => "TLS 1.3", SslProtocols.Tls12 => "TLS 1.2", _ => p.ToString().Replace("Tls", "TLS "),
    };

    private AsyncFtpClient C => _c ?? throw new RemoteException("Not connected.");

    public async Task ConnectAsync(CancellationToken ct)
    {
        bool anonymous = string.IsNullOrEmpty(_t.User);
        var config = new FtpConfig
        {
            EncryptionMode = _t.Protocol switch { "ftps" => FtpEncryptionMode.Explicit, "ftpsi" => FtpEncryptionMode.Implicit, _ => FtpEncryptionMode.None },
            DataConnectionType = _t.FtpMode == "active" ? FtpDataConnectionType.AutoActive : FtpDataConnectionType.AutoPassive,
            ConnectTimeout = _t.TimeoutSec * 1000,
            ReadTimeout = Math.Max(_t.TimeoutSec, 15) * 1000,
            DataConnectionConnectTimeout = _t.TimeoutSec * 1000,
            DataConnectionReadTimeout = Math.Max(_t.TimeoutSec, 15) * 1000,
            ValidateAnyCertificate = false,
            SslProtocols = SslProtocols.None, // the system's choice (TLS 1.2 / 1.3)
        };
        config.SocketKeepAlive = _t.KeepAlive;
        var c = new AsyncFtpClient(_t.Host, anonymous ? "anonymous" : _t.User, anonymous ? "porthawk@" : _t.Password, _t.EffectivePort, config);
        c.ValidateCertificate += (_, e) => e.Accept = CheckCertificate(e.Certificate, e.PolicyErrors);
        c.LegacyLogger = (level, msg) =>
        {
            if (string.IsNullOrWhiteSpace(msg)) return;
            foreach (var raw in msg.Split('\n'))
            {
                var line = Timing.Replace(raw.Trim(), "");
                if (line.Length == 0) continue;
                if (line.StartsWith("Command:", StringComparison.Ordinal)) _log.Add(LogKind.Command, line[8..].Trim());
                else if (line.StartsWith("Response:", StringComparison.Ordinal)) _log.Add(LogKind.Response, line[9..].Trim());
                else if (level == FtpTraceLevel.Error) _log.Add(LogKind.Warning, line);
            }
        };

        _log.Info($"Connecting to {_t.Host}:{_t.EffectivePort} ({Protocols.Label(_t.Protocol)})…");
        try
        {
            await Task.Run(() => c.Connect(ct), ct); // off the UI thread: the certificate question may need it
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            c.Dispose();
            if (_certProblem != null) throw new RemoteException(_certProblem, e);
            var inner = e;
            while (inner.InnerException != null && inner is not FtpAuthenticationException) inner = inner.InnerException;
            throw inner switch
            {
                FtpAuthenticationException => new RemoteException("The server didn't accept the user name and password.", e),
                AuthenticationException => new RemoteException("The secure (TLS) connection couldn't be set up: " + inner.Message, e),
                _ => new RemoteException(Friendly.Message(inner), e),
            };
        }
        _c = c;
        try { Home = await c.GetWorkingDirectory(ct); } catch { Home = "/"; }
        if (string.IsNullOrEmpty(Home)) Home = "/";
        Description = _t.Protocol == "ftp" ? "FTP (not encrypted)" : $"FTPS · {Tls(c.SslProtocol)}";
        if (_t.Protocol == "ftp") _log.Warn($"Connected to {_t.Host}. Plain FTP is not encrypted: passwords and files travel as readable text.");
        else _log.Success($"Connected to {_t.Host}, encrypted with {Tls(c.SslProtocol)}.");
    }

    /// <summary>On FluentFTP's thread during the TLS handshake; the question to the person goes to the UI.</summary>
    private bool CheckCertificate(X509Certificate cert, System.Net.Security.SslPolicyErrors errors)
    {
        var sha = Convert.ToHexString(SHA256.HashData(cert.GetRawCertData())).ToLowerInvariant();
        var key = _t.TrustKey;
        if (errors == System.Net.Security.SslPolicyErrors.None) return true;
        if (_trust.Certs.TryGetValue(key, out var known) && known == sha) return true;
        var c2 = new X509Certificate2(cert);
        string problem = errors.HasFlag(System.Net.Security.SslPolicyErrors.RemoteCertificateNameMismatch)
            ? "The certificate was issued for a different name."
            : c2.NotAfter < DateTime.Now ? "The certificate has expired."
            : "The certificate isn't signed by an authority this computer trusts (it may be self-signed).";
        bool ok = _prompts.TrustCertificateAsync(key, c2.Subject, c2.Issuer, sha, c2.NotAfter, problem, known != null).GetAwaiter().GetResult();
        if (!ok) { _certProblem = "You chose not to trust the server's certificate. Not connected."; return false; }
        _trust.Certs[key] = sha;
        _trust.Save();
        _log.Info($"Accepted certificate {sha[..16]}… for {key}.");
        return true;
    }

    private static async Task<T> Wrap<T>(Func<Task<T>> f)
    {
        try { return await f(); }
        catch (FtpCommandException e) { throw new RemoteException($"The server said: {e.Message} ({e.CompletionCode})", e); }
        catch (Exception e) when (e is not OperationCanceledException and not RemoteException)
        {
            throw new RemoteException(Friendly.Message(e.InnerException ?? e), e);
        }
    }

    private static Task Wrap(Func<Task> f) => Wrap(async () => { await f(); return 0; });

    public Task<List<FileEntry>> ListAsync(string path, CancellationToken ct) => Wrap(async () =>
    {
        var items = await C.GetListing(path, ct);
        return items.Where(i => i.Name is not ("." or ".."))
            .Select(i => new FileEntry
            {
                Name = i.Name,
                Path = string.IsNullOrEmpty(i.FullName) ? RemotePath.Combine(path, i.Name) : i.FullName,
                IsDir = i.Type == FtpObjectType.Directory || i.LinkObject?.Type == FtpObjectType.Directory,
                IsLink = i.Type == FtpObjectType.Link,
                Size = i.Type == FtpObjectType.Directory ? 0 : Math.Max(0, i.Size),
                Modified = i.Modified == DateTime.MinValue ? null : i.Modified,
                Mode = string.IsNullOrEmpty(i.RawPermissions) && i.Chmod == 0 ? -1 : Octal(i.Chmod),
            }).ToList();
    });

    /// <summary>FluentFTP gives permissions as the decimal digits of the octal number (755).</summary>
    private static int Octal(int chmod)
    {
        int r = 0, mul = 1;
        while (chmod > 0) { r += chmod % 10 * mul; mul *= 8; chmod /= 10; }
        return r;
    }

    public Task<FileEntry?> StatAsync(string path, CancellationToken ct) => Wrap<FileEntry?>(async () =>
    {
        if (await C.DirectoryExists(path, ct)) return new FileEntry { Name = RemotePath.Name(path), Path = path, IsDir = true };
        long size = await C.GetFileSize(path, -1, ct);
        if (size < 0 && !await C.FileExists(path, ct)) return null;
        return new FileEntry { Name = RemotePath.Name(path), Path = path, Size = Math.Max(0, size) };
    });

    public Task MakeDirAsync(string path, CancellationToken ct) => Wrap(() => C.CreateDirectory(path, false, ct));
    public Task DeleteFileAsync(string path, CancellationToken ct) => Wrap(() => C.DeleteFile(path, ct));
    public Task DeleteDirAsync(string path, CancellationToken ct) => Wrap(() => C.DeleteDirectory(path, ct));
    public Task RenameAsync(string from, string to, CancellationToken ct) => Wrap(() => C.Rename(from, to, ct));
    public Task ChmodAsync(string path, int mode, CancellationToken ct) => Wrap(() => C.Execute($"SITE CHMOD {Convert.ToString(mode, 8)} {path}", ct));
    public Task NoopAsync(CancellationToken ct) => Wrap(() => C.Execute("NOOP", ct));

    private sealed class Progress(Action<long> f) : IProgress<FtpProgress>
    {
        public void Report(FtpProgress value) => f(value.TransferredBytes);
    }

    public Task DownloadAsync(string remote, Stream dest, long offset, Action<long> progress, CancellationToken ct) => Wrap(async () =>
    {
        bool ok = await C.DownloadStream(dest, remote, offset, new Progress(progress), ct);
        if (!ok) throw new RemoteException("The download didn't complete.");
    });

    public Task UploadAsync(Stream src, string remote, bool append, Action<long> progress, CancellationToken ct) => Wrap(async () =>
    {
        var status = await C.UploadStream(src, remote, append ? FtpRemoteExists.Resume : FtpRemoteExists.Overwrite, false,
            new Progress(b => progress(b)), ct);
        if (status == FtpStatus.Failed) throw new RemoteException("The upload didn't complete.");
    });

    public async ValueTask DisposeAsync()
    {
        if (_c != null)
        {
            try { await _c.Disconnect(); } catch { }
            _c.Dispose();
            _c = null;
        }
    }
}
