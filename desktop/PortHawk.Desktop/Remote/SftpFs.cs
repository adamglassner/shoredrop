using PortHawk.Desktop.Services;
using Renci.SshNet;
using Renci.SshNet.Common;
using Renci.SshNet.Sftp;

namespace PortHawk.Desktop.Remote;

/// <summary>SFTP over SSH (SSH.NET). Host keys are checked against trust.json, like the native apps do.</summary>
public sealed class SftpFs : IRemoteFs
{
    private readonly ConnectTarget _t;
    private readonly TrustStore _trust;
    private readonly IConnectPrompts _prompts;
    private readonly ActivityLog _log;
    private SftpClient? _c;
    private string? _hostKeyProblem;

    public SftpFs(ConnectTarget t, TrustStore trust, IConnectPrompts prompts, ActivityLog log)
    {
        _t = t; _trust = trust; _prompts = prompts; _log = log;
    }

    public string Home { get; private set; } = "/";
    public bool IsSecure => true;
    public string Description { get; private set; } = "SFTP";

    private SftpClient C => _c ?? throw new RemoteException("Not connected.");

    public async Task ConnectAsync(CancellationToken ct)
    {
        var methods = new List<AuthenticationMethod>();
        if (!string.IsNullOrEmpty(_t.KeyFile))
        {
            PrivateKeyFile key;
            try { key = new PrivateKeyFile(_t.KeyFile, string.IsNullOrEmpty(_t.KeyPassphrase) ? null : _t.KeyPassphrase); }
            catch (SshPassPhraseNullOrEmptyException)
            {
                var pass = await _prompts.KeyPassphraseAsync(_t.KeyFile) ?? throw new OperationCanceledException();
                _t.KeyPassphrase = pass;
                try { key = new PrivateKeyFile(_t.KeyFile, pass); }
                catch (Exception e) { throw new RemoteException("The key file couldn't be opened with that passphrase.", e); }
            }
            catch (FileNotFoundException) { throw new RemoteException($"The key file {_t.KeyFile} wasn't found."); }
            catch (Exception e) { throw new RemoteException("The key file couldn't be read: " + e.Message, e); }
            methods.Add(new PrivateKeyAuthenticationMethod(_t.User, key));
        }
        if (!string.IsNullOrEmpty(_t.Password))
        {
            methods.Add(new PasswordAuthenticationMethod(_t.User, _t.Password));
            var kbd = new KeyboardInteractiveAuthenticationMethod(_t.User);
            kbd.AuthenticationPrompt += (_, e) =>
            {
                foreach (var p in e.Prompts) p.Response = _t.Password;
            };
            methods.Add(kbd);
        }
        if (methods.Count == 0) methods.Add(new NoneAuthenticationMethod(_t.User));

        var info = new ConnectionInfo(_t.Host, _t.EffectivePort, _t.User, methods.ToArray())
        {
            Timeout = TimeSpan.FromSeconds(_t.TimeoutSec),
        };
        var c = new SftpClient(info);
        if (_t.KeepAlive) c.KeepAliveInterval = TimeSpan.FromSeconds(30);
        c.OperationTimeout = TimeSpan.FromSeconds(Math.Max(_t.TimeoutSec, 30));
        c.HostKeyReceived += (_, e) => e.CanTrust = CheckHostKey(e.HostKeyName, e.FingerPrintSHA256);

        _log.Info($"Connecting to {_t.Host}:{_t.EffectivePort} (SFTP)…");
        try
        {
            await Task.Run(() => c.Connect(), ct);
        }
        catch (SshConnectionException) when (_hostKeyProblem != null)
        {
            c.Dispose();
            throw new RemoteException(_hostKeyProblem);
        }
        catch (SshAuthenticationException e)
        {
            c.Dispose();
            throw new RemoteException("The server didn't accept the user name and " + (string.IsNullOrEmpty(_t.KeyFile) ? "password." : "key.") + " (" + e.Message + ")", e);
        }
        catch (Exception e) when (e is not OperationCanceledException and not RemoteException)
        {
            c.Dispose();
            if (_hostKeyProblem != null) throw new RemoteException(_hostKeyProblem);
            throw new RemoteException(Friendly.Message(e), e);
        }
        _c = c;
        try { Home = c.WorkingDirectory; } catch { Home = "/"; }
        Description = $"SFTP · {c.ConnectionInfo.CurrentServerEncryption}";
        _log.Success($"Connected to {_t.Host} — SSH ({c.ConnectionInfo.ServerVersion}), encrypted with {c.ConnectionInfo.CurrentServerEncryption}.");
    }

    /// <summary>Runs on SSH.NET's thread during the handshake; the question to the person goes to the UI.</summary>
    private bool CheckHostKey(string type, string sha256)
    {
        var fp = $"{type} SHA256:{sha256}";
        var key = _t.TrustKey;
        if (_trust.HostKeys.TryGetValue(key, out var known))
        {
            if (known == fp) return true;
            bool ok = _prompts.TrustHostKeyAsync(key, type, "SHA256:" + sha256, known).GetAwaiter().GetResult();
            if (!ok) { _hostKeyProblem = "The server's identity key has changed, and you chose not to trust the new key. Not connected."; return false; }
        }
        else
        {
            bool ok = _prompts.TrustHostKeyAsync(key, type, "SHA256:" + sha256, null).GetAwaiter().GetResult();
            if (!ok) { _hostKeyProblem = "You chose not to trust this server. Not connected."; return false; }
        }
        _trust.HostKeys[key] = fp;
        _trust.Save();
        _log.Info($"Trusted host key {type} SHA256:{sha256} for {key}.");
        return true;
    }

