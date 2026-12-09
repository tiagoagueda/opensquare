using System;
using System.Collections.Generic;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;

namespace OpenSquare.Simulation.Shipping
{
    /// <summary>
    /// A navigable canal lock as the shared damage model sees it (issue #842):
    /// one entity for each, made and removed by <see cref="CanalLockSession"/>
    /// in step with the waterworks, with a persistent id, saved with the boats
    /// (<see cref="ShippingSaveSection"/>) so its damage record outlives a load.
    /// </summary>
    public struct CanalLockSite : IComponentData
    {
        public int Canal;
        public int Index;

        public long Key => Waterworks.LockKey(Canal, Index);
    }

    /// <summary>
    /// Canal locks in the shared damage model (issue #842,
    /// docs/design/DISASTERS.md, "Adding a kind of damageable thing"). Every
    /// area blow, the earthquake's pass over the things on a site, ground that
    /// moves and a meteor's bowl reach them; their damage shows in the
    /// disaster's toll and the repairs, paid on the networks' line (the state
    /// pays for its own canals). Out of use (<see cref="OutOfUse"/>), the
    /// lock's gate lets no boat through; repaired (<see cref="Restored"/>), it
    /// works again. The lock's own rules (flood water over its walls, the
    /// shaking that cracks it) hit it at <see cref="CanalLockDesign.OutOfUsePermille"/>
    /// (<see cref="CanalLockSession"/>); its value is set so that this costs
    /// <see cref="CanalLockDesign.RepairPermille"/> of building it, as the
    /// Repair button charges.
    /// </summary>
    public sealed class LockDamage : DamageTargetKind
    {
        public override DamageTarget Target => DamageTarget.Lock;
        public override ComponentType Component => ComponentType.ReadOnly<CanalLockSite>();
        public override string BudgetLine => DisasterDamage.NetworksLine;

        /// <summary>The lock of a site and its canal, or false (filled in, not navigable, no waterworks).</summary>
        public static bool TryLock(EntityManager em, Entity e, out WaterCanal canal, out CanalLock l)
        {
            canal = null;
            l = null;
            Waterworks works = WaterworksSession.Current;
            if (works == null || !em.HasComponent<CanalLockSite>(e)) return false;
            CanalLockSite site = em.GetComponentData<CanalLockSite>(e);
            canal = works.Canal(site.Canal);
            l = canal != null ? works.Lock(site.Canal, site.Index) : null;
            return l != null && l.Navigable;
        }

        /// <summary>A lock's chamber, metres: its width and its length (all its chambers).</summary>
        public static (float width, float length) Chamber(WaterCanal c, CanalLock l)
        {
            float width = CanalLockDesign.ChamberWidthM(Waterworks.WidthAt(c, l.Along));
            return (width, CanalLockDesign.ChamberLengthM(width) * Math.Max(1, l.Chambers));
        }

        public override bool Describe(EntityManager em, Entity e, ref DamageHit hit)
        {
            if (!TryLock(em, e, out WaterCanal c, out CanalLock l)) return false;
            (float width, float length) = Chamber(c, l);
            hit.X = l.X;
            hit.Z = l.Z;
            hit.Size = Math.Max(1f, width * length);
            hit.ValueCents = CanalLockDesign.DamageValueCents(l.RiseM, l.Chambers);
            hit.CityPays = !c.StateOwned;
            return true;
        }

        public override void Footprint(EntityManager em, Entity e, List<(float x, float z)> into)
        {
            if (!TryLock(em, e, out WaterCanal c, out CanalLock l)) return;
            (float width, float length) = Chamber(c, l);
            (float dx, float dz) = Waterworks.HeadingAt(c.Xs, c.Zs, l.Along);
            Rectangle(into, l.X, l.Z, width * 0.5f, length * 0.5f, (float)Math.Atan2(dx, dz));
        }

        /// <summary>A crater cannot take a lock out of its canal: it is wrecked where it stands, and repaired like any.</summary>
        public override void Remove(EntityManager em, Entity e)
        {
            if (!em.HasComponent<CanalLockSite>(e)) return;
            CanalLockSite site = em.GetComponentData<CanalLockSite>(e);
            WaterworksSession.Current?.PutLockOutOfUse(site.Canal, site.Index, CanalLockDamage.Struck);
        }

        public override void OutOfUse(EntityManager em, Entity e)
        {
            if (!em.HasComponent<CanalLockSite>(e)) return;
            CanalLockSite site = em.GetComponentData<CanalLockSite>(e);
            DisasterHazard cause = DisasterDamage.RecordOf(em, e)?.Cause ?? DisasterHazard.None;
            CanalLockDamage why = (cause & DisasterHazard.Shaking) != 0 ? CanalLockDamage.Shaking
                : (cause & DisasterHazard.Water) != 0 ? CanalLockDamage.Flood
                : CanalLockDamage.Struck;
            WaterworksSession.Current?.PutLockOutOfUse(site.Canal, site.Index, why);
        }

        public override void Restored(EntityManager em, Entity e)
        {
            if (!em.HasComponent<CanalLockSite>(e)) return;
            CanalLockSite site = em.GetComponentData<CanalLockSite>(e);
            // The repairs paid for it: mended without a charge of its own.
            WaterworksSession.Current?.RepairLock(site.Canal, site.Index);
        }

        /// <summary>
        /// What the Repair button charges for a lock out of use, cents:
        /// <see cref="CanalLockDesign.RepairPermille"/> of building it, or what
        /// its repair under way still costs when that is less. 0 when in use.
        /// </summary>
        public static long RepairCents(EntityManager em, int canalId, int lockIndex)
        {
            CanalLock l = WaterworksSession.Current?.Lock(canalId, lockIndex);
            long cents = Waterworks.LockRepairCents(l);
            if (cents <= 0) return 0;
            Entity e = CanalLockSession.EntityOf(em, canalId, lockIndex);
            DamageRecord r = e != Entity.Null ? DisasterDamage.RecordOf(em, e) : null;
            return r != null && r.CostLeftCents > 0 ? Math.Min(cents, r.CostLeftCents) : cents;
        }
    }
}
