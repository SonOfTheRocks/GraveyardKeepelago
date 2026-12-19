using GraveyardKeepelago.Journal;
using GraveyardKeepelago.GameModifications.UI;

namespace GraveyardKeepelago.Tests;

public sealed class JournalScrollTests
{
    private static JournalEntry Entry(string text, JournalKind kind = JournalKind.Chat) => new() { Text = text, Kind = kind };
    private static JournalEntry[] Entries(int count) => Enumerable.Range(0, count).Select(index => Entry("message " + index)).ToArray();
    private static void Refresh(JournalScrollView view, IEnumerable<JournalEntry> entries, float viewport = 30, float row = 10)
        => view.Refresh(entries, viewport, _ => row, 5);
    private static JournalScrollView.Row[] Messages(JournalScrollView view) => view.Rows.Where(row => !row.IsDayHeader).ToArray();

    [Fact]
    public void LatestFollowsNewMessagesAndOlderReadingDoesNotJump()
    {
        var entries = Entries(10).ToList(); var view = new JournalScrollView();
        Refresh(view, entries); Assert.Equal(75, view.Offset); Assert.True(view.AtLatest);
        entries.Add(Entry("fresh")); Refresh(view, entries); Assert.Equal(85, view.Offset);
        view.Move(-25); entries.Add(Entry("newer")); Refresh(view, entries);
        Assert.Equal(60, view.Offset); Assert.False(view.AtLatest);
        view.Latest(); Assert.Equal(95, view.Offset); Assert.True(view.AtLatest);
    }

    [Fact]
    public void RetentionAnchorsExactEntryAndOffsetEvenForIdenticalText()
    {
        var entries = Enumerable.Range(0, 200).Select(_ => Entry("same")).ToList();
        var view = new JournalScrollView(); Refresh(view, entries); view.Move(-1965);
        Assert.Equal(10, view.Offset);
        var surviving = entries[1]; view.Move(10);
        entries.RemoveAt(0); entries.Add(Entry("same")); Refresh(view, entries);
        Assert.Equal(200, Messages(view).Length); Assert.Same(surviving, Messages(view)[0].Entry);
        Assert.Equal(10, view.Offset); Assert.False(view.AnchorExpired);
        entries.RemoveAt(0); entries.Add(Entry("same")); Refresh(view, entries);
        Assert.Equal(0, view.Offset); Assert.True(view.AnchorExpired);
        view.Latest(); Assert.False(view.AnchorExpired);
    }

    [Fact]
    public void ReflowRetainsRelativePositionWithinLongMessage()
    {
        var entries = Entries(4); var view = new JournalScrollView();
        Refresh(view, entries, 50, 100); view.Move(-200); Assert.Equal(155, view.Offset);
        Refresh(view, entries, 60, 200); Assert.Equal(305, view.Offset);
        Assert.Same(entries[1], Messages(view)[1].Entry);
    }

    [Fact]
    public void FiltersAreExclusiveRetainOrderingAndDoNotInferUncategorizedText()
    {
        JournalEntry[] entries = [Entry("chat"), Entry("item", JournalKind.Item), Entry("system", JournalKind.System), Entry("chat looking", JournalKind.Uncategorized)];
        var view = new JournalScrollView(); Refresh(view, entries);
        Assert.Equal(entries, Messages(view).Select(row => row.Entry));
        view.SelectFilter(JournalFilter.Items); Refresh(view, entries); Assert.Equal("item", Assert.Single(Messages(view)).Entry.Text);
        view.SelectFilter(JournalFilter.System); Refresh(view, entries); Assert.Equal("system", Assert.Single(Messages(view)).Entry.Text);
        view.SelectFilter(JournalFilter.Chat); Refresh(view, entries); Assert.Equal("chat", Assert.Single(Messages(view)).Entry.Text);
        view.SelectFilter(JournalFilter.All); Refresh(view, entries); Assert.Equal(4, Messages(view).Length);
    }

    [Fact]
    public void EmptyFilterCanReceiveMessagesAndExcludedMessagesCannotMoveReading()
    {
        var entries = Entries(10).ToList(); var view = new JournalScrollView();
        view.SelectFilter(JournalFilter.Chat); Refresh(view, entries); view.Move(-35);
        var offset = view.Offset;
        view.SelectFilter(JournalFilter.Chat); Refresh(view, entries); Assert.Equal(offset, view.Offset);
        entries.Add(Entry("excluded", JournalKind.Item)); Refresh(view, entries); Assert.Equal(40, view.Offset);
        view.SelectFilter(JournalFilter.Items); Refresh(view, entries); Assert.Equal("excluded", Assert.Single(Messages(view)).Entry.Text);
        view.SelectFilter(JournalFilter.System); Refresh(view, entries); Assert.Empty(view.Rows); Assert.True(view.AtLatest); Assert.Equal(1, view.VisibleFraction);
        entries.Add(Entry("received", JournalKind.System)); Refresh(view, entries); Assert.Single(Messages(view));
        view.Open(); Refresh(view, entries); Assert.Equal(JournalFilter.All, view.Filter); Assert.True(view.AtLatest);
        view.Clear(); Assert.Empty(view.Rows); Assert.Equal(0, view.Offset);
    }

