using System.Collections.Generic;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// Cuts a model's triangles at the map's edge (issue #1110): a real structure
    /// longer than the map, the Ponte 25 de Abril's approach viaduct on a map
    /// 500 m across, is drawn only as far as the map goes, its deck and piers cut
    /// straight along the edge, as its decks are built (<see cref="LandmarkMapFit"/>).
    /// Each vertex is a row of floats whose first two are its place across the
    /// map (x, z, metres); the rest (its own position, normal, texture
    /// coordinates) are carried along and taken in proportion where a triangle
    /// is cut. Free of Unity.
    /// </summary>
    public static class MapEdgeClip
    {
        /// <summary>Where a model lies against the rectangle: all inside, all outside, or across its edge.</summary>
        public enum Fit
        {
            Inside,
            Outside,
            Across,
        }

        /// <summary>
        /// Where bounds from (<paramref name="lowX"/>, <paramref name="lowZ"/>) to (<paramref name="highX"/>, <paramref name="highZ"/>)
        /// lie against the rectangle (<paramref name="minX"/>, <paramref name="minZ"/>) to (<paramref name="maxX"/>, <paramref name="maxZ"/>).
        /// </summary>
        public static Fit FitOf(double lowX, double lowZ, double highX, double highZ, double minX, double minZ, double maxX, double maxZ)
        {
            if (lowX >= minX && highX <= maxX && lowZ >= minZ && highZ <= maxZ) return Fit.Inside;
            if (highX <= minX || lowX >= maxX || highZ <= minZ || lowZ >= maxZ) return Fit.Outside;
            return Fit.Across;
        }

        /// <summary>
        /// The parts of <paramref name="triangles"/> (indices into <paramref name="vertices"/>, three a triangle)
        /// inside the rectangle, added to <paramref name="outVertices"/> and <paramref name="outTriangles"/>: a
        /// triangle inside is kept as it is, one outside left out, one across the edge cut along it into a fan of
        /// smaller ones, keeping its winding. Vertices are added as they are used, so the result holds only what is drawn.
        /// </summary>
        public static void Clip(IReadOnlyList<float[]> vertices, IReadOnlyList<int> triangles, double minX, double minZ, double maxX, double maxZ,
            List<float[]> outVertices, List<int> outTriangles)
        {
            var kept = new Dictionary<int, int>();
            var polygon = new List<float[]>(9);
            var next = new List<float[]>(9);
            for (int t = 0; t + 2 < triangles.Count; t += 3)
            {
                int ia = triangles[t], ib = triangles[t + 1], ic = triangles[t + 2];
                float[] a = vertices[ia], b = vertices[ib], c = vertices[ic];
                bool inA = Inside(a, minX, minZ, maxX, maxZ), inB = Inside(b, minX, minZ, maxX, maxZ), inC = Inside(c, minX, minZ, maxX, maxZ);
                if (inA && inB && inC)
                {
                    outTriangles.Add(Keep(ia));
                    outTriangles.Add(Keep(ib));
                    outTriangles.Add(Keep(ic));
                    continue;
                }

                polygon.Clear();
                polygon.Add(a);
                polygon.Add(b);
                polygon.Add(c);
                ClipAgainst(polygon, next, 0, minX, +1);
                ClipAgainst(polygon, next, 0, maxX, -1);
                ClipAgainst(polygon, next, 1, minZ, +1);
                ClipAgainst(polygon, next, 1, maxZ, -1);
                if (polygon.Count < 3) continue;
                int first = outVertices.Count;
                outVertices.AddRange(polygon);
                for (int k = 1; k + 1 < polygon.Count; k++)
                {
                    outTriangles.Add(first);
                    outTriangles.Add(first + k);
                    outTriangles.Add(first + k + 1);
                }
            }

            int Keep(int index)
            {
                if (kept.TryGetValue(index, out int at)) return at;
                at = outVertices.Count;
                outVertices.Add(vertices[index]);
                kept[index] = at;
                return at;
            }
        }

        static bool Inside(float[] v, double minX, double minZ, double maxX, double maxZ) =>
            v[0] >= minX && v[0] <= maxX && v[1] >= minZ && v[1] <= maxZ;

        /// <summary>Sutherland–Hodgman against one side: keeps where <paramref name="sign"/> × (v[axis] − bound) ≥ 0.</summary>
        static void ClipAgainst(List<float[]> polygon, List<float[]> scratch, int axis, double bound, int sign)
        {
            if (polygon.Count == 0) return;
            scratch.Clear();
            for (int i = 0; i < polygon.Count; i++)
            {
                float[] p = polygon[i], q = polygon[(i + 1) % polygon.Count];
                double dp = sign * (p[axis] - bound), dq = sign * (q[axis] - bound);
                if (dp >= 0) scratch.Add(p);
                if ((dp >= 0) != (dq >= 0)) scratch.Add(Lerp(p, q, dp / (dp - dq), axis, (float)bound));
            }

            polygon.Clear();
            polygon.AddRange(scratch);
        }

        static float[] Lerp(float[] p, float[] q, double t, int axis, float bound)
        {
            var r = new float[p.Length];
            for (int i = 0; i < r.Length; i++) r[i] = (float)(p[i] + (q[i] - p[i]) * t);
            r[axis] = bound; // exactly on the edge, so neighbouring cut triangles meet
            return r;
        }
    }
}
