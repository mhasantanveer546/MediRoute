using MediRoute.Engine.Graphs;

namespace MediRoute.Engine.Spatial;

/// <summary>Snaps a map point (latitude, longitude) to the nearest graph node (MAP-04, EMG-02).</summary>
public interface ISpatialIndex
{
    /// <summary>Throws InvalidOperationException when the map has no nodes.</summary>
    Node Nearest(double lat, double lon);
}
