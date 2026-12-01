using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia.Threading;
using PortHawk.Desktop.Remote;

namespace PortHawk.Desktop.Services;

public enum TransferDir { Upload, Download }
public enum TransferState { Queued, Running, Paused, Done, Failed, Skipped, Cancelled }

/// <summary>One file in the transfer queue. Workers change its numbers; the queue view reads them on a timer.</summary>
public sealed class TransferItem
{
    private static int _next;
    public int Id { get; } = Interlocked.Increment(ref _next);
    public TransferDir Dir { get; init; }
    public string LocalPath { get; init; } = "";
    public string RemotePath { get; init; } = "";
    public long Size { get; set; }
    public long Transferred;
    public TransferState State { get; set; } = TransferState.Queued;
    public string? Error { get; set; }
    public double Speed { get; set; }      // bytes per second
    public ConnectTarget Target { get; init; } = new();
    public DateTime? Finished { get; set; }
    internal CancellationTokenSource? Cts;
    internal bool PauseRequested;

    public string Name => Dir == TransferDir.Upload ? Path.GetFileName(LocalPath) : RemotePath.Split('/').Last();
    public string From => Dir == TransferDir.Upload ? LocalPath : $"{Target.Host}:{RemotePath}";
    public string To => Dir == TransferDir.Upload ? $"{Target.Host}:{RemotePath}" : LocalPath;
    public bool IsFinished => State is TransferState.Done or TransferState.Failed or TransferState.Skipped or TransferState.Cancelled;
    public double Fraction => Size <= 0 ? (State == TransferState.Done ? 1 : 0) : Math.Clamp((double)Interlocked.Read(ref Transferred) / Size, 0, 1);
}

/// <summary>
/// Runs uploads and downloads in the background, several at once (Settings → Transfers), each on its own
/// connection. Items can be paused, resumed, cancelled and retried.
/// </summary>
public sealed class TransferQueue
{
    private readonly ActivityLog _log;
    private readonly TrustStore _trust;
    private readonly IConnectPrompts _prompts;
    private readonly Dictionary<string, Stack<IRemoteFs>> _idle = new();
    private readonly object _poolLock = new();
    private int _running;

    public ObservableCollection<TransferItem> Items { get; } = new();

    /// <summary>A file finished (on the UI thread): the panes refresh the folder it went into.</summary>
    public event Action<TransferItem>? Finished;
    public event Action? Changed;

    public TransferQueue(ActivityLog log, TrustStore trust, IConnectPrompts prompts)
    {
        _log = log; _trust = trust; _prompts = prompts;
    }

    public int Running => _running;
    public int Waiting => Items.Count(i => i.State == TransferState.Queued);
    public int Active => Items.Count(i => i.State is TransferState.Queued or TransferState.Running);
    public double TotalSpeed => Items.Where(i => i.State == TransferState.Running).Sum(i => i.Speed);

    public void Add(IEnumerable<TransferItem> items)
    {
        foreach (var i in items) Items.Add(i);
        Changed?.Invoke();
        Pump();
    }

    public void Pause(TransferItem i)
    {
        if (i.State == TransferState.Queued) i.State = TransferState.Paused;
        else if (i.State == TransferState.Running) { i.PauseRequested = true; i.Cts?.Cancel(); }
        Changed?.Invoke();
    }

    public void Resume(TransferItem i)
    {
        if (i.State is TransferState.Paused or TransferState.Failed or TransferState.Cancelled)
        {
            i.State = TransferState.Queued;
            i.Error = null;
            Changed?.Invoke();
            Pump();
        }
    }

    public void Cancel(TransferItem i)
    {
        if (i.State == TransferState.Running) { i.PauseRequested = false; i.Cts?.Cancel(); }
        else if (!i.IsFinished) { i.State = TransferState.Cancelled; i.Finished = DateTime.Now; }
        Changed?.Invoke();
    }

    public void PauseAll() { foreach (var i in Items.ToList()) if (!i.IsFinished) Pause(i); }
    public void ResumeAll() { foreach (var i in Items.ToList()) if (i.State == TransferState.Paused) Resume(i); }
    public void RetryFailed() { foreach (var i in Items.ToList()) if (i.State is TransferState.Failed) Resume(i); }
    public void CancelAll() { foreach (var i in Items.ToList()) if (!i.IsFinished) Cancel(i); }

