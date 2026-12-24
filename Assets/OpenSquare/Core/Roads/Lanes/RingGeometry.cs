using System.Collections.Generic;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// The geometry of a roundabout redesigned in place (issue #737): the circle an existing
    /// ring lies on, and its roads carried on inwards to a smaller one. Unity-free; the road
    /// editor (<c>RoadNetworkEditor.Redesign.cs</c>) does the rest.
    /// </summary>
    public static class RingGeometry
    {
        /// <summary>How far off its circle a ring's centre line may lie and still be one, metres.</summary>
        public const float MaxOffCircle = 0.75f;

        /// <summary>A road carried on goes this far inside the new ring's centre line, so it surely crosses it, metres.</summary>
        public const float InsideMetres = 1.5f;

        /// <summary>The cosine of the steepest slant a road may meet the ring at.</summary>
        const float LeastStraight = 0.8f;

        /// <summary>
        /// The circle on XZ nearest to <paramref name="points"/> (least squares); false for fewer
        /// than three, points in a line, or points that lie more than
        /// <see cref="MaxOffCircle"/> off it. The centre has no height.
        /// </summary>
        public static bool TryFit(IReadOnlyList<float3> points, out float3 centre, out float radius)
        {
            centre = float3.zero;
            radius = 0f;
            if (points == null || points.Count < 3) return false;

            // About their mean, so the sums keep their precision far from the map's middle.
            double mx = 0, mz = 0;
            foreach (float3 p in points)
            {
                mx += p.x;
                mz += p.z;
            }

            mx /= points.Count;
            mz /= points.Count;
            double uu = 0, vv = 0, uv = 0, uw = 0, vw = 0, w = 0;
            foreach (float3 p in points)
            {
                double u = p.x - mx, v = p.z - mz, s = u * u + v * v;
                uu += u * u;
                vv += v * v;
                uv += u * v;
                uw += u * s;
                vw += v * s;
                w += s;
            }

            double det = uu * vv - uv * uv;
            if (det < 1e-6 * w * w) return false;
            double cu = (uw * vv - vw * uv) / (2.0 * det), cv = (vw * uu - uw * uv) / (2.0 * det);
            centre = new float3((float)(mx + cu), 0f, (float)(mz + cv));
            radius = (float)System.Math.Sqrt(cu * cu + cv * cv + w / points.Count);
            foreach (float3 p in points)
            {
                if (math.abs(math.sqrt(Bezier3.DistanceSqXZ(p, centre)) - radius) > MaxOffCircle) return false;
            }

            return true;
        }

        /// <summary>
        /// The curve from parameter <paramref name="t0"/> to <paramref name="t1"/>, which may lie outside
        /// 0 to 1: the same cubic carried on, so what lies within the old one stays exactly where it is.
        /// </summary>
        public static Bezier3 Range(in Bezier3 curve, float t0, float t1) =>
            new Bezier3(Blossom(curve, t0, t0, t0), Blossom(curve, t0, t0, t1), Blossom(curve, t0, t1, t1), Blossom(curve, t1, t1, t1));

        static float3 Blossom(in Bezier3 curve, float r, float s, float t)
        {
            float3 ab = math.lerp(curve.A, curve.B, r), bc = math.lerp(curve.B, curve.C, r), cd = math.lerp(curve.C, curve.D, r);
            return math.lerp(math.lerp(ab, bc, s), math.lerp(bc, cd, s), t);
        }

        /// <summary>
        /// How far a road that ends on an old ring must be carried on past its end to reach inside
        /// <paramref name="radius"/> of <paramref name="centre"/>: the parameter to run it to (1 when its
        /// end is inside already). False when the road, carried on as it runs, would not come in
        /// towards the centre: then it is bent to it (<see cref="BentIn"/>).
        /// </summary>
        public static bool TryCarryOn(in Bezier3 curve, float3 centre, float radius, out float t)
        {
            t = 1f;
            float start = Radius(curve.D, centre);
            float target = math.max(0f, radius - InsideMetres);
            if (start < radius) return true;
            float speed = math.length(curve.Derivative(1f).xz);
            if (speed < 1e-3f) return false;

            float longest = (start - target) * 1.3f + 1f, travelled = 0f;
            float3 previous = curve.D;
            float before = 1f;
            while (travelled < longest)
            {
                float next = before + 0.25f / speed;
                float3 p = curve.Position(next);
                travelled += math.sqrt(Bezier3.DistanceSqXZ(previous, p));
                float r = Radius(p, centre);
                if (r >= Radius(previous, centre)) return false; // going past, not in
                if (r <= target)
                {
                    t = next;
                    // Meeting the ring at a steep angle would make no entry a driver knows.
                    float3 inwards = math.normalizesafe(new float3(centre.x - p.x, 0f, centre.z - p.z));
                    return math.dot(curve.Direction(next), inwards) > LeastStraight;
                }

                previous = p;
                before = next;
            }

            return false;
        }

        /// <summary>A road bent to a smaller ring may leave the ground it ran on by this much outside the old ring, metres.</summary>
        public const float MaxStray = 12f;

        /// <summary>
        /// The road drawn anew from its start to a point just inside the new ring, abreast of where it met the
        /// old one: for a road that would pass the new ring by if carried on as it runs. It keeps its own shape,
        /// moved over only towards its end, and comes in at the slant it had, or the steepest an entry may have.
        /// </summary>
        public static Bezier3 BentIn(in Bezier3 curve, float3 centre, float radius)
        {
            float3 outwards = math.normalizesafe(new float3(curve.D.x - centre.x, 0f, curve.D.z - centre.z), new float3(1f, 0f, 0f));
            float3 end = new float3(centre.x, 0f, centre.z) + outwards * math.max(0f, radius - InsideMetres);
            end.y = curve.D.y;
            float chord = math.sqrt(Bezier3.DistanceSqXZ(curve.A, end));
            float handle = math.sqrt(Bezier3.DistanceSqXZ(curve.C, curve.D));
            float3 back = math.normalizesafe(new float3(curve.C.x - curve.D.x, 0f, curve.C.z - curve.D.z), outwards);
            float straight = math.dot(back, outwards);
            if (straight < LeastStraight)
            {
                float3 aside = math.normalizesafe(back - outwards * straight);
                back = outwards * LeastStraight + aside * math.sqrt(1f - LeastStraight * LeastStraight);
            }

            handle = handle < 1e-3f ? chord / 3f : math.min(handle, chord * 0.6f);
            return new Bezier3(curve.A, curve.B, end + back * handle, end);
        }

        /// <summary>
        /// How far <paramref name="bent"/> leaves the road it takes the place of, metres, outside
        /// <paramref name="radius"/> of <paramref name="centre"/>: within it was the old ring.
        /// </summary>
        public static float Stray(in Bezier3 road, in Bezier3 bent, float3 centre, float radius)
        {
            const int steps = 32;
            float most = 0f;
            for (int i = 1; i <= steps; i++)
            {
                float3 p = bent.Position(i / (float)steps);
                if (Radius(p, centre) <= radius) continue;
                most = math.max(most, math.sqrt(Bezier3.DistanceSqXZ(road.Position(road.ClosestT(p)), p)));
            }

            return most;
        }

        static float Radius(float3 p, float3 centre) => math.sqrt(Bezier3.DistanceSqXZ(p, centre));
    }
}
