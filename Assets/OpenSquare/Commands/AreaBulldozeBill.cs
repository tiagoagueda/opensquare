using System.Collections.Generic;
using OpenSquare.Core;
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
    /// and the survey fee for each protected building. The woodland's replanting fee is not here: it is paid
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

        public AreaBill(int roads, long roadRefundCents, int buyBacks, long buyBackCents, int heritage, long heritageCents, int bridges = 0, int bridgeDays = 0)
        {
            Roads = roads;
            RoadRefundCents = roadRefundCents;
            BuyBacks = buyBacks;
            BuyBackCents = buyBackCents;
            Heritage = heritage;
            HeritageCents = heritageCents;
            Bridges = bridges;
            BridgeDays = bridgeDays;
        }

        /// <summary>What the city gets (positive) or pays (negative) in all, cents.</summary>
        public long NetCents => RoadRefundCents - BuyBackCents - HeritageCents;

        /// <summary>Whether anything in it has a price.</summary>
        public bool Priced => Roads > 0 || BuyBackCents > 0 || HeritageCents > 0;
    }

    public static class AreaBulldozeBill
    {
        /// <summary>The bill of taking down <paramref name="items"/> (the area bulldoze's chosen things) now.</summary>
        public static AreaBill Of(EntityManager em, IReadOnlyList<AreaBulldoze.Item> items)
        {
            bool editor = GameSession.IsScenarioEditor;
            int roads = 0, buyBacks = 0, heritage = 0, bridges = 0, bridgeDays = 0;
            long refund = 0, buyBack = 0, heritageCents = 0;
            Dictionary<float2, float> protectedFloor = null;
            void Road(Entity segment)
            {
                roads++;
                refund += BulldozeRoadCommand.PreviewRefundCents(em, segment, out int days);
                if (days <= 0) return;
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

                        break;
                    }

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
                        protectedFloor ??= ProtectedFloors(em);
                        if (protectedFloor.TryGetValue(building.Point, out float floor))
                        {
                            heritage++;
                            heritageCents += HeritageDemolition.CostCents(floor);
                        }

                        break;
                }
            }

            return new AreaBill(roads, refund, buyBacks, buyBack, heritage, heritageCents, bridges, bridgeDays);
        }

        // The protected buildings by the centre of their footprint (what the bulldoze's items are keyed by), with their floor area.
        static Dictionary<float2, float> ProtectedFloors(EntityManager em)
        {
            var found = new Dictionary<float2, float>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<OpenSquare.Core.Zoning.Building>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<OpenSquare.Core.Zoning.Building> buildings = query.ToComponentDataArray<OpenSquare.Core.Zoning.Building>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                if (HeritageProtection.IsProtected(em, entities[i])) found[buildings[i].Footprint.Centre] = buildings[i].FloorArea;
            }

            return found;
        }
    }
}
