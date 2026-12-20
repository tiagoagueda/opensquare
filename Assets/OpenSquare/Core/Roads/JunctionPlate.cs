using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// The outline of a junction's surface, bounded by its arms (#1200). The
    /// surface is a fan from the node to each arm's end and the kerb line of
    /// each corner (<see cref="JunctionCorners"/>), but:
    ///
    /// <list type="bullet">
    /// <item>No arm takes the fan further from the node than
    /// <see cref="Reach"/>: where an arm is cut back further (two roads at a
    /// sharp angle overlap for a long way, or two unlike pieces of a road meet
    /// almost in line), the rest of it, to its end, is a strip of its own
    /// carriageway along its own curve, not a slab across the space beside it.</item>
    /// <item>Each arm's edge is square to its own line where the fan stops, as
    /// the road's own mesh is, not to its direction at the node.</item>
    /// <item>Where two neighbouring arms still overlap at their ends (their
    /// kerbs meet further out, ahead of both), the corner between them has no
    /// kerb and no pavement: the roads cover it themselves, and a kerb line
    /// from one end to the other would run back across both roads.</item>
    /// </list>
    ///
    /// Plain maths on the ground plane (x east, y north), tested without Unity.
    /// </summary>
    public static class JunctionPlate
    {
        /// <summary>One road arriving at the junction.</summary>
        public struct Arm
        {
            /// <summary>The arm's centre line from the node out to its end (where the road's own mesh starts): at least two points, the last its end.</summary>
            public IReadOnlyList<Vector2> Path;

            /// <summary>Unit direction from the node out along the arm, at the node: the arms are in counter-clockwise order of it.</summary>
            public Vector2 Direction;

            /// <summary>Edges of the carriageway and of the whole road, as offsets to the right looking away from the node (x the left edge, y the right).</summary>
            public Vector2 Carriageway, Outer;
        }

        /// <summary>How far from the node the surface reaches along an arm, whatever the arms' trims: as far as a junction reaches before two roads at a sharp angle are drawn as a fork (<see cref="RoadForks"/>).</summary>
        public static float Reach(float widestHalf) => Math.Max(RoadForks.MinReach, RoadForks.ReachPerWidth * 2f * Math.Max(0f, widestHalf));

        /// <summary>A strip beyond the fan is sampled at least every so many metres.</summary>
        public const float StripStep = 2f;

        /// <summary>The fan, the corners and the strips of one junction; reused from one junction to the next.</summary>
        public sealed class Shape
        {
            /// <summary>The fan's outline, counter-clockwise round the node.</summary>
            public readonly List<Vector2> Outline = new List<Vector2>();

            /// <summary>Whose each outline point is: arm i's end (i), or the corner after arm i (arms + i).</summary>
            public readonly List<int> Owner = new List<int>();

            /// <summary>Where each arm's fan stops: the point on its centre line, the direction there (away from the node), and how far along its path.</summary>
            public Vector2[] CutEnd = Array.Empty<Vector2>(), CutAway = Array.Empty<Vector2>();
            public float[] CutAlong = Array.Empty<float>();

            /// <summary>Whether the corner after arm i has a kerb and a pavement (false where the arms overlap there).</summary>
            public bool[] CornerKerbed = Array.Empty<bool>();

            /// <summary>The kerb line and the back of the pavement of every corner, one after another; corner i's from <see cref="CornerFirst"/>[i], <see cref="CornerCount"/>[i] points each.</summary>
            public readonly List<Vector2> Kerbs = new List<Vector2>(), Backs = new List<Vector2>();
            public int[] CornerFirst = Array.Empty<int>(), CornerCount = Array.Empty<int>();

            /// <summary>The strips beyond the fan: arm i's right and left carriageway edges and how far along its path, from <see cref="StripFirst"/>[i], <see cref="StripCount"/>[i] points (0 where the fan reaches its end).</summary>
            public readonly List<Vector2> StripRight = new List<Vector2>(), StripLeft = new List<Vector2>();
            public readonly List<float> StripAlong = new List<float>();
            public int[] StripFirst = Array.Empty<int>(), StripCount = Array.Empty<int>();

            internal readonly List<Vector2> KerbScratch = new List<Vector2>(), BackScratch = new List<Vector2>();

            /// <summary>How many arms the shape is of (its arrays may be longer, kept from a junction with more).</summary>
            public int Arms { get; private set; }

            internal void Clear(int arms)
            {
                Arms = arms;
                Outline.Clear();
                Owner.Clear();
                Kerbs.Clear();
                Backs.Clear();
                StripRight.Clear();
                StripLeft.Clear();
                StripAlong.Clear();
                if (CutEnd.Length < arms)
                {
                    CutEnd = new Vector2[arms];
                    CutAway = new Vector2[arms];
                    CutAlong = new float[arms];
                    CornerKerbed = new bool[arms];
                    CornerFirst = new int[arms];
                    CornerCount = new int[arms];
                    StripFirst = new int[arms];
                    StripCount = new int[arms];
                }
            }

            /// <summary>The fan's triangles, three points each, from the node (for tests and measures).</summary>
            public void Triangles(Vector2 node, List<Vector2> into)
            {
                for (int i = 0; i < Outline.Count; i++)
                {
                    into.Add(node);
                    into.Add(Outline[i]);
                    into.Add(Outline[(i + 1) % Outline.Count]);
                }

                for (int a = 0; a < Arms; a++)
                {
                    for (int k = StripFirst[a]; k + 1 < StripFirst[a] + StripCount[a]; k++)
                    {
                        into.Add(StripRight[k]);
                        into.Add(StripLeft[k]);
                        into.Add(StripLeft[k + 1]);
                        into.Add(StripRight[k]);
                        into.Add(StripLeft[k + 1]);
                        into.Add(StripRight[k + 1]);
                    }
                }
            }
        }

        /// <summary>
        /// The surface of a junction at <paramref name="node"/> where
        /// <paramref name="arms"/> meet (counter-clockwise, two or more), into
        /// <paramref name="shape"/>. Where two arms are kept apart only by their
        /// ends, every corner takes the nose rule of <see cref="JunctionCorners.Corner"/>.
        /// A corner that a tram turning past it would cross is rounded off (#1325, <see cref="TramKerbs"/>): <paramref name="trams"/>
        /// are the centre lines of the tracks that turn, <paramref name="clearance"/> how far from them a kerb stays.
        /// </summary>
        public static void Build(Vector2 node, IReadOnlyList<Arm> arms, Shape shape, IReadOnlyList<List<Vector2>> trams = null, float clearance = 0f)
        {
            int n = arms.Count;
            shape.Clear(n);
            float widest = 0f;
            for (int i = 0; i < n; i++)
            {
                widest = Math.Max(widest, Math.Max(Math.Abs(arms[i].Outer.X), Math.Abs(arms[i].Outer.Y)));
            }

            float reach = Reach(widest);
            for (int i = 0; i < n; i++)
            {
                IReadOnlyList<Vector2> path = arms[i].Path;
                float length = Length(path);
                // Along the path from its start, which may lie a little off the node: the fan stops no further than the reach from the node itself.
                float start = Math.Max(0f, Vector2.Dot(path[0] - node, arms[i].Direction));
                float along = Math.Min(length, Math.Max(0f, reach - start));
                shape.CutEnd[i] = At(path, along, out Vector2 away);
                // An arm not cut back at all (two pieces of a road in line) has no length to take a direction from.
                shape.CutAway[i] = length > 1e-3f ? away : Vector2.Normalize(arms[i].Direction);
                shape.CutAlong[i] = along;
            }

            // Which neighbours still overlap where the fan stops: between them the roads cover the corner themselves.
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                JunctionCorners.Side a = JunctionCorners.LeftSide(shape.CutEnd[i], shape.CutAway[i], arms[i].Carriageway.X, arms[i].Outer.X);
                JunctionCorners.Side b = JunctionCorners.RightSide(shape.CutEnd[j], shape.CutAway[j], arms[j].Carriageway.Y, arms[j].Outer.Y);
                shape.CornerKerbed[i] = !Overlap(a, b, JunctionCorners.Gap(arms[i].Direction, arms[j].Direction));
            }

            for (int i = 0; i < n; i++)
            {
                IReadOnlyList<Vector2> path = arms[i].Path;
                float length = Length(path);
                shape.StripFirst[i] = shape.StripRight.Count;
                if (length - shape.CutAlong[i] > 0.05f)
                {
                    Strip(arms, i, shape.CutAlong[i], length, shape);
                }

                shape.StripCount[i] = shape.StripRight.Count - shape.StripFirst[i];
            }

            for (int i = 0; i < n; i++)
            {
                Arm arm = arms[i], next = arms[(i + 1) % n];
                Vector2 end = shape.CutEnd[i], away = shape.CutAway[i];
                Vector2 right = StripJoints.RightOf(away);
                Vector2 edges = Edges(arms, i, shape.CutAlong[i], shape, strip: false);
                Add(shape, end + right * edges.Y, i);
                Add(shape, end + right * edges.X, i);

                int j = (i + 1) % n;
                shape.CornerFirst[i] = shape.Kerbs.Count;
                if (!shape.CornerKerbed[i])
                {
                    shape.CornerCount[i] = 0;
                    continue;
                }

                JunctionCorners.Side a = JunctionCorners.LeftSide(end, away, arm.Carriageway.X, arm.Outer.X);
                JunctionCorners.Side b = JunctionCorners.RightSide(shape.CutEnd[j], shape.CutAway[j], next.Carriageway.Y, next.Outer.Y);
                float gap = JunctionCorners.Gap(arm.Direction, next.Direction);
                // Nearly straight on (a carriageway's stem and one of its branches, #1200), the kerb follows both edges to where they meet, by the node.
                bool straightOn = gap < Math.PI && gap > Math.PI - StraightOnDegrees * Math.PI / 180.0;
                bool plainNose = n == 2 || gap < JunctionCorners.NoseGapDegrees * Math.PI / 180.0;
                float runBack = straightOn ? Math.Max(shape.CutAlong[i], shape.CutAlong[j]) + 1f : 0f;
                JunctionCorners.Corner(a, b, node, gap, plainNose || straightOn, shape.KerbScratch, shape.BackScratch, runBack);
                if (straightOn && !plainNose && !SeenFromNode(node, shape.KerbScratch))
                {
                    // A branch already curving away: the edges meet behind its end, inside the fan, which would fold over itself (#1203).
                    JunctionCorners.Corner(a, b, node, gap, false, shape.KerbScratch, shape.BackScratch);
                }

                if (trams != null && trams.Count > 0 && gap < Math.PI && !straightOn)
                {
                    TramKerbs.Round(shape.KerbScratch, shape.BackScratch, shape.CutAway[i], shape.CutAway[j], trams, clearance);
                }

                shape.Kerbs.AddRange(shape.KerbScratch);
                shape.Backs.AddRange(shape.BackScratch);
                shape.CornerCount[i] = shape.KerbScratch.Count;
                for (int k = 1; k < shape.KerbScratch.Count - 1; k++)
                {
                    Add(shape, shape.KerbScratch[k], n + i);
                }
            }
        }

        /// <summary>Whether a kerb line turns counter-clockwise round the node all along, so the fan to it never folds over itself.</summary>
        static bool SeenFromNode(Vector2 node, List<Vector2> kerb)
        {
            for (int k = 1; k < kerb.Count; k++)
            {
                Vector2 a = kerb[k - 1] - node, b = kerb[k] - node;
                if (a.X * b.Y - a.Y * b.X < -1e-4f) return false;
            }

            return true;
        }

        /// <summary>Within this many degrees of straight on, the kerb between two arms follows their edges back to where they meet.</summary>
        public const float StraightOnDegrees = 30f;

        /// <summary>
        /// Arm i's carriageway edges <paramref name="along"/> metres along its
        /// path (offsets to its right, x the left), each cut back to where it
        /// meets the neighbour it still overlaps (#1200, #1203): two carriageways
        /// splitting share the ground between them, each up to a line in the
        /// middle of their overlap, so the surface is laid once, not twice. Where
        /// the fan stops, only beside a neighbour it overlaps there (no kerb
        /// between them); along a <paramref name="strip"/>, beside any neighbour
        /// less than a right angle away, as a ramp curving off overlaps the road
        /// it leaves for a while though their kerbs meet behind both.
        /// </summary>
        public static Vector2 Edges(IReadOnlyList<Arm> arms, int i, float along, Shape shape, bool strip)
        {
            int n = arms.Count;
            Vector2 edges = arms[i].Carriageway;
            if (n < 2) return edges;
            Vector2 p = AtExtended(arms[i].Path, along, out Vector2 away);
            Vector2 right = StripJoints.RightOf(away);
            int left = (i + 1) % n, before = (i + n - 1) % n;
            if (left != i && (strip ? Sharp(arms[i], arms[left]) : !shape.CornerKerbed[i]))
            {
                // Measured towards the left: this arm spans [-Y, -X], the neighbour from its right edge on.
                Vector2 q = AtExtended(arms[left].Path, along, out _);
                float distance = Vector2.Dot(q - p, -right);
                float middle = Clamp((distance - arms[left].Carriageway.Y - arms[i].Carriageway.X) * 0.5f, -arms[i].Carriageway.Y, -arms[i].Carriageway.X);
                edges.X = -middle;
            }

            if (before != i && (strip ? Sharp(arms[before], arms[i]) : !shape.CornerKerbed[before]))
            {
                Vector2 q = AtExtended(arms[before].Path, along, out _);
                float distance = Vector2.Dot(q - p, right);
                float middle = Clamp((distance + arms[before].Carriageway.X + arms[i].Carriageway.Y) * 0.5f, edges.X, arms[i].Carriageway.Y);
                edges.Y = middle;
            }

            return edges;
        }

        /// <summary>Whether <paramref name="next"/> is less than a right angle counter-clockwise of <paramref name="arm"/>.</summary>
        static bool Sharp(in Arm arm, in Arm next) => JunctionCorners.Gap(arm.Direction, next.Direction) < Math.PI * 0.5;

        static float Clamp(float v, float low, float high) => v < low ? low : v > high ? high : v;

        /// <summary>As <see cref="At"/>, but run on straight past the path's end.</summary>
        static Vector2 AtExtended(IReadOnlyList<Vector2> path, float distance, out Vector2 away)
        {
            float length = Length(path);
            Vector2 p = At(path, distance, out away);
            return distance > length ? p + away * (distance - length) : p;
        }

        /// <summary>Two pieces of a road in line change width over at least this many metres along for each metre an edge moves sideways (#1200).</summary>
        public const float TaperPerOffset = 8f;

        /// <summary>
        /// How far back a piece of road is drawn from an in-line node where it
        /// meets a narrower piece (#1200), metres: the junction's surface tapers
        /// from the narrower's edges to its own over that length, within its own
        /// width, instead of a step. 0 where it is no wider on either side.
        /// </summary>
        public static float TaperLength(Vector2 carriageway, Vector2 outer, Vector2 otherCarriageway, Vector2 otherOuter)
        {
            // The other piece is seen from the node too, so its left is this one's right.
            float wider = Math.Max(0f, carriageway.Y + otherCarriageway.X);
            wider = Math.Max(wider, -carriageway.X - otherCarriageway.Y);
            wider = Math.Max(wider, outer.Y + otherOuter.X);
            wider = Math.Max(wider, -outer.X - otherOuter.Y);
            return wider > 0.05f ? wider * TaperPerOffset : 0f;
        }

        static void Add(Shape shape, Vector2 p, int owner)
        {
            shape.Outline.Add(p);
            shape.Owner.Add(owner);
        }

        /// <summary>
        /// Whether two neighbouring arms still overlap at their ends, inside a
        /// gap of less than half a turn: the first's kerb towards the second and
        /// the second's towards the first meet further out than both ends.
        /// </summary>
        public static bool Overlap(in JunctionCorners.Side a, in JunctionCorners.Side b, float gap)
        {
            if (gap >= Math.PI)
            {
                return false;
            }

            const float tolerance = 0.05f;
            Vector2 d1 = a.Away, d2 = b.Away;
            float denominator = d2.X * d1.Y - d2.Y * d1.X;
            if (Math.Abs(denominator) < 1e-4f)
            {
                // Parallel: they overlap where the second's kerb lies past the first's, towards the first's other side.
                return Vector2.Dot(b.KerbEnd - a.KerbEnd, a.Normal) < -tolerance;
            }

            Vector2 q = b.KerbEnd - a.KerbEnd;
            float s = (q.Y * d2.X - q.X * d2.Y) / denominator;
            float t = (d1.X * q.Y - d1.Y * q.X) / denominator;
            return s > tolerance && t > tolerance;
        }

        /// <summary>The length of a path, metres.</summary>
        public static float Length(IReadOnlyList<Vector2> path)
        {
            float length = 0f;
            for (int i = 1; i < path.Count; i++)
            {
                length += Vector2.Distance(path[i - 1], path[i]);
            }

            return length;
        }

        /// <summary>The point <paramref name="distance"/> metres along a path, and the direction of the path there (clamped to its ends).</summary>
        public static Vector2 At(IReadOnlyList<Vector2> path, float distance, out Vector2 away)
        {
            away = new Vector2(1f, 0f);
            bool found = false;
            float along = 0f;
            for (int i = 1; i < path.Count; i++)
            {
                Vector2 step = path[i] - path[i - 1];
                float length = step.Length();
                if (length <= 1e-5f)
                {
                    continue;
                }

                away = step / length;
                found = true;
                if (along + length >= distance || i == path.Count - 1)
                {
                    return path[i - 1] + away * Math.Max(0f, Math.Min(distance - along, length));
                }

                along += length;
            }

            return found ? path[path.Count - 1] : path[0];
        }

        /// <summary>A strip of arm i's carriageway along its path, from <paramref name="from"/> to <paramref name="to"/> metres along it, a point at least every <see cref="StripStep"/> metres.</summary>
        static void Strip(IReadOnlyList<Arm> arms, int i, float from, float to, Shape shape)
        {
            int steps = Math.Max(1, (int)Math.Ceiling((to - from) / StripStep));
            for (int k = 0; k <= steps; k++)
            {
                float along = from + (to - from) * k / steps;
                Vector2 p = At(arms[i].Path, along, out Vector2 away);
                Vector2 right = StripJoints.RightOf(away);
                Vector2 edges = Edges(arms, i, along, shape, strip: true);
                shape.StripRight.Add(p + right * edges.Y);
                shape.StripLeft.Add(p + right * edges.X);
                shape.StripAlong.Add(along);
            }
        }
    }
}
