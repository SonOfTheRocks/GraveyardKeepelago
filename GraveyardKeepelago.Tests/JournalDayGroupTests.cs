using GraveyardKeepelago.Journal;

namespace GraveyardKeepelago.Tests;

public sealed class JournalDayGroupTests
{
    private static JournalEntry Entry(string timestamp, JournalKind kind = JournalKind.Chat) =>
        new() { Text = timestamp, Time = DateTimeOffset.Parse(timestamp, System.Globalization.CultureInfo.InvariantCulture), Kind = kind };
    private static void Refresh(JournalScrollView view, params JournalEntry[] entries) => view.Refresh(entries, 15, _ => 10, 5);
    private static string[] Captions(JournalScrollView view) => view.Rows.Where(row => row.IsDayHeader).Select(row => row.Caption).ToArray();

    [Theory]
    [InlineData(2, "09.12.2026", "09.12.2026", 1)]
    [InlineData(-5, "08.12.2026", "09.12.2026", 2)]
    public void HeadersUseTheSameLocalDateAsMessageTimes(int offset, string firstDay, string lastDay, int groups)
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(offset), "test", "test");
        var first = Entry("2026-12-08T23:30:00Z"); var second = Entry("2026-12-09T05:30:00Z");
        var view = new JournalScrollView(zone); Refresh(view, first, second);
        Assert.Equal(groups, Captions(view).Length);
        Assert.Equal(firstDay, Captions(view).First()); Assert.Equal(lastDay, Captions(view).Last());
        Assert.Equal(new[] { first, second }, view.Rows.Where(row => !row.IsDayHeader).Select(row => row.Entry));
    }

    [Fact]
    public void FilteringGroupsOnlyVisibleConsecutiveDatesWithoutSortingOrEmptyHeaders()
    {
        var first = Entry("2026-12-08T10:00:00Z"); var second = Entry("2026-12-09T10:00:00Z", JournalKind.Item);
        var third = Entry("2026-12-08T11:00:00Z"); var view = new JournalScrollView(TimeZoneInfo.Utc);
        Refresh(view, first, second, third);
        Assert.Equal(new[] { "08.12.2026", "09.12.2026", "08.12.2026" }, Captions(view));
        view.SelectFilter(JournalFilter.Chat); Refresh(view, first, second, third);
        Assert.Equal(new[] { "08.12.2026" }, Captions(view));
        Assert.Equal(new[] { first, third }, view.Rows.Where(row => !row.IsDayHeader).Select(row => row.Entry));
        view.SelectFilter(JournalFilter.Items); Refresh(view, first, second, third); Assert.Equal(new[] { "09.12.2026" }, Captions(view));
        view.SelectFilter(JournalFilter.System); Refresh(view, first, second, third); Assert.Empty(view.Rows);
    }

    [Fact]
    public void SummerTimeClockChangesWithinADayDoNotCreateExtraHeaders()
    {
        var start = TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 29);
        var end = TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 3, 0, 0), 10, 25);
        var rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(new DateTime(2026, 1, 1), new DateTime(2026, 12, 31), TimeSpan.FromHours(1), start, end);
        var zone = TimeZoneInfo.CreateCustomTimeZone("test DST", TimeSpan.FromHours(1), "test", "winter", "summer", [rule]);
        var view = new JournalScrollView(zone);
        Refresh(view, Entry("2026-03-29T00:30:00Z"), Entry("2026-03-29T01:30:00Z"),
            Entry("2026-10-25T00:30:00Z"), Entry("2026-10-25T01:30:00Z"));
        Assert.Equal(new[] { "29.03.2026", "25.10.2026" }, Captions(view));
        Assert.Equal(4, view.Rows.Count(row => !row.IsDayHeader));
        Assert.Equal(new[] { "01:30", "03:30", "02:30", "02:30" }, view.Rows.Where(row => !row.IsDayHeader).Select(row => row.TimeCaption));
    }

    [Fact]
    public void VisibleHeaderRemainsAHeaderAnchorWhenAnotherDayArrives()
    {
        var first = Entry("2026-12-08T10:00:00Z"); var second = Entry("2026-12-09T10:00:00Z");
        var view = new JournalScrollView(TimeZoneInfo.Utc); Refresh(view, first, second);
        view.Move(-13); Assert.Equal(2, view.Offset);
        Refresh(view, first, second, Entry("2026-12-10T10:00:00Z"));
        Assert.Equal(2, view.Offset); Assert.False(view.AnchorExpired);
        Assert.True(view.Rows.First(row => row.Y + row.Height > view.Offset).IsDayHeader);
    }

    [Fact]
    public void RemovingADayAboveTheReadMessagePreservesItsPosition()
    {
        var first = Entry("2026-12-08T10:00:00Z"); var read = Entry("2026-12-09T10:00:00Z");
        var later = Entry("2026-12-10T10:00:00Z"); var newest = Entry("2026-12-11T10:00:00Z");
        var view = new JournalScrollView(TimeZoneInfo.Utc); Refresh(view, first, read, later);
        view.Move(-8); Assert.Equal(22, view.Offset);
        Refresh(view, read, later, newest);
        Assert.Equal(7, view.Offset); Assert.False(view.AnchorExpired);
        Assert.Same(read, view.Rows.First(row => row.Y + row.Height > view.Offset).Entry);
        Refresh(view, later, newest); Assert.Equal(0, view.Offset); Assert.True(view.AnchorExpired);
    }

    [Fact]
    public void LatestIncludesNewDayHeaderAndHeaderHeightContributesToScrollbar()
    {
        var first = Entry("2026-12-08T10:00:00Z"); var second = Entry("2026-12-09T10:00:00Z");
        var view = new JournalScrollView(TimeZoneInfo.Utc); Refresh(view, first);
        Assert.Equal(15, view.Total); Assert.Equal(0, view.Maximum);
        Refresh(view, first, second); Assert.Equal(30, view.Total); Assert.Equal(15, view.Offset); Assert.True(view.AtLatest);
        Assert.Equal(0.5f, view.VisibleFraction);
    }

    [Theory]
    [InlineData(0)] [InlineData(-1)] [InlineData(float.NaN)] [InlineData(float.PositiveInfinity)]
    public void HeaderHeightMustBePositiveAndFinite(float height)
        => Assert.Throws<ArgumentOutOfRangeException>(() => new JournalScrollView().Refresh([], 10, _ => 10, height));
}
