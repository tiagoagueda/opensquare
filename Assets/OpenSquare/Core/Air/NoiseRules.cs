using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The ruleset's <c>aerodrome_rules.noise</c> table (issue #1422, decision AX6
    /// and AX7; docs/AVIATION.md "Noise, curfews and zoning"): how an airport's
    /// noise is measured (Lden, or DNL in the US), the contours drawn, what
    /// zoning does at each level, the insulation programme's price, and the
    /// hours of the curfew choices. A region overrides single fields through
    /// <c>aerodrome_rules.noise.regions</c> (each with its <c>countries</c>), as the other
    /// aerodrome rules do. The values marked [E] in the research are estimates.
    /// </summary>
    public sealed class NoiseRules
    {
        // ---------------------------------------------------------------- the metric

        /// <summary>
        /// DNL (the US, 14 CFR 150: a night of 22:00 to 07:00 weighs 10 dB, no evening)
        /// instead of Lden (the EU's Environmental Noise Directive: evening 19:00 to 23:00
        /// weighs 5 dB, night 23:00 to 07:00 weighs 10 dB). The hours and weights below are the metric's.
        /// </summary>
        public bool MetricDnl;

        /// <summary>What an evening and a night movement count for, dB over a day one.</summary>
        public double EveningPenaltyDb = 5, NightPenaltyDb = 10;

        /// <summary>The hour (0 to 23) the day starts, the evening starts and the night starts; no evening when it starts at the night's hour or later.</summary>
        public int DayFromH = 7, EveningFromH = 19, NightFromH = 23;

        // ---------------------------------------------------------------- contours and zoning

        /// <summary>The contours drawn: from, to and every, dB (decision AX6: 55 to 70).</summary>
        public double MapFromDb = 55, MapToDb = 70, MapStepDb = 5;

        /// <summary>New homes are refused from this level (the US's "not compatible", 65 dB), and warned from this one (the EU's 55 dB; 0: no warning).</summary>
        public double ZoneRefuseDb = 65, ZoneWarnDb = 55;

        /// <summary>The insulation programme: what insulating a home costs, cents [E: about €15 000], over how many years the programme's cost is spread, and how much of the loss inside the refusal level it takes away, basis points (decision AX6: halves it).</summary>
        public long InsulationCentsPerHome = 1_500_000;
        public int InsulationYears = 10, InsulationReliefBp = 5_000;

        // ---------------------------------------------------------------- the curfew choices (decision AX7)

        /// <summary>Choice 1, the night ban: no movements from this hour to that (Sydney: 23:00 to 06:00).</summary>
        public int BanFromH = 23, BanToH = 6;

        /// <summary>Choice 2, a night ban with shoulder hours (Frankfurt: no movements 23:00 to 05:00 and, in the hours either side, a quota): the ban, how many hours either side are shoulders, and the share of the usual movements a shoulder hour keeps, basis points [E: the court ruling's 133 a night over two hours is about half of a busy hour].</summary>
        public int ShoulderBanFromH = 23, ShoulderBanToH = 5, ShoulderHours = 1, ShoulderShareBp = 5_000;

        /// <summary>Choice 3, a long night ban (a city that ends flying early and starts it late).</summary>
        public int LongBanFromH = 22, LongBanToH = 7;

        /// <summary>A movement cap an hour a city may set (Sydney: 80), its bounds, and the cap before the city sets one (0: none).</summary>
        public int CapMinPerHour = 10, CapMaxPerHour = 200, CapDefaultPerHour;

        /// <summary>Whether integrator night waves (#1421) are let through a curfew (Leipzig, Louisville: some airports are built for them).</summary>
        public bool NightWavesExempt;

        /// <summary>How much of the daily traffic profile (<see cref="DailyTraffic"/>, issue #1436) the flights and the contours follow, basis points: 0 for the same traffic round the clock.</summary>
        public int DailyProfileBp = 10_000;

        // ---------------------------------------------------------------- the table

        /// <summary>The defaults: Lden, and the US's DNL where the country is the United States.</summary>
        public static NoiseRules Default { get; } = Built();

        static NoiseRules Built()
        {
            var rules = new NoiseRules();
            rules.Regions.Add(new AerodromeRegion("us", new[] { "US" })
                .Set("metric_dnl", "true").Set("evening_penalty_db", "0").Set("evening_from_h", "22").Set("night_from_h", "22")
                .Set("zone_warn_db", "0"));
            return rules;
        }

        /// <summary>The regions' overrides: each its countries and its fields (as <see cref="Apply"/> takes them).</summary>
        public readonly List<AerodromeRegion> Regions = new List<AerodromeRegion>();

        /// <summary>A copy with the fields of the region holding <paramref name="country"/> applied (the copy itself when none does).</summary>
        public NoiseRules ForCountry(string country)
        {
            var copy = (NoiseRules)MemberwiseClone();
            string c = (country ?? string.Empty).Trim().ToUpperInvariant();
            if (c.Length == 0) return copy;
            foreach (AerodromeRegion region in Regions)
            {
                if (region.Countries.Contains(c))
                {
                    foreach (KeyValuePair<string, string> kv in region.Fields) copy.Apply(kv.Key, kv.Value);
                    break;
                }
            }

            return copy;
        }

        /// <summary>The field names <see cref="Apply"/> knows, in a fixed order (docs/AVIATION.md lists them).</summary>
        public static readonly string[] Keys =
        {
            "metric_dnl", "evening_penalty_db", "night_penalty_db", "day_from_h", "evening_from_h", "night_from_h",
            "map_from_db", "map_to_db", "map_step_db", "zone_refuse_db", "zone_warn_db",
            "insulation_cents_per_home", "insulation_years", "insulation_relief_bp",
            "ban_from_h", "ban_to_h", "shoulder_ban_from_h", "shoulder_ban_to_h", "shoulder_hours", "shoulder_share_bp",
            "long_ban_from_h", "long_ban_to_h", "cap_min_per_hour", "cap_max_per_hour", "cap_default_per_hour", "night_waves_exempt",
            "daily_profile_bp",
        };

        /// <summary>Sets one field by its ruleset name from its text; throws <see cref="FormatException"/> for an unknown name or a value out of its range.</summary>
        public void Apply(string key, string value)
        {
            switch (key)
            {
                case "metric_dnl": MetricDnl = Bool(key, value); break;
                case "evening_penalty_db": EveningPenaltyDb = Num(key, value, 0, 30); break;
                case "night_penalty_db": NightPenaltyDb = Num(key, value, 0, 30); break;
                case "day_from_h": DayFromH = Hour(key, value); break;
                case "evening_from_h": EveningFromH = Hour(key, value); break;
                case "night_from_h": NightFromH = Hour(key, value); break;
                case "map_from_db": MapFromDb = Num(key, value, 30, 100); break;
                case "map_to_db": MapToDb = Num(key, value, 30, 100); break;
                case "map_step_db": MapStepDb = Num(key, value, 1, 20); break;
                case "zone_refuse_db": ZoneRefuseDb = Num(key, value, 30, 120); break;
                case "zone_warn_db": ZoneWarnDb = Num(key, value, 0, 120); break;
                case "insulation_cents_per_home": InsulationCentsPerHome = (long)Num(key, value, 0, 1_000_000_000); break;
                case "insulation_years": InsulationYears = (int)Num(key, value, 1, 100); break;
                case "insulation_relief_bp": InsulationReliefBp = (int)Num(key, value, 0, 10_000); break;
                case "ban_from_h": BanFromH = Hour(key, value); break;
                case "ban_to_h": BanToH = Hour(key, value); break;
                case "shoulder_ban_from_h": ShoulderBanFromH = Hour(key, value); break;
                case "shoulder_ban_to_h": ShoulderBanToH = Hour(key, value); break;
                case "shoulder_hours": ShoulderHours = (int)Num(key, value, 0, 6); break;
                case "shoulder_share_bp": ShoulderShareBp = (int)Num(key, value, 0, 10_000); break;
                case "long_ban_from_h": LongBanFromH = Hour(key, value); break;
                case "long_ban_to_h": LongBanToH = Hour(key, value); break;
                case "cap_min_per_hour": CapMinPerHour = (int)Num(key, value, 1, 1_000); break;
                case "cap_max_per_hour": CapMaxPerHour = (int)Num(key, value, 1, 1_000); break;
                case "cap_default_per_hour": CapDefaultPerHour = (int)Num(key, value, 0, 1_000); break;
                case "daily_profile_bp": DailyProfileBp = (int)Num(key, value, 0, 10_000); break;
                case "night_waves_exempt": NightWavesExempt = Bool(key, value); break;
                default: throw new FormatException($"aerodrome_rules.noise has no field '{key}' (one of: {string.Join(", ", Keys)})");
            }
        }

        /// <summary>
        /// Reads the table from its fields as text (the ruleset hands them over from
        /// Lua): the base fields, then each region's. A country in two regions is
        /// refused, and so is a region's field that is wrong. A table with no regions keeps the built-in ones.
        /// </summary>
        public static NoiseRules Read(IEnumerable<KeyValuePair<string, string>> fields, IEnumerable<AerodromeRegion> regions)
        {
            var rules = new NoiseRules();
            if (fields != null)
            {
                foreach (KeyValuePair<string, string> kv in fields) rules.Apply(kv.Key, kv.Value);
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            bool any = false;
            if (regions != null)
            {
                foreach (AerodromeRegion r in regions)
                {
                    any = true;
                    foreach (string c in r.Countries)
                    {
                        if (!seen.Add(c)) throw new FormatException($"aerodrome_rules.noise: country '{c}' is in two regions");
                    }

                    var probe = (NoiseRules)rules.MemberwiseClone();
                    foreach (KeyValuePair<string, string> kv in r.Fields) probe.Apply(kv.Key, kv.Value);
                    rules.Regions.Add(r);
                }
            }

            if (!any) rules.Regions.AddRange(Default.Regions);
            rules.Check();
            return rules;
        }

        /// <summary>Throws when the contours or the zoning levels do not make sense together.</summary>
        public void Check()
        {
            if (MapToDb < MapFromDb) throw new FormatException("aerodrome_rules.noise: 'map_to_db' is below 'map_from_db'");
            if (CapMaxPerHour < CapMinPerHour) throw new FormatException("aerodrome_rules.noise: 'cap_max_per_hour' is below 'cap_min_per_hour'");
            if (ZoneWarnDb > 0 && ZoneWarnDb > ZoneRefuseDb) throw new FormatException("aerodrome_rules.noise: 'zone_warn_db' is above 'zone_refuse_db'");
        }

        // ---------------------------------------------------------------- the day's hours

        /// <summary>Whether an hour of the day (0 to 23) is a night hour (from <see cref="NightFromH"/> to <see cref="DayFromH"/>, over midnight).</summary>
        public bool IsNight(int hour) => InHours(hour, NightFromH, DayFromH);

        /// <summary>Whether an hour is an evening hour (from <see cref="EveningFromH"/> up to the night; none when the metric has no evening).</summary>
        public bool IsEvening(int hour) => EveningFromH != NightFromH && !IsNight(hour) && InHours(hour, EveningFromH, NightFromH);

        /// <summary>What a movement in this hour counts for, dB (0 by day).</summary>
        public double PenaltyDb(int hour) => IsNight(hour) ? NightPenaltyDb : IsEvening(hour) ? EveningPenaltyDb : 0;

        /// <summary>What a movement in this hour counts for, as a factor on its energy (10^(penalty/10)).</summary>
        public double Weight(int hour) => Math.Pow(10, PenaltyDb(hour) / 10);

        /// <summary>The metric's name ("Lden" or "DNL").</summary>
        public string MetricName => MetricDnl ? "DNL" : "Lden";

        /// <summary>Whether <paramref name="hour"/> is from <paramref name="from"/> up to (not including) <paramref name="to"/>, over midnight when <paramref name="to"/> is not after <paramref name="from"/>.</summary>
        public static bool InHours(int hour, int from, int to)
        {
            hour = ((hour % 24) + 24) % 24;
            if (from == to) return false;
            return from < to ? hour >= from && hour < to : hour >= from || hour < to;
        }

        static int Hour(string key, string value) => (int)Num(key, value, 0, 24) % 24;

        static double Num(string key, string value, double min, double max)
        {
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || double.IsNaN(v))
            {
                throw new FormatException($"aerodrome_rules.noise: '{key}' must be a number, not \"{value}\"");
            }

            if (v < min || v > max) throw new FormatException($"aerodrome_rules.noise: '{key}' must be {min.ToString(CultureInfo.InvariantCulture)} to {max.ToString(CultureInfo.InvariantCulture)}");
            return v;
        }

        static bool Bool(string key, string value)
        {
            switch ((value ?? "").Trim().ToLowerInvariant())
            {
                case "true": case "1": return true;
                case "false": case "0": return false;
                default: throw new FormatException($"aerodrome_rules.noise: '{key}' must be true or false");
            }
        }
    }
}
