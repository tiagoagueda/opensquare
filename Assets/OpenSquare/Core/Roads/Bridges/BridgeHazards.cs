using System;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>
    /// What wind, floods, ships and tsunamis do to bridges (#1765), with the thresholds and formulas of open public sources
    /// (docs/RULESETS.md, "Bridges: upkeep, parts and works"). Fire on or under a bridge and ice have no figures there, so
    /// they do nothing to one in the game.
    /// </summary>
    public sealed partial class BridgeUpkeep
    {
        /// <summary>Mean wind over the deck from which lorries stay off, and from which the bridge is closed, m/s.</summary>
        public float WindLorriesMs = 21f, WindClosedMs = 25f;

        /// <summary>The chance in a year that a ship brings down a bridge over a waterway ships use, with none and with guards at its piers.</summary>
        public double StrikesPerYear = 0.001, StrikesPerYearGuarded = 0.0;

        /// <summary>Guards for one pier cost as much as this much new plain deck, square metres, and take this many days.</summary>
        public double GuardDeckEquivalent = 9_900.0, GuardDays = 360.0;

        /// <summary>What the wind over a deck does to a bridge.</summary>
        public BridgeShut WindAt(float meanWindMs) =>
            meanWindMs >= WindClosedMs ? BridgeShut.Wind : meanWindMs >= WindLorriesMs ? BridgeShut.WindLorries : BridgeShut.None;

        /// <summary>Guards for <paramref name="piers"/> piers, cents.</summary>
        public long GuardCents(int piers, BridgeRules rules = null) => (long)Math.Round(Math.Max(0, piers) * GuardDeckEquivalent * PlainDeckCents(rules));

        /// <summary>Days to put them up, one pier after the other.</summary>
        public int GuardWorksDays(int piers) => piers <= 0 ? 0 : (int)Math.Ceiling(piers * GuardDays - 1e-9);

        /// <summary>The chance on one day that a ship brings the bridge down.</summary>
        public double StrikeChance(bool guarded) => Math.Max(0.0, guarded ? StrikesPerYearGuarded : StrikesPerYear) / DaysPerYear;

        /// <summary>
        /// The hole flowing water digs at a round pier, metres (HEC-18, 5th edition, equation 7.1, with K1 and K2 of 1 and K3 of
        /// 1.1): from the pier's width, the water's depth and its speed; at most 2.4 times the width, or 3 in fast water.
        /// </summary>
        public static double ScourDepth(double pierWidthM, double waterDepthM, double speedMs)
        {
            if (pierWidthM <= 0.0 || waterDepthM <= 0.0 || speedMs <= 0.0) return 0.0;
            double froude = speedMs / Math.Sqrt(9.81 * waterDepthM);
            double hole = pierWidthM * 2.0 * 1.1 * Math.Pow(waterDepthM / pierWidthM, 0.35) * Math.Pow(froude, 0.43);
            return Math.Min(hole, pierWidthM * (froude <= 0.8 ? 2.4 : 3.0));
        }

        /// <summary>The floods the failure chances are given for, once in so many years, rising.</summary>
        public static readonly int[] FloodYears = { 100, 500, 1000 };

        /// <summary>
        /// The chance that a flood brings a bridge down (Hazus Flood Technical Manual), by its rating and how rare the flood is:
        /// only one rated 3 or less, and a quarter as likely with several spans in a row.
        /// </summary>
        public static double FloodFailure(int rating, int years, int spans)
        {
            if (rating > 3 || years < FloodYears[0]) return 0.0;
            int bad = Math.Max(1, rating);
            double chance = years >= FloodYears[2] ? new[] { 0.15, 0.06, 0.03 }[bad - 1]
                : years >= FloodYears[1] ? new[] { 0.10, 0.04, 0.02 }[bad - 1]
                : new[] { 0.05, 0.02, 0.01 }[bad - 1];
            return spans > 1 ? chance / 4.0 : chance;
        }

        /// <summary>
        /// The chance that a tsunami washes a deck away (Shoji and Nakamura 2017): from how deep the water stands over the ground
        /// and how high the girders are above it, both metres. None while the water stays under the girders.
        /// </summary>
        public static double WashedAway(double waterDepthM, double girderHeightM)
        {
            if (waterDepthM <= 0.0 || waterDepthM <= girderHeightM) return 0.0;
            double over = (waterDepthM - Math.Max(0.0, girderHeightM)) / waterDepthM;
            return Normal((Math.Log(over) - 0.74) / 1.23);
        }

        /// <summary>The standard normal distribution (Abramowitz and Stegun 26.2.17).</summary>
        static double Normal(double x)
        {
            double t = 1.0 / (1.0 + 0.2316419 * Math.Abs(x));
            double tail = Math.Exp(-x * x / 2.0) / Math.Sqrt(2.0 * Math.PI)
                * t * (0.319381530 + t * (-0.356563782 + t * (1.781477937 + t * (-1.821255978 + t * 1.330274429))));
            return x >= 0.0 ? 1.0 - tail : tail;
        }

        /// <summary>
        /// What damage that ruins this much of a bridge, thousandths, adds to its decay: between the steps an earthquake's
        /// damage has (<c>SeismicFragility.BridgeDecay</c>).
        /// </summary>
        public static float DecayOf(int severityPermille)
        {
            (int severity, float decay)[] steps = { (0, 0f), (60, 0.05f), (200, 0.2f), (500, 0.45f), (1000, 1f) };
            for (int i = 1; i < steps.Length; i++)
            {
                if (severityPermille >= steps[i].severity) continue;
                float t = Math.Max(0, severityPermille - steps[i - 1].severity) / (float)(steps[i].severity - steps[i - 1].severity);
                return steps[i - 1].decay + (steps[i].decay - steps[i - 1].decay) * t;
            }

            return 1f;
        }
    }
}
