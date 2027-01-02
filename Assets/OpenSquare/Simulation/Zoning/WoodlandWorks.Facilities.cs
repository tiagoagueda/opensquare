using System.Collections.Generic;
using OpenSquare.Core.Forestry;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Zoning
{
    // Power stations, waterworks, solar plants, depots, car parks and stations: built ground as much as a road is (issue #1823).
    public static partial class WoodlandWorks
    {
        static void AddBox(float2 centre, float yaw, float width, float depth, GroundClearing into)
        {
            if (!(width > 0f) || !(depth > 0f)) return;
            GreenCover.SinCosDegrees(math.degrees(yaw), out float sin, out float cos); // the same on every machine
            into.AddRect(centre.x, centre.y, depth * 0.5f + BuildingMargin, width * 0.5f + BuildingMargin, sin, cos);
        }

        static void AddUtility(FacilityType type, float2 at, float yaw, GroundClearing into)
        {
            if (type != null) AddBox(at, yaw, type.Size, type.Size, into);
        }

        /// <summary>A depot, a car park or an old station; what lies under the ground leaves the wood over it standing.</summary>
        static void AddTransport(TransportFacilityType type, float2 at, float yaw, GroundClearing into)
        {
            if (type != null && !type.IsUnderground && !type.BelowGround) AddBox(at, yaw, type.Width, type.Depth, into);
        }

        /// <summary>A solar plant's whole site: its panels, their tracks, and what would shade them.</summary>
        static void AddSite(IReadOnlyList<float2> outline, GroundClearing into)
        {
            var xs = new float[outline.Count];
            var zs = new float[outline.Count];
            for (int i = 0; i < xs.Length; i++)
            {
                xs[i] = outline[i].x;
                zs[i] = outline[i].y;
            }

            into.AddOutline(xs, zs);
        }

        /// <summary>A monorail depot's yard; its access beam runs over the trees, as the lines' do.</summary>
        static void AddYard(float2 middle, float2 along, float length, float width, GroundClearing into)
        {
            if (length > 0f && width > 0f) into.AddRect(middle.x, middle.y, length * 0.5f + BuildingMargin, width * 0.5f + BuildingMargin, along.x, along.y);
        }

        /// <summary>A part of a drawn station; one under the ground leaves the wood standing.</summary>
        static void AddPart(in StationPart p, GroundClearing into)
        {
            if (p.Level >= 0) AddBox(p.Position.xz, p.Yaw, p.Width, p.Length, into);
        }

        static void AddFacilities(EntityManager em, GroundClearing into, HashSet<Entity> but)
        {
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityFacility>()))
            using (NativeArray<UtilityFacility> all = q.ToComponentDataArray<UtilityFacility>(Allocator.Temp))
            {
                foreach (UtilityFacility f in all) AddUtility(UtilityCatalog.Facility(f.Type.ToString()), f.Position.xz, f.Yaw, into);
            }

            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<TransportFacility>()))
            using (NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp))
            using (NativeArray<TransportFacility> all = q.ToComponentDataArray<TransportFacility>(Allocator.Temp))
            {
                for (int i = 0; i < all.Length; i++)
                {
                    TransportFacility f = all[i];
                    if (but == null || !but.Contains(entities[i])) AddTransport(TransportCatalog.Type(f.Type.ToString()), f.Position.xz, f.Yaw, into);
                }
            }

            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<StationPart>()))
            using (NativeArray<StationPart> all = q.ToComponentDataArray<StationPart>(Allocator.Temp))
            {
                foreach (StationPart p in all) AddPart(p, into);
            }

            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SolarSite>(), ComponentType.ReadOnly<SolarSiteCorner>()))
            using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in all)
                {
                    var outline = new List<float2>();
                    foreach (SolarSiteCorner c in em.GetBuffer<SolarSiteCorner>(e, true)) outline.Add(c.Xz);
                    AddSite(outline, into);
                }
            }

            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<MonorailDepot>()))
            using (NativeArray<MonorailDepot> all = q.ToComponentDataArray<MonorailDepot>(Allocator.Temp))
            {
                foreach (MonorailDepot d in all) AddYard(d.Yard.xz, d.YardDirection, d.YardLength, d.YardWidth, into);
            }

            FreightQueries.ClearPlatforms(em, into, BuildingMargin);
        }

        /// <summary>Changes with the utility facilities, the depots and the stations.</summary>
        public static ulong FacilitiesVersion(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityNetworks>());
            ulong utilities = q.TryGetSingleton(out UtilityNetworks n) ? n.Version : 0u;
            return unchecked(((utilities * 1_000_003UL ^ TransportEditor.Version(em)) * 1_000_003UL ^ StationPartPlacer.Version) * 1_000_003UL ^ MonorailEditor.Version(em));
        }

        /// <summary>The wood under a utility facility set at a place.</summary>
        public static ForestStands.Felling OfUtility(FacilityType type, float2 at, float yaw)
        {
            if (Ready == null) return new ForestStands.Felling();
            var ground = new GroundClearing();
            AddUtility(type, at, yaw, ground);
            return Survey(ground);
        }

        /// <summary>The wood under a depot, a car park or an old station set at a place.</summary>
        public static ForestStands.Felling OfTransport(TransportFacilityType type, float2 at, float yaw)
        {
            if (Ready == null) return new ForestStands.Felling();
            var ground = new GroundClearing();
            AddTransport(type, at, yaw, ground);
            return Survey(ground);
        }

        /// <summary>The wood under a drawn station's parts.</summary>
        public static ForestStands.Felling OfParts(IEnumerable<StationPart> parts)
        {
            if (Ready == null) return new ForestStands.Felling();
            var ground = new GroundClearing();
            foreach (StationPart p in parts) AddPart(p, ground);
            return Survey(ground);
        }

        /// <summary>The wood on a solar plant's site and, once planned, under its service building. Redrawn, it takes only what still stands.</summary>
        public static ForestStands.Felling OfSolar(IReadOnlyList<float2> outline, SolarPlan plan = null)
        {
            if (Ready == null || outline == null) return new ForestStands.Felling();
            var ground = new GroundClearing();
            AddSite(outline, ground);
            if (plan != null) AddUtility(SolarPlants.Type, plan.Service.xz, plan.ServiceYaw, ground);
            return Survey(ground);
        }

        /// <summary>The wood on a monorail depot's yard.</summary>
        public static ForestStands.Felling OfYard(MonorailDepotLayout layout)
        {
            if (Ready == null || layout == null || !layout.Ok) return new ForestStands.Felling();
            var ground = new GroundClearing();
            AddYard(new float2(layout.YardX, layout.YardZ), new float2(layout.YardDirX, layout.YardDirZ), layout.YardLength, layout.YardWidth, ground);
            return Survey(ground);
        }
    }
}
