using System;

namespace OpenSquare.Core.Rendering
{
    /// <summary>
    /// What is left of a road's strips to draw where its pieces are very short or bend tighter than they
    /// are wide (issue #1202). On the 78 km motorway import, merged motorway carriageways 30 m wide
    /// turned on radii of 9 to 12 m, and short pieces between close junctions were trimmed by more
    /// than their length:
    /// <list type="bullet">
    /// <item>A strip's edge further in than the bend's centre ran backwards, and its slices folded over
    /// into slivers. Here an edge stops at the centre of the bend at each point (<see cref="InnerLimits"/>),
    /// so the inside of a too-tight bend closes up into a fan instead.</item>
    /// <item>A piece whose two junctions' trims meet or pass each other has nothing left between them
    /// (<see cref="Drawn"/>); its part of the curve was drawn running backwards past its own ends.</item>
    /// <item>A point that is not a number would leave its whole chunk of roads without bounds, and
    /// so undrawn (<see cref="Finite"/>).</item>
    /// </list>
    /// Free of Unity: the road mesh builder calls it; tested in .NET (<c>RoadStripShapeTests</c>).
    /// </summary>
    public static class RoadStripShape
    {
        /// <summary>The least that must be left of a piece between its trims, as a share of its curve, for it to be drawn.</summary>
        public const float LeastShare = 1e-4f;

        /// <summary>Whether a piece trimmed to <paramref name="startT"/>..<paramref name="endT"/> of its curve has anything left to draw.</summary>
        public static bool Drawn(float startT, float endT) => !float.IsNaN(startT) && !float.IsNaN(endT) && endT - startT > LeastShare;

        /// <summary>Whether all three are numbers, and not infinite.</summary>
        public static bool Finite(float x, float y, float z) => IsFinite(x) && IsFinite(y) && IsFinite(z);

        static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        /// <summary>
        /// How far right a slice turns from one point to the next, radians: positive to the right, from
        /// the right-hand unit vectors (<paramref name="ax"/>, <paramref name="az"/>) and (<paramref name="bx"/>, <paramref name="bz"/>) on X/Z.
        /// </summary>
        public static float TurnRight(float ax, float az, float bx, float bz) =>
            -(float)Math.Atan2(ax * bz - az * bx, ax * bx + az * bz);

        /// <summary>
        /// For points along a centre line (X/Z, <paramref name="count"/> of them) and their right-hand unit
        /// vectors, the furthest a strip's edge may lie to the right of each (<paramref name="right"/>) and
        /// to the left (<paramref name="left"/>, a distance): the radius of the tighter slice beside it on
        /// the inside of its bend, so no slice folds over. <see cref="float.PositiveInfinity"/> where
        /// it is straight or bends the other way.
        /// </summary>
        public static void InnerLimits(float[] px, float[] pz, float[] rx, float[] rz, int count, float[] right, float[] left)
        {
            for (int i = 0; i < count; i++)
            {
                right[i] = float.PositiveInfinity;
                left[i] = float.PositiveInfinity;
            }

            for (int i = 1; i < count; i++)
            {
                float turn = TurnRight(rx[i - 1], rz[i - 1], rx[i], rz[i]);
                if (!(Math.Abs(turn) > 1e-6f))
                {
                    continue;
                }

                float dx = px[i] - px[i - 1], dz = pz[i] - pz[i - 1];
                float radius = (float)Math.Sqrt(dx * dx + dz * dz) / Math.Abs(turn);
                float[] side = turn > 0f ? right : left;
                side[i - 1] = Math.Min(side[i - 1], radius);
                side[i] = Math.Min(side[i], radius);
            }
        }

        /// <summary>An offset to the right kept within the limits <see cref="InnerLimits"/> gives for its point.</summary>
        public static float Fit(float offset, float right, float left) =>
            offset > right ? right : offset < -left ? -left : offset;
    }
}
