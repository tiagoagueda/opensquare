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

        // ------------------------------------------------------------------ lockings wait for water (#842)

        /// <summary>How far the pounds may be drawn down for lockings before the locks wait for water, m.</summary>
        public const double LockDrawDownM = 0.10d;

        /// <summary>The longest wait for water routes count, seconds (a day): past it the lock is as good as shut, but not out of use.</summary>
        public const float MaxWaterWaitS = 86_400f;

        /// <summary>
        /// The water a canal's pounds hold for lockings when full, m³: its
        /// water's area times <see cref="LockDrawDownM"/>, and never less than
        /// two of its largest lockings (so every lock can work, if slowly).
        /// </summary>
        public static double LockStoreCapacityM3(WaterCanal c)
        {
            if (c == null) return 0d;
            double most = 0d;
            foreach (CanalLock l in c.Locks) most = Math.Max(most, LockingWaterM3(c, l));
            double area = c.LengthM * (double)Average(c.Widths);
            return Math.Max(area * LockDrawDownM, 2d * most);
        }

        /// <summary>The water a canal's pounds hold for lockings now, m³: full while <see cref="WaterCanal.LockStoreM3"/> is NaN.</summary>
        public static double LockStoreM3(WaterCanal c) =>
            c == null ? 0d : double.IsNaN(c.LockStoreM3) ? LockStoreCapacityM3(c) : Math.Min(c.LockStoreM3, LockStoreCapacityM3(c));

        /// <summary>How fast a canal's store for lockings fills, m³/s: what its source gives beyond its losses; NaN with no limit known.</summary>
        public static double LockRefillM3s(WaterCanal c)
        {
            if (c == null || double.IsNaN(c.SupplyM3s)) return double.NaN;
            return Math.Max(0d, Math.Max(0d, c.SupplyM3s) - LossM3s(c));
        }

        /// <summary>
        /// Fills each navigable canal's store for lockings by
        /// <paramref name="seconds"/> of <see cref="LockRefillM3s"/>, up to its
        /// capacity; one with no known limit stays full. In proportion to the
        /// time, so it is the same whatever the steps.
        /// </summary>
        public void FillLockStores(double seconds)
        {
            foreach (WaterCanal c in m_Canals)
            {
                if (!c.Navigable) continue;
                double rate = LockRefillM3s(c);
                if (double.IsNaN(rate))
                {
                    c.LockStoreM3 = double.NaN;
                    continue;
                }

                c.LockStoreM3 = Math.Min(LockStoreCapacityM3(c), LockStoreM3(c) + rate * Math.Max(0d, seconds));
            }
        }

        /// <summary>
        /// Draws the water of <paramref name="lockings"/> lockings of a canal's
        /// lock from its store, if it holds that much, and says whether it did
        /// (true, drawing nothing, with no limit known). A lock told false waits.
        /// </summary>
        public bool DrawLockWater(int canalId, int lockIndex, int lockings)
        {
            WaterCanal c = Canal(canalId);
            CanalLock l = Lock(canalId, lockIndex);
            if (c == null || l == null || lockings <= 0 || double.IsNaN(LockRefillM3s(c))) return true;
            double need = lockings * LockingWaterM3(c, l), have = LockStoreM3(c);
            if (have < need) return false;
            c.LockStoreM3 = have - need;
            return true;
        }

        /// <summary>
        /// About how long until a canal's store holds the water of
        /// <paramref name="lockings"/> lockings of its lock, seconds: 0 when it
        /// does (or no limit is known), at most <see cref="MaxWaterWaitS"/>.
        /// </summary>
        public float LockWaterWaitS(int canalId, int lockIndex, int lockings)
        {
            WaterCanal c = Canal(canalId);
            CanalLock l = Lock(canalId, lockIndex);
            double rate = LockRefillM3s(c);
            if (c == null || l == null || double.IsNaN(rate)) return 0f;
            double missing = Math.Max(1, lockings) * LockingWaterM3(c, l) - LockStoreM3(c);
            if (missing <= 0d) return 0f;
            return rate <= 0d ? MaxWaterWaitS : (float)Math.Min(MaxWaterWaitS, missing / rate);
        }
    }
}
