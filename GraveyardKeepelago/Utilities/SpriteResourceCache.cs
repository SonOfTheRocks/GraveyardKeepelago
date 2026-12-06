using System;
using System.Collections.Generic;
using System.IO;

namespace GraveyardKeepelago.Utilities;

// Keep resource lifetime and retry/cache behavior testable without starting Unity.
internal sealed class SpriteResourceCache<T> where T : class
{
    private readonly Dictionary<string, T> _cache = new(StringComparer.Ordinal);
    private readonly Func<string, Stream> _open;
    private readonly Func<byte[], T> _decode;
    private readonly Func<T, bool> _isAlive;

    internal SpriteResourceCache(Func<string, Stream> open, Func<byte[], T> decode, Func<T, bool> isAlive)
    {
        _open = open;
        _decode = decode;
        _isAlive = isAlive;
    }

    internal T Get(string name)
    {
        if (_cache.TryGetValue(name, out var cached) && _isAlive(cached)) return cached;
        _cache.Remove(name);
        using var stream = _open(name);
        if (stream == null) return null;
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var sprite = _decode(buffer.ToArray());
        if (sprite != null && _isAlive(sprite)) _cache[name] = sprite;
        return sprite;
    }
}