    [Fact]
    public void WheelDragKeysAndScrollbarShareBoundedPixelPosition()
    {
        var view = new JournalScrollView(); Refresh(view, Entries(10));
        view.SetNormalized(0.5f); Assert.Equal(37.5f, view.Offset); Assert.Equal(0.5f, view.Normalized);
        Assert.Equal(30f / 105, view.VisibleFraction);
        view.Move(-1000); Assert.Equal(0, view.Offset);
        view.Move(1000); Assert.Equal(75, view.Offset);
        view.SetNormalized(-1); Assert.Equal(0, view.Offset);
        view.SetNormalized(2); Assert.Equal(75, view.Offset);
        Refresh(view, Entries(1)); Assert.Equal(0, view.Maximum); Assert.Equal(1, view.VisibleFraction);
    }

    [Fact]
    public void MeasuringPreservesWholeLiteralTextAndSurrogates()
    {
        var text = "[FF0000]Crème\n" + new string('x', 2048) + "😀";
        var entry = Entry(text); var view = new JournalScrollView(); var measured = "";
        view.Refresh([entry], 20, value => { measured = value.Text; return 100; }, 5);
        Assert.Equal(text, measured); Assert.Equal(text, Assert.Single(Messages(view)).Entry.Text);
    }

    [Theory]
    [InlineData(1200, 800, 24, 140)] [InlineData(1000, 650, 20, 120)] [InlineData(900, 600, 18, 110)]
    public void LayoutSeparatesHistoryTimeScrollbarAndFooter(float width, float height, float line, float time)
    {
        var layout = new JournalScrollLayout(width, height, line, time);
        Assert.Equal(4, layout.Filters.Length);
        var buttons = layout.Filters.Append(layout.OtherItems).ToArray();
        foreach (var (left, right) in buttons.Zip(buttons.Skip(1)))
        {
            Assert.True(left.Right < right.X);
            Assert.Equal(left.Top, right.Top);
            Assert.Equal(left.Height, right.Height);
        }
        Assert.True(buttons[0].Bottom > layout.History.Top);
        Assert.True(layout.History.Bottom > layout.FooterDividerY);
        Assert.True(layout.FooterDividerY > layout.Status.Top);
        Assert.True(layout.FooterDividerY > layout.Latest.Top);
        Assert.True(layout.Status.Bottom > layout.Input.Top);
        Assert.True(layout.Input.Bottom > layout.Help.Top);
        Assert.True(layout.History.X + layout.History.Width < layout.Scrollbar.X);
        Assert.Equal(layout.History.Height, layout.Scrollbar.Height);
        Assert.Equal(layout.History.Width, layout.TimeWidth + layout.Gap + layout.BodyWidth);
    }

    [Theory]
    [InlineData(0)] [InlineData(-1)] [InlineData(float.NaN)] [InlineData(float.PositiveInfinity)]
    public void InvalidViewportAndMeasuredHeightsFailExplicitly(float invalid)
    {
        var view = new JournalScrollView();
        Assert.Throws<ArgumentOutOfRangeException>(() => Refresh(view, Entries(1), invalid));
        Assert.Throws<ArgumentOutOfRangeException>(() => Refresh(view, Entries(1), row: invalid));
    }

    [Fact]
    public void TimeColumnFitsEveryClockTimeWithProportionalDigitsAndKerning()
    {
        const float spacing = 0.75f;
        static float GlyphWidth(int glyph, int previous)
        {
            var width = glyph switch { '0' => 4f, '3' => 8.5f, '5' => 7.5f, ':' => 2.5f, _ => 6f };
            return (previous, glyph) switch
            {
                ('2', '3') => width + 0.75f,
                ('3', ':') => width + 0.5f,
                (':', '5') => width + 1.25f,
                _ => width,
            };
        }

        static float RequiredWidth(string time) => time.Select((glyph, index) =>
            GlyphWidth(glyph, index == 0 ? 0 : time[index - 1]) + spacing).Sum();

        var widest = Enumerable.Range(0, 24 * 60)
            .Max(minute => RequiredWidth(new DateTime(2000, 1, 1).AddMinutes(minute)
                .ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)));
        var width = JournalScrollLayout.MeasureTimeWidth(GlyphWidth, spacing);

        Assert.True(widest > RequiredWidth("00:00"));
        Assert.Equal(MathF.Ceiling(widest), width);
    }

    [Fact]
    public void SmallViewportFitsAsAUnitWithoutOverlappingControls()
    {
        var factor = JournalScrollLayout.FitScale(600, 300, 24);
        Assert.True(factor > 0 && factor < 1);
        var layout = new JournalScrollLayout(600 / factor, 300 / factor, 24, 140);
        Assert.True(layout.History.Height >= 72);
        Assert.True(layout.History.Bottom > layout.Status.Top);
        Assert.Equal(1, JournalScrollLayout.FitScale(1200, 800, 24));
    }

    [Fact]
    public void TabOrderPreservesAllNativeTabsAndRejectsDuplicateOrMissingAnchor()
    {
        var original = new[] { "Inventory", "Techs", "NPCs", "Map", "extra" };
        Assert.Equal(new[] { "Inventory", "Techs", "NPCs", "Map", "Journal", "extra" }, JournalTabOrder.InsertAfter(original, "Map", "Journal"));
        Assert.Equal(5, original.Length);
        Assert.Throws<InvalidOperationException>(() => JournalTabOrder.InsertAfter(original, "missing", "Journal"));
        Assert.Throws<InvalidOperationException>(() => JournalTabOrder.InsertAfter(original, "Map", "extra"));
    }
}
