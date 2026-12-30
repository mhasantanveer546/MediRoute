using MediRoute.Engine.Graphs;

namespace MediRoute.Tests;

/// <summary>MAP-01 / MAP-02 / MAP-05 (Appendix C): add edges, list neighbours, sample JSON loads, validation, edge state.</summary>
public class GraphTests
{
    [Fact]
    public void AddEdge_MakesBothEndpointsNeighbours()
    {
        var g = new Graph();
        g.AddNode(new Node(1, 0, 0, NodeType.Junction, null));
        g.AddNode(new Node(2, 100, 0, NodeType.Junction, null));
        g.AddEdge(new Edge(10, 1, 2, 100));

        Assert.Single(g.EdgesOf(1));
        Assert.Single(g.EdgesOf(2));
        Assert.Equal(2, g.EdgesOf(1)[0].Other(1));
    }

    [Fact]
    public void AddEdge_UnknownNode_Throws()
    {
        var g = new Graph();
        g.AddNode(new Node(1, 0, 0, NodeType.Junction, null));
        Assert.Throws<ArgumentException>(() => g.AddEdge(new Edge(1, 1, 99, 5)));
    }

    [Fact]
    public void LoadFromJson_ParsesNodesEdgesAndCurves()
    {
        const string nodes = """[{"id":1,"x":0,"y":0,"lat":1.5,"lon":2.5,"type":"hospital","name":"H"},{"id":2,"x":10,"y":0,"lat":1.5,"lon":2.6,"type":"junction","name":null}]""";
        const string edges = """[{"id":1,"from":1,"to":2,"distance":10,"name":"Main St","points":[[2.55,1.51]]}]""";

        var g = GraphLoader.LoadFromJson(nodes, edges);

        Assert.Equal(2, g.NodeCount);
        Assert.Equal(1, g.EdgeCount);
        Assert.Equal(NodeType.Hospital, g.GetNode(1).Type);
        Assert.Equal(1.5, g.GetNode(1).Lat);
        Assert.Equal("Main St", g.FindEdge(1, 2)!.Name);
        Assert.Single(g.FindEdge(1, 2)!.Points!);
    }

    [Fact]
    public void Loader_RepairsShortEdges_SkipsBadRows_AndReportsThem()
    {
        const string nodes = """[{"id":1,"x":0,"y":0,"lat":0,"lon":0,"type":"junction"},{"id":2,"x":100,"y":0,"lat":0,"lon":0.001,"type":"junction"},{"id":2,"x":5,"y":5,"lat":0,"lon":0,"type":"junction"}]""";
        const string edges = """[{"id":1,"from":1,"to":2,"distance":40},{"id":2,"from":1,"to":77,"distance":10},{"id":1,"from":1,"to":2,"distance":300}]""";

        var (g, report) = GraphLoader.LoadWithReport(nodes, edges);

        Assert.Equal(2, g.NodeCount);
        Assert.Equal(1, g.EdgeCount);
        Assert.Equal(100, g.FindEdge(1, 2)!.Distance, 6);   // lengthened to the straight line (A-3)
        Assert.Equal(1, report.SkippedNodes);
        Assert.Equal(2, report.SkippedEdges);
        Assert.Equal(1, report.RepairedEdgeLengths);
        Assert.NotEmpty(report.Warnings);
    }

    [Fact]
    public void Loader_BrokenJson_GivesAClearError()
    {
        Assert.Throws<InvalidDataException>(() => GraphLoader.LoadFromJson("{not json", "[]"));
    }

    [Fact]
    public void Validator_ReportsShortEdgesAndIsolatedNodes_AndAcceptsAHealthyMap()
    {
        var healthy = TestSupport.Line(10, 10);
        Assert.True(GraphValidator.Validate(healthy).IsHealthy);

        var g = new Graph();
        g.AddNode(new Node(1, 0, 0, NodeType.Junction, null));
        g.AddNode(new Node(2, 100, 0, NodeType.Junction, null));
        g.AddNode(new Node(3, 500, 500, NodeType.Junction, null));
        g.AddEdge(new Edge(7, 1, 2, 50));   // shorter than the 100 m straight line

        var report = GraphValidator.Validate(g);
        Assert.False(report.IsHealthy);
        Assert.Equal(new[] { 7 }, report.ShortEdgeIds);
        Assert.Equal(new[] { 3 }, report.IsolatedNodeIds);
        Assert.Equal(2, report.ComponentCount);
    }

    [Fact]
    public void Connectivity_BfsFindsComponents_LargestFirst()
    {
        var g = TestSupport.Line(10, 10, 10);
        g.AddNode(new Node(50, 900, 900, NodeType.Junction, null));
        g.AddNode(new Node(51, 910, 900, NodeType.Junction, null));
        g.AddEdge(new Edge(50, 50, 51, 10));
        g.AddNode(new Node(60, 0, 900, NodeType.Junction, null));

        var components = g.ConnectedComponents();
        Assert.Equal(3, components.Count);
        Assert.Equal(4, components[0].Count);
        Assert.Equal(new[] { 50, 51, 60 }, g.FindIsolatedNodes());
    }

    [Fact]
    public void EdgeState_UnknownEdgeIsRejected_AndVersionAndEventTrackChanges()
    {
        var g = TestSupport.Line(10, 10);
        var events = 0;
        g.EdgeStateChanged += () => events++;
        var v0 = g.Version;

        Assert.Throws<ArgumentException>(() => g.SetEdgeStatus(999, EdgeStatus.Blocked));
        g.SetEdgeStatus(0, EdgeStatus.Congested);
        g.SetEdgeStatus(1, EdgeStatus.Blocked);

        Assert.Equal(EdgeStatus.Congested, g.GetEdgeStatus(0));
        Assert.Equal(2, events);
        Assert.True(g.Version > v0);

        g.ReplaceEdgeStates(new Dictionary<int, EdgeStatus> { [1] = EdgeStatus.Blocked, [404] = EdgeStatus.Blocked });
        Assert.Equal(EdgeStatus.Open, g.GetEdgeStatus(0));
        Assert.Equal(EdgeStatus.Blocked, g.GetEdgeStatus(1));
        Assert.Single(g.EdgeStates);
    }

    [Fact]
    public void RouteGeometry_FollowsCurvePointsInTravelDirection()
    {
        var g = new Graph();
        g.AddNode(new Node(1, 0, 0, NodeType.Junction, null, Lat: 0, Lon: 0));
        g.AddNode(new Node(2, 10, 0, NodeType.Junction, null, Lat: 0, Lon: 3));
        g.AddEdge(new Edge(1, 1, 2, 10, null, new List<double[]> { new[] { 1.0, 0.5 }, new[] { 2.0, 0.5 } }));

        var forward = RouteGeometry.ToLonLat(g, new[] { 1, 2 });
        var backward = RouteGeometry.ToLonLat(g, new[] { 2, 1 });

        Assert.Equal(4, forward.Count);
        Assert.Equal(1.0, forward[1][0]);
        Assert.Equal(2.0, backward[1][0]);
        Assert.Equal(2, RouteGeometry.ToLonLat(g, new[] { 1, 2, 777 }).Count - 2);   // unknown node skipped, no crash
    }
}
