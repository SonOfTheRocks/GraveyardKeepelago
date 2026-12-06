using System.Buffers.Binary;
using System.Security.Cryptography;
using GraveyardKeepelago.Utilities;

namespace GraveyardKeepelago.Tests;

public sealed class SpriteResourceCacheTests
{
    [Fact]
    public void SuccessfulDecodeIsCachedByExactNameAndClosesResourceStream()
    {
        var streams = new List<MemoryStream>();
        var calls = 0;
        var cache = new SpriteResourceCache<object>(name =>
        {
            Assert.StartsWith("icon", name);
            var stream = new MemoryStream([1, 2, 3]);
            streams.Add(stream);
            return stream;
        }, data => { Assert.Equal(new byte[] { 1, 2, 3 }, data); calls++; return new object(); }, _ => true);
        var first = cache.Get("icon");
        Assert.Same(first, cache.Get("icon"));
        Assert.NotSame(first, cache.Get("icon2"));
        Assert.Equal(2, calls);
        Assert.All(streams, stream => Assert.False(stream.CanRead));
    }

    [Fact]
    public void MissingResourceCanBeRetriedWithoutCallingDecoder()
    {
        var available = false;
        var calls = 0;
        var cache = new SpriteResourceCache<object>(_ => available ? new MemoryStream([1]) : null!,
            _ => { calls++; return new object(); }, _ => true);
        Assert.Null(cache.Get("icon"));
        Assert.Equal(0, calls);
        available = true;
        Assert.NotNull(cache.Get("icon"));
        Assert.Equal(1, calls);
    }

    [Fact]
    public void DecodeFailureClosesTheStreamAndDoesNotPoisonTheCache()
    {
        var streams = new List<MemoryStream>();
        var fail = true;
        var cache = new SpriteResourceCache<object>(_ =>
        {
            var stream = new MemoryStream([1]);
            streams.Add(stream);
            return stream;
        }, _ => fail ? throw new InvalidDataException() : new object(), _ => true);
        Assert.Throws<InvalidDataException>(() => cache.Get("icon"));
        Assert.False(Assert.Single(streams).CanRead);
        fail = false;
        Assert.NotNull(cache.Get("icon"));
        Assert.Equal(2, streams.Count);
    }

    [Fact]
    public void DestroyedNativeObjectAndNullDecodeAreRetried()
    {
        var alive = true;
        object? decoded = new object();
        var cache = new SpriteResourceCache<object>(_ => new MemoryStream([1]), _ => decoded!, _ => alive);
        var original = cache.Get("icon");
        alive = false;
        decoded = null;
        Assert.Null(cache.Get("icon"));
        alive = true;
        decoded = new object();
        Assert.Same(decoded, cache.Get("icon"));
        Assert.NotSame(original, decoded);
    }

    [Fact]
    public void ResourceReadFailureClosesStreamAndNeverCallsDecoder()
    {
        var stream = new BrokenStream();
        var cache = new SpriteResourceCache<object>(_ => stream,
            _ => throw new Xunit.Sdk.XunitException("Decoder must not see an incomplete resource."), _ => true);
        Assert.Throws<IOException>(() => cache.Get("icon"));
        Assert.False(stream.CanRead);
    }

    [Fact]
    public void EmbeddedIconIsTheUnmodifiedApproved32PixelArtwork()
    {
        // SHA-256 of the human-authored icon from PR #2, accompanied by docs/evidence permission files.
        using var stream = typeof(SpriteResourceCache<>).Assembly
            .GetManifestResourceStream("GraveyardKeepelago.Resources.archipelago_32x32.png");
        Assert.NotNull(stream);
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        var data = bytes.ToArray();
        Assert.Equal("3B94497F2F842051FE26DF943E12A660F185E44084E4C95E136C7DB1C39F76A9",
            Convert.ToHexString(SHA256.HashData(data)));
        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, data[..8]);
        Assert.Equal(32, BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(16, 4)));
        Assert.Equal(32, BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(20, 4)));
    }

    private sealed class BrokenStream : MemoryStream
    {
        public override void CopyTo(Stream destination, int bufferSize) => throw new IOException("Read failed.");
    }
}
