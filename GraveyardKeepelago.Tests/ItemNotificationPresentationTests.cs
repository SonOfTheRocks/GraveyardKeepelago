using Archipelago.MultiClient.Net.Enums;
using GraveyardKeepelago.Items.Notifications;

namespace GraveyardKeepelago.Tests;

public sealed class ItemNotificationPresentationTests
{
    [Theory]
    [InlineData(0, "00EEEE")] [InlineData(1, "AF99EF")] [InlineData(2, "6D8BE8")] [InlineData(4, "FA8072")]
    [InlineData(3, "AF99EF")] [InlineData(5, "AF99EF")] [InlineData(6, "6D8BE8")] [InlineData(7, "AF99EF")]
    public void HudUsesReferencePaletteAndPrecedence(int flags, string color)
    {
        var notification = new ItemNotification("Crème", flags: (ItemFlags)flags);
        Assert.Equal("[c][DDDDDD]You received:[-][/c]\n[c][" + color + "]Crème[-][/c]", notification.HudText);
    }

    [Theory]
    [InlineData(1, "local", 1, "You found:")]
    [InlineData(0, "server", 1, "The server sent you:")]
    [InlineData(-1, null, 1, "The server sent you:")]
    [InlineData(2, "René", 1, "René sent you:")]
    [InlineData(2, null, 1, "Another player sent you:")]
    [InlineData(2, "  ", 1, "Another player sent you:")]
    public void SourceTextUsesReferenceSenderCases(int sender, string? name, int local, string expected)
        => Assert.Equal(expected, ItemNotification.ReceiptSourceText(sender, name!, local));

    [Fact]
    public void SourceAndItemMarkupAreEscapedBeforeLocalScopesAreAdded()
    {
        var notification = new ItemNotification("Crème [url=x]item[/url]", "[00]Kai sent you:", ItemFlags.Trap);
        Assert.Equal("[c][DDDDDD]［00］Kai sent you:[-][/c]\n[c][FA8072]Crème ［url=x］item［/url］[-][/c]", notification.HudText);
        Assert.Equal("[00]Kai sent you:\nCrème [url=x]item[/url]", notification.Text);
        Assert.Equal("[c][DDDDDD]You received:[-][/c]\n［c］plain［/c］", new ItemNotification("[c]plain[/c]").HudText);
    }
}
