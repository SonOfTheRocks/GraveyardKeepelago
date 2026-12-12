using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using GraveyardKeepelago.Logic;
using Newtonsoft.Json;

namespace GraveyardKeepelago.Utilities;

// Diagnostic failures must never change delivery, checks or native callbacks.
internal sealed class DiagnosticLog(Action<string> info)
{
    private readonly Dictionary<string, string> _states = new(StringComparer.Ordinal);
    internal void Write(string kind, object details) => State(null, kind, details);
    internal void State(string key, string kind, object details)
    {
        if (info == null) return;
        try
        {
            var message = "AP diagnostic " + kind + " " + JsonConvert.SerializeObject(details, Formatting.None);
            if (key != null)
            {
                if (_states.TryGetValue(key, out var previous) && previous == message) return;
                _states[key] = message;
            }
            info(message);
        }
        catch (Exception) { }
    }

    internal void Runtime(string gameVersion)
    {
        try
        {
            var assembly = typeof(DiagnosticLog).Assembly;
            using var dll = File.OpenRead(assembly.Location);
            var data = string.Join("\n", SharedGameData.Files.Select(path => path + "\n" + SharedGameData.ReadText(path)));
            Write("runtime", new { client = PluginInfo.PLUGIN_VERSION, buildSha256 = Hash(dll),
                module = assembly.ManifestModule.ModuleVersionId, gameVersion,
                sharedData = ClientContractLoader.LoadDefault().DataVersion,
                dataSha256 = Hash(new MemoryStream(Encoding.UTF8.GetBytes(data))) });
        }
        catch (Exception ex) { Write("runtime-unavailable", new { reason = ex.GetType().Name }); }
    }

    private static string Hash(Stream stream)
    {
        using (stream)
        using (var hash = SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "");
    }
}
