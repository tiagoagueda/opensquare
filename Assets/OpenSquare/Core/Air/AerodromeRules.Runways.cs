using System;
using System.Globalization;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The <c>aerodrome_rules.runways</c> sub-table (issue #1419; docs/AVIATION.md
    /// "Several runways"): how far apart parallel runways must be for each way of
    /// using them (decision AC11: ICAO Annex 14 §3.1.10–3.1.12 everywhere), when
    /// two runways count as parallel, what a second runway adds to the airport's
    /// movements by how it is laid out (decision AC1, [E] scaled from FAA AC
    /// 150/5060-5), the arrival gaps across runways that depend on each other,
    /// and which wake scheme spaces the planes. A region overrides a field as
    /// <c>runways.&lt;field&gt;</c>.
    /// </summary>
    public sealed class RunwayRules
    {
        /// <summary>Centre lines at least this far apart, metres, take independent instrument approaches (Annex 14 §3.1.11 a).</summary>
        public double IndependentApproachesM = 1_035;

        /// <summary>From here to the independent spacing, metres, approaches are dependent: staggered across the two runways (§3.1.11 b).</summary>
        public double DependentApproachesM = 915;

        /// <summary>Independent departures, and the base for segregated use (one runway arriving, the other departing), metres (§3.1.11 c, d).</summary>
        public double IndependentDeparturesM = 760;

        /// <summary>Segregated use: for every <see cref="StaggerStepM"/> that the arrival threshold stands nearer the arriving planes the spacing may be <see cref="StaggerChangeM"/> less, down to this; the other way it must be as much more, metres (§3.1.11 d).</summary>
        public double SegregatedMinM = 300;

        public double StaggerStepM = 150, StaggerChangeM = 30;

        /// <summary>Parallel runways used at once in visual conditions only: code 3 and 4, code 2, code 1, metres (§3.1.10). Closer than this a second runway is refused.</summary>
        public double VisualCode34M = 210, VisualCode2M = 150, VisualCode1M = 120;

        /// <summary>Two runways whose headings differ by no more than this count as parallel, degrees [E].</summary>
        public double ParallelWithinDeg = 10;

        /// <summary>
        /// What a runway adds to the airport's movements, percent of its own, by
        /// how it works with the runways before it (decision AC1; [E] after FAA
        /// AC 150/5060-5 and the research's ×1.9 independent, ×1.6 segregated,
        /// ×1.2–1.5 crossing): independent, segregated, dependent approaches,
        /// independent departures only, close (one runway in instrument weather),
        /// crossing, converging.
        /// </summary>
        public int GainIndependentPct = 90, GainSegregatedPct = 60, GainDependentPct = 50, GainDeparturesPct = 40, GainClosePct = 10, GainCrossingPct = 30, GainConvergingPct = 40;

        /// <summary>
        /// Least time between two arrivals on runways that depend on each other,
        /// seconds: dependent parallels (1.5 NM diagonal at about 140 kt [E]), and
        /// crossing or converging runways (the first clear of the crossing [E]).
        /// </summary>
        public double DependentArrivalGapS = 40, CrossingArrivalGapS = 60;

        /// <summary>Whether the planes are spaced by RECAT-EU's six wake groups (true) or by ICAO Doc 4444's four categories (false).</summary>
        public bool Recat = true;

        public RunwayRules Clone() => (RunwayRules)MemberwiseClone();

        /// <summary>The field names <see cref="Apply"/> knows (without the <c>runways.</c> prefix), in a fixed order.</summary>
        public static readonly string[] Keys =
        {
            "independent_approaches_m", "dependent_approaches_m", "independent_departures_m", "segregated_min_m", "stagger_step_m", "stagger_change_m",
            "visual_code34_m", "visual_code2_m", "visual_code1_m", "parallel_within_deg", "gain_independent_pct", "gain_segregated_pct",
            "gain_dependent_pct", "gain_departures_pct", "gain_close_pct", "gain_crossing_pct", "gain_converging_pct", "dependent_arrival_gap_s",
            "crossing_arrival_gap_s", "recat",
        };

        /// <summary>Sets one field by its name (without the prefix); false for a name it does not know. Throws <see cref="FormatException"/> for a bad value.</summary>
        public bool Apply(string key, string value)
        {
            switch (key)
            {
                case "independent_approaches_m": IndependentApproachesM = Num(key, value, 100, 5_000); return true;
                case "dependent_approaches_m": DependentApproachesM = Num(key, value, 100, 5_000); return true;
                case "independent_departures_m": IndependentDeparturesM = Num(key, value, 100, 5_000); return true;
                case "segregated_min_m": SegregatedMinM = Num(key, value, 50, 5_000); return true;
                case "stagger_step_m": StaggerStepM = Num(key, value, 1, 5_000); return true;
                case "stagger_change_m": StaggerChangeM = Num(key, value, 0, 1_000); return true;
                case "visual_code34_m": VisualCode34M = Num(key, value, 50, 2_000); return true;
                case "visual_code2_m": VisualCode2M = Num(key, value, 50, 2_000); return true;
                case "visual_code1_m": VisualCode1M = Num(key, value, 50, 2_000); return true;
                case "parallel_within_deg": ParallelWithinDeg = Num(key, value, 0, 45); return true;
                case "gain_independent_pct": GainIndependentPct = (int)Num(key, value, 0, 100); return true;
                case "gain_segregated_pct": GainSegregatedPct = (int)Num(key, value, 0, 100); return true;
                case "gain_dependent_pct": GainDependentPct = (int)Num(key, value, 0, 100); return true;
                case "gain_departures_pct": GainDeparturesPct = (int)Num(key, value, 0, 100); return true;
                case "gain_close_pct": GainClosePct = (int)Num(key, value, 0, 100); return true;
                case "gain_crossing_pct": GainCrossingPct = (int)Num(key, value, 0, 100); return true;
                case "gain_converging_pct": GainConvergingPct = (int)Num(key, value, 0, 100); return true;
                case "dependent_arrival_gap_s": DependentArrivalGapS = Num(key, value, 0, 600); return true;
                case "crossing_arrival_gap_s": CrossingArrivalGapS = Num(key, value, 0, 600); return true;
                case "recat":
                    switch ((value ?? "").Trim().ToLowerInvariant())
                    {
                        case "true": case "1": Recat = true; return true;
                        case "false": case "0": Recat = false; return true;
                        default: throw new FormatException("aerodrome_rules: 'runways.recat' must be true or false");
                    }

                default: return false;
            }
        }

        static double Num(string key, string value, double min, double max)
        {
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || double.IsNaN(v))
            {
                throw new FormatException($"aerodrome_rules: 'runways.{key}' must be a number, not \"{value}\"");
            }

            if (v < min || v > max) throw new FormatException($"aerodrome_rules: 'runways.{key}' must be {min.ToString(CultureInfo.InvariantCulture)} to {max.ToString(CultureInfo.InvariantCulture)}");
            return v;
        }

        /// <summary>The least spacing of parallel runways used at once in visual conditions, for the smaller code number of the two (§3.1.10).</summary>
        public double VisualM(int codeNumber) => codeNumber >= 3 ? VisualCode34M : codeNumber == 2 ? VisualCode2M : VisualCode1M;

        /// <summary>
        /// The least spacing for segregated use when the arrival runway's
        /// threshold stands <paramref name="staggerM"/> metres nearer the arriving
        /// planes than the departure runway's (negative: farther), metres: the
        /// base less (or plus) the change for every whole step, never under
        /// <see cref="SegregatedMinM"/>.
        /// </summary>
        public double SegregatedM(double staggerM)
        {
            double steps = Math.Floor(Math.Abs(staggerM) / StaggerStepM);
            double need = IndependentDeparturesM + (staggerM >= 0 ? -1 : 1) * steps * StaggerChangeM;
            return Math.Max(SegregatedMinM, need);
        }
    }

    public sealed partial class AerodromeRules
    {
        /// <summary>The <c>runways</c> sub-table: several runways (issue #1419).</summary>
        public RunwayRules Runways = new RunwayRules();

        /// <summary>The sub-table prefix of <see cref="Runways"/>' fields in <see cref="Apply"/>.</summary>
        public const string RunwaysPrefix = "runways.";

        /// <summary>Sets a <c>runways.</c> field; false when <paramref name="key"/> is none of them.</summary>
        bool ApplyRunways(string key, string value)
        {
            if (key == null || !key.StartsWith(RunwaysPrefix, StringComparison.Ordinal)) return false;
            string field = key.Substring(RunwaysPrefix.Length);
            if (!Runways.Apply(field, value))
            {
                throw new FormatException($"aerodrome_rules.runways has no field '{field}' (one of: {string.Join(", ", RunwayRules.Keys)})");
            }

            return true;
        }
    }
}
