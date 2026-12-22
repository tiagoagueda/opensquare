using System;
using System.Globalization;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The ruleset's <c>aerodrome_rules.atc</c> table (issue #1418; docs/AVIATION.md
    /// "Air traffic control"): the tower tiers' rates, the approach categories'
    /// minima, the arrival gaps, the siting distances and the air navigation
    /// service's fee. A region overrides single fields as for the rest of
    /// <c>aerodrome_rules</c> (<c>regions.&lt;name&gt;.atc</c>). Values marked [E] are
    /// game picks from the research; [P]/[S] are sourced (research-atc).
    /// </summary>
    public sealed class AtcRules
    {
        // ---------------------------------------------------------------- tower tiers (decision AC8)

        /// <summary>Movements an hour at most with only a windsock (an uncontrolled field, visual, by day) and with an AFIS unit [E].</summary>
        public int WindsockMovements = 10, AfisMovements = 15;

        /// <summary>Whether an AFIS field may take instrument approaches (Europe's AFIS fields do) and fly at night.</summary>
        public bool AfisInstrument = true, AfisNight = true;

        // ---------------------------------------------------------------- siting (AC9, AX5)

        /// <summary>The tower's eye must look down at least this angle onto the farthest runway end and stand, degrees (FAA 6480.4: 0.8° [P]).</summary>
        public double TowerViewDeg = 0.8;

        /// <summary>The glide path stands this far in from its threshold and to the side, metres: CASA's ranges 225–380 and 120–210 [P]; outside them warns.</summary>
        public double GlidePathInMinM = 225, GlidePathInMaxM = 380, GlidePathSideMinM = 120, GlidePathSideMaxM = 210;

        /// <summary>The localiser's critical area: how far either side of the centre line and how far towards the runway from the localiser, metres (ICAO's CAT I area about 120 × 300 m either side [S]).</summary>
        public double LocaliserCriticalHalfM = 60, LocaliserCriticalLengthM = 300;

        /// <summary>A VOR's or DME's protected circle, metres, and its slope above, degrees (EUR Doc 015: 3 km, 1° [S]); a building that rises through it warns.</summary>
        public double VorProtectM = 3_000, VorProtectDeg = 1;

        /// <summary>A radar's protected circle and slope (EUR Doc 015: 15 km, 0.25° [S, unverified]).</summary>
        public double RadarProtectM = 15_000, RadarProtectDeg = 0.25;

        /// <summary>Wind turbines within this distance of a radar clutter it unless mitigation is bought, metres [E: UK practice looked out to 74 km; 30 km is a game pick].</summary>
        public double RadarTurbineM = 30_000;

        /// <summary>What mitigation of wind-turbine clutter (range-azimuth blanking with a transponder zone) costs, cents [E].</summary>
        public long RadarMitigationCents = 400_000_000;

        /// <summary>Minutes a turnaround takes longer at a stand the tower cannot see (decision AX8: follow-me, slower) [E].</summary>
        public double HiddenStandDelayMin = 6;

        // ---------------------------------------------------------------- approach categories and minima (AC10, AX1)

        /// <summary>Decision height, metres, and visibility (RVR), metres: visual (VMC: 450 m ceiling, 5 km [P: ICAO VMC in a control zone]).</summary>
        public double VisualCeilingM = 450, VisualVisibilityM = 5_000;

        /// <summary>A non-precision approach's minimum descent height and visibility (about 400 ft, 1 500 m [E]); with approach lights the visibility drops to <see cref="NonPrecisionLitVisibilityM"/>.</summary>
        public double NonPrecisionDhM = 120, NonPrecisionVisibilityM = 1_500, NonPrecisionLitVisibilityM = 1_000;

        /// <summary>CAT I: 60 m and RVR 550 m with full approach lights (ICAO [P]); with simple lights 800 m, without 1 000 m (EU-OPS's intermediate and no-light rows [S]).</summary>
        public double CatIDhM = 60, CatIRvrM = 550, CatISimpleLightsRvrM = 800, CatINoLightsRvrM = 1_000;

        /// <summary>CAT II: 30 m and RVR 300 m [P]; CAT III: 15 m and RVR 175 m (IIIA [P]).</summary>
        public double CatIIDhM = 30, CatIIRvrM = 300, CatIIIDhM = 15, CatIIIRvrM = 175;

        /// <summary>A take-off needs this visibility (RVR), metres: without low-visibility kit (RVR sensors and CAT II lights) and with it [E: 400 and 125 m, the usual LVTO steps].</summary>
        public double TakeOffRvrM = 400, TakeOffLvpRvrM = 125;

        /// <summary>A plane held in its stack below the minima longer than this diverts to another airport, minutes [E].</summary>
        public double DivertAfterMin = 30;

        /// <summary>A building that rises through the soft (approach) layer raises that end's decision height by its excess and this margin, metres (decision AC5) [E].</summary>
        public double ObstacleMarginM = 15;

        // ---------------------------------------------------------------- arrival gaps (AC1)

        /// <summary>Seconds between arrivals: procedural (no surveillance), with radar or ADS-B/MLAT, with both (the 2.5 NM rule) [E, derived from 5 / 3 / 2.5 NM at about 140 kt].</summary>
        public double ProceduralGapS = 150, SurveillanceGapS = 90, CloseGapS = 75;

        /// <summary>Whether ADS-B and multilateration alone give radar separation (EASA and the FAA allow it).</summary>
        public bool AdsbSeparation = true;

        /// <summary>Under instrument conditions (below the visual minima) the gap grows by this share; in low visibility (below CAT I) on an ILS it is at least <see cref="LowVisibilityIlsGapS"/> (the critical areas; GBAS has none) [E].</summary>
        public double InstrumentGapShare = 0.2, LowVisibilityIlsGapS = 150;

        /// <summary>Below this visibility, metres, without a ground radar the gap grows by <see cref="NoGroundRadarFogGapS"/> (planes taxi slowly by sight) [E].</summary>
        public double GroundRadarVisibilityM = 400, NoGroundRadarFogGapS = 30;

        // ---------------------------------------------------------------- airspace (AX3)

        /// <summary>The control zone's radius round the aerodrome, metres (≥ 5 NM, ICAO Annex 11 / SERA [P]; a US class D about 4 NM [E]), and its top above the aerodrome, metres.</summary>
        public double ControlZoneM = 9_300, ControlZoneTopM = 750;

        /// <summary>The terminal area: each approach and climb path widened by this either side, metres [E], up to this above the aerodrome.</summary>
        public double TerminalAreaHalfM = 3_000, TerminalAreaTopM = 3_000;

        /// <summary>Two airports closer than this warn (their control zones overlap), metres [E].</summary>
        public double AirportsCloseM = 10_000;

        /// <summary>Two airports whose final approaches cross below this height are refused, metres (the airspace book's 300 m level step).</summary>
        public double FinalsCrossBelowM = 300;

        // ---------------------------------------------------------------- payment (AC6)

        /// <summary>What the state's air navigation service charges the operator for each landing, cents [E: European tower charges of €50–300 a landing].</summary>
        public long AnspFeeCentsPerLanding = 12_000;

        // ---------------------------------------------------------------- the table

        public AtcRules Clone() => (AtcRules)MemberwiseClone();

        /// <summary>The field names <see cref="Apply"/> knows (each <c>aerodrome_rules.atc.&lt;name&gt;</c>), in a fixed order.</summary>
        public static readonly string[] Keys =
        {
            "windsock_movements", "afis_movements", "afis_instrument", "afis_night",
            "tower_view_deg", "glide_path_in_min_m", "glide_path_in_max_m", "glide_path_side_min_m", "glide_path_side_max_m",
            "localiser_critical_half_m", "localiser_critical_length_m", "vor_protect_m", "vor_protect_deg", "radar_protect_m", "radar_protect_deg",
            "radar_turbine_m", "radar_mitigation_cents", "hidden_stand_delay_min",
            "visual_ceiling_m", "visual_visibility_m", "non_precision_dh_m", "non_precision_visibility_m", "non_precision_lit_visibility_m",
            "cat1_dh_m", "cat1_rvr_m", "cat1_simple_lights_rvr_m", "cat1_no_lights_rvr_m", "cat2_dh_m", "cat2_rvr_m", "cat3_dh_m", "cat3_rvr_m",
            "take_off_rvr_m", "take_off_lvp_rvr_m", "divert_after_min", "obstacle_margin_m",
            "procedural_gap_s", "surveillance_gap_s", "close_gap_s", "adsb_separation", "instrument_gap_share", "low_visibility_ils_gap_s",
            "ground_radar_visibility_m", "no_ground_radar_fog_gap_s",
            "control_zone_m", "control_zone_top_m", "terminal_area_half_m", "terminal_area_top_m", "airports_close_m", "finals_cross_below_m",
            "ansp_fee_cents_per_landing",
        };

        /// <summary>Sets one field by its name (without the <c>atc.</c>); throws <see cref="FormatException"/> for an unknown name or a value out of range.</summary>
        public void Apply(string key, string value)
        {
            switch (key)
            {
                case "windsock_movements": WindsockMovements = (int)Num(key, value, 1, 100); break;
                case "afis_movements": AfisMovements = (int)Num(key, value, 1, 100); break;
                case "afis_instrument": AfisInstrument = Bool(key, value); break;
                case "afis_night": AfisNight = Bool(key, value); break;
                case "tower_view_deg": TowerViewDeg = Num(key, value, 0, 10); break;
                case "glide_path_in_min_m": GlidePathInMinM = Num(key, value, 0, 2_000); break;
                case "glide_path_in_max_m": GlidePathInMaxM = Num(key, value, 0, 2_000); break;
                case "glide_path_side_min_m": GlidePathSideMinM = Num(key, value, 0, 1_000); break;
                case "glide_path_side_max_m": GlidePathSideMaxM = Num(key, value, 0, 1_000); break;
                case "localiser_critical_half_m": LocaliserCriticalHalfM = Num(key, value, 0, 1_000); break;
                case "localiser_critical_length_m": LocaliserCriticalLengthM = Num(key, value, 0, 5_000); break;
                case "vor_protect_m": VorProtectM = Num(key, value, 0, 50_000); break;
                case "vor_protect_deg": VorProtectDeg = Num(key, value, 0, 10); break;
                case "radar_protect_m": RadarProtectM = Num(key, value, 0, 100_000); break;
                case "radar_protect_deg": RadarProtectDeg = Num(key, value, 0, 10); break;
                case "radar_turbine_m": RadarTurbineM = Num(key, value, 0, 200_000); break;
                case "radar_mitigation_cents": RadarMitigationCents = (long)Num(key, value, 0, 1e12); break;
                case "hidden_stand_delay_min": HiddenStandDelayMin = Num(key, value, 0, 120); break;
                case "visual_ceiling_m": VisualCeilingM = Num(key, value, 0, 3_000); break;
                case "visual_visibility_m": VisualVisibilityM = Num(key, value, 0, 50_000); break;
                case "non_precision_dh_m": NonPrecisionDhM = Num(key, value, 0, 1_000); break;
                case "non_precision_visibility_m": NonPrecisionVisibilityM = Num(key, value, 0, 20_000); break;
                case "non_precision_lit_visibility_m": NonPrecisionLitVisibilityM = Num(key, value, 0, 20_000); break;
                case "cat1_dh_m": CatIDhM = Num(key, value, 0, 1_000); break;
                case "cat1_rvr_m": CatIRvrM = Num(key, value, 0, 20_000); break;
                case "cat1_simple_lights_rvr_m": CatISimpleLightsRvrM = Num(key, value, 0, 20_000); break;
                case "cat1_no_lights_rvr_m": CatINoLightsRvrM = Num(key, value, 0, 20_000); break;
                case "cat2_dh_m": CatIIDhM = Num(key, value, 0, 1_000); break;
                case "cat2_rvr_m": CatIIRvrM = Num(key, value, 0, 20_000); break;
                case "cat3_dh_m": CatIIIDhM = Num(key, value, 0, 1_000); break;
                case "cat3_rvr_m": CatIIIRvrM = Num(key, value, 0, 20_000); break;
                case "take_off_rvr_m": TakeOffRvrM = Num(key, value, 0, 20_000); break;
                case "take_off_lvp_rvr_m": TakeOffLvpRvrM = Num(key, value, 0, 20_000); break;
                case "divert_after_min": DivertAfterMin = Num(key, value, 1, 600); break;
                case "obstacle_margin_m": ObstacleMarginM = Num(key, value, 0, 500); break;
                case "procedural_gap_s": ProceduralGapS = Num(key, value, 30, 1_200); break;
                case "surveillance_gap_s": SurveillanceGapS = Num(key, value, 30, 1_200); break;
                case "close_gap_s": CloseGapS = Num(key, value, 30, 1_200); break;
                case "adsb_separation": AdsbSeparation = Bool(key, value); break;
                case "instrument_gap_share": InstrumentGapShare = Num(key, value, 0, 5); break;
                case "low_visibility_ils_gap_s": LowVisibilityIlsGapS = Num(key, value, 30, 1_200); break;
                case "ground_radar_visibility_m": GroundRadarVisibilityM = Num(key, value, 0, 20_000); break;
                case "no_ground_radar_fog_gap_s": NoGroundRadarFogGapS = Num(key, value, 0, 1_200); break;
                case "control_zone_m": ControlZoneM = Num(key, value, 1_000, 100_000); break;
                case "control_zone_top_m": ControlZoneTopM = Num(key, value, 100, 10_000); break;
                case "terminal_area_half_m": TerminalAreaHalfM = Num(key, value, 100, 50_000); break;
                case "terminal_area_top_m": TerminalAreaTopM = Num(key, value, 100, 20_000); break;
                case "airports_close_m": AirportsCloseM = Num(key, value, 0, 200_000); break;
                case "finals_cross_below_m": FinalsCrossBelowM = Num(key, value, 0, 3_000); break;
                case "ansp_fee_cents_per_landing": AnspFeeCentsPerLanding = (long)Num(key, value, 0, 100_000_000); break;
                default: throw new FormatException($"aerodrome_rules.atc has no field '{key}' (one of: {string.Join(", ", Keys)})");
            }
        }

        static double Num(string key, string value, double min, double max)
        {
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || double.IsNaN(v))
            {
                throw new FormatException($"aerodrome_rules.atc: '{key}' must be a number, not \"{value}\"");
            }

            if (v < min || v > max) throw new FormatException($"aerodrome_rules.atc: '{key}' must be {min.ToString(CultureInfo.InvariantCulture)} to {max.ToString(CultureInfo.InvariantCulture)}");
            return v;
        }

        static bool Bool(string key, string value)
        {
            switch ((value ?? "").Trim().ToLowerInvariant())
            {
                case "true": case "1": return true;
                case "false": case "0": return false;
                default: throw new FormatException($"aerodrome_rules.atc: '{key}' must be true or false");
            }
        }
    }
}
