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
}

internal sealed class JournalScrollLayout
{
    internal JournalRect Filter, OtherItems, History, Scrollbar, Status, Latest, Input, Send, Suggestion, Next, Use, Help;
    internal float TimeWidth, BodyWidth, Line, Gap;
    internal static float FitScale(float width, float height, float line) => Math.Min(1, Math.Min(width / (line * 35), height / (line * 20)));
    internal JournalScrollLayout(float width, float height, float line, float timeWidth)
    {
        foreach (var value in new[] { width, height, line, timeWidth })
            if (!(value > 0) || float.IsNaN(value) || float.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(width));
        if (width < line * 35 || height < line * 18) throw new ArgumentOutOfRangeException(nameof(width), "Journal viewport too small.");
        Line = line; Gap = line * 0.5f; TimeWidth = timeWidth;
        var left = -width / 2 + line; var content = width - line * 2; var button = line * 8; var row = line * 1.75f;
        Help = new JournalRect(left, -height / 2 + line * 2, content, line);
        Input = new JournalRect(left, Help.Top + Gap + row, content - button - Gap, row);
        Send = new JournalRect(left + content - button, Input.Top, button, row);
        Next = new JournalRect(left, Input.Top + Gap + row, button * 2, row);
        Use = new JournalRect(left + button * 2 + Gap, Next.Top, button * 2, row);
        Suggestion = new JournalRect(left, Next.Top + Gap + line, content, line);
        Status = new JournalRect(left, Suggestion.Top + Gap + line * 2.25f, content - button - Gap, line * 2.25f);
        Latest = new JournalRect(Send.X, Status.Top, button, row);
        var otherWidth = line * 14;
        Filter = new JournalRect(left, height / 2 - line, content - otherWidth - Gap, row);
        OtherItems = new JournalRect(left + content - otherWidth, Filter.Top, otherWidth, row);
        var top = Filter.Bottom - Gap;
        History = new JournalRect(left, top, content - line - Gap, top - Status.Top - Gap);
        Scrollbar = new JournalRect(left + content - line, top, line, History.Height);
        BodyWidth = History.Width - TimeWidth - Gap;
        if (History.Height < line * 3 || BodyWidth < line * 15) throw new ArgumentOutOfRangeException(nameof(height));
    }
}
