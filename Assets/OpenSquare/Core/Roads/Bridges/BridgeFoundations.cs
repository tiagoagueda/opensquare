using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>What stands on the ground under a bridge players build. Where two spans meet, the later one here stands there.</summary>
    public enum BridgeSupport : byte
    {
        /// <summary>A pier between two spans, or under a deck that goes on in the air in another segment.</summary>
        Pier,

        /// <summary>The pier at each end of a span that opens, with its hinge, counterweight or lift tower.</summary>
        Movable,

        /// <summary>Where an arch under the deck stands on the ground, at each end of its span.</summary>
        Springing,

        /// <summary>A tower or pylon, at each end of a cable-stayed or suspension span.</summary>
        Tower,

        /// <summary>Where a suspension bridge's main cables are held, at the end of the bridge.</summary>
        Anchorage,

        /// <summary>Where the bridge meets the bank.</summary>
        Abutment,

        /// <summary>A monorail's pier. Not listed below ground yet: the monorail tool plans its own piers.</summary>
        Monorail,
    }

    /// <summary>One support of a bridge: where along it, what it is, and the span that decides its size.</summary>
    public readonly struct BridgeFooting
    {
        /// <summary>Metres along the road.</summary>
        public readonly float Along;
        public readonly BridgeSupport Support;

        /// <summary>The longer of the spans it carries; the main span for a tower, an anchorage and a springing.</summary>
        public readonly float Span;

        /// <summary>The span that ends here, at the end of a bridge; 0 between two.</summary>
        public readonly float EndSpan;

        /// <summary>Whether the bridge begins here, so it is ahead of this support.</summary>
        public readonly bool Starts;

        public BridgeFooting(float along, BridgeSupport support, float span, float endSpan = 0f, bool starts = false)
        {
            Along = along;
            Support = support;
            Span = span;
            EndSpan = endSpan;
            Starts = starts;
        }

        /// <summary>Where the bridge ends in the air (a ramp or a junction on a viaduct, #164) the deck goes on in another segment, and a pier stands there.</summary>
        public BridgeFooting InTheAir() => Support == BridgeSupport.Abutment || Support == BridgeSupport.Anchorage
            ? new BridgeFooting(Along, BridgeSupport.Pier, EndSpan, EndSpan, Starts)
            : this;

        public override string ToString() => FormattableString.Invariant($"{Support} at {Along:0.#} ({Span:0.#} m)");
    }

    /// <summary>The ground under a support: how high the deck is over it (over the bed, in water), and whether it is under water.</summary>
    public readonly struct BridgeStand
    {
        public readonly float Height;
        public readonly bool Water;

        public BridgeStand(float height, bool water)
        {
            Height = height;
            Water = water;
        }
    }

    /// <summary>The size of a foundation: across the bridge, along it, and how deep below the ground or the bed, metres.</summary>
    public readonly struct BridgeFoundationSize
    {
        public readonly float Across;
        public readonly float Along;
        public readonly float Depth;

        public BridgeFoundationSize(float across, float along, float depth)
        {
            Across = across;
            Along = along;
            Depth = depth;
        }
    }

    /// <summary>
    /// The foundations of the bridges and viaducts built with the road and rail tools (issue #1686): where a bridge of
    /// these spans stands on the ground (<see cref="Footings"/>), and how large and deep each foundation is
    /// (<see cref="Size(BridgeSupport, float, float, BridgeStand, bool, bool)"/>). New works below ground keep clear of
    /// them and may pass between two (<see cref="Underground.BridgeUnderground"/>). Shipped and custom structures say
    /// their own (<see cref="Assets.AssetFoundation"/>). The rules, and the real bridges they were checked against, are
    /// in docs/design/UNDERGROUND.md. They take the ground to be the same everywhere: a few metres of soft soil over
    /// firm, and a layer that carries piles at 20 to 25 m. Pure arithmetic: the same on every machine.
    /// </summary>
    public static class BridgeFoundations
    {
        /// <summary>Spans whose ends are this near each other stand on one support, metres (as the bridges are drawn).</summary>
        const float Joined = 0.01f;

        /// <summary>How far beyond its tower a suspension bridge's cables come down where the bridge goes on, as a share of the main span (as they are drawn).</summary>
        const float BackStay = 0.35f;

        /// <summary>Largest deck area on a pier that stands on a spread footing, m², and its tallest height, metres.</summary>
        const float SpreadArea = 360f, SpreadHeight = 15f;

        /// <summary>
        /// Whether a pier stands on a spread footing instead of piles: a road's only (no rails, no second level), on dry
        /// ground, not tall, and with little deck to carry. A metro then passes under it.
        /// </summary>
        public static bool IsSpread(float width, float span, BridgeStand stand, bool rail) =>
            !rail && !stand.Water && width * span <= SpreadArea && stand.Height <= SpreadHeight;

        /// <summary>How large and deep the foundation of a support is.</summary>
        /// <param name="support">What stands on it.</param>
        /// <param name="width">The deck's whole width, metres; of all decks side by side on the structure.</param>
        /// <param name="span">The span that decides (<see cref="BridgeFooting.Span"/>), metres.</param>
        /// <param name="stand">The ground there.</param>
        /// <param name="rail">Whether the structure carries rails, or a second level.</param>
        /// <param name="spread">Whether it stands on a spread footing (<see cref="IsSpread"/>); an abutment does when the pier next to it does.</param>
        public static BridgeFoundationSize Size(BridgeSupport support, float width, float span, BridgeStand stand, bool rail, bool spread)
        {
            float scour = stand.Water ? 5f : 0f, along = 2f + 0.1f * span;
            float piles = Clamp(18f + 0.1f * span, 20f, 45f);
            switch (support)
            {
                case BridgeSupport.Monorail:
                    return new BridgeFoundationSize(4.5f, 4.5f, 15f + scour);
                case BridgeSupport.Movable:
                    return new BridgeFoundationSize(width + 4f, Math.Max(10f, 0.15f * span), piles + scour);
                case BridgeSupport.Tower:
                    along = 10f + 0.03f * span;
                    return new BridgeFoundationSize(Math.Max(width + 10f, 1.2f * along), along, Clamp(20f + 0.02f * span, 25f, 60f));
                case BridgeSupport.Anchorage:
                    along = 30f + 0.025f * span;
                    return new BridgeFoundationSize(Math.Max(width + 10f, 0.8f * along), along, Clamp(15f + 0.02f * span, 20f, 55f));
                case BridgeSupport.Springing:
                    return new BridgeFoundationSize(width + 4f + 0.05f * span, 4f + 0.05f * span, Clamp(4f + 0.03f * span, 5f, 20f) + scour);
                case BridgeSupport.Abutment:
                    return new BridgeFoundationSize(width, Math.Max(3f, 0.5f * stand.Height), spread ? 2.5f : 0.6f * piles);
                default:
                    return spread
                        ? new BridgeFoundationSize(0.6f * width + 2f, along, 2.5f)
                        : new BridgeFoundationSize(Math.Max(0.6f * width + 2f, 1.5f * along), along, piles + scour);
            }
        }

        /// <summary>The size of one of a bridge's supports, with the ground under each: an abutment takes after the pier next to it.</summary>
        public static BridgeFoundationSize Size(IReadOnlyList<BridgeFooting> footings, IReadOnlyList<BridgeStand> stands, int i, float width, bool rail)
        {
            BridgeFooting f = footings[i];
            int decides = i;
            if (f.Support == BridgeSupport.Abutment)
            {
                int next = f.Starts ? i + 1 : i - 1;
                if (footings[next].Support != BridgeSupport.Abutment) decides = next; // a bridge of one span has no pier
            }

            BridgeSupport by = footings[decides].Support;
            bool spread = (by == BridgeSupport.Pier || by == BridgeSupport.Abutment) && IsSpread(width, footings[decides].Span, stands[decides], rail);
            return Size(f.Support, width, f.Span, stands[i], rail, spread);
        }

        /// <summary>
        /// The supports of a road's spans, added to <paramref name="into"/> in order along it: one where two spans meet
        /// and one at each end of a run of spans. Where a suspension bridge's cables come down at the end of the bridge
        /// its anchorage is the end; where the bridge goes on past them they end at the deck, in the air, and nothing is
        /// listed. Nor is anything under the middle of a swing span, where no pier is drawn. Spans are in metres along
        /// the road, in order; a gap between two is road on the ground.
        /// </summary>
        public static void Footings(IReadOnlyList<BridgeSpan> spans, List<BridgeFooting> into)
        {
            for (int first = 0; first < spans.Count;)
            {
                int last = first;
                while (last < spans.Count - 1 && Math.Abs(spans[last + 1].From - spans[last].To) < Joined) last++;

                float from = spans[first].From, to = spans[last].To, anchorFrom = 0f, anchorTo = 0f;
                for (int i = first; i <= last; i++)
                {
                    BridgeSpan s = spans[i];
                    if (s.Type != BridgeType.Suspension) continue;
                    if (i > first && s.From - s.Length * BackStay <= from) anchorFrom = Math.Max(anchorFrom, s.Length);
                    if (i < last && s.To + s.Length * BackStay >= to) anchorTo = Math.Max(anchorTo, s.Length);
                }

                into.Add(End(from, spans[first], anchorFrom, true));
                for (int i = first + 1; i <= last; i++)
                {
                    BridgeSpan a = spans[i - 1], b = spans[i];
                    BridgeSupport sa = Under(a), sb = Under(b), support = sa > sb ? sa : sb;

                    // A tower and a springing go by the spans that need them, a pier by the longer.
                    bool own = support == BridgeSupport.Tower || support == BridgeSupport.Springing;
                    float span = own && sa != support ? b.Length : own && sb != support ? a.Length : Math.Max(a.Length, b.Length);
                    into.Add(new BridgeFooting(b.From, support, span));
                }

                into.Add(End(to, spans[last], anchorTo, false));
                first = last + 1;
            }
        }

        /// <summary>The support at the end of a run of spans: an anchorage for a main span of <paramref name="anchored"/> metres (0: none), what the last span needs, or an abutment.</summary>
        static BridgeFooting End(float along, in BridgeSpan span, float anchored, bool starts)
        {
            if (anchored > 0f) return new BridgeFooting(along, BridgeSupport.Anchorage, anchored, span.Length, starts);
            BridgeSupport under = Under(span);
            return new BridgeFooting(along, under == BridgeSupport.Pier ? BridgeSupport.Abutment : under, span.Length, span.Length, starts);
        }

        /// <summary>What a span needs at its ends.</summary>
        static BridgeSupport Under(in BridgeSpan span)
        {
            switch (span.Type)
            {
                case BridgeType.CableStayed:
                case BridgeType.Suspension:
                    return BridgeSupport.Tower;
                case BridgeType.Arch when !span.Above: // a tied arch over the deck does not push outwards: ordinary piers
                    return BridgeSupport.Springing;
                default:
                    return span.Type.IsMovable() ? BridgeSupport.Movable : BridgeSupport.Pier;
            }
        }

        static float Clamp(float v, float min, float max) => Math.Max(min, Math.Min(max, v));
    }
}
