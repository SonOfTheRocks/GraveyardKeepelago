using System;
using System.Reflection;
using GraveyardKeepelago.Utilities;
using UnityEngine;

public static class APSpriteLoader
{
    internal const int CanvasSize = 48;
    private static readonly SpriteResourceCache<Sprite> Cache = new(
        name => Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName(name)),
        Decode, sprite => sprite != null && sprite.texture != null);

    internal static string ResourceName(string fileName) => $"GraveyardKeepelago.Resources.{fileName}.png";

    // Called on the game thread. Unity's destroyed objects must not remain cache hits.
    public static Sprite GetSprite(string fileName)
    {
        var sprite = Cache.Get(fileName);
        if (sprite == null) Debug.LogError($"Failed to load embedded sprite: {ResourceName(fileName)}");
        return sprite;
    }

    private static Sprite Decode(byte[] data)
    {
        Texture2D source = null;
        Texture2D canvas = null;
        Sprite sprite = null;
        try
        {
            source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!source.LoadImage(data) || source.width > CanvasSize || source.height > CanvasSize)
                throw new InvalidOperationException("Invalid or oversized embedded AP icon.");
            canvas = new Texture2D(CanvasSize, CanvasSize, TextureFormat.RGBA32, false)
            { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            canvas.SetPixels32(new Color32[CanvasSize * CanvasSize]);
            // Arrange the existing artwork without resampling or changing its pixels.
            canvas.SetPixels32((CanvasSize - source.width) / 2, (CanvasSize - source.height) / 2,
                source.width, source.height, source.GetPixels32());
            canvas.Apply(false, true);
            sprite = Sprite.Create(canvas, new Rect(0, 0, CanvasSize, CanvasSize),
                new Vector2(0.5f, 0.5f), CanvasSize, 0, SpriteMeshType.FullRect);
            if (sprite == null) throw new InvalidOperationException("Could not create the embedded AP sprite.");
            return sprite;
        }
        catch
        {
            if (sprite != null) UnityEngine.Object.Destroy(sprite);
            if (canvas != null) UnityEngine.Object.Destroy(canvas);
            throw;
        }
        finally
        {
            if (source != null) UnityEngine.Object.Destroy(source);
        }
    }
}
