using System.Collections.Generic;
using OpenSquare.Core.Forestry;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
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
    // Power stations, waterworks, depots, car parks and stations: built ground as much as a road is (issue #1823).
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

        static void AddFacilities(EntityManager em, GroundClearing into)
        {
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityFacility>()))
            using (NativeArray<UtilityFacility> all = q.ToComponentDataArray<UtilityFacility>(Allocator.Temp))
            {
                foreach (UtilityFacility f in all) AddUtility(UtilityCatalog.Facility(f.Type.ToString()), f.Position.xz, f.Yaw, into);
            }

            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<TransportFacility>()))
            using (NativeArray<TransportFacility> all = q.ToComponentDataArray<TransportFacility>(Allocator.Temp))
            {
                foreach (TransportFacility f in all) AddTransport(TransportCatalog.Type(f.Type.ToString()), f.Position.xz, f.Yaw, into);
            }

            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<StationPart>()))
            using (NativeArray<StationPart> all = q.ToComponentDataArray<StationPart>(Allocator.Temp))
            {
                foreach (StationPart p in all)
                {
                    if (p.Level >= 0) AddBox(p.Position.xz, p.Yaw, p.Width, p.Length, into);
                }
            }

            FreightQueries.ClearPlatforms(em, into, BuildingMargin);
        }

        /// <summary>Changes with the utility facilities, the depots and the stations.</summary>
        public static ulong FacilitiesVersion(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityNetworks>());
            ulong utilities = q.TryGetSingleton(out UtilityNetworks n) ? n.Version : 0u;
            return unchecked((utilities * 1_000_003UL ^ TransportEditor.Version(em)) * 1_000_003UL ^ StationPartPlacer.Version);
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
    }
}