    private static FileEntry Entry(ISftpFile f) => new()
    {
        Name = f.Name,
        Path = f.FullName,
        IsDir = f.IsDirectory,
        IsLink = f.IsSymbolicLink,
        Size = f.IsDirectory ? 0 : f.Length,
        Modified = f.LastWriteTime,
        Mode = (f.OwnerCanRead ? 0x100 : 0) | (f.OwnerCanWrite ? 0x80 : 0) | (f.OwnerCanExecute ? 0x40 : 0) |
               (f.GroupCanRead ? 0x20 : 0) | (f.GroupCanWrite ? 0x10 : 0) | (f.GroupCanExecute ? 0x8 : 0) |
               (f.OthersCanRead ? 0x4 : 0) | (f.OthersCanWrite ? 0x2 : 0) | (f.OthersCanExecute ? 0x1 : 0),
    };

    private Task<T> Run<T>(Func<T> f, CancellationToken ct) => Task.Run(() =>
    {
        try { return f(); }
        catch (SftpPermissionDeniedException e) { throw new RemoteException("Permission denied: " + e.Message, e); }
        catch (SftpPathNotFoundException e) { throw new RemoteException("Not found: " + e.Message, e); }
        catch (SshConnectionException e) { throw new RemoteException("The connection was lost: " + e.Message, e); }
    }, ct);

    private Task Run(Action f, CancellationToken ct) => Run(() => { f(); return 0; }, ct);

    public Task<List<FileEntry>> ListAsync(string path, CancellationToken ct) => Run(() =>
        C.ListDirectory(path).Where(f => f.Name is not ("." or "..")).Select(f =>
        {
            if (f.IsSymbolicLink)
            {
                try
                {
                    var a = C.GetAttributes(f.FullName); // follows the link
                    return new FileEntry { Name = f.Name, Path = f.FullName, IsDir = a.IsDirectory, IsLink = true, Size = a.IsDirectory ? 0 : a.Size, Modified = a.LastWriteTime, Mode = Entry(f).Mode };
                }
                catch { }
            }
            return Entry(f);
        }).ToList(), ct);

    public Task<FileEntry?> StatAsync(string path, CancellationToken ct) => Run<FileEntry?>(() =>
    {
        try
        {
            var a = C.GetAttributes(path);
            return new FileEntry { Name = RemotePath.Name(path), Path = path, IsDir = a.IsDirectory, Size = a.Size, Modified = a.LastWriteTime };
        }
        catch (SftpPathNotFoundException) { return null; }
    }, ct);

    public Task MakeDirAsync(string path, CancellationToken ct) => Run(() => C.CreateDirectory(path), ct);
    public Task DeleteFileAsync(string path, CancellationToken ct) => Run(() => C.DeleteFile(path), ct);
    public Task DeleteDirAsync(string path, CancellationToken ct) => Run(() => C.DeleteDirectory(path), ct);
    public Task RenameAsync(string from, string to, CancellationToken ct) => Run(() => C.RenameFile(from, to), ct);
    public Task ChmodAsync(string path, int mode, CancellationToken ct) => // SSH.NET takes the octal digits as a number: 755
        Run(() => C.ChangePermissions(path, short.Parse(Convert.ToString(mode & 0x1FF, 8))), ct);
    public Task NoopAsync(CancellationToken ct) => Run(() => { _ = C.WorkingDirectory; C.GetAttributes("."); }, ct);

    public Task DownloadAsync(string remote, Stream dest, long offset, Action<long> progress, CancellationToken ct) => Run(() =>
    {
        using var src = C.Open(remote, FileMode.Open, FileAccess.Read);
        if (offset > 0) src.Seek(offset, SeekOrigin.Begin);
        Copy(src, dest, progress, ct);
    }, ct);

    public Task UploadAsync(Stream src, string remote, bool append, Action<long> progress, CancellationToken ct) => Run(() =>
    {
        using var dst = C.Open(remote, append ? FileMode.Append : FileMode.Create, FileAccess.Write);
        Copy(src, dst, progress, ct);
    }, ct);

    internal static void Copy(Stream src, Stream dst, Action<long> progress, CancellationToken ct)
    {
        var buf = new byte[128 * 1024];
        long total = 0;
        int n;
        while ((n = src.Read(buf, 0, buf.Length)) > 0)
        {
            ct.ThrowIfCancellationRequested();
            dst.Write(buf, 0, n);
            total += n;
            progress(total);
        }
        dst.Flush();
    }

    public ValueTask DisposeAsync()
    {
        try { _c?.Disconnect(); } catch { }
        _c?.Dispose();
        _c = null;
        return ValueTask.CompletedTask;
    }
}
