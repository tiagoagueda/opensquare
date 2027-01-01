using System;
using OpenSquare.Core.Networks;

namespace OpenSquare.Core.Utilities
{
    /// <summary>
    /// What facilities with <see cref="OutputProfile.RiverFlow"/> can make
    /// from the river at their own site (issues #393, #1813). Water intakes
    /// may take a share of what a stretch carries, never the minimum flow a
    /// river must keep, and share it by their size when several stand on one
    /// stretch. A small hydro plant turns the share of the flow it diverts
    /// into power over the river's real fall there (<see cref="RiverFall"/>);
    /// plants on one stretch share its flow too. So a small stream does not
    /// supply what a big river does, however many intakes stand on it.
    /// Shares are worked out in whole millilitres per second, so the order
    /// the facilities are read in never changes them.
    /// </summary>
    public static class RiverIntakes
    {
        /// <summary>Share of a river's flow abstraction licences allow, all intakes on a stretch together; the rest stays in the river.</summary>
        public const double WaterTakeShare = 0.3d;

        /// <summary>Share of the flow run-of-river plants divert through their turbines.</summary>
        public const double HydroTakeShare = 0.7d;

        /// <summary>Turbine and generator efficiency.</summary>
        public const double HydroEfficiency = 0.9d;

        /// <summary>How far from a facility's edge the river it draws on may be, metres.</summary>
        public const float SiteReachM = 150f;

        /// <summary>Whether a river's line runs near enough for a facility at a point to draw on (<paramref name="flow"/> may be null: a map without river lines).</summary>
        public static bool HasRiver(Terrain.RiverFlow flow, FacilityType type, float x, float z) =>
            flow != null && type != null && flow.ReachAt(x, z, SiteReachM + type.Size * 0.5f) >= 0;

        /// <summary>
        /// What the intakes on a stretch may take together, mL/s: <see cref="WaterTakeShare"/>
        /// of what it carries before they take theirs (<paramref name="flowM3s"/>), leaving at
        /// least the minimum flow (<see cref="RiverRules.MinimumFlowPermille"/> of its mean).
        /// </summary>
        public static long AllowedMlPerS(double flowM3s, double meanM3s, int minimumPermille)
        {
            if (double.IsNaN(flowM3s) || flowM3s <= 0d) return 0;
            double minimum = double.IsNaN(meanM3s) ? 0d : Math.Max(0, minimumPermille) / 1000d * Math.Max(0d, meanM3s);
            return ToMl(Math.Min(flowM3s * WaterTakeShare, flowM3s - minimum));
        }

        /// <summary>The flow run-of-river plants on a stretch may divert together, mL/s.</summary>
        public static long DivertedMlPerS(double flowM3s) => double.IsNaN(flowM3s) ? 0 : ToMl(flowM3s * HydroTakeShare);

        /// <summary>
        /// Water the facility uses at its full capacity, mL/s: what an intake
        /// gives, or what a hydro plant passes through its turbines with
        /// <paramref name="headM"/> of fall (0 where the fall is too small to use).
        /// </summary>
        public static long NeedMlPerS(FacilityType type, double headM)
        {
            if (type == null) return 0;
            if (type.Kind != UtilityKind.Power) return type.Capacity;
            // P = rho g Q H eta, so Q = P / (9810 H eta).
            return headM < HydroPower.MinHeadM ? 0 : ToMl(type.Capacity / (HydroPower.WattsPerM3sMetre * headM * HydroEfficiency));
        }

        /// <summary>
        /// The share of its capacity each facility on a stretch makes, thousandths,
        /// when <paramref name="allNeedMl"/> is what all of them need at full
        /// capacity and <paramref name="availableMl"/> what the river gives them.
        /// </summary>
        public static int SharePermille(long availableMl, long allNeedMl)
        {
            if (allNeedMl <= 0) return 0;
            return availableMl >= allNeedMl ? 1000 : (int)(Math.Max(0L, availableMl) * 1000 / allNeedMl);
        }

        static long ToMl(double m3s) => (long)Math.Max(0d, Math.Min(1e15, Math.Floor(m3s * 1e6d + 0.001d)));
    }
}
