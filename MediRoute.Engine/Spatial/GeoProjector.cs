using MediRoute.Engine.Graphs;

namespace MediRoute.Engine.Spatial;

/// <summary>
/// Converts a map point (latitude, longitude) to the projected metres used by the graph (X, Y).
/// The map files use a simple local projection, so the conversion is an affine map; it is fitted once by least squares from the
/// nodes themselves. When the nodes cannot define a map (fewer than three points in general position) a local equirectangular
/// conversion around their centre is used instead.
/// </summary>
public sealed class GeoProjector
{
    private readonly double _ax, _bx, _cx;   // x = ax + bx * lon + cx * lat
    private readonly double _ay, _by, _cy;   // y = ay + by * lon + cy * lat

    private GeoProjector(double ax, double bx, double cx, double ay, double by, double cy)
        => (_ax, _bx, _cx, _ay, _by, _cy) = (ax, bx, cx, ay, by, cy);

    public (double X, double Y) ToXY(double lat, double lon)
        => (_ax + _bx * lon + _cx * lat, _ay + _by * lon + _cy * lat);

    public static GeoProjector Fit(IReadOnlyList<Node> nodes)
    {
        if (nodes.Count == 0) return Fallback(0, 0, 0, 0);

        double mLat = 0, mLon = 0, mX = 0, mY = 0;
        foreach (var n in nodes) { mLat += n.Lat; mLon += n.Lon; mX += n.X; mY += n.Y; }
        var count = (double)nodes.Count;
        mLat /= count; mLon /= count; mX /= count; mY /= count;

        double sLonLon = 0, sLatLat = 0, sLonLat = 0, sLonX = 0, sLatX = 0, sLonY = 0, sLatY = 0;
        foreach (var n in nodes)
        {
            var dLon = n.Lon - mLon; var dLat = n.Lat - mLat;
            var dX = n.X - mX; var dY = n.Y - mY;
            sLonLon += dLon * dLon; sLatLat += dLat * dLat; sLonLat += dLon * dLat;
            sLonX += dLon * dX; sLatX += dLat * dX;
            sLonY += dLon * dY; sLatY += dLat * dY;
        }

        var det = sLonLon * sLatLat - sLonLat * sLonLat;
        if (nodes.Count < 3 || Math.Abs(det) < 1e-18 * Math.Max(1, sLonLon * sLatLat))
            return Fallback(mLat, mLon, mX, mY);

        var bx = (sLonX * sLatLat - sLatX * sLonLat) / det;
        var cx = (sLatX * sLonLon - sLonX * sLonLat) / det;
        var by = (sLonY * sLatLat - sLatY * sLonLat) / det;
        var cy = (sLatY * sLonLon - sLonY * sLonLat) / det;
        if (!double.IsFinite(bx + cx + by + cy)) return Fallback(mLat, mLon, mX, mY);
        return new GeoProjector(mX - bx * mLon - cx * mLat, bx, cx, mY - by * mLon - cy * mLat, by, cy);
    }

    private static GeoProjector Fallback(double lat0, double lon0, double x0, double y0)
    {
        const double metersPerDegreeLat = 110_540.0;
        var metersPerDegreeLon = 111_320.0 * Math.Cos(lat0 * Math.PI / 180.0);
        return new GeoProjector(x0 - metersPerDegreeLon * lon0, metersPerDegreeLon, 0,
                                y0 - metersPerDegreeLat * lat0, 0, metersPerDegreeLat);
    }
}
