using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Surfaces;
using OpenSquare.Simulation.Roads;
using Unity.Entities;

namespace OpenSquare.Simulation.Surfaces
{
    /// <summary>
    /// Keeps what is painted on roads on its road when the roads change (<see cref="SurfaceAnchoring"/>),
    /// and charges the municipality for the plazas (<see cref="PlazaRules"/>). Waits while a city
    /// import's streets are still coming. Items are taken in the order of their numbers, so every
    /// machine does the same.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(LaneNetworkSystem))]
    public sealed partial class SurfaceLayerSystem : SystemBase
    {
        public const string UpkeepId = "roads.plazas";

        uint m_Roads = uint.MaxValue;
        uint m_Walkable = uint.MaxValue;
        MunicipalBudget m_Budget;

        protected override void OnCreate() => RequireForUpdate<SimClock>();

        protected override void OnUpdate()
        {
            KeepOnRoads();
            SurfaceLayer layer = SurfaceLayerState.Find(EntityManager);
            if (layer == null) return;
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (budget == null || budget == m_Budget && m_Walkable == layer.WalkableVersion) return;
            m_Budget = budget;
            m_Walkable = layer.WalkableVersion;
            budget.SetRecurring(UpkeepId, Translations.Mark("Plazas: cleaning and repairs"), UpkeepCentsPerYear(layer.Walkable()) / 12);
        }

        /// <summary>
        /// Moves what is painted on roads with them, once after each edit. <see cref="LaneNetworkSystem"/> asks for it
        /// before it builds the lanes, which read the hatched islands (issue #1406).
        /// </summary>
        internal void KeepOnRoads()
        {
            SurfaceLayer layer = SurfaceLayerState.Find(EntityManager);
            if (layer == null) return;
            uint roads = SurfaceRoads.Version(EntityManager);
            if (roads == m_Roads || RoadImport.Holding(EntityManager)) return;
            m_Roads = roads;
            if (layer.Anchored > 0) SurfaceAnchoring.Reanchor(layer, SurfaceRoads.Frame(EntityManager));
        }

        /// <summary>What the plazas cost to clean and mend, cents a year.</summary>
        public static long UpkeepCentsPerYear(IReadOnlyList<SurfaceItem> plazas)
        {
            long cents = 0;
            foreach (SurfaceItem plaza in plazas) cents += SurfaceRules.UpkeepCentsPerYear(plaza);
            return cents;
        }
    }
}
