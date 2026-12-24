using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The ruleset's <c>aerodrome_rules.seaplane</c> table (issue #1424; docs/AVIATION.md
    /// "Seaplane bases"): what a seaplane base is checked against. As the aerodrome
    /// rules: a preferred value warns, a limit refuses, a region overrides single
    /// fields through the sub-table's own <c>regions</c> (each with its <c>countries</c>).
    /// Defaults are the FAA's (AC 150/5395-1B) and ICAO's Asia-Pacific water aerodrome
    /// guidance; values the research marks [E] are estimates. The ruleset sets
    /// <see cref="Current"/> (Scripting/Rules.cs); null is the defaults.
    /// </summary>
    public sealed class SeaplaneRules
    {
        /// <summary>A waterlane's width, metres: preferred (warns under) and the limit (refuses under): 75 and 60 (ICAO APAC 3.1.3; the FAA's 200 ft is 61 m) [E for 75].</summary>
        public float WidthPreferredM = 75f, WidthLimitM = 60f;

        /// <summary>The waterlane's length over the design aircraft's take-off distance to 50 ft over water: preferred (warns under) and the limit (refuses under). One rule, the research's table C2; the 1.15 of its B2 is not used (issue #1424, "choices").</summary>
        public double LengthFactorPreferred = 1.3, LengthFactorLimit = 1.0;

        /// <summary>The water's depth along the lane, metres: preferred (warns under) and the limit (refuses under) (FAA AC 1B 3.2.3: 6 ft and 4 ft). An aircraft's own <c>min_depth_m</c> raises the limit for it.</summary>
        public float DepthPreferredM = 1.8f, DepthLimitM = 1.2f;

        /// <summary>A taxi channel's width, metres: preferred and the limit (AC 1B 3.4: 150 ft and 125 ft).</summary>
        public float TaxiChannelPreferredM = 45f, TaxiChannelLimitM = 38f;

        /// <summary>A turning basin's diameter, metres: the limit (60), and the preferred as a multiple of the waterlane's width (ICAO APAC 3.2: twice).</summary>
        public float TurningBasinLimitM = 60f;
        public double TurningBasinWidthFactor = 2;

        /// <summary>How near a drawn ship channel a waterlane may lie before it warns, metres [E: no standard gives one]; crossing one is refused (decision AW3).</summary>
        public float ShippingBufferM = 150f;

        /// <summary>How far a berth, ramp or fuel dock may lie from the taxi channels, basins and waterlanes that reach it, metres, before the base warns it is cut off.</summary>
        public float BerthReachM = 150f;

        /// <summary>Whether a new base may fly at night (its own <c>night_ops</c> flag starts from this): off, as most bases are day-only [E].</summary>
        public bool NightOps;

        /// <summary>The day-only hours: lines fly between these minutes after midnight unless both their bases have night operations [E].</summary>
        public int DayOpenMinute = 7 * 60, DayCloseMinute = 19 * 60;

        /// <summary>The current at the base, knots (issue #1439): over the preferred it warns, over the limit it refuses and flights stop: 3 and 6 (AC 1B 3.2.4). A craft's own <c>max_current_kt</c> replaces the limit for it.</summary>
        public float CurrentPreferredKt = 3f, CurrentLimitKt = 6f;

        /// <summary>The waves a craft works in when its asset names no <c>max_wave_m</c>, metres: 0.6 (AC 1B 3.2.5: 2 ft stops light seaplanes).</summary>
        public float WaveLimitM = 0.6f;

        /// <summary>The share of an open coast's tidal current a harbour or lagoon has [E].</summary>
        public float TideCurrentShare = 0.3f;

        /// <summary>The most open water upwind that counts for the waves, metres (the sea off the map goes on this far) [E].</summary>
        public float OpenFetchM = 20_000f;

        /// <summary>How far a lake or river falls below its usual level in a dry season, metres, for the depth check of a new base [E]. The tide's fall is the map's own.</summary>
        public float LakeFallM = 0.3f;

        /// <summary>Whether a base may be built where low water is too shallow, flying only while the tide is high enough; off: the depth must do at low water, as for a port's berths.</summary>
        public bool TidalOps;

        // ---------------------------------------------------------------- the table

        /// <summary>The defaults.</summary>
        public static SeaplaneRules Default { get; } = new SeaplaneRules();

        static SeaplaneRules s_Base, s_Current;
        static string s_RulesetCountry = string.Empty, s_Country = string.Empty;

        /// <summary>The rules in force for the city: the ruleset's with its region's fields applied (its country's, else the map's: <see cref="AerodromeRules.CountryInForce"/>); the defaults when none.</summary>
        public static SeaplaneRules Current
        {
            get
            {
                if (s_Base == null) return Default;
                string country = AerodromeRules.CountryInForce(s_RulesetCountry);
                if (!string.Equals(country, s_Country, StringComparison.Ordinal))
                {
                    s_Current = s_Base.ForCountry(country);
                    s_Country = country;
                }

                return s_Current;
            }
        }

        /// <summary>Sets the rules in force (the ruleset, when it loads; null for the defaults) for the ruleset's country (empty: the game's).</summary>
        public static void Set(SeaplaneRules rules, string country)
        {
            s_Base = rules;
            s_RulesetCountry = (country ?? string.Empty).Trim().ToUpperInvariant();
            s_Country = AerodromeRules.CountryInForce(s_RulesetCountry);
            s_Current = rules?.ForCountry(s_Country);
        }

        /// <summary>The regions' overrides: each its countries and its fields (as <see cref="Apply"/> takes them).</summary>
        public readonly List<AerodromeRegion> Regions = new List<AerodromeRegion>();

        /// <summary>A copy with the fields of the region holding <paramref name="country"/> applied (the copy itself when none does).</summary>
        public SeaplaneRules ForCountry(string country)
        {
            SeaplaneRules copy = (SeaplaneRules)MemberwiseClone();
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
            "width_preferred_m", "width_limit_m", "length_factor_preferred", "length_factor_limit", "depth_preferred_m", "depth_limit_m",
            "taxi_channel_preferred_m", "taxi_channel_limit_m", "turning_basin_limit_m", "turning_basin_width_factor", "shipping_buffer_m",
            "berth_reach_m", "night_ops", "day_open_minute", "day_close_minute",
            "current_preferred_kt", "current_limit_kt", "wave_limit_m", "tide_current_share", "open_fetch_m", "lake_fall_m", "tidal_ops",
        };

        /// <summary>Sets one field by its name from its text (a number in invariant culture, or true/false); throws <see cref="FormatException"/> for an unknown name or a value out of its range.</summary>
        public void Apply(string key, string value)
        {
            switch (key)
            {
                case "width_preferred_m": WidthPreferredM = (float)Num(key, value, 10, 500); break;
                case "width_limit_m": WidthLimitM = (float)Num(key, value, 10, 500); break;
                case "length_factor_preferred": LengthFactorPreferred = Num(key, value, 0.5, 5); break;
                case "length_factor_limit": LengthFactorLimit = Num(key, value, 0.5, 5); break;
                case "depth_preferred_m": DepthPreferredM = (float)Num(key, value, 0.3, 30); break;
                case "depth_limit_m": DepthLimitM = (float)Num(key, value, 0.3, 30); break;
                case "taxi_channel_preferred_m": TaxiChannelPreferredM = (float)Num(key, value, 5, 300); break;
                case "taxi_channel_limit_m": TaxiChannelLimitM = (float)Num(key, value, 5, 300); break;
                case "turning_basin_limit_m": TurningBasinLimitM = (float)Num(key, value, 10, 500); break;
                case "turning_basin_width_factor": TurningBasinWidthFactor = Num(key, value, 0.5, 5); break;
                case "shipping_buffer_m": ShippingBufferM = (float)Num(key, value, 0, 2_000); break;
                case "berth_reach_m": BerthReachM = (float)Num(key, value, 0, 2_000); break;
                case "night_ops": NightOps = Bool(key, value); break;
                case "day_open_minute": DayOpenMinute = (int)Num(key, value, 0, 1_439); break;
                case "day_close_minute": DayCloseMinute = (int)Num(key, value, 1, 1_440); break;
                case "current_preferred_kt": CurrentPreferredKt = (float)Num(key, value, 0.1, 30); break;
                case "current_limit_kt": CurrentLimitKt = (float)Num(key, value, 0.1, 30); break;
                case "wave_limit_m": WaveLimitM = (float)Num(key, value, 0.05, 10); break;
                case "tide_current_share": TideCurrentShare = (float)Num(key, value, 0, 1); break;
                case "open_fetch_m": OpenFetchM = (float)Num(key, value, 100, 50_000); break;
                case "lake_fall_m": LakeFallM = (float)Num(key, value, 0, 30); break;
                case "tidal_ops": TidalOps = Bool(key, value); break;
                default: throw new FormatException($"aerodrome_rules.seaplane has no field '{key}' (one of: {string.Join(", ", Keys)})");
            }
        }

        /// <summary>Whether the preferred values are at or above the limits and the day hours are in order; the problem, or null.</summary>
        public string Problem()
        {
            if (WidthPreferredM < WidthLimitM) return "width_preferred_m is below width_limit_m";
            if (LengthFactorPreferred < LengthFactorLimit) return "length_factor_preferred is below length_factor_limit";
            if (DepthPreferredM < DepthLimitM) return "depth_preferred_m is below depth_limit_m";
            if (TaxiChannelPreferredM < TaxiChannelLimitM) return "taxi_channel_preferred_m is below taxi_channel_limit_m";
            if (CurrentPreferredKt > CurrentLimitKt) return "current_preferred_kt is above current_limit_kt";
            if (DayOpenMinute >= DayCloseMinute) return "day_open_minute must be before day_close_minute";
            return null;
        }

        static double Num(string key, string value, double min, double max)
        {
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || double.IsNaN(v))
            {
                throw new FormatException($"aerodrome_rules.seaplane: '{key}' must be a number, not \"{value}\"");
            }

            if (v < min || v > max) throw new FormatException($"aerodrome_rules.seaplane: '{key}' must be {min.ToString(CultureInfo.InvariantCulture)} to {max.ToString(CultureInfo.InvariantCulture)}");
            return v;
        }

        static bool Bool(string key, string value)
        {
            switch ((value ?? "").Trim().ToLowerInvariant())
            {
                case "true": case "1": return true;
                case "false": case "0": return false;
                default: throw new FormatException($"aerodrome_rules.seaplane: '{key}' must be true or false");
            }
        }

        /// <summary>
        /// Reads the table from its fields as text (the ruleset hands them over from Lua) and
        /// its regions. A country in two regions, a wrong field or preferred values below the
        /// limits are refused (a region's too, as it would apply).
        /// </summary>
        public static SeaplaneRules Read(IEnumerable<KeyValuePair<string, string>> fields, IEnumerable<AerodromeRegion> regions)
        {
            var rules = new SeaplaneRules();
            if (fields != null)
            {
                foreach (KeyValuePair<string, string> kv in fields) rules.Apply(kv.Key, kv.Value);
            }

            string problem = rules.Problem();
            if (problem != null) throw new FormatException($"aerodrome_rules.seaplane: {problem}");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            if (regions != null)
            {
                foreach (AerodromeRegion r in regions)
                {
                    foreach (string c in r.Countries)
                    {
                        if (!seen.Add(c)) throw new FormatException($"aerodrome_rules.seaplane: country '{c}' is in two regions");
                    }

                    SeaplaneRules probe = (SeaplaneRules)rules.MemberwiseClone();
                    foreach (KeyValuePair<string, string> kv in r.Fields) probe.Apply(kv.Key, kv.Value);
                    problem = probe.Problem();
                    if (problem != null) throw new FormatException($"aerodrome_rules.seaplane region '{r.Key}': {problem}");
                    rules.Regions.Add(r);
                }
            }

            return rules;
        }
    }
}
