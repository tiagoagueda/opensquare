using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Services;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Assets
{
    /// <summary>
    /// Keeps the map's tree cover and green space layers (<see cref="GreenCover"/>,
    /// issue #115) in step with what they are made from: rebuilt whenever a
    /// tree or green prop is placed or removed (<see cref="PlacedAssets.Version"/>),
    /// the land-use plan changes, the asset packages change or another map
    /// opens, and whenever a public service building (a park, issue #294) is
    /// put up or pulled down or the service types change, and when the forest
    /// stands grow or are laid out again (issue #311). Derived, never saved: a loaded game rebuilds them from its
    /// placed assets and plan. Consumers (heat island, land value, wellbeing)
    /// call <see cref="Update"/> first, or read them after <see cref="GreenCoverSystem"/>.
    /// </summary>
    public static class GreenCoverSession
    {
        static TerrainMap s_Map;
        static NumberLayer s_Trees, s_Green;
        static uint s_AssetsVersion;
        static uint s_ServicesVersion;
        static int s_ServiceTypesVersion = int.MinValue;
        static uint s_PlanRevision;
        static int s_CatalogGeneration = int.MinValue;
        static Core.Forestry.ForestStands s_Forest;
        static bool s_ForestSeeded;
        static uint s_ForestRevision;

        /// <summary>The placed trees, green props and parks of the last rebuild, while none of them changed.</summary>
        static readonly List<GreenCover.Source> s_Sources = new List<GreenCover.Source>();
        static readonly List<LayerArea> s_Areas = new List<LayerArea>();

        /// <summary>Changes whenever the layers are rebuilt.</summary>
        public static uint Revision { get; private set; }

        /// <summary>Rebuilds the layers when any input changed since the last time; returns whether it did. Main thread.</summary>
        public static bool Update(EntityManager em)
        {
            if (!MapSession.HasMap) return false;
            TerrainMap map = MapSession.Current;
            NumberLayer trees = GreenCover.TreeCover(map.NumberLayers);
            NumberLayer green = GreenCover.GreenSpace(map.NumberLayers);
            CategoryLayer plan = map.LandUsePlan;
            uint version = PlacedAssets.Version(em);
            uint servicesVersion = Services.ServiceBuildings.Version(em);
            ServiceRegistry services = ServiceRegistry.Current;
            int serviceTypesVersion = services?.Version ?? 0;
            Core.Forestry.ForestStands forest = Zoning.ForestrySession.Current;
            uint forestRevision = forest?.Revision ?? 0u;
            bool onlyForest = map == s_Map && forest == s_Forest && trees == s_Trees && green == s_Green && version == s_AssetsVersion
                && servicesVersion == s_ServicesVersion && serviceTypesVersion == s_ServiceTypesVersion
                && plan.Revision == s_PlanRevision && AssetCatalog.Generation == s_CatalogGeneration;
            if (onlyForest && forestRevision == s_ForestRevision) return false;
            // Some stands felled or given back: only the cells over them (issue #1823), to the same values as all over again.
            bool seeded = forest != null && forest.Seeded;
            bool partly = onlyForest && seeded && s_ForestSeeded && forest.ChangedSince(s_ForestRevision, s_Areas);

            s_Map = map;
            s_Trees = trees;
            s_Green = green;
            s_AssetsVersion = version;
            s_ServicesVersion = servicesVersion;
            s_ServiceTypesVersion = serviceTypesVersion;
            s_PlanRevision = plan.Revision;
            s_CatalogGeneration = AssetCatalog.Generation;
            s_Forest = forest;
            s_ForestRevision = forestRevision;
            s_ForestSeeded = seeded;
            if (!partly) FindSources(em, services);

            // The forest stands' canopy on natural and protected land, as the trees grow and are felled (issue #311).
            // Beaches and dunes are bare sand, not woods (issue #1628), as are an invented map's salt pans and fresh lava (issue #1651).
            CategoryLayer cover = map.CoverForTrees;
            System.Func<float, float, byte> planAt = (x, z) => TerrainMap.TreePlanAt(plan, cover, new float2(x, z));
            System.Func<float, float, float> canopyAt = null, leftWoodAt = null;
            if (seeded)
            {
                canopyAt = forest.CanopyAt;
                // A wood on land planned for something else keeps its canopy until it is built on (issue #1823).
                leftWoodAt = (x, z) => forest.StandsAt(x, z, out _) && TerrainMap.WoodedAt(plan, cover, forest, new float2(x, z)) ? forest.CanopyAt(x, z) : -1f;
            }

            if (partly) GreenCover.Refresh(trees, green, planAt, s_Sources, canopyAt, leftWoodAt, s_Areas);
            else GreenCover.Rebuild(trees, green, planAt, s_Sources, canopyAt, leftWoodAt);
            Revision++;
            return true;
        }

        static void FindSources(EntityManager em, ServiceRegistry services)
        {
            // By id, so every machine adds them in the same order.
            List<PlacedAsset> placed = PlacedAssets.All(em);
            s_Sources.Clear();
            AssetCatalog catalog = AssetCatalog.Current;
            foreach (PlacedAsset a in placed)
            {
                GreenCover.Source? s = GreenCover.SourceOf(catalog.Find(a.AssetKey)?.Definition, a.Position.x, a.Position.y, a.Yaw);
                if (s.HasValue) s_Sources.Add(s.Value);
            }

            // Then the public service buildings, by id: parks, squares and playgrounds
            // count their grounds' green-space per cent (open or closed: the grass stays).
            foreach (Services.ServiceBuilding b in Services.ServiceBuildings.All(em))
            {
                ServiceType type = services?.Find(b.TypeKey);
                int percent = type?.PointsOf(ServiceEffects.GreenSpace) ?? 0;
                GreenCover.Source? s = GreenCover.ServiceSource(catalog.Find(b.AssetKey)?.Definition, b.Position.x, b.Position.y, b.Yaw, percent);
                if (s.HasValue) s_Sources.Add(s.Value);
            }
        }

        // Enter Play Mode runs without a domain reload, so static state must be reset by hand.
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Map = null;
            s_Trees = null;
            s_Green = null;
            s_AssetsVersion = 0;
            s_ServicesVersion = 0;
            s_ServiceTypesVersion = int.MinValue;
            s_PlanRevision = 0;
            s_CatalogGeneration = int.MinValue;
            s_Forest = null;
            s_ForestRevision = 0;
            s_ForestSeeded = false;
            s_Sources.Clear();
        }
    }

    /// <summary>Rebuilds the tree cover and green space after the tick's commands, when their inputs changed (<see cref="GreenCoverSession"/>).</summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    public partial class GreenCoverSystem : SystemBase
    {
        protected override void OnUpdate() => GreenCoverSession.Update(EntityManager);
    }
}
