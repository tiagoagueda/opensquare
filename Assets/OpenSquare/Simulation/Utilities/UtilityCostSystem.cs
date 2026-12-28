using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Utilities;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>
    /// Books what the utility networks cost the municipality on its budget, as
    /// three monthly costs (<see cref="UtilityCosts"/>): upkeep of its lines and
    /// facilities, running its works (staff, energy, fuel), and the bulk
    /// electricity, water and gas it buys through outside connections. Recomputed
    /// after each utility solve, since what the works draw and give out
    /// changes with demand, and whenever the economy is replaced (a new game).
    /// Trade with the neighbours (issue #245, <see cref="UtilityTrade"/>) is
    /// worked out at the same time: electricity and water bought under
    /// contract is a fourth monthly cost and comes off the bulk supply it
    /// replaces; what the city sells is received each month by
    /// <see cref="UtilityTradeSystem"/>.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(UtilitySystem))]
    public sealed partial class UtilityCostSystem : SystemBase
    {
        public const string UpkeepId = "utilities.upkeep";
        public const string RunningId = "utilities.running";
        public const string BoughtId = "utilities.bought";
        public const string TradeId = "utilities.trade";

        /// <summary>The month of trade with the neighbours at the last recompute (issue #245).</summary>
        public static UtilityTradeMonth LastTrade { get; private set; }

        /// <summary>The month as booked at the last recompute, for panels and the console.</summary>
        public static UtilityMonthlyCosts Last { get; private set; }

        /// <summary>
        /// What each layer a concessionaire runs cost it a month at the last recompute (issue #1411): upkeep, its works'
        /// staff, energy and fuel, and the bulk supply it buys, cents; for the company's books. Empty when none is conceded.
        /// </summary>
        public static IReadOnlyDictionary<UtilityLayer, long> LastConceded { get; private set; } = new Dictionary<UtilityLayer, long>();

        /// <summary>The part of <see cref="LastConceded"/> that keeps each network up, which its company may choose to spend more or less on (issue #1412), cents.</summary>
        public static IReadOnlyDictionary<UtilityLayer, long> LastConcededUpkeep { get; private set; } = new Dictionary<UtilityLayer, long>();

        EntityQuery m_Lines;
        EntityQuery m_Facilities;
        MunicipalBudget m_Budget;
        uint m_Revision = uint.MaxValue;
        int m_TradeRevision = -1;
        UtilityTradeBook m_Book;

        protected override void OnCreate()
        {
            m_Lines = GetEntityQuery(ComponentType.ReadOnly<UtilityLine>());
            m_Facilities = GetEntityQuery(ComponentType.ReadOnly<UtilityFacility>());
        }

        protected override void OnUpdate()
        {
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (budget == null)
            {
                m_Budget = null;
                return;
            }

            UtilityTradeBook book = MapSession.HasMap ? UtilityTradeSession.Of(MapSession.Current) : null;
            int tradeRevision = book?.Revision ?? -1;
            if (budget == m_Budget && UtilityStatus.Revision == m_Revision && ReferenceEquals(book, m_Book) && tradeRevision == m_TradeRevision)
            {
                return;
            }

            m_Budget = budget;
            m_Revision = UtilityStatus.Revision;
            m_Book = book;
            m_TradeRevision = tradeRevision;
            Last = Compute(EntityManager, m_Lines, m_Facilities, out UtilityTradeMonth trade);
            LastTrade = trade;
            LastConceded = ComputeConceded(EntityManager, m_Lines, m_Facilities, out Dictionary<UtilityLayer, long> upkeep);
            LastConcededUpkeep = upkeep;
            budget.SetRecurring(UpkeepId, Translations.Mark("Utility networks: upkeep"), Last.UpkeepCents);
            budget.SetRecurring(RunningId, Translations.Mark("Utility works: staff, energy and fuel"), Last.RunningCents);
            budget.SetRecurring(BoughtId, Translations.Mark("Utilities bought in: electricity, water and gas"), Last.BoughtCents);
            budget.SetRecurring(TradeId, Translations.Mark("Electricity and water bought from neighbours"), trade.ImportCents);
        }

        /// <summary>The month for what is drawn and placed now, with the facilities as they ran at the last solve.</summary>
        public static UtilityMonthlyCosts Compute(EntityManager em, EntityQuery linesQuery, EntityQuery facilitiesQuery) =>
            Compute(em, linesQuery, facilitiesQuery, out _);

        /// <summary>
        /// The month as <see cref="Compute(EntityManager, EntityQuery, EntityQuery)"/>, with the
        /// trade with the neighbours under the current contracts: contracted
        /// imports come off the bulk supply bought.
        /// </summary>
        public static UtilityMonthlyCosts Compute(EntityManager em, EntityQuery linesQuery, EntityQuery facilitiesQuery, out UtilityTradeMonth trade)
        {
            Gather(em, linesQuery, facilitiesQuery, out List<(LineType, double)> lines, out List<FacilityRun> runs, out List<Unity.Mathematics.float3> positions,
                out Dictionary<int, long> capacities);
            UtilityNetworks networks = NetworksOf(em);
            UtilityRules rules = UtilityRules.Current;
            UtilityOperator OperatorOf(UtilityLayer layer) => networks.Operator(layer, rules);
            UtilityMonthlyCosts month = UtilityCosts.Month(lines, runs, rules, RoadCostRules.Current, OperatorOf);
            trade = Trade(runs, positions, capacities, rules, OperatorOf);
            month.PowerBoughtCents = System.Math.Max(0, month.PowerBoughtCents - trade.DisplacedPowerCents);
            month.WaterBoughtCents = System.Math.Max(0, month.WaterBoughtCents - trade.DisplacedWaterCents);
            return month;
        }

        /// <summary>
        /// A month of each conceded layer (issue #1411): what the town would pay for it if it ran the layer itself, the
        /// layer run directly against every layer conceded, so what the rules share with other levels cancels out.
        /// </summary>
        public static Dictionary<UtilityLayer, long> ComputeConceded(EntityManager em, EntityQuery linesQuery, EntityQuery facilitiesQuery) =>
            ComputeConceded(em, linesQuery, facilitiesQuery, out _);

        /// <summary>As above, and the part of each that is <paramref name="upkeep"/>.</summary>
        public static Dictionary<UtilityLayer, long> ComputeConceded(EntityManager em, EntityQuery linesQuery, EntityQuery facilitiesQuery, out Dictionary<UtilityLayer, long> upkeep)
        {
            var result = new Dictionary<UtilityLayer, long>();
            upkeep = new Dictionary<UtilityLayer, long>();
            UtilityNetworks networks = NetworksOf(em);
            UtilityRules rules = UtilityRules.Current;
            var conceded = new List<UtilityLayer>();
            foreach (UtilityLayerRule rule in rules.Layers)
            {
                if (rule.Owner == UtilityOwner.Municipal && networks.Operator(rule.Layer, rules) == UtilityOperator.Concession) conceded.Add(rule.Layer);
            }

            if (conceded.Count == 0) return result;
            Gather(em, linesQuery, facilitiesQuery, out List<(LineType, double)> lines, out List<FacilityRun> runs, out _, out _);
            UtilityMonthlyCosts none = UtilityCosts.Month(lines, runs, rules, RoadCostRules.Current, _ => UtilityOperator.Concession);
            foreach (UtilityLayer layer in conceded)
            {
                UtilityMonthlyCosts one = UtilityCosts.Month(lines, runs, rules, RoadCostRules.Current, l => l == layer ? UtilityOperator.Direct : UtilityOperator.Concession);
                result[layer] = System.Math.Max(0, one.TotalCents - none.TotalCents);
                upkeep[layer] = System.Math.Max(0, one.UpkeepCents - none.UpkeepCents);
            }

            return result;
        }

        static UtilityNetworks NetworksOf(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(typeof(UtilityNetworks));
            return q.CalculateEntityCount() > 0 ? q.GetSingleton<UtilityNetworks>() : default;
        }

        static void Gather(EntityManager em, EntityQuery linesQuery, EntityQuery facilitiesQuery, out List<(LineType, double)> lines, out List<FacilityRun> runs,
            out List<Unity.Mathematics.float3> positions, out Dictionary<int, long> capacities)
        {
            // A private telecom operator's cables and masts are on its own books (issue #1412, TelecomCompanies), and so is a company's power link (issue #1756).
            lines = new List<(LineType, double)>();
            using (NativeArray<Entity> entities = linesQuery.ToEntityArray(Allocator.Temp))
            using (NativeArray<UtilityLine> all = linesQuery.ToComponentDataArray<UtilityLine>(Allocator.Temp))
            {
                for (int i = 0; i < all.Length; i++)
                {
                    if (em.HasComponent<TelecomOwned>(entities[i]) || em.HasComponent<PowerLinkOwned>(entities[i])) continue;
                    lines.Add((UtilityCatalog.Line(all[i].Type.ToString()), all[i].Length));
                }
            }

            runs = new List<FacilityRun>();
            positions = new List<Unity.Mathematics.float3>();
            capacities = new Dictionary<int, long>();
            HashSet<ulong> conceded = ConcessionContracts.ProjectFacilities(em);   // M13 decision 6
            using (NativeArray<Entity> entities = facilitiesQuery.ToEntityArray(Allocator.Temp))
            using (NativeArray<UtilityFacility> all = facilitiesQuery.ToComponentDataArray<UtilityFacility>(Allocator.Temp))
            {
                for (int i = 0; i < all.Length; i++)
                {
                    if (em.HasComponent<TelecomOwned>(entities[i]) || em.HasComponent<PowerLinkOwned>(entities[i])) continue;
                    UtilityStatus.Facilities.TryGetValue(entities[i], out FacilityStatus status);
                    FacilityType runType = UtilityCatalog.Facility(all[i].Type.ToString());
                    runs.Add(new FacilityRun
                    {
                        Type = runType, PowerDrawW = status.PowerDraw, Output = status.Output,
                        Available = status.Available, LostOnLinks = status.LinkLoss,
                        // An oil-fired plant fed through a pipeline from a tank farm (issue #428) pays the pipeline price for its fuel.
                        FuelPiped = runType != null && runType.Fuel == PlantFuel.Oil
                            && Transport.TankerSession.OilPlantNetwork(all[i].Position.x, all[i].Position.z, runType) >= 0,
                        // A drawn solar plant's upkeep follows its panels (issue #42).
                        BuiltCents = em.HasComponent<SolarSite>(entities[i]) ? em.GetComponentData<SolarSite>(entities[i]).BuiltCents : 0,
                        Conceded = conceded.Count > 0 && conceded.Contains(PersistentIds.Of(em, entities[i])),
                    });
                    positions.Add(all[i].Position);
                    // An interconnector carries what was agreed with the operator, else the catalogue's.
                    if (all[i].CapacityOverride > 0) capacities[runs.Count - 1] = all[i].CapacityOverride;
                }
            }
        }

        /// <summary>
        /// A month of trade with the neighbours under the open map's contracts
        /// (issue #245), from the facilities as they ran at the last solve:
        /// the electricity and water outside connections the city buys
        /// through are its interconnectors, each with the neighbour nearest it.
        /// </summary>
        static UtilityTradeMonth Trade(List<FacilityRun> runs, List<Unity.Mathematics.float3> positions, Dictionary<int, long> capacities,
            UtilityRules rules, System.Func<UtilityLayer, UtilityOperator> operatorOf)
        {
            TerrainMap map = MapSession.Current;
            UtilityTradeBook book = map != null ? UtilityTradeSession.Of(map) : null;
            if (book == null || book.Contracts.Count == 0 || UtilityStatus.SolvedAtMs == 0)
            {
                return default;
            }

            var links = new List<Interconnector>();
            long powerSpare = 0, waterSpare = 0, powerBought = 0;
            for (int i = 0; i < runs.Count; i++)
            {
                FacilityRun run = runs[i];
                if (run.Type == null) continue;
                bool buys = UtilityCosts.CityBuys(run.Type, rules, operatorOf);
                if (buys && run.Type.Kind == UtilityKind.Power) powerBought += System.Math.Max(0, run.Output - run.LostOnLinks);
                if (UtilityTrade.Tradable(run.Type.Kind) && !run.Type.DirectCurrent && buys)
                {
                    links.Add(new Interconnector
                    {
                        Neighbour = UtilityTrade.NeighbourAt(map.Territory, positions[i].x, positions[i].z),
                        Kind = run.Type.Kind,
                        Capacity = capacities.TryGetValue(i, out long agreed) ? agreed : run.Type.Capacity,
                        Output = run.Output,
                    });
                }
                else if (UtilityTrade.Sells(run.Type) && UtilityCosts.CityPays(run.Type.Layer, run.Type.Role, rules, operatorOf))
                {
                    long spare = System.Math.Max(0, run.Available - run.Output);
                    if (run.Type.Kind == UtilityKind.Power) powerSpare += spare;
                    else waterSpare += spare;
                }
            }

            long monthNumber = Core.Calendar.GameCalendar.MonthNumber(UtilityStatus.SolvedAtMs);
            long[] flows = UtilityTrade.Dispatch(book.Contracts, links, monthNumber, powerSpare, waterSpare,
                UtilityStatus.DirectLinks.Count > 0 ? powerBought : (long?)null);
            return UtilityTrade.Month(book.Contracts, flows, RoadCostRules.Current);
        }
    }
}
