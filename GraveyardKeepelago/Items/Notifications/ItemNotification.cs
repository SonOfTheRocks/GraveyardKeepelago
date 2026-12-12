using Archipelago.MultiClient.Net.Enums;
using GraveyardKeepelago.GameModifications.UI;
using GraveyardKeepelago.Journal;

namespace GraveyardKeepelago.Items.Notifications;

// HUD presentation from PR #2; snapshot only after the receipt has been stored.
internal sealed class ItemNotification
{
    internal string Text { get; }
    internal string HudText { get; }
    internal ItemNotification(string name, string sourceText = "You received:", ItemFlags? flags = null)
    {
        Text = sourceText + "\n" + name;
        HudText = "[c][DDDDDD]" + JournalPresentation.Escape(sourceText) + "[-][/c]\n" +
            ApItemPresentation.Name(JournalPresentation.Escape(name), flags);
    }
    internal static string ReceiptSourceText(int sender, string playerName, int localSlot)
    {
        if (sender == localSlot) return "You found:";
        if (sender <= 0) return "The server sent you:";
        return string.IsNullOrWhiteSpace(playerName) ? "Another player sent you:" : $"{playerName} sent you:";
    }
}
