using Microsoft.Extensions.Caching.Memory;
using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace UpnpLibrary;

// MemoryCache is already thread-safe; no external synchronization needed.
internal class MemoryCacheDictionaryWrapper<K, V> : IReadOnlyDictionary<K, V>
    where K : notnull
    where V : notnull
{
    private readonly MemoryCache _cache;

    public V this[K key]
    {
        get
        {
            // A null value means the entry is absent (V is constrained notnull).
            return _cache.TryGetValue(key, out V? value) && value is not null
                ? value
                : throw new KeyNotFoundException();
        }
    }

    public IEnumerable<K> Keys => _cache.Keys.Cast<K>();

    public IEnumerable<V> Values
    {
        get
        {
            foreach (K key in Keys)
            {
                if (_cache.TryGetValue(key, out V? value) && value is not null)
                    yield return value;
            }
        }
    }

    public int Count => _cache.Count;

    public MemoryCacheDictionaryWrapper(MemoryCache cache)
    {
        _cache = cache;
    }

    public bool ContainsKey(K key) => _cache.TryGetValue(key, out _);

    public IEnumerator<KeyValuePair<K, V>> GetEnumerator()
    {
        foreach (K key in Keys)
        {
            if (_cache.TryGetValue(key, out V? value) && value is not null)
                yield return new KeyValuePair<K, V>(key, value);
        }
    }

    public bool TryGetValue(K key, [MaybeNullWhen(false)] out V value)
    {
        return _cache.TryGetValue(key, out value);
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
