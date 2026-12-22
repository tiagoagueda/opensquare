using System;
using OpenSquare.Core.Roads;
using Unity.Mathematics;

namespace OpenSquare.Core.Transit
{
    /// <summary>Which part of a built platform the pointer holds (#1389): its outer edge (the width handle) or one of its ends.</summary>
    public enum PlatformHandle : byte
    {
        None,
        /// <summary>The back, away from the track: dragging it widens or narrows the platform.</summary>
        Back,
        /// <summary>The end nearer the segment's start.</summary>
        Start,
        /// <summary>The end nearer the segment's end.</summary>
        End,
    }

    /// <summary>
    /// What the station tool works out while the player draws a platform (#1389, plan P3), Unity-free: the side and the
    /// metres along the track under the pointer, the stretch from the press to the pointer, the width a platform starts
    /// at (the kind's preferred width, decided 21 Dec 2026) and the width the outer-edge handle gives, the judgement of
    /// the stretch under the pointer (E3: amber for a warning, red for a refusal, the reason on mouse-over), the price
    /// (<see cref="StationPricing.PlatformCents"/>, E3: the cost on the cursor) and which handle of a built platform
    /// the pointer is on. The check itself is <see cref="PlatformPlan.Check(PlatformTrack, float, float, int, float, in PlatformOptions, PlatformRules)"/>,
    /// the same one the command calls.
    /// </summary>
    public static class PlatformDrawing
    {
        /// <summary>Widths go in steps of this, m.</summary>
        public const float WidthStep = 0.1f;

        /// <summary>The narrowest and widest the handle drags a platform to, m (the check refuses below the kind's limit).</summary>
        public const float MinWidth = 0.5f, MaxWidth = 30f;

        /// <summary>How near the pointer must be to a platform's back or end to hold it, m.</summary>
        public const float HandleReach = 1.5f, EndReach = 3f;

        /// <summary>Shorter than this, a press and release is a click, not a drag, m.</summary>
        public const float ClickLength = 1f;

        /// <summary>The width a new platform starts at (21 Dec 2026): the kind's preferred width at the track's speed, else its limit, else 3 m.</summary>
        public static float StartWidth(PlatformKind kind, float speedKmh, bool mixedTraffic = false, PlatformRules rules = null)
        {
            Limit limit = (rules ?? PlatformRules.Current).WidthLimit(kind, island: false, speedKmh, mixedTraffic);
            float width = Finite(limit.Preferred) ? limit.Preferred : Finite(limit.Hard) ? limit.Hard : 3f;
            return SnapWidth(math.max(width, limit.Hard > 0f && Finite(limit.Hard) ? limit.Hard : MinWidth));
        }

        /// <summary>A width rounded up to the next <see cref="WidthStep"/> and kept between <see cref="MinWidth"/> and <see cref="MaxWidth"/>.</summary>
        public static float SnapWidth(float width)
        {
            if (!Finite(width)) return MinWidth;
            float steps = (float)Math.Ceiling(width / WidthStep - 1e-3);
            return math.clamp(steps * WidthStep, MinWidth, MaxWidth);
        }

        /// <summary>Metres along the track from its start to the point nearest <paramref name="point"/>.</summary>
        public static float Along(PlatformTrack track, float3 point) => track.Arc.DistanceAt(track.Curve.ClosestT(point));

        /// <summary>
        /// How far <paramref name="point"/> stands from the track's centre line across it, towards <paramref name="side"/>
        /// (+1 right, −1 left), on the map plane, m: negative on the other side.
        /// </summary>
        public static float Across(in Bezier3 curve, float3 point, int side)
        {
            float t = curve.ClosestT(point);
            float3 d = point - curve.Position(t);
            d.y = 0f;
            float3 right = curve.Right(t);
            right.y = 0f;
            return math.dot(d, math.normalizesafe(right)) * (side < 0 ? -1f : 1f);
        }

        /// <summary>The width the outer-edge handle gives with the pointer at <paramref name="point"/>: from the edge to the pointer, snapped.</summary>
        public static float WidthTo(in Bezier3 curve, float3 point, int side, float edgeOffset) =>
            SnapWidth(Across(curve, point, side) - edgeOffset);

        /// <summary>The stretch from <paramref name="anchor"/> to <paramref name="cursor"/> metres along a track <paramref name="length"/> long: ordered and on the track.</summary>
        public static float2 Span(float anchor, float cursor, float length)
        {
            float a = math.clamp(anchor, 0f, math.max(0f, length)), b = math.clamp(cursor, 0f, math.max(0f, length));
            return new float2(math.min(a, b), math.max(a, b));
        }

        /// <summary>The worst judgement of the stretch round <paramref name="along"/> (E3: what the stretch under the pointer shows); Ok when nothing is judged there.</summary>
        public static Judgement AtCursor(PlatformPlan plan, float along)
        {
            Judgement worst = Judgement.Ok;
            if (plan == null) return worst;
            foreach (PlatformJudgement j in plan.At(along))
            {
                if (plan.Exempt && j.Judgement.IsRefused && PlatformPlan.Waivable(j.Check))
                {
                    worst = Judgement.Worst(worst, new Judgement(LimitVerdict.Warn, j.Judgement.Reason, j.Judgement.Value, j.Judgement.Bound));
                }
                else
                {
                    worst = Judgement.Worst(worst, j.Judgement);
                }
            }

            return worst;
        }

