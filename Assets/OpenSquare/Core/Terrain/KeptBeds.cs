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
    /// then a carriageway before a slip road), and between equals each has its own side. Ground is never raised above
    /// another road's deck. Free of Unity: tested in .NET (<c>KeptBedsTests</c>).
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

            /// <summary>What it counts for at a point where two beds lie over each other: the higher has the ground.</summary>
            public int RankAt(float x, float z)
            {
                int n = X.Length - 1;
                bool near = (StructureAtStart && Near(x, z, 0)) || (StructureAtEnd && Near(x, z, n));
                return (near ? 2 : 0) + (Link ? 0 : 1);
            }

            bool Near(float x, float z, int i)
            {
                float dx = X[i] - x, dz = Z[i] - z;
                return dx * dx + dz * dz <= AbutmentReach * AbutmentReach;
            }
        }

        readonly Strip m_Own;
        readonly List<Strip> m_Strips = new List<Strip>();
        readonly Dictionary<(int, int), List<(int Strip, int Piece)>> m_Cells = new Dictionary<(int, int), List<(int, int)>>();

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

        /// <summary>Whether water stands at a place (east, north): the ground there is never raised, so a road's bed is no dam (#1238). Null to look at none.</summary>
        public Func<float, float, bool> Wet;

        public void Add(Strip strip)
        {
            if (strip?.X == null || strip.X.Length < 2) return;
            int index = m_Strips.Count;
            m_Strips.Add(strip);
            float reach = strip.HalfWidth + Margin + (strip.Deck ? 0f : m_Slopes);
            for (int k = 1; k < strip.X.Length; k++)
            {
                int x0 = CellOf(Math.Min(strip.X[k - 1], strip.X[k]) - reach), x1 = CellOf(Math.Max(strip.X[k - 1], strip.X[k]) + reach);
                int z0 = CellOf(Math.Min(strip.Z[k - 1], strip.Z[k]) - reach), z1 = CellOf(Math.Max(strip.Z[k - 1], strip.Z[k]) + reach);
                for (int i = x0; i <= x1; i++)
                {
                    for (int j = z0; j <= z1; j++)
                    {
                        if (!m_Cells.TryGetValue((i, j), out List<(int, int)> list)) m_Cells[(i, j)] = list = new List<(int, int)>();
                        list.Add((index, k));
                    }
                }
            }
        }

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
            if (!m_Cells.TryGetValue((CellOf(x), CellOf(z)), out List<(int Strip, int Piece)> near)) return graded;
            // How far beyond its own kerb: negative on its own bed.
            float own = m_Own == null || distance == float.MaxValue ? float.MaxValue : distance - m_Own.HalfWidth;
            int ownRank = -1;
            float least = float.MinValue, most = float.MaxValue;
            foreach ((int index, int k) in near)
            {
                Strip s = m_Strips[index];
                float from = CorridorShape.Locate(x, z, s.X[k - 1], s.Z[k - 1], s.X[k], s.Z[k], k == 1, k == s.X.Length - 1, out float t, out float past, out float across);
                if (past > 0f && (s.Deck || past > Shelf || !(t <= 0f ? s.StructureAtStart : s.StructureAtEnd))) continue;
                if (past > 0f) from = across;
                float beyond = from - s.HalfWidth - Margin;
                if (beyond > 0f)
                {
                    if (beyond >= m_Slopes || s.Deck || past > 0f) continue;
                    float level = s.Y[k - 1] + (s.Y[k] - s.Y[k - 1]) * t, slope = beyond * CorridorShape.EmbankmentSlope;
                    most = Math.Min(most, level + slope);
                    least = Math.Max(least, level - slope);
                    continue;
                }

                if (!s.Deck)
                {
                    // On both beds the higher rank has it; otherwise the road whose bed the point lies further inside, or is
                    // nearer to, which is the same road whichever of the two is graded last.
                    float other = from - s.HalfWidth;
                    if (own <= 0f && other <= 0f)
                    {
                        if (ownRank < 0) ownRank = m_Own.RankAt(x, z);
                        int rank = s.RankAt(x, z);
                        if (ownRank != rank)
                        {
                            if (ownRank < rank) return ground;
                            continue;
                        }
                    }

                    if (other < own - Tie) return ground;
                    continue;
                }

                float deck = s.Y[k - 1] + (s.Y[k] - s.Y[k - 1]) * t;
                if (graded > deck && ground < deck + DeckUnder) graded = deck;
            }

            // Clear of its own bed no further up or down than the other roads' slopes, and never past the ground as it is.
            if (own > Margin + Sample)
            {
                if (graded > ground) graded = Math.Max(ground, Math.Min(graded, most));
                else if (graded < ground) graded = Math.Min(ground, Math.Max(graded, least));
            }

            return graded;
        }
    }
}
