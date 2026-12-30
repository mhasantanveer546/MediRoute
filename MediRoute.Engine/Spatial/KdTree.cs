using MediRoute.Engine.Collections;
using MediRoute.Engine.Graphs;

namespace MediRoute.Engine.Spatial;

/// <summary>
/// MAP-04, SPATIAL-01..03: 2-d tree over the projected X/Y metres of a set of nodes.
/// Nearest is O(log n) on average. Immutable after construction, so any number of threads may query it.
/// Ties in distance go to the lower node id (A-13). Map taps (lat, lon) are converted with <see cref="GeoProjector"/>.
/// </summary>
public sealed class KdTree : ISpatialIndex
{
    private readonly Node[] _a;          // implicit balanced tree: the node of range [lo, hi) is at (lo + hi) / 2
    private readonly byte[] _axis;       // split axis of the node stored at each index (0 = X, 1 = Y)
    private readonly GeoProjector _projector;

    public KdTree(IEnumerable<Node> nodes)
    {
        _a = nodes.ToArray();
        _axis = new byte[_a.Length];
        _projector = GeoProjector.Fit(_a);
        Build(0, _a.Length, 0);
    }

    public int Count => _a.Length;
    public GeoProjector Projector => _projector;

    private void Build(int lo, int hi, int depth)
    {
        if (hi - lo <= 0) return;
        var axis = (byte)(depth % 2);
        Array.Sort(_a, lo, hi - lo, axis == 0 ? XComparer.Instance : YComparer.Instance);
        var mid = (lo + hi) / 2;
        _axis[mid] = axis;
        Build(lo, mid, depth + 1);
        Build(mid + 1, hi, depth + 1);
    }

    private sealed class XComparer : IComparer<Node>
    {
        public static readonly XComparer Instance = new();
        public int Compare(Node? a, Node? b) { var c = a!.X.CompareTo(b!.X); return c != 0 ? c : a.Id.CompareTo(b.Id); }
    }

    private sealed class YComparer : IComparer<Node>
    {
        public static readonly YComparer Instance = new();
        public int Compare(Node? a, Node? b) { var c = a!.Y.CompareTo(b!.Y); return c != 0 ? c : a.Id.CompareTo(b.Id); }
    }

    // ------------------------------------------------------------------ nearest

    /// <summary>Nearest node to a map point. Throws InvalidOperationException when the tree is empty (use TryNearest to avoid that).</summary>
    public Node Nearest(double lat, double lon)
        => TryNearest(lat, lon) ?? throw new InvalidOperationException("The map has no nodes.");

    public Node? TryNearest(double lat, double lon)
    {
        var (x, y) = _projector.ToXY(lat, lon);
        return NearestXY(x, y);
    }

    public Node? NearestXY(double x, double y, Func<Node, bool>? predicate = null)
    {
        Node? best = null;
        var bestD2 = double.PositiveInfinity;
        Search(0, _a.Length, x, y, predicate, ref best, ref bestD2);
        return best;
    }

    private void Search(int lo, int hi, double x, double y, Func<Node, bool>? predicate, ref Node? best, ref double bestD2)
    {
        if (hi - lo <= 0) return;
        var mid = (lo + hi) / 2;
        var p = _a[mid];
        var dx = p.X - x; var dy = p.Y - y;
        var d2 = dx * dx + dy * dy;
        if ((d2 < bestD2 || (d2 == bestD2 && best is not null && p.Id < best.Id)) && (predicate is null || predicate(p)))
        {
            best = p; bestD2 = d2;
        }

        var diff = _axis[mid] == 0 ? x - p.X : y - p.Y;
        var (nearLo, nearHi, farLo, farHi) = diff < 0 ? (lo, mid, mid + 1, hi) : (mid + 1, hi, lo, mid);
        Search(nearLo, nearHi, x, y, predicate, ref best, ref bestD2);
        if (diff * diff <= bestD2)   // <= so an equally distant node with a lower id is not missed
            Search(farLo, farHi, x, y, predicate, ref best, ref bestD2);
    }

    // ------------------------------------------------------------------ k nearest (SPATIAL-02)

    public IReadOnlyList<Node> KNearest(double lat, double lon, int k)
    {
        var (x, y) = _projector.ToXY(lat, lon);
        return KNearestXY(x, y, k);
    }

