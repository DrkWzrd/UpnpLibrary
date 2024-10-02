using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace UpnpLibrary;

internal class QueueSet<T> : ICollection<T>, IReadOnlyCollection<T>
{

    private readonly Queue<T> _queue;
    private readonly HashSet<T> _set;

    public QueueSet(IEqualityComparer<T>? comparer = null)
    {
        _queue = [];
        _set = new HashSet<T>(comparer);
    }

    public int Count => _queue.Count;

    public bool TryEnqueue(T item)
    {
        if (_set.Add(item))
        {
            _queue.Enqueue(item);
            return true;
        }
        return false;
    }

    public bool TryDequeue([MaybeNullWhen(false)] out T item)
    {
        if (_queue.TryDequeue(out item))
        {
            _ = _set.Remove(item);
            return true;
        }
        return false;
    }

    public bool TryPeek([MaybeNullWhen(false)] out T item)
    {
        return _queue.TryPeek(out item);
    }

    public void Clear()
    {
        _queue.Clear();
        _set.Clear();
    }

    bool ICollection<T>.IsReadOnly => false;

    void ICollection<T>.Add(T item)
    {
        _ = TryEnqueue(item);
    }

    void ICollection<T>.Clear()
    {
        _queue.Clear();
        _set.Clear();
    }

    bool ICollection<T>.Contains(T item)
    {
        return _queue.Contains(item);
    }

    void ICollection<T>.CopyTo(T[] array, int arrayIndex)
    {
        _queue.CopyTo(array, arrayIndex);
    }

    bool ICollection<T>.Remove(T item)
    {
        throw new NotSupportedException();
    }

    public IEnumerator<T> GetEnumerator()
    {
        return _queue.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }
}
