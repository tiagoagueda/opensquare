using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// The outline of a zone along a path of circles, each joined to the next (a dam's valley, issue #584), as straight
    /// pieces. Only the outside of it all is kept, so a path that turns back on itself has one plain outline and no
    /// crossing lines (#1780). Pure.
    /// </summary>
    public static class ZoneOutline
    {
        /// <summary>The longest piece, metres, and how deep inside the zone a piece must lie to be left out.</summary>
        const double PieceM = 30, InsideM = 0.5;

        public static List<(float ax, float az, float bx, float bz)> Of(IReadOnlyList<(float x, float z, float r)> circles)
        {
            var pieces = new List<(float ax, float az, float bx, float bz)>();
            for (int k = 0; k < circles.Count; k++)
            {
                (float x, float z, float r) c = circles[k];
                if (!(c.r > 0f)) continue;
                int sides = SameBefore(circles, k) ? 0 : Math.Max(24, (int)Math.Ceiling(2 * Math.PI * c.r / PieceM));
                for (int s = 0; s < sides; s++)
                {
                    double a = 2 * Math.PI * s / sides, b = 2 * Math.PI * (s + 1) / sides;
                    Add(c.x + Math.Cos(a) * c.r, c.z + Math.Sin(a) * c.r, c.x + Math.Cos(b) * c.r, c.z + Math.Sin(b) * c.r,
                        c.x + Math.Cos((a + b) / 2) * c.r, c.z + Math.Sin((a + b) / 2) * c.r);
                }

                if (k + 1 == circles.Count) continue;
                (float x, float z, float r) d = circles[k + 1];
                double dx = d.x - c.x, dz = d.z - c.z, length = Math.Sqrt(dx * dx + dz * dz);
                if (length < 1e-3) continue;
                int steps = Math.Max(1, (int)Math.Ceiling(length / PieceM));
                foreach (double side in new[] { 1d, -1d })
                {
                    double nx = -dz / length * side, nz = dx / length * side;
                    for (int s = 0; s < steps; s++)
                    {
                        double t0 = s / (double)steps, t1 = (s + 1) / (double)steps, r0 = c.r + (d.r - c.r) * t0, r1 = c.r + (d.r - c.r) * t1;
                        Add(c.x + dx * t0 + nx * r0, c.z + dz * t0 + nz * r0, c.x + dx * t1 + nx * r1, c.z + dz * t1 + nz * r1,
                            c.x + dx * (t0 + t1) / 2 + nx * (r0 + r1) / 2, c.z + dz * (t0 + t1) / 2 + nz * (r0 + r1) / 2);
                    }
                }
            }

            return pieces;

            // Kept when the middle of the true edge (of an arc, a little outside its straight piece) is not within the zone.
            void Add(double ax, double az, double bx, double bz, double mx, double mz)
            {
                if (!Inside(circles, mx, mz, InsideM)) pieces.Add(((float)ax, (float)az, (float)bx, (float)bz));
            }
        }

        static bool SameBefore(IReadOnlyList<(float x, float z, float r)> circles, int k)
        {
            for (int n = 0; n < k; n++)
            {
                if (circles[n].Equals(circles[k])) return true;
            }

            return false;
        }

        /// <summary>Whether a point lies in the zone, at least <paramref name="deep"/> metres from its edge.</summary>
        public static bool Inside(IReadOnlyList<(float x, float z, float r)> circles, double x, double z, double deep = 0)
        {
            for (int k = 0; k < circles.Count; k++)
            {
                (float x, float z, float r) a = circles[k], b = circles[Math.Min(k + 1, circles.Count - 1)];
                double dx = b.x - a.x, dz = b.z - a.z, len = dx * dx + dz * dz;
                double t = len > 0 ? Math.Max(0, Math.Min(1, ((x - a.x) * dx + (z - a.z) * dz) / len)) : 0;
                double px = x - (a.x + dx * t), pz = z - (a.z + dz * t), r = a.r + (b.r - a.r) * t - deep;
                if (r > 0 && px * px + pz * pz < r * r) return true;
            }

            return false;
        }
    }
}
