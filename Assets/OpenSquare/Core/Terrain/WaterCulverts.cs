using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// Where a stream ribbon meets a road on the ground: the stream goes under it in a culvert, so its
    /// ribbon is left out there instead of being drawn over the road (issue #1109). Plain numbers only
    /// (x and z in metres), so it is tested without Unity.
    /// </summary>
    public static class WaterCulverts
    {
        /// <summary>Half the width of road a stream passes under, metres, for a road whose own width is not known here.</summary>
        public const float DefaultRoadHalfWidth = 5f;

        /// <summary>
        /// True when the piece of stream from (ax, az) to (bx, bz) comes within <paramref name="reach"/> metres
        /// of any of the road centre lines. Each line is x and z pairs: x0, z0, x1, z1, ...
        /// </summary>
        public static bool Crosses(float ax, float az, float bx, float bz, IReadOnlyList<float[]> roads, float reach)
        {
            if (roads == null) return false;
            float minX = Math.Min(ax, bx) - reach, maxX = Math.Max(ax, bx) + reach;
            float minZ = Math.Min(az, bz) - reach, maxZ = Math.Max(az, bz) + reach;
            float reachSq = reach * reach;
            foreach (float[] road in roads)
            {
                if (road == null) continue;
                for (int i = 0; i + 3 < road.Length; i += 2)
                {
                    float cx = road[i], cz = road[i + 1], dx = road[i + 2], dz = road[i + 3];
                    if (Math.Max(cx, dx) < minX || Math.Min(cx, dx) > maxX || Math.Max(cz, dz) < minZ || Math.Min(cz, dz) > maxZ) continue;
                    if (SegmentDistanceSq(ax, az, bx, bz, cx, cz, dx, dz) <= reachSq) return true;
                }
            }

            return false;
        }

        /// <summary>Squared distance between segment a-b and segment c-d.</summary>
        public static float SegmentDistanceSq(float ax, float az, float bx, float bz, float cx, float cz, float dx, float dz)
        {
            if (Properly(ax, az, bx, bz, cx, cz, dx, dz)) return 0f;
            float best = PointSegmentSq(ax, az, cx, cz, dx, dz);
            best = Math.Min(best, PointSegmentSq(bx, bz, cx, cz, dx, dz));
            best = Math.Min(best, PointSegmentSq(cx, cz, ax, az, bx, bz));
            return Math.Min(best, PointSegmentSq(dx, dz, ax, az, bx, bz));
        }

        static bool Properly(float ax, float az, float bx, float bz, float cx, float cz, float dx, float dz)
        {
            float d1 = Side(cx, cz, dx, dz, ax, az), d2 = Side(cx, cz, dx, dz, bx, bz);
            float d3 = Side(ax, az, bx, bz, cx, cz), d4 = Side(ax, az, bx, bz, dx, dz);
            return ((d1 > 0f && d2 < 0f) || (d1 < 0f && d2 > 0f)) && ((d3 > 0f && d4 < 0f) || (d3 < 0f && d4 > 0f));
        }

        static float Side(float px, float pz, float qx, float qz, float rx, float rz) => (qx - px) * (rz - pz) - (qz - pz) * (rx - px);

        static float PointSegmentSq(float px, float pz, float ax, float az, float bx, float bz)
        {
            float abx = bx - ax, abz = bz - az;
            float len = abx * abx + abz * abz;
            float t = len > 1e-9f ? Math.Max(0f, Math.Min(1f, ((px - ax) * abx + (pz - az) * abz) / len)) : 0f;
            float ex = ax + abx * t - px, ez = az + abz * t - pz;
            return ex * ex + ez * ez;
        }
    }
}
