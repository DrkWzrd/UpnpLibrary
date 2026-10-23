using Microsoft.Extensions.Caching.Memory;
using Xunit;

namespace UpnpLibrary.Tests;

public class MemoryCacheDictionaryWrapperTests
{
    [Fact]
    public void AddAndGet_RoundTrips()
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        var dict = new MemoryCacheDictionaryWrapper<string, int>(cache);

        cache.Set("a", 1, TimeSpan.FromMinutes(5));
        cache.Set("b", 2, TimeSpan.FromMinutes(5));

        Assert.Equal(1, dict["a"]);
        Assert.Equal(2, dict["b"]);
        Assert.Equal(2, dict.Count);
    }

    [Fact]
    public void MissingKey_Throws()
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        var dict = new MemoryCacheDictionaryWrapper<string, int>(cache);

        Assert.Throws<KeyNotFoundException>(() => _ = dict["missing"]);
        Assert.False(dict.ContainsKey("missing"));
        Assert.False(dict.TryGetValue("missing", out _));
    }

    [Fact]
    public void TryGetValue_ReturnsValue()
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        var dict = new MemoryCacheDictionaryWrapper<string, int>(cache);

        cache.Set("a", 42, TimeSpan.FromMinutes(5));

        Assert.True(dict.TryGetValue("a", out int value));
        Assert.Equal(42, value);
    }

    [Fact]
    public void Enumeration_ReturnsAllEntries()
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        var dict = new MemoryCacheDictionaryWrapper<string, int>(cache);

        cache.Set("a", 1, TimeSpan.FromMinutes(5));
        cache.Set("b", 2, TimeSpan.FromMinutes(5));
        cache.Set("c", 3, TimeSpan.FromMinutes(5));

        // MemoryCache has no ordering guarantees; compare as sets.
        Assert.Equal(new[] { "a", "b", "c" }, dict.Keys.OrderBy(k => k));
        Assert.Equal(new[] { 1, 2, 3 }, dict.Values.OrderBy(v => v));
        Assert.Equal(3, dict.Count);

        var pairs = dict.ToArray();
        Assert.Equal(3, pairs.Length);
        Assert.Contains(pairs, p => p.Key == "a" && p.Value == 1);
    }

    [Fact]
    public void ExpiredEntries_AreNotVisible()
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        var dict = new MemoryCacheDictionaryWrapper<string, int>(cache);

        cache.Set("a", 1, TimeSpan.FromMilliseconds(1));
        Thread.Sleep(20);

        Assert.Empty(dict);
        Assert.False(dict.ContainsKey("a"));
    }
}
