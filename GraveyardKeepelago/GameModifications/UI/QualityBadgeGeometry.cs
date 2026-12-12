using System;

namespace GraveyardKeepelago.GameModifications.UI;

// Rendered-bounds calculation from PR #2; uses existing native artwork only.
internal static class QualityBadgeGeometry
{
    internal static bool IsTrapBadge(string name) => name == "i_skull" || name == "i_skull(Clone)";

    internal static (float Left, float Bottom, float Right, float Top) StarReference(
        float left, float bottom, float right, float top, float nativeWidth, float nativeHeight, float pixelSize)
    {
        if (!Positive(nativeWidth) || !Positive(nativeHeight) || !Positive(pixelSize)) return (left, bottom, right, top);
        var width = Math.Min(right - left, nativeWidth * pixelSize);
        var height = Math.Min(top - bottom, nativeHeight * pixelSize);
        return (right - width, top - height, right, top);
    }

    internal static (float Scale, float X, float Y) FitRendered(float left, float bottom, float right, float top,
        float starLeft, float starBottom, float starRight, float starTop)
    {
        if (!Positive(right - left) || !Positive(top - bottom) || !Positive(starRight - starLeft) || !Positive(starTop - starBottom))
            return (1, 0, 0);
        var scale = Math.Min(1, Math.Min((starRight - starLeft) / (right - left), (starTop - starBottom) / (top - bottom)));
        return (scale, starRight - right * scale, starTop - top * scale);
    }

    private static bool Positive(float value) => value > 0 && !float.IsInfinity(value) && !float.IsNaN(value);
}
