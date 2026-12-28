using System;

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

        /// <summary>Headroom over a roof, so a deck never rests on a building.</summary>
        public float BuildingClearance = 2.5f;

        /// <summary>Least gap between still water and the deck's underside where boats do not pass.</summary>
        public float Freeboard = 1f;

        /// <summary>Added to a square metre's price for each metre the deck stands above the ground (taller piers).</summary>
        public double PerMetreHigh = 60.0;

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
        public double CostOf(BridgeType type, BridgeForm form = BridgeForm.Standard) => FormOf(type, form).CostPerSquareMetre;

        /// <summary>Days to set up the site of a design, or <paramref name="usual"/> (its family's, in the road works' rules) where it has none of its own.</summary>
        public int SetupDaysOf(BridgeType type, BridgeForm form, int usual)
        {
            int own = FormOf(type, form).SetupDays;
            return own > 0 ? own : usual;
        }

        /// <summary>Upkeep of a design, cents a square metre a year, or <paramref name="usual"/> (its family's, in the upkeep rules) where it has none of its own.</summary>
        public long UpkeepCentsOf(BridgeType type, BridgeForm form, long usual)
        {
            long own = FormOf(type, form).UpkeepCents;
            return own > 0 ? own : usual;
        }

        /// <summary>Distance between piers of a viaduct whose deck stands this high: 30 m low down, longer for tall piers.</summary>
        public float SpacingAt(float height) => Math.Max(ViaductSpacing, Math.Min(70f, ViaductSpacing + (height - 15f)));

        /// <summary>
        /// Depth from the road surface to the underside of the deck at mid-span,
        /// where boats and lorries pass under it.
        /// </summary>
        public float DepthAt(BridgeType type, float span, BridgeForm form = BridgeForm.Standard) => FormOf(type, form).DepthAt(span);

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
                    return span.Above ? ArchRise(length, span.Form) * 4f * u * (1f - u) : 0f;
                case BridgeType.CableStayed:
                    return atTower ? tower : tower * Math.Abs(2f * u - 1f);
                case BridgeType.Suspension:
                    float w = 2f * u - 1f;
                    return atTower ? tower : Math.Max(0f, tower - CableSag(length, span.Form) * (1f - w * w));
                case BridgeType.VerticalLift:
                    return atTower ? tower : 0f;
                default:
                    return 0f;
            }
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

        /// <summary>Price of one span in a game: deck area by design and span, more the taller its piers.</summary>
        public double SpanCost(BridgeType type, float span, float width, float meanHeight, BridgeForm form = BridgeForm.Standard)
        {
            BridgeFormSpec spec = FormOf(type, form);
            double perSquareMetre = spec.CostPerSquareMetre * (1.0 + spec.LongSpanShare * Math.Min(1.0, span / Math.Max(1f, spec.MaxSpan)));

            return span * (double)width * (perSquareMetre + PerMetreHigh * Math.Max(0f, meanHeight));
        }
    }
}
