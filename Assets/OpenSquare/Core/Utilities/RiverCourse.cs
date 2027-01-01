using System;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Core.Utilities
{
    /// <summary>
    /// Which way the water of the map's rivers goes, from their lines and not
    /// from their level (issue #1814): how many metres of river are left below
    /// a point before it reaches the sea, a lake or the map's edge. It falls
    /// all the way down a river however flat, and carries on from a tributary
    /// into the river it joins.
    /// </summary>
    public sealed class RiverCourse
    {
        /// <summary>How far beyond a river's nominal width a cell's middle may lie and still be the river, metres.</summary>
        public const float BankM = 48f;

        /// <summary>
        /// Furthest from its line that open water still belongs to a river,
        /// metres: many wide rivers on real maps have a line of a usual width
        /// and the water's outline beside it. Further out it is a lake or a bay.
        /// </summary>
        public const float WideM = 400f;

        readonly RiverFlow m_Flow;

        /// <summary>Metres of river left below each stretch's lower end.</summary>
        readonly double[] m_Below;

        public RiverCourse(RiverFlow flow)
        {
            m_Flow = flow ?? throw new ArgumentNullException(nameof(flow));
            m_Below = new double[flow.Count];
            for (int k = flow.UpstreamFirst.Count - 1; k >= 0; k--)
            {
                RiverReach r = flow.Reach(flow.UpstreamFirst[k]);
                if (r.Down < 0) continue;
                RiverReach down = flow.Reach(r.Down);
                Nearest(down, r.EndX, r.EndZ, out double distance, out double left, out _, out _, out _, out _);
                // Through a lake (issue #958) the river ends at the lake.
                if (distance <= Math.Max(RiverFlow.JoinM, down.Width)) m_Below[r.Index] = m_Below[down.Index] + left;
            }
        }

        /// <summary>
        /// The river a point belongs to, if any within <see cref="WideM"/>:
        /// the metres of river left below it and the nearest point of its
        /// line, with the way it runs there (<paramref name="wayX"/>,
        /// <paramref name="wayZ"/>, a unit vector). <paramref name="wide"/>: it lies beyond the river's nominal
        /// width, so it belongs only if the water between is unbroken. Points
        /// past a river's last end (the sea it runs into) belong to none.
        /// <paramref name="stretch"/>: its number in the river flow.
        /// </summary>
        public bool TryAt(float x, float z, out int stretch, out float metresLeft, out float lineX, out float lineZ, out float wayX, out float wayZ, out bool wide)
        {
            double best = double.MaxValue;
            float width = 0f;
            stretch = -1;
            metresLeft = lineX = lineZ = float.NaN;
            wayX = wayZ = 0f;
            wide = false;
            foreach (RiverReach r in m_Flow.Reaches)
            {
                float reach = r.Width * 0.5f + WideM;
                if (r.Dry || x < r.MinX - reach || x > r.MaxX + reach || z < r.MinZ - reach || z > r.MaxZ + reach) continue;
                Nearest(r, x, z, out double distance, out double left, out double atX, out double atZ, out double dirX, out double dirZ);
                double d = Math.Max(0d, distance - r.Width * 0.5f);
                if (d > WideM || d > best || (d == best && r.Width <= width)) continue;
                best = d;
                width = r.Width;
                stretch = r.Index;
                metresLeft = (float)(m_Below[r.Index] + left);
                lineX = (float)atX;
                lineZ = (float)atZ;
                wayX = (float)dirX;
                wayZ = (float)dirZ;
                wide = d > BankM;
            }

            return metresLeft > 0f;
        }

        /// <summary>
        /// Share of a stretch's dirt that is left once its water has mixed
        /// into the stretch it goes to: its flow over the flow there now. 1
        /// between stretches that do not follow one another.
        /// </summary>
        public float MixInto(int from, int to)
        {
            if (from == to || from < 0 || to < 0) return 1f;
            // A tributary's mouth may lie nearest the stretch just above the one it is taken to join.
            if (!Follows(from, to) && !Follows(to, m_Flow.Reach(from).Down)) return 1f;
            double least = SurfaceWaterPollution.MinDilutionM3PerS;
            return (float)Math.Min(1d, Math.Max(least, m_Flow.Reach(from).FlowM3s) / Math.Max(least, m_Flow.Reach(to).FlowM3s));
        }

        /// <summary>Whether a stretch's water goes to another, at most a few short stretches on that may have no cell of their own.</summary>
        bool Follows(int from, int to)
        {
            int down = m_Flow.Reach(from).Down;
            for (int k = 0; k < 4 && down >= 0 && down != to; k++) down = m_Flow.Reach(down).Down;
            return down >= 0 && down == to;
        }

        /// <summary>
        /// The point of the rivers' lines <paramref name="further"/> metres
        /// below one with <paramref name="metresLeft"/> left on a stretch, on
        /// into the stretches below; false past the river's end.
        /// </summary>
        public bool TryBelow(int stretch, float metresLeft, float further, out float x, out float z)
        {
            x = z = float.NaN;
            double left = (double)metresLeft - further;
            while (left >= 0d && stretch >= 0)
            {
                RiverReach r = m_Flow.Reach(stretch);
                double here = left - m_Below[stretch];
                if (here < 0d)
                {
                    stretch = r.Down;
                    continue;
                }

                for (int k = r.Xs.Length - 1; k >= 1; k--)
                {
                    double dx = r.Xs[k - 1] - (double)r.Xs[k], dz = r.Zs[k - 1] - (double)r.Zs[k], len = Math.Sqrt(dx * dx + dz * dz);
                    if (here > len && k > 1)
                    {
                        here -= len;
                        continue;
                    }

                    double t = len > 0d ? Math.Min(1d, here / len) : 0d;
                    x = (float)(r.Xs[k] + dx * t);
                    z = (float)(r.Zs[k] + dz * t);
                    return true;
                }

                return false;
            }

            return false;
        }

        /// <summary>How far a point is from a stretch's line, and how much of the stretch is left below the nearest point of it, and the way it runs there.</summary>
        static void Nearest(RiverReach r, double x, double z, out double distance, out double left, out double atX, out double atZ, out double dirX, out double dirZ)
        {
            double best = double.MaxValue, along = 0d, at = 0d;
            atX = r.Xs[0];
            atZ = r.Zs[0];
            dirX = dirZ = 0d;
            for (int k = 1; k < r.Xs.Length; k++)
            {
                double ax = r.Xs[k - 1], az = r.Zs[k - 1], dx = r.Xs[k] - ax, dz = r.Zs[k] - az, len = Math.Sqrt(dx * dx + dz * dz);
                double t = len > 0d ? Math.Max(0d, Math.Min(1d, ((x - ax) * dx + (z - az) * dz) / (len * len))) : 0d;
                double ex = ax + dx * t - x, ez = az + dz * t - z, d = ex * ex + ez * ez;
                if (d < best)
                {
                    best = d;
                    at = along + len * t;
                    atX = ax + dx * t;
                    atZ = az + dz * t;
                    if (len > 0d)
                    {
                        dirX = dx / len;
                        dirZ = dz / len;
                    }
                }

                along += len;
            }

            distance = Math.Sqrt(best);
            left = along - at;
        }
    }
}
