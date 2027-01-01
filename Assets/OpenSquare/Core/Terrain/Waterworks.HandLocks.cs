using System;
using System.Collections.Generic;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Underground;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// What placing a lock (or weir) by hand on a dug canal, or taking one
    /// out, would do (<see cref="Waterworks.PlanHandLock"/>,
    /// <see cref="Waterworks.PlanRemoveHandLock"/>): the canal with its pounds
    /// and locks as they would be, where the lock goes, its lift, and the
    /// price; or why not.
    /// </summary>
    public sealed class LockPlacement
    {
        public int CanalId;

        /// <summary>A lock placed (true) or taken out (false).</summary>
        public bool Adding;

        /// <summary>The lock's index among the canal's locks (where it goes, or where it was).</summary>
        public int Index = -1;

        /// <summary>The lock placed, as it will be (its <see cref="CanalLock.PaidCents"/> set before it is applied), or the one taken out.</summary>
        public CanalLock Lock;

        /// <summary>The canal's pounds, locks, channel and banks as they would be.</summary>
        public CanalPlan Plan;

        public long CostCents;

        /// <summary>Why it cannot be done (translatable, <see cref="Translations.Mark"/>, or already translated), or null.</summary>
        public string Reason;
    }

    public sealed partial class Waterworks
    {
        // ------------------------------------------------------------------ locks and weirs placed by hand (M13 wave 6)

        /// <summary>How far beyond a canal's edge a click still lands on it, metres.</summary>
        public const float HandLockPickM = 12f;

        /// <summary>
        /// Works out a lock placed by hand where a dug canal's line passes
        /// nearest (x, z), or a weir on a canal that is not navigable: the pound
        /// there splits in two, the part before it (towards the canal's first
        /// point) keeping its level and the part after it taking the level its
        /// ground needs (the median of what the ground beside it asks along
        /// it), so the lift comes from the ground, up to
        /// <see cref="WaterworksDesign.MaxLockRiseM"/>. The same checks as a
        /// planned lock: pounds at least <see cref="WaterworksDesign.FlightPoundM"/>
        /// long, no step lower than <see cref="WaterworksDesign.MinStepM"/>, the
        /// ground within the cutting and embankment a canal takes; the next lock
        /// along keeps a lift of its own. Priced as a planned lock
        /// (<see cref="WaterworksDesign.LockCents"/>), with the earth moved and
        /// any lift the next lock gains; nothing when <paramref name="free"/>.
        /// </summary>
        public LockPlacement PlanHandLock(IPitGround g, IGroundModel geology, int canalId, float x, float z, Func<int, int, float> waterAt = null, bool free = false)
        {
            var p = new LockPlacement { CanalId = canalId, Adding = true };
            WaterCanal c = Canal(canalId);
            if ((p.Reason = CanChange(c)) != null) return p;
            WorksLine.Nearest(c.Xs, c.Zs, x, z, out float dist, out float along, out _);
            if (!(dist <= WidthAt(c, along) * 0.5f + HandLockPickM))
            {
                p.Reason = Translations.Mark("Click on the canal.");
                return p;
            }

            float edge = WaterworksDesign.FlightPoundM * 0.5f;
            if (along < edge || along > c.LengthM - edge)
            {
                p.Reason = Translations.Mark("Too near the end of the canal for a lock.");
                return p;
            }

            foreach (CanalLock other in c.Locks)
            {
                if (Math.Abs(other.Along - along) < WaterworksDesign.FlightPoundM)
                {
                    // TRANSLATORS: A text in the waterworks. {0} is a length
                    p.Reason = Translations.T("Too near another lock: the water between two is at least {0} long.", Setup.DisplayUnits.Length(WaterworksDesign.FlightPoundM));
                    return p;
                }
            }

            // The level the stretch after it needs: what the ground beside it asks over most of it (the middle of its levels).
            int k = PoundIndex(c.Pounds, along);
            CanalPound pound = c.Pounds[k];
            var ideals = new List<float>();
            foreach ((float sx, float sz, float s, float dx, float dz) in WorksLine.Along(c.Xs, c.Zs, g.CellSize * 0.5f))
            {
                if (s < along || s > pound.ToAlong) continue;
                ideals.Add(GroundBeside(g, c, sx, sz, dx, dz, s) - WaterworksDesign.FreeboardM);
            }

            if (ideals.Count == 0)
            {
                p.Reason = Translations.Mark("Too near the end of the canal for a lock.");
                return p;
            }

            ideals.Sort();
            float wanted = ideals[ideals.Count / 2];
            float lift = Math.Max(-WaterworksDesign.MaxLockRiseM, Math.Min(WaterworksDesign.MaxLockRiseM, wanted - pound.Level));
            if (Math.Abs(lift) < WaterworksDesign.MinStepM)
            {
                p.Reason = Translations.Mark("The ground is level here: no lock is needed.");
                return p;
            }

            float next = pound.Level + lift;
            if ((p.Reason = GroundRefuses(g, c, along, pound.ToAlong, next)) != null) return p;

            // The canal with it: the pound split there, the new lock between the halves.
            CanalPlan plan = PlanOf(c);
            for (int i = 0; i < c.Pounds.Count; i++)
            {
                CanalPound q = c.Pounds[i];
                if (i != k)
                {
                    plan.Pounds.Add(new CanalPound { Level = q.Level, FromAlong = q.FromAlong, ToAlong = q.ToAlong });
                    continue;
                }

                plan.Pounds.Add(new CanalPound { Level = q.Level, FromAlong = q.FromAlong, ToAlong = along });
                plan.Pounds.Add(new CanalPound { Level = next, FromAlong = along, ToAlong = q.ToAlong });
            }

            (float lx, float lz) = PointAt(c.Xs, c.Zs, along);
            foreach (CanalLock l in c.Locks) plan.Locks.Add(l.Copy());
            var placed = new CanalLock
            {
                X = lx, Z = lz, Along = along, Upper = Math.Max(pound.Level, next), Lower = Math.Min(pound.Level, next), Navigable = c.Navigable, ByHand = true,
            };
            plan.Locks.Insert(k, placed);
            if ((p.Reason = Relevel(plan, k)) != null) return p;

            p.Index = k;
            p.Lock = placed;
            p.Plan = plan;
            double digCents = DigPlan(g, geology, c, plan, waterAt);
            if (free) return p;

            double cents = digCents + plan.FillM3 * WaterworksDesign.FillCentsPerM3 + WaterworksDesign.LockCents(c.Navigable, placed.RiseM);
            for (int i = 0; i < c.Locks.Count; i++)
            {
                // A lock whose lift grows is built up to it.
                CanalLock was = c.Locks[i], now = plan.Locks[i < k ? i : i + 1];
                cents += Math.Max(0L, WaterworksDesign.LockCents(now.Navigable, now.RiseM, now.Chambers) - WaterworksDesign.LockCents(was.Navigable, was.RiseM, was.Chambers));
            }

            // Walled banks stand higher over the stretch whose water rises.
            if (c.Bank == CanalBank.Walled && lift > 0f) cents += 2.0 * (pound.ToAlong - along) * lift * WaterworksDesign.WalledBankCentsPerMPerM;
            p.CostCents = (long)Math.Round(cents);
            return p;
        }

        /// <summary>
        /// Works out taking a lock placed by hand out of a canal again: the
        /// pounds either side become one at the level of the one before it
        /// (towards the canal's first point). Refused for a lock the plan
        /// placed, and where the canal would not stay navigable without it: the
        /// next lock left with no lift, the ground beyond the cutting or
        /// embankment a canal takes, or the water too shallow for its boats.
        /// Priced for the earth moved; nothing when <paramref name="free"/>.
        /// </summary>
        public LockPlacement PlanRemoveHandLock(IPitGround g, IGroundModel geology, int canalId, int lockIndex, Func<int, int, float> waterAt = null, bool free = false)
        {
            var p = new LockPlacement { CanalId = canalId, Adding = false, Index = lockIndex };
            WaterCanal c = Canal(canalId);
            if ((p.Reason = CanChange(c)) != null) return p;
            CanalLock l = Lock(canalId, lockIndex);
            if (l == null)
            {
                p.Reason = Translations.Mark("No such lock.");
                return p;
            }

            if (!l.ByHand)
            {
                p.Reason = Translations.Mark("Only a lock placed by hand can be taken out.");
                return p;
            }

            int k = lockIndex;
            CanalPound before = c.Pounds[k], after = c.Pounds[k + 1];
            CanalPlan plan = PlanOf(c);
            for (int i = 0; i < c.Pounds.Count; i++)
            {
                CanalPound q = c.Pounds[i];
                if (i == k + 1) continue;
                plan.Pounds.Add(i == k
                    ? new CanalPound { Level = before.Level, FromAlong = before.FromAlong, ToAlong = after.ToAlong }
                    : new CanalPound { Level = q.Level, FromAlong = q.FromAlong, ToAlong = q.ToAlong });
            }

            for (int i = 0; i < c.Locks.Count; i++)
            {
                if (i != k) plan.Locks.Add(c.Locks[i].Copy());
            }

            if (Relevel(plan, -1) != null || GroundRefuses(g, c, after.FromAlong, after.ToAlong, before.Level) != null || TooShallow(g, c, after.FromAlong, after.ToAlong, before.Level))
            {
                p.Reason = Translations.Mark("Without this lock the canal would not stay navigable.");
                return p;
            }

            p.Lock = l.Copy();
            p.Plan = plan;
            double digCents = DigPlan(g, geology, c, plan, waterAt);
            if (!free) p.CostCents = (long)Math.Round(digCents + plan.FillM3 * WaterworksDesign.FillCentsPerM3);
            return p;
        }

        /// <summary>
        /// Places or takes out a lock as worked out (<see cref="PlanHandLock"/>,
        /// <see cref="PlanRemoveHandLock"/>, not refused): the pounds' water
        /// comes out, the ground is dug and the banks raised, and the pounds are
        /// filled again at their new levels. A placed lock's price goes on the
        /// canal's cost. False when it cannot be done.
        /// </summary>
        public bool ApplyLockPlacement(LockPlacement p, IPitGround g)
        {
            WaterCanal c = p != null ? Canal(p.CanalId) : null;
            if (c == null || p.Reason != null || p.Plan == null) return false;
            PlayWater water = g.Water;
            foreach (CanalPound q in c.Pounds)
            {
                if (q.BodyId > 0) water?.Remove(q.BodyId);
            }

            GradeCanal(c.Id, p.Plan, g);
            if (p.Adding) c.CostCents += p.CostCents;
            FillPounds(c, p.Plan, water);
            DrainBreach(c, water);
            return true;
        }

        /// <summary>
        /// A lock's price comes off its canal's cost again as its placing is undone: what was paid, without the relaying of
        /// roads and poles beside it (issue #1808), which is no part of the canal and never went on its cost, its upkeep and
        /// the price of mending it.
        /// </summary>
        public static void TakeOffCost(WaterCanal c, long paidCents, long relayCents) =>
            c.CostCents = Math.Max(0L, c.CostCents - Math.Max(0L, paidCents - Math.Max(0L, relayCents)));

        /// <summary>The index of a canal's lock placed by hand at <paramref name="along"/> (within a metre), or -1.</summary>
        public static int HandLockAt(WaterCanal c, float along)
        {
            if (c == null) return -1;
            for (int k = 0; k < c.Locks.Count; k++)
            {
                if (c.Locks[k].ByHand && Math.Abs(c.Locks[k].Along - along) < 1f) return k;
            }

            return -1;
        }

        static string CanChange(WaterCanal c)
        {
            if (c == null) return Translations.Mark("No such canal.");
            if (!c.Open) return Translations.Mark("Open the canal's gates and mend its banks first.");
            if (c.Pounds.Count != c.Locks.Count + 1 || c.Xs == null || c.Xs.Length < 2) return Translations.Mark("This canal cannot take a lock by hand.");
            return null;
        }

        /// <summary>A plan carrying a dug canal's line, widths, depths and banks, without pounds or locks.</summary>
        static CanalPlan PlanOf(WaterCanal c) => new CanalPlan
        {
            Bank = c.Bank, Use = c.Use, Xs = c.Xs, Zs = c.Zs, Widths = c.Widths, Depths = c.Depths, LengthM = c.LengthM,
            MinWidthM = c.MinWidthM, MinDepthM = c.MinDepthM, SourceLevel = c.SourceLevel,
        };

        /// <summary>
        /// Sets each lock's upper and lower water from the pounds either side
        /// (lock k between pounds k and k + 1); null when every lock but
        /// <paramref name="placed"/> keeps a lift of at least
        /// <see cref="WaterworksDesign.MinStepM"/> and no more than its chambers take.
        /// </summary>
        static string Relevel(CanalPlan plan, int placed)
        {
            if (plan.Pounds.Count != plan.Locks.Count + 1) return Translations.Mark("This canal cannot take a lock by hand.");
            for (int i = 0; i < plan.Locks.Count; i++)
            {
                CanalLock l = plan.Locks[i];
                float a = plan.Pounds[i].Level, b = plan.Pounds[i + 1].Level;
                l.Upper = Math.Max(a, b);
                l.Lower = Math.Min(a, b);
                if (i == placed) continue;
                if (l.RiseM < WaterworksDesign.MinStepM) return Translations.Mark("The next lock would be left with no lift: place it further from it.");
                if (l.RiseM > WaterworksDesign.MaxLockRiseM * Math.Max(1, l.Chambers) + 0.01f) return Translations.Mark("The ground climbs too steeply for a canal there.");
            }

            return null;
        }

        /// <summary>Why the stretch of a canal between two distances along it cannot hold water at <paramref name="level"/> (the ground beside it too high or too low), or null.</summary>
        static string GroundRefuses(IPitGround g, WaterCanal c, float from, float to, float level)
        {
            foreach ((float sx, float sz, float s, float dx, float dz) in WorksLine.Along(c.Xs, c.Zs, g.CellSize * 0.5f))
            {
                if (s < from || s > to) continue;
                float ground = GroundBeside(g, c, sx, sz, dx, dz, s);
                if (ground - level > WaterworksDesign.RefuseCuttingM) return Translations.Mark("The ground climbs too steeply for a canal there.");
                if (level - ground > WaterworksDesign.RefuseEmbankmentM) return Translations.Mark("The ground falls too steeply for a canal there: end it at the valley's edge and carry it over on a canal bridge.");
            }

            return null;
        }

        /// <summary>Whether the water at <paramref name="level"/> over the canal's bed between two distances along it (a cell clear of each end) is shallower than it was dug for.</summary>
        static bool TooShallow(IPitGround g, WaterCanal c, float from, float to, float level)
        {
            float[] at = WorksLine.Cumulative(c.Xs, c.Zs);
            foreach ((float sx, float sz, float s, float _, float _) in WorksLine.Along(c.Xs, c.Zs, g.CellSize * 0.5f))
            {
                // Clear of the locks at either end, whose own channels are dug to their other pounds.
                if (s < from + g.CellSize || s > to - g.CellSize) continue;
                if (level - Ground(g, sx, sz) < Interp(c.Depths, at, s) - 0.05f) return true;
            }

            return false;
        }

        /// <summary>The ground either side of a canal at a point of its line, beyond its banks: what it would be without the canal, metres.</summary>
        static float GroundBeside(IPitGround g, WaterCanal c, float x, float z, float dx, float dz, float along)
        {
            float off = WidthAt(c, along) * 0.5f + g.CellSize * 2.5f;
            float sx = dz, sz = -dx;
            return (Ground(g, x + sx * off, z + sz * off) + Ground(g, x - sx * off, z - sz * off)) * 0.5f;
        }

        /// <summary>The map point at a distance along a line.</summary>
        static (float x, float z) PointAt(float[] xs, float[] zs, float along)
        {
            float acc = 0f;
            for (int k = 1; k < xs.Length; k++)
            {
                float dx = xs[k] - xs[k - 1], dz = zs[k] - zs[k - 1];
                float len = (float)Math.Sqrt(dx * dx + dz * dz);
                if (len > 1e-4f && (along <= acc + len || k == xs.Length - 1))
                {
                    float t = Math.Max(0f, Math.Min(1f, (along - acc) / len));
                    return (xs[k - 1] + dx * t, zs[k - 1] + dz * t);
                }

                acc += len;
            }

            return (xs[0], zs[0]);
        }

        /// <summary>The channel and banks of a dug canal's new pounds (its own water is not the water it fills from); returns the digging's price, cents.</summary>
        double DigPlan(IPitGround g, IGroundModel geology, WaterCanal c, CanalPlan plan, Func<int, int, float> waterAt)
        {
            geology ??= new StandInGround();
            var own = new HashSet<int>();
            foreach (CanalPound q in c.Pounds) own.Add(q.BodyId);
            PlayWater water = g.Water;
            Func<int, int, float> outside = waterAt == null ? null : (i, j) => water != null && own.Contains(water.BodyAt(i, j)) ? float.NaN : waterAt(i, j);
            return DigChannel(g, geology, plan, WorksLine.Cumulative(plan.Xs, plan.Zs), outside);
        }
    }
}
