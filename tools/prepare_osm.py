#!/usr/bin/env python3
"""
One-time map preprocessing. Not part of the graded app.

Downloads the real road network, hospitals and pharmacies for a square area around a point from OpenStreetMap
and writes nodes.json / edges.json for MediRoute.Web/Data. Then prints the command that extracts the matching
offline map tiles (PMTiles) for the same area.

Setup:   pip install osmnx          (Python 3.10+)
Run:     python tools/prepare_osm.py --lat <LAT> --lon <LON> --dist 2500
         --dist is half the side of the square in metres: 2500 = a 5 km x 5 km area.
Tip:     right-click the centre of your area in any map app to copy its latitude and longitude.
         Pick an area with at least 3 hospitals. Re-run with another centre if the summary shows fewer.
"""
import argparse
import json
import math
import os

import networkx as nx
import osmnx as ox

R = 6371000.0  # earth radius in metres


def project(lat, lon, lat0, lon0):
    """x = R * dLon * cos(lat0), y = R * dLat (metres, origin at the centre)."""
    return (R * math.radians(lon - lon0) * math.cos(math.radians(lat0)),
            R * math.radians(lat - lat0))


def largest_component(g):
    comp = max(nx.connected_components(g), key=len)
    return g.subgraph(comp).copy()


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--lat", type=float, required=True)
    ap.add_argument("--lon", type=float, required=True)
    ap.add_argument("--dist", type=int, default=2500, help="half side of the square area in metres")
    ap.add_argument("--max-pharmacies", type=int, default=40)
    ap.add_argument("--out", default=os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "MediRoute.Web", "Data"))
    a = ap.parse_args()

    print("Downloading roads (this can take a minute)...")
    g = ox.graph_from_point((a.lat, a.lon), dist=a.dist, dist_type="bbox", network_type="drive", simplify=True)
    try:
        u = ox.convert.to_undirected(g)      # osmnx 2.x
    except AttributeError:
        u = ox.get_undirected(g)             # osmnx 1.x

    # Plain undirected graph. One edge per node pair (keep the shortest), roads are two-way (A-2).
    s = nx.Graph()
    for n, d in u.nodes(data=True):
        x, y = project(d["y"], d["x"], a.lat, a.lon)
        s.add_node(n, mx=x, my=y, lat=d["y"], lon=d["x"])
    for n1, n2, d in u.edges(data=True):
        if n1 == n2:
            continue
        length = float(d.get("length", 0.0))
        if s.has_edge(n1, n2) and s[n1][n2]["length"] <= length:
            continue
        geom = d.get("geometry")
        pts = [[lon, lat] for lon, lat in geom.coords] if geom is not None else None
        name = d.get("name")
        if isinstance(name, list):
            name = name[0] if name else None
        s.add_edge(n1, n2, length=length, pts=pts, name=name if isinstance(name, str) else None)

    s = largest_component(s)

    node_type, node_name = {}, {}

    def nearest_free(x, y, max_d=250.0):
        best, best_d = None, max_d
        for n, d in s.nodes(data=True):
            if n in node_type:
                continue
            dd = math.hypot(d["mx"] - x, d["my"] - y)
            if dd < best_d:
                best, best_d = n, dd
        return best

    print("Downloading hospitals and pharmacies...")
    feats = None
    try:
        tags = {"amenity": ["hospital", "pharmacy"]}
        try:
            feats = ox.features.features_from_point((a.lat, a.lon), tags=tags, dist=a.dist)   # osmnx 2.x
        except AttributeError:
            feats = ox.geometries_from_point((a.lat, a.lon), tags=tags, dist=a.dist)          # osmnx 1.x
    except Exception as ex:
        print("No POIs found:", ex)

    pharmacies = 0
    if feats is not None:
        for want in ("hospital", "pharmacy"):         # hospitals first so they get the closest nodes
            for _, row in feats.iterrows():
                if row.get("amenity") != want:
                    continue
                if want == "pharmacy" and pharmacies >= a.max_pharmacies:
                    break
                p = row.geometry.representative_point()
                x, y = project(p.y, p.x, a.lat, a.lon)
                n = nearest_free(x, y)
                if n is None:
                    continue
                node_type[n] = want
                nm = row.get("name")
                node_name[n] = nm if isinstance(nm, str) else want.capitalize()
                pharmacies += want == "pharmacy"

    # Simulated POIs on nodes (A4): a warehouse near the centre, ambulance stations next to hospitals.
    wh = nearest_free(0.0, 0.0, 1e9)
    node_type[wh], node_name[wh] = "warehouse", "Central Warehouse"
    hospitals = [n for n, t in node_type.items() if t == "hospital"]
    anchors = [(s.nodes[h]["mx"], s.nodes[h]["my"]) for h in hospitals[:3]]
    while len(anchors) < 2:
        anchors.append((0.0, 0.0))
    for i, (ax, ay) in enumerate(anchors):
        st = nearest_free(ax, ay, 1e9)
        node_type[st], node_name[st] = "ambulanceStation", "Station " + chr(65 + i)

    ids = {osm: i for i, osm in enumerate(sorted(s.nodes))}
    nodes = [{"id": ids[n], "x": round(s.nodes[n]["mx"], 1), "y": round(s.nodes[n]["my"], 1),
              "lat": round(s.nodes[n]["lat"], 6), "lon": round(s.nodes[n]["lon"], 6),
              "type": node_type.get(n, "junction"), "name": node_name.get(n)} for n in sorted(s.nodes)]

    edges = []
    for n1, n2, d in sorted(s.edges(data=True), key=lambda e: (ids[e[0]], ids[e[1]])):
        x1, y1, x2, y2 = s.nodes[n1]["mx"], s.nodes[n1]["my"], s.nodes[n2]["mx"], s.nodes[n2]["my"]
        straight = math.hypot(x1 - x2, y1 - y2)
        dist = math.ceil(max(d["length"], straight) * 10) / 10      # A-3: never shorter than straight-line
        edge = {"id": len(edges), "from": ids[n1], "to": ids[n2], "distance": dist}
        if d.get("name"):
            edge["name"] = d["name"]
        pts = d.get("pts")
        if pts and len(pts) > 2:                                      # curve shape for drawing: [lon, lat]
            lat1, lon1 = s.nodes[n1]["lat"], s.nodes[n1]["lon"]
            if math.hypot(pts[0][0] - lon1, pts[0][1] - lat1) > math.hypot(pts[-1][0] - lon1, pts[-1][1] - lat1):
                pts = pts[::-1]
            edge["points"] = [[round(px, 6), round(py, 6)] for px, py in pts[1:-1]]
        edges.append(edge)

    os.makedirs(a.out, exist_ok=True)
    with open(os.path.join(a.out, "nodes.json"), "w", encoding="utf-8") as f:
        json.dump(nodes, f, ensure_ascii=False)
    with open(os.path.join(a.out, "edges.json"), "w", encoding="utf-8") as f:
        json.dump(edges, f, ensure_ascii=False)

    lats = [n["lat"] for n in nodes]
    lons = [n["lon"] for n in nodes]
    m = 0.003  # about 300 m of margin so tiles cover the edges of the graph
    bbox = f"{min(lons) - m:.5f},{min(lats) - m:.5f},{max(lons) + m:.5f},{max(lats) + m:.5f}"

    n_h = sum(1 for t in node_type.values() if t == "hospital")
    n_p = sum(1 for t in node_type.values() if t == "pharmacy")
    print(f"\nWrote {len(nodes)} nodes and {len(edges)} edges to {os.path.abspath(a.out)}")
    print(f"Hospitals: {n_h}   Pharmacies: {n_p}   (one warehouse and ambulance stations added)")
    if n_h < 3:
        print("WARNING: fewer than 3 hospitals. Move the centre or raise --dist.")
    print("\nNext: download the offline map tiles for the same area (see README, 'Offline map tiles'):")
    print("  pmtiles extract https://build.protomaps.com/<YYYYMMDD>.pmtiles "
          f"MediRoute.Web/wwwroot/map/area.pmtiles --bbox={bbox}")
    print("  (use a build date from the last few days: https://maps.protomaps.com/builds/)")
    print("Then delete mediroute.db (or drop the SQL Server database) so the seed loader uses the new map.")


if __name__ == "__main__":
    main()
