using System;
using System.Collections.Generic;
using OpenSquare.Core.Geology;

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

        /// <summary>A monorail's pier (<see cref="BridgeFoundations.Monorail"/>); the monorail tool plans where they stand.</summary>
        Monorail,

        /// <summary>The pier under the middle of a swing span, which it turns on (#1716).</summary>
        Pivot,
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

    /// <summary>The ground under a support: how high the deck is over it (over the bed, in water), whether it is under water, and its layers.</summary>
    public readonly struct BridgeStand
    {
        public readonly float Height;
        public readonly bool Water;

        /// <summary>The soil and rock there (#1716); null where the geology is not known.</summary>
        public readonly GroundColumn Ground;

        public BridgeStand(float height, bool water, GroundColumn ground = null)
        {
            Height = height;
            Water = water;
            Ground = ground;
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
    /// in docs/design/UNDERGROUND.md. Depths follow the soil and rock at each support (<see cref="PileDepths"/>, #1716);
    /// where they are not known the ground is taken to be even: a few metres of soft soil over firm, and a layer that
    /// carries piles at 20 to 25 m. Pure arithmetic: the same on every machine.
    /// </summary>
    public static class BridgeFoundations
    {
        /// <summary>Spans whose ends are this near each other stand on one support, metres (as the bridges are drawn).</summary>
        const float Joined = 0.01f;

        /// <summary>How far beyond its tower a suspension bridge's cables come down where the bridge goes on, as a share of the main span (as they are drawn).</summary>
        public const float BackStay = 0.35f;

        /// <summary>Largest deck area on a pier that stands on a spread footing, m², and its tallest height, metres.</summary>
        const float SpreadArea = 360f, SpreadHeight = 15f;

        /// <summary>
        /// Whether a pier stands on a spread footing instead of piles: a road's only (no rails, no second level), on dry
        /// ground that carries it, not tall, and with little deck to carry. A metro then passes under it.
        /// </summary>
        public static bool IsSpread(float width, float span, BridgeStand stand, bool rail) =>
            !rail && !stand.Water && width * span <= SpreadArea && stand.Height <= SpreadHeight
            && (stand.Ground == null || PileDepths.Footing(stand.Ground, PileDepths.Firm, PierLength(span), out _));

        /// <summary>The length along the bridge of a pier's foundation.</summary>
        static float PierLength(float span) => 2f + 0.1f * span;

        /// <summary>The foundation of a monorail's pier, or of one leg of a suspended line's (#1716).</summary>
        public static BridgeFoundationSize Monorail(BridgeStand stand) => Size(BridgeSupport.Monorail, 0f, 0f, stand, rail: true, spread: false);

        /// <summary>How deep a small footing goes; as <see cref="Deep"/> where the ground does not carry it.</summary>
        static float Footing(BridgeStand stand, float along, float piles)
        {
            if (stand.Ground == null) return 2.5f;
            return PileDepths.Footing(stand.Ground, PileDepths.Firm, along, out float depth) ? depth : Deep(stand, along, piles, 0f);
        }

        /// <summary>
        /// How deep a heavy foundation goes: a footing on sound rock near the surface, else piles that are
        /// <paramref name="piles"/> metres deep in even ground, below <paramref name="scour"/> metres a river may wash away.
        /// </summary>
        static float Deep(BridgeStand stand, float along, float piles, float scour)
        {
            if (stand.Ground == null) return piles + scour;
            return PileDepths.Footing(stand.Ground, PileDepths.SoundRock, along, out float depth)
                ? depth
                : Math.Max(PileDepths.Thickness(along), PileDepths.Piles(stand.Ground, piles, scour));
        }

        /// <summary>How large and deep the foundation of a support is.</summary>
        /// <param name="support">What stands on it.</param>
        /// <param name="width">The deck's whole width, metres; of all decks side by side on the structure.</param>
        /// <param name="span">The span that decides (<see cref="BridgeFooting.Span"/>), metres.</param>
        /// <param name="stand">The ground there.</param>
        /// <param name="rail">Whether the structure carries rails, or a second level.</param>
        /// <param name="spread">Whether it stands on a spread footing (<see cref="IsSpread"/>); an abutment does when the pier next to it does.</param>
        public static BridgeFoundationSize Size(BridgeSupport support, float width, float span, BridgeStand stand, bool rail, bool spread)
        {
            float scour = stand.Water ? 5f : 0f, along = PierLength(span);
            float piles = Clamp(18f + 0.1f * span, 20f, 45f);
            switch (support)
            {
                case BridgeSupport.Monorail:
                    return new BridgeFoundationSize(4.5f, 4.5f, Deep(stand, 4.5f, 15f, scour));
                case BridgeSupport.Movable:
                    along = Math.Max(10f, 0.15f * span);
                    return new BridgeFoundationSize(width + 4f, along, Deep(stand, along, piles, scour));
                case BridgeSupport.Pivot:
                    // As wide as the deck: the drum the span turns on stands on it, and it carries the whole span when open.
                    along = Math.Max(6f, Math.Max(width, 0.1f * span));
                    return new BridgeFoundationSize(along, along, Deep(stand, along, piles, scour));
                case BridgeSupport.Tower:
                    along = 10f + 0.03f * span;
                    return new BridgeFoundationSize(Math.Max(width + 10f, 1.2f * along), along, Deep(stand, along, Clamp(20f + 0.02f * span, 25f, 60f), 0f));
                case BridgeSupport.Anchorage:
                    along = 30f + 0.025f * span;
                    // Held by its weight and the ground around it, so it goes some way into rock too.
                    return new BridgeFoundationSize(Math.Max(width + 10f, 0.8f * along), along,
                        Math.Max(10f, PileDepths.Piles(stand.Ground, Clamp(15f + 0.02f * span, 20f, 55f), 0f)));
                case BridgeSupport.Springing:
                    along = 4f + 0.05f * span;
                    float cut = Clamp(4f + 0.03f * span, 5f, 20f) + scour; // into good ground; on piles where there is none
                    return new BridgeFoundationSize(width + along, along, stand.Ground == null ? cut : Math.Max(cut, Deep(stand, along, piles, scour)));
                case BridgeSupport.Abutment:
                    along = Math.Max(3f, 0.5f * stand.Height);
                    return new BridgeFoundationSize(width, along, spread ? Footing(stand, along, 0.6f * piles) : Deep(stand, along, 0.6f * piles, 0f));
                default:
                    return spread
                        ? new BridgeFoundationSize(0.6f * width + 2f, along, Footing(stand, along, piles))
                        : new BridgeFoundationSize(Math.Max(0.6f * width + 2f, 1.5f * along), along, Deep(stand, along, piles, scour));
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
        /// listed; nor for a self-anchored bridge or a light footbridge, which need none (#1765). A swing span has one more under
        /// its middle, the pier it turns on (#1716), and one with two arms has one under each, which stand further in under a road
        /// of <paramref name="width"/> metres. Spans are in metres along the road, in order; a gap between two is road on the ground.
        /// </summary>
        public static void Footings(IReadOnlyList<BridgeSpan> spans, List<BridgeFooting> into, float width = 0f)
        {
            for (int first = 0; first < spans.Count;)
            {
                int last = first;
                while (last < spans.Count - 1 && Math.Abs(spans[last + 1].From - spans[last].To) < Joined) last++;

                float from = spans[first].From, to = spans[last].To, anchorFrom = 0f, anchorTo = 0f;
                for (int i = first; i <= last; i++)
                {
                    BridgeSpan s = spans[i];
                    if (s.Type != BridgeType.Suspension || s.Form != BridgeForm.Standard) continue;
                    if (i > first && s.From - s.Length * BackStay <= from) anchorFrom = Math.Max(anchorFrom, s.Length);
                    if (i < last && s.To + s.Length * BackStay >= to) anchorTo = Math.Max(anchorTo, s.Length);
                }

                into.Add(End(from, spans[first], anchorFrom, true));
                AddPivot(spans[first], into, width);
                for (int i = first + 1; i <= last; i++)
                {
                    BridgeSpan a = spans[i - 1], b = spans[i];
                    BridgeSupport sa = Under(a, true), sb = Under(b, false), support = sa > sb ? sa : sb;

                    // A tower and a springing go by the spans that need them, a pier by the longer.
                    bool own = support == BridgeSupport.Tower || support == BridgeSupport.Springing;
                    float span = own && sa != support ? b.Length : own && sb != support ? a.Length : Math.Max(a.Length, b.Length);
                    into.Add(new BridgeFooting(b.From, support, span));
                    AddPivot(b, into, width);
                }

                into.Add(End(to, spans[last], anchorTo, false));
                first = last + 1;
            }
        }

        /// <summary>The pier a swing span turns on, under its middle, or the two of a span with two arms.</summary>
        static void AddPivot(in BridgeSpan span, List<BridgeFooting> into, float width)
        {
            if (span.Type == BridgeType.Swing && span.Form == BridgeForm.DoubleSwing)
            {
                float off = MovableMotion.Pivot(span.Length, width * 0.5f);
                into.Add(new BridgeFooting(span.From + off, BridgeSupport.Pivot, span.Length * 0.5f));
                into.Add(new BridgeFooting(span.To - off, BridgeSupport.Pivot, span.Length * 0.5f));
            }
            else if (span.Type == BridgeType.Swing) into.Add(new BridgeFooting((span.From + span.To) * 0.5f, BridgeSupport.Pivot, span.Length));
        }

        /// <summary>The support at the end of a run of spans: an anchorage for a main span of <paramref name="anchored"/> metres (0: none), what the last span needs, or an abutment.</summary>
        static BridgeFooting End(float along, in BridgeSpan span, float anchored, bool starts)
        {
            if (anchored > 0f) return new BridgeFooting(along, BridgeSupport.Anchorage, anchored, span.Length, starts);
            BridgeSupport under = Under(span, !starts);
            return new BridgeFooting(along, under == BridgeSupport.Pier ? BridgeSupport.Abutment : under, span.Length, span.Length, starts);
        }

        /// <summary>What a span needs at one of its ends.</summary>
        static BridgeSupport Under(in BridgeSpan span, bool end)
        {
            switch (span.Type)
            {
                case BridgeType.CableStayed:
                case BridgeType.Suspension:
                    return BridgeTowers.Stands(span, end) ? BridgeSupport.Tower : BridgeSupport.Pier;
                case BridgeType.Arch when BridgeArchShape.Springs(span.Form, span.Above): // a tied arch over the deck does not push outwards: ordinary piers
                    return BridgeSupport.Springing;
                default:
                    return span.Type.IsMovable() ? BridgeSupport.Movable : BridgeSupport.Pier;
            }
        }

        static float Clamp(float v, float min, float max) => Math.Max(min, Math.Min(max, v));
    }
}