        /// <summary>
        /// The reason to show on mouse-over (E3), English marked for translation: the refusal that stops the build, else what
        /// refuses or warns under the pointer, else the worst warning; empty when nothing is wrong.
        /// </summary>
        public static string ReasonAt(PlatformPlan plan, float along)
        {
            if (plan == null) return string.Empty;
            if (plan.Refusal is PlatformJudgement refusal) return refusal.Judgement.Reason;
            Judgement here = AtCursor(plan, along);
            return here.IsOk ? plan.Worst.Reason ?? string.Empty : here.Reason;
        }

        /// <summary>The level a platform is priced at: underground where any of it is in a tunnel, elevated where any is on a structure, else surface.</summary>
        public static StationLevel LevelOf(bool inTunnel, bool onStructure) =>
            inTunnel ? StationLevel.Underground : onStructure ? StationLevel.Elevated : StationLevel.Surface;

        /// <summary>
        /// A platform's price, cents (E3): <see cref="StationPricing.PlatformCents(PlatformKind, float, float, int, StationLevel, PriceFactors, StationPartCosts, PlatformRules)"/>
        /// for its length and width (the taper's strip taken off), its height and level; underground, the box its kind's
        /// <c>box_depth</c> and <c>box_extra_width</c> size (#1390). 0 for a plan with no length.
        /// </summary>
        public static long PriceCents(float length, float width, float endWidth, int heightMm, StationLevel level,
            PlatformKind kind = PlatformKind.Heavy, PriceFactors factors = null, StationPartCosts costs = null, PlatformRules rules = null)
        {
            if (!(length > 0f) || !(width > 0f)) return 0;
            return StationPricing.PlatformCents(kind, length, MeanWidth(length, width, endWidth), heightMm, level, factors, costs, rules);
        }

        /// <summary>The plan's price: <see cref="PriceCents(float, float, float, int, StationLevel, PlatformKind, PriceFactors, StationPartCosts, PlatformRules)"/> for its stretch and kind.</summary>
        public static long PriceCents(PlatformPlan plan, StationLevel level, PriceFactors factors = null, StationPartCosts costs = null, PlatformRules rules = null) =>
            plan == null ? 0 : PriceCents(plan.Length, plan.Width, plan.EndWidth, math.max(0, plan.HeightMm), level, plan.Kind, factors, costs, rules);

        /// <summary>The mean width of a platform with tapered ends (<see cref="PlatformGeometry.WidthAt"/>): its area over its length.</summary>
        public static float MeanWidth(float length, float width, float endWidth)
        {
            if (!(endWidth > 0f) || endWidth >= width || !(length > 0f)) return width;
            float taper = math.min(PlatformGeometry.TaperLength, length * 0.25f);
            return width - (width - endWidth) * taper / length; // two tapers, each half the drop over its length
        }

        /// <summary>What a resize charges (#1389): the new price past what was paid; making a platform smaller gives nothing back.</summary>
        public static long ResizeCents(long paidCents, long newPriceCents) => math.max(0L, newPriceCents - math.max(0L, paidCents));

        /// <summary>
        /// Which handle of a built platform from <paramref name="from"/> to <paramref name="to"/> metres along its track,
        /// <paramref name="width"/> wide from an edge <paramref name="edgeOffset"/> from the centre line, the pointer holds:
        /// at <paramref name="along"/> and <paramref name="across"/> (towards the platform's side, from the centre line).
        /// The back first (the width handle), then the nearer end.
        /// </summary>
        public static PlatformHandle HandleAt(float along, float across, float from, float to, float edgeOffset, float width)
        {
            float fromEdge = across - edgeOffset;
            bool alongIt = along >= from - HandleReach && along <= to + HandleReach;
            if (alongIt && math.abs(fromEdge - width) <= HandleReach) return PlatformHandle.Back;
            if (fromEdge < -HandleReach || fromEdge > width + HandleReach) return PlatformHandle.None;
            float toStart = math.abs(along - from), toEnd = math.abs(along - to);
            if (toStart <= EndReach && toStart <= toEnd) return PlatformHandle.Start;
            if (toEnd <= EndReach) return PlatformHandle.End;
            return PlatformHandle.None;
        }

        /// <summary>
        /// The heights the player picks from for a kind (A5): the region's list, first the usual; empty where the height is
        /// the vehicle's floor (maglev, monorail, tube, funicular: the platform then takes 0, "its kind's").
        /// </summary>
        public static int[] Heights(PlatformKind kind, PlatformRules rules = null)
        {
            PlatformKindRules k = (rules ?? PlatformRules.Current).Kind(kind);
            return k.HeightsFromVehicle || k.HeightsMm == null ? Array.Empty<int>() : (int[])k.HeightsMm.Clone();
        }

        /// <summary>The height a new platform of a kind starts at (A5: the kind's usual), mm; 0 where it is the vehicle's floor.</summary>
        public static int StartHeight(PlatformKind kind, PlatformRules rules = null)
        {
            PlatformKindRules k = (rules ?? PlatformRules.Current).Kind(kind);
            return k.HeightsFromVehicle ? 0 : k.DefaultHeight();
        }

        static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
