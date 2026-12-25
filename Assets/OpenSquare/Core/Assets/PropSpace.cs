using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Assets
{
    /// <summary>What stands where a hand-placed asset would (issue #841).</summary>
    public enum PropBlock : byte
    {
        None,

        /// <summary>The carriageway of a road, or the track of a railway or tramway.</summary>
        Road,

        /// <summary>The paved area of a junction.</summary>
        Junction,

        /// <summary>A building, including a placed landmark.</summary>
        Building,

        /// <summary>A service, transport or utility facility.</summary>
        Facility,
    }

    /// <summary>
    /// Where a prop, a tree or another hand-placed asset may stand (issue #841): not on a
    /// carriageway, a track, a junction, a building or a facility. Pavements and verges
    /// stay free, so street trees and lamps work. Unity-free plane geometry: the world's
    /// roads and buildings are put in as convex shapes (<see cref="AddStrip"/>,
    /// <see cref="AddPolygon"/>, <see cref="AddRect"/>), and <see cref="Blocking"/> asks
    /// what a footprint overlaps. Positions are map x and z in metres; headings are
    /// degrees clockwise from north, as everywhere else.
    /// </summary>
    public sealed class PropObstacles
    {
        /// <summary>Overlap smaller than this is touching, not standing on (as <c>Rect2.Overlap</c>), metres.</summary>
        public const float Tolerance = 0.05f;

        /// <summary>Longest stretch of a road one shape covers, metres: a bend is cut into pieces this long.</summary>
        public const float StripStep = 3f;

        struct Shape
        {
            public PropBlock Kind;
            public float MinX, MinZ, MaxX, MaxZ;
            public float[] Points; // x0, z0, x1, z1, ...
        }

        readonly List<Shape> m_Shapes = new List<Shape>();

        public int Count => m_Shapes.Count;

        /// <summary>
        /// A band along a polyline: from <paramref name="left"/> to <paramref name="right"/> metres from it,
        /// positive to the right looking along it (the carriageway's edges, <c>CrossSection.CarriagewayEdges</c>).
        /// </summary>
        public void AddStrip(IReadOnlyList<float> xz, float left, float right, PropBlock kind)
        {
            if (xz == null || xz.Count < 4 || right <= left) return;
            for (int i = 0; i + 3 < xz.Count; i += 2)
            {
                float ax = xz[i], az = xz[i + 1], bx = xz[i + 2], bz = xz[i + 3];
                float dx = bx - ax, dz = bz - az;
                float len = (float)Math.Sqrt(dx * dx + dz * dz);
                if (len < 1e-4f) continue;
                // Right of the direction of travel on the ground plane: (dz, -dx).
                float rx = dz / len, rz = -dx / len;
                Add(kind, ax + rx * left, az + rz * left, ax + rx * right, az + rz * right,
                    bx + rx * right, bz + rz * right, bx + rx * left, bz + rz * left);
            }
        }

        /// <summary>A filled polygon, cut into triangles round its middle: fit for a junction's outline.</summary>
        public void AddPolygon(IReadOnlyList<float> xz, PropBlock kind)
        {
            if (xz == null || xz.Count < 6) return;
            int n = xz.Count / 2;
            float cx = 0f, cz = 0f;
            for (int i = 0; i < n; i++)
            {
                cx += xz[i * 2];
                cz += xz[i * 2 + 1];
            }

            cx /= n;
            cz /= n;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                AddPoints(kind, new[] { cx, cz, xz[i * 2], xz[i * 2 + 1], xz[j * 2], xz[j * 2 + 1] });
            }
        }

        /// <summary>An oriented rectangle: its centre, its heading and half its size across and along it.</summary>
        public void AddRect(float x, float z, float yawDegrees, float halfAcross, float halfAlong, PropBlock kind) =>
            AddPoints(kind, Rectangle(x, z, yawDegrees, halfAcross, halfAlong));

        /// <summary>What a footprint of the given heading and half size stands on, or <see cref="PropBlock.None"/>.</summary>
        public PropBlock Blocking(float x, float z, float yawDegrees, float halfAcross, float halfAlong)
        {
            float[] foot = Rectangle(x, z, yawDegrees, halfAcross, halfAlong);
            Bounds(foot, out float minX, out float minZ, out float maxX, out float maxZ);
            for (int i = 0; i < m_Shapes.Count; i++)
            {
                Shape s = m_Shapes[i];
                if (s.MaxX < minX || s.MinX > maxX || s.MaxZ < minZ || s.MinZ > maxZ) continue;
                if (Overlap(foot, s.Points)) return s.Kind;
            }

            return PropBlock.None;
        }

        /// <summary>How far a point lies from the nearest thing that stands, metres; 0 on one, <paramref name="most"/> when none is nearer.</summary>
        public float Distance(float x, float z, float most)
        {
            double nearest = most;
            for (int i = 0; i < m_Shapes.Count; i++)
            {
                Shape s = m_Shapes[i];
                if (s.MaxX < x - nearest || s.MinX > x + nearest || s.MaxZ < z - nearest || s.MinZ > z + nearest) continue;
                bool inside = false;
                float[] p = s.Points;
                for (int a = 0, b = p.Length - 2; a < p.Length; b = a, a += 2)
                {
                    double ax = p[b], az = p[b + 1], bx = p[a], bz = p[a + 1];
                    if (bz > z != az > z && x < (ax - bx) * (z - bz) / (az - bz) + bx) inside = !inside;
                    double lx = bx - ax, lz = bz - az, len = lx * lx + lz * lz;
                    double t = len > 0 ? Math.Max(0, Math.Min(1, ((x - ax) * lx + (z - az) * lz) / len)) : 0;
                    double ox = ax + lx * t - x, oz = az + lz * t - z;
                    nearest = Math.Min(nearest, Math.Sqrt(ox * ox + oz * oz));
                }

                if (inside) return 0f;
            }

            return (float)nearest;
        }

        /// <summary>
        /// Half the footprint a hand-placed asset stands on, across and along its heading, metres. A tall
        /// prop (a tree, a lamp column) stands on its foot, not its crown: the foot it declares underground,
        /// at most 1 m each way (a trunk). Anything lower stands on its whole width and depth.
        /// </summary>
        public static (float across, float along) Foot(AssetDefinition d)
        {
            const float TallFrom = 4f, MaxTrunk = 1.0f, DefaultTrunk = 0.3f;
            float across = (float)Math.Max(d.WidthMetres, 0.0) * 0.5f, along = (float)Math.Max(d.DepthMetres, 0.0) * 0.5f;
            if (d.Type == BuildingType.Prop && d.HeightMetres >= TallFrom)
            {
                float fx = 0f, fz = 0f;
                foreach ((double X, double Z) p in d.UndergroundFootprint)
                {
                    fx = Math.Max(fx, (float)Math.Abs(p.X));
                    fz = Math.Max(fz, (float)Math.Abs(p.Z));
                }

                across = fx > 0f ? Math.Min(fx, MaxTrunk) : DefaultTrunk;
                along = fz > 0f ? Math.Min(fz, MaxTrunk) : DefaultTrunk;
            }

            return (Math.Max(across, 0.1f), Math.Max(along, 0.1f));
        }

        void Add(PropBlock kind, float x0, float z0, float x1, float z1, float x2, float z2, float x3, float z3) =>
            AddPoints(kind, new[] { x0, z0, x1, z1, x2, z2, x3, z3 });

        void AddPoints(PropBlock kind, float[] points)
        {
            Bounds(points, out float minX, out float minZ, out float maxX, out float maxZ);
            m_Shapes.Add(new Shape { Kind = kind, Points = points, MinX = minX, MinZ = minZ, MaxX = maxX, MaxZ = maxZ });
        }

        static float[] Rectangle(float x, float z, float yawDegrees, float halfAcross, float halfAlong)
        {
            double yaw = yawDegrees * Math.PI / 180.0;
            float fx = (float)Math.Sin(yaw), fz = (float)Math.Cos(yaw); // forward
            float rx = fz, rz = -fx;                                      // right
            return new[]
            {
                x - rx * halfAcross - fx * halfAlong, z - rz * halfAcross - fz * halfAlong,
                x + rx * halfAcross - fx * halfAlong, z + rz * halfAcross - fz * halfAlong,
                x + rx * halfAcross + fx * halfAlong, z + rz * halfAcross + fz * halfAlong,
                x - rx * halfAcross + fx * halfAlong, z - rz * halfAcross + fz * halfAlong,
            };
        }

        static void Bounds(float[] p, out float minX, out float minZ, out float maxX, out float maxZ)
        {
            minX = minZ = float.MaxValue;
            maxX = maxZ = float.MinValue;
            for (int i = 0; i + 1 < p.Length; i += 2)
            {
                minX = Math.Min(minX, p[i]);
                maxX = Math.Max(maxX, p[i]);
                minZ = Math.Min(minZ, p[i + 1]);
                maxZ = Math.Max(maxZ, p[i + 1]);
            }
        }

        /// <summary>Whether two convex polygons overlap by more than <see cref="Tolerance"/> (separating axis test).</summary>
        static bool Overlap(float[] a, float[] b) => !SeparatedBy(a, b) && !SeparatedBy(b, a);

        static bool SeparatedBy(float[] a, float[] b)
        {
            int n = a.Length / 2;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                float ex = a[j * 2] - a[i * 2], ez = a[j * 2 + 1] - a[i * 2 + 1];
                float len = (float)Math.Sqrt(ex * ex + ez * ez);
                if (len < 1e-6f) continue;
                float ax = ez / len, az = -ex / len;
                Project(a, ax, az, out float aMin, out float aMax);
                Project(b, ax, az, out float bMin, out float bMax);
                if (aMax - bMin <= Tolerance || bMax - aMin <= Tolerance) return true;
            }

            return false;
        }

        static void Project(float[] p, float ax, float az, out float min, out float max)
        {
            min = float.MaxValue;
            max = float.MinValue;
            for (int i = 0; i + 1 < p.Length; i += 2)
            {
                float d = p[i] * ax + p[i + 1] * az;
                min = Math.Min(min, d);
                max = Math.Max(max, d);
            }
        }
    }
}
