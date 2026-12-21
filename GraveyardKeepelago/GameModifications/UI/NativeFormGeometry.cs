using System;

namespace GraveyardKeepelago.GameModifications.UI;

// Shared by native row placement and the dialog body that reserves their space.
public static class NativeFormGeometry
{
    // PR #2 used a 268-unit form inside a 306-unit window at a font size of 16.
    public static (float Left, float Width) FieldRowBounds(float windowLeft, float windowRight, float fontSize)
    {
        var windowWidth = windowRight - windowLeft;
        var inset = Math.Min(19f * fontSize / 16f, windowWidth / 4f);
        return (windowLeft + inset, windowWidth - 2 * inset);
    }

    public static float ContentWidth(float nativeWidth, float fontSize) => nativeWidth + 4 * fontSize;
    public static float WindowWidth(float nativeWindowWidth, float nativeContentWidth, float contentWidth) =>
        nativeWindowWidth + contentWidth - nativeContentWidth;
    public static float RowTopOffset(int index, float lineHeight) => (1 + index * 2) * lineHeight;
    public static int StatusLineCount(int rowCount) => rowCount * 2 + 2;
}
