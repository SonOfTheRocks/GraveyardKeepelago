using System;

namespace GraveyardKeepelago.GameModifications.UI;

internal readonly struct JournalRect(float x, float top, float width, float height)
{
    internal float X { get; } = x;
    internal float Top { get; } = top;
    internal float Width { get; } = width;
    internal float Height { get; } = height;
    internal float CenterX => X + Width / 2;
    internal float CenterY => Top - Height / 2;
    internal float Bottom => Top - Height;
    internal float Right => X + Width;
}

internal sealed class JournalScrollLayout
{
    internal JournalRect[] Filters { get; }
    internal JournalRect OtherItems, History, Scrollbar, Status, Latest, Input, Send, Help;
    internal float FooterDividerY { get; }
    internal float TimeWidth, BodyWidth, Line, Gap;
    internal static float FitScale(float width, float height, float line) => Math.Min(1, Math.Min(width / (line * 35), height / (line * 20)));
    internal JournalScrollLayout(float width, float height, float line, float timeWidth)
    {
        foreach (var value in new[] { width, height, line, timeWidth })
            if (!(value > 0) || float.IsNaN(value) || float.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(width));
        if (width < line * 35 || height < line * 18) throw new ArgumentOutOfRangeException(nameof(width), "Journal viewport too small.");
        Line = line; Gap = line * 0.5f; TimeWidth = timeWidth;
        var padding = line * 0.75f;
        var left = -width / 2 + padding;
        var content = width - padding * 2;
        var button = line * 8;
        var row = line * 1.75f;
        Help = new JournalRect(left, -height / 2 + padding + line, content, line);
        Input = new JournalRect(left, Help.Top + Gap + row, content - button - Gap, row);
        Send = new JournalRect(left + content - button, Input.Top, button, row);
        Status = new JournalRect(left, Input.Top + Gap + line * 2.25f, content - button - Gap, line * 2.25f);
        Latest = new JournalRect(Send.X, Status.CenterY + row / 2, button, row);
        FooterDividerY = Status.Top + Gap;
        var otherWidth = line * 10.5f;
        var filterWidth = (content - otherWidth - Gap * 4) / 4;
        var filterTop = height / 2 - padding;
        Filters = new JournalRect[4];
        for (var index = 0; index < Filters.Length; index++)
            Filters[index] = new JournalRect(left + index * (filterWidth + Gap), filterTop, filterWidth, row);
        OtherItems = new JournalRect(left + content - otherWidth, filterTop, otherWidth, row);
        var top = Filters[0].Bottom - Gap;
        var scrollbarWidth = line * 0.65f;
        History = new JournalRect(left, top, content - scrollbarWidth - Gap, top - FooterDividerY - Gap);
        Scrollbar = new JournalRect(left + content - scrollbarWidth, top, scrollbarWidth, History.Height);
        BodyWidth = History.Width - TimeWidth - Gap;
        if (History.Height < line * 3 || BodyWidth < line * 15) throw new ArgumentOutOfRangeException(nameof(height));
    }
}
