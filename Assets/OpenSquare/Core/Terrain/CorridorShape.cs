using System;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// The hillside over a tunnel's mouth that goes straight into it (#1763), on the ground plane. A road's grading holds the ground past
    /// its ends near its own level, which before such a mouth would cut the hill away over the tunnel: what lies past an end and
    /// in here is left as it is. The first metres behind the mouth are not in here, so that the ground's samples do not rise across the opening.
    /// </summary>
    public readonly struct HillOverMouth
    {
        /// <summary>It begins this far behind the mouth, over the length between two samples of a road's ground; and how far in and to each side it goes, further than a grading reaches, metres.</summary>
        public const float Begins = 2.5f, Reach = 75f;

        readonly float m_X, m_Z, m_InX, m_InZ;

        /// <param name="x">The middle of the mouth.</param>
        /// <param name="inX">The way into the tunnel, a unit vector.</param>
        public HillOverMouth(float x, float z, float inX, float inZ)
        {
            m_X = x;
            m_Z = z;
            m_InX = inX;
            m_InZ = inZ;
        }

        public bool Holds(float x, float z)
        {
            float dx = x - m_X, dz = z - m_Z, inside = dx * m_InX + dz * m_InZ;
            return inside >= Begins && inside <= Reach && Math.Abs(dx * m_InZ - dz * m_InX) <= Reach;
        }

        public static bool Holds(HillOverMouth[] hills, float x, float z)
        {
            if (hills == null) return false;
            foreach (HillOverMouth h in hills)
            {
                if (h.Holds(x, z)) return true;
            }

            return false;
        }
    }

    /// <summary>
    /// The cross-section a road's grading gives the ground (issues #129, #1207): flat across the road's bed at the
    /// level of its centre line, then 1:1.5 cuttings and embankments that only move the ground as far as they must.
    ///
    /// Past either end of a road's centre line the bed does not go on flat. Before #1207 the flat strip went round
    /// each end in a half-disc at the end's height: every piece of road flattened a round patch of the next piece's
    /// bed at its own end's level, so where the next piece climbs or falls away from the node, the road graded last
    /// left a round step in the other's bed (a lens of grass through the asphalt at the joint, or a round cut-out
    /// beside it). Now the ground past an end is only held within <see cref="EndGrade"/> of the end's level per metre
    /// (more beyond the kerbs, by the side slopes): the bed of any road leaving the node, never steeper than a road is
    /// built, lies inside that, so it is left alone, while ground standing well above or below the node still comes
    /// down or up to it. Free of Unity: tested in .NET (<c>CorridorShapeTests</c>).
    /// </summary>
    public static class CorridorShape
    {
        /// <summary>Cut and fill slopes beside a graded road: metres of height per metre sideways (1:1.5).</summary>
        public const float EmbankmentSlope = 1f / 1.5f;

        /// <summary>
        /// How far from its end's level, per metre past the end, a road's grading holds the ground (20 %): twice the
        /// steepest grade a road is built at on the ground (10 %), so the bed of any road leaving the same node is never touched.
        /// </summary>
        public const float EndGrade = 0.2f;

        /// <summary>
        /// How far the ground at a point may stand from the road's level and be left alone: 0 on the bed,
        /// growing by the side slopes beyond the kerbs and by <see cref="EndGrade"/> past an end.
        /// <paramref name="distance"/> is the point's distance from the centre line (from its end point past an
        /// end), <paramref name="across"/> its distance from the line through that end square to the road (the
        /// same as <paramref name="distance"/> beside the road), <paramref name="past"/> how far it lies beyond the
        /// end along the road (0 or less beside it).
        /// </summary>
        public static float Slack(float distance, float across, float past, float flatHalfWidth)
        {
            float slack = Math.Max(0f, distance - flatHalfWidth) * EmbankmentSlope;
            if (past > 0f)
            {
                // Never less than the round slope it replaces, so a corridor never reaches further than before.
                slack = Math.Max(slack, past * EndGrade + Math.Max(0f, across - flatHalfWidth) * EmbankmentSlope);
            }

            return slack;
        }

        /// <summary>Whether a point lies on the road's flat bed: within its half-width of the centre line and not past an end.</summary>
        public static bool OnBed(float distance, float past, float flatHalfWidth) => distance <= flatHalfWidth && !(past > 0f);

        /// <summary>
        /// The height a road's grading gives ground at <paramref name="ground"/>, <paramref name="level"/> being the
        /// road's height at the nearest point of its centre line: brought within <see cref="Slack"/> of the level;
        /// on a structure (a viaduct) only cut, to <paramref name="structureDepth"/> under the level.
        /// </summary>
        public static float Height(float ground, float level, float slack, bool structure, float structureDepth)
        {
            return structure
                ? Math.Min(ground, level - structureDepth + slack)
                : Math.Min(Math.Max(ground, level - slack), level + slack);
        }

        /// <summary>
        /// Whether ground stands as a road's grading left it past an end (#1763): cut down to the slope that rises from the end's
        /// <paramref name="level"/>. The distances are <see cref="Slack"/>'s; a sample's kink or two is let pass.
        /// </summary>
        public static bool CutPastEnd(float ground, float level, float across, float past, float flatHalfWidth)
        {
            const float Near = 0.4f;
            float distance = (float)Math.Sqrt(across * across + past * past);
            return Math.Abs(ground - level - Slack(distance, across, past, flatHalfWidth)) <= Near;
        }

        /// <summary>
        /// Where a point lies against the piece of centre line from (ax, az) to (bx, bz): its distance from the
        /// piece, the position along it (0 to 1), and, when <paramref name="first"/> or <paramref name="last"/>
        /// says the piece is an end of the road, how far past that end it lies (else 0) and its distance from the
        /// road's line there (<paramref name="across"/>).
        /// </summary>
        public static float Locate(float x, float z, float ax, float az, float bx, float bz, bool first, bool last,
            out float t, out float past, out float across)
        {
            float dx = bx - ax, dz = bz - az;
            float lengthSq = dx * dx + dz * dz;
            float raw = ((x - ax) * dx + (z - az) * dz) / Math.Max(lengthSq, 1e-6f);
            t = raw < 0f ? 0f : raw > 1f ? 1f : raw;
            float qx = ax + dx * t - x, qz = az + dz * t - z;
            float distance = (float)Math.Sqrt(qx * qx + qz * qz);
            past = 0f;
            across = distance;
            float length = (float)Math.Sqrt(lengthSq);
            if (length > 1e-3f && ((first && raw < 0f) || (last && raw > 1f)))
            {
                past = (raw < 0f ? -raw : raw - 1f) * length;
                across = Math.Abs((x - ax) * dz - (z - az) * dx) / length;
            }

            return distance;
        }
    }
}
