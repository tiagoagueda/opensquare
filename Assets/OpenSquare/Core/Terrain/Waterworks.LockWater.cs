using System;

namespace OpenSquare.Core.Terrain
{
    public sealed partial class Waterworks
    {
        // ------------------------------------------------------------------ the water the locks use (#842)

        /// <summary>Seconds in a day, for the lock water's daily account.</summary>
        const double DaySeconds = 86_400d;

        /// <summary>
        /// The water one locking draws from the upper pound into the lower,
        /// m³ (issue #842): the chamber's area (its width at the canal there by
        /// its length) times the lock's whole lift. A staircase's chambers
        /// pass the same chamber of water down from one to the next. 0 for a
        /// weir, or a lock not there.
        /// </summary>
        public static double LockingWaterM3(WaterCanal c, CanalLock l)
        {
            if (c == null || l == null || !l.Navigable) return 0d;
            float width = CanalLockDesign.ChamberWidthM(WidthAt(c, l.Along));
            return (double)width * CanalLockDesign.ChamberLengthM(width) * l.RiseM;
        }

        /// <summary>
        /// Counts <paramref name="lockings"/> lockings of a canal's lock (its
        /// gate worked them, issue #842): each draws <see cref="LockingWaterM3"/>
        /// from its upper pound, into the canal's water account for today.
        /// </summary>
        public void RecordLockings(int canalId, int lockIndex, int lockings)
        {
            WaterCanal c = Canal(canalId);
            CanalLock l = Lock(canalId, lockIndex);
            if (c == null || l == null || lockings <= 0) return;
            c.LockWaterTodayM3 += lockings * LockingWaterM3(c, l);
        }

        /// <summary>A new day for the locks' water: today's becomes the day before's.</summary>
        public void NewLockDay()
        {
            foreach (WaterCanal c in m_Canals)
            {
                c.LockWaterYesterdayM3 = c.LockWaterTodayM3;
                c.LockWaterTodayM3 = 0d;
            }
        }

        /// <summary>
        /// The water a canal's lockings draw, m³/s (issue #842): the more of
        /// the day before's and today's so far, over a day, so a busy day counts
        /// at once and a quiet one after a busy one still does.
        /// </summary>
        public static double LockDemandM3s(WaterCanal c) =>
            c == null ? 0d : Math.Max(c.LockWaterTodayM3, c.LockWaterYesterdayM3) / DaySeconds;

        /// <summary>What a navigable canal asks of the water it fills from, m³/s: its lockings' water and what it loses on the way.</summary>
        public static double NavigationDemandM3s(WaterCanal c) => LockDemandM3s(c) + LossM3s(c);

        /// <summary>What a navigable canal takes from the water it fills from, m³/s: what it asks, no more than its source gives (<see cref="WaterCanal.SupplyM3s"/>).</summary>
        public static double NavigationIntakeM3s(WaterCanal c)
        {
            double ask = NavigationDemandM3s(c);
            return c == null || double.IsNaN(c.SupplyM3s) ? ask : Math.Min(ask, Math.Max(0d, c.SupplyM3s));
        }

        /// <summary>How much less than a navigable canal asks its source gives, m³/s (0: enough, or no limit known).</summary>
        public static double ShortM3s(WaterCanal c)
        {
            if (c == null || !c.Navigable || double.IsNaN(c.SupplyM3s)) return 0d;
            return Math.Max(0d, NavigationDemandM3s(c) - Math.Max(0d, c.SupplyM3s));
        }

        /// <summary>The share of what its lockings and losses ask that a canal's source falls short by, above which it is short of water.</summary>
        public const double ShortFraction = 0.05d;

        /// <summary>Whether a navigable canal is short of water for its lockings (its source gives less than they and its losses ask, by more than <see cref="ShortFraction"/>).</summary>
        public static bool IsShort(WaterCanal c)
        {
            double ask = c != null ? NavigationDemandM3s(c) : 0d;
            return ask > 0d && LockDemandM3s(c) > 0d && ShortM3s(c) > ask * ShortFraction;
        }

        /// <summary>
        /// Sets what each navigable canal's source can give it, m³/s
        /// (<paramref name="supplyOf"/>; NaN for no known limit): a canal that
        /// starts dry gets none, whatever is said.
        /// </summary>
        public void SetLockSupply(Func<WaterCanal, double> supplyOf)
        {
            foreach (WaterCanal c in m_Canals)
            {
                if (!c.Navigable) continue;
                c.SupplyM3s = float.IsNaN(c.SourceLevel) ? 0d : supplyOf != null ? supplyOf(c) : double.NaN;
            }
        }

        /// <summary>
        /// What a river stretch can spare a canal at its mouth, m³/s: what
        /// arrives in it (what the intakes took counted back, so the canal does
        /// not chase its own take down) above the minimum flow the rules keep
        /// in it (<paramref name="minimumPermille"/> of its yearly mean).
        /// </summary>
        public static double RiverSpareM3s(double inflowM3s, double takenM3s, double yearlyMeanM3s, int minimumPermille) =>
            Math.Max(0d, inflowM3s + takenM3s - Math.Max(0, minimumPermille) / 1000d * yearlyMeanM3s);
    }
}
