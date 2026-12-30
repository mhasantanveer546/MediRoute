namespace MediRoute.Engine.Collections;

/// <summary>
/// ROUTE-06 (P1): least-recently-used cache. Dictionary + doubly linked list gives O(1) get and put.
/// Thread-safe (one lock): requests run concurrently. Call Clear on any edge change.
/// </summary>
public sealed class LruCache<TKey, TValue> where TKey : notnull
{
    private sealed class Entry
    {
        public TKey Key = default!;
        public TValue Value = default!;
    }

    private readonly object _gate = new();
    private readonly Dictionary<TKey, LinkedListNode<Entry>> _map = new();
    private readonly LinkedList<Entry> _order = new();   // first = most recently used

    public LruCache(int capacity)
    {
        if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be at least 1.");
        Capacity = capacity;
    }

    public int Capacity { get; }

    public int Count { get { lock (_gate) return _map.Count; } }

    public bool TryGet(TKey key, out TValue value)
    {
        lock (_gate)
        {
            if (_map.TryGetValue(key, out var node))
            {
                _order.Remove(node);
                _order.AddFirst(node);
                value = node.Value.Value;
                return true;
            }
        }
        value = default!;
        return false;
    }

    public void Put(TKey key, TValue value)
    {
        lock (_gate)
        {
            if (_map.TryGetValue(key, out var existing))
            {
                existing.Value.Value = value;
                _order.Remove(existing);
                _order.AddFirst(existing);
                return;
            }
            if (_map.Count >= Capacity)
            {
                var oldest = _order.Last!;
                _order.RemoveLast();
                _map.Remove(oldest.Value.Key);
            }
            var node = new LinkedListNode<Entry>(new Entry { Key = key, Value = value });
            _order.AddFirst(node);
            _map[key] = node;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _map.Clear();
            _order.Clear();
        }
    }
}
