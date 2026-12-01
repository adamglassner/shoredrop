using Avalonia.Controls;
using Avalonia.Threading;
using PortHawk.Desktop.Remote;

namespace PortHawk.Desktop.Dialogs;

/// <summary>Asks the person about unknown host keys, untrusted certificates and key passphrases (from any thread).</summary>
public sealed class UiPrompts : IConnectPrompts
{
    private readonly Window _owner;
    private readonly SemaphoreSlim _one = new(1, 1);

    public UiPrompts(Window owner) => _owner = owner;

    private async Task<T> OnUi<T>(Func<Task<T>> f)
    {
        await _one.WaitAsync();
        try { return await Dispatcher.UIThread.InvokeAsync(f); }
        finally { _one.Release(); }
    }

    public Task<bool> TrustHostKeyAsync(string hostPort, string keyType, string fingerprint, string? previous) => OnUi(async () =>
    {
        if (previous == null)
        {
            int r = await MessageDialog.Ask(_owner, "Trust this server?",
                $"This is the first time PortHawk has connected to {hostPort}. To be sure it's the right server, compare this fingerprint with the one your host gave you.",
                new[] { "Trust and connect", "Cancel" }, 0, 1, MessageKind.Security, $"{keyType}\n{fingerprint}");
            return r == 0;
        }
        int c = await MessageDialog.Ask(_owner, "The server's identity has changed",
            $"The key {hostPort} uses to prove who it is isn't the one PortHawk remembered. This happens when a server is reinstalled — but it can also mean someone is intercepting the connection. Only continue if you know why it changed.",
            new[] { "Trust the new key", "Cancel" }, 1, 1, MessageKind.Warning, $"Remembered: {previous}\nNow:        {keyType} {fingerprint}");
        return c == 0;
    });

    public Task<bool> TrustCertificateAsync(string hostPort, string subject, string issuer, string sha256, DateTime notAfter, string problem, bool changed) => OnUi(async () =>
    {
        int r = await MessageDialog.Ask(_owner, changed ? "The server's certificate has changed" : "Trust this certificate?",
            $"{problem} The connection to {hostPort} will be encrypted, but PortHawk can't confirm who you're talking to. Continue only if you trust this server.",
            new[] { "Trust and connect", "Cancel" }, changed ? 1 : 0, 1, changed ? MessageKind.Warning : MessageKind.Security,
            $"Issued to: {subject}\nIssued by: {issuer}\nExpires:   {notAfter:MMMM d, yyyy}\nSHA-256:   {Group(sha256)}");
        return r == 0;
    });

    public Task<string?> KeyPassphraseAsync(string keyFile) => OnUi(() =>
        MessageDialog.Prompt(_owner, "Key passphrase", $"The key {Path.GetFileName(keyFile)} is protected by a passphrase.", "", "Unlock", password: true));

    private static string Group(string hex) =>
        string.Join(":", Enumerable.Range(0, hex.Length / 2).Select(i => hex.Substring(i * 2, 2).ToUpperInvariant()));
}
