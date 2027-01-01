using System;
using System.Collections.Generic;
using System.Reflection;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Disasters
{
    /// <summary>
    /// A kind of damageable thing beyond the four <see cref="DisasterDamage"/>
    /// has built in (buildings, service buildings, road segments, utility
    /// lines): utility facilities, placed assets, transport facilities (#839),
    /// and kinds other parts of the game add. Every concrete subclass with a
    /// constructor without parameters is found by reflection, one of each,
    /// in <see cref="Target"/> order; nothing else needs to know about it.
    ///
    /// To add one (a canal lock, say): give <see cref="DamageTarget"/> the next
    /// number (never reorder: it is saved), and write a sealed subclass that
    /// says which component marks the thing (<see cref="Component"/>), where it
    /// is, how big and what it is worth (<see cref="Describe"/>), the points its
    /// ground is sampled at (<see cref="Footprint"/>), and, where it has a
    /// height of its own, how it is re-seated (<see cref="Reseat"/>). Every
    /// area blow (<see cref="DamageTargets.All"/>, <see cref="DamageTargets.Structures"/>)
    /// then reaches it, its damage is recorded, repaired and paid, a disaster's
    /// toll counts it as a building, it is out of use while
    /// <see cref="DisasterDamage.IsCut"/> says so, ground that moves under it
    /// re-seats or wrecks it (<see cref="GroundSettling"/>), and a meteor's
    /// crater removes it (<see cref="Remove"/>). Main thread only; the same on every machine.
    /// </summary>
    public abstract class DamageTargetKind
    {
        /// <summary>The damage target it is (saved with its records).</summary>
        public abstract DamageTarget Target { get; }

        /// <summary>The component every thing of this kind has.</summary>
        public abstract ComponentType Component { get; }

        /// <summary>
        /// Fills in where the thing is (<see cref="DamageHit.X"/>, <see cref="DamageHit.Z"/>),
        /// its size (<see cref="DamageHit.Size"/>, m²) and value (<see cref="DamageHit.ValueCents"/>;
        /// 0 for the rate by size) and who pays (<see cref="DamageHit.CityPays"/>, true unless set).
        /// False to pass it over (not built yet).
        /// </summary>
        public abstract bool Describe(EntityManager em, Entity e, ref DamageHit hit);

        /// <summary>The points its ground is sampled at when the ground moves: its centre first (what a crater's bowl is measured to), then its corners.</summary>
        public abstract void Footprint(EntityManager em, Entity e, List<(float x, float z)> into);

        /// <summary>Whether it is one rigid thing that breaks when one side moves more than another (false: a spread of small ones, as a solar farm's rows).</summary>
        public virtual bool Rigid(EntityManager em, Entity e) => true;

        /// <summary>
        /// Raises it (or lowers it, negative) by <paramref name="metres"/> with the ground under it.
        /// Nothing by default: a thing that keeps only its map position (x, z) stands wherever the ground is.
        /// </summary>
        public virtual void Reseat(EntityManager em, Entity e, float metres)
        {
        }

        /// <summary>Takes it out of the world, with whatever only it held (a meteor's crater dug it out). Its damage record is settled first.</summary>
        public virtual void Remove(EntityManager em, Entity e) => em.DestroyEntity(e);

        /// <summary>After a batch of <see cref="Reseat"/> or <see cref="Remove"/> calls: tell the views and systems (bump a version).</summary>
        public virtual void Changed(EntityManager em)
        {
        }

        /// <summary>The order things of this kind are hit in: their persistent id by default.</summary>
        public virtual ulong OrderOf(EntityManager em, Entity e) => PersistentIds.Of(em, e);

        /// <summary>The budget line its repairs are paid on.</summary>
        public virtual string BudgetLine => DisasterDamage.BuildingsLine;

        /// <summary>It went out of use (its entity is in <see cref="DisasterDamage.IsCut"/> from now on).</summary>
        public virtual void OutOfUse(EntityManager em, Entity e)
        {
        }

        /// <summary>Its repair finished: it is back in use.</summary>
        public virtual void Restored(EntityManager em, Entity e)
        {
        }

        /// <summary>Adds the four corners of a rectangle centred on (x, z), turned <paramref name="yawRadians"/> (clockwise from north), and its centre.</summary>
        protected static void Rectangle(List<(float x, float z)> into, float x, float z, float halfWidth, float halfDepth, float yawRadians)
        {
            float s = math.sin(yawRadians), c = math.cos(yawRadians);
            into.Add((x, z));
            for (int k = 0; k < 4; k++)
            {
                float lx = (k & 1) == 0 ? -halfWidth : halfWidth, lz = (k & 2) == 0 ? -halfDepth : halfDepth;
                // Forward is (sin, cos), right is (cos, -sin).
                into.Add((x + lx * c + lz * s, z - lx * s + lz * c));
            }
        }

        // ------------------------------------------------------------------ the kinds in play

        static DamageTargetKind[] s_All;
        static Dictionary<DamageTarget, DamageTargetKind> s_ByTarget;

        /// <summary>One of every kind, in target order.</summary>
        public static IReadOnlyList<DamageTargetKind> All
        {
            get
            {
                if (s_All == null) Discover();
                return s_All;
            }
        }

        /// <summary>The kind of a target, or null (the four built in, or none).</summary>
        public static DamageTargetKind Of(DamageTarget target)
        {
            if (s_All == null) Discover();
            return s_ByTarget.TryGetValue(target, out DamageTargetKind k) ? k : null;
        }

        /// <summary>The kind an entity is a thing of, or null.</summary>
        public static DamageTargetKind Owning(EntityManager em, Entity e)
        {
            foreach (DamageTargetKind k in All)
            {
                if (em.HasComponent(e, k.Component)) return k;
            }

            return null;
        }

        static void Discover()
        {
            var found = new List<DamageTargetKind>();
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                string name = assembly.GetName().Name ?? string.Empty;
                if (!name.StartsWith("OpenSquare", StringComparison.Ordinal) || name.Contains(".Tests")) continue;
                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException e)
                {
                    types = e.Types;
                }

                foreach (Type t in types)
                {
                    if (t == null || t.IsAbstract || !typeof(DamageTargetKind).IsAssignableFrom(t) || t.GetConstructor(Type.EmptyTypes) == null) continue;
                    try
                    {
                        if (Activator.CreateInstance(t) is DamageTargetKind k) found.Add(k);
                    }
                    catch (Exception)
                    {
                        // A kind that cannot be made is left out.
                    }
                }
            }

            found.Sort((a, b) => a.Target.CompareTo(b.Target));
            var byTarget = new Dictionary<DamageTarget, DamageTargetKind>();
            var kept = new List<DamageTargetKind>();
            foreach (DamageTargetKind k in found)
            {
                // The four built in are not kinds; one kind per target.
                if (k.Target <= DamageTarget.Line || byTarget.ContainsKey(k.Target)) continue;
                byTarget[k.Target] = k;
                kept.Add(k);
            }

            s_ByTarget = byTarget;
            s_All = kept.ToArray();
        }
    }

    /// <summary>A utility facility (#839): a power plant, a solar farm, a substation, a waterworks. Out of use, the network solve leaves it out.</summary>
    public sealed class FacilityDamage : DamageTargetKind
    {
        public override DamageTarget Target => DamageTarget.Facility;
        public override ComponentType Component => ComponentType.ReadOnly<UtilityFacility>();
        public override string BudgetLine => DisasterDamage.NetworksLine;

        public override bool Describe(EntityManager em, Entity e, ref DamageHit hit)
        {
            UtilityFacility f = em.GetComponentData<UtilityFacility>(e);
            FacilityType type = UtilityCatalog.Facility(f.Type.ToString());
            float side = type != null && type.Size > 0f ? type.Size : 10f;
            hit.X = f.Position.x;
            hit.Z = f.Position.z;
            hit.Size = side * side;
            hit.ValueCents = em.HasComponent<SolarSite>(e) ? Math.Max(0, em.GetComponentData<SolarSite>(e).BuiltCents) : type != null ? Math.Max(0, type.CostCents) : 0;
            return true;
        }

        public override void Footprint(EntityManager em, Entity e, List<(float x, float z)> into)
        {
            UtilityFacility f = em.GetComponentData<UtilityFacility>(e);
            into.Add((f.Position.x, f.Position.z));
            if (em.HasBuffer<SolarSiteCorner>(e))
            {
                // A solar farm: its drawn site.
                foreach (SolarSiteCorner c in em.GetBuffer<SolarSiteCorner>(e, true)) into.Add((c.Xz.x, c.Xz.y));
                return;
            }

            FacilityType type = UtilityCatalog.Facility(f.Type.ToString());
            float half = (type != null && type.Size > 0f ? type.Size : 10f) * 0.5f;
            into.RemoveAt(into.Count - 1);
            Rectangle(into, f.Position.x, f.Position.z, half, half, f.Yaw);
        }

        /// <summary>A solar farm's rows are many small tables: they follow the ground; only how far it moved wrecks them.</summary>
        public override bool Rigid(EntityManager em, Entity e) => !em.HasComponent<SolarSite>(e);

        public override void Reseat(EntityManager em, Entity e, float metres)
        {
            UtilityFacility f = em.GetComponentData<UtilityFacility>(e);
            f.Position.y += metres;
            em.SetComponentData(e, f);
            // Its own points (its connections) go with it.
            foreach (Entity point in new[] { f.PointA, f.PointB })
            {
                if (point == Entity.Null || !em.Exists(point) || !em.HasComponent<UtilityPoint>(point)) continue;
                UtilityPoint p = em.GetComponentData<UtilityPoint>(point);
                if (p.Facility != e) continue;
                p.Position.y += metres;
                em.SetComponentData(point, p);
            }
        }

        public override void Remove(EntityManager em, Entity e)
        {
            UtilityFacility f = em.GetComponentData<UtilityFacility>(e);
            // Its lines go with it, as when the player removes it (UtilityEditor.Remove).
            var points = new HashSet<Entity>();
            foreach (Entity point in new[] { f.PointA, f.PointB })
            {
                if (point != Entity.Null && em.Exists(point) && em.HasComponent<UtilityPoint>(point) && em.GetComponentData<UtilityPoint>(point).Facility == e) points.Add(point);
            }

            if (points.Count > 0)
            {
                using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityLine>());
                using NativeArray<Entity> lines = q.ToEntityArray(Allocator.Temp);
                using NativeArray<UtilityLine> data = q.ToComponentDataArray<UtilityLine>(Allocator.Temp);
                for (int i = 0; i < lines.Length; i++)
                {
                    if (!points.Contains(data[i].A) && !points.Contains(data[i].B)) continue;
                    DisasterDamage.Going(em, lines[i]);
                    em.DestroyEntity(lines[i]);
                }

                foreach (Entity point in points) em.DestroyEntity(point);
            }

            em.DestroyEntity(e);
        }

        public override void Changed(EntityManager em) => GroundSettling.BumpUtilities(em);
    }

    /// <summary>A transport facility (#839): a car park, a depot, a stop, a station, a freight yard.</summary>
    public sealed class TransportDamage : DamageTargetKind
    {
        public override DamageTarget Target => DamageTarget.Transport;
        public override ComponentType Component => ComponentType.ReadOnly<TransportFacility>();
        public override string BudgetLine => DisasterDamage.RoadsLine;

        public override bool Describe(EntityManager em, Entity e, ref DamageHit hit)
        {
            TransportFacility f = em.GetComponentData<TransportFacility>(e);
            TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
            hit.X = f.Position.x;
            hit.Z = f.Position.z;
            hit.Size = type != null ? math.max(1f, type.Width * type.Depth * math.max(1, (int)f.Levels)) : 100f;
            hit.ValueCents = Math.Max(0, f.CostCents);
            return true;
        }

        public override void Footprint(EntityManager em, Entity e, List<(float x, float z)> into)
        {
            TransportFacility f = em.GetComponentData<TransportFacility>(e);
            TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
            if (type == null) into.Add((f.Position.x, f.Position.z));
            else Rectangle(into, f.Position.x, f.Position.z, type.Width * 0.5f, type.Depth * 0.5f, f.Yaw);
        }

        public override void Reseat(EntityManager em, Entity e, float metres)
        {
            TransportFacility f = em.GetComponentData<TransportFacility>(e);
            f.Position.y += metres;
            em.SetComponentData(e, f);
        }

        public override void Remove(EntityManager em, Entity e)
        {
            // As when the player removes it: its lines lose the stop, or go with their depot.
            TransportEditor.Remove(em, e);
            if (em.Exists(e)) em.DestroyEntity(e);
        }

        public override void Changed(EntityManager em) => TransportEditor.Touch(em);

        /// <summary>Its lines pass it by, a depot sends nothing out, a car park closes (#1816).</summary>
        public override void OutOfUse(EntityManager em, Entity e) => TransportSystem.KeepWrecked(em, e, true);

        public override void Restored(EntityManager em, Entity e) => TransportSystem.KeepWrecked(em, e, false);
    }

    /// <summary>
    /// A placed asset (#839): a landmark, a monument, a prop. It keeps only its
    /// map position, so it stands wherever the ground is; a tree among them is
    /// uprooted rather than wrecked (<see cref="GroundSettling"/>).
    /// </summary>
    public sealed class AssetDamage : DamageTargetKind
    {
        public override DamageTarget Target => DamageTarget.Asset;
        public override ComponentType Component => ComponentType.ReadOnly<PlacedAsset>();

        /// <summary>Placed assets get a persistent id only when first saved or hit: they are taken in the order of their own ids.</summary>
        public override ulong OrderOf(EntityManager em, Entity e) => (ulong)Math.Max(0, em.GetComponentData<PlacedAsset>(e).Id);

        static AssetDefinition DefinitionOf(in PlacedAsset a) => AssetCatalog.Current?.Find(a.AssetKey)?.Definition;

        public override bool Describe(EntityManager em, Entity e, ref DamageHit hit)
        {
            PlacedAsset a = em.GetComponentData<PlacedAsset>(e);
            AssetDefinition d = DefinitionOf(a);
            float area = d != null ? (float)Math.Max(1.0, d.WidthMetres * d.DepthMetres) : 1f;
            hit.X = a.Position.x;
            hit.Z = a.Position.y;
            hit.Size = area;
            // Gardens, lawns, hedges and planters are worth their planting (#1817), whatever else is on them a building's rate.
            float green = d != null ? Core.Terrain.Layers.GreenCover.GreenShareOf(d) : 0f;
            hit.ValueCents = (long)Math.Round(area * ((1.0 - green) * DamageRules.BuildingPerM2Cents + green * Core.Geology.OpenPits.PlantingCentsPerSquareMetre));
            return true;
        }

        public override void Footprint(EntityManager em, Entity e, List<(float x, float z)> into)
        {
            PlacedAsset a = em.GetComponentData<PlacedAsset>(e);
            AssetDefinition d = DefinitionOf(a);
            if (d == null || !(d.WidthMetres > 0) || !(d.DepthMetres > 0)) into.Add((a.Position.x, a.Position.y));
            else Rectangle(into, a.Position.x, a.Position.y, (float)d.WidthMetres * 0.5f, (float)d.DepthMetres * 0.5f, math.radians(a.Yaw));
        }

        /// <summary>Whether it is a tree (uprooted, not wrecked, when its ground moves too far).</summary>
        public static bool IsTree(EntityManager em, Entity e) =>
            em.HasComponent<PlacedAsset>(e) && Core.Terrain.Layers.GreenCover.IsTree(DefinitionOf(em.GetComponentData<PlacedAsset>(e)));

        /// <summary>
        /// A blow to a tree (#1817): from the severity that puts a building out of use it is uprooted, below that it
        /// stands. Shaking leaves trees alone. No record, no repair, and no building on the toll.
        /// </summary>
        public static void BlowTree(EntityManager em, Entity e, int severityPermille, DisasterHazard cause)
        {
            if (cause == DisasterHazard.Shaking || severityPermille < DamageRules.UnusableFrom) return;
            DisasterDamage.Going(em, e);
            PlacedAssets.Remove(em, new[] { em.GetComponentData<PlacedAsset>(e).Id });
        }

        /// <summary>A save from before #1817 may have trees under repair as if they were buildings: they stand.</summary>
        internal static void ForgetTrees(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<PlacedAsset>(), ComponentType.ReadOnly<PersistentId>());
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                ulong id = em.GetComponentData<PersistentId>(e).Value;
                if (DisasterDamage.City.Record(DamageTarget.Asset, id) != null && IsTree(em, e)) DisasterDamage.City.Forget(DamageTarget.Asset, id);
            }
        }

        public override void Remove(EntityManager em, Entity e)
        {
            // Its decks and carried lines go with it (#591).
            PlacedAssets.Remove(em, new[] { em.GetComponentData<PlacedAsset>(e).Id });
            if (em.Exists(e)) em.DestroyEntity(e);
        }

        /// <summary>No visitors, no trade and no rent until it is repaired (#1816).</summary>
        public override void OutOfUse(EntityManager em, Entity e) => WreckedAssets.Changed();

        public override void Restored(EntityManager em, Entity e) => WreckedAssets.Changed();
    }
}
