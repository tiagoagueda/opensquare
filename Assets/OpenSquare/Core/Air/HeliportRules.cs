using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenSquare.Core.Air
{
    /// <summary>How hard a rule bites (heliport rules, issue #1423): not at all, a warning, or a refusal.</summary>
    public enum RuleLevel : byte
    {
        Off = 0,
        Warn = 1,
        Refuse = 2,
    }

    /// <summary>
    /// The heliport and vertiport rules (issue #1423, decisions AH1 to AH4;
    /// docs/AVIATION.md "Heliports and vertiports"): the sub-table
    /// <c>aerodrome_rules.heliport</c> of the ruleset, whose fields are given
    /// here by their ruleset names with the prefix <c>heliport.</c> (the Lua
    /// reader flattens the sub-table, in <c>regions</c> too, so a region
    /// overrides single fields as it does for the airport rules). The defaults
    /// are ICAO Annex 14 volume II's with EASA's performance class rule. Held by
    /// <see cref="AerodromeRules.Heliport"/>.
    /// </summary>
    public sealed class HeliportRules
    {
        /// <summary>The prefix of the field names in <see cref="AerodromeRules.Apply"/>.</summary>
        public const string Prefix = "heliport.";

        /// <summary>The design helicopter's length D (rotors turning) of a pad that gives none: the old heliports (decision AH1), metres.</summary>
        public double DefaultDM = 13;

        /// <summary>The take-off area (FATO) is this many D (ICAO and FAA general aviation 1.5; the FAA's transport pads 1.66), at least <see cref="FatoMinM"/>.</summary>
        public double FatoFactor = 1.5, FatoMinM = 0;

        /// <summary>The touchdown area (TLOF) is this many D (0.83).</summary>
        public double TlofFactor = 0.83;

        /// <summary>The safety area round the FATO: the larger of this many D (0.25) and this many metres (3).</summary>
        public double SafetyFactor = 0.25, SafetyMinM = 3;

        /// <summary>A pad has at least this many approach paths, this many degrees apart at the widest (Annex 14 4.2.7: 2 and 135).</summary>
        public int MinPaths = 2;
        public double PathSeparationDeg = 135;

        /// <summary>The approach and take-off surface's slope, percent (category C and the FAA's 8:1: 12.5), and how much it widens each side, percent (15).</summary>
        public double SlopePct = 12.5, DivergencePct = 15;

        /// <summary>How far the surface runs, metres (the airspace layer's 1 km).</summary>
        public double SurfaceLengthM = 1_000;

        /// <summary>
        /// The twin-engine rule (decision AH2): at an elevated or congested pad only a helicopter that
        /// can fly performance class 1 (<see cref="Transit.HelicopterServiceType.Class1"/>) may fly. The EU and
        /// the UK turn it on (<see cref="RuleLevel.Refuse"/>), the US only warns.
        /// </summary>
        public RuleLevel Class1 = RuleLevel.Refuse;

        /// <summary>Movements (take-offs and landings) a pad takes in its busy hour: more than the preferred value warns, more than the limit refuses (decision AH3).</summary>
        public int MovementsPreferred = 6, MovementsLimit = 12;

        /// <summary>A cap on a pad's movements an hour the region sets (0: none); the player's own cap on a pad (<see cref="AirportPart.Count"/>) lowers it.</summary>
        public int MovementCap = 0;

        /// <summary>Fire cover (decision AH4): an elevated pad needs a fire station of its category, a pad on the ground only warns.</summary>
        public RuleLevel FireElevated = RuleLevel.Refuse, FireGround = RuleLevel.Warn;

        /// <summary>The helicopter's overall length as a share of D (the fuselage, for the fire category) [E], and the lengths where categories H1, H2 and H3 begin, metres (Annex 14 table 6-1: 8, 12, 16).</summary>
        public double FuselageShare = 0.8, FireH1M = 8, FireH2M = 12, FireH3M = 16;

        /// <summary>An elevated pad on a building needs a lift or a stair core to reach it.</summary>
        public RuleLevel ElevatedCore = RuleLevel.Refuse;

        /// <summary>The vertiport's reference volume (EASA PTS-VPT-DSN D.485, "type 1"): this tall, metres, this many D wide and this many D long.</summary>
        public double VerticalBoxM = 30.5, VerticalBoxWidthD = 3, VerticalBoxLengthD = 4;

        /// <summary>A stand is this many D across (Annex 14: a 1.2 D circle).</summary>
        public double StandFactor = 1.2;

        /// <summary>The field names <see cref="Apply"/> knows (without the prefix), in a fixed order.</summary>
        public static readonly string[] Keys =
        {
            "default_d_m", "fato_factor", "fato_min_m", "tlof_factor", "safety_factor", "safety_min_m", "min_paths", "path_separation_deg",
            "slope_pct", "divergence_pct", "surface_length_m", "class1", "movements_preferred", "movements_limit", "movement_cap",
            "fire_elevated", "fire_ground", "fuselage_share", "fire_h1_m", "fire_h2_m", "fire_h3_m", "elevated_core",
            "vertical_box_m", "vertical_box_width_d", "vertical_box_length_d", "stand_factor",
        };

        public HeliportRules Clone() => (HeliportRules)MemberwiseClone();

        /// <summary>Sets one field by its name (without the prefix) from its text; throws <see cref="FormatException"/> for an unknown name or a value out of range. A level is 0 (off), 1 (warns) or 2 (refuses), or the words off, warn and refuse.</summary>
        public void Apply(string key, string value)
        {
            switch (key)
            {
                case "default_d_m": DefaultDM = Num(key, value, 3, 40); break;
                case "fato_factor": FatoFactor = Num(key, value, 1, 3); break;
                case "fato_min_m": FatoMinM = Num(key, value, 0, 100); break;
                case "tlof_factor": TlofFactor = Num(key, value, 0.3, 1.5); break;
                case "safety_factor": SafetyFactor = Num(key, value, 0, 2); break;
                case "safety_min_m": SafetyMinM = Num(key, value, 0, 30); break;
                case "min_paths": MinPaths = (int)Num(key, value, 1, 4); break;
                case "path_separation_deg": PathSeparationDeg = Num(key, value, 0, 180); break;
                case "slope_pct": SlopePct = Num(key, value, 1, 50); break;
                case "divergence_pct": DivergencePct = Num(key, value, 0, 50); break;
                case "surface_length_m": SurfaceLengthM = Num(key, value, 100, 10_000); break;
                case "class1": Class1 = Level(key, value); break;
                case "movements_preferred": MovementsPreferred = (int)Num(key, value, 1, 200); break;
                case "movements_limit": MovementsLimit = (int)Num(key, value, 1, 200); break;
                case "movement_cap": MovementCap = (int)Num(key, value, 0, 200); break;
                case "fire_elevated": FireElevated = Level(key, value); break;
                case "fire_ground": FireGround = Level(key, value); break;
                case "fuselage_share": FuselageShare = Num(key, value, 0.3, 1); break;
                case "fire_h1_m": FireH1M = Num(key, value, 1, 100); break;
                case "fire_h2_m": FireH2M = Num(key, value, 1, 100); break;
                case "fire_h3_m": FireH3M = Num(key, value, 1, 100); break;
                case "elevated_core": ElevatedCore = Level(key, value); break;
                case "vertical_box_m": VerticalBoxM = Num(key, value, 5, 200); break;
                case "vertical_box_width_d": VerticalBoxWidthD = Num(key, value, 1, 10); break;
                case "vertical_box_length_d": VerticalBoxLengthD = Num(key, value, 1, 10); break;
                case "stand_factor": StandFactor = Num(key, value, 1, 3); break;
                default: throw new FormatException($"aerodrome_rules.heliport has no field '{key}' (one of: {string.Join(", ", Keys)})");
            }
        }

        static double Num(string key, string value, double min, double max)
        {
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || double.IsNaN(v))
                throw new FormatException($"aerodrome_rules.heliport: '{key}' must be a number, not \"{value}\"");
            if (v < min || v > max)
                throw new FormatException($"aerodrome_rules.heliport: '{key}' must be {min.ToString(CultureInfo.InvariantCulture)} to {max.ToString(CultureInfo.InvariantCulture)}");
            return v;
        }

        static RuleLevel Level(string key, string value)
        {
            switch ((value ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "0": case "off": case "false": return RuleLevel.Off;
                case "1": case "warn": return RuleLevel.Warn;
                case "2": case "refuse": case "true": return RuleLevel.Refuse;
                default: throw new FormatException($"aerodrome_rules.heliport: '{key}' must be 0 (off), 1 (warns) or 2 (refuses)");
            }
        }
    }
}
