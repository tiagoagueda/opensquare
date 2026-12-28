using System;
using OpenSquare.Core.Roads.Bridges;
using Unity.Entities;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// The one test for "is this point of a road on a bridge" (#1765): the bridge spans kept on the segment
    /// (<see cref="RoadBridgeSpan"/>), whatever their height, so a low bridge over a canal is a bridge to its lamps,
    /// wires, junctions, stations and to what passes under it as a high viaduct is. A road high above the ground
    /// (<see cref="BridgeRules.ViaductFrom"/>, a ruleset's <c>viaduct_from</c>) counts too, with or without spans: the
    /// decks of landmarks, roads built with no map, and roads of saves from before spans were kept have none.
    /// </summary>
    public static class KeptBridges
    {
        /// <summary>Spans meet and end within this much of the curve's parameter.</summary>
        public const float Tolerance = 1e-4f;

        /// <summary>A segment's kept spans, read only; a buffer that is not created when it keeps none.</summary>
        public static DynamicBuffer<RoadBridgeSpan> Of(EntityManager em, Entity segment) =>
            em.HasBuffer<RoadBridgeSpan>(segment) ? em.GetBuffer<RoadBridgeSpan>(segment, isReadOnly: true) : default;

        /// <summary>The index of the span over <paramref name="t"/> on the segment's whole curve, or -1.</summary>
        public static int IndexAt(DynamicBuffer<RoadBridgeSpan> spans, float t)
        {
            if (!spans.IsCreated) return -1;
            for (int i = 0; i < spans.Length; i++)
            {
                if (t >= spans[i].T0 - Tolerance && t <= spans[i].T1 + Tolerance) return i;
            }

            return -1;
        }

        /// <summary>Whether a kept span lies over <paramref name="t"/>.</summary>
        public static bool Covers(DynamicBuffer<RoadBridgeSpan> spans, float t) => IndexAt(spans, t) >= 0;

        /// <summary>
        /// Whether a road is carried on a bridge at <paramref name="t"/> of its whole curve, with the ground
        /// under it at <paramref name="ground"/>. <paramref name="spans"/> are its kept ones (<see cref="Of"/>).
        /// </summary>
        public static bool OnStructure(in RoadSegment road, DynamicBuffer<RoadBridgeSpan> spans, float t, float ground) =>
            road.Vertical.Elevates() && (Covers(spans, t) || High(road, t, ground));

        /// <summary>As the other, reading the segment's spans itself.</summary>
        public static bool OnStructure(EntityManager em, Entity segment, in RoadSegment road, float t, float ground) =>
            road.Vertical.Elevates() && (High(road, t, ground) || Covers(Of(em, segment), t));

        static bool High(in RoadSegment road, float t, float ground) =>
            road.Curve.Position(t).y - ground >= BridgeRules.Current.ViaductFrom;

        /// <summary>A segment's piers placed for what is below them, read only; a buffer that is not created when it has none.</summary>
        public static DynamicBuffer<RoadBridgePier> PiersOf(EntityManager em, Entity segment) =>
            em.HasBuffer<RoadBridgePier>(segment) ? em.GetBuffer<RoadBridgePier>(segment, isReadOnly: true) : default;

        /// <summary>The placed pier at <paramref name="t"/> of the segment's curve; false where the pier there is an ordinary one.</summary>
        public static bool TryPier(DynamicBuffer<RoadBridgePier> piers, float t, out RoadBridgePier pier)
        {
            pier = default;
            for (int i = 0; piers.IsCreated && i < piers.Length; i++)
            {
                if (Math.Abs(piers[i].T - t) > Tolerance) continue;
                pier = piers[i];
                return true;
            }

            return false;
        }

        /// <summary>A kept span in metres along its segment, <paramref name="length"/> long, for the designer's rules.</summary>
        public static BridgeSpan InMetres(in RoadBridgeSpan span, float length) =>
            span.Along(span.T0 * length, span.T1 * length);

        /// <summary>
        /// Half the width of a segment's bridge deck, metres, under a way <paramref name="wayHalf"/> metres wide each side:
        /// more where a design has a least width (<see cref="BridgeFormSpec.LeastWidth"/>, a planted deck beside a path).
        /// </summary>
        public static float DeckHalf(EntityManager em, Entity segment, float wayHalf)
        {
            DynamicBuffer<RoadBridgeSpan> spans = Of(em, segment);
            for (int i = 0; spans.IsCreated && i < spans.Length; i++) wayHalf = Math.Max(wayHalf, BridgeRules.Current.FormOf(spans[i].Type, spans[i].Form).HalfOf(wayHalf));
            return wayHalf;
        }

        /// <summary>
        /// How deep the deck, girder or arch reaches below the road surface at <paramref name="t"/>, metres:
        /// the kept span's own (<see cref="OverheadClearance.DepthUnder(in BridgeSpan, float, BridgeRules)"/>),
        /// or a plain deck's where no span is kept.
        /// </summary>
        public static float DepthAt(DynamicBuffer<RoadBridgeSpan> spans, float length, float t, BridgeRules rules)
        {
            int i = IndexAt(spans, t);
            if (i < 0) return RoadEngineering.DeckDepth;
            float depth = Depth(spans[i], length, t, rules);
            // Two spans meet over a pier: the deeper of the two stands there.
            if (i + 1 < spans.Length && Math.Abs(spans[i + 1].T0 - t) <= Tolerance) depth = Math.Max(depth, Depth(spans[i + 1], length, t, rules));
            return depth;
        }

        static float Depth(in RoadBridgeSpan span, float length, float t, BridgeRules rules) =>
            OverheadClearance.DepthUnder(InMetres(span, length), (t - span.T0) / Math.Max(1e-6f, span.T1 - span.T0), rules);

        /// <summary>
        /// The lowest underside of a bridge over something <paramref name="halfAlong"/> metres each way along it from
        /// <paramref name="t"/>: a girder is deeper by its piers, and an arch comes down to its springings, so the
        /// middle of a crossing is not where the room is least.
        /// </summary>
        public static float LowestUnderside(EntityManager em, Entity segment, in RoadSegment road, float t, float halfAlong)
        {
            DynamicBuffer<RoadBridgeSpan> spans = Of(em, segment);
            BridgeRules rules = BridgeRules.Current;
            float reach = road.Length > 1e-3f ? halfAlong / road.Length : 0f, lowest = float.PositiveInfinity;
            for (int k = -2; k <= 2; k++)
            {
                float at = Math.Max(0f, Math.Min(1f, t + reach * k * 0.5f));
                lowest = Math.Min(lowest, road.Curve.Position(at).y - DepthAt(spans, road.Length, at, rules));
            }

            return lowest;
        }

        /// <summary>
        /// How far along a road something <paramref name="halfWidth"/> metres each side of its own centre line
        /// reaches where the two cross at an angle of this <paramref name="sine"/>: more the more slanted, and at
        /// most as for about 17 degrees, past which the two run beside each other.
        /// </summary>
        public static float HalfAlong(float halfWidth, float sine) => halfWidth / Math.Max(0.3f, Math.Abs(sine));
    }
}
