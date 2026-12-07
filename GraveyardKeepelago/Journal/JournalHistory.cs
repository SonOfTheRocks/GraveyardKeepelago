using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace GraveyardKeepelago.Journal;

internal sealed class JournalHistory
{
    private readonly string _directory;
    private readonly Action<string> _warning;
    private readonly List<JournalEntry> _entries = new();
    private bool _canSave;
    internal string Key { get; private set; }
    internal long Revision { get; private set; }
    internal IReadOnlyList<JournalEntry> Entries => _entries;
    internal JournalHistory(string directory, Action<string> warning) { _directory = directory; _warning = warning; }
    internal static string IdentityKey(string seed, int team, int slot)
    {
        using var hash = SHA256.Create();
        return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(
            JsonConvert.SerializeObject(new object[] { "Graveyard Keeper", seed, team, slot })))).Replace("-", "");
    }
    internal void Bind(string seed, int team, int slot)
    {
        var key = IdentityKey(seed, team, slot);
        if (Key == key) return;
        Leave(); Key = key; _canSave = true; Revision++;
        try
        {
            var path = Path.Combine(_directory, key + ".json");
            if (!File.Exists(path)) return;
            if (new FileInfo(path).Length > 4 * 1024 * 1024) throw new InvalidDataException();
            var document = JsonConvert.DeserializeObject<Document>(File.ReadAllText(path));
            if (document?.Version != 1 || document.Key != key || document.Entries == null || document.Entries.Count > JournalInbox.Limit ||
                document.Entries.Any(entry => entry?.Text == null || entry.Text.Length > JournalInbox.TextLimit || entry.TransferKey?.Length > 128 ||
                    !Enum.IsDefined(typeof(JournalKind), entry.Kind))) throw new InvalidDataException();
            _entries.AddRange(document.Entries);
        }
        catch (Exception) { _canSave = false; _warning("AP journal could not be loaded; keeping the existing file unchanged."); }
    }
    internal void Append(IEnumerable<JournalEntry> entries)
    {
        if (Key == null) return;
        var known = new HashSet<string>(_entries.Where(entry => entry.TransferKey != null).Select(entry => entry.TransferKey));
        var batch = entries.Where(entry => entry.TransferKey == null || known.Add(entry.TransferKey)).ToArray();
        if (batch.Length == 0) return;
        _entries.AddRange(batch);
        if (_entries.Count > JournalInbox.Limit) _entries.RemoveRange(0, _entries.Count - JournalInbox.Limit);
        Revision++;
        if (!_canSave) return;
        try
        {
            Directory.CreateDirectory(_directory);
            var path = Path.Combine(_directory, Key + ".json");
            File.WriteAllText(path + ".tmp", JsonConvert.SerializeObject(new Document { Version = 1, Key = Key, Entries = _entries.ToList() }));
            if (File.Exists(path)) File.Replace(path + ".tmp", path, null);
            else File.Move(path + ".tmp", path);
        }
        catch (Exception) { _canSave = false; _warning("AP journal could not be saved; this history remains available in memory."); }
    }
    internal void Leave()
    {
        if (Key != null || _entries.Count > 0) Revision++;
        Key = null; _entries.Clear(); _canSave = false;
    }
    private sealed class Document
    {
        public int Version { get; set; }
        public string Key { get; set; }
        public List<JournalEntry> Entries { get; set; }
    }
}

internal static class JournalPages
{
    internal static string[] Create(IEnumerable<JournalEntry> entries) => Build(entries).Select(page => page.Text).ToArray();
    internal static JournalPage[] Build(IEnumerable<JournalEntry> entries)
    {
        var pages = new List<JournalPage>();
        foreach (var entry in entries.Reverse())
        {
            for (var start = 0; start < entry.Text.Length;)
            {
                var end = start;
                var lines = 0;
                while (end < entry.Text.Length && end - start < 220 && lines < 6)
                {
                    if (entry.Text[end++] == '\n') lines++;
                }
                if (end < entry.Text.Length && char.IsHighSurrogate(entry.Text[end - 1])) end--;
                pages.Add(new JournalPage(entry, start,
                    entry.Time.ToLocalTime().ToString("yyyy-MM-dd HH:mm") + "\n\n" + entry.Text.Substring(start, end - start)));
                start = end;
            }
        }
        return pages.Count == 0 ? new[] { new JournalPage(null, 0, "No messages received for this slot.") } : pages.ToArray();
    }
}

internal sealed class JournalPage(JournalEntry entry, int offset, string text)
{
    internal JournalEntry Entry { get; } = entry;
    internal int Offset { get; } = offset;
    internal string Text { get; } = text;
}
