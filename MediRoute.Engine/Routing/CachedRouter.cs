using MediRoute.Engine.Collections;
using MediRoute.Engine.Graphs;

namespace MediRoute.Engine.Routing;

/// <summary>
/// ROUTE-06 (P1): decorator that remembers recent answers (LRU). The cache is cleared when any edge changes:
/// the graph version is part of the check, so a stale answer can never be returned.
/// </summary>
public sealed class CachedRouter : IRouter
{
    private readonly IRouter _inner;
    private readonly LruCache<(int From, int To), RouteResult> _cache;
    private long _version = -1;
    private int _hits, _misses;

    public CachedRouter(IRouter inner, int capacity = 512)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _cache = new LruCache<(int, int), RouteResult>(capacity);
    }

    public int Hits => Volatile.Read(ref _hits);
    public int Misses => Volatile.Read(ref _misses);

    public void Clear() => _cache.Clear();

    public RouteResult FindPath(Graph graph, int source, int target)
    {
        var version = graph.Version;
        if (Interlocked.Exchange(ref _version, version) != version) _cache.Clear();

        if (_cache.TryGet((source, target), out var cached))
        {
            Interlocked.Increment(ref _hits);
            return cached;
        }
        var result = _inner.FindPath(graph, source, target);
        Interlocked.Increment(ref _misses);
        if (graph.Version == version) _cache.Put((source, target), result);   // do not cache an answer computed during a change
        return result;
    }
}
