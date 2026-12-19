using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// The central reserve between two close, parallel one-way carriageways of
    /// one road (#1253, #1206, #1207): the pairing of the carriageways, the strip of
    /// ground between their inner edges, and what stands on it (a barrier, or a
    /// rail along each edge with a graded verge between). Drawing only: it reads
    /// the roads, never changes the network. Plain maths, tested without Unity.
    ///
    /// <para>Two carriageways pair where, along a stretch, they run opposite ways,
    /// side by side, with a gap between their edges of at least
    /// <see cref="MinGapMetres"/> and at most <see cref="MaxGapMetres"/>, and both
    /// have the same name (or neither has one). The reserve runs for as long as the
    /// pair does: where the carriageways part (at a junction, a bridge's approach)
    /// the strip simply stops, with the barrier's end square across the gap.</para>
    /// </summary>
    public static class CentralReserve
    {
        /// <summary>The widest gap between two carriageways' edges that still has a reserve, metres.</summary>
        public const float MaxGapMetres = 15f;

        /// <summary>The narrowest gap: closer than this the carriageways touch or overlap, and there is nothing to draw between them.</summary>
        public const float MinGapMetres = 0.4f;

        /// <summary>The shortest stretch worth a reserve, metres.</summary>
        public const float MinLengthMetres = 12f;

        /// <summary>The carriageways' directions may differ from exactly opposite by this many degrees.</summary>
        public const float MaxAngleDegrees = 20f;

        /// <summary>How far from square across the strip the nearest point of the other carriageway may lie, as a share of the distance (sine of the angle).</summary>
        const float MaxSkew = 0.15f;

        /// <summary>The cell of the search grid, metres: more than the widest centre-to-centre distance of a pair.</summary>
        const float CellMetres = 64f;

        /// <summary>One one-way carriageway, as the reserve sees it.</summary>
        public sealed class Carriageway
        {
            /// <summary>Unique; carriageways are dealt with in this order.</summary>
            public long Id;

            /// <summary>The street's name; empty for none.</summary>
            public string Name = string.Empty;

            /// <summary>Half the width of the whole carriageway, centre line to outer edge, metres.</summary>
            public float HalfWidth;

            /// <summary>The centre line in the direction of travel, x east, y up, z north; a vertex about every 5 m or less.</summary>
            public Vector3[] Line = Array.Empty<Vector3>();

            /// <summary>Per vertex: the road is carried on a bridge or viaduct there (null for none).</summary>
            public bool[] Deck;

            /// <summary>Per vertex: nothing is drawn here (the road runs in a tunnel; null for none).</summary>
            public bool[] Hidden;
        }

        /// <summary>One cross-section of a reserve: the two inner edges it runs between, at the roads' heights.</summary>
        public struct Sample
        {
            /// <summary>On the first carriageway's inner edge.</summary>
            public Vector3 Left;

            /// <summary>On the second carriageway's inner edge, straight across from <see cref="Left"/>.</summary>
            public Vector3 Right;

            /// <summary>Both carriageways are on a structure here: the strip is a deck, not ground.</summary>
            public bool Deck;

            /// <summary>The gap between the edges, metres.</summary>
            public readonly float Gap => Vector2.Distance(new Vector2(Left.X, Left.Z), new Vector2(Right.X, Right.Z));
        }

        /// <summary>One unbroken stretch of reserve between two carriageways.</summary>
        public sealed class Section
        {
            /// <summary>The carriageways it lies between (<see cref="Sample.Left"/> is on the first).</summary>
            public long First, Second;

            public readonly List<Sample> Samples = new List<Sample>();

            /// <summary>Its length along the first carriageway, metres.</summary>
            public float Length;
        }

        /// <summary>
        /// Every stretch of reserve between the given carriageways, in a fixed order (by the pair's
        /// ids, then along the first). Each pair is looked at from the one with the lower id.
        /// </summary>
        public static List<Section> Find(IReadOnlyList<Carriageway> roads)
        {
            var sections = new List<Section>();
            if (roads == null || roads.Count < 2) return sections;
            var sorted = new List<Carriageway>();
            foreach (Carriageway r in roads)
            {
                if (r != null && r.Line != null && r.Line.Length >= 2 && r.HalfWidth > 0f) sorted.Add(r);
            }

            sorted.Sort((a, b) => a.Id.CompareTo(b.Id));
            if (sorted.Count < 2) return sections;

            // Which carriageways have a vertex in each cell: looked up, never walked in the dictionary's own order.
            var grid = new Dictionary<(int, int), List<int>>();
            for (int i = 0; i < sorted.Count; i++)
            {
                foreach (Vector3 p in sorted[i].Line)
                {
                    var cell = ((int)Math.Floor(p.X / CellMetres), (int)Math.Floor(p.Z / CellMetres));
                    if (!grid.TryGetValue(cell, out List<int> list)) grid[cell] = list = new List<int>();
                    if (list.Count == 0 || list[list.Count - 1] != i) list.Add(i);
                }
            }

            var near = new SortedSet<int>();
            for (int i = 0; i < sorted.Count; i++)
            {
                near.Clear();
                foreach (Vector3 p in sorted[i].Line)
                {
                    int cx = (int)Math.Floor(p.X / CellMetres), cz = (int)Math.Floor(p.Z / CellMetres);
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            if (!grid.TryGetValue((cx + dx, cz + dz), out List<int> list)) continue;
                            foreach (int j in list)
                            {
                                if (j > i) near.Add(j);
                            }
                        }
                    }
                }

                foreach (int j in near)
                {
                    if (!SameStreet(sorted[i], sorted[j])) continue;
                    Along(sorted[i], sorted[j], sections);
                }
            }

            return sections;
        }

        static bool SameStreet(Carriageway a, Carriageway b) => string.Equals(a.Name ?? string.Empty, b.Name ?? string.Empty, StringComparison.Ordinal);

        /// <summary>The reserve of <paramref name="a"/> against <paramref name="b"/>, looking from a's vertices.</summary>
        static void Along(Carriageway a, Carriageway b, List<Section> into)
        {
            float cosLimit = -(float)Math.Cos(MaxAngleDegrees * Math.PI / 180.0);
            Section run = null;
            for (int i = 0; i < a.Line.Length; i++)
            {
                if (!TryMatch(a, b, i, cosLimit, out Sample sample))
                {
                    Close(ref run, into);
                    continue;
                }

                if (run == null) run = new Section { First = a.Id, Second = b.Id };
                else if (run.Samples.Count > 0 && Math.Abs(sample.Gap - run.Samples[run.Samples.Count - 1].Gap) > 4f)
                {
                    // The gap jumped: a different pair of carriageways, not the same strip.
                    Close(ref run, into);
                    run = new Section { First = a.Id, Second = b.Id };
                }

                run.Samples.Add(sample);
            }

            Close(ref run, into);
        }

        static void Close(ref Section run, List<Section> into)
        {
            if (run != null && run.Samples.Count >= 2)
            {
                float length = 0f;
                for (int k = 1; k < run.Samples.Count; k++)
                {
                    Vector3 p = run.Samples[k - 1].Left, q = run.Samples[k].Left;
                    length += Vector2.Distance(new Vector2(p.X, p.Z), new Vector2(q.X, q.Z));
                }

                if (length >= MinLengthMetres)
                {
                    run.Length = length;
                    into.Add(run);
                }
            }

            run = null;
        }

        /// <summary>Whether vertex <paramref name="i"/> of a has a straight-across, opposite-way, near enough partner on b.</summary>
        static bool TryMatch(Carriageway a, Carriageway b, int i, float cosLimit, out Sample sample)
        {
            sample = default;
            if (a.Hidden != null && i < a.Hidden.Length && a.Hidden[i]) return false;
            Vector3 at = a.Line[i];
            var p = new Vector2(at.X, at.Z);
            Vector2 tA = Tangent(a.Line, i);
            if (tA == Vector2.Zero) return false;

            // The nearest point of b's centre line.
            float best = float.MaxValue;
            Vector2 foot = default;
            float footY = 0f;
            int seg = -1;
            for (int k = 0; k + 1 < b.Line.Length; k++)
            {
                var u = new Vector2(b.Line[k].X, b.Line[k].Z);
                var v = new Vector2(b.Line[k + 1].X, b.Line[k + 1].Z);
                Vector2 d = v - u;
                float len2 = d.LengthSquared();
                float t = len2 > 1e-8f ? Math.Clamp(Vector2.Dot(p - u, d) / len2, 0f, 1f) : 0f;
                Vector2 q = u + d * t;
                float dist2 = Vector2.DistanceSquared(p, q);
                if (dist2 < best)
                {
                    best = dist2;
                    foot = q;
                    footY = b.Line[k].Y + (b.Line[k + 1].Y - b.Line[k].Y) * t;
                    seg = k;
                }
            }

            if (seg < 0) return false;
            float dist = (float)Math.Sqrt(best);
            if (dist < 1e-3f) return false;
            if (b.Hidden != null && seg + 1 < b.Hidden.Length && (b.Hidden[seg] || b.Hidden[seg + 1])) return false;
            Vector2 tB = Tangent(b.Line, seg, seg + 1);
            if (tB == Vector2.Zero || Vector2.Dot(tA, tB) > cosLimit) return false;
            Vector2 n = (foot - p) / dist;
            if (Math.Abs(Vector2.Dot(n, tA)) > MaxSkew) return false;
            float gap = dist - a.HalfWidth - b.HalfWidth;
            if (gap < MinGapMetres || gap > MaxGapMetres) return false;

            Vector2 left = p + n * a.HalfWidth, right = foot - n * b.HalfWidth;
            bool deckA = a.Deck != null && i < a.Deck.Length && a.Deck[i];
            bool deckB = b.Deck != null && seg + 1 < b.Deck.Length && b.Deck[seg] && b.Deck[seg + 1];
            sample = new Sample
            {
                Left = new Vector3(left.X, at.Y, left.Y),
                Right = new Vector3(right.X, footY, right.Y),
                Deck = deckA && deckB,
            };
            return true;
        }

        /// <summary>The direction of travel at vertex <paramref name="i"/> (or along the stretch from i to j), unit length on the ground plane.</summary>
        static Vector2 Tangent(Vector3[] line, int i, int j = -1)
        {
            int from = j >= 0 ? i : Math.Max(0, i - 1), to = j >= 0 ? j : Math.Min(line.Length - 1, i + 1);
            var d = new Vector2(line[to].X - line[from].X, line[to].Z - line[from].Z);
            float len = d.Length();
            return len > 1e-4f ? d / len : Vector2.Zero;
        }

        /// <summary>What a reserve is made of.</summary>
        public enum Surface : byte
        {
            /// <summary>Paved or a deck: flat between the edges.</summary>
            Paved,

            /// <summary>Grass, a little lower in the middle, graded from one edge's height to the other's.</summary>
            Verge,
        }

        /// <summary>What stands on a reserve of one width: surface, barriers and their sizes, in metres from the first edge.</summary>
        public struct Profile
        {
            public Surface Surface;

            /// <summary>How many barriers (0 to 2) and where each one's middle is, across from the first edge.</summary>
            public int Barriers;
            public float Barrier0, Barrier1;

            /// <summary>Width and height of one barrier.</summary>
            public float BarrierWidth, BarrierHeight;

            /// <summary>How far the middle of the surface lies below the line between the edges (a verge only).</summary>
            public float Dip;
        }

        /// <summary>A solid concrete barrier's width and height, metres.</summary>
        public const float ConcreteWidth = 0.6f, ConcreteHeight = 0.8f;

        /// <summary>A guardrail's width and height, and how far it stands inside each edge, metres.</summary>
        public const float RailWidth = 0.18f, RailHeight = 0.75f, RailInset = 0.7f;

        /// <summary>Widest gap one concrete barrier closes with paving either side, metres.</summary>
        public const float PavedUpTo = 4f;

        /// <summary>The widest a deck's reserve is a single barrier, metres; wider has a rail along each edge.</summary>
        public const float DeckSingleUpTo = 8f;

        /// <summary>What a reserve of this width is made of: narrow, one concrete barrier on paving (or filling a very narrow gap); wide, a graded verge with a rail along each edge. A deck is always paved.</summary>
        public static Profile ProfileFor(float gap, bool deck)
        {
            var p = new Profile { BarrierHeight = ConcreteHeight };
            if (gap <= PavedUpTo || deck && gap <= DeckSingleUpTo)
            {
                p.Surface = Surface.Paved;
                p.Barriers = 1;
                p.BarrierWidth = Math.Min(ConcreteWidth, gap);
                p.Barrier0 = gap * 0.5f;
                return p;
            }

            p.Surface = deck ? Surface.Paved : Surface.Verge;
            p.Dip = deck ? 0f : Math.Min(0.3f, gap * 0.03f);
            p.Barriers = 2;
            p.BarrierWidth = RailWidth;
            p.BarrierHeight = RailHeight;
            p.Barrier0 = RailInset;
            p.Barrier1 = gap - RailInset;
            return p;
        }

        /// <summary>
        /// The surface across one sample: points from the first edge to the second as (across, height),
        /// the heights running straight from one edge's to the other's, with a verge's dip in the middle.
        /// </summary>
        public static (float Across, float Y)[] Cross(in Sample s, in Profile profile)
        {
            float gap = s.Gap;
            float y0 = s.Left.Y, y1 = s.Right.Y;
            if (profile.Dip <= 0f) return new[] { (0f, y0), (gap, y1) };
            return new[] { (0f, y0), (gap * 0.5f, (y0 + y1) * 0.5f - profile.Dip), (gap, y1) };
        }

        /// <summary>The point <paramref name="across"/> metres from the first edge along a sample, on the ground plane, with the height of <paramref name="y"/>.</summary>
        public static Vector3 PointAt(in Sample s, float across, float y)
        {
            float gap = s.Gap;
            float f = gap > 1e-4f ? across / gap : 0f;
            return new Vector3(s.Left.X + (s.Right.X - s.Left.X) * f, y, s.Left.Z + (s.Right.Z - s.Left.Z) * f);
        }
    }
}
