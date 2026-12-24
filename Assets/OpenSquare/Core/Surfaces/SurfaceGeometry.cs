using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace OpenSquare.Core.Surfaces
{
    /// <summary>Plane geometry of the surface layer: polygons and lines on the map (x, z), metres. Unity-free.</summary>
    public static class SurfaceGeometry
    {
        /// <summary>Twice the signed area of the triangle a, b, c: positive when they turn anticlockwise in (x, z).</summary>
        public static double Cross(float2 a, float2 b, float2 c) =>
            ((double)b.x - a.x) * ((double)c.y - a.y) - ((double)b.y - a.y) * ((double)c.x - a.x);

        /// <summary>Signed area, square metres: positive anticlockwise in (x, z).</summary>
        public static double SignedArea(IReadOnlyList<float2> ring)
        {
            double twice = 0;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                twice += (double)ring[j].x * ring[i].y - (double)ring[i].x * ring[j].y;
            }

            return twice * 0.5;
        }

        public static double Area(IReadOnlyList<float2> ring) => Math.Abs(SignedArea(ring));

        /// <summary>Even-odd point in polygon.</summary>
        public static bool Contains(IReadOnlyList<float2> ring, float2 p)
        {
            bool inside = false;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                float2 a = ring[i], b = ring[j];
                if (a.y > p.y != b.y > p.y && p.x < ((double)b.x - a.x) * ((double)p.y - a.y) / ((double)b.y - a.y) + a.x) inside = !inside;
            }

            return inside;
        }

        /// <summary>The point of the segment a-b nearest p.</summary>
        public static float2 Nearest(float2 a, float2 b, float2 p)
        {
            float2 ab = b - a;
            float d = math.dot(ab, ab);
            return d <= 1e-12f ? a : a + ab * math.clamp(math.dot(p - a, ab) / d, 0f, 1f);
        }

        /// <summary>The point of a line (closed: of a polygon's rim) nearest p, and how far it is.</summary>
        public static float2 NearestOn(IReadOnlyList<float2> line, bool closed, float2 p, out float distance)
        {
            float2 best = line.Count > 0 ? line[0] : p;
            distance = line.Count > 0 ? math.distance(best, p) : float.PositiveInfinity;
            for (int i = closed ? 0 : 1; i < line.Count; i++)
            {
                float2 q = Nearest(line[(i + line.Count - 1) % line.Count], line[i], p);
                float d = math.distance(q, p);
                if (d < distance)
                {
                    distance = d;
                    best = q;
                }
            }

            return best;
        }

        /// <summary>Metres from p to a polygon, 0 inside it.</summary>
        public static float DistanceToArea(IReadOnlyList<float2> ring, float2 p)
        {
            if (Contains(ring, p)) return 0f;
            NearestOn(ring, true, p, out float d);
            return d;
        }

        /// <summary>Whether a-b and c-d cross at a point inside both (touching at an end does not count).</summary>
        public static bool Crosses(float2 a, float2 b, float2 c, float2 d)
        {
            double s = Cross(a, b, c), t = Cross(a, b, d), u = Cross(c, d, a), v = Cross(c, d, b);
            return (s > 0 && t < 0 || s < 0 && t > 0) && (u > 0 && v < 0 || u < 0 && v > 0);
        }

        /// <summary>Whether a-b and c-d cross, a point of one lying on the other included; two on one line do not.</summary>
        public static bool Meets(float2 a, float2 b, float2 c, float2 d)
        {
            double s = Cross(a, b, c), t = Cross(a, b, d), u = Cross(c, d, a), v = Cross(c, d, b);
            if (s == 0 && t == 0) return false;
            return (s >= 0 && t <= 0 || s <= 0 && t >= 0) && (u >= 0 && v <= 0 || u <= 0 && v >= 0);
        }

        /// <summary>Whether a polygon has three corners or more, none on top of the next, and no side crosses or touches another.</summary>
        public static bool IsSimple(IReadOnlyList<float2> ring)
        {
            int n = ring?.Count ?? 0;
            if (n < 3) return false;
            for (int i = 0; i < n; i++)
            {
                float2 a = ring[i], b = ring[(i + 1) % n];
                if (math.distance(a, b) < 0.01f) return false;
                for (int k = i + 2; k < n; k++)
                {
                    if (i == 0 && k == n - 1) continue; // the last side meets the first
                    float2 c = ring[k], d = ring[(k + 1) % n];
                    if (Crosses(a, b, c, d)) return false;
                    if (math.distance(Nearest(a, b, c), c) < 0.001f || math.distance(Nearest(a, b, d), d) < 0.001f ||
                        math.distance(Nearest(c, d, a), a) < 0.001f || math.distance(Nearest(c, d, b), b) < 0.001f) return false;
                }
            }

            return true;
        }

        /// <summary>Whether two polygons share ground.</summary>
        public static bool Overlap(IReadOnlyList<float2> a, IReadOnlyList<float2> b)
        {
            for (int i = 0; i < a.Count; i++)
            {
                for (int k = 0; k < b.Count; k++)
                {
                    if (Crosses(a[i], a[(i + 1) % a.Count], b[k], b[(k + 1) % b.Count])) return true;
                }
            }

            // One inside the other, or both the same: a corner could lie on the other's rim, a point inside cannot.
            return Contains(b, PointInside(a)) || Contains(a, PointInside(b));
        }

        /// <summary>A point well inside a polygon.</summary>
        public static float2 PointInside(IReadOnlyList<float2> ring)
        {
            List<int> t = Triangulate(ring);
            return t.Count < 3 ? (ring.Count > 0 ? ring[0] : default) : (ring[t[0]] + ring[t[1]] + ring[t[2]]) * (1f / 3f);
        }

        public static float Length(IReadOnlyList<float2> line)
        {
            float metres = 0f;
            for (int i = 1; i < line.Count; i++) metres += math.distance(line[i - 1], line[i]);
            return metres;
        }

        /// <summary>A polygon cut into triangles (three indices each, anticlockwise in (x, z)); empty when it cannot be.</summary>
        public static List<int> Triangulate(IReadOnlyList<float2> ring)
        {
            var triangles = new List<int>();
            int n = ring?.Count ?? 0;
            if (n < 3) return triangles;
            var left = new List<int>(n);
            bool ccw = SignedArea(ring) > 0;
            for (int i = 0; i < n; i++) left.Add(ccw ? i : n - 1 - i);
            while (left.Count > 3)
            {
                int ear = -1;
                double bestShape = -1;
                for (int i = 0; i < left.Count; i++)
                {
                    int p = left[(i + left.Count - 1) % left.Count], c = left[i], q = left[(i + 1) % left.Count];
                    double turn = Cross(ring[p], ring[c], ring[q]);
                    if (turn <= 1e-9)
                    {
                        // Three corners in line: cutting the middle one off changes nothing.
                        if (Math.Abs(turn) <= 1e-9 && math.dot(ring[c] - ring[p], ring[q] - ring[c]) >= 0f)
                        {
                            left.RemoveAt(i);
                            ear = -2;
                            break;
                        }

                        continue;
                    }

                    bool clear = true;
                    for (int k = 0; k < left.Count && clear; k++)
                    {
                        int o = left[k];
                        if (o == p || o == c || o == q) continue;
                        clear = !(Cross(ring[p], ring[c], ring[o]) >= 0 && Cross(ring[c], ring[q], ring[o]) >= 0 && Cross(ring[q], ring[p], ring[o]) >= 0);
                    }

                    if (!clear) continue;
                    // The fattest ear first, so the pieces are not slivers.
                    double side = Math.Max(math.distance(ring[p], ring[q]), Math.Max(math.distance(ring[p], ring[c]), math.distance(ring[c], ring[q])));
                    double shape = turn / (side * side + 1e-9);
                    if (shape > bestShape)
                    {
                        bestShape = shape;
                        ear = i;
                    }
                }

                if (ear == -2) continue;
                if (ear < 0) return new List<int>();
                triangles.Add(left[(ear + left.Count - 1) % left.Count]);
                triangles.Add(left[ear]);
                triangles.Add(left[(ear + 1) % left.Count]);
                left.RemoveAt(ear);
            }

            if (Cross(ring[left[0]], ring[left[1]], ring[left[2]]) > 1e-9) triangles.AddRange(left);
            return triangles;
        }

        /// <summary>
        /// A band of <paramref name="width"/> metres along a line, as quads, mitred where the line
        /// turns (the mitre held to twice the half width at sharp corners).
        /// </summary>
        public static List<float2[]> Band(IReadOnlyList<float2> line, float width)
        {
            var quads = new List<float2[]>();
            var points = new List<float2>();
            foreach (float2 p in line)
            {
                if (points.Count == 0 || math.distance(points[points.Count - 1], p) > 0.01f) points.Add(p);
            }

            if (points.Count < 2) return quads;
            float half = width * 0.5f;
            var offset = new float2[points.Count];
            for (int i = 0; i < points.Count; i++)
            {
                float2 into = i > 0 ? RightOf(points[i] - points[i - 1]) : RightOf(points[1] - points[0]);
                float2 on = i < points.Count - 1 ? RightOf(points[i + 1] - points[i]) : into;
                float2 sum = into + on;
                float2 middle = math.normalizesafe(sum, into);
                offset[i] = middle * (half / math.max(0.5f, math.dot(middle, into)));
            }

            for (int i = 1; i < points.Count; i++)
            {
                quads.Add(new[] { points[i - 1] - offset[i - 1], points[i - 1] + offset[i - 1], points[i] + offset[i], points[i] - offset[i] });
            }

            return quads;
        }

        /// <summary>The outline of a <see cref="Band"/>: up one side and back down the other; empty when it has none.</summary>
        public static List<float2> BandOutline(IReadOnlyList<float2> line, float width)
        {
            List<float2[]> quads = Band(line, width);
            var ring = new List<float2>();
            if (quads.Count == 0) return ring;
            ring.Add(quads[0][1]);
            foreach (float2[] quad in quads) ring.Add(quad[2]);
            for (int i = quads.Count - 1; i >= 0; i--) ring.Add(quads[i][3]);
            ring.Add(quads[0][0]);
            return ring;
        }

        /// <summary>
        /// The corners a player clicked for a closed shape, without the ones a hand adds: a point on
        /// top of the one before (a double click, or the cursor not yet moved on), and a last one
        /// within <paramref name="closing"/> metres of the first, which closes it.
        /// </summary>
        public static List<float2> Corners(IReadOnlyList<float2> clicked, float closing)
        {
            const float same = 0.05f;
            var ring = new List<float2>();
            foreach (float2 p in clicked)
            {
                if (ring.Count == 0 || math.distance(ring[ring.Count - 1], p) > same) ring.Add(p);
            }

            while (ring.Count > 3 && math.distance(ring[ring.Count - 1], ring[0]) <= closing) ring.RemoveAt(ring.Count - 1);
            return ring;
        }

        static float2 RightOf(float2 d)
        {
            d = math.normalizesafe(d, new float2(0f, 1f));
            return new float2(d.y, -d.x);
        }

        /// <summary>
        /// The shortest way from a to b that stays inside a polygon: straight, or round its inner corners.
        /// Both ends inside it or on its rim. Null when there is none (a point outside).
        /// </summary>
        public static List<float2> PathInside(IReadOnlyList<float2> ring, float2 a, float2 b)
        {
            if (ClearInside(ring, a, b)) return new List<float2> { a, b };
            bool ccw = SignedArea(ring) > 0;
            var at = new List<float2> { a, b };
            for (int i = 0; i < ring.Count; i++)
            {
                double turn = Cross(ring[(i + ring.Count - 1) % ring.Count], ring[i], ring[(i + 1) % ring.Count]);
                if (ccw ? turn < 0 : turn > 0) at.Add(ring[i]); // an inner corner
            }

            var far = new double[at.Count];
            var from = new int[at.Count];
            var done = new bool[at.Count];
            for (int i = 0; i < at.Count; i++)
            {
                far[i] = i == 0 ? 0 : double.PositiveInfinity;
                from[i] = -1;
            }

            for (int round = 0; round < at.Count; round++)
            {
                int next = -1;
                for (int i = 0; i < at.Count; i++)
                {
                    if (!done[i] && !double.IsPositiveInfinity(far[i]) && (next < 0 || far[i] < far[next])) next = i;
                }

                if (next < 0 || next == 1) break;
                done[next] = true;
                for (int i = 1; i < at.Count; i++)
                {
                    if (done[i]) continue;
                    double d = far[next] + math.distance(at[next], at[i]);
                    if (d < far[i] - 1e-6 && ClearInside(ring, at[next], at[i]))
                    {
                        far[i] = d;
                        from[i] = next;
                    }
                }
            }

            if (from[1] < 0) return null;
            var path = new List<float2>();
            for (int i = 1; i >= 0; i = from[i]) path.Insert(0, at[i]);
            return path;
        }

        /// <summary>Whether the straight line a-b stays inside a polygon, along its rim included.</summary>
        static bool ClearInside(IReadOnlyList<float2> ring, float2 a, float2 b)
        {
            // Where it meets the rim, every piece between has its middle inside or on the rim.
            var cuts = new List<float> { 0f, 1f };
            float2 ab = b - a;
            float length2 = math.dot(ab, ab);
            if (length2 < 1e-8f) return true;
            for (int i = 0; i < ring.Count; i++)
            {
                float2 c = ring[i], d = ring[(i + 1) % ring.Count];
                if (Crosses(a, b, c, d))
                {
                    double s = Cross(c, d, a), t = Cross(c, d, b);
                    cuts.Add((float)(s / (s - t)));
                }

                float along = math.dot(c - a, ab) / length2;
                if (along > 0f && along < 1f && math.distance(a + ab * along, c) < 0.01f) cuts.Add(along);
            }

            cuts.Sort();
            for (int i = 1; i < cuts.Count; i++)
            {
                if (cuts[i] - cuts[i - 1] < 1e-5f) continue;
                float2 middle = a + ab * ((cuts[i] + cuts[i - 1]) * 0.5f);
                if (Contains(ring, middle)) continue;
                NearestOn(ring, true, middle, out float off);
                if (off > 0.02f) return false;
            }

            return true;
        }

        /// <summary>The part of a convex polygon on one side of an axis line: x (or z) at least or at most <paramref name="limit"/>.</summary>
        public static void ClipAxis(List<float2> polygon, bool alongX, float limit, bool keepAbove, List<float2> into)
        {
            into.Clear();
            for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
            {
                float2 p = polygon[j], q = polygon[i];
                float dp = (alongX ? p.x : p.y) - limit, dq = (alongX ? q.x : q.y) - limit;
                if (!keepAbove)
                {
                    dp = -dp;
                    dq = -dq;
                }

                if (dp >= 0f != dq >= 0f)
                {
                    float2 cut = p + (q - p) * (dp / (dp - dq));
                    // Exactly on the line, so the pieces either side of it share their corner.
                    into.Add(alongX ? new float2(limit, cut.y) : new float2(cut.x, limit));
                }

                if (dq >= 0f) into.Add(q);
            }
        }
    }
}
