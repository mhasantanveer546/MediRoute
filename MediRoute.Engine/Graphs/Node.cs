namespace MediRoute.Engine.Graphs;

public enum NodeType { Junction, Hospital, Pharmacy, Warehouse, AmbulanceStation }

/// <summary>
/// A point on the road network. X/Y are projected metres (for algorithms, A* heuristic, KD-tree).
/// Lat/Lon are WGS84 degrees (for the map).
/// </summary>
public sealed record Node(int Id, double X, double Y, NodeType Type, string? Name, double Lat = 0, double Lon = 0);
