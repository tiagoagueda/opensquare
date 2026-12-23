using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// The roads beside one being graded whose ground its grading must leave alone (#1205, #1207). A road's cuttings and
    /// embankments reach up to 45 m, so the last of two roads built near each other at different heights (the carriageways at
    /// an overbridge, a road that passes under a bridge beside its abutment) used to dig the other's bed away or bury it,
    /// and the other, drawn on the ground, ended in a cliff at its bridge.
    ///
    /// The ground on another road's bed stays as it is, whichever of the two is built first; where the two beds lie over
    /// each other the one of the higher rank has it (near a bridge's, viaduct's or tunnel's end the road that leads to it,
    /// then a carriageway before a slip road), and between equals each has its own side. Where their heights differ, a road
    /// with heights of its own goes before one that follows the ground, and between equals each has the side of its own
    /// centre line (#1238). Ground is never raised above another road's deck. Free of Unity: tested in .NET (<c>KeptBedsTests</c>).
    /// </summary>
    public sealed class KeptBeds
    {
        /// <summary>How far beyond its kerbs a bed is kept, metres: half the detail layer's 2 m, as a bed is graded flat.</summary>
        public const float Margin = 1f;

        /// <summary>How far from a structure's end the road that leads to it goes before the others, metres.</summary>
        public const float AbutmentReach = 40f;

        /// <summary>How far past the end of a bed that a bridge or tunnel goes on from the ground is kept too, metres: the abutment, so no slope starts under the road's last metre.</summary>
        public const float Shelf = 3f;

        /// <summary>
        /// Where two roads meet end to end both have the ground this far past their ends, metres: more than a sample of the
        /// detail layer. Left by each to the other, a point on the seam, or one put in between two samples when the second
        /// road asked for finer detail, kept a spike of the old ground just where the node reads its height.
        /// </summary>
        public const float Seam = 3f;

        /// <summary>The detail layer's 2 m: the ground at a kerb is read between samples up to this far beyond the bed, metres.</summary>
        const float Sample = 2f;

        /// <summary>
        /// Where two beds' heights at a point differ by more than this, metres, the higher rank does not take the middle half of
        /// the other's bed (#1238): the road that leads to a structure took all the overlap, up to the other road's centre line
        /// and past it, and that road stood metres in the air or under the ground. At about one height it is all one which has it.
        /// </summary>
        public const float RankLevels = 0.5f;

        /// <summary>As far inside two beds: either has it, metres.</summary>
        const float Tie = 0.01f;

        /// <summary>A deck this far or more under the ground is no deck over it, metres.</summary>
        const float DeckUnder = 1f;

        const float Cell = 16f;

        /// <summary>A road's line and what it counts for.</summary>
        public sealed class Strip
        {
            /// <summary>Points along its centre line: east, height, north.</summary>
            public float[] X, Y, Z;
            public float HalfWidth;

            /// <summary>A bridge or viaduct: the ground under it is nobody's, but never rises above it.</summary>
            public bool Deck;

            /// <summary>A slip road.</summary>
            public bool Link;

            /// <summary>A structure goes on from its start, its end.</summary>
            public bool StructureAtStart, StructureAtEnd;

            /// <summary>
            /// A road that follows the ground (#1238): where two beds lie over each other at different heights, one with heights of its
            /// own (on an embankment or in a cutting at an even grade) has the ground, as the other is drawn on whatever is graded.
            /// </summary>
            public bool FollowsGround;

            /// <summary>What it counts for at a point where two beds lie over each other: the higher has the ground.</summary>
            public int RankAt(float x, float z)
            {
                int n = X.Length - 1;
                bool near = (StructureAtStart && Near(x, z, 0)) || (StructureAtEnd && Near(x, z, n));
                return (near ? 2 : 0) + (Link ? 0 : 1);
            }

            /// <summary>The same road without the points that lie within <paramref name="off"/> metres, sideways and in height, of the straight line between those kept.</summary>
            public Strip Thinned(float off = 0.01f)
            {
                var keep = new List<int> { 0 };
                for (int from = 0, last = X.Length - 1; from < last;)
                {
                    int to = from + 1;
                    while (to < last && Straight(from, to + 1, off)) to++;
                    keep.Add(to);
                    from = to;
                }

                if (keep.Count >= X.Length) return this;
                var thin = new Strip
                {
                    X = new float[keep.Count], Y = new float[keep.Count], Z = new float[keep.Count],
                    HalfWidth = HalfWidth, Deck = Deck, Link = Link, StructureAtStart = StructureAtStart, StructureAtEnd = StructureAtEnd,
                    FollowsGround = FollowsGround,
                };
                for (int k = 0; k < keep.Count; k++)
                {
                    thin.X[k] = X[keep[k]];
                    thin.Y[k] = Y[keep[k]];
                    thin.Z[k] = Z[keep[k]];
                }

                return thin;
            }

            bool Straight(int from, int to, float off)
            {
                for (int k = from + 1; k < to; k++)
                {
                    float away = CorridorShape.Locate(X[k], Z[k], X[from], Z[from], X[to], Z[to], false, false, out float t, out float _, out float _);
                    if (away > off || Math.Abs(Y[from] + (Y[to] - Y[from]) * t - Y[k]) > off) return false;
                }

                return true;
            }

            bool Near(float x, float z, int i)
            {
                float dx = X[i] - x, dz = Z[i] - z;
                return dx * dx + dz * dz <= AbutmentReach * AbutmentReach;
            }
        }

        /// <summary>
        /// A bed planned for a road still to be built lies along the road being graded where it is this near that road's centre
        /// line, metres: far less than two roads' lines are ever apart, far more than a built road's line strays from its plan.
        /// </summary>
        public const float OwnLine = 1f;

        /// <summary>
        /// What is another road's of a bed planned for a road still to be built, when <paramref name="own"/> is graded (#1238):
        /// all of it but the stretch along <paramref name="own"/>'s centre line, which is the bed planned for that very road.
        /// Kept beside it like another road's, the two shared the bed by the rules for two roads wherever the built road's
        /// heights stood more than <see cref="RankLevels"/> off the plan's: one side of the centre line was graded and the
        /// other left (a ridge or a row of spikes along the middle of the carriageway), and near a bridge only the middle half
        /// (a ridge at a quarter and at three quarters of the width, <see cref="AbutmentReach"/> long). The parts before and
        /// after the stretch are kept, as the next road's in line; <paramref name="planned"/> itself where none of it lies along.
        /// </summary>
        public static IReadOnlyList<Strip> NotAlong(Strip planned, Strip own, float within = OwnLine)
        {
            if (planned?.X == null || own?.X == null || planned.X.Length < 2 || own.X.Length < 2) return new[] { planned };
            int n = planned.X.Length;
            var on = new bool[n];
            bool any = false;
            for (int k = 0; k < n; k++) any |= on[k] = From(own, planned.X[k], planned.Z[k]) <= within;
            if (!any) return new[] { planned };

            // Where it comes to the road's line and leaves it, a point of its own: found by halving.
            var parts = new List<Strip>();
            var x = new List<float>();
            var y = new List<float>();
            var z = new List<float>();
            bool fromStart = true;
            for (int k = 0; k < n; k++)
            {
                if (k > 0 && on[k] != on[k - 1])
                {
                    float off = on[k] ? 0f : 1f, onLine = 1f - off;   // how far along the piece from k-1 to k
                    for (int i = 0; i < 20; i++)
                    {
                        float mid = (off + onLine) * 0.5f;
                        if (From(own, Mix(planned.X, k, mid), Mix(planned.Z, k, mid)) <= within) onLine = mid;
                        else off = mid;
                    }

                    x.Add(Mix(planned.X, k, off));
                    y.Add(Mix(planned.Y, k, off));
                    z.Add(Mix(planned.Z, k, off));
                    if (on[k]) Close(false);
                }

                if (on[k])
                {
                    fromStart = false;
                    continue;
                }

                x.Add(planned.X[k]);
                y.Add(planned.Y[k]);
                z.Add(planned.Z[k]);
            }

            Close(true);
            return parts;

            void Close(bool toEnd)
            {
                if (x.Count >= 2)
                {
                    parts.Add(new Strip
                    {
                        X = x.ToArray(), Y = y.ToArray(), Z = z.ToArray(), HalfWidth = planned.HalfWidth, Deck = planned.Deck, Link = planned.Link,
                        StructureAtStart = fromStart && planned.StructureAtStart, StructureAtEnd = toEnd && planned.StructureAtEnd,
                        FollowsGround = planned.FollowsGround,
                    });
                }

                x.Clear();
                y.Clear();
                z.Clear();
                fromStart = false;
            }
        }

        static float Mix(float[] v, int k, float t) => v[k - 1] + (v[k] - v[k - 1]) * t;

        /// <summary>How far a point is from a road's centre line.</summary>
        static float From(Strip s, float x, float z)
        {
            float least = float.MaxValue;
            for (int k = 1; k < s.X.Length; k++)
            {
                least = Math.Min(least, CorridorShape.Locate(x, z, s.X[k - 1], s.Z[k - 1], s.X[k], s.Z[k], false, false, out float _, out float _, out float _));
            }

            return least;
        }

        readonly Strip m_Own;
        readonly List<Strip> m_Strips = new List<Strip>();
        readonly Dictionary<long, List<(int Strip, int Piece)>> m_Cells = new Dictionary<long, List<(int, int)>>();

        /// <summary>The pieces whose side slopes may reach a cell, for a bed graded last.</summary>
        readonly Dictionary<long, List<(int Strip, int Piece)>> m_SlopeCells = new Dictionary<long, List<(int, int)>>();

        // The lists of the cell looked up last.
        long m_LookedUp;
        bool m_Looked;
        List<(int Strip, int Piece)> m_Near, m_NearSlopes;

        /// <summary>How far beyond the other beds the slopes beside them hold too, metres; 0 for the beds alone.</summary>
        readonly float m_Slopes;

        /// <summary>
        /// For the road being graded; add the others with <see cref="Add"/>. With <paramref name="slopes"/>, for a bed graded
        /// when all the roads stand, its embankments and cuttings end at the slopes of the roads within that many metres,
        /// as if those were graded after it: else they would end in a cliff at the other road's kerb.
        /// </summary>
        public KeptBeds(Strip own, float slopes = 0f)
        {
            m_Own = own;
            m_Slopes = slopes;
        }

        public int Count => m_Strips.Count;

        /// <summary>The roads added, in order.</summary>
        public IReadOnlyList<Strip> Strips => m_Strips;

        /// <summary>Whether water stands at a place (east, north): the ground there is never raised, so a road's bed is no dam (#1238). Null to look at none.</summary>
        public Func<float, float, bool> Wet;

        public void Add(Strip strip)
        {
            if (strip?.X == null || strip.X.Length < 2) return;
            int index = m_Strips.Count;
            m_Looked = false;
            m_Strips.Add(strip);
            float reach = strip.HalfWidth + Margin;
            for (int k = 1; k < strip.X.Length; k++)
            {
                Put(m_Cells, strip, index, k, reach);
                if (m_Slopes > 0f && !strip.Deck) Put(m_SlopeCells, strip, index, k, reach + m_Slopes);
            }
        }

        static void Put(Dictionary<long, List<(int, int)>> cells, Strip strip, int index, int k, float reach)
        {
            int x0 = CellOf(Math.Min(strip.X[k - 1], strip.X[k]) - reach), x1 = CellOf(Math.Max(strip.X[k - 1], strip.X[k]) + reach);
            int z0 = CellOf(Math.Min(strip.Z[k - 1], strip.Z[k]) - reach), z1 = CellOf(Math.Max(strip.Z[k - 1], strip.Z[k]) + reach);
            for (int i = x0; i <= x1; i++)
            {
                for (int j = z0; j <= z1; j++)
                {
                    long key = KeyOf(i, j);
                    if (!cells.TryGetValue(key, out List<(int, int)> list)) cells[key] = list = new List<(int, int)>();
                    list.Add((index, k));
                }
            }
        }

        static long KeyOf(int i, int j) => ((long)i << 32) | (uint)j;

        static int CellOf(float v) => (int)Math.Floor(v / Cell);

        /// <summary>
        /// The height the ground at (x, z) gets, <paramref name="ground"/> being its height now, <paramref name="graded"/> what the
        /// road's grading would give it and <paramref name="distance"/> how far it is from that road's centre line (across it up to
        /// <see cref="Seam"/> past its ends, float.MaxValue further past them and on its structures).
        /// </summary>
        public float Height(float x, float z, float ground, float graded, float distance)
        {
            // A bed graded when all the roads stand leaves what lies past its ends alone: the next road's bed, or the ground under a bridge.
            if (m_Slopes > 0f && distance == float.MaxValue) return ground;
            graded = Beside(x, z, ground, graded, distance);
            return graded > ground && Wet != null && Wet(x, z) ? ground : graded;
        }

        float Beside(float x, float z, float ground, float graded, float distance)
        {
            // How far beyond its own kerb: negative on its own bed.
            float own = m_Own == null || distance == float.MaxValue ? float.MaxValue : distance - m_Own.HalfWidth;
            long cell = KeyOf(CellOf(x), CellOf(z));
            if (cell != m_LookedUp || !m_Looked)
            {
                // The next point asked of is mostly beside the last.
                m_Looked = true;
                m_LookedUp = cell;
                m_Near = m_Cells.TryGetValue(cell, out List<(int, int)> near) ? near : null;
                m_NearSlopes = m_SlopeCells.TryGetValue(cell, out List<(int, int)> slopes) ? slopes : null;
            }

            if (m_Near != null && !OnBeds(m_Near, x, z, ground, own, ref graded)) return ground;
            // Clear of its own bed no further up or down than the other roads' slopes, and never past the ground as it is.
            if (own > Margin + Sample && m_NearSlopes != null) graded = ToSlopes(m_NearSlopes, x, z, ground, graded);
            return graded;
        }

        /// <summary>False where the ground is another road's; lowers <paramref name="graded"/> to the decks over it.</summary>
        bool OnBeds(List<(int Strip, int Piece)> near, float x, float z, float ground, float own, ref float graded)
        {
            int ownRank = -1;
            foreach ((int index, int k) in near)
            {
                Strip s = m_Strips[index];
                float from = CorridorShape.Locate(x, z, s.X[k - 1], s.Z[k - 1], s.X[k], s.Z[k], k == 1, k == s.X.Length - 1, out float t, out float past, out float across);
                if (past > 0f && (s.Deck || past > Shelf || !(t <= 0f ? s.StructureAtStart : s.StructureAtEnd))) continue;
                if (past > 0f) from = across;
                if (from > s.HalfWidth + Margin) continue;
                if (!s.Deck)
                {
                    // On both beds the higher rank has it; otherwise the road whose bed the point lies further inside, or is
                    // nearer to, which is the same road whichever of the two is graded last. Where their heights differ the
                    // other road keeps the middle half of its bed whatever its rank (RankLevels).
                    float other = from - s.HalfWidth;
                    if (own <= 0f && other <= 0f)
                    {
                        bool apart = Math.Abs(s.Y[k - 1] + (s.Y[k] - s.Y[k - 1]) * t - graded) > RankLevels;
                        if (apart && s.FollowsGround != m_Own.FollowsGround)
                        {
                            // A road with heights of its own has it from one that follows the ground, which lies on whatever is graded.
                            if (m_Own.FollowsGround) return false;
                            continue;
                        }

                        if (ownRank < 0) ownRank = m_Own.RankAt(x, z);
                        int rank = s.RankAt(x, z);
                        if (ownRank != rank)
                        {
                            if (ownRank < rank)
                            {
                                if (!apart || own > -m_Own.HalfWidth * 0.5f) return false;
                            }
                            else if (apart && other <= -s.HalfWidth * 0.5f) return false;

                            continue;
                        }

                        // At different heights each has the side of its own centre line: a narrow road beside a wide one lay
                        // further inside the wide one's bed than its own almost up to its centre line, and was buried or stood in the air.
                        if (apart)
                        {
                            if (from < own + m_Own.HalfWidth - Tie) return false;
                            continue;
                        }
                    }

                    if (other < own - Tie) return false;
                    continue;
                }

                float deck = s.Y[k - 1] + (s.Y[k] - s.Y[k - 1]) * t;
                if (graded > deck && ground < deck + DeckUnder) graded = deck;
            }

            return true;
        }

        /// <summary>The graded height held to the slopes beside the other roads.</summary>
        float ToSlopes(List<(int Strip, int Piece)> slopes, float x, float z, float ground, float graded)
        {
            bool fill = graded > ground;
            foreach ((int index, int k) in slopes)
            {
                if (graded == ground) return ground;
                Strip s = m_Strips[index];
                // Only a road lower than the fill, or higher than the cutting, can hold it back: by the piece's box, then exactly.
                float off = Math.Max(Math.Max(Math.Min(s.X[k - 1], s.X[k]) - x, x - Math.Max(s.X[k - 1], s.X[k])),
                    Math.Max(Math.Min(s.Z[k - 1], s.Z[k]) - z, z - Math.Max(s.Z[k - 1], s.Z[k]))) - s.HalfWidth - Margin;
                float rise = Math.Max(0f, off) * CorridorShape.EmbankmentSlope;
                if (fill ? Math.Min(s.Y[k - 1], s.Y[k]) + rise > graded + 0.01f : Math.Max(s.Y[k - 1], s.Y[k]) - rise < graded - 0.01f) continue;
                float from = CorridorShape.Locate(x, z, s.X[k - 1], s.Z[k - 1], s.X[k], s.Z[k], k == 1, k == s.X.Length - 1, out float t, out float past, out float _);
                float beyond = from - s.HalfWidth - Margin;
                if (past > 0f || beyond <= 0f || beyond >= m_Slopes) continue;
                float level = s.Y[k - 1] + (s.Y[k] - s.Y[k - 1]) * t, slope = beyond * CorridorShape.EmbankmentSlope;
                graded = fill ? Math.Max(ground, Math.Min(graded, level + slope)) : Math.Min(ground, Math.Max(graded, level - slope));
            }

            return graded;
        }
    }
}
