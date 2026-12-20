using OpenSquare.Core.Assets;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Services;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Zoning
{
    /// <summary>
    /// The fronts of the world's buildings that stand (<see cref="BuildingFronts"/>, #1281, #1291):
    /// finished buildings by their real outline, up to their eaves, and public service buildings by
    /// their model's size. Not building sites, nor buildings being pulled down, nor
    /// transport and utility works (many are open ground, or stand in the street as stops do).
    /// </summary>
    public static class StandingFronts
    {
        /// <summary>Changes when a building goes up, is pulled down or is finished.</summary>
        public static (uint buildings, uint services) Version(EntityManager em) => (BuildingPlacement.Version(em), ServiceBuildings.Version(em));

        /// <summary>The fronts of the buildings that reach into <paramref name="bounds"/> (min x, min z, max x, max z).</summary>
        public static BuildingFronts Near(EntityManager em, float4 bounds)
        {
            var fronts = new BuildingFronts();
            using (EntityQuery q = em.CreateEntityQuery(new EntityQueryDesc
                   {
                       All = new[] { ComponentType.ReadOnly<Building>() },
                       None = new[] { ComponentType.ReadOnly<UnderConstruction>(), ComponentType.ReadOnly<UnderDemolition>() },
                   }))
            using (NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp))
            using (NativeArray<Building> buildings = q.ToComponentDataArray<Building>(Allocator.Temp))
            {
                for (int i = 0; i < buildings.Length; i++)
                {
                    Building b = buildings[i];
                    if (!Reaches(b.Footprint, bounds)) continue;
                    float top = b.GroundLevel + b.WallHeight;
                    FootprintOutline outline = BuildingOutlines.Of(em, entities[i]);
                    if (outline != null) fronts.Add(outline, top);
                    else fronts.Add(b.Footprint, top);
                }
            }

            AssetCatalog catalog = AssetCatalog.Current;
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<ServiceBuilding>()))
            using (NativeArray<ServiceBuilding> services = q.ToComponentDataArray<ServiceBuilding>(Allocator.Temp))
            {
                foreach (ServiceBuilding b in services)
                {
                    AssetDefinition d = catalog?.Find(b.AssetKey)?.Definition;
                    if (d == null || d.WidthMetres <= 0 || d.DepthMetres <= 0) continue;
                    float yaw = math.radians(b.Yaw);
                    var footprint = new Rect2(b.Position, new float2(math.sin(yaw), math.cos(yaw)), new float2((float)d.WidthMetres, (float)d.DepthMetres) * 0.5f);
                    if (!Reaches(footprint, bounds)) continue;
                    float ground = MapSession.HasMap ? MapSession.GroundHeight(b.Position.x, b.Position.y) : 0f;
                    fronts.Add(footprint, ground + (float)d.HeightMetres);
                }
            }

            return fronts;
        }

        static bool Reaches(in Rect2 footprint, float4 bounds)
        {
            float4 b = footprint.Bounds();
            return b.x <= bounds.z && b.z >= bounds.x && b.y <= bounds.w && b.w >= bounds.y;
        }
    }
}
