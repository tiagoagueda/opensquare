using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// Where a piece of an imported street passes over or under another street that OSM draws on another level and does
    /// not join to it (issues #1205, #1206): the road editor never joins the two there.
    /// </summary>
    public struct OsmStreetPass
    {
        /// <summary>Where the two lines cross, map metres (X east, Z north as Y).</summary>
        public Vector2 At;

        /// <summary>The directions of this piece and of the other street there (unit vectors, either way along).</summary>
        public Vector2 Along, Other;

        /// <summary>This piece passes over the other street; else under it.</summary>
        public bool Over;

        /// <summary>The level the other street stands at there when it is sunk (a tunnel or a street sunk under others): 0 on the ground, -1 a whole level down; 0 for any other.</summary>
        public float OtherSunk;

        /// <summary>Half the other street's width, metres.</summary>
        public float OtherHalfWidth;
    }

    /// <summary>
    /// A road OSM joins a piece of an imported street to at one of its ends (issue #1238): the next piece of its own
    /// street, or another street that ends on the same node. The road editor tells the street a piece passes over or
    /// under by where it runs and which way (<see cref="OsmStreetPass"/>); a road joined to the piece that runs the
    /// same way by the crossing was taken for it, and the join was lost.
    /// </summary>
    public struct OsmStreetJoin
    {
        /// <summary>The end of the piece the road is joined at, map metres (X east, Z north as Y).</summary>
        public Vector2 At;

        /// <summary>The way the joined road leaves that end (a unit vector).</summary>
        public Vector2 Direction;
    }

    /// <summary>
    /// Streets that cross on two levels (issues #1205, #1206). The road editor told a crossing on two levels from a junction
    /// by the heights alone. The ground beside a bridge is raised for its approaches, so a road under it could find the
    /// ground a few metres under the deck: that was taken for a junction, and the road climbed to the deck and was joined
    /// to the bridge. A piece that ended right under a deck (where its line has a point) was joined to it too, as the snap of
    /// its ends is flat. So each piece now carries the streets of another OSM level (<c>bridge</c>, <c>tunnel</c>,
    /// <c>layer</c>) that its line crosses with no node in common, whichever of the two is built first.
    /// </summary>
    public sealed partial class OsmStreetNetwork
    {
        /// <summary>How far past a piece's end a street it crosses is still kept on it, metres: the crossing lies on the next piece, and this one ends by it.</summary>
        public const float PassReach = 2f;

        /// <summary>How near a crossing a node that joins the two streets must be for it to be that junction, metres (the road editor's own snap).</summary>
        public const float PassJoinReach = 8f;

        /// <summary>Crossings of two streets of different OSM levels that OSM does not join, each counted once for each two pieces.</summary>
        public int PassesMarked;

        /// <summary>
        /// Keeps on every piece the streets of another level its line crosses and is not joined to (<see cref="OsmStreetPiece.Passes"/>).
        /// Pieces in order, so the same on every machine.
        /// </summary>
        void MarkPasses(List<Edge> edges)
        {
            PassesMarked = 0;
            const float cell = 64f;
            var grid = new Dictionary<(int, int), List<(int piece, int segment)>>();
            bool levels = false;
            foreach (OsmStreetPiece p in Pieces)
            {
                p.Passes = null;
                levels |= OsmLevel(p) != 0;
            }

            if (!levels) return;
            var lines = new Vector2[Pieces.Count][];
            for (int q = 0; q < Pieces.Count; q++)
            {
                lines[q] = Stretched(BuiltLine(Pieces[q]), PassReach);
                for (int s = 1; s < lines[q].Length; s++)
                {
                    Cells(lines[q][s - 1], lines[q][s], cell, out int x0, out int z0, out int x1, out int z1);
                    for (int x = x0; x <= x1; x++)
                    for (int z = z0; z <= z1; z++)
                    {
                        if (!grid.TryGetValue((x, z), out List<(int, int)> list)) grid[(x, z)] = list = new List<(int, int)>();
                        list.Add((q, s));
                    }
                }
            }

            Dictionary<long, List<int>> at = null;   // the edges at each node, made when first asked for
            var passes = new Dictionary<int, List<OsmStreetPass>>();
            var seen = new HashSet<(int, int, int)>();
            for (int p = 0; p < Pieces.Count; p++)
            {
                OsmStreetPiece piece = Pieces[p];
                if (piece.Profile == null) continue;
                seen.Clear();
                for (int s = 1; s < lines[p].Length; s++)
                {
                    Vector2 a = lines[p][s - 1], b = lines[p][s];
                    Cells(a, b, cell, out int x0, out int z0, out int x1, out int z1);
                    for (int x = x0; x <= x1; x++)
                    for (int z = z0; z <= z1; z++)
                    {
                        if (!grid.TryGetValue((x, z), out List<(int piece, int segment)> list)) continue;
                        foreach ((int q, int segment) in list)
                        {
                            if (q <= p) continue;
                            OsmStreetPiece other = Pieces[q];
                            if (other.Edge == piece.Edge || other.Profile == null || OsmLevel(other) == OsmLevel(piece)) continue;
                            if (!seen.Add((s, q, segment))) continue;
                            Vector2 c = lines[q][segment - 1], d = lines[q][segment];
                            if (!Meets(a, b, c, d, out Vector2 where)) continue;
                            if (JoinedNear(edges, piece.Edge, other.Edge, where, ref at)) continue;
                            Vector2 along = Vector2.Normalize(b - a), across = Vector2.Normalize(d - c);
                            bool over = OsmLevel(piece) > OsmLevel(other);
                            bool kept = Keep(p, PassOf(where, along, across, over, other));
                            kept &= Keep(q, PassOf(where, across, along, !over, piece));
                            if (kept) PassesMarked++;
                        }
                    }
                }
            }

            for (int p = 0; p < Pieces.Count; p++)
            {
                if (passes.TryGetValue(p, out List<OsmStreetPass> list)) Pieces[p].Passes = list.ToArray();
            }

            // Two segments of one line that both reach the crossing (it lies on their common point) are one crossing.
            bool Keep(int p, OsmStreetPass pass)
            {
                if (!passes.TryGetValue(p, out List<OsmStreetPass> list)) passes[p] = list = new List<OsmStreetPass>();
                foreach (OsmStreetPass had in list)
                {
                    if (had.Over == pass.Over && Vector2.Distance(had.At, pass.At) < 0.5f && Math.Abs(Vector2.Dot(had.Other, pass.Other)) > 0.94f) return false;
                }

                list.Add(pass);
                return true;
            }
        }

        /// <summary>How near each other two piece ends lie where OSM joins them, metres (the import's snap of ends, <c>ImportStreetsCommand.JoinRadius</c>).</summary>
        public const float JoinSnap = 0.5f;

        /// <summary>Roads OSM joins to the ends of pieces that pass over or under a street, each counted once for each line it leaves on.</summary>
        public int JoinsMarked;

        /// <summary>
        /// Keeps on every piece that passes over or under a street the roads OSM joins it to at its ends
        /// (<see cref="OsmStreetPiece.Joins"/>, issue #1238): the pieces that end where it ends, by the way they leave.
        /// A tunnel link cut in two at a bend under a street it crosses at a glancing angle, and a square of short links
        /// over a tunnel, lost their joins: the piece on, running as the street passed does, was taken for it (Lisbon).
        /// Pieces in order, so the same on every machine.
        /// </summary>
        void MarkJoins()
        {
            JoinsMarked = 0;
            const float cell = 4f;
            Dictionary<(int, int), List<(int piece, bool start)>> grid = null;
            foreach (OsmStreetPiece p in Pieces) p.Joins = null;
            var found = new List<OsmStreetJoin>();
            for (int p = 0; p < Pieces.Count; p++)
            {
                OsmStreetPiece piece = Pieces[p];
                if (piece.Profile == null || piece.Passes == null) continue;
                if (grid == null)
                {
                    // Every piece's two ends, made when the first piece with a crossing asks for them.
                    grid = new Dictionary<(int, int), List<(int, bool)>>();
                    for (int q = 0; q < Pieces.Count; q++)
                    {
                        if (Pieces[q].Profile == null) continue;
                        for (int end = 0; end < 2; end++)
                        {
                            Vector2 e = end == 0 ? Pieces[q].A : Pieces[q].D;
                            (int, int) key = ((int)Math.Floor(e.X / cell), (int)Math.Floor(e.Y / cell));
                            if (!grid.TryGetValue(key, out List<(int, bool)> list)) grid[key] = list = new List<(int, bool)>();
                            list.Add((q, end == 0));
                        }
                    }
                }

                found.Clear();
                for (int end = 0; end < 2; end++)
                {
                    Vector2 at = end == 0 ? piece.A : piece.D;
                    int cx = (int)Math.Floor(at.X / cell), cz = (int)Math.Floor(at.Y / cell);
                    for (int x = cx - 1; x <= cx + 1; x++)
                    for (int z = cz - 1; z <= cz + 1; z++)
                    {
                        if (!grid.TryGetValue((x, z), out List<(int piece, bool start)> list)) continue;
                        foreach ((int q, bool start) in list)
                        {
                            if (q == p) continue;
                            OsmStreetPiece other = Pieces[q];
                            if (Vector2.Distance(start ? other.A : other.D, at) > JoinSnap) continue;
                            // As its curve leaves the end, and as its straight pieces do (what is built when the curve is refused).
                            Vector2[] line = LineOf(other);
                            Vector2 chord = start ? other.D - other.A : other.A - other.D;
                            KeepJoin(found, at, start ? other.B - other.A : other.C - other.D, chord);
                            KeepJoin(found, at, start ? line[1] - line[0] : line[line.Length - 2] - line[line.Length - 1], chord);
                        }
                    }
                }

                if (found.Count == 0) continue;
                piece.Joins = found.ToArray();
                JoinsMarked += found.Count;
            }
        }

        /// <summary>Adds a road joined at <paramref name="at"/> leaving along <paramref name="way"/> (<paramref name="chord"/> where that has no length), unless one as it is kept.</summary>
        static void KeepJoin(List<OsmStreetJoin> joins, Vector2 at, Vector2 way, Vector2 chord)
        {
            if (way.LengthSquared() < 1e-6f) way = chord;
            if (way.LengthSquared() < 1e-6f) return;
            way = Vector2.Normalize(way);
            foreach (OsmStreetJoin had in joins)
            {
                if (Vector2.Distance(had.At, at) < 0.01f && Vector2.Dot(had.Direction, way) > 0.999f) return;
            }

            joins.Add(new OsmStreetJoin { At = at, Direction = way });
        }

        /// <summary>How far apart the points of a built curve are taken for its crossings, metres.</summary>
        const float PassStep = 2f;

        /// <summary>
        /// A piece's line as the road editor builds it: its curve, not OSM's line. The two lie metres apart on a long curving piece, and
        /// a crossing found on OSM's line lay too far off the built road for the editor to know it there (#1238, Ashford with traffic on the
        /// left, where the carriageways are set on the other side of OSM's line).
        /// </summary>
        static Vector2[] BuiltLine(OsmStreetPiece p)
        {
            Vector2[] line = LineOf(p);
            float length = 0f;
            for (int i = 1; i < line.Length; i++) length += Vector2.Distance(line[i - 1], line[i]);
            int count = Math.Max(2, (int)Math.Ceiling(length / PassStep) + 1);
            var built = new Vector2[count];
            for (int k = 0; k < count; k++) built[k] = Bezier(p.A, p.B, p.C, p.D, k / (float)(count - 1));
            return built;
        }

        static OsmStreetPass PassOf(Vector2 at, Vector2 along, Vector2 across, bool over, OsmStreetPiece other) =>
            new OsmStreetPass { At = at, Along = along, Other = across, Over = over, OtherSunk = SunkAt(other, at), OtherHalfWidth = HalfWidthOf(other) };

        /// <summary>The level a sunk street stands at by a point of it, on the even grade between its street's ends; 0 for a street that is not sunk.</summary>
        static float SunkAt(OsmStreetPiece p, Vector2 at)
        {
            if (!p.Tunnel && !(p.Lifted && OsmLevel(p) < 0)) return 0f;
            Vector2[] line = LineOf(p);
            float along = p.StartAlong, best = float.MaxValue, found = along;
            for (int i = 1; i < line.Length; i++)
            {
                Vector2 d = line[i] - line[i - 1];
                float length = d.Length();
                float t = length < 1e-3f ? 0f : Math.Min(1f, Math.Max(0f, Vector2.Dot(at - line[i - 1], d) / (length * length)));
                float off = Vector2.Distance(at, line[i - 1] + d * t);
                if (off < best)
                {
                    best = off;
                    found = along + t * length;
                }

                along += length;
            }

            float share = p.EdgeLength > 0f ? Math.Min(1f, found / p.EdgeLength) : 0f;
            return Math.Min(0f, p.EdgeStartLevel + (p.EdgeEndLevel - p.EdgeStartLevel) * share);
        }

        static void Cells(Vector2 a, Vector2 b, float cell, out int x0, out int z0, out int x1, out int z1)
        {
            Vector2 lo = Vector2.Min(a, b), hi = Vector2.Max(a, b);
            x0 = (int)Math.Floor(lo.X / cell);
            z0 = (int)Math.Floor(lo.Y / cell);
            x1 = (int)Math.Floor(hi.X / cell);
            z1 = (int)Math.Floor(hi.Y / cell);
        }

        /// <summary>A line with both its ends carried on straight by <paramref name="by"/> metres.</summary>
        static Vector2[] Stretched(Vector2[] line, float by)
        {
            var on = (Vector2[])line.Clone();
            int n = on.Length;
            if (n < 2) return on;
            Vector2 first = line[0] - line[1], last = line[n - 1] - line[n - 2];
            if (first.LengthSquared() > 1e-6f) on[0] = line[0] + Vector2.Normalize(first) * by;
            if (last.LengthSquared() > 1e-6f) on[n - 1] = line[n - 1] + Vector2.Normalize(last) * by;
            return on;
        }

        /// <summary>Whether two stretches of line cross or touch, and where; unlike <see cref="Crosses"/>, at their ends too.</summary>
        static bool Meets(Vector2 p, Vector2 p2, Vector2 q, Vector2 q2, out Vector2 at)
        {
            at = p;
            Vector2 r = p2 - p, s = q2 - q;
            float denominator = Cross(r, s);
            if (Math.Abs(denominator) < 1e-6f * r.Length() * s.Length()) return false;
            float t = Cross(q - p, s) / denominator, u = Cross(q - p, r) / denominator;
            const float margin = 1e-3f;
            if (t < -margin || t > 1f + margin || u < -margin || u > 1f + margin) return false;
            at = p + r * t;
            return true;
        }

        /// <summary>
        /// Whether two streets are joined by a crossing of their lines: an end of each within <see cref="PassJoinReach"/> of it
        /// on one node, or on the two ends of one other street (a bridge's end and the fork a few metres before it).
        /// </summary>
        bool JoinedNear(List<Edge> edges, int e, int f, Vector2 where, ref Dictionary<long, List<int>> at)
        {
            if (at == null)
            {
                at = new Dictionary<long, List<int>>();
                for (int k = 0; k < edges.Count; k++)
                {
                    for (int end = 0; end < 2; end++)
                    {
                        long node = EndNode(edges[k], end);
                        if (!at.TryGetValue(node, out List<int> list)) at[node] = list = new List<int>();
                        list.Add(k);
                    }
                }
            }

            for (int i = 0; i < 2; i++)
            {
                if (!Near(edges[e], i)) continue;
                long n = EndNode(edges[e], i);
                for (int j = 0; j < 2; j++)
                {
                    if (!Near(edges[f], j)) continue;
                    long m = EndNode(edges[f], j);
                    if (n == m) return true;
                    foreach (int k in at[n])
                    {
                        if (k != e && k != f && (EndNode(edges[k], 0) == m || EndNode(edges[k], 1) == m)) return true;
                    }
                }
            }

            return false;

            bool Near(Edge edge, int end) =>
                Vector2.Distance(end == 0 ? edge.Line[0] : edge.Line[edge.Line.Length - 1], where) <= PassJoinReach;
        }

        static long EndNode(Edge edge, int end) => end == 0 ? edge.Nodes[0] : edge.Nodes[edge.Nodes.Count - 1];
    }
}
