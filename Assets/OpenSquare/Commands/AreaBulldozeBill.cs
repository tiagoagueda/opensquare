using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Utilities;
using OpenSquare.Simulation.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// What an area bulldoze would pay and take, worked out before the click for the card by the cursor
    /// (M13 wave 3): the roads' refunds, the buy-back of every project concession on a facility that goes,
    /// relaying the roads and poles on ground that walls and canals give back (issue #1808),
    /// what the owners of private buildings in use are paid (issue #1792), and the survey fee for each protected building. The woodland's replanting fee is not here: it is paid
    /// by the permit the state grants (<see cref="WoodlandPermit.FeeCents"/>), and the card says it besides.
    /// Each sum is worked out by the rule the command itself applies.
    /// </summary>
    public readonly struct AreaBill
    {
        /// <summary>Roads that give something back (or cost something to take down), and what they give, cents.</summary>
        public readonly int Roads;
        public readonly long RoadRefundCents;

        /// <summary>Facilities under a project concession, and what buying them back costs, cents.</summary>
        public readonly int BuyBacks;
        public readonly long BuyBackCents;

        /// <summary>Protected buildings, and what pulling them down costs besides, cents.</summary>
        public readonly int Heritage;
        public readonly long HeritageCents;

        /// <summary>Roads whose bridges are taken down by works, closed meanwhile, and the days the longest of those takes (#1765).</summary>
        public readonly int Bridges, BridgeDays;

        /// <summary>Private buildings in use, and what their owners are paid, cents (<see cref="DemolitionCompensation.DueCents"/>).</summary>
        public readonly int Compensated;
        public readonly long CompensationCents;

        /// <summary>Relaying the roads and poles on the ground that walls and canals give back, cents (issue #1808).</summary>
        public readonly long RelayCents;

        public AreaBill(int roads, long roadRefundCents, int buyBacks, long buyBackCents, int heritage, long heritageCents, int compensated = 0, long compensationCents = 0, long relayCents = 0, int bridges = 0, int bridgeDays = 0)
        {
            RelayCents = relayCents;
            Roads = roads;
            RoadRefundCents = roadRefundCents;
            BuyBacks = buyBacks;
            BuyBackCents = buyBackCents;
            Heritage = heritage;
            HeritageCents = heritageCents;
            Bridges = bridges;
            BridgeDays = bridgeDays;
            Compensated = compensated;
            CompensationCents = compensationCents;
        }

        /// <summary>What the city gets (positive) or pays (negative) in all, cents.</summary>
        public long NetCents => RoadRefundCents - BuyBackCents - HeritageCents - CompensationCents - RelayCents;

        /// <summary>Whether the city can pay it: all of it, what the roads give back counted.</summary>
        public bool Affordable(Core.Economy.MunicipalBudget budget) => budget == null || NetCents >= 0 || budget.CanAfford(-NetCents);

        /// <summary>Whether anything in it has a price.</summary>
        public bool Priced => Roads > 0 || BuyBackCents > 0 || HeritageCents > 0 || CompensationCents > 0 || RelayCents > 0;
    }

    public static class AreaBulldozeBill
    {
        /// <summary>The bill of taking down <paramref name="items"/> (the area bulldoze's chosen things) now.</summary>
        public static AreaBill Of(EntityManager em, IReadOnlyList<AreaBulldoze.Item> items)
        {
            bool editor = GameSession.IsScenarioEditor;
            int roads = 0, buyBacks = 0, heritage = 0, bridges = 0, bridgeDays = 0;
            long refund = 0, buyBack = 0, heritageCents = 0;
            int compensated = 0;
            long compensation = 0;
            Dictionary<float2, Entity> buildings = null;
            HashSet<Entity> livedIn = null;
            var goes = new HashSet<Entity>(); // roads, lines and facilities taken down before the walls and canals beside them
            var asked = new List<StandingOnGround.Asked>();
            void Road(Entity segment)
            {
                roads++;
                refund += BulldozeRoadCommand.PreviewRefundCents(em, segment, out int days);
                if (days <= 0)
                {
                    goes.Add(segment); // a bridge taken down by works still stands while the walls and canals go (#1765)
                    return;
                }

                bridges++;
                bridgeDays = math.max(bridgeDays, days);
            }

            foreach (AreaBulldoze.Item item in items)
            {
                switch (item.Command)
                {
                    case RemoveUtilityCommand utility:
                    {
                        // A facility under a project concession is bought back before it comes down.
                        long price = ConcessionContracts.BuyOutBeforeRemoval(em, utility.Point, utility.Radius, editor, out _);
                        if (price > 0)
                        {
                            buyBacks++;
                            buyBack += price;
                        }

                        UtilityEditor.WouldRemove(em, utility.Point, utility.Radius, utility.Editor || utility.AsState, utility.Editor, goes);
                        break;
                    }

                    case RemoveWallCommand wall when !editor && WaterworksSession.Current?.Wall(wall.WallId) is WaterWall w && !w.StateOwned:
                        asked.Add(StandingOnGround.WallGone(em, MapSession.Current, WaterworksSession.Current, w));
                        break;
                    case RemoveCanalCommand canal when !editor && WaterworksSession.Current?.Canal(canal.CanalId) is WaterCanal c && !c.StateOwned:
                        asked.Add(StandingOnGround.CanalGone(em, MapSession.Current, WaterworksSession.Current, c));
                        break;
                    case BulldozeRoadCommand road:
                        Road(RoadNetworkEditor.FindSegment(em, road.Point, road.Radius, out _));
                        break;
                    case ClearPlatformsCommand platforms:   // the platforms themselves give nothing back (#1580)
                        foreach (float3 point in platforms.Tracks)
                        {
                            Road(RoadNetworkEditor.FindSegment(em, point, AreaBulldoze.PickRadius, out _));
                        }

                        break;
                    case DemolishBuildingCommand building when !editor:
                        buildings ??= ByCentre(em);
                        if (!buildings.TryGetValue(building.Point, out Entity standing)) break;
                        if (HeritageProtection.IsProtected(em, standing))
                        {
                            heritage++;
                            heritageCents += HeritageDemolition.CostCents(em.GetComponentData<OpenSquare.Core.Zoning.Building>(standing).FloorArea);
                        }

                        livedIn ??= DemolitionCompensation.LivedIn(em);
                        long due = DemolitionCompensation.DueCents(em, standing, false, livedIn);
                        if (due > 0)
                        {
                            compensated++;
                            compensation += due;
                        }

                        break;
                }
            }

            long relay = 0;
            foreach (StandingOnGround.Asked works in asked) relay += works.RelayCents(em, without: goes);
            return new AreaBill(roads, refund, buyBacks, buyBack, heritage, heritageCents, compensated, compensation, relay, bridges, bridgeDays);
        }

        // The buildings by the centre of their footprint, which the bulldoze's items are keyed by.
        static Dictionary<float2, Entity> ByCentre(EntityManager em)
        {
            var found = new Dictionary<float2, Entity>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<OpenSquare.Core.Zoning.Building>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<OpenSquare.Core.Zoning.Building> buildings = query.ToComponentDataArray<OpenSquare.Core.Zoning.Building>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++) found[buildings[i].Footprint.Centre] = entities[i];
            return found;
        }
    }
}
