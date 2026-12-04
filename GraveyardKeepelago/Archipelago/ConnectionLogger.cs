using System;
using System.Linq;
using KaitoKid.Utilities.Interfaces;
using Logger = KaitoKid.ArchipelagoUtilities.Net.Client.Logger;

namespace GraveyardKeepelago.Archipelago;

// The network library logs host/slot and may include server-provided errors.
// Keep credentials out of every level, including asynchronous reconnect logs.
internal sealed class ConnectionLogger : Logger
{
    private readonly ILogger _target;
    private volatile string[] _credentials = Array.Empty<string>();

    public ConnectionLogger(ILogger target) => _target = target;

    public void Protect(ConnectionSettings settings)
    {
        // Retain earlier values: callbacks from a previous connection may still arrive.
        _credentials = _credentials.Concat(new[] { settings.Host, settings.SlotName, settings.Password })
            .Where(value => !string.IsNullOrEmpty(value)).Distinct()
            .OrderByDescending(value => value.Length).ToArray();
    }

    internal string Redact(string message)
    {
        if (message == null) return null;
        foreach (var credential in _credentials)
            message = message.Replace(credential, "[redacted]");
        return message;
    }

    public override void LogError(string message) => _target.LogError(Redact(message));
    public override void LogWarning(string message) => _target.LogWarning(Redact(message));
    public override void LogMessage(string message) => _target.LogMessage(Redact(message));
    public override void LogInfo(string message) => _target.LogInfo(Redact(message));
    public override void LogDebug(string message) => _target.LogDebug(Redact(message));
}
