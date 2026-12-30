using MediRoute.Engine.Graphs;

namespace MediRoute.Engine.Routing;

/// <summary>Where a vehicle is on its route (MAP-06, A-9).</summary>
public sealed record PlaybackState(
    double Lat,
    double Lon,
    bool Finished,
    int LastNodeIndex,
    double TravelledMeters,
    double RemainingMeters,
    IReadOnlyList<double[]> RemainingPoints);

/// <summary>
/// Computes a vehicle's position from the distance it has travelled along its node path. The server calls this with the
/// simulation clock (distance = elapsed simulated seconds x speed), so the position never depends on the browser (A-9).
/// Segment length is the edge's effective weight; a blocked edge that is still on an old path counts with its plain length.
/// </summary>
public static class RoutePlayback
{
    public static double SegmentWeight(Graph graph, int a, int b)
    {
        if (!graph.ContainsNode(a)) return 0;
        var best = double.PositiveInfinity;
        double plain = double.PositiveInfinity;
        foreach (var e in graph.EdgesOf(a))
        {
            if (e.Other(a) != b) continue;
            plain = Math.Min(plain, e.Distance);
            var w = graph.EffectiveWeight(e);
            if (w < best) best = w;
        }
        if (double.IsPositiveInfinity(best)) best = plain;
        return double.IsPositiveInfinity(best) ? 0 : best;
    }

    public static double PathLength(Graph graph, IReadOnlyList<int> path)
    {
        double total = 0;
        for (var i = 1; i < path.Count; i++) total += SegmentWeight(graph, path[i - 1], path[i]);
        return total;
    }

    /// <summary>Distance along the path from its start to the node at <paramref name="index"/>.</summary>
    public static double DistanceToIndex(Graph graph, IReadOnlyList<int> path, int index)
    {
        double total = 0;
        for (var i = 1; i <= index && i < path.Count; i++) total += SegmentWeight(graph, path[i - 1], path[i]);
        return total;
    }

    public static PlaybackState At(Graph graph, IReadOnlyList<int> path, double travelledMeters)
    {
        var valid = path.Where(graph.ContainsNode).ToList();
        if (valid.Count == 0) return new PlaybackState(0, 0, true, 0, 0, 0, Array.Empty<double[]>());

        var travelled = double.IsFinite(travelledMeters) ? Math.Max(0, travelledMeters) : 0;
        double acc = 0;
        for (var i = 1; i < valid.Count; i++)
        {
            var w = SegmentWeight(graph, valid[i - 1], valid[i]);
            if (travelled < acc + w || w <= 0 && travelled <= acc)
            {
                var fraction = w > 0 ? Math.Clamp((travelled - acc) / w, 0, 1) : 0;
                var geometry = SegmentPoints(graph, valid[i - 1], valid[i]);
                var (pos, rest) = SplitPolyline(geometry, fraction);

                var remainingPoints = new List<double[]> { pos };
                remainingPoints.AddRange(rest);
                double remaining = w * (1 - fraction);
                for (var k = i + 1; k < valid.Count; k++)
                {
                    var seg = SegmentPoints(graph, valid[k - 1], valid[k]);
                    remainingPoints.AddRange(seg.Skip(1));
                    remaining += SegmentWeight(graph, valid[k - 1], valid[k]);
                }
                return new PlaybackState(pos[1], pos[0], false, i - 1, travelled, remaining, remainingPoints);
            }
            acc += w;
        }

        var last = graph.GetNode(valid[^1]);
        return new PlaybackState(last.Lat, last.Lon, true, valid.Count - 1, acc, 0, new List<double[]> { new[] { last.Lon, last.Lat } });
    }

    /// <summary>[lon, lat] points from node a to node b along the road shape, both ends included.</summary>
    public static List<double[]> SegmentPoints(Graph graph, int a, int b)
    {
        var na = graph.GetNode(a);
        var nb = graph.GetNode(b);
        var points = new List<double[]> { new[] { na.Lon, na.Lat } };

        Edge? chosen = null;
        var bestW = double.PositiveInfinity;
        foreach (var e in graph.EdgesOf(a))
        {
            if (e.Other(a) != b) continue;
            var w = graph.EffectiveWeight(e);
            if (chosen is null || w < bestW) { chosen = e; bestW = w; }
        }
        if (chosen?.Points is { Count: > 0 } pts)
            points.AddRange((chosen.From == a ? pts : pts.Reverse()).Where(p => p.Length >= 2));
        points.Add(new[] { nb.Lon, nb.Lat });
        return points;
    }

    private static (double[] Position, List<double[]> Remaining) SplitPolyline(List<double[]> points, double fraction)
    {
        var lengths = new double[points.Count - 1];
        double total = 0;
        for (var i = 0; i < lengths.Length; i++)
        {
            lengths[i] = Approx(points[i], points[i + 1]);
            total += lengths[i];
        }
        if (total <= 0) return (points[0], points.Skip(1).ToList());

        var target = fraction * total;
        double acc = 0;
        for (var i = 0; i < lengths.Length; i++)
        {
            if (acc + lengths[i] >= target)
            {
                var t = lengths[i] > 0 ? (target - acc) / lengths[i] : 0;
                var pos = new[]
                {
                    points[i][0] + (points[i + 1][0] - points[i][0]) * t,
                    points[i][1] + (points[i + 1][1] - points[i][1]) * t
                };
                return (pos, points.Skip(i + 1).ToList());
            }
            acc += lengths[i];
        }
        return (points[^1], new List<double[]>());
    }

    private static double Approx(double[] a, double[] b)
    {
        var cos = Math.Cos((a[1] + b[1]) * 0.5 * Math.PI / 180.0);
        var dx = (b[0] - a[0]) * cos;
        var dy = b[1] - a[1];
        return Math.Sqrt(dx * dx + dy * dy) * 111_320.0;
    }
}
