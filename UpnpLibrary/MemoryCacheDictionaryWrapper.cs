using Microsoft.Extensions.Caching.Memory;
using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace UpnpLibrary;

internal class MemoryCacheDictionaryWrapper<K, V> : IReadOnlyDictionary<K, V>
    where K : notnull
{
    private readonly MemoryCache _cache;

    private readonly SemaphoreSlim _semaphore = new(1, 1);

    public V this[K key]
    {
        get
        {
            _semaphore.Wait();
            try
            {
                return _cache.Get<V>(key) ?? throw new KeyNotFoundException();
            }
            finally
            {
                _ = _semaphore.Release();
            }
        }
    }

    public IEnumerable<K> Keys => _cache.Keys.Cast<K>();

    public IEnumerable<V> Values => throw new NotSupportedException();

    public int Count
    {
        get
        {
            _semaphore.Wait();
            try
            {
                return _cache.Count;
            }
            finally
            {
                _ = _semaphore.Release();
            }
        }
    }

    public MemoryCacheDictionaryWrapper(MemoryCache cache)
    {
        _cache = cache;
    }

    public bool ContainsKey(K key)
    {
        _semaphore.Wait();
        try
        {
            return _cache.TryGetValue(key, out _);
        }
        finally
        {
            _ = _semaphore.Release();
        }
    }

    public IEnumerator<KeyValuePair<K, V>> GetEnumerator()
    {
        throw new NotSupportedException();
    }

    public bool TryGetValue(K key, [MaybeNullWhen(false)] out V value)
    {
        _semaphore.Wait();
        try
        {
            return _cache.TryGetValue(key, out value);
        }
        finally
        {
            _ = _semaphore.Release();
        }
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }
}
