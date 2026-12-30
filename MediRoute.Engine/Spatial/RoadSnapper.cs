using MediRoute.Engine.Graphs;

namespace MediRoute.Engine.Spatial;

/// <summary>Result of snapping a map tap to the road network.</summary>
public sealed record SnapResult(Node Node, double DistanceToRoadMeters, bool WithinRange);

/// <summary>
/// MAP-04: snaps a tapped point to the nearest graph node with the KD-tree and measures how far the tap is from the nearest road
/// (the real road shape, not just the nearest junction). A tap further than <see cref="MaxDistanceMeters"/> from any road is out of range.
/// </summary>
public sealed class RoadSnapper
{
    public const double DefaultMaxDistanceMeters = 600;
    private const int Candidates = 6;

    private readonly Graph _graph;
    private readonly KdTree _tree;

    public RoadSnapper(Graph graph, KdTree tree, double maxDistanceMeters = DefaultMaxDistanceMeters)
    {
        _graph = graph;
        _tree = tree;
        MaxDistanceMeters = maxDistanceMeters;
    }

    public double MaxDistanceMeters { get; }

    /// <summary>Null only when the map is empty or the coordinates are not finite.</summary>
    public SnapResult? Snap(double lat, double lon)
    {
        if (!double.IsFinite(lat) || !double.IsFinite(lon) || _tree.Count == 0) return null;
        var (x, y) = _tree.Projector.ToXY(lat, lon);
        var near = _tree.KNearestXY(x, y, Candidates);
        if (near.Count == 0) return null;

        var best = double.PositiveInfinity;
        foreach (var node in near)
        {
            best = Math.Min(best, Math.Sqrt(Dist2(x, y, node.X, node.Y)));
            foreach (var e in _graph.EdgesOf(node.Id))
            {
                var a = _graph.GetNode(e.From);
                var b = _graph.GetNode(e.To);
                var prev = (a.X, a.Y);
                if (e.Points is not null)
                    foreach (var pt in e.Points)
                    {
                        if (pt.Length < 2) continue;
                        var q = _tree.Projector.ToXY(pt[1], pt[0]);   // points are [lon, lat]
                        best = Math.Min(best, SegmentDistance(x, y, prev.Item1, prev.Item2, q.X, q.Y));
                        prev = q;
                    }
                best = Math.Min(best, SegmentDistance(x, y, prev.Item1, prev.Item2, b.X, b.Y));
            }
        }
        return new SnapResult(near[0], best, best <= MaxDistanceMeters);
    }

    private static double Dist2(double x1, double y1, double x2, double y2)
    {
        var dx = x1 - x2; var dy = y1 - y2;
        return dx * dx + dy * dy;
    }

    private static double SegmentDistance(double px, double py, double ax, double ay, double bx, double by)
    {
        var abx = bx - ax; var aby = by - ay;
        var len2 = abx * abx + aby * aby;
        if (len2 <= 0) return Math.Sqrt(Dist2(px, py, ax, ay));
        var t = Math.Clamp(((px - ax) * abx + (py - ay) * aby) / len2, 0, 1);
        return Math.Sqrt(Dist2(px, py, ax + t * abx, ay + t * aby));
    }
}
