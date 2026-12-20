"""Cut a small OSM test fixture out of an OpenStreetMap PBF extract (#1257).

Keeps the streets (any ``highway``) and working tram track (``railway=tram``)
that have a node within ``--half`` metres of a point, with every node of those
ways, and writes them as plain OSM XML that ``OsmStreetNetwork.Load`` reads.

The Lisbon tram corner fixture was made with:

    uv run --no-project --with osmium python Tools/fixtures/osm_corner.py \
        <portugal-2026-12-13.osm.pbf> \
        Assets/OpenSquare/Tests/EditMode/Fixtures/lisbon-vitor-cordon.osm \
        --lat 38.70796 --lon -9.14205 --half 150 \
        --source "the Geofabrik Portugal extract of 13 Dec 2026"

The data is (c) OpenStreetMap contributors, ODbL 1.0; the file says so.
"""

import argparse
import math
from xml.sax.saxutils import quoteattr

METRES_PER_DEGREE = 111320.0


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("pbf")
    parser.add_argument("out")
    parser.add_argument("--lat", type=float, required=True)
    parser.add_argument("--lon", type=float, required=True)
    parser.add_argument("--half", type=float, default=150.0, help="metres from the point a kept way must reach")
    parser.add_argument("--source", default="an OpenStreetMap extract")
    args = parser.parse_args()

    import osmium  # only needed to make a fixture, not to run the tests

    cos = math.cos(math.radians(args.lat))

    def distance(lat, lon):
        return math.hypot((lon - args.lon) * METRES_PER_DEGREE * cos, (lat - args.lat) * METRES_PER_DEGREE)

    class Ways(osmium.SimpleHandler):
        def __init__(self):
            super().__init__()
            self.ways = []
            self.need = set()

        def way(self, w):
            tags = {k: v for k, v in w.tags}
            if "highway" not in tags and tags.get("railway") != "tram":
                return
            try:
                near = any(distance(n.lat, n.lon) <= args.half for n in w.nodes)
            except osmium.InvalidLocationError:
                return
            if not near:
                return
            refs = [n.ref for n in w.nodes]
            self.ways.append((w.id, refs, tags))
            self.need.update(refs)

    class Nodes(osmium.SimpleHandler):
        def __init__(self, need):
            super().__init__()
            self.need = need
            self.nodes = {}

        def node(self, n):
            if n.id in self.need:
                self.nodes[n.id] = (n.location.lat, n.location.lon, {k: v for k, v in n.tags})

    ways = Ways()
    ways.apply_file(args.pbf, locations=True, idx="flex_mem")
    nodes = Nodes(ways.need)
    nodes.apply_file(args.pbf)

    dlat = args.half / METRES_PER_DEGREE
    dlon = args.half / (METRES_PER_DEGREE * cos)
    lines = [
        '<?xml version="1.0" encoding="UTF-8"?>',
        '<osm version="0.6" generator="OpenSquare test fixture">',
        f" <note>Data (c) OpenStreetMap contributors, ODbL 1.0. https://www.openstreetmap.org/copyright. Cut from {args.source} (#1257).</note>",
        f' <bounds minlat="{args.lat - dlat:.7f}" minlon="{args.lon - dlon:.7f}" maxlat="{args.lat + dlat:.7f}" maxlon="{args.lon + dlon:.7f}"/>',
    ]
    for nid in sorted(nodes.nodes):
        lat, lon, tags = nodes.nodes[nid]
        head = f' <node id="{nid}" lat="{lat:.7f}" lon="{lon:.7f}"'
        if not tags:
            lines.append(head + "/>")
            continue
        lines.append(head + ">")
        lines += [f"  <tag k={quoteattr(k)} v={quoteattr(tags[k])}/>" for k in sorted(tags)]
        lines.append(" </node>")
    for wid, refs, tags in sorted(ways.ways):
        lines.append(f' <way id="{wid}">')
        lines += [f'  <nd ref="{r}"/>' for r in refs]
        lines += [f"  <tag k={quoteattr(k)} v={quoteattr(tags[k])}/>" for k in sorted(tags)]
        lines.append(" </way>")
    lines.append("</osm>")
    with open(args.out, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")
    print(f"{len(ways.ways)} ways, {len(nodes.nodes)} nodes -> {args.out}")


if __name__ == "__main__":
    main()