    public void Remove(TransferItem i)
    {
        if (!i.IsFinished && i.State != TransferState.Paused) Cancel(i);
        Items.Remove(i);
        Changed?.Invoke();
    }

    public void ClearFinished()
    {
        foreach (var i in Items.Where(i => i.IsFinished).ToList()) Items.Remove(i);
        Changed?.Invoke();
    }

    private void Pump()
    {
        int max = SettingsService.Current.MaxTransfers;
        while (_running < max)
        {
            var next = Items.FirstOrDefault(i => i.State == TransferState.Queued);
            if (next == null) break;
            next.State = TransferState.Running;
            next.Cts = new CancellationTokenSource();
            _running++;
            _ = RunAsync(next);
        }
        Changed?.Invoke();
    }

    private static string PoolKey(ConnectTarget t) => $"{t.Protocol}://{t.User}@{t.Host}:{t.EffectivePort}";

    private async Task<IRemoteFs> TakeAsync(ConnectTarget t, CancellationToken ct)
    {
        lock (_poolLock)
            if (_idle.TryGetValue(PoolKey(t), out var s) && s.Count > 0) return s.Pop();
        var fs = RemoteFactory.Create(t.Clone(), _trust, _prompts, _log);
        await fs.ConnectAsync(ct);
        return fs;
    }

    private void Give(ConnectTarget t, IRemoteFs fs)
    {
        lock (_poolLock)
        {
            if (!_idle.TryGetValue(PoolKey(t), out var s)) _idle[PoolKey(t)] = s = new Stack<IRemoteFs>();
            if (s.Count < 10) { s.Push(fs); return; }
        }
        _ = fs.DisposeAsync();
    }

    /// <summary>Closes the transfer connections that are waiting for work (on disconnect).</summary>
    public void CloseIdle()
    {
        List<IRemoteFs> all;
        lock (_poolLock) { all = _idle.Values.SelectMany(s => s).ToList(); _idle.Clear(); }
        foreach (var fs in all) _ = fs.DisposeAsync();
    }

    private async Task RunAsync(TransferItem item)
    {
        var ct = item.Cts!.Token;
        IRemoteFs? fs = null;
        bool keep = false;
        try
        {
            fs = await Task.Run(() => TakeAsync(item.Target, ct), ct);
            await Task.Run(() => TransferAsync(fs, item, ct), ct);
            keep = true;
        }
        catch (OperationCanceledException)
        {
            keep = false;
            item.State = item.PauseRequested ? TransferState.Paused : TransferState.Cancelled;
            if (item.State == TransferState.Cancelled) _log.Info($"Cancelled {item.Name}.");
        }
        catch (Exception e)
        {
            item.State = TransferState.Failed;
            item.Error = Friendly.Message(e);
            _log.Error($"{(item.Dir == TransferDir.Upload ? "Upload" : "Download")} of {item.Name} failed: {item.Error}");
        }
        finally
        {
            item.Speed = 0;
            item.PauseRequested = false;
            if (fs != null)
            {
                if (keep) Give(item.Target, fs);
                else await fs.DisposeAsync();
            }
            if (item.IsFinished) item.Finished = DateTime.Now;
            Dispatcher.UIThread.Post(() =>
            {
                _running--;
                if (item.IsFinished) Finished?.Invoke(item);
                Pump();
            });
        }
    }

