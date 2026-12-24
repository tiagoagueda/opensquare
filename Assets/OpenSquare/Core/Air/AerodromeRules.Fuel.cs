using System;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The fuel rules of <c>aerodrome_rules.fuel</c> (issue #1420 follow-up,
    /// docs/AVIATION.md "Fuel"): days of cover, the siting of a fuel farm and
    /// how fast each way of supply brings fuel in. A preferred value warns, a
    /// limit refuses; regions override single fields in their own
    /// <c>fuel</c> sub-table (read as <c>fuel.&lt;field&gt;</c>).
    /// </summary>
    public sealed partial class AerodromeRules
    {
        /// <summary>
        /// Days of cover (decision AF1): preferred (a farm sized for it), warn below, and the cover below which
        /// airlines bring their own fuel in. A region may ask for 7 to 12 where supply is unreliable [P IATA: 3 days
        /// at a pipeline-fed depot; Frankfurt about 12].
        /// </summary>
        public double FuelDaysPreferred = 3, FuelDaysWarn = 2, FuelDaysOwnFuel = 1;

        /// <summary>The fewest jet tanks a farm needs: one receiving, one settling, one issuing [P IATA]; fewer warns.</summary>
        public int FuelMinTanks = 3;

        /// <summary>A bund holds this share of the largest tank (110 %, UK and EU practice [E]): a farm without one is refused.</summary>
        public double FuelBundShare = 1.10;

        /// <summary>How far a farm stands from the terminal and other public areas, metres: preferred (warns under). The US asks 100 ft (30.5 m) from public assembly [P Wisconsin DATCP].</summary>
        public double FuelPublicDistanceM = 100;

        /// <summary>The share of its usable storage a new farm starts with, percent.</summary>
        public double FuelInitialFillPct = 60;

        /// <summary>A tank's storage when the farm gives no count of tanks, m³ (an 18 m tank holds about 2 800 m³).</summary>
        public int FuelTankM3 = 3_000;

        /// <summary>A pipeline's flow, m³ an hour (Athens 200 to 300 [P IATA]), and how near its end must come to a farm to join it, metres.</summary>
        public double FuelPipelineM3PerHour = 250, FuelJoinM = 80;

        /// <summary>A road tanker's load, m³ (35 to 38 [E]), the trips each makes in a day, and the tankers a rack unloads in a day (40 m³ in 45 minutes [E] over a working day).</summary>
        public double FuelTankerM3 = 36, FuelTankerTripsPerDay = 4, FuelRackUnloadsPerDay = 20;

        /// <summary>The days a farm has been empty before airlines' medium-haul flights are cancelled too (long-haul go at once, decision AF1).</summary>
        public int FuelDryDaysMedium = 3;

        /// <summary>
        /// The share of its flow a pipeline gets, percent, from an assumed supplier far off when its far end reaches no source on
        /// the map, or a source that gives less (issue #1442). 0, Tiago's choice of 24 Dec 2026: it must reach one; 100: as before #1442.
        /// </summary>
        public double FuelAssumedSupplierPct = 0;

        /// <summary>Calendar minutes a road tanker takes to unload a load at the rack (40 m³ in 45 minutes [E]).</summary>
        public double FuelRackUnloadMin = 45;

        /// <summary>How far a farm stands from a public road or railway, metres: preferred (warns under) [E].</summary>
        public double FuelRoadDistanceM = 30;

        /// <summary>
        /// Random disruptions (issue #1440): tanker drivers' strikes a year (one stops the road tankers of every airport) and
        /// breaks a year of an airport's pipeline, and how many days each lasts, from and to [E]. 0 a year: none.
        /// </summary>
        public double FuelStrikesPerYear = 0.1, FuelPipelineBreaksPerYear = 0.05;
        public int FuelStrikeDaysMin = 2, FuelStrikeDaysMax = 7, FuelPipelineBreakDaysMin = 3, FuelPipelineBreakDaysMax = 10;

        /// <summary>The field names <c>aerodrome_rules.fuel</c> knows, in a fixed order (docs/AVIATION.md lists them).</summary>
        public static readonly string[] FuelKeys =
        {
            "days_preferred", "days_warn", "days_own_fuel", "min_tanks", "bund_share", "public_distance_m", "initial_fill_pct", "tank_m3",
            "pipeline_m3_per_hour", "join_m", "tanker_m3", "tanker_trips_per_day", "rack_unloads_per_day", "dry_days_medium",
            "assumed_supplier_pct", "rack_unload_min", "road_distance_m", "strikes_per_year", "strike_days_min", "strike_days_max",
            "pipeline_breaks_per_year", "pipeline_break_days_min", "pipeline_break_days_max",
        };

        void ApplyFuel(string key, string value)
        {
            switch (key)
            {
                case "days_preferred": FuelDaysPreferred = Num("fuel." + key, value, 0, 60); break;
                case "days_warn": FuelDaysWarn = Num("fuel." + key, value, 0, 60); break;
                case "days_own_fuel": FuelDaysOwnFuel = Num("fuel." + key, value, 0, 60); break;
                case "min_tanks": FuelMinTanks = (int)Num("fuel." + key, value, 1, 20); break;
                case "bund_share": FuelBundShare = Num("fuel." + key, value, 1, 3); break;
                case "public_distance_m": FuelPublicDistanceM = Num("fuel." + key, value, 0, 2_000); break;
                case "initial_fill_pct": FuelInitialFillPct = Num("fuel." + key, value, 0, 100); break;
                case "tank_m3": FuelTankM3 = (int)Num("fuel." + key, value, 100, 100_000); break;
                case "pipeline_m3_per_hour": FuelPipelineM3PerHour = Num("fuel." + key, value, 1, 5_000); break;
                case "join_m": FuelJoinM = Num("fuel." + key, value, 0, 1_000); break;
                case "tanker_m3": FuelTankerM3 = Num("fuel." + key, value, 1, 100); break;
                case "tanker_trips_per_day": FuelTankerTripsPerDay = Num("fuel." + key, value, 0.1, 24); break;
                case "rack_unloads_per_day": FuelRackUnloadsPerDay = Num("fuel." + key, value, 1, 100); break;
                case "dry_days_medium": FuelDryDaysMedium = (int)Num("fuel." + key, value, 0, 365); break;
                case "assumed_supplier_pct": FuelAssumedSupplierPct = Num("fuel." + key, value, 0, 100); break;
                case "rack_unload_min": FuelRackUnloadMin = Num("fuel." + key, value, 1, 1_440); break;
                case "road_distance_m": FuelRoadDistanceM = Num("fuel." + key, value, 0, 2_000); break;
                case "strikes_per_year": FuelStrikesPerYear = Num("fuel." + key, value, 0, 365); break;
                case "strike_days_min": FuelStrikeDaysMin = (int)Num("fuel." + key, value, 1, 365); break;
                case "strike_days_max": FuelStrikeDaysMax = (int)Num("fuel." + key, value, 1, 365); break;
                case "pipeline_breaks_per_year": FuelPipelineBreaksPerYear = Num("fuel." + key, value, 0, 365); break;
                case "pipeline_break_days_min": FuelPipelineBreakDaysMin = (int)Num("fuel." + key, value, 1, 365); break;
                case "pipeline_break_days_max": FuelPipelineBreakDaysMax = (int)Num("fuel." + key, value, 1, 365); break;
                default: throw new FormatException($"aerodrome_rules.fuel has no field '{key}' (one of: {string.Join(", ", FuelKeys)})");
            }
        }
    }
}
