using MediRoute.Engine.Graphs;

namespace MediRoute.Engine.Benchmarks;

/// <summary>Seeded test maps for benchmarks and tests: a jittered grid whose edges are never shorter than the straight line (A-3).</summary>
public static class SyntheticGraph
{
    public static Graph Grid(int width, int height, int seed, double spacingMeters = 120, int hospitalEvery = 0)
    {
        var rng = new Random(seed);
        var g = new Graph();
        int Id(int x, int y) => y * width + x;
        const double lat0 = 31.5, lon0 = 74.3;
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var px = x * spacingMeters + (rng.NextDouble() - 0.5) * spacingMeters * 0.5;
                var py = y * spacingMeters + (rng.NextDouble() - 0.5) * spacingMeters * 0.5;
                var type = hospitalEvery > 0 && Id(x, y) % hospitalEvery == hospitalEvery - 1 ? NodeType.Hospital : NodeType.Junction;
                g.AddNode(new Node(Id(x, y), px, py, type, null,
                    lat0 + py / 110_540.0, lon0 + px / (111_320.0 * Math.Cos(lat0 * Math.PI / 180))));
            }
        var edgeId = 0;
        void Link(int a, int b)
        {
            var na = g.GetNode(a); var nb = g.GetNode(b);
            var straight = GraphValidator.StraightLine(na, nb);
            g.AddEdge(new Edge(edgeId++, a, b, straight * (1.0 + rng.NextDouble() * 0.35)));
        }
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                if (x + 1 < width) Link(Id(x, y), Id(x + 1, y));
                if (y + 1 < height) Link(Id(x, y), Id(x, y + 1));
                if (x + 1 < width && y + 1 < height && rng.NextDouble() < 0.15) Link(Id(x, y), Id(x + 1, y + 1));
            }
        return g;
    }

    /// <summary>Random points in a square for spatial-index benchmarks.</summary>
    public static List<Node> RandomPoints(int count, int seed, double size = 10_000)
    {
        var rng = new Random(seed);
        var list = new List<Node>(count);
        for (var i = 0; i < count; i++)
            list.Add(new Node(i, rng.NextDouble() * size, rng.NextDouble() * size, NodeType.Junction, null,
                31.5 + rng.NextDouble() * 0.09, 74.3 + rng.NextDouble() * 0.09));
        return list;
    }
}
