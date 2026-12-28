using System;
using OpenSquare.Core.Traffic;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>How the works on a standing bridge close it (#1765).</summary>
    public enum BridgeWorksWay : byte
    {
        /// <summary>Half of its lanes at a time: longer, and with traffic management to pay.</summary>
        Half,

        /// <summary>The whole bridge, until they are done.</summary>
        Full,

        /// <summary>The whole bridge, at night only: several times as many days.</summary>
        Nights,
    }

    /// <summary>
    /// The rest of a bridge's life (#1765): the parts that wear out and are renewed, what its condition keeps off it, and
    /// the price and days of works on it, of taking it down and of making it wider. The figures come from open public
    /// sources, listed in docs/RULESETS.md ("Bridges: upkeep, parts and works"); prices are kept as shares of the price
    /// of a new plain deck in the same source, so they follow the ruleset's. What no source gives is left out and said
    /// so there: paint, stay cables and hangers have no life or price of their own.
    /// </summary>
    public sealed partial class BridgeUpkeep
    {
        /// <summary>Years between principal inspections by country; <see cref="InspectionYears"/> elsewhere.</summary>
        public CountryRule<int> InspectionYearsByCountry = DefaultInspectionYears();

        /// <summary>Years between the inspections of every bridge before #1765, kept by those of older saves (<see cref="BridgeCell.AsBefore"/>).</summary>
        public const int InspectionYearsBefore = 6;

        /// <summary>Years between inspections of a bridge rated <see cref="SeriousRating"/> or worse, at most.</summary>
        public int PoorInspectionYears = 1;

        /// <summary>Years a deck, its joints and a movable span's machinery last.</summary>
        public double DeckYears = 40.0, JointYears = 20.0, MachineryYears = 25.0;

        /// <summary>A deck renewed with its bearings, thousandths of the price of a new plain deck.</summary>
        public int DeckRenewalPermille = 348;

        /// <summary>A metre of expansion joint renewed costs as much as this much new plain deck, square metres.</summary>
        public double JointDeckEquivalent = 0.60;

        /// <summary>Old deck taken off a day, and new deck laid a day, square metres.</summary>
        public double DeckRemovedPerDay = 87.0, DeckLaidPerDay = 102.0;

        /// <summary>Days to renew one joint.</summary>
        public double JointDays = 3.0;

        /// <summary>Taking a bridge down over land, and over water, thousandths of the price of a new plain deck.</summary>
        public int RemovalPermille = 172, RemovalOverWaterPermille = 202;

        /// <summary>More deck on a standing bridge costs this many thousandths of the same deck on a new one.</summary>
        public int WideningPermille = 1_448;

        /// <summary>The least rating a bridge may be made wider at.</summary>
        public int WideningRating = 5;

        /// <summary>The most anyone drives over a bridge with a limit, km/h.</summary>
        public float LimitedKmh = 60f;

        /// <summary>The ratings from which a bridge has no lorries, only half its lanes, and is closed.</summary>
        public int SeriousRating = 3, CriticalRating = 2, ClosedRating = 1;

        /// <summary>The share of its openings a movable span sticks at with new machinery, and with machinery <see cref="WornMachineryYears"/> old.</summary>
        public double StuckNew = 0.0019, StuckWorn = 0.059, WornMachineryYears = 50.0;

        /// <summary>Hours a stuck span takes to mend, least and most.</summary>
        public double StuckHoursLeast = 2.1, StuckHoursMost = 5.1;

        static CountryRule<int> DefaultInspectionYears()
        {
            var years = new CountryRule<int>(0);
            foreach ((string country, int y) in new[]
            {
                ("US", 2), ("GB", 6), ("DE", 6), ("FR", 6), ("NL", 6), ("JP", 5), ("AU", 5), ("BR", 5), ("CN", 3), ("IN", 1),
            })
            {
                years.Add(country, y);
            }

            return years;
        }

        /// <summary>Years between principal inspections here: the country's (the ruleset's own, else the map's), else <see cref="InspectionYears"/>.</summary>
        public int InspectionYearsHere
        {
            get
            {
                int years = InspectionYearsByCountry?.For(MotorcycleRules.Country) ?? 0;
                return Math.Max(1, years > 0 ? years : InspectionYears);
            }
        }

        /// <summary>Years between the inspections of a bridge: fewer once it is in serious condition; as before for one of an older save.</summary>
        public int InspectionYearsOf(in BridgeCell c) => c.AsBefore ? InspectionYearsBefore
            : Rating(Condition(c)) <= SeriousRating ? Math.Min(PoorInspectionYears, InspectionYearsHere) : InspectionYearsHere;

        // ------------------------------------------------------------------ condition

        /// <summary>A condition on the scale bridges are rated on, 9 as new to 0 failed.</summary>
        public static int Rating(float condition) => Math.Max(0, Math.Min(9, (int)Math.Floor(condition * 9.0 + 1e-4)));

        /// <summary>What a bridge of this condition may still carry.</summary>
        public BridgeLimit LimitAt(float condition)
        {
            int rating = Rating(condition);
            return rating <= ClosedRating ? BridgeLimit.Closed
                : rating <= CriticalRating ? BridgeLimit.Half
                : rating <= SeriousRating ? BridgeLimit.NoLorries
                : BridgeLimit.None;
        }

        /// <summary>The ban a limit puts on lorries.</summary>
        public static LorryBan BanOf(BridgeLimit limit) => limit == BridgeLimit.None ? LorryBan.None : LorryBan.All;

        // ------------------------------------------------------------------ parts

        /// <summary>Years a part lasts.</summary>
        public double LifeOf(BridgeParts part) => part == BridgeParts.Deck ? DeckYears : part == BridgeParts.Joints ? JointYears : MachineryYears;

        /// <summary>The day a part was last renewed.</summary>
        public static long DayOf(in BridgeCell c, BridgeParts part) => part == BridgeParts.Deck ? c.DeckDay : part == BridgeParts.Joints ? c.JointsDay : c.MachineryDay;

        /// <summary>How old a part is, years.</summary>
        public static double PartYears(in BridgeCell c, BridgeParts part, long day) => Math.Max(0.0, (day - DayOf(c, part)) / DaysPerYear);

        /// <summary>The parts past their life on <paramref name="day"/>; the machinery only of a <paramref name="movable"/> bridge.</summary>
        public BridgeParts Worn(in BridgeCell c, long day, bool movable)
        {
            BridgeParts worn = BridgeParts.None;
            if (PartYears(c, BridgeParts.Deck, day) >= DeckYears) worn |= BridgeParts.Deck;
            if (PartYears(c, BridgeParts.Joints, day) >= JointYears) worn |= BridgeParts.Joints;
            if (movable && PartYears(c, BridgeParts.Machinery, day) >= MachineryYears) worn |= BridgeParts.Machinery;
            return worn;
        }

        /// <summary>How much faster the structure ages under a worn deck or worn joints, which let the water through: as much as an old bridge costs more to keep.</summary>
        public float WornAgeing(BridgeParts worn) => (worn & (BridgeParts.Deck | BridgeParts.Joints)) != 0 ? (float)Math.Max(1.0, OldUpkeepFactor) : 1f;

        /// <summary>The parts are new.</summary>
        public static void Renewed(ref BridgeCell c, BridgeParts parts, long day)
        {
            if ((parts & BridgeParts.Deck) != 0) c.DeckDay = day;
            if ((parts & BridgeParts.Joints) != 0) c.JointsDay = day;
            if ((parts & BridgeParts.Machinery) != 0) c.MachineryDay = day;
        }

        /// <summary>Whether a part's end of life, or a whole number of 5 years after it, fell between two days (the first one not included).</summary>
        public bool Tells(in BridgeCell c, BridgeParts part, long before, long day)
        {
            long end = DayOf(c, part) + (long)Math.Round(LifeOf(part) * DaysPerYear);
            if (day < end) return false;
            if (before < end) return true;
            const long Again = 5 * (long)DaysPerYear;
            return (day - end) / Again > (before - end) / Again;
        }

        // ------------------------------------------------------------------ prices and days

        /// <summary>The price of a square metre of new plain deck, cents.</summary>
        static double PlainDeckCents(BridgeRules rules) => (rules ?? BridgeRules.Current).CostOf(BridgeType.Viaduct) * 100.0;

        /// <summary>Renewing parts of a bridge <paramref name="width"/> metres wide with <paramref name="movableSpans"/>, cents.</summary>
        public long RenewalCents(BridgeParts parts, double deckArea, double width, int movableSpans, BridgeRules rules = null)
        {
            double cents = 0.0, plain = PlainDeckCents(rules);
            if ((parts & BridgeParts.Deck) != 0) cents += Math.Max(0.0, deckArea) * plain * DeckRenewalPermille / 1000.0;
            if ((parts & BridgeParts.Joints) != 0) cents += 2.0 * Math.Max(0.0, width) * JointDeckEquivalent * plain;
            if ((parts & BridgeParts.Machinery) != 0) cents += Math.Max(0, movableSpans) * (rules ?? BridgeRules.Current).MovableMachineryCost * 100.0;
            return (long)Math.Round(cents);
        }

        /// <summary>Days to renew parts, one after the other. Machinery takes a repair's site set-up: no source gives its time.</summary>
        public int RenewalDays(BridgeParts parts, double deckArea, int movableSpans)
        {
            double days = 0.0;
            if ((parts & BridgeParts.Deck) != 0) days += Math.Max(0.0, deckArea) * (1.0 / Math.Max(1.0, DeckRemovedPerDay) + 1.0 / Math.Max(1.0, DeckLaidPerDay));
            if ((parts & BridgeParts.Joints) != 0) days += 2.0 * JointDays;
            if ((parts & BridgeParts.Machinery) != 0 && movableSpans > 0) days += RepairSetupDays;
            return days <= 0.0 ? 0 : Math.Max(1, (int)Math.Ceiling(days - 1e-9));
        }

        /// <summary>Taking down <paramref name="deckArea"/> square metres of bridge, <paramref name="overWater"/> of them over water, cents.</summary>
        public long RemovalCents(double deckArea, double overWater, BridgeRules rules = null)
        {
            double area = Math.Max(0.0, deckArea), wet = Math.Min(area, Math.Max(0.0, overWater));
            return (long)Math.Round(((area - wet) * RemovalPermille + wet * RemovalOverWaterPermille) / 1000.0 * PlainDeckCents(rules));
        }

        /// <summary>Days to take it down: at the pace old deck comes off.</summary>
        public int RemovalDays(double deckArea) => deckArea <= 0.0 ? 0 : Math.Max(1, (int)Math.Ceiling(deckArea / Math.Max(1.0, DeckRemovedPerDay) - 1e-9));

        /// <summary>
        /// What works of <paramref name="cents"/> and <paramref name="days"/> come to done the <paramref name="way"/> asked for:
        /// by halves they take longer and need traffic management (<see cref="RoadWorksRules"/>), at night several times as long.
        /// </summary>
        public static (long cents, int days) Done(BridgeWorksWay way, long cents, int days, double nightFactor, RoadWorksRules works = null)
        {
            works ??= RoadWorksRules.Current;
            return way switch
            {
                BridgeWorksWay.Half => (cents + works.TrafficManagementCents(cents, true), days <= 0 ? 0 : (int)Math.Ceiling(days * (1.0 + works.PhasedExtraPercent / 100.0) - 1e-9)),
                BridgeWorksWay.Nights => (cents, days <= 0 ? 0 : (int)Math.Ceiling(days * Math.Max(1.0, nightFactor) - 1e-9)),
                _ => (cents, days),
            };
        }

        // ------------------------------------------------------------------ machinery

        /// <summary>The share of openings a span with machinery this old sticks at.</summary>
        public double StuckShare(double machineryYears) =>
            StuckNew + (StuckWorn - StuckNew) * Math.Max(0.0, Math.Min(1.0, machineryYears / Math.Max(1.0, WornMachineryYears)));

        /// <summary>Hours a stuck span takes to mend, for a roll from 0 to 1.</summary>
        public double StuckHours(double roll) => StuckHoursLeast + (Math.Max(StuckHoursLeast, StuckHoursMost) - StuckHoursLeast) * Math.Max(0.0, Math.Min(1.0, roll));

        /// <summary>A copy to change.</summary>
        public BridgeUpkeep Clone()
        {
            var copy = (BridgeUpkeep)MemberwiseClone();
            copy.UpkeepPerSquareMetreYearCents = (long[])UpkeepPerSquareMetreYearCents.Clone();
            return copy;
        }
    }
}
