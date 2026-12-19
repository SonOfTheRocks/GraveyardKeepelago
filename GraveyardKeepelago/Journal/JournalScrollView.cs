using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;

namespace GraveyardKeepelago.Journal;

internal sealed class JournalScrollView(TimeZoneInfo timezone = null, JournalPreferences preferences = null)
{
    private readonly TimeZoneInfo _timezone = timezone ?? TimeZoneInfo.Local;
    internal sealed class Row(JournalEntry entry, float y, float height, DateTime localTime, bool header = false)
    {
        internal JournalEntry Entry { get; } = entry;
        internal float Y { get; } = y;
        internal float Height { get; } = height;
        internal DateTime Day => localTime.Date;
        internal bool IsDayHeader { get; } = header;
        internal string Caption => Day.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        internal string TimeCaption => localTime.ToString("HH:mm", CultureInfo.InvariantCulture);
    }
    internal Row[] Rows { get; private set; } = Array.Empty<Row>();
    internal JournalFilter Filter { get; private set; }
    internal bool IncludeOtherItems { get; private set; }
    internal float Offset { get; private set; }
    internal float Viewport { get; private set; }
    internal float Total { get; private set; }
    internal float Maximum => Math.Max(0, Total - Viewport);
    internal bool AtLatest => Maximum - Offset < 0.5f;
    internal float Normalized => Maximum == 0 ? 1 : Offset / Maximum;
    internal float VisibleFraction => Total <= 0 ? 1 : Math.Min(1, Viewport / Total);
    internal bool AnchorExpired { get; private set; }
    internal void Open() { Clear(); Filter = JournalFilter.All; IncludeOtherItems = preferences?.IncludeOtherItems ?? false; }
    internal void Clear() { Rows = Array.Empty<Row>(); Offset = Total = Viewport = 0; AnchorExpired = false; }
    internal void SelectFilter(JournalFilter filter)
    {
        if (Filter == filter) return;
        Filter = filter;
        Rows = Array.Empty<Row>();
        Offset = Total = 0;
    }
    internal void ToggleOtherItems()
    {
        var next = !IncludeOtherItems;
        if (preferences != null) preferences.IncludeOtherItems = next;
        IncludeOtherItems = next;
        Rows = Array.Empty<Row>(); Offset = Total = 0;
    }
    internal void Refresh(IEnumerable<JournalEntry> entries, float viewport, Func<JournalEntry, float> measure, float headerHeight)
    {
        if (!(viewport > 0) || float.IsNaN(viewport) || float.IsInfinity(viewport)) throw new ArgumentOutOfRangeException(nameof(viewport));
        if (!(headerHeight > 0) || float.IsNaN(headerHeight) || float.IsInfinity(headerHeight)) throw new ArgumentOutOfRangeException(nameof(headerHeight));
        var follow = AtLatest;
        var anchor = Rows.FirstOrDefault(row => row.Y + row.Height > Offset);
        var within = anchor == null ? 0 : (Offset - anchor.Y) / anchor.Height;
        var y = 0f;
        var rows = new List<Row>();
        DateTime? previousDay = null;
        foreach (var entry in entries.Where(Matches))
        {
            var localTime = TimeZoneInfo.ConvertTime(entry.Time, _timezone).DateTime;
            var day = localTime.Date;
            if (previousDay != day)
            {
                rows.Add(new Row(entry, y, headerHeight, localTime, true)); y += headerHeight;
                previousDay = day;
            }
            var height = measure(entry);
            if (!(height > 0) || float.IsNaN(height) || float.IsInfinity(height)) throw new ArgumentOutOfRangeException(nameof(measure));
            rows.Add(new Row(entry, y, height, localTime)); y += height;
        }
        Rows = rows.ToArray();
        Total = y; Viewport = viewport; AnchorExpired = false;
        if (follow) { Latest(); return; }
        var retained = Rows.FirstOrDefault(row => ReferenceEquals(row.Entry, anchor?.Entry) && row.IsDayHeader == anchor.IsDayHeader);
        AnchorExpired = anchor != null && retained == null;
        SetOffset(retained == null ? 0 : retained.Y + within * retained.Height);
    }
    private bool Matches(JournalEntry entry) =>
        (IncludeOtherItems || entry.Kind != JournalKind.Item || entry.RelatedToMe != false) &&
        (Filter == JournalFilter.All || entry.Kind == (Filter switch
        { JournalFilter.Chat => JournalKind.Chat, JournalFilter.Items => JournalKind.Item, _ => JournalKind.System }));
    private void SetOffset(float value) => Offset = Math.Max(0, Math.Min(Maximum, value));
    internal void Move(float delta) { SetOffset(Offset + delta); AnchorExpired = false; }
    internal void SetNormalized(float value) { SetOffset(Math.Max(0, Math.Min(1, value)) * Maximum); AnchorExpired = false; }
    internal void Latest() { Offset = Maximum; AnchorExpired = false; }
}
