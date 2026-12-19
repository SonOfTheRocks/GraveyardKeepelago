using System;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using KaitoKid.Utilities.Interfaces;
using Logger = KaitoKid.ArchipelagoUtilities.Net.Client.Logger;

namespace GraveyardKeepelago.Archipelago;

// The network library logs host/slot and may include server-provided errors.
// Keep credentials out of every level, including asynchronous reconnect logs.
internal sealed class ConnectionLogger : Logger
{
    private const string RedactionMarker = "[redacted]";
    private readonly ILogger _target;
    private volatile string[] _credentials = Array.Empty<string>();

    public ConnectionLogger(ILogger target) => _target = target;

    public void Protect(ConnectionSettings settings)
    {
        // Retain earlier values: callbacks from a previous connection may still arrive.
        _credentials = _credentials.Concat(new[] { settings.Host, settings.SlotName, settings.Password }
                .Where(value => !string.IsNullOrEmpty(value))
                .SelectMany(value => new[] { value, JsonConvert.ToString(value).Substring(1, JsonConvert.ToString(value).Length - 2) }))
            .Where(value => !string.IsNullOrEmpty(value)).Distinct()
            .OrderByDescending(value => value.Length).ToArray();
    }

    internal string Redact(string message)
    {
        if (message == null) return null;
        // Redact decoded values, then re-encode. Even a quote/backslash password
        // must not corrupt JSON delimiters or leak through JSON escaping.
        if (message.StartsWith("AP diagnostic ", StringComparison.Ordinal))
        {
            var start = message.IndexOf('{');
            if (start >= 0)
            {
                try
                {
                    var document = JObject.Parse(message.Substring(start));
                    foreach (var value in document.Descendants().OfType<JValue>().Where(value => value.Type == JTokenType.String))
                        value.Value = RedactText(value.Value<string>());
                    return message.Substring(0, start) + document.ToString(Formatting.None);
                }
                catch (JsonException) { }
            }
        }
        return RedactText(message);
    }

    private string RedactText(string message)
    {
        foreach (var credential in _credentials)
            message = message.Replace(credential, RedactionMarker);
        return message;
    }

    internal string ReportMenuFailure(string message)
    {
        var diagnostic = Redact(message);
        if (!string.IsNullOrWhiteSpace(diagnostic))
        {
            _target.LogError(diagnostic);
            if (!diagnostic.Contains(RedactionMarker) && string.Equals(message, diagnostic, StringComparison.Ordinal))
                return message;
        }

        return "Connection failed. Check the server address, slot name, and room password, then try again.";
    }

    public override void LogError(string message) => _target.LogError(Redact(message));
    public override void LogWarning(string message) => _target.LogWarning(Redact(message));
    public override void LogMessage(string message) => _target.LogMessage(Redact(message));
    public override void LogInfo(string message) => _target.LogInfo(Redact(message));
    public override void LogDebug(string message) => _target.LogDebug(Redact(message));
}
