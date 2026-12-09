using System;
using System.Collections.Generic;
using System.Linq;
using Archipelago.MultiClient.Net.Enums;

namespace GraveyardKeepelago.Journal;

internal enum JournalRole { Text, Player, Item }
internal sealed class JournalPart
{
    public string Text { get; set; }
    public JournalRole Role { get; set; }
    public ItemFlags Flags { get; set; }
}

internal static class JournalPresentation
{
    internal const int PartLimit = 256;
    internal static bool ValidParts(JournalEntry entry) => entry.Parts == null ||
        (entry.Parts.Count <= PartLimit && entry.Parts.All(part => part?.Text != null &&
            part.Text.Length <= JournalInbox.TextLimit && Enum.IsDefined(typeof(JournalRole), part.Role) &&
            ((int)part.Flags & ~7) == 0) && string.Concat(entry.Parts.Select(part => part.Text)) == entry.Text);

    internal static List<JournalPart> Trim(List<JournalPart> parts, string text)
    {
        if (parts == null) return null;
        var result = new List<JournalPart>(); var remaining = text.Length;
        foreach (var part in parts)
        {
            if (remaining == 0) break;
            var value = (part.Text ?? string.Empty).Replace("\r", "");
            var length = Math.Min(remaining, value.Length);
            if (length == 0) continue;
            // Never insert color tags between the halves of a Unicode surrogate pair.
            if (result.Count > 0 && char.IsHighSurrogate(result[result.Count - 1].Text.Last()) && char.IsLowSurrogate(value[0])) return null;
            result.Add(new JournalPart { Text = value.Substring(0, length), Role = part.Role, Flags = part.Flags });
            remaining -= length;
        }
        return ValidParts(new JournalEntry { Text = text, Parts = result }) ? result : null;
    }
    private static string Escape(string text) => (text ?? string.Empty).Replace("[", "［").Replace("]", "］");
    internal static string ItemColor(ItemFlags flags) => (flags & ItemFlags.Advancement) != 0 ? "AF99EF" :
        (flags & ItemFlags.NeverExclude) != 0 ? "6D8BE8" : (flags & ItemFlags.Trap) != 0 ? "FA8072" : "00EEEE";
    internal static string Format(JournalEntry entry)
    {
        if (entry.Parts == null || !ValidParts(entry)) return Escape(entry.Text);
        return string.Concat(entry.Parts.Select(part =>
        {
            var text = Escape(part.Text);
            var color = part.Role == JournalRole.Player ? "FFE0A0" : part.Role == JournalRole.Item ? ItemColor(part.Flags) : null;
            return color == null || text.Length == 0 ? text : "[c][" + color + "]" + text + "[-][/c]";
        }));
    }
}