    /// <summary>The k closest nodes, nearest first, using a max-heap of size k. O(n log k) worst case, much less in practice.</summary>
    public IReadOnlyList<Node> KNearestXY(double x, double y, int k, Func<Node, bool>? predicate = null)
    {
        if (k <= 0 || _a.Length == 0) return Array.Empty<Node>();
        var heap = new MinHeap<(double D2, Node Node)>(WorstFirst.Instance);   // root = worst of the best k
        KSearch(0, _a.Length, x, y, k, predicate, heap);
        var result = new List<(double D2, Node Node)>(heap.Count);
        while (heap.TryPop(out var item)) result.Add(item);
        result.Sort((l, r) => l.D2 != r.D2 ? l.D2.CompareTo(r.D2) : l.Node.Id.CompareTo(r.Node.Id));
        return result.Select(r => r.Node).ToList();
    }

    private sealed class WorstFirst : IComparer<(double D2, Node Node)>
    {
        public static readonly WorstFirst Instance = new();
        public int Compare((double D2, Node Node) a, (double D2, Node Node) b)
        {
            var c = b.D2.CompareTo(a.D2);
            return c != 0 ? c : b.Node.Id.CompareTo(a.Node.Id);
        }
    }

    private void KSearch(int lo, int hi, double x, double y, int k, Func<Node, bool>? predicate, MinHeap<(double D2, Node Node)> heap)
    {
        if (hi - lo <= 0) return;
        var mid = (lo + hi) / 2;
        var p = _a[mid];
        var dx = p.X - x; var dy = p.Y - y;
        var d2 = dx * dx + dy * dy;
        if (predicate is null || predicate(p))
        {
            if (heap.Count < k) heap.Push((d2, p));
            else
            {
                var worst = heap.Peek();
                if (d2 < worst.D2 || (d2 == worst.D2 && p.Id < worst.Node.Id)) { heap.Pop(); heap.Push((d2, p)); }
            }
        }

        var diff = _axis[mid] == 0 ? x - p.X : y - p.Y;
        var (nearLo, nearHi, farLo, farHi) = diff < 0 ? (lo, mid, mid + 1, hi) : (mid + 1, hi, lo, mid);
        KSearch(nearLo, nearHi, x, y, k, predicate, heap);
        if (heap.Count < k || diff * diff <= heap.Peek().D2)
            KSearch(farLo, farHi, x, y, k, predicate, heap);
    }

    // ------------------------------------------------------------------ lazy best-first (SPATIAL-03)

    public IEnumerable<Node> NearestFirst(double lat, double lon, Func<Node, bool>? predicate = null)
    {
        var (x, y) = _projector.ToXY(lat, lon);
        return NearestFirstXY(x, y, predicate);
    }

    private readonly record struct Entry(double Bound2, int Lo, int Hi, int Point);

    private sealed class EntryComparer : IComparer<Entry>
    {
        public static readonly EntryComparer Instance = new();
        public int Compare(Entry a, Entry b)
        {
            var c = a.Bound2.CompareTo(b.Bound2);
            if (c != 0) return c;
            var ap = a.Point >= 0; var bp = b.Point >= 0;
            if (ap != bp) return ap ? -1 : 1;                 // points before subtrees on ties
            return ap ? a.Point.CompareTo(b.Point) : a.Lo.CompareTo(b.Lo);
        }
    }

    /// <summary>
    /// Yields nodes in increasing straight-line distance from (x, y), skipping those the predicate rejects.
    /// Lazy: the predicate is evaluated only for nodes that are actually reached, and nothing beyond the nodes the caller consumes is visited.
    /// </summary>
    public IEnumerable<Node> NearestFirstXY(double x, double y, Func<Node, bool>? predicate = null)
    {
        if (_a.Length == 0) yield break;
        var heap = new MinHeap<Entry>(EntryComparer.Instance);
        heap.Push(new Entry(0, 0, _a.Length, -1));

        while (heap.TryPop(out var e))
        {
            if (e.Point >= 0)
            {
                var node = _a[e.Point];
                if (predicate is null || predicate(node)) yield return node;
                continue;
            }
            if (e.Hi - e.Lo <= 0) continue;

            var mid = (e.Lo + e.Hi) / 2;
            var p = _a[mid];
            var dx = p.X - x; var dy = p.Y - y;
            heap.Push(new Entry(dx * dx + dy * dy, 0, 0, mid));

            var diff = _axis[mid] == 0 ? x - p.X : y - p.Y;
            var plane2 = diff * diff;
            var (nearLo, nearHi, farLo, farHi) = diff < 0 ? (e.Lo, mid, mid + 1, e.Hi) : (mid + 1, e.Hi, e.Lo, mid);
            if (nearHi - nearLo > 0) heap.Push(new Entry(e.Bound2, nearLo, nearHi, -1));
            if (farHi - farLo > 0) heap.Push(new Entry(Math.Max(e.Bound2, plane2), farLo, farHi, -1));
        }
    }
}
