using MediRoute.Engine.Graphs;
using MediRoute.Engine.Routing;
using MediRoute.Engine.Spatial;
using MediRoute.Services;
using MediRoute.Services.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using IRouter = MediRoute.Engine.Routing.IRouter;   // the web framework also has an IRouter

namespace MediRoute.Web.Controllers;

public sealed record EdgeStateRequest(string? Status);

[ApiController]
[Route("api/map")]
public class MapApiController(EngineState engine, SpatialContext spatial, IRouter router, IRoadService roads) : ControllerBase
{
    /// <summary>Area bounds and points of interest, loaded once by map.js.</summary>
    [HttpGet("info")]
    public IActionResult Info()
    {
        var nodes = engine.Graph.Nodes.ToList();
        if (nodes.Count == 0)
            return Ok(new { minLat = -0.01, maxLat = 0.01, minLon = -0.01, maxLon = 0.01, pois = Array.Empty<object>(), snapMaxMeters = RoadSnapper.DefaultMaxDistanceMeters });
        var pois = nodes
            .Where(n => n.Type != NodeType.Junction)
            .Select(n => new { n.Id, n.Lat, n.Lon, type = n.Type.ToString(), n.Name })
            .ToList();
        return Ok(new
        {
            minLat = nodes.Min(n => n.Lat),
            maxLat = nodes.Max(n => n.Lat),
            minLon = nodes.Min(n => n.Lon),
            maxLon = nodes.Max(n => n.Lon),
            pois,
            snapMaxMeters = spatial.Snapper.MaxDistanceMeters
        });
    }

    private object Feature(Edge e, bool withStatus)
    {
        var g = engine.Graph;
        var a = g.GetNode(e.From);
        var b = g.GetNode(e.To);
        var coords = new List<double[]> { new[] { a.Lon, a.Lat } };
        if (e.Points is not null) coords.AddRange(e.Points.Where(p => p.Length >= 2));
        coords.Add(new[] { b.Lon, b.Lat });
        return new
        {
            type = "Feature",
            properties = new { id = e.Id, name = e.Name, status = g.GetEdgeStatus(e.Id).ToString() },
            geometry = new { type = "LineString", coordinates = coords }
        };
    }

    /// <summary>The road graph as GeoJSON (debug overlay and the road-blocking page). Each feature carries its id and status.</summary>
    [HttpGet("roads")]
    public IActionResult Roads()
        => Ok(new { type = "FeatureCollection", features = engine.Graph.Edges.Select(e => Feature(e, true)).ToList() });

    /// <summary>Only the roads that are blocked or congested, drawn on every map.</summary>
    [HttpGet("blocked")]
    public IActionResult Blocked()
    {
        var g = engine.Graph;
        var features = g.EdgeStates.Keys.Where(g.ContainsEdge)
            .Select(id => { g.TryGetEdge(id, out var e); return Feature(e, true); }).ToList();
        return Ok(new { type = "FeatureCollection", features });
    }

    /// <summary>MAP-04: snap a tapped map point to the nearest node. A tap further than 600 m from any mapped road is rejected.</summary>
    [HttpGet("snap")]
    public IActionResult Snap(double lat, double lon)
    {
        var snap = spatial.Snapper.Snap(lat, lon);
        if (snap is null) return NotFound(new { error = "The map has no roads to snap to." });
        if (!snap.WithinRange)
            return UnprocessableEntity(new { error = $"That point is more than {spatial.Snapper.MaxDistanceMeters:0} m from any mapped road. Tap closer to a road." });
        var n = snap.Node;
        return Ok(new { n.Id, n.Lat, n.Lon, type = n.Type.ToString(), n.Name, distanceMeters = Math.Round(snap.DistanceToRoadMeters) });
    }

    /// <summary>Shortest route between two nodes as map points.</summary>
    [HttpGet("route")]
    public IActionResult Route(int from, int to)
    {
        if (!engine.Graph.ContainsNode(from) || !engine.Graph.ContainsNode(to))
            return BadRequest(new { error = "Unknown node." });
        var r = router.FindPath(engine.Graph, from, to);
        return r.Found
            ? Ok(new { r.Distance, r.EtaSeconds, r.NodesExplored, route = RouteGeometry.ToLonLat(engine.Graph, r.Path) })
            : NotFound(new { error = "No route." });
    }

    /// <summary>MAP-05: Open, Blocked or Congested for one road, both directions at once (A-10). Admin only. Re-routes affected vehicles (ROUTE-04).</summary>
    [HttpPost("edges/{id:int}/state")]
    [Authorize(Roles = Roles.Admin)]
    [Consumes("application/json")]
    public async Task<IActionResult> SetEdgeState(int id, [FromBody] EdgeStateRequest request)
    {
        if (!Enum.TryParse<EdgeStatus>(request?.Status, true, out var status) || !Enum.IsDefined(status))
            return BadRequest(new { error = "Status must be Open, Blocked or Congested." });
        try
        {
            return Ok(await roads.SetStatusAsync(User.Identity?.Name, id, status));
        }
        catch (ArgumentException ex) { return NotFound(new { error = ex.Message }); }
    }

    [HttpGet("edges/non-open")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> NonOpen() => Ok(await roads.GetNonOpenAsync());
}
