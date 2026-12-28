using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The ruleset's <c>aerodrome_rules</c> table (issue #1415; docs/AVIATION.md
    /// "Aerodrome rules"): the values an airport built from parts is checked
    /// against. A preferred value warns, a limit refuses; a region overrides
    /// single fields through <c>regions</c> (each with its <c>countries</c>, ISO
    /// codes), as the platform rules do. Limits refuse in every region. The
    /// defaults are ICAO Annex 14's; values marked [E] or [K] in the research are
    /// noted where they are set. The ruleset sets <see cref="Current"/>
    /// (Scripting/Rules.cs); null is the defaults.
    /// </summary>
    public sealed partial class AerodromeRules
    {
        // ---------------------------------------------------------------- runway

        /// <summary>Run-off beyond the strip's end, metres: 240 preferred, 90 the limit (Annex 14 §3.5.3–3.5.4).</summary>
        public double ResaPreferredM = 240, ResaLimitM = 90;

        /// <summary>Take-off length correction (Doc 9157 Part 1 [K]): percent per 300 m of elevation, per °C of reference temperature above the standard atmosphere's, per percent of runway slope.</summary>
        public double ElevationPctPer300M = 7, TemperaturePctPerC = 1, SlopePctPerPct = 10;

        /// <summary>
        /// The warning band (decision AR1): a runway from this share of the
        /// corrected length up to all of it takes the type with a payload cut;
        /// shorter, the type is refused.
        /// </summary>
        public double PayloadCutShare = 0.8;

        /// <summary>Crosswind a runway takes, knots (Annex 14 §3.1.3): reference field length from 1 500 m, from 1 200 m, below.</summary>
        public double CrosswindLongKt = 20, CrosswindMidKt = 13, CrosswindShortKt = 10;

        /// <summary>Share of the time the runways must be usable in the map's wind, percent (Annex 14 §3.1.1): below, a warning.</summary>
        public double UsabilityPreferredPct = 95;

        /// <summary>Half the strip of a visual code 3 runway, metres: ICAO 55, EASA 75 (CS ADR-DSN B.160). The default is EASA's, which matches today's airports.</summary>
        public float VisualStripCode3M = 75f;

        /// <summary>Extra taxiway-to-runway separation for a visual code 3 runway, metres: EASA adds 20 m to ICAO's Table 3-1.</summary>
        public float VisualCode3TaxiwayExtraM = 20f;

        /// <summary>The steepest a runway should climb end to end, percent (Annex 14 §3.1.13: code 3 and 4: 1; code 1 and 2: 2; steeper warns, past the limits of AerodromeRules.Gradients.cs it is refused), and how far the ground may stand off its straight grade, metres.</summary>
        public double MaxGradientPct = 1, MaxGradientSmallPct = 2, MaxGradingM = 4;

        // ---------------------------------------------------------------- taxiways and stands

        /// <summary>A taxiway closer to the runway than this share of Table 3-1 is refused (an aeronautical study allows less than the table, not much less) [E].</summary>
        public double TaxiwaySeparationLimitShare = 0.8;

        /// <summary>The staging strip at the head of each stand where the turn's vehicles wait, metres (decision AC2; handling research ≈ 7 m [E]).</summary>
        public float StagingStripM = 7f;

        /// <summary>A stand's slope, percent: at most (Annex 14 §3.13.6: 1; steeper is refused), at least (the FAA's 0.5 for drainage, 0 elsewhere; flatter warns).</summary>
        public double StandSlopeMaxPct = 1, StandSlopeMinPct = 0;

        // ---------------------------------------------------------------- rescue and fire-fighting

        /// <summary>Response time to the runway, seconds: preferred (warns above), limit (above, the fire category is capped, decision AR4).</summary>
        public double FirePreferredS = 120, FireLimitS = 180;

        /// <summary>The fire category when the response is too slow: aircraft that need more are refused (decision AR4) [E].</summary>
        public int FireLateCategory = 5;

        /// <summary>Where the response is measured to: every point of each runway (ICAO, false) or the middle of the farthest runway (FAA 14 CFR 139.319, true).</summary>
        public bool FireToMidpoint;

        /// <summary>A fire tender's turn-out time before it drives, seconds, and its mean speed over airside paths, km/h [E: tenders reach 80 km/h in about 25 s and run faster on the runway; at 80 one station at the apron's end covers a 4.2 km runway in the 180 s].</summary>
        public double FireTurnOutS = 30, FireSpeedKmh = 80;

        // ---------------------------------------------------------------- winter

        /// <summary>Minutes a departure is held at its stand on a frost day without a de-icing pad (decision AR5: 10–15 [E]).</summary>
        public double DeIcingDelayMin = 12;

        // ---------------------------------------------------------------- turnaround and fuel

        /// <summary>Whether aircraft may be refuelled with passengers on board (decision AG2: on; a region may turn it off).</summary>
        public bool FuelWithPassengers = true;

        /// <summary>What jet fuel (Jet A-1) and avgas cost the airport's fuel supplier, cents a litre (decision AF2; [E] 2026 into-plane prices before taxes).</summary>
        public long JetFuelCentsPerLitre = 70, AvgasCentsPerLitre = 250;

        /// <summary>What the fuel supplier adds to the price for each litre it puts into a plane, cents (the into-plane fee) [E].</summary>
        public long IntoPlaneFeeCentsPerLitre = 3;

        /// <summary>A flight's sector, km, for the fuel it takes on, by size: turboprop, narrow-body, wide-body [E].</summary>
        public double SectorShortKm = 450, SectorMediumKm = 1_500, SectorLongKm = 7_000;

        // ---------------------------------------------------------------- capacity and money

        /// <summary>
        /// A year's passengers over the busy hour's, by size (decision AC3, the
        /// FAA's typical peak hour shares): below 1 M a year, 1–10 M, 10–20 M, from 20 M.
        /// </summary>
        public int BusyHoursSmall = 2_000, BusyHoursMedium = 2_500, BusyHoursLarge = 2_900, BusyHoursHub = 3_300;

        /// <summary>What a concessionaire pays the city, basis points of the airport's charges (decision AC6) [E].</summary>
        public int ConcessionFeeBp = 2_500;

        /// <summary>Yearly upkeep, basis points of a part's price: buildings and pavement, and mechanical parts (bridges, hydrants) [E: 2–3 % and 4–6 %].</summary>
        public int UpkeepBuildingBp = 250, UpkeepMechanicalBp = 500;

        // ---------------------------------------------------------------- heliports and vertiports

        /// <summary>The heliport and vertiport rules (issue #1423): the sub-table <c>aerodrome_rules.heliport</c>, its names given here as <c>heliport.&lt;name&gt;</c>.</summary>
        public HeliportRules Heliport = new HeliportRules();

        // ---------------------------------------------------------------- air traffic control

        /// <summary>Air traffic control and navigation aids (issue #1418): the <c>atc</c> sub-table, its fields given as <c>atc.&lt;name&gt;</c>.</summary>
        public AtcRules Atc = new AtcRules();

        // ---------------------------------------------------------------- the table

        /// <summary>The defaults (ICAO, with EASA's visual code 3 values).</summary>
        public static AerodromeRules Default { get; } = new AerodromeRules();

        // The ruleset's table and country, and the rules of the region in force, worked out again when the country changes.
        static AerodromeRules s_Base;
        static string s_RulesetCountry = string.Empty;
        static AerodromeRules s_Current;
        static NoiseRules s_Noise = NoiseRules.Default;
        static string s_Country = string.Empty, s_Said;

        /// <summary>The noise sub-table (<c>aerodrome_rules.noise</c>, issue #1422); null for the defaults. Read apart from the fields above: <see cref="NoiseNow"/> is the one in force.</summary>
        public NoiseRules Noise;

        /// <summary>
        /// The country whose region applies: the ruleset's (<paramref name="rulesetCountry"/>), else the game's
        /// (<see cref="Setup.GameSetup.RailCountry"/>: the map's when the ruleset has none, saved with the game; issue #1445). Upper case, or empty.
        /// </summary>
        public static string CountryInForce(string rulesetCountry) =>
            !string.IsNullOrEmpty(rulesetCountry) ? rulesetCountry : (Setup.GameSetup.Current?.RailCountry ?? string.Empty).Trim().ToUpperInvariant();

        static void Refresh()
        {
            // The rules are read in loops: nothing is worked out while the game names the same country (the same string).
            string said = Setup.GameSetup.Current?.RailCountry;
            if (ReferenceEquals(said, s_Said)) return;
            string country = CountryInForce(s_RulesetCountry);
            if (!string.Equals(country, s_Country, StringComparison.Ordinal)) Work(country);
            s_Said = said;
        }

        static void Work(string country)
        {
            s_Current = s_Base?.ForCountry(country);
            s_Noise = (s_Base?.Noise ?? NoiseRules.Default).ForCountry(country);
            s_Country = country;
        }

        /// <summary>The noise rules in force for the city: the ruleset's <c>noise</c> table (or the defaults) with its region's fields applied for the country, so the US gets DNL.</summary>
        public static NoiseRules NoiseNow
        {
            get
            {
                Refresh();
                return s_Noise;
            }
        }

        /// <summary>The rules in force for the city: the ruleset's, its region's fields applied for the ruleset's (or the map's) country; the defaults when none.</summary>
        public static AerodromeRules Current
        {
            get
            {
                if (s_Base == null) return Default;
                Refresh();
                return s_Current;
            }
        }

        /// <summary>Sets the rules in force (the ruleset, when it loads; null for the defaults) for the ruleset's country (empty: the game's, <see cref="CountryInForce"/>).</summary>
        public static void Set(AerodromeRules rules, string country)
        {
            s_Base = rules;
            s_RulesetCountry = (country ?? string.Empty).Trim().ToUpperInvariant();
            s_Said = Setup.GameSetup.Current?.RailCountry;
            Work(CountryInForce(s_RulesetCountry));
        }

        /// <summary>The regions' overrides: each its countries and its fields (as <see cref="Apply"/> takes them).</summary>
        public readonly List<AerodromeRegion> Regions = new List<AerodromeRegion>();

        /// <summary>A copy with the fields of the region holding <paramref name="country"/> applied (the copy itself when none does).</summary>
        public AerodromeRules ForCountry(string country)
        {
            AerodromeRules copy = Clone();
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

        public AerodromeRules Clone()
        {
            var copy = (AerodromeRules)MemberwiseClone();
            // The regions list is read-only once loaded; the copy shares it. The sub-tables are copied (a region changes them).
            copy.Heliport = Heliport.Clone();
            copy.Runways = Runways.Clone();
            copy.Atc = Atc.Clone();   // issue #1418
            copy.Cargo = Cargo.Clone();   // issue #1421
            return copy;
        }

        /// <summary>The field names <see cref="Apply"/> knows, in a fixed order (docs/AVIATION.md lists them).</summary>
        public static readonly string[] Keys =
        {
            "resa_preferred_m", "resa_limit_m", "elevation_pct_per_300m", "temperature_pct_per_c", "slope_pct_per_pct", "payload_cut_share",
            "crosswind_long_kt", "crosswind_mid_kt", "crosswind_short_kt", "usability_preferred_pct", "visual_strip_code3_m", "visual_code3_taxiway_extra_m",
            "max_gradient_pct", "max_gradient_small_pct", "max_grading_m", "taxiway_separation_limit_share", "staging_strip_m",
            "stand_slope_max_pct", "stand_slope_min_pct", "fire_preferred_s", "fire_limit_s", "fire_late_category", "fire_to_midpoint",
            "fire_turn_out_s", "fire_speed_kmh", "deicing_delay_min", "fuel_with_passengers", "jet_fuel_cents_per_litre", "avgas_cents_per_litre",
            "into_plane_fee_cents_per_litre", "sector_short_km", "sector_medium_km", "sector_long_km", "busy_hours_small", "busy_hours_medium",
            "busy_hours_large", "busy_hours_hub", "concession_fee_bp", "upkeep_building_bp", "upkeep_mechanical_bp",
        };

        /// <summary>
        /// Sets one field by its ruleset name from its text (a number in
        /// invariant culture, or true/false); throws <see cref="FormatException"/>
        /// with a message for an unknown name or a value out of its range.
        /// </summary>
        public void Apply(string key, string value)
        {
            if (key != null && key.StartsWith(HeliportRules.Prefix, StringComparison.Ordinal))
            {
                Heliport.Apply(key.Substring(HeliportRules.Prefix.Length), value);
                return;
            }

            if (ApplyRunways(key, value) || ApplyGradients(key, value)) return;
            switch (key)
            {
                case "resa_preferred_m": ResaPreferredM = Num(key, value, 0, 2_000); break;
                case "resa_limit_m": ResaLimitM = Num(key, value, 0, 2_000); break;
                case "elevation_pct_per_300m": ElevationPctPer300M = Num(key, value, 0, 50); break;
                case "temperature_pct_per_c": TemperaturePctPerC = Num(key, value, 0, 10); break;
                case "slope_pct_per_pct": SlopePctPerPct = Num(key, value, 0, 50); break;
                case "payload_cut_share": PayloadCutShare = Num(key, value, 0.5, 1); break;
                case "crosswind_long_kt": CrosswindLongKt = Num(key, value, 1, 60); break;
                case "crosswind_mid_kt": CrosswindMidKt = Num(key, value, 1, 60); break;
                case "crosswind_short_kt": CrosswindShortKt = Num(key, value, 1, 60); break;
                case "usability_preferred_pct": UsabilityPreferredPct = Num(key, value, 0, 100); break;
                case "visual_strip_code3_m": VisualStripCode3M = (float)Num(key, value, 20, 200); break;
                case "visual_code3_taxiway_extra_m": VisualCode3TaxiwayExtraM = (float)Num(key, value, 0, 100); break;
                case "max_gradient_pct": MaxGradientPct = Num(key, value, 0.1, 5); break;
                case "max_gradient_small_pct": MaxGradientSmallPct = Num(key, value, 0.1, 5); break;
                case "max_grading_m": MaxGradingM = Num(key, value, 0, 50); break;
                case "taxiway_separation_limit_share": TaxiwaySeparationLimitShare = Num(key, value, 0.3, 1); break;
                case "staging_strip_m": StagingStripM = (float)Num(key, value, 0, 30); break;
                case "stand_slope_max_pct": StandSlopeMaxPct = Num(key, value, 0, 5); break;
                case "stand_slope_min_pct": StandSlopeMinPct = Num(key, value, 0, 5); break;
                case "fire_preferred_s": FirePreferredS = Num(key, value, 10, 1_800); break;
                case "fire_limit_s": FireLimitS = Num(key, value, 10, 1_800); break;
                case "fire_late_category": FireLateCategory = (int)Num(key, value, 0, 10); break;
                case "fire_to_midpoint": FireToMidpoint = Bool(key, value); break;
                case "fire_turn_out_s": FireTurnOutS = Num(key, value, 0, 600); break;
                case "fire_speed_kmh": FireSpeedKmh = Num(key, value, 5, 200); break;
                case "deicing_delay_min": DeIcingDelayMin = Num(key, value, 0, 120); break;
                case "fuel_with_passengers": FuelWithPassengers = Bool(key, value); break;
                case "jet_fuel_cents_per_litre": JetFuelCentsPerLitre = (long)Num(key, value, 0, 100_000); break;
                case "avgas_cents_per_litre": AvgasCentsPerLitre = (long)Num(key, value, 0, 100_000); break;
                case "into_plane_fee_cents_per_litre": IntoPlaneFeeCentsPerLitre = (long)Num(key, value, 0, 10_000); break;
                case "sector_short_km": SectorShortKm = Num(key, value, 10, 20_000); break;
                case "sector_medium_km": SectorMediumKm = Num(key, value, 10, 20_000); break;
                case "sector_long_km": SectorLongKm = Num(key, value, 10, 20_000); break;
                case "busy_hours_small": BusyHoursSmall = (int)Num(key, value, 100, 8_760); break;
                case "busy_hours_medium": BusyHoursMedium = (int)Num(key, value, 100, 8_760); break;
                case "busy_hours_large": BusyHoursLarge = (int)Num(key, value, 100, 8_760); break;
                case "busy_hours_hub": BusyHoursHub = (int)Num(key, value, 100, 8_760); break;
                case "concession_fee_bp": ConcessionFeeBp = (int)Num(key, value, 0, 10_000); break;
                case "upkeep_building_bp": UpkeepBuildingBp = (int)Num(key, value, 0, 10_000); break;
                case "upkeep_mechanical_bp": UpkeepMechanicalBp = (int)Num(key, value, 0, 10_000); break;
                default:
                    // The lanes' own sub-tables, their fields as "<table>.<field>": aerodrome_rules.fuel (issue #1420), aerodrome_rules.terminals (#1416).
                    if (key.StartsWith("fuel.", StringComparison.Ordinal))
                    {
                        ApplyFuel(key.Substring(5), value);
                        break;
                    }

                    // The atc sub-table (issue #1418): its fields come as "atc.<name>".
                    if (key.StartsWith(AtcPrefix, StringComparison.Ordinal))
                    {
                        Atc.Apply(key.Substring(AtcPrefix.Length), value);
                        break;
                    }

                    // Air cargo's (aerodrome_rules.cargo, issue #1421) as "cargo.<field>".
                    if (key.StartsWith(AirCargoRules.Prefix, StringComparison.Ordinal))
                    {
                        Cargo.Apply(key.Substring(AirCargoRules.Prefix.Length), value);
                        break;
                    }

                    // Ground handling's (aerodrome_rules.handling, #1417 follow-up) as "handling.<field>"; the terminals' (#1416).
                    if (ApplyHandling(key, value)) break;
                    if (ApplyTerminals(key, value)) break;
                    if (ApplyLight(key, value)) break;
                    throw new FormatException($"aerodrome_rules has no field '{key}' (one of: {string.Join(", ", Keys)}, {string.Join(", ", GradientKeys)}, or fuel.<field>: {string.Join(", ", FuelKeys)}, or atc.<field>, or cargo.<field>, or {string.Join(", ", HandlingKeys)}, or {string.Join(", ", TerminalKeys)}, or {string.Join(", ", LightKeys)})");
            }
        }

        /// <summary>The prefix of the atc sub-table's fields (issue #1418).</summary>
        public const string AtcPrefix = "atc.";

        static double Num(string key, string value, double min, double max)
        {
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || double.IsNaN(v))
            {
                throw new FormatException($"aerodrome_rules: '{key}' must be a number, not \"{value}\"");
            }

            if (v < min || v > max) throw new FormatException($"aerodrome_rules: '{key}' must be {min.ToString(CultureInfo.InvariantCulture)} to {max.ToString(CultureInfo.InvariantCulture)}");
            return v;
        }

        static bool Bool(string key, string value)
        {
            switch ((value ?? "").Trim().ToLowerInvariant())
            {
                case "true": case "1": return true;
                case "false": case "0": return false;
                default: throw new FormatException($"aerodrome_rules: '{key}' must be true or false");
            }
        }

        /// <summary>
        /// Reads the table from its fields as text (the ruleset hands them over
        /// from Lua): the base fields, then each region's (a key <c>regions</c>
        /// holds them, read by the caller into <paramref name="regions"/>). A
        /// country in two regions is refused.
        /// </summary>
        public static AerodromeRules Read(IEnumerable<KeyValuePair<string, string>> fields, IEnumerable<AerodromeRegion> regions)
        {
            var rules = new AerodromeRules();
            if (fields != null)
            {
                foreach (KeyValuePair<string, string> kv in fields) rules.Apply(kv.Key, kv.Value);
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            if (regions != null)
            {
                foreach (AerodromeRegion r in regions)
                {
                    foreach (string c in r.Countries)
                    {
                        if (!seen.Add(c)) throw new FormatException($"aerodrome_rules: country '{c}' is in two regions");
                    }

                    // Check the fields now, so a wrong one is reported at load and not when a city in that country opens.
                    AerodromeRules probe = rules.Clone();
                    foreach (KeyValuePair<string, string> kv in r.Fields) probe.Apply(kv.Key, kv.Value);
                    rules.Regions.Add(r);
                }
            }

            return rules;
        }

        /// <summary>The busy hours of a year for an airport of this many passengers a year (decision AC3).</summary>
        public int BusyHoursFor(long passengersPerYear) =>
            passengersPerYear < 1_000_000 ? BusyHoursSmall : passengersPerYear < 10_000_000 ? BusyHoursMedium : passengersPerYear < 20_000_000 ? BusyHoursLarge : BusyHoursHub;
    }

    /// <summary>One region of <c>aerodrome_rules.regions</c>: its countries (ISO codes, upper case) and its fields as text.</summary>
    public sealed class AerodromeRegion
    {
        public string Key = string.Empty;
        public readonly HashSet<string> Countries = new HashSet<string>(StringComparer.Ordinal);
        public readonly List<KeyValuePair<string, string>> Fields = new List<KeyValuePair<string, string>>();

        public AerodromeRegion(string key, IEnumerable<string> countries)
        {
            Key = key ?? string.Empty;
            if (countries != null)
            {
                foreach (string c in countries)
                {
                    if (!string.IsNullOrWhiteSpace(c)) Countries.Add(c.Trim().ToUpperInvariant());
                }
            }
        }

        public AerodromeRegion Set(string key, string value)
        {
            Fields.Add(new KeyValuePair<string, string>(key, value));
            return this;
        }
    }
}
