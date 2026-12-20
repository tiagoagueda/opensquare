using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// The whole import planned at once (#1207). A big import is built in batches of ten pieces and more, as fast as the
    /// machine takes them, and each batch was planned on its own: a road built before the bridge it leads to did not know
    /// the bridge's height, ended on the ground, and the bridge's last few metres of approach climbed to it at 50 % and
    /// more; the two carriageways at one bridge got heights metres apart. Now the roads' heights are worked out for all the
    /// pieces before the first batch and kept on each piece (<see cref="OsmStreetPiece.Heights"/>), so they come out the
    /// same whatever the batches, and a command carries its own to every machine. A batch's plan takes them as they are,
    /// and bends them only to the nodes already built, at the roads' grade. Railways are planned by the batch as before.
    /// </summary>
    public sealed partial class ImportHeightPlan
    {
        /// <summary>Plans every piece of an import together and keeps the roads' heights on the pieces. Returns how many got them.</summary>
        public static int PlanWhole(IReadOnlyList<OsmStreetPiece> pieces, Rules rules)
        {
            if (pieces == null || rules == null) return 0;
            foreach (OsmStreetPiece p in pieces)
            {
                if (p != null) p.Heights = null;
            }

            ImportHeightPlan plan = Make(pieces, rules);
            int planned = 0;
            foreach (Bed bed in plan.m_Beds)
            {
                bed.Piece.Heights = Array.ConvertAll(bed.Height, h => (float)h);
                planned++;
            }

            foreach (OsmStreetPiece p in pieces)
            {
                if (p?.Profile == null || p.Profile.Rail != null || !Planned(p) || !Structure(p)) continue;
                if (!plan.TryGet(p.EdgeStart.X, p.EdgeStart.Y, out double start) || !plan.TryGet(p.EdgeEnd.X, p.EdgeEnd.Y, out double end)) continue;
                p.Heights = new[] { (float)start, (float)end };
                planned++;
            }

            return planned;
        }

        /// <summary>
        /// A bridge may be built batches before its approach: where its planned end lies under the ground, the ground is cut to
        /// it on the approach's side (#1207). A deck never starts under the ground, so without it the bridge stood too high,
        /// and the approach, planned lower, climbed to it in its last metres.
        /// </summary>
        void CutAtStructureEnds(Rules rules, HashSet<(long, long)> seen)
        {
            foreach (StructureEdge edge in m_Structures)
            {
                if (edge.Heights == null) continue;
                Vertex a = m_Vertices[edge.A], b = m_Vertices[edge.B];
                var start = new Vector2((float)a.X, (float)a.Z);
                var end = new Vector2((float)b.X, (float)b.Z);
                if (a.Height < rules.Ground(a.X, a.Z)) AddPad(edge.Piece.EdgeStart, edge.Piece.EdgeStart * 2 - Inward(edge, start, end), rules, seen, road: true);
                if (b.Height < rules.Ground(b.X, b.Z)) AddPad(edge.Piece.EdgeEnd, edge.Piece.EdgeEnd * 2 - Inward(edge, end, start), rules, seen, road: true);
            }
        }

        /// <summary>The first point of a structure's own line from one end, the other end where it has none near.</summary>
        static Vector2 Inward(StructureEdge edge, Vector2 from, Vector2 to)
        {
            Vector2 best = to;
            float nearest = float.MaxValue;
            foreach (Vector2 p in edge.Where)
            {
                float d = Vector2.Distance(p, from);
                if (d < 1f || d >= nearest) continue;
                nearest = d;
                best = p;
            }

            return best;
        }

        /// <summary>
        /// How far the nodes already built above (or below) their own planned height bend the plan around them, falling off at
        /// the roads' grade. A node built at its planned height bends nothing, so a hill the plan climbs over the grade
        /// (the ground leaves it no other way) is climbed the same when its foot is built and its top is not (#1207).
        /// </summary>
        double[] SpreadBend(bool up)
        {
            var bends = new double[m_Vertices.Count];
            bool any = false;
            for (int i = 0; i < bends.Length; i++)
            {
                Vertex v = m_Vertices[i];
                double bend = v.Pinned - v.Given;   // not a number where either is missing
                bends[i] = (up ? bend > LeastBend : bend < -LeastBend) ? bend : double.NaN;
                any |= !double.IsNaN(bends[i]);
            }

            return any ? Spread(bends, highest: up) : null;
        }

        /// <summary>A node this near its planned height is at it, metres.</summary>
        const double LeastBend = 0.05;

        static double Bend(double[] above, double[] below, int i)
        {
            double bend = 0;
            if (above != null && above[i] > 0) bend += above[i];
            if (below != null && below[i] < 0) bend += below[i];
            return bend;
        }

        /// <summary>How many times its grade a road may climb where its ground is steeper than its grade for long.</summary>
        const double SteepShare = 2;

        /// <summary>
        /// The roads' heights on the ground: the highest line of their grade under every ground near, but no more than
        /// <see cref="Rules.MostCut"/> under their own ground. Followed as it is, that ground made cliffs (5 m in 10 m at the
        /// head of a cutting): the road climbs it at <see cref="SteepShare"/> times its grade, in a deeper cutting (#1207).
        /// </summary>
        double[] SteepRoads(double[] targets, double[] lower)
        {
            var heights = new double[targets.Length];
            for (int i = 0; i < heights.Length; i++)
            {
                heights[i] = m_Vertices[i].Road && !double.IsNaN(targets[i]) ? Math.Max(lower[i], targets[i] - m_Rules.MostCut) : double.NaN;
            }

            return Spread(heights, highest: false, SteepShare);
        }

        void Give(int i, double height) => m_Vertices[i].Given = height;

        /// <summary>Gives a road on the ground the heights it carries, when they are one for each point of its line.</summary>
        void GiveLine(OsmStreetPiece p, List<int> line)
        {
            if (p.Heights == null || p.Heights.Length != line.Count) return;
            for (int k = 0; k < line.Count; k++) Give(line[k], p.Heights[k]);
        }

        /// <summary>Roads whose edges are this far apart or nearer, metres, share their ground (#1207).</summary>
        const double SideGap = 1.0;

        /// <summary>The slope from one such road's centre line to the other's.</summary>
        const double SideSlope = 0.02;

        /// <summary>They run side by side when their lines are within about 35 degrees of each other.</summary>
        const double SideCosine = 0.82;

        /// <summary>
        /// Joins the lines of roads on the ground that run side by side and touch or overlap (a slip road still beside its
        /// carriageway, two carriageways with nothing between them), so they stand at one height there (#1207): planned apart,
        /// each graded its own side of the same strip of ground, a step along the edge.
        /// </summary>
        void LinkSideBySide()
        {
            const double cell = 16.0;
            var cells = new Dictionary<(long, long), List<(int Vertex, int Piece, double DirX, double DirZ, double Half)>>();
            var sides = new List<SideLink>();
            for (int r = 0; r < m_RoadPieces.Count; r++)
            {
                (OsmStreetPiece piece, List<int> line) = m_RoadPieces[r];
                double half = piece.Profile.TotalWidth * 0.5;
                for (int k = 0; k < line.Count; k++)
                {
                    Vertex v = m_Vertices[line[k]], before = m_Vertices[line[Math.Max(0, k - 1)]], after = m_Vertices[line[Math.Min(line.Count - 1, k + 1)]];
                    double dx = after.X - before.X, dz = after.Z - before.Z, l = Math.Sqrt(dx * dx + dz * dz);
                    if (l < 1e-6) continue;
                    dx /= l;
                    dz /= l;
                    long cx = (long)Math.Floor(v.X / cell), cz = (long)Math.Floor(v.Z / cell);
                    const int reach = 2;   // the widest two carriageways and the points between
                    for (long x = cx - reach; x <= cx + reach; x++)
                    {
                        for (long z = cz - reach; z <= cz + reach; z++)
                        {
                            if (!cells.TryGetValue((x, z), out var others)) continue;
                            foreach ((int j, int other, double ox, double oz, double otherHalf) in others)
                            {
                                if (other == r || j == line[k] || Math.Abs(dx * ox + dz * oz) < SideCosine) continue;
                                Vertex w = m_Vertices[j];
                                double ex = w.X - v.X, ez = w.Z - v.Z, across = Math.Abs(ex * dz - ez * dx), along = Math.Abs(ex * dx + ez * dz);
                                if (along > m_Rules.Spacing || across > half + otherHalf + SideGap) continue;
                                double grade = Math.Max(1e-4, m_Rules.MaxGrade(piece) * m_Rules.GradeShare);
                                double cost = grade * along + SideSlope * across;
                                // Where only their edges touch, a slip road keeps to its carriageway and not the other way round:
                                // one that climbs to a bridge beside it leaves the motorway down. Once its centre line is on the
                                // motorway's bed they can only climb together.
                                bool merged = across <= Math.Max(half, otherHalf);
                                bool link = piece.Profile.Link, otherLink = m_RoadPieces[other].Item1.Profile.Link;
                                sides.Add(new SideLink { A = line[k], B = j, Cost = cost, FromB = merged || link || !otherLink, FromA = merged || otherLink || !link });
                            }
                        }
                    }

                    if (!cells.TryGetValue((cx, cz), out var list)) cells[(cx, cz)] = list = new List<(int, int, double, double, double)>();
                    list.Add((line[k], r, dx, dz, half));
                }
            }

            AddSideLinks(sides);   // but not a bridge's approach and the road under the bridge (#1205, ImportHeightPlan.Sides.cs)
        }
    }
}
