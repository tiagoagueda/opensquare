using System;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Core.Utilities
{
    /// <summary>
    /// The head a small hydro plant without a dam works across (issue #1813):
    /// what the river really falls over the stretch its water is led past,
    /// and the low weir that turns the water into the headrace.
    /// </summary>
    public static class RiverFall
    {
        /// <summary>How far upstream the plant takes its water in, along the river, metres. A choice of the game: a short headrace.</summary>
        public const double HeadraceM = 1_000d;

        /// <summary>
        /// Height of the plant's own weir, metres: the low end of the 2 to 30 m
        /// that the ESHA "Guide on How to Develop a Small Hydropower Plant"
        /// (2004) calls low head.
        /// </summary>
        public const double WeirM = 2d;

        /// <summary>A line that ends this near another's start carries on as the same river, metres.</summary>
        const double JoinM = 100d;

        /// <summary>The head at a point on a stretch: the river's fall down to it and the weir, metres.</summary>
        public static double HeadM(RiverFlow flow, int reach, float x, float z, Func<float, float, float> levelAt) =>
            WeirM + FallM(flow, reach, x, z, HeadraceM, levelAt);

        /// <summary>
        /// How much the river falls to the point of a stretch nearest
        /// (<paramref name="x"/>, <paramref name="z"/>) over the
        /// <paramref name="lengthM"/> above it, metres (less far where the
        /// river starts or enters the map nearer). <paramref name="levelAt"/>
        /// gives the water's or the bed's level at a point. Never below 0.
        /// </summary>
        public static double FallM(RiverFlow flow, int reach, float x, float z, double lengthM, Func<float, float, float> levelAt)
        {
            if (flow == null || levelAt == null || reach < 0 || reach >= flow.Count || !(lengthM > 0d)) return 0d;
            RiverReach r = flow.Reach(reach);
            Nearest(r, x, z, out int piece, out double atX, out double atZ);
            double low = levelAt((float)atX, (float)atZ);

            double left = lengthM, px = atX, pz = atZ;
            for (int guard = 0; guard <= flow.Count; guard++)
            {
                for (int p = piece; p >= 0; p--)
                {
                    double dx = r.Xs[p] - px, dz = r.Zs[p] - pz, length = Math.Sqrt(dx * dx + dz * dz);
                    if (length >= left)
                    {
                        px += dx * left / length;
                        pz += dz * left / length;
                        left = 0d;
                        break;
                    }

                    left -= length;
                    px = r.Xs[p];
                    pz = r.Zs[p];
                }

                if (left <= 0d) break;
                int above = Above(flow, r);
                if (above < 0) break;
                r = flow.Reach(above);
                piece = r.Xs.Length - 1;
            }

            double high = levelAt((float)px, (float)pz);
            double fall = high - low;
            return double.IsNaN(fall) ? 0d : Math.Max(0d, fall);
        }

        /// <summary>The nearest point of a stretch and the start of the piece it is on.</summary>
        static void Nearest(RiverReach r, float x, float z, out int piece, out double atX, out double atZ)
        {
            piece = 0;
            atX = r.Xs[0];
            atZ = r.Zs[0];
            double best = double.MaxValue;
            for (int k = 1; k < r.Xs.Length; k++)
            {
                double ax = r.Xs[k - 1], az = r.Zs[k - 1], dx = r.Xs[k] - ax, dz = r.Zs[k] - az, len = dx * dx + dz * dz;
                double t = len > 0d ? Math.Max(0d, Math.Min(1d, ((x - ax) * dx + (z - az) * dz) / len)) : 0d;
                double cx = ax + dx * t, cz = az + dz * t, d = (cx - x) * (cx - x) + (cz - z) * (cz - z);
                if (d >= best) continue;
                best = d;
                piece = k - 1;
                atX = cx;
                atZ = cz;
            }
        }

        /// <summary>The stretch the river comes from: the one before it on its line, else the widest that ends where it starts; -1 for none.</summary>
        static int Above(RiverFlow flow, RiverReach r)
        {
            int best = -1;
            foreach (RiverReach o in flow.Reaches)
            {
                if (o.Down != r.Index || o.Index == r.Index) continue;
                if (o.Line == r.Line) return o.Index;
                double dx = o.Xs[o.Xs.Length - 1] - r.Xs[0], dz = o.Zs[o.Zs.Length - 1] - r.Zs[0];
                if (dx * dx + dz * dz > JoinM * JoinM) continue;
                if (best < 0 || o.Width > flow.Reach(best).Width) best = o.Index;
            }

            return best;
        }
    }
}
