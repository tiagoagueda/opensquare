using System;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>
    /// What building some bridges involves, for their build time
    /// (<see cref="RoadWorksRules.BuildDays"/>, #153): how many bridges (two
    /// abutments each), their deck, how much of it is long spans, their piers
    /// (how many, how tall in all, how many stand in water) and the longest
    /// span. Adds up over the pieces of a road. Plain data.
    /// </summary>
    public struct BridgeQuantities
    {
        /// <summary>Bridges (each between two abutments).</summary>
        public int Count;

        /// <summary>Length on bridges, metres.</summary>
        public double Length;

        /// <summary>Deck, square metres.</summary>
        public double DeckArea;

        /// <summary>Of <see cref="DeckArea"/>, spans longer than a plain viaduct's (girder, arch, cable-stayed, suspension).</summary>
        public double LongSpanDeckArea;

        /// <summary>Piers between the abutments.</summary>
        public int Piers;

        /// <summary>Height of all the piers together, metres.</summary>
        public double PierMetres;

        /// <summary>Of <see cref="Piers"/>, those standing in water (a cofferdam and a foundation in the bed each).</summary>
        public int PiersInWater;

        /// <summary>The longest span that is not a plain viaduct's, metres (0 when all are viaduct spans).</summary>
        public double MainSpan;

        /// <summary>The most demanding type among the spans (the site is set up for it).</summary>
        public BridgeType Top;

        /// <summary>Its design (#1765): of several as demanding, the one whose site takes longest to set up.</summary>
        public BridgeForm TopForm;

        /// <summary>Counts a span's design, or another bridge's, towards the most demanding one.</summary>
        public void Take(BridgeType type, BridgeForm form)
        {
            int more = type.Demand().CompareTo(Top.Demand());
            BridgeRules rules = BridgeRules.Current;
            if (more > 0 || (more == 0 && rules.SetupDaysOf(type, form, 0) > rules.SetupDaysOf(Top, TopForm, 0))) (Top, TopForm) = (type, form);
        }

        public static BridgeQuantities operator +(BridgeQuantities a, BridgeQuantities b)
        {
            BridgeQuantities both = Together(a, b);
            both.Take(b.Top, b.TopForm);
            return both;
        }

        static BridgeQuantities Together(in BridgeQuantities a, in BridgeQuantities b) => new BridgeQuantities
        {
            Count = a.Count + b.Count,
            Length = a.Length + b.Length,
            DeckArea = a.DeckArea + b.DeckArea,
            LongSpanDeckArea = a.LongSpanDeckArea + b.LongSpanDeckArea,
            Piers = a.Piers + b.Piers,
            PierMetres = a.PierMetres + b.PierMetres,
            PiersInWater = a.PiersInWater + b.PiersInWater,
            MainSpan = Math.Max(a.MainSpan, b.MainSpan),
            Top = a.Top,
            TopForm = a.TopForm,
        };

        /// <summary>The quantities of one designed bridge.</summary>
        public static BridgeQuantities Of(BridgeStructure s)
        {
            var q = new BridgeQuantities
            {
                Count = 1,
                Length = s.Length,
                DeckArea = s.DeckArea,
                LongSpanDeckArea = s.LongSpanDeckArea,
                Piers = Math.Max(0, s.Spans.Count - 1),
                PierMetres = s.PierMetres,
                PiersInWater = s.PiersInWater,
            };
            foreach (BridgeSpan span in s.Spans)
            {
                q.Take(span.Type, span.Form);
                if (span.Type != BridgeType.Viaduct) q.MainSpan = Math.Max(q.MainSpan, span.Length);
            }

            return q;
        }
    }

    /// <summary>Works the roads department has under way on a bridge. Saved as a byte: append only.</summary>
    public enum BridgeWorksKind : byte
    {
        None,

        /// <summary>A principal inspection: under-bridge units and lane closures for a day or a few.</summary>
        Inspection,

        /// <summary>Structural repairs: concrete, steel, corrosion protection.</summary>
        Repair,

        /// <summary>Worn parts renewed (<see cref="BridgeCell.Renewing"/>, #1765).</summary>
        Renewal,

        /// <summary>Its deck and structure being made wider (#1765).</summary>
        Widening,

        /// <summary>A new bridge being built in its place (#1765).</summary>
        Replacement,

        /// <summary>Being taken down: the road goes when the works end (#1765).</summary>
        Demolition,

        /// <summary>Closed for works of the player's (#1765): nothing of it changes when they end.</summary>
        Closure,

        /// <summary>Utility lines hung under it or taken out (#1765): one lane closed.</summary>
        Lines,
    }

    /// <summary>What wears out on a bridge and is renewed as a whole (#1765). Saved as a byte: flags, append only.</summary>
    [Flags]
    public enum BridgeParts : byte
    {
        None = 0,

        /// <summary>The deck slab, with the bearings under it.</summary>
        Deck = 1,

        /// <summary>The expansion joints at its ends.</summary>
        Joints = 2,

        /// <summary>What moves a bascule, swing or lift span.</summary>
        Machinery = 4,

        All = Deck | Joints | Machinery,
    }

    /// <summary>How much a bridge is kept from carrying (#1765), in rising order. Saved as a byte: append only.</summary>
    public enum BridgeLimit : byte
    {
        None,

        /// <summary>No lorries, and everyone slowly (<see cref="BridgeUpkeep.LimitedKmh"/>).</summary>
        NoLorries,

        /// <summary>As <see cref="NoLorries"/>, and only half of its lanes or tracks.</summary>
        Half,

        /// <summary>Closed.</summary>
        Closed,
    }

    /// <summary>Why a bridge is shut for some hours (#1765). Saved as a byte: append only.</summary>
    public enum BridgeShut : byte
    {
        None,

        /// <summary>Strong wind over its deck.</summary>
        Wind,

        /// <summary>Its movable span stuck.</summary>
        Machinery,

        /// <summary>Wind over its deck too strong for lorries: open to the rest.</summary>
        WindLorries,
    }

    /// <summary>The state of one segment's bridges. Part of the save.</summary>
    public struct BridgeCell
    {
        /// <summary>Calendar day it was built (or first counted: bridges in a save from before #153 count from when it was loaded).</summary>
        public long BuiltDay;

        /// <summary>Calendar day of the last principal inspection (the day it was built until the first).</summary>
        public long InspectedDay;

        /// <summary>Structural decay: 0 sound, 1 at the end of its life (<see cref="BridgeUpkeep.Condition"/> is 1 minus this).</summary>
        public float Decay;

        /// <summary>The last inspection found it in need of repair.</summary>
        public bool RepairFound;

        /// <summary>Works under way on it (the road works, #152, close its lanes).</summary>
        public BridgeWorksKind Works;

        // From here on #1765; version 2 of the save.

        /// <summary>Calendar days its deck, its joints and its machinery were last renewed (the day it was built until the first time).</summary>
        public long DeckDay, JointsDay, MachineryDay;

        /// <summary>The parts the works under way renew, and those a renewal planned for <see cref="RenewalDay"/> will.</summary>
        public BridgeParts Renewing, Planned;

        /// <summary>Calendar day a renewal is planned for; 0 for none.</summary>
        public long RenewalDay;

        /// <summary>How the renewal planned closes the bridge, as the player chose.</summary>
        public BridgeWorksWay PlannedWay;

        /// <summary>The limit the player put on it, and the one its condition asks for (<see cref="BridgeUpkeep.LimitAt"/>).</summary>
        public BridgeLimit Posted, Found;

        /// <summary>Calendar ms it is shut until, and why (<see cref="Shut"/>); 0 when it is not.</summary>
        public long ShutUntilMs;
        public BridgeShut Shut;

        /// <summary>The widest its deck was built, metres, once it was made narrower than that; 0 when it is as wide as built.</summary>
        public float BuiltWidth;

        /// <summary>
        /// The width the last works that built it more deck made it, metres (0 for none), and <see cref="BuiltWidth"/> as it was
        /// before them, for when they are undone (<see cref="Resize"/>, <see cref="Unwiden"/>).
        /// </summary>
        public float WidenedTo, BuiltBefore;

        /// <summary>Calendar day the guards that keep ships off its piers in water are ready; 0 for none.</summary>
        public long GuardsDay;

        /// <summary>The hole a flood left at its worst pier, metres, until the next repairs.</summary>
        public float Scour;

        /// <summary>
        /// Of a save from before #1765: it stays under the rules it was built under, inspected every
        /// <see cref="BridgeUpkeep.InspectionYearsBefore"/> years and with no limit for its condition, until the player
        /// orders works on it (<see cref="Ordered"/>).
        /// </summary>
        public bool Old;

        /// <summary>
        /// Of a save from before bridges had upkeep, and so <see cref="Old"/> too: it costs nothing and does not age, as in
        /// that save. Its days move on with the calendar (<see cref="Pass"/>).
        /// </summary>
        public bool Frozen;

        /// <summary>
        /// Of a save from before bridges' lines were their own (#1765): the buildings beside it take from the lines on it as they
        /// did, so none loses its supply. Works on it do not change that; a new bridge in its place has no taps.
        /// </summary>
        public bool Tapped;

        /// <summary>The utility lines being laid over it: paid for, carrying nothing until their works end.</summary>
        public Underground.BoreLineSet LinesPending;

        /// <summary>Whether the rules of its old save hold for it now. A renewal planned is an order; cancelled, they hold again.</summary>
        public readonly bool AsBefore => Old && RenewalDay == 0;

        /// <summary>Whether it costs nothing and does not age now (<see cref="Frozen"/>).</summary>
        public readonly bool Rests => Frozen && RenewalDay == 0;

        /// <summary>The player's works on it begin: the country's rules hold from now on.</summary>
        public void Ordered() => Old = Frozen = false;

        /// <summary>Its deck goes from one width to another, metres: notes how wide it was built when that is more than it now is.</summary>
        public void Resize(float was, float now)
        {
            float built = Math.Max(BuiltWidth, was);
            if (now > built + 0.01f) (WidenedTo, BuiltBefore) = (now, BuiltWidth);
            BuiltWidth = built > now + 0.01f ? built : 0f;
        }

        /// <summary>
        /// The works that made its deck <paramref name="widened"/> metres wide are undone, after <see cref="Resize"/> to what
        /// it was: it was never built that wide, and has what it had before them.
        /// </summary>
        public void Unwiden(float widened)
        {
            if (WidenedTo <= 0f || Math.Abs(WidenedTo - widened) > 0.01f) return;
            BuiltWidth = BuiltBefore;
            WidenedTo = BuiltBefore = 0f;
        }

        /// <summary>Lets days go by without making it older.</summary>
        public void Pass(int days)
        {
            BuiltDay += days;
            InspectedDay += days;
            DeckDay += days;
            JointsDay += days;
            MachineryDay += days;
        }

        /// <summary>The state of a bridge built on <paramref name="day"/>.</summary>
        public static BridgeCell New(long day) => new BridgeCell { BuiltDay = day, InspectedDay = day, DeckDay = day, JointsDay = day, MachineryDay = day };

        /// <summary>Whether its piers are guarded against ships by <paramref name="day"/>.</summary>
        public readonly bool Guarded(long day) => GuardsDay != 0 && day >= GuardsDay;

        /// <summary>
        /// The state of one bridge that two pieces are part of: the worse of the two. The older days, the lesser condition,
        /// the stricter limits, and any works, repairs or renewal waiting on either.
        /// </summary>
        public static BridgeCell Worse(in BridgeCell a, in BridgeCell b)
        {
            BridgeCell c = a;
            c.BuiltDay = Math.Min(a.BuiltDay, b.BuiltDay);
            c.InspectedDay = Math.Min(a.InspectedDay, b.InspectedDay);
            c.DeckDay = Math.Min(a.DeckDay, b.DeckDay);
            c.JointsDay = Math.Min(a.JointsDay, b.JointsDay);
            c.MachineryDay = Math.Min(a.MachineryDay, b.MachineryDay);
            c.Decay = Math.Max(a.Decay, b.Decay);
            c.RepairFound = a.RepairFound || b.RepairFound;
            if (a.Works == BridgeWorksKind.None) c.Works = b.Works;
            c.Renewing = a.Renewing | b.Renewing;
            c.Planned = a.Planned | b.Planned;
            if (a.RenewalDay == 0) c.PlannedWay = b.PlannedWay;
            c.RenewalDay = a.RenewalDay == 0 ? b.RenewalDay : b.RenewalDay == 0 ? a.RenewalDay : Math.Min(a.RenewalDay, b.RenewalDay);
            c.Posted = a.Posted > b.Posted ? a.Posted : b.Posted;
            c.Found = a.Found > b.Found ? a.Found : b.Found;
            if (b.ShutUntilMs > a.ShutUntilMs) (c.ShutUntilMs, c.Shut) = (b.ShutUntilMs, b.Shut);
            c.BuiltWidth = Math.Max(a.BuiltWidth, b.BuiltWidth);
            c.WidenedTo = Math.Max(a.WidenedTo, b.WidenedTo);
            c.BuiltBefore = Math.Max(a.BuiltBefore, b.BuiltBefore);
            c.GuardsDay = a.GuardsDay == 0 || b.GuardsDay == 0 ? 0 : Math.Max(a.GuardsDay, b.GuardsDay); // as guarded as its barest pier
            c.Scour = Math.Max(a.Scour, b.Scour);
            c.Old = a.Old || b.Old;
            c.Frozen = a.Frozen && b.Frozen;
            c.Tapped = a.Tapped || b.Tapped;
            c.LinesPending = a.LinesPending | b.LinesPending;
            return c;
        }

        /// <summary>The stricter of the two limits on it.</summary>
        public readonly BridgeLimit Limit => Posted > Found ? Posted : Found;
    }

    /// <summary>
    /// Keeping bridges and viaducts up (#153). Every bridge costs a yearly
    /// upkeep by its deck area and type, more as it ages
    /// (<see cref="UpkeepPerYearCents"/>), paid monthly by the roads
    /// department. It decays with age, faster while the department has
    /// maintenance put off; every <see cref="InspectionYears"/> years it is
    /// inspected (a short phased closure, <see cref="InspectionDays"/>, paid
    /// by deck area), and an inspection that finds it below
    /// <see cref="RepairBelow"/> leads to structural repairs: phased works
    /// for <see cref="RepairDays"/>, costing a share of building the deck
    /// anew, after which it is sound again (its age stays).
    ///
    /// Deterministic plain arithmetic; the simulation keeps a cell per
    /// segment (<c>Simulation.Roads.BridgeUpkeepSystem</c>).
    /// </summary>
    public sealed partial class BridgeUpkeep
    {
        /// <summary>Yearly upkeep of a new bridge, cents per square metre of deck, by <see cref="BridgeType"/> (about 0.8 % of building it).</summary>
        public long[] UpkeepPerSquareMetreYearCents = { 2_000, 3_000, 4_500, 6_000, 8_000, 12_000, 10_000, 12_000 }; // movable spans: their machinery too (#39)

        /// <summary>Upkeep grows with age, to this many times the new bridge's at <see cref="AgeingYears"/> and after.</summary>
        public double OldUpkeepFactor = 2.0;

        /// <summary>Years over which the upkeep grows to <see cref="OldUpkeepFactor"/>.</summary>
        public double AgeingYears = 50.0;

        /// <summary>Years from new to the end of its life with no repairs (decay 1).</summary>
        public double LifeYears = 60.0;

        /// <summary>Years between principal inspections, where the country has no interval of its own (<see cref="InspectionYearsHere"/>).</summary>
        public int InspectionYears = 6;

        /// <summary>An inspection that finds the condition below this calls for repairs.</summary>
        public float RepairBelow = 0.6f;

        /// <summary>Inspection, cents per square metre of deck.</summary>
        public long InspectionPerSquareMetreCents = 300;

        /// <summary>Deck inspected a day, square metres (at least one day).</summary>
        public double InspectedSquareMetresPerDay = 5_000.0;

        /// <summary>Structural repairs cost this share of building the deck anew (its type's price per square metre), per cent.</summary>
        public int RepairSharePercent = 12;

        /// <summary>Repairs: site set-up, days.</summary>
        public int RepairSetupDays = 14;

        /// <summary>Deck repaired a day, square metres; long spans (cables, hangers, bearings of big spans) take twice as long.</summary>
        public double RepairedSquareMetresPerDay = 60.0;

        /// <summary>The rules in force: the ruleset's (<c>bridges.upkeep</c>), or the defaults. Setting null puts the defaults back.</summary>
        public static BridgeUpkeep Current
        {
            get => s_Current;
            set => s_Current = value ?? new BridgeUpkeep();
        }

        static BridgeUpkeep s_Current = new BridgeUpkeep();

        public const double DaysPerYear = 365.0;

        /// <summary>Condition, 1 sound, 0 at the end of its life.</summary>
        public static float Condition(in BridgeCell c) => 1f - c.Decay;

        /// <summary>
        /// Yearly upkeep of <paramref name="deckArea"/> m² of a type of bridge <paramref name="ageYears"/> old, cents: its
        /// design's own (<see cref="BridgeRules.UpkeepCentsOf"/>), or the type's where that has none.
        /// </summary>
        public long UpkeepPerYearCents(BridgeType type, double deckArea, double ageYears, BridgeForm form = BridgeForm.Standard)
        {
            int t = Math.Max(0, Math.Min(UpkeepPerSquareMetreYearCents.Length - 1, (int)type));
            double age = Math.Max(0.0, Math.Min(AgeingYears, ageYears)) / Math.Max(1.0, AgeingYears);
            double factor = 1.0 + (OldUpkeepFactor - 1.0) * age;
            return (long)Math.Round(Math.Max(0.0, deckArea) * BridgeRules.Current.UpkeepCentsOf(type, form, UpkeepPerSquareMetreYearCents[t]) * factor);
        }

        /// <summary>Ages a bridge by <paramref name="days"/>, faster by <paramref name="backlog"/> (1 normal) with maintenance put off. Not while it is being repaired. <paramref name="lifeYears"/>: how long its design lasts; 0 for <see cref="LifeYears"/>.</summary>
        public void Age(ref BridgeCell c, int days, float backlog, double lifeYears = 0.0)
        {
            if (days <= 0 || c.Works == BridgeWorksKind.Repair)
            {
                return;
            }

            double rate = days / (Math.Max(1.0, lifeYears > 0.0 ? lifeYears : LifeYears) * DaysPerYear) * Math.Max(1f, backlog);
            c.Decay = (float)Math.Min(1.0, c.Decay + rate);
        }

        /// <summary>Whether a principal inspection is due on <paramref name="day"/> (none while works are under way or repairs are already called for).</summary>
        public bool InspectionDue(in BridgeCell c, long day) =>
            c.Works == BridgeWorksKind.None && !c.RepairFound && day - c.InspectedDay >= InspectionYearsOf(c) * (long)DaysPerYear;

        /// <summary>What an inspection on <paramref name="day"/> finds: records it, and calls for repairs when the condition is below <see cref="RepairBelow"/>.</summary>
        public void Inspect(ref BridgeCell c, long day)
        {
            c.InspectedDay = day;
            c.RepairFound |= Condition(c) < RepairBelow;
        }

        /// <summary>Repairs done: sound again, inspected, its age kept.</summary>
        public static void Repaired(ref BridgeCell c, long day)
        {
            c.Decay = 0f;
            c.RepairFound = false;
            c.InspectedDay = day;
            c.Scour = 0f;
            c.Works = BridgeWorksKind.None;
        }

        public long InspectionCostCents(double deckArea) => (long)Math.Round(Math.Max(0.0, deckArea) * InspectionPerSquareMetreCents);

        public int InspectionDays(double deckArea) => Math.Max(1, (int)Math.Ceiling(Math.Max(0.0, deckArea) / Math.Max(1.0, InspectedSquareMetresPerDay) - 1e-9));

        /// <summary>Structural repairs of <paramref name="deckArea"/> m² of a type and design, cents: a share of its price per square metre.</summary>
        public long RepairCostCents(BridgeType type, double deckArea, BridgeRules rules, BridgeForm form = BridgeForm.Standard)
        {
            rules ??= BridgeRules.Current;
            return (long)Math.Round(Math.Max(0.0, deckArea) * rules.CostOf(type, form) * 100.0 * RepairSharePercent / 100.0);
        }

        /// <summary>Days of structural repairs: set-up, then the deck, long spans at half the rate.</summary>
        public int RepairDays(double deckArea, double longSpanDeckArea)
        {
            double area = Math.Max(0.0, deckArea), longSpans = Math.Min(area, Math.Max(0.0, longSpanDeckArea));
            double days = RepairSetupDays + (area + longSpans) / Math.Max(1.0, RepairedSquareMetresPerDay);
            return Math.Max(1, (int)Math.Ceiling(days - 1e-9));
        }

        /// <summary>Repair crews: one bridge at a time, one more per 20 bridges.</summary>
        public static int MaxConcurrentRepairs(int bridges) => 1 + Math.Max(0, bridges) / 20;
    }
}
