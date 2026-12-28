using System;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// A ruleset's upkeep of bridges and its building times (#1765; docs/RULESETS.md "Bridges: upkeep, parts and works",
    /// "Road works"): the <c>upkeep</c> part of the <c>bridges</c> table and the <c>road_works</c> table. Left out: the
    /// game's defaults.
    /// </summary>
    public sealed partial class Ruleset
    {
        /// <summary>How bridges age, are inspected, repaired and renewed, from <c>bridges.upkeep</c>.</summary>
        public BridgeUpkeep BridgeUpkeep { get; private set; } = new BridgeUpkeep();

        /// <summary>How long roads and bridges take to build, from the <c>road_works</c> table.</summary>
        public RoadWorksRules RoadWorks { get; private set; } = new RoadWorksRules();

        void ReadBridgeLife(LuaTableReader root)
        {
            var u = new BridgeUpkeep();
            LuaTableReader t = root.Table("bridges")?.Table("upkeep");
            if (t != null)
            {
                LuaTableReader perYear = t.Table("per_m2_year");
                if (perYear != null)
                {
                    foreach (BridgeType type in (BridgeType[])Enum.GetValues(typeof(BridgeType)))
                    {
                        int i = (int)type;
                        u.UpkeepPerSquareMetreYearCents[i] = perYear.Fixed(LuaTableReader.SnakeCase(type.ToString()), 100, u.UpkeepPerSquareMetreYearCents[i], 0, 10_000_000);
                    }
                }

                if (t.Has("inspection_years"))
                {
                    // One interval holds everywhere; a table is by country, its default for the rest.
                    u.InspectionYearsByCountry = ReadByCountry(t, "inspection_years", 0, (from, key) => (int)from.Integer(key, 0, 1, 50));
                    if (u.InspectionYearsByCountry.Default > 0) u.InspectionYears = u.InspectionYearsByCountry.Default;
                }

                u.PoorInspectionYears = (int)t.Integer("poor_inspection_years", u.PoorInspectionYears, 1, 50);
                u.OldUpkeepFactor = Real(t, "old_upkeep_factor", u.OldUpkeepFactor, 1, 20);
                u.AgeingYears = Real(t, "ageing_years", u.AgeingYears, 1, 500);
                u.LifeYears = Real(t, "life_years", u.LifeYears, 1, 500);
                u.RepairBelow = (float)Real(t, "repair_below", u.RepairBelow, 0, 1);
                u.InspectionPerSquareMetreCents = t.Fixed("inspection_per_m2", 100, u.InspectionPerSquareMetreCents, 0, 1_000_000);
                u.InspectedSquareMetresPerDay = Real(t, "inspected_m2_per_day", u.InspectedSquareMetresPerDay, 1, 1_000_000);
                u.RepairSharePercent = (int)t.Fixed("repair_share", 100, u.RepairSharePercent, 0, 1_000);
                u.RepairSetupDays = (int)t.Integer("repair_setup_days", u.RepairSetupDays, 0, 1_000);
                u.RepairedSquareMetresPerDay = Real(t, "repaired_m2_per_day", u.RepairedSquareMetresPerDay, 1, 1_000_000);
                u.DeckYears = Real(t, "deck_years", u.DeckYears, 1, 500);
                u.JointYears = Real(t, "joint_years", u.JointYears, 1, 500);
                u.MachineryYears = Real(t, "machinery_years", u.MachineryYears, 1, 500);
                u.DeckRenewalPermille = (int)t.Fixed("deck_renewal_share", 1_000, u.DeckRenewalPermille, 0, 10_000);
                u.JointDeckEquivalent = Real(t, "joint_deck_m2_per_metre", u.JointDeckEquivalent, 0, 100);
                u.DeckRemovedPerDay = Real(t, "deck_removed_m2_per_day", u.DeckRemovedPerDay, 1, 100_000);
                u.DeckLaidPerDay = Real(t, "deck_laid_m2_per_day", u.DeckLaidPerDay, 1, 100_000);
                u.JointDays = Real(t, "joint_days", u.JointDays, 0, 1_000);
                u.RemovalPermille = (int)t.Fixed("removal_share", 1_000, u.RemovalPermille, 0, 10_000);
                u.RemovalOverWaterPermille = (int)t.Fixed("removal_over_water_share", 1_000, u.RemovalOverWaterPermille, 0, 10_000);
                u.WideningPermille = (int)t.Fixed("widening_factor", 1_000, u.WideningPermille, 0, 100_000);
                u.WideningRating = (int)t.Integer("widening_rating", u.WideningRating, 0, 9);
                u.WindLorriesMs = (float)Real(t, "wind_no_lorries", u.WindLorriesMs, 0, 200);
                u.WindClosedMs = (float)Real(t, "wind_closed", u.WindClosedMs, 0, 200);
                u.StrikesPerYear = Real(t, "ship_strikes_per_year", u.StrikesPerYear, 0, 1);
                u.StrikesPerYearGuarded = Real(t, "ship_strikes_per_year_guarded", u.StrikesPerYearGuarded, 0, 1);
                u.GuardDeckEquivalent = Real(t, "pier_guard_deck_m2", u.GuardDeckEquivalent, 0, 1_000_000);
                u.GuardDays = Real(t, "pier_guard_days", u.GuardDays, 0, 10_000);
                u.LimitedKmh = (float)Real(t, "limited_speed", u.LimitedKmh, 5, 200);
                u.SeriousRating = (int)t.Integer("no_lorries_rating", u.SeriousRating, 0, 9);
                u.CriticalRating = (int)t.Integer("half_open_rating", u.CriticalRating, 0, 9);
                u.ClosedRating = (int)t.Integer("closed_rating", u.ClosedRating, 0, 9);
                u.StuckNew = Real(t, "stuck_share_new", u.StuckNew, 0, 1);
                u.StuckWorn = Real(t, "stuck_share_worn", u.StuckWorn, 0, 1);
                u.WornMachineryYears = Real(t, "stuck_worn_years", u.WornMachineryYears, 1, 500);
                u.StuckHoursLeast = Real(t, "stuck_hours_least", u.StuckHoursLeast, 0, 10_000);
                u.StuckHoursMost = Real(t, "stuck_hours_most", u.StuckHoursMost, 0, 10_000);
            }

            BridgeUpkeep = u;

            var w = new RoadWorksRules();
            LuaTableReader r = root.Table("road_works");
            if (r != null)
            {
                w.PavedSquareMetresPerDay = Real(r, "paved_m2_per_day", w.PavedSquareMetresPerDay, 1, 1_000_000);
                w.EarthCubicMetresPerDay = Real(r, "earth_m3_per_day", w.EarthCubicMetresPerDay, 1, 10_000_000);
                w.ViaductMetresPerDay = Real(r, "viaduct_metres_per_day", w.ViaductMetresPerDay, 0.01, 10_000);
                w.ViaductSetupDays = (int)r.Integer("viaduct_setup_days", w.ViaductSetupDays, 0, 10_000);
                w.PierDays = Real(r, "pier_days", w.PierDays, 0, 10_000);
                w.PierMetresPerDay = Real(r, "pier_metres_per_day", w.PierMetresPerDay, 0.01, 10_000);
                w.WaterPierDays = Real(r, "water_pier_days", w.WaterPierDays, 0, 10_000);
                w.AbutmentDays = Real(r, "abutment_days", w.AbutmentDays, 0, 10_000);
                w.DeckSquareMetresPerDay = Real(r, "deck_m2_per_day", w.DeckSquareMetresPerDay, 1, 1_000_000);
                w.LongSpanDeckSquareMetresPerDay = Real(r, "long_span_deck_m2_per_day", w.LongSpanDeckSquareMetresPerDay, 1, 1_000_000);
                w.MainSpanMetresPerDay = Real(r, "main_span_metres_per_day", w.MainSpanMetresPerDay, 0.01, 10_000);
                w.StructureOverlapPercent = (int)r.Fixed("structure_overlap", 100, w.StructureOverlapPercent, 0, 100);
                w.MinDays = (int)r.Integer("min_days", w.MinDays, 0, 1_000);
                w.PhasedExtraPercent = (int)r.Fixed("half_open_extra_days", 100, w.PhasedExtraPercent, 0, 1_000);
                w.TrafficManagementPercent = (int)r.Fixed("half_open_extra_price", 100, w.TrafficManagementPercent, 0, 1_000);
                LuaTableReader setup = r.Table("bridge_setup_days");
                if (setup != null)
                {
                    foreach (BridgeType type in (BridgeType[])Enum.GetValues(typeof(BridgeType)))
                    {
                        int i = (int)type;
                        w.StructureSetupDays[i] = (int)setup.Integer(LuaTableReader.SnakeCase(type.ToString()), w.StructureSetupDays[i], 0, 10_000);
                    }
                }
            }

            RoadWorks = w;
        }

        /// <summary>The <c>bridges.lines</c> table: which bridges may carry which utility lines (<see cref="BridgeLines"/>). Their sizes, prices and works are <c>tunnels.lines</c>'.</summary>
        static void ReadBridgeLines(LuaTableReader t, BridgeRules rules)
        {
            if (t == null) return;
            rules.TransmissionLength = (float)Real(t, "transmission_length", rules.TransmissionLength, 0, 100_000);
            rules.TransmissionSpan = (float)Real(t, "transmission_span", rules.TransmissionSpan, 0, 10_000);
            rules.GasUnderClosedDecks = t.Bool("gas_under_closed_decks", rules.GasUnderClosedDecks);
        }

        /// <summary>A number with four decimals.</summary>
        static double Real(LuaTableReader t, string key, double fallback, double min, double max) =>
            t.Has(key) ? t.Fixed(key, 10_000, 0, (long)Math.Round(min * 10_000), (long)Math.Round(max * 10_000)) / 10_000.0 : fallback;
    }
}
