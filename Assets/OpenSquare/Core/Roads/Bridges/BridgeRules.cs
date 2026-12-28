using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>
    /// What bridges can do and cost: the designs (<see cref="Forms"/>), each with
    /// its longest span, price, depth and height, where piers may stand, and how
    /// much headroom boats get. European defaults; a ruleset's
    /// <c>bridges</c> table overrides them (see docs/RULESETS.md). All metres
    /// and euros, at true scale.
    /// </summary>
    public sealed class BridgeRules
    {
        /// <summary>The rules in force; the defaults until a ruleset sets them.</summary>
        public static BridgeRules Current
        {
            get => s_Current ??= Default();
            set => s_Current = value;
        }

        static BridgeRules s_Current;

        /// <summary>A road at least this high above the ground goes on a bridge; lower down an embankment is cheaper.</summary>
        public float ViaductFrom = 6f;

        /// <summary>Shortest span: piers closer than this are merged.</summary>
        public float MinSpan = 12f;

        /// <summary>Distance between piers of a low viaduct, metres.</summary>
        public float ViaductSpacing = 30f;

        /// <summary>A pier keeps at least this far from a road, rail, building or channel it may not stand on.</summary>
        public float PierMargin = 2f;

        /// <summary>
        /// Widest clear distance between the legs of a portal over a street or track, metres, and its greatest height. One
        /// built example, not a code's limit: the portal beam of the Mumbai to Ahmedabad railway at Maninagar, Ahmedabad,
        /// is 34 m long on piers about 15 m high (DeshGujarat, 8 April 2026), less the two legs under it as drawn here.
        /// </summary>
        public float PortalClear = 29f, PortalHeight = 15f;

        /// <summary>
        /// How deep a portal's beam is for each metre between its legs' middles: 9 ft for a span of about 93 ft in the straddle
        /// bent of Indianapolis' North Split (ASPIRE, summer 2024); never less than <see cref="PierRoom.BeamDepth"/>.
        /// </summary>
        public float PortalBeam = 0.097f;

        /// <summary>How deep the beam of a portal is whose legs stand <paramref name="apart"/> metres from each other, middle to middle.</summary>
        public float PortalBeamDepth(float apart) => Math.Max(PierRoom.BeamDepth, PortalBeam * apart);

        /// <summary>Headroom over a roof, so a deck never rests on a building.</summary>
        public float BuildingClearance = 2.5f;

        /// <summary>
        /// Clear height over a path for walking and cycling under a bridge, metres, where the ruleset names no
        /// footway class of its own: what the United Kingdom's design manual asks over a cycle track in an
        /// underbridge 23 m long or more (CD 195, table E/4.35, desirable minimum; walkers need 2.6 m there, CD 143).
        /// </summary>
        public float PathClearance = 2.7f;

        /// <summary>The steepest a path for walking and cycling climbs on a bridge, rise over run: 1 in 12, past which the United
        /// Kingdom's design manual permits no footbridge ramp (CD 353). Steps are not held to it.</summary>
        public float PathMaxGrade = 1f / 12f;

        /// <summary>
        /// The steel track beam that carries a straddled monorail over what its concrete beam is too short for: its longest
        /// span, its depth (that much at its longest span, never less than the least) and the width of each track's beam,
        /// metres. Osaka Monorail: up to 48 m as single spans, 2.25 to 3.3 m deep, on beams 0.85 m wide.
        /// </summary>
        public float TrackBeamSpan = 48f, TrackBeamDepth = 3.3f, TrackBeamDepthLeast = 2.25f, TrackBeamWidth = 0.85f;

        /// <summary>How deep a steel track beam of this span is, metres.</summary>
        public float TrackBeamDepthAt(float span) => Math.Max(TrackBeamDepthLeast, TrackBeamDepth * Math.Min(1f, span / Math.Max(1f, TrackBeamSpan)));

        /// <summary>Least gap between still water and the deck's underside where boats do not pass.</summary>
        public float Freeboard = 1f;

        /// <summary>Added to a square metre's price for each metre the deck stands above the ground (taller piers), up to the first of <see cref="PierHeights"/>.</summary>
        public double PerMetreHigh = 60.0;

        /// <summary>
        /// What a metre of a tall pier costs against one of a low pier, by the height of the deck: the price of a metre
        /// between two heights lies between theirs, and stays the last one's over it (#1765).
        /// </summary>
        public PierHeight[] PierHeights = { new PierHeight(10f, 1f), new PierHeight(15f, 1.11f), new PierHeight(20f, 1.34f), new PierHeight(25f, 1.49f) };

        /// <summary>One height of a deck, metres, and what a metre of its piers costs against a low one's.</summary>
        public struct PierHeight
        {
            public float Height, Factor;

            public PierHeight(float height, float factor)
            {
                Height = height;
                Factor = factor;
            }
        }

        /// <summary>What a square metre of deck for trains costs against one for a road, and one for people on foot and cycles only.</summary>
        public double RailFactor = 1.23, FootFactor = 1.57;

        /// <summary>Price of a foundation for one pier standing in water (cofferdam, piles).</summary>
        public double WaterPierCost = 900_000.0;

        /// <summary>
        /// The designs that can be built (#1765): their longest spans, prices, depths and heights. Looked up by
        /// <see cref="FormOf"/>, never by place.
        /// </summary>
        public BridgeFormSpec[] Forms = BridgeFormSpec.Defaults();

        /// <summary>How far a road may bow from the straight line between a span's ends and still count as straight (<see cref="BridgeFormSpec.StraightOnly"/>), metres.</summary>
        public float StraightWithin = 0.5f;

        /// <summary>
        /// A cable of the national grid is laid only over a large bridge (<see cref="BridgeLines"/>): one this long from
        /// abutment to abutment, or with a span this long, metres. A large bridge in China's design code for highway
        /// bridges (JTG D60-2004, table 1.0.11).
        /// </summary>
        public float TransmissionLength = 100f, TransmissionSpan = 40f;

        /// <summary>A gas main may also hang under or beside a closed box and lie in a masonry bridge's fill, as some countries let it (docs/RULESETS.md, "Bridges").</summary>
        public bool GasUnderClosedDecks;

        /// <summary>
        /// Movable bridges (#39): the least gap between still water and a closed
        /// movable span's underside. Boats taller than that ask it to open; the
        /// channel's own headroom is not needed under it, so it can stay low and cheap.
        /// </summary>
        public float MovableClosedClearance = 4f;

        /// <summary>A vertical lift span's rise from closed to open, metres (its towers stand this much higher); bascules and swings open to the sky.</summary>
        public float LiftRise = 40f;

        /// <summary>Price of the machinery of one movable span (motors, counterweights, controls, barriers and lights), euros.</summary>
        public double MovableMachineryCost = 4_000_000.0;

        /// <summary>
        /// Navigation classes by width of water crossed, narrowest first: water at
        /// least <see cref="NavigationClass.Width"/> wide keeps a channel that wide
        /// free of piers, with that headroom above the water.
        /// </summary>
        public NavigationClass[] Navigation =
        {
            new NavigationClass(25f, 5f, 0.6f, 40f),    // canals and small rivers: pleasure boats
            new NavigationClass(80f, 9.1f, 0.5f, 80f),  // rivers: barges (Rhine headroom)
            new NavigationClass(300f, 25f, 0.4f, 200f), // big rivers and estuaries: coasters
            new NavigationClass(1_000f, 45f, 0.3f, 300f), // estuaries and the sea: ships
        };

        /// <summary>One navigation class: the narrowest water it applies to, its headroom, and its channel.</summary>
        public struct NavigationClass
        {
            public float Width;
            public float Clearance;

            /// <summary>Share of the water's width kept free of piers...</summary>
            public float ChannelShare;

            /// <summary>...up to this many metres.</summary>
            public float MaxChannel;

            public NavigationClass(float width, float clearance, float channelShare, float maxChannel)
            {
                Width = width;
                Clearance = clearance;
                ChannelShare = channelShare;
                MaxChannel = maxChannel;
            }
        }

        public static BridgeRules Default() => new BridgeRules();

        public BridgeRules Clone()
        {
            var c = (BridgeRules)MemberwiseClone();
            c.Forms = new BridgeFormSpec[Forms.Length];
            for (int i = 0; i < Forms.Length; i++) c.Forms[i] = Forms[i].Clone();
            c.Navigation = (NavigationClass[])Navigation.Clone();
            c.PierHeights = (PierHeight[])PierHeights.Clone();
            return c;
        }

        /// <summary>
        /// A design by its family and form. One these rules do not know (a save from a newer game) is taken as its
        /// family's own first design, and a family they do not know as a viaduct.
        /// </summary>
        public BridgeFormSpec FormOf(BridgeType type, BridgeForm form = BridgeForm.Standard)
        {
            BridgeFormSpec standard = null;
            foreach (BridgeFormSpec f in Forms)
            {
                if (f.Family != type) continue;
                if (f.Form == form) return f;
                if (f.Form == BridgeForm.Standard) standard = f;
            }

            return standard ?? (type == BridgeType.Viaduct ? throw new InvalidOperationException("bridge rules without a viaduct") : FormOf(BridgeType.Viaduct));
        }

        /// <summary>A design by its name in a ruleset or the console, null when there is none.</summary>
        public BridgeFormSpec FormByKey(string key)
        {
            foreach (BridgeFormSpec f in Forms)
            {
                if (string.Equals(f.Key, key, StringComparison.OrdinalIgnoreCase)) return f;
            }

            return null;
        }

        public float MaxSpanOf(BridgeType type, BridgeForm form = BridgeForm.Standard) => FormOf(type, form).MaxSpan;
        public float PreferredMainOf(BridgeType type, BridgeForm form = BridgeForm.Standard) => FormOf(type, form).MainSpan;
        public double CostOf(BridgeType type, BridgeForm form = BridgeForm.Standard) => CostOf(FormOf(type, form));

        /// <summary>Price of a square metre of a design's deck at a short span, euros: its own, or its ratio to the plain viaduct's.</summary>
        public double CostOf(BridgeFormSpec form) =>
            form.CostPerSquareMetre > 0.0 || form.PriceRatio <= 0.0 ? form.CostPerSquareMetre : Math.Round(form.PriceRatio * FormOf(BridgeType.Viaduct).CostPerSquareMetre);

        /// <summary>What a deck costs for what it carries, against one for a road; 1 for a design priced for its use already.</summary>
        public double LoadFactor(BridgeFormSpec form, BridgeLoads loads)
        {
            if (form.PricedForItsUse) return 1.0;
            if ((loads & (BridgeLoads.Rail | BridgeLoads.HighSpeed | BridgeLoads.Funicular)) != 0) return RailFactor;
            return loads == BridgeLoads.Foot ? FootFactor : 1.0;
        }

        /// <summary>What the piers add to a square metre's price where the deck stands this high above the ground, euros.</summary>
        public double PierCost(float height)
        {
            if (height <= 0f) return 0.0;
            double factor = PierHeights.Length > 0 ? PierHeights[0].Factor : 1.0;
            for (int i = 0; i < PierHeights.Length; i++)
            {
                PierHeight at = PierHeights[i];
                if (height >= at.Height)
                {
                    factor = at.Factor;
                    continue;
                }

                if (i == 0) break;
                PierHeight before = PierHeights[i - 1];
                factor = before.Factor + (at.Factor - before.Factor) * (height - before.Height) / Math.Max(0.01, at.Height - before.Height);
                break;
            }

            return PerMetreHigh * height * factor;
        }

        /// <summary>Days to set up the site of a design, or <paramref name="usual"/> (its family's, in the road works' rules) where it has none of its own.</summary>
        public int SetupDaysOf(BridgeType type, BridgeForm form, int usual)
        {
            int own = FormOf(type, form).SetupDays;
            return own > 0 ? own : usual;
        }

        /// <summary>Upkeep of a design, cents a square metre a year, or <paramref name="usual"/> (its family's, in the upkeep rules) where it has none of its own.</summary>
        public long UpkeepCentsOf(BridgeType type, BridgeForm form, long usual)
        {
            BridgeFormSpec spec = FormOf(type, form);
            if (spec.UpkeepCents > 0) return spec.UpkeepCents;
            return spec.UpkeepPercent > 0.0 ? (long)Math.Round(CostOf(spec) * spec.UpkeepPercent) : usual;
        }

        /// <summary>Years a design lasts, or <paramref name="usual"/> (the upkeep rules') where it has none of its own.</summary>
        public double LifeYearsOf(BridgeType type, BridgeForm form, double usual)
        {
            int own = FormOf(type, form).LifeYears;
            return own > 0 ? own : usual;
        }

        /// <summary>Distance between piers of a viaduct whose deck stands this high: 30 m low down, longer for tall piers.</summary>
        public float SpacingAt(float height) => Math.Max(ViaductSpacing, Math.Min(70f, ViaductSpacing + (height - 15f)));

        /// <summary>
        /// Depth from the road surface to the underside of the deck at mid-span,
        /// where boats and lorries pass under it.
        /// </summary>
        public float DepthAt(BridgeType type, float span, BridgeForm form = BridgeForm.Standard) => FormOf(type, form).DepthAt(span);

        /// <summary>
        /// How deep the thinnest deck of any design is, metres. A road nearer than that over another's clear height passes over it
        /// on no bridge; whether the bridge it gets clears it is the designer's to say.
        /// </summary>
        public float ThinnestDeck()
        {
            float least = float.PositiveInfinity;
            foreach (BridgeFormSpec form in Forms) least = Math.Min(least, form.DepthLeast);
            return least;
        }

        /// <summary>Depth of a deck over its piers (deeper for a haunched girder), metres.</summary>
        public float DepthOverPier(BridgeType type, float span, BridgeForm form = BridgeForm.Standard) => FormOf(type, form).DepthOverPier(span);

        /// <summary>Rise of an arch from its springings to its crown.</summary>
        public float ArchRise(float span, BridgeForm form = BridgeForm.Standard) => FormOf(BridgeType.Arch, form).RiseAt(span);

        /// <summary>Height of a pylon or tower above the deck.</summary>
        public float TowerHeight(BridgeType type, float span, BridgeForm form = BridgeForm.Standard) =>
            type == BridgeType.VerticalLift ? LiftRise + 6f : span * FormOf(type, form).TowerShare;

        /// <summary>Sag of a suspension bridge's main cable below its tower tops.</summary>
        public float CableSag(float span, BridgeForm form = BridgeForm.Standard) => FormOf(BridgeType.Suspension, form).SagAt(span);

        /// <summary>Half the length of deck a tower stands over at each end of its span, metres (for <see cref="SuperstructureAt"/>).</summary>
        public const float TowerReach = 15f;

        /// <summary>
        /// How far a span's structure rises over its deck at a point
        /// <paramref name="along"/> metres from the span's start, metres
        /// (issue #573, for height limits): the towers of a cable-stayed,
        /// suspension or lift span near its ends, the stays falling to the
        /// deck mid-span, a suspension bridge's main cable, a tied arch's
        /// crown; 0 for spans with nothing over the deck.
        /// </summary>
        public float SuperstructureAt(in BridgeSpan span, float along)
        {
            float length = span.Length;
            if (length <= 0f) return 0f;
            float u = Math.Max(0f, Math.Min(1f, along / length));
            bool atTower = along <= TowerReach || along >= length - TowerReach;
            float tower = TowerHeight(span.Type, length, span.Form);
            switch (span.Type)
            {
                case BridgeType.Arch:
                    return BridgeArchShape.Over(FormOf(span.Type, span.Form), length, span.Above, 2f * u - 1f);
                case BridgeType.CableStayed:
                    return atTower ? tower : tower * Math.Abs(2f * u - 1f);
                case BridgeType.Suspension:
                    float w = 2f * u - 1f;
                    return atTower ? tower : Math.Max(0f, tower - CableSag(length, span.Form) * (1f - w * w));
                case BridgeType.VerticalLift:
                    return atTower ? tower : 0f;
                case BridgeType.Bascule when span.Form == BridgeForm.Standard:
                    return 0.5f * length; // each of its two leaves is half the span, and stands nearly upright when open (#1765)
                default:
                    BridgeFormSpec spec = FormOf(span.Type, span.Form);
                    float beside = spec.HeightAt(length); // trusses beside the deck
                    return MovableMotion.Has(span.Form) ? Math.Max(beside, MovableMotion.Highest(new MovableFrame(span.Form, length, 0f, spec.DepthAt(length)))) : beside;
            }
        }

        /// <summary>
        /// The same for a span among its neighbours (in order along the road), which decide how tall a cantilever truss is
        /// at each of its ends (<see cref="TrussTop"/>, #1765).
        /// </summary>
        public float SuperstructureAt(IReadOnlyList<BridgeSpan> spans, int index, float along) =>
            IsCantileverTruss(spans[index]) ? TrussTop(spans, index, along) : SuperstructureAt(spans[index], along);

        /// <summary>The part of a cantilever bridge's main span that hangs between its arms (Quebec: 195 of 549 m, docs/RULESETS.md).</summary>
        const float SuspendedShare = 0.355f;

        static bool IsCantileverTruss(in BridgeSpan span) => span.Type == BridgeType.Girder && span.Form == BridgeForm.CantileverTruss;

        /// <summary>
        /// How far a cantilever truss reaches over the road at a point <paramref name="along"/> metres from its span's start.
        /// Tallest over a pier where two of its spans meet, by the longer of them (<see cref="BridgeFormSpec.HeightAt"/>);
        /// between two such piers it falls to the height of an ordinary truss as long as the hung part, and beyond the last
        /// to the least height at the end that is held down. One that stands alone is as tall as an ordinary truss.
        /// </summary>
        public float TrussTop(IReadOnlyList<BridgeSpan> spans, int index, float along)
        {
            BridgeSpan span = spans[index];
            BridgeFormSpec spec = FormOf(span.Type, span.Form), plain = FormOf(BridgeType.Girder, BridgeForm.ThroughTruss);
            float length = Math.Max(0.01f, span.Length), d = Math.Max(0f, Math.Min(length, along));
            float before = Tower(index - 1), after = Tower(index + 1);
            if (before <= 0f && after <= 0f) return Math.Max(spec.HeightLeast, plain.HeightAt(length));
            if (before > 0f && after > 0f)
            {
                bool near = d < length * 0.5f;
                float arm = length * (1f - SuspendedShare) * 0.5f;
                return Arm(near ? before : after, Math.Max(spec.HeightLeast, plain.HeightAt(length * SuspendedShare)), (near ? d : length - d) / arm);
            }

            return before > 0f ? Arm(before, spec.HeightLeast, d / length) : Arm(after, spec.HeightLeast, (length - d) / length);

            float Tower(int other)
            {
                if (other < 0 || other >= spans.Count || !IsCantileverTruss(spans[other])) return 0f;
                bool joined = Math.Abs(other < index ? spans[other].To - span.From : spans[other].From - span.To) < 0.01f;
                return joined ? spec.HeightAt(Math.Max(length, spans[other].Length)) : 0f;
            }

            // The upper chord hangs a little between its high and its low end, as a cable would.
            static float Arm(float high, float low, float u)
            {
                float left = 1f - Math.Min(1f, u);
                return low + Math.Max(0f, high - low) * left * (float)Math.Sqrt(left);
            }
        }

        /// <summary>
        /// Whether a span of a steel trestle is one over a tower, its two supports braced together (#1765): of its design,
        /// between two others of it that are much longer. Nothing may pass under it.
        /// </summary>
        public static bool IsTowerSpan(IReadOnlyList<BridgeSpan> spans, int index)
        {
            if (index <= 0 || index >= spans.Count - 1) return false;
            BridgeSpan span = spans[index], before = spans[index - 1], after = spans[index + 1];
            return IsTrestle(span) && IsTrestle(before) && IsTrestle(after) && Math.Abs(before.To - span.From) < 0.01f && Math.Abs(after.From - span.To) < 0.01f
                && span.Length < 0.7f * Math.Min(before.Length, after.Length);

            static bool IsTrestle(in BridgeSpan s) => s.Type == BridgeType.Girder && s.Form == BridgeForm.SteelTrestle;
        }

        /// <summary>
        /// Headroom over still water under a movable span when open (#39):
        /// unlimited (+infinity) for a bascule or a swing, the closed headroom
        /// plus the lift's rise for a vertical lift. Fixed spans do not open: their closed headroom.
        /// </summary>
        public float OpenClearance(BridgeType type, float closedClearance) => type switch
        {
            BridgeType.Bascule or BridgeType.Swing => float.PositiveInfinity,
            BridgeType.VerticalLift => closedClearance + LiftRise,
            _ => closedClearance,
        };

        /// <summary>
        /// The same for a design that opens in a way of its own (#1765): a tilting bridge lifts its deck so far and no further, by how far
        /// the road bows (<see cref="MovableMotion.Gain"/>). <paramref name="bow"/>: how far the road's middle lies beside the line between the span's ends.
        /// </summary>
        public float OpenClearance(in BridgeSpan span, float closedClearance, float width, float bow) =>
            span.Form == BridgeForm.Tilt
                ? closedClearance + MovableMotion.Gain(new MovableFrame(span.Form, span.Length, width * 0.5f, DepthAt(span.Type, span.Length, span.Form), bow))
                : OpenClearance(span.Type, closedClearance);

        /// <summary>The navigation class of water this wide, or null for water too narrow for boats.</summary>
        public NavigationClass? NavigationFor(float width)
        {
            NavigationClass? found = null;
            foreach (NavigationClass c in Navigation)
            {
                if (width >= c.Width && (found == null || c.Width >= found.Value.Width)) found = c;
            }

            return found;
        }

        /// <summary>Price of one span in a game: deck area by design, span and what it carries, more the taller its piers.</summary>
        public double SpanCost(BridgeType type, float span, float width, float meanHeight, BridgeForm form = BridgeForm.Standard, BridgeLoads loads = BridgeLoads.None)
        {
            BridgeFormSpec spec = FormOf(type, form);
            double perSquareMetre = CostOf(spec) * (1.0 + spec.LongSpanShare * Math.Min(1.0, span / Math.Max(1f, spec.MaxSpan))) * LoadFactor(spec, loads);
            return span * (double)width * (perSquareMetre + PierCost(meanHeight));
        }
    }
}
