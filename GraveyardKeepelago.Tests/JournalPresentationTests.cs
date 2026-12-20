using System.Reflection;
using Archipelago.MultiClient.Net.DataPackage;
using Archipelago.MultiClient.Net.Enums;
using Archipelago.MultiClient.Net.Helpers;
using Archipelago.MultiClient.Net.MessageLog.Messages;
using Archipelago.MultiClient.Net.MessageLog.Parts;
using Archipelago.MultiClient.Net.Models;
using GraveyardKeepelago.Journal;
using Moq;
using Newtonsoft.Json;

namespace GraveyardKeepelago.Tests;

public sealed class JournalPresentationTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "gk-journal-colors-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_directory)) Directory.Delete(_directory, true); }
    private static JournalPart Part(string text, JournalRole role = JournalRole.Text, ItemFlags flags = 0) => new() { Text = text, Role = role, Flags = flags };
    private static JournalEntry Entry(params JournalPart[] parts) => new() { Text = string.Concat(parts.Select(part => part.Text)), Parts = parts.ToList() };
    private JournalHistory History() => new(_directory, _ => throw new Xunit.Sdk.XunitException("Unexpected journal warning"));

    [Theory]
    [InlineData(0, "00EEEE")] [InlineData(1, "AF99EF")] [InlineData(2, "6D8BE8")] [InlineData(4, "FA8072")]
    [InlineData(3, "AF99EF")] [InlineData(5, "AF99EF")] [InlineData(6, "6D8BE8")] [InlineData(7, "AF99EF")]
    public void ItemPaletteUsesApFlagPrecedence(int flags, string color)
        => Assert.Equal("[c][" + color + "]Crème[-][/c]", JournalPresentation.Format(Entry(Part("Crème", JournalRole.Item, (ItemFlags)flags))));

    [Fact]
    public void OnlyTypedPartsReceiveColorsAndAllNetworkMarkupIsEscaped()
    {
        var entry = Entry(Part("[url=x][00]Crème[-][/url] "), Part("Kai[alpha=0]", JournalRole.Player),
            Part(" [c]Furnace[/c]", JournalRole.Item, ItemFlags.Advancement), Part(" trailing"));
        Assert.Equal("［url=x］［00］Crème［-］［/url］ [c][FFE0A0]Kai［alpha=0］[-][/c][c][AF99EF] ［c］Furnace［/c］[-][/c] trailing", JournalPresentation.Format(entry));
        Assert.Equal("［url=x］old［/url］", JournalPresentation.Format(new JournalEntry { Text = "[url=x]old[/url]" }));
    }

    [Fact]
    public void CaptureRedactsCredentialsAcrossPartsBeforeStoringAnything()
    {
        using var inbox = new JournalInbox(null!, value => value.Replace("secret", "[redacted]"));
        var parts = new List<JournalPart> { Part("sec", JournalRole.Player), Part("ret", JournalRole.Item), Part(" ok") };
        inbox.Capture("secret ok", parts: parts);
        var captured = Assert.Single(inbox.Drain());
        Assert.Equal("[redacted] ok", captured.Text); Assert.Null(captured.Parts);
        var history = History(); history.Bind("seed", 0, 1); history.Append([captured]);
        Assert.DoesNotContain("secret", File.ReadAllText(Directory.GetFiles(_directory).Single()));
        Assert.Equal("［redacted］ ok", JournalPresentation.Format(captured));
    }

    [Fact]
    public void RedactingTheLocalSlotNameKeepsTheItemColor()
    {
        using var inbox = new JournalInbox(null!, value => value.Replace("Player1", "[redacted]"));
        var parts = new List<JournalPart>
        {
            Part("Player1", JournalRole.Player), Part(" found their "),
            Part("Gathering: Iron ore", JournalRole.Item, ItemFlags.Advancement),
        };
        inbox.Capture("Player1 found their Gathering: Iron ore", parts: parts);
        var captured = Assert.Single(inbox.Drain());

        Assert.Equal("[redacted] found their Gathering: Iron ore", captured.Text);
        Assert.Equal(ItemFlags.Advancement, captured.Parts[2].Flags);
        Assert.Contains("[c][AF99EF]Gathering: Iron ore[-][/c]", JournalPresentation.Format(captured));
        Assert.DoesNotContain("Player1", JournalPresentation.Format(captured));
    }

    [Fact]
    public void TruncationAndCrNormalizationPreserveTextAndDoNotSplitSurrogates()
    {
        using var inbox = new JournalInbox(null!, value => value);
        var parts = new List<JournalPart> { Part("Crème\r\n", JournalRole.Player), Part(new string('x', 4089) + "😀tail", JournalRole.Item) };
        inbox.Capture(string.Concat(parts.Select(part => part.Text)), parts: parts);
        var captured = Assert.Single(inbox.Drain());
        Assert.Equal(4095, captured.Text.Length); Assert.DoesNotContain("\r", captured.Text);
        Assert.False(char.IsHighSurrogate(captured.Text.Last()));
        Assert.NotNull(captured.Parts); Assert.Equal(captured.Text, string.Concat(captured.Parts.Select(part => part.Text)));
        // A surrogate pair spanning parts must not be separated by generated color tags.
        inbox.Capture("😀", parts: [Part("\uD83D", JournalRole.Player), Part("\uDE00", JournalRole.Item)]);
        var split = Assert.Single(inbox.Drain()); Assert.Null(split.Parts); Assert.Equal("😀", JournalPresentation.Format(split));
    }

    [Fact]
    public void SdkPartsAreCapturedByTypeWithExactSpacingAndItemFlags()
    {
        var players = new Mock<IPlayerHelper>();
        var player = new PlayerInfo(0, 1, "Kai", "Kai", "Graveyard Keeper", [], []);
        players.SetupGet(value => value.ActivePlayer).Returns(player);
        players.Setup(value => value.GetPlayerAlias(1)).Returns("Kai");
        players.Setup(value => value.GetPlayerInfo(It.IsAny<int>())).Returns(player);
        players.Setup(value => value.GetPlayerInfo(It.IsAny<int>(), It.IsAny<int>())).Returns(player);
        var connection = new Mock<IConnectionInfoProvider>(); connection.SetupGet(value => value.Team).Returns(0);
        var items = new Mock<IItemInfoResolver>(); items.Setup(value => value.GetItemName(100, It.IsAny<string>())).Returns("Crème");
        MessagePart[] parts = [Construct<PlayerMessagePart>(players.Object, connection.Object, new JsonMessagePart { Type = JsonMessagePartType.PlayerId, Text = "1" }),
            Construct<MessagePart>(MessagePartType.Text, new JsonMessagePart { Text = " received " }, null!),
            Construct<ItemMessagePart>(players.Object, items.Object, new JsonMessagePart { Type = JsonMessagePartType.ItemId, Text = "100", Player = 1, Flags = ItemFlags.Trap })];
        var message = Construct<ServerChatLogMessage>(parts, "ignored");
        var log = new Mock<IMessageLogHelper>(); using var inbox = new JournalInbox(log.Object, text => text);
        log.Raise(value => value.OnMessageReceived += null!, message);
        var captured = Assert.Single(inbox.Drain());
        Assert.Equal("Kai received Crème", captured.Text);
        Assert.Equal(new[] { JournalRole.Player, JournalRole.Text, JournalRole.Item }, captured.Parts.Select(part => part.Role));
        Assert.Equal(ItemFlags.Trap, captured.Parts[2].Flags);
        Assert.Equal("[c][FFE0A0]Kai[-][/c] received [c][FA8072]Crème[-][/c]", JournalPresentation.Format(captured));
    }

    [Fact]
    public void NetworkPartCountIsBoundedBeforeSnapshotAndFormatting()
    {
        var part = Construct<MessagePart>(MessagePartType.Text, new JsonMessagePart { Text = "x" }, null!);
        var message = Construct<ServerChatLogMessage>(Enumerable.Repeat(part, 300).ToArray(), "ignored");
        var log = new Mock<IMessageLogHelper>(); using var inbox = new JournalInbox(log.Object, text => text);
        log.Raise(value => value.OnMessageReceived += null!, message);
        var captured = Assert.Single(inbox.Drain());
        Assert.Equal(256, captured.Parts.Count); Assert.Equal(new string('x', 256), captured.Text);
        Assert.True(JournalPresentation.ValidParts(captured)); Assert.Equal(captured.Text, JournalPresentation.Format(captured));
    }

    [Fact]
    public void ColoredPartsRoundTripAndOlderEntriesRemainPlain()
    {
        var history = History(); history.Bind("seed", 0, 1); var entry = Entry(Part("item", JournalRole.Item, ItemFlags.NeverExclude));
        history.Append([entry, new JournalEntry { Text = "[old]" }]);
        var reload = History(); reload.Bind("seed", 0, 1);
        Assert.Equal(JournalPresentation.Format(entry), JournalPresentation.Format(reload.Entries[0]));
        Assert.Null(reload.Entries[1].Parts); Assert.Equal("［old］", JournalPresentation.Format(reload.Entries[1]));
    }

    [Theory]
    [InlineData("role")] [InlineData("flags")] [InlineData("text")] [InlineData("count")] [InlineData("null")]
    public void InvalidPartsPreserveArchiveAndFormattingFallsBackSafely(string invalid)
    {
        var entry = Entry(Part("[url=x]", JournalRole.Item));
        if (invalid == "role") entry.Parts[0].Role = (JournalRole)99;
        if (invalid == "flags") entry.Parts[0].Flags = (ItemFlags)8;
        if (invalid == "text") entry.Parts[0].Text = "mismatch";
        if (invalid == "count") entry.Parts.AddRange(Enumerable.Range(0, 256).Select(_ => Part("")));
        if (invalid == "null") entry.Parts[0] = null!;
        Assert.False(JournalPresentation.ValidParts(entry)); Assert.Equal("［url=x］", JournalPresentation.Format(entry));
        Directory.CreateDirectory(_directory); var key = JournalHistory.IdentityKey("seed", 0, 1); var path = Path.Combine(_directory, key + ".json");
        var original = JsonConvert.SerializeObject(new { Version = 1, Key = key, Entries = new[] { entry } }); File.WriteAllText(path, original);
        var warnings = new List<string>(); var history = new JournalHistory(_directory, warnings.Add); history.Bind("seed", 0, 1);
        history.Append([new JournalEntry { Text = "local" }]);
        Assert.Single(warnings); Assert.Equal(original, File.ReadAllText(path));
    }
    private static T Construct<T>(params object[] args) => (T)Activator.CreateInstance(typeof(T),
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, args, null)!;
}