    private async Task TransferAsync(IRemoteFs fs, TransferItem item, CancellationToken ct)
    {
        var action = SettingsService.Current.ExistsAction;
        var sw = Stopwatch.StartNew();
        long lastBytes = 0;
        double lastT = 0;
        long offset = 0;
        void Progress(long bytes)
        {
            Interlocked.Exchange(ref item.Transferred, offset + bytes);
            double t = sw.Elapsed.TotalSeconds;
            if (t - lastT >= 0.5)
            {
                var inst = (offset + bytes - lastBytes) / (t - lastT);
                item.Speed = item.Speed <= 0 ? inst : item.Speed * 0.6 + inst * 0.4;
                lastBytes = offset + bytes;
                lastT = t;
            }
        }

        if (item.Dir == TransferDir.Download)
        {
            var st = await fs.StatAsync(item.RemotePath, ct);
            if (st != null && !st.IsDir) item.Size = st.Size;
            Directory.CreateDirectory(Path.GetDirectoryName(item.LocalPath)!);
            bool append = false;
            if (File.Exists(item.LocalPath))
            {
                long have = new FileInfo(item.LocalPath).Length;
                if (action == "skip") { Skip(item, "already here"); return; }
                if ((action == "resume" || SettingsService.Current.ResumeTransfers && item.Transferred > 0) && have > 0 && have <= item.Size)
                {
                    if (have == item.Size) { Skip(item, "already complete"); return; }
                    offset = have; append = true;
                }
            }
            lastBytes = offset;
            _log.Info($"Downloading {item.RemotePath}{(offset > 0 ? $" (resuming at {Format.Size(offset)})" : "")}…");
            await using (var dest = new FileStream(item.LocalPath, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 16))
                await fs.DownloadAsync(item.RemotePath, dest, offset, Progress, ct);
            item.Transferred = Math.Max(item.Size, new FileInfo(item.LocalPath).Length);
        }
        else
        {
            var info = new FileInfo(item.LocalPath);
            if (!info.Exists) throw new RemoteException($"{item.LocalPath} no longer exists.");
            item.Size = info.Length;
            bool append = false;
            var st = await fs.StatAsync(item.RemotePath, ct);
            if (st != null && !st.IsDir)
            {
                if (action == "skip") { Skip(item, "already on the server"); return; }
                if ((action == "resume" || SettingsService.Current.ResumeTransfers && item.Transferred > 0) && st.Size > 0 && st.Size <= item.Size)
                {
                    if (st.Size == item.Size) { Skip(item, "already complete"); return; }
                    offset = st.Size; append = true;
                }
            }
            lastBytes = offset;
            _log.Info($"Uploading {item.LocalPath} to {item.RemotePath}{(offset > 0 ? $" (resuming at {Format.Size(offset)})" : "")}…");
            await using var src = new FileStream(item.LocalPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16);
            src.Position = offset;
            await fs.UploadAsync(src, item.RemotePath, append, Progress, ct);
            item.Transferred = item.Size;
        }
        item.State = TransferState.Done;
        var secs = Math.Max(sw.Elapsed.TotalSeconds, 0.001);
        _log.Success($"{(item.Dir == TransferDir.Upload ? "Uploaded" : "Downloaded")} {item.Name} ({Format.Size(item.Size)} in {Format.Duration(secs)}, {Format.Size((long)((item.Size - offset) / secs))}/s).");
    }

    private void Skip(TransferItem item, string why)
    {
        item.State = TransferState.Skipped;
        item.Error = why;
        item.Transferred = item.Size;
        _log.Info($"Skipped {item.Name}: {why}.");
    }
}

public static class Format
{
    public static string Size(long b)
    {
        if (b < 1024) return b + " B";
        string[] u = { "KB", "MB", "GB", "TB" };
        double v = b;
        int i = -1;
        do { v /= 1024; i++; } while (v >= 1024 && i < u.Length - 1);
        return (v >= 100 ? v.ToString("0") : v >= 10 ? v.ToString("0.#") : v.ToString("0.##")) + " " + u[i];
    }

    public static string Duration(double secs)
    {
        if (secs < 1) return $"{secs * 1000:0} ms";
        if (secs < 60) return $"{secs:0.#} s";
        var t = TimeSpan.FromSeconds(secs);
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes}m" : $"{t.Minutes}m {t.Seconds}s";
    }

    /// <summary>12-hour times: "3:41 PM" today, "Mar 4, 3:41 PM" this year, "Mar 4, 2024" before.</summary>
    public static string Date(DateTime? d)
    {
        if (d is not { } t) return "";
        var now = DateTime.Now;
        if (t.Date == now.Date) return t.ToString("h:mm tt");
        if (t.Year == now.Year) return t.ToString("MMM d, h:mm tt");
        return t.ToString("MMM d, yyyy");
    }
}
