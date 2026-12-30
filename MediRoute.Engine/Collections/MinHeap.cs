namespace MediRoute.Engine.Collections;

/// <summary>
/// Custom binary min-heap (array-backed). Used by routing, the KD-tree, ORD-03, DISP-01 and INV-04.
/// Push and Pop are O(log n), Peek is O(1). Ties are not ordered; add a tie-break to the comparer when you need one.
/// </summary>
public sealed class MinHeap<T>
{
    private readonly List<T> _items = new();
    private readonly IComparer<T> _comparer;

    public MinHeap(IComparer<T>? comparer = null) => _comparer = comparer ?? Comparer<T>.Default;

    public int Count => _items.Count;
    public bool IsEmpty => _items.Count == 0;

    public void Clear() => _items.Clear();

    public void Push(T item)
    {
        _items.Add(item);
        SiftUp(_items.Count - 1);
    }

    /// <summary>Removes and returns the smallest item. Throws InvalidOperationException when empty (use TryPop to avoid that).</summary>
    public T Pop()
    {
        if (_items.Count == 0) throw new InvalidOperationException("The heap is empty.");
        var root = _items[0];
        var last = _items.Count - 1;
        _items[0] = _items[last];
        _items.RemoveAt(last);
        if (_items.Count > 0) SiftDown(0);
        return root;
    }

    public bool TryPop(out T item)
    {
        if (_items.Count == 0) { item = default!; return false; }
        item = Pop();
        return true;
    }

    public T Peek()
    {
        if (_items.Count == 0) throw new InvalidOperationException("The heap is empty.");
        return _items[0];
    }

    public bool TryPeek(out T item)
    {
        if (_items.Count == 0) { item = default!; return false; }
        item = _items[0];
        return true;
    }

    private void SiftUp(int i)
    {
        var item = _items[i];
        while (i > 0)
        {
            var parent = (i - 1) / 2;
            if (_comparer.Compare(item, _items[parent]) >= 0) break;
            _items[i] = _items[parent];
            i = parent;
        }
        _items[i] = item;
    }

    private void SiftDown(int i)
    {
        var count = _items.Count;
        var item = _items[i];
        while (true)
        {
            var child = 2 * i + 1;
            if (child >= count) break;
            if (child + 1 < count && _comparer.Compare(_items[child + 1], _items[child]) < 0) child++;
            if (_comparer.Compare(_items[child], item) >= 0) break;
            _items[i] = _items[child];
            i = child;
        }
        _items[i] = item;
    }
}
