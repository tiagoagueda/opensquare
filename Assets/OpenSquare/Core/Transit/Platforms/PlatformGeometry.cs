using System;
using System.Collections.Generic;
using OpenSquare.Core.Networks.Parallel;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Where a drawn platform lies beside its track (#1387, plan P1): the edge's offset from the segment's centre line
    /// for one side, the curve parameters of its ends, the edge and back lines as exact parallels
    /// (<see cref="ParallelOffset"/>), the outline on the ground with its tapered ends, and the distance between two
    /// outlines (stations within the merge distance join, A2). Unity-free; the platform itself keeps only its segment,
    /// metres along it and side, and reads everything else from the track (plan section 2).
    /// </summary>
    public static class PlatformGeometry
    {
        /// <summary>A platform's edge stands this far beyond the outer track's centre on its side (as <see cref="RailSections.PlatformEdge"/>).</summary>
        public const float TrackToEdge = 1.7f;

        /// <summary>Length over which a platform narrows from its width to its end width at each end, m (when shorter, a quarter of the platform).</summary>
        public const float TaperLength = 10f;

        /// <summary>Spacing of the sampled edge and outline points, m (at most <see cref="MaxSamples"/> along a platform).</summary>
        public const float SampleSpacing = 2f;

        public const int MaxSamples = 160;

        /// <summary>
        /// How far the platform edge on <paramref name="side"/> (+1 right, −1 left, looking from the segment's start to
        /// its end) stands from the segment's centre line, measured towards that side, m: the outer track on that side
        /// (railway or tram track) plus <see cref="TrackToEdge"/>, beside a maglev guideway just clear of its beam or
        /// trough. NaN when the section has no track.
        /// </summary>
        public static float EdgeOffset(CrossSection section, int side)
        {
            if (section == null) return float.NaN;
            int s = side < 0 ? -1 : 1;
            bool any = false;
            float outer = float.NegativeInfinity;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                LaneType type = section.Lanes[i].Type;
                if (type != LaneType.Rail && type != LaneType.LightRail) continue;
                float2 edges = section.LaneEdges(i);
                outer = math.max(outer, s * (edges.x + edges.y) * 0.5f);
                any = true;
            }

            if (!any) return float.NaN;
            if (RailSections.RailOf(section) is RailCrossSection rail && RailRules.Current.LookOf(rail.Kind) == TrackLook.Guideway)
            {
                return outer + MaglevGuideway.PlatformEdgeOffset(rail.Trough);
            }

            return outer + TrackToEdge;
        }

        /// <summary>The track's curve on the map plane, for <see cref="ParallelOffset"/>.</summary>
        public static PlanarCubic Planar(in Bezier3 curve) => new PlanarCubic(
            new PlanarPoint(curve.A.x, curve.A.z), new PlanarPoint(curve.B.x, curve.B.z),
            new PlanarPoint(curve.C.x, curve.C.z), new PlanarPoint(curve.D.x, curve.D.z));

        /// <summary>
        /// The parallel of the track between <paramref name="t0"/> and <paramref name="t1"/> at a signed offset (positive to the
        /// right), as exact cubic pieces; null where the offset folds inside a bend tighter than it.
        /// </summary>
        public static List<PlanarCubic> Parallel(in Bezier3 curve, float t0, float t1, float signedOffset) =>
            ParallelOffset.Offset(new[] { Planar(curve.Sub(t0, t1)) }, signedOffset);

        /// <summary>The point <paramref name="signedOffset"/> m to the right of the track at t, at the track's height plus <paramref name="rise"/>.</summary>
        public static float3 Beside(in Bezier3 curve, float t, float signedOffset, float rise = 0f)
        {
            float3 p = curve.Position(t) + curve.Right(t) * signedOffset;
            p.y += rise;
            return p;
        }

        /// <summary>
        /// A platform's width at <paramref name="along"/> metres along its segment: <paramref name="width"/> in the middle,
        /// narrowing linearly to <paramref name="endWidth"/> over <see cref="TaperLength"/> at each end (a quarter of the
        /// platform when it is shorter than four tapers). An end width of 0, or one wider than the width, is no taper.
        /// </summary>
        public static float WidthAt(float along, float from, float to, float width, float endWidth)
        {
            if (!(endWidth > 0f) || endWidth >= width) return width;
            float length = to - from;
            if (length <= 0f) return endWidth;
            float taper = math.min(TaperLength, length * 0.25f);
            if (taper <= 0f) return width;
            float fromEnd = math.min(along - from, to - along);
            if (fromEnd >= taper) return width;
            return math.lerp(endWidth, width, math.saturate(fromEnd / taper));
        }

        /// <summary>How many samples a stretch of this length gets (both ends included).</summary>
        public static int SamplesFor(float length) => math.clamp((int)math.ceil(math.max(0f, length) / SampleSpacing), 1, MaxSamples - 1) + 1;

        /// <summary>
        /// The platform's edge (beside the track) and back (its far side, the taper included) as points every
        /// <see cref="SampleSpacing"/> metres or so, at the track's height plus the platform's height, and the outline
        /// on the ground (edge forward, back returning) as a closed polygon on the map plane.
        /// </summary>
        public static void Lines(in Bezier3 curve, ArcLength arc, float from, float to, int side, float edgeOffset, float width, float endWidth,
            float rise, List<float3> edge, List<float3> back, List<float2> outline)
        {
            int s = side < 0 ? -1 : 1;
            int n = SamplesFor(to - from);
            edge?.Clear();
            back?.Clear();
            outline?.Clear();
            var backs = new List<float3>(n);
            for (int i = 0; i < n; i++)
            {
                float along = math.lerp(from, to, i / (float)(n - 1));
                float t = arc.TAt(along);
                float w = WidthAt(along, from, to, width, endWidth);
                float3 e = Beside(curve, t, s * edgeOffset, rise);
                float3 b = Beside(curve, t, s * (edgeOffset + w), rise);
                edge?.Add(e);
                backs.Add(b);
                outline?.Add(e.xz);
            }

            back?.AddRange(backs);
            if (outline == null) return;
            for (int i = backs.Count - 1; i >= 0; i--) outline.Add(backs[i].xz);
        }

        // ---- distances between outlines (the merge distance, A2) -------------------------------------------

        /// <summary>The smallest box (min x, min z, max x, max z) holding the points.</summary>
        public static float4 Bounds(IReadOnlyList<float2> points)
        {
            var b = new float4(float.PositiveInfinity, float.PositiveInfinity, float.NegativeInfinity, float.NegativeInfinity);
            foreach (float2 p in points)
            {
                b.x = math.min(b.x, p.x);
                b.y = math.min(b.y, p.y);
                b.z = math.max(b.z, p.x);
                b.w = math.max(b.w, p.y);
            }

            return b;
        }

        /// <summary>The gap between two boxes, m (0 when they touch or overlap).</summary>
        public static float Gap(float4 a, float4 b)
        {
            float dx = math.max(0f, math.max(a.x - b.z, b.x - a.z));
            float dz = math.max(0f, math.max(a.y - b.w, b.y - a.w));
            return math.sqrt(dx * dx + dz * dz);
        }

        /// <summary>
        /// The least distance between two closed outlines on the map plane, m: 0 when they overlap or one holds the other.
        /// </summary>
        public static float Distance(IReadOnlyList<float2> a, IReadOnlyList<float2> b)
        {
            if (a == null || b == null || a.Count == 0 || b.Count == 0) return float.PositiveInfinity;
            if (Inside(a, b[0]) || Inside(b, a[0])) return 0f;
            float least = float.PositiveInfinity;
            for (int i = 0; i < a.Count; i++)
            {
                float2 a0 = a[i], a1 = a[(i + 1) % a.Count];
                for (int k = 0; k < b.Count; k++)
                {
                    float2 b0 = b[k], b1 = b[(k + 1) % b.Count];
                    least = math.min(least, SegmentDistance(a0, a1, b0, b1));
                    if (least <= 0f) return 0f;
                }
            }

            return least;
        }

        /// <summary>Whether a point lies inside a closed outline (even-odd rule).</summary>
        public static bool Inside(IReadOnlyList<float2> polygon, float2 p)
        {
            bool inside = false;
            for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
            {
                float2 pi = polygon[i], pj = polygon[j];
                if ((pi.y > p.y) != (pj.y > p.y) && p.x < (pj.x - pi.x) * (p.y - pi.y) / (pj.y - pi.y) + pi.x)
                {
                    inside = !inside;
                }
            }

            return inside;
        }

        /// <summary>
        /// Where a curve first enters a closed outline on the plane (#1388: a road or track laid across a platform), as the
        /// curve's parameter; −1 when it never does. The curve is followed in steps of <paramref name="spacing"/> metres
        /// and each step is tested against the outline's sides, so a corner clipped between two steps is found too.
        /// </summary>
        public static float FirstCrossing(in Bezier3 curve, IReadOnlyList<float2> outline, float spacing = 1f)
        {
            if (outline == null || outline.Count < 3) return -1f;
            float4 box = Bounds(outline), reach = curve.BoundsXZ();
            if (Gap(box, reach) > 0f) return -1f;
            int steps = math.clamp((int)math.ceil(curve.Length() / math.max(0.1f, spacing)), 8, 4096);
            float2 previous = curve.Position(0f).xz;
            if (Inside(outline, previous)) return 0f;
            for (int i = 1; i <= steps; i++)
            {
                float t = i / (float)steps;
                float2 p = curve.Position(t).xz;
                if (Inside(outline, p)) return t;
                for (int k = 0, j = outline.Count - 1; k < outline.Count; j = k++)
                {
                    if (Cross(previous, p, outline[j], outline[k])) return t;
                }

                previous = p;
            }

            return -1f;
        }

        /// <summary>Distance from a point to a line segment on the plane.</summary>
        public static float PointSegment(float2 p, float2 a, float2 b)
        {
            float2 ab = b - a;
            float len = math.lengthsq(ab);
            float f = len > 1e-12f ? math.saturate(math.dot(p - a, ab) / len) : 0f;
            return math.distance(p, a + ab * f);
        }

        static float SegmentDistance(float2 a0, float2 a1, float2 b0, float2 b1)
        {
            if (Cross(a0, a1, b0, b1)) return 0f;
            return math.min(math.min(PointSegment(a0, b0, b1), PointSegment(a1, b0, b1)), math.min(PointSegment(b0, a0, a1), PointSegment(b1, a0, a1)));
        }

        static bool Cross(float2 a0, float2 a1, float2 b0, float2 b1)
        {
            float d1 = Orient(b0, b1, a0), d2 = Orient(b0, b1, a1), d3 = Orient(a0, a1, b0), d4 = Orient(a0, a1, b1);
            return ((d1 > 0f && d2 < 0f) || (d1 < 0f && d2 > 0f)) && ((d3 > 0f && d4 < 0f) || (d3 < 0f && d4 > 0f));
        }

        static float Orient(float2 a, float2 b, float2 c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);

        /// <summary>Which side of the track a point lies on: the sign of (point − curve) · Right(t) at the nearest t (+1 right, −1 left).</summary>
        public static int SideOf(in Bezier3 curve, float3 point)
        {
            float t = curve.ClosestT(point);
            float3 d = point - curve.Position(t);
            d.y = 0f;
            return math.dot(d, curve.Right(t)) < 0f ? -1 : 1;
        }
    }
}
