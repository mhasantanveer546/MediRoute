namespace MediRoute.Engine.Graphs;

/// <summary>
/// MAP-01: weighted undirected graph stored as an adjacency list.
/// Topology (nodes and edges) is built once and then only read (A-1). Dynamic edge state (blocked, congested)
/// is kept in a copy-on-write table, so routing threads never see a half-updated state and never need a lock (MAP-05, A-10).
/// </summary>
public sealed class Graph
{
    /// <summary>Congested roads cost this many times their length (MAP-05).</summary>
    public const double CongestionFactor = 3.0;

    private readonly Dictionary<int, Node> _nodes = new();
    private readonly Dictionary<int, Edge> _edges = new();
    private readonly Dictionary<int, List<Edge>> _adjacency = new();

    private readonly object _stateGate = new();
    private volatile IReadOnlyDictionary<int, EdgeStatus> _state = new Dictionary<int, EdgeStatus>();
    private long _version;

    public int NodeCount => _nodes.Count;
    public int EdgeCount => _edges.Count;
    public IEnumerable<Node> Nodes => _nodes.Values;
    public IEnumerable<Edge> Edges => _edges.Values;

    /// <summary>Increases on every edge-state change. Caches use it to know they are stale.</summary>
    public long Version => Interlocked.Read(ref _version);

    /// <summary>Raised after any edge-state change (the route cache clears itself on this).</summary>
    public event Action? EdgeStateChanged;

    public Node GetNode(int id) => _nodes[id];
    public bool TryGetNode(int id, out Node node) => _nodes.TryGetValue(id, out node!);
    public bool ContainsNode(int id) => _nodes.ContainsKey(id);
    public bool TryGetEdge(int id, out Edge edge) => _edges.TryGetValue(id, out edge!);
    public bool ContainsEdge(int id) => _edges.ContainsKey(id);

    public void AddNode(Node node)
    {
        if (!_nodes.TryAdd(node.Id, node))
            throw new ArgumentException($"Duplicate node id {node.Id}");
        _adjacency[node.Id] = new List<Edge>();
    }

    public void AddEdge(Edge edge)
    {
        if (!_nodes.ContainsKey(edge.From) || !_nodes.ContainsKey(edge.To))
            throw new ArgumentException($"Edge {edge.Id} references an unknown node");
        if (!_edges.TryAdd(edge.Id, edge))
            throw new ArgumentException($"Duplicate edge id {edge.Id}");
        _adjacency[edge.From].Add(edge);
        if (edge.To != edge.From) _adjacency[edge.To].Add(edge);
    }

    public IReadOnlyList<Edge> EdgesOf(int nodeId) => _adjacency[nodeId];

    /// <summary>The shortest edge joining two nodes (by length, ignoring state), or null. Missing nodes give null.</summary>
    public Edge? FindEdge(int a, int b)
    {
        if (!_adjacency.TryGetValue(a, out var list)) return null;
        Edge? best = null;
        foreach (var e in list)
            if (e.Other(a) == b && (best is null || e.Distance < best.Distance))
                best = e;
        return best;
    }

    // ---------------------------------------------------------------- edge state (MAP-05, A-10)

    public EdgeStatus GetEdgeStatus(int edgeId)
        => _state.TryGetValue(edgeId, out var s) ? s : EdgeStatus.Open;

    /// <summary>Snapshot of every edge that is not Open (edge id to status).</summary>
    public IReadOnlyDictionary<int, EdgeStatus> EdgeStates => _state;

    /// <summary>Cost of using the edge: its length, times 3 when congested, infinite when blocked. Applies to both directions.</summary>
    public double EffectiveWeight(Edge edge)
    {
        if (_state.Count == 0) return edge.Distance;
        return _state.TryGetValue(edge.Id, out var s)
            ? s switch { EdgeStatus.Blocked => double.PositiveInfinity, EdgeStatus.Congested => edge.Distance * CongestionFactor, _ => edge.Distance }
            : edge.Distance;
    }

    public bool IsBlocked(Edge edge) => _state.TryGetValue(edge.Id, out var s) && s == EdgeStatus.Blocked;

    /// <summary>Sets one edge's state. Throws ArgumentException for an unknown edge id.</summary>
    public void SetEdgeStatus(int edgeId, EdgeStatus status)
    {
        if (!_edges.ContainsKey(edgeId)) throw new ArgumentException($"Unknown edge {edgeId}.");
        lock (_stateGate)
        {
            var copy = new Dictionary<int, EdgeStatus>(_state);
            if (status == EdgeStatus.Open) copy.Remove(edgeId); else copy[edgeId] = status;
            _state = copy;
            Interlocked.Increment(ref _version);
        }
        EdgeStateChanged?.Invoke();
    }

    /// <summary>Replaces the whole state table in one step (startup, reset, or rebuilding memory from the database). Unknown edge ids are ignored.</summary>
    public void ReplaceEdgeStates(IEnumerable<KeyValuePair<int, EdgeStatus>> states)
    {
        var copy = new Dictionary<int, EdgeStatus>();
        foreach (var (id, status) in states)
            if (status != EdgeStatus.Open && _edges.ContainsKey(id)) copy[id] = status;
        lock (_stateGate)
        {
            _state = copy;
            Interlocked.Increment(ref _version);
        }
        EdgeStateChanged?.Invoke();
    }

    // ---------------------------------------------------------------- connectivity (MAP-02)

    /// <summary>Breadth-first search over every edge regardless of state. Returns the node-id sets of each connected component, largest first.</summary>
    public IReadOnlyList<IReadOnlyList<int>> ConnectedComponents()
    {
        var seen = new HashSet<int>();
        var components = new List<IReadOnlyList<int>>();
        foreach (var start in _nodes.Keys.OrderBy(k => k))
        {
            if (!seen.Add(start)) continue;
            var component = new List<int> { start };
            var queue = new Queue<int>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var u = queue.Dequeue();
                foreach (var e in _adjacency[u])
                {
                    var v = e.Other(u);
                    if (seen.Add(v)) { component.Add(v); queue.Enqueue(v); }
                }
            }
            components.Add(component);
        }
        components.Sort((a, b) => b.Count != a.Count ? b.Count.CompareTo(a.Count) : a[0].CompareTo(b[0]));
        return components;
    }

    /// <summary>Nodes that cannot be reached from the main (largest) part of the map, including nodes with no road at all.</summary>
    public IReadOnlyList<int> FindIsolatedNodes()
    {
        var components = ConnectedComponents();
        if (components.Count <= 1) return Array.Empty<int>();
        return components.Skip(1).SelectMany(c => c).OrderBy(id => id).ToList();
    }
}
