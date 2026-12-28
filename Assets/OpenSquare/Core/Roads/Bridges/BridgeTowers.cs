using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>
    /// Which ends of a span stand on a tower or pylon, and how high (#1765). Most designs have one at each end. The design with
    /// one pylon has it at one end (<see cref="BridgeSpan.Above"/>: the far one), and a side span of a row of pylons has none of its
    /// own: it hangs from the pylon it shares with the main span beside it. The drawing, the foundations and the height limits all
    /// ask here. Plain arithmetic, no Unity types.
    /// </summary>
    public static class BridgeTowers
    {
        /// <summary>Whether a span has a tower of its own design at one end; its neighbours' towers do not count.</summary>
        public static bool Stands(in BridgeSpan span, bool end)
        {
            switch (span.Type)
            {
                case BridgeType.CableStayed when span.Form == BridgeForm.OnePylon:
                    return end == span.Above;
                case BridgeType.CableStayed when span.Form == BridgeForm.SeveralPylons:
                    return !span.Above;
                case BridgeType.CableStayed:
                case BridgeType.Suspension:
                case BridgeType.VerticalLift:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>The height over the deck of the tower a span has at one end; 0 for none.</summary>
        public static float HeightAt(BridgeRules rules, in BridgeSpan span, bool end) => Stands(span, end) ? rules.TowerHeight(span.Type, span.Length, span.Form) : 0f;

        /// <summary>Whether stays or cables hold a span from the tower at one end: its own, or for a side span the pylon it shares there.</summary>
        public static bool HeldFrom(IReadOnlyList<BridgeSpan> spans, int i, bool end)
        {
            BridgeSpan span = spans[i];
            if (span.Type != BridgeType.CableStayed && span.Type != BridgeType.Suspension) return false;
            if (Stands(span, end)) return true;
            return IsSide(span) && Beyond(spans, i, end, out BridgeSpan other) && other.Form == span.Form && other.Type == span.Type && !other.Above;
        }

        /// <summary>Whether a span is the side span of a row of pylons.</summary>
        public static bool IsSide(in BridgeSpan span) => span.Type == BridgeType.CableStayed && span.Form == BridgeForm.SeveralPylons && span.Above;

        /// <summary>The span that meets another at one of its ends; false where the bridge ends there.</summary>
        public static bool Beyond(IReadOnlyList<BridgeSpan> spans, int i, bool end, out BridgeSpan other)
        {
            int at = end ? i + 1 : i - 1;
            other = at >= 0 && at < spans.Count ? spans[at] : default;
            return at >= 0 && at < spans.Count && Math.Abs(end ? other.From - spans[i].To : other.To - spans[i].From) < 0.01f;
        }

        /// <summary>
        /// As <see cref="BridgeRules.SuperstructureAt"/>, for a span among its neighbours: over a side span the stays fall from the
        /// pylon it shares, and with one pylon they fall all the way to the other end.
        /// </summary>
        public static float SuperstructureAt(BridgeRules rules, IReadOnlyList<BridgeSpan> spans, int i, float along)
        {
            BridgeSpan span = spans[i];
            if (span.Type != BridgeType.CableStayed || span.Form != BridgeForm.OnePylon && !IsSide(span)) return rules.SuperstructureAt(spans, i, along);
            float top = 0f;
            foreach (bool end in new[] { false, true })
            {
                if (!HeldFrom(spans, i, end)) continue;
                float height = Stands(span, end) ? HeightAt(rules, span, end) : Beyond(spans, i, end, out BridgeSpan other) ? HeightAt(rules, other, !end) : 0f;
                float away = Math.Max(0f, Math.Min(span.Length, end ? span.Length - along : along));
                top = Math.Max(top, away <= BridgeRules.TowerReach ? height : height * (1f - away / span.Length));
            }

            return top;
        }
    }

    /// <summary>
    /// The pontoons a floating road lies on (#1765): how large each is and how much water it needs. Where the water is too shallow
    /// for one, and on land, the road stands on ordinary piers. How far apart they lie is the design's own span
    /// (docs/RULESETS.md); their shape is the drawing's: a hull across the road, larger under a wider road, that never fills the
    /// water between two.
    /// </summary>
    public readonly struct BridgePontoon
    {
        /// <summary>Its whole length across the road and along it, metres.</summary>
        public readonly float Across, Along;

        /// <summary>How deep it lies in the water, and how far its deck is over it where the road leaves room, metres.</summary>
        public readonly float Draught, Freeboard;

        public BridgePontoon(float width, float span)
        {
            Across = Math.Max(10f, Math.Min(2.6f * width, 60f));
            Along = Math.Min(0.48f * Across, 0.3f * Math.Max(1f, span));
            Draught = Math.Max(1.2f, Math.Min(5f, 0.12f * Across));
            Freeboard = 0.55f * Draught;
        }

        /// <summary>The least depth of water it floats in: a metre stays under it at low water.</summary>
        public float LeastDepth => Draught + 1f;

        /// <summary>Whether a road of this design lies on pontoons where the water is deep enough.</summary>
        public static bool Of(in BridgeSpan span) => span.Form == BridgeForm.Floating || span.Form == BridgeForm.FloatingDraw;

        /// <summary>
        /// The top of its hull at mean water, for one that rises and falls <paramref name="rise"/> metres with the tide under a deck that stays where
        /// it is, whose underside is at <paramref name="under"/>: even at the highest tide it does not touch it.
        /// </summary>
        public float TopAt(float water, float under, float rise) => Math.Min(water + Freeboard, under - 0.3f - rise);

        /// <summary>Whether a support <paramref name="a"/> and <paramref name="b"/> share is a pontoon in water this deep at the lowest tide.</summary>
        public static bool Floats(in BridgeSpan a, in BridgeSpan b, float width, float depth) =>
            (Of(a) || Of(b)) && depth >= new BridgePontoon(width, Math.Min(a.Length, b.Length)).LeastDepth;

        /// <summary>The same for the support at a place along a road's spans.</summary>
        public static bool Floats(IReadOnlyList<BridgeSpan> spans, float along, float width, float depth)
        {
            for (int i = 0; i < spans.Count; i++)
            {
                bool starts = Math.Abs(spans[i].From - along) < 0.01f;
                if (!starts && Math.Abs(spans[i].To - along) >= 0.01f) continue;
                return Floats(spans[i], BridgeTowers.Beyond(spans, i, !starts, out BridgeSpan other) ? other : spans[i], width, depth);
            }

            return false;
        }
    }
}
