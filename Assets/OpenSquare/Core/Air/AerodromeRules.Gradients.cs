using System;

namespace OpenSquare.Core.Air
{
    public sealed partial class AerodromeRules
    {
        /// <summary>
        /// The steepest a runway may climb end to end at all, percent: code 3 and 4, and code 1 and 2. Annex 14 §3.1.13 gives
        /// only the preferred 1 and 2 (<see cref="MaxGradientPct"/>, <see cref="MaxGradientSmallPct"/>); the limits are half as much again [E].
        /// </summary>
        public double GradientLimitPct = 1.5, GradientLimitSmallPct = 3;

        /// <summary>
        /// The same for the first and last quarters of a code 4 runway: 0.8 preferred, 1.25 (§3.1.14's steepest anywhere on it) the
        /// limit. A runway is built on one even grade, so its quarters climb as the whole does and this holds for all of it.
        /// </summary>
        public double EndGradientPct = 0.8, EndGradientLimitPct = 1.25;

        /// <summary>A taxiway's climb, percent (Annex 14 §3.9.8): letters C to F 1.5, A and B 3 preferred; the limits are twice and half as much again [E].</summary>
        public double TaxiwayGradientPct = 1.5, TaxiwayGradientSmallPct = 3, TaxiwayGradientLimitPct = 3, TaxiwayGradientLimitSmallPct = 4.5;

        /// <summary>The fields of issue #1429 as <see cref="Apply"/> takes them; the preferred runway gradients are the older <c>max_gradient_pct</c> and <c>max_gradient_small_pct</c>.</summary>
        public static readonly string[] GradientKeys =
        {
            "gradient_limit_pct", "gradient_limit_small_pct", "end_gradient_pct", "end_gradient_limit_pct",
            "taxiway_gradient_pct", "taxiway_gradient_small_pct", "taxiway_gradient_limit_pct", "taxiway_gradient_limit_small_pct",
        };

        bool ApplyGradients(string key, string value)
        {
            switch (key)
            {
                case "gradient_limit_pct": GradientLimitPct = Num(key, value, 0.1, 10); return true;
                case "gradient_limit_small_pct": GradientLimitSmallPct = Num(key, value, 0.1, 10); return true;
                case "end_gradient_pct": EndGradientPct = Num(key, value, 0.1, 10); return true;
                case "end_gradient_limit_pct": EndGradientLimitPct = Num(key, value, 0.1, 10); return true;
                case "taxiway_gradient_pct": TaxiwayGradientPct = Num(key, value, 0.1, 10); return true;
                case "taxiway_gradient_small_pct": TaxiwayGradientSmallPct = Num(key, value, 0.1, 10); return true;
                case "taxiway_gradient_limit_pct": TaxiwayGradientLimitPct = Num(key, value, 0.1, 15); return true;
                case "taxiway_gradient_limit_small_pct": TaxiwayGradientLimitSmallPct = Num(key, value, 0.1, 15); return true;
                default: return false;
            }
        }

        /// <summary>The steepest runway of a code number the review does not warn about, percent.</summary>
        public double RunwayGradientPreferred(int codeNumber) =>
            codeNumber <= 2 ? MaxGradientSmallPct : codeNumber == 3 ? MaxGradientPct : Math.Min(MaxGradientPct, EndGradientPct);

        /// <summary>The steepest runway of a code number that may be built, percent (never under the preferred value).</summary>
        public double RunwayGradientLimit(int codeNumber) => Math.Max(RunwayGradientPreferred(codeNumber),
            codeNumber <= 2 ? GradientLimitSmallPct : codeNumber == 3 ? GradientLimitPct : Math.Min(GradientLimitPct, EndGradientLimitPct));

        /// <summary>The steepest taxiway of a letter the review does not warn about, percent.</summary>
        public double TaxiwayGradientPreferred(CodeLetter letter) => letter <= CodeLetter.B ? TaxiwayGradientSmallPct : TaxiwayGradientPct;

        /// <summary>The steepest taxiway of a letter that may be built, percent (never under the preferred value).</summary>
        public double TaxiwayGradientLimit(CodeLetter letter) =>
            Math.Max(TaxiwayGradientPreferred(letter), letter <= CodeLetter.B ? TaxiwayGradientLimitSmallPct : TaxiwayGradientLimitPct);
    }
}
