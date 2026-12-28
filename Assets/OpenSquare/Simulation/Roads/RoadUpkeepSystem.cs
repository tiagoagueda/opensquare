using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transport;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// Keeps the yearly upkeep of the roads on the budget: when the network or
    /// the rules change, prices every segment (<see cref="RoadCosts.UpkeepPerYear"/>)
    /// and sets the municipality's share as the monthly recurring cost
    /// <c>upkeep:roads</c>. State roads are counted in <see cref="RoadCosts.Totals"/>
    /// but not paid by the city.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(SimTickBeginGroup))]
    public partial class RoadUpkeepSystem : SystemBase
    {
        public const string UpkeepId = "roads";

        EntityQuery m_Segments;
        uint m_Version = uint.MaxValue;
        RoadCostRules m_Rules;
        MunicipalBudget m_Budget;
        int m_Assets = -1;
        uint m_Tunnels;

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
            m_Segments = GetEntityQuery(ComponentType.ReadOnly<RoadSegment>());
        }

        protected override void OnUpdate()
        {
            uint version = SystemAPI.TryGetSingleton(out RoadNetwork network) ? network.Version : 0;
            MunicipalBudget budget = EconomySession.Current?.Budget;
            RoadCostRules rules = RoadCostRules.Current;
            // God mode buying or selling a road class or rail kind changes who pays (issue #330).
            int assets = Core.Politics.NationalAssets.Stamp;
            uint tunnels = Underground.TunnelOperationsSession.UpkeepVersion; // worked out again each month (#1679)
            if (version == m_Version && rules == m_Rules && budget == m_Budget && assets == m_Assets && tunnels == m_Tunnels)
            {
                return;
            }

            // Every road is measured: that waits for a city import's last batch of streets (issue #1100).
            if (rules == m_Rules && budget == m_Budget && assets == m_Assets && RoadImport.Holding(EntityManager))
            {
                return;
            }

            m_Assets = assets;
            m_Tunnels = tunnels;
            m_Version = version;
            m_Rules = rules;
            m_Budget = budget;

            RoadTotals totals = Measure(EntityManager, m_Segments);
            RoadCosts.Totals = totals;
            budget?.SetRecurring(UpkeepId, Translations.Mark("Roads and streets"), totals.MunicipalUpkeepPerYearCents / 12);
        }

        /// <summary>Length and yearly upkeep of every road, by owner.</summary>
        public static RoadTotals Measure(EntityManager em, EntityQuery segments)
        {
            var totals = new RoadTotals();
            using NativeArray<Entity> entities = segments.ToEntityArray(Allocator.Temp);
            using NativeArray<RoadSegment> data = segments.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                CrossSection section = SegmentCrossSection.Read(em, entities[i]);
                long upkeep = UpkeepPerYearCents(em, entities[i], section, data[i].Length);

                // A company's own tunnel is on its books, not the town's (#1414).
                if (RoadCosts.OwnerOf(section) == TransportOwner.Municipal && !em.HasComponent<OpenSquare.Simulation.Transport.InfrastructureOwner>(entities[i]))
                {
                    totals.MunicipalMetres += data[i].Length;
                    totals.MunicipalUpkeepPerYearCents += upkeep;
                }
                else
                {
                    totals.OtherMetres += data[i].Length;
                    totals.OtherUpkeepPerYearCents += upkeep;
                }
            }

            return totals;
        }

        /// <summary>A segment's yearly upkeep, its tunnel's included, cents, whoever pays it.</summary>
        public static long UpkeepPerYearCents(EntityManager em, Entity segment) =>
            UpkeepPerYearCents(em, segment, SegmentCrossSection.Read(em, segment), em.GetComponentData<RoadSegment>(segment).Length);

        static long UpkeepPerYearCents(EntityManager em, Entity segment, CrossSection section, float length)
        {
            RoadCostEstimate estimate = RoadCosts.UpkeepPerYear(section, length);
            long upkeep = estimate.Total;
            // Automatic lamps (#1146) cost only along the stretches they light.
            if (section.LampsAuto)
            {
                upkeep -= (long)System.Math.Round(estimate[RoadCostItem.Lighting] * (1.0 - StreetLighting.LitShare(em, segment)));
            }

            if (em.HasComponent<OpenSquare.Simulation.Underground.RoadTunnel>(segment))
            {
                // A tunnel still being built costs its works, already paid, not its upkeep.
                OpenSquare.Simulation.Underground.RoadTunnel tunnel = em.GetComponentData<OpenSquare.Simulation.Underground.RoadTunnel>(segment);
                upkeep += tunnel.UnderConstruction ? 0 : tunnel.UpkeepPerYearCents;
            }

            return upkeep;
        }
    }
}
