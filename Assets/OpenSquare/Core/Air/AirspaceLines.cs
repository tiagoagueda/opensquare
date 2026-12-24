using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The airspace overlay's shapes (<see cref="AtcAirspace.Overlay"/>) as what
    /// the map mode draws (issue #1447): the lines of each shape's edge, and which
    /// shapes hold the air over a point, for mouse-over. Plain geometry.
    /// </summary>
    public static class AirspaceLines
    {
        /// <summary>The edge of a shape: a closed outline, or both sides and the ends of a widened path.</summary>
        public static List<PlacingLine> EdgeOf(AirspaceShape s)
        {
            var lines = new List<PlacingLine>();
            int n = s.Points.Count;
            if (n < 2) return lines;
            if (!(s.HalfWidthM > 0f))
            {
                for (int i = 0; i < n; i++) Add(lines, s.Points[i], s.Points[(i + 1) % n]);
                return lines;
            }

            (float x, float z) lastLeft = default, lastRight = default;
            for (int i = 0; i < n; i++)
            {
                (float x, float z) p = s.Points[i], before = s.Points[Math.Max(0, i - 1)], after = s.Points[Math.Min(n - 1, i + 1)];
                double dx = after.x - before.x, dz = after.z - before.z, l = Math.Sqrt(dx * dx + dz * dz);
                if (l < 1e-3) continue;
                float ox = (float)(dz / l * s.HalfWidthM), oz = (float)(-dx / l * s.HalfWidthM);
                (float x, float z) left = (p.x - ox, p.z - oz), right = (p.x + ox, p.z + oz);
                if (lines.Count == 0 && lastLeft == default && lastRight == default) Add(lines, left, right);
                else
                {
                    Add(lines, lastLeft, left);
                    Add(lines, lastRight, right);
                }

                lastLeft = left;
                lastRight = right;
            }

            Add(lines, lastLeft, lastRight);
            return lines;
        }

        /// <summary>The length of a ribbon's pieces that follow the ground, metres, when there is little to draw.</summary>
        public const float FinestStepM = 8f;

        /// <summary>
        /// How long the pieces of lines drawn over the ground are, metres: <see cref="FinestStepM"/>, or longer so that
        /// lines of <paramref name="totalM"/> together take about <paramref name="pieces"/> at most. Zones tens of kilometres
        /// across would else be hundreds of thousands of pieces.
        /// </summary>
        public static float StepFor(double totalM, int pieces) => (float)Math.Max(FinestStepM, totalM / Math.Max(1, pieces));

        /// <summary>How much higher lines in pieces of that length are drawn, metres, so the ground between their ends hides less of them.</summary>
        public static float LiftFor(float stepM) => Math.Min(10f, Math.Max(0f, stepM - FinestStepM) * 0.05f);

        static void Add(List<PlacingLine> into, (float x, float z) a, (float x, float z) b) => into.Add(new PlacingLine(a.x, a.z, b.x, b.z));

        /// <summary>Whether a shape holds the air over a point.</summary>
        public static bool Covers(AirspaceShape s, float x, float z)
        {
            int n = s.Points.Count;
            if (s.HalfWidthM > 0f)
            {
                double reach = s.HalfWidthM * (double)s.HalfWidthM;
                for (int i = 0; i + 1 < n; i++)
                {
                    (float ax, float az) = s.Points[i];
                    double dx = s.Points[i + 1].x - ax, dz = s.Points[i + 1].z - az, l2 = dx * dx + dz * dz;
                    double t = l2 > 0 ? Math.Max(0, Math.Min(1, ((x - ax) * dx + (z - az) * dz) / l2)) : 0;
                    double ox = ax + dx * t - x, oz = az + dz * t - z;
                    if (ox * ox + oz * oz <= reach) return true;
                }

                return false;
            }

            bool inside = false;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                (float ax, float az) = s.Points[i];
                (float bx, float bz) = s.Points[j];
                if (az > z != bz > z && x < (bx - ax) * (double)(z - az) / (bz - az) + ax) inside = !inside;
            }

            return inside;
        }

        /// <summary>
        /// What holds the air over a point, one of each kind (and of each restriction):
        /// restricted areas first, then control zones, then terminal areas; of two alike the lower floor.
        /// </summary>
        public static List<AirspaceShape> At(IReadOnlyList<AirspaceShape> shapes, float x, float z)
        {
            var found = new List<AirspaceShape>();
            foreach (AirspaceShape s in shapes)
            {
                if (!Covers(s, x, z)) continue;
                int same = found.FindIndex(f => f.Kind == s.Kind && f.Restriction == s.Restriction);
                if (same < 0) found.Add(s);
                else if (s.FloorM < found[same].FloorM) found[same] = s;
            }

            int Rank(AirspaceShape s) => s.Kind == AirspaceShapeKind.Restricted ? (int)s.Restriction : s.Kind == AirspaceShapeKind.ControlZone ? 10 : 11;
            found.Sort((p, q) => Rank(p).CompareTo(Rank(q)));
            return found;
        }
    }
}
