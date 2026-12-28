using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>What was paid for bridges and tunnels, and what comes back or is paid when they go (#1765).</summary>
    static partial class RoadCharges
    {
        /// <summary>
        /// Adds what a road's bridges and tunnels cost to what is noted as paid for its segments, shared by their length on
        /// bridges and in tunnels, so that undoing it gives back all of it. Its walls are noted apart, with their own price
        /// (<see cref="WaterworksSession.RoadWallDemolitionCents"/>).
        /// </summary>
        public static void RecordStructures(EntityManager em, IReadOnlyList<Entity> created, in RoadGrading.StructureResult structures)
        {
            long left = (long)math.round((structures.Cost - structures.Walls) * 100.0);
            if (left <= 0 || created.Count == 0) return;
            var metres = new double[created.Count];
            double all = 0.0;
            for (int pass = 0; pass < 2 && all <= 0.0; pass++)
            {
                for (int i = 0; i < metres.Length; i++)
                {
                    float length = em.GetComponentData<RoadSegment>(created[i]).Length;
                    metres[i] = pass > 0 || em.HasComponent<RoadTunnel>(created[i]) ? length : BridgeMetres(em, created[i], length);
                    all += metres[i];
                }
            }

            double share = left / math.max(1e-9, all);
            for (int i = 0; i < metres.Length && left > 0; i++)
            {
                all -= metres[i];
                long cents = all <= 1e-6 ? left : math.min(left, (long)math.round(metres[i] * share));
                RecordPaid(em, created[i], cents, add: true);
                left -= cents;
            }
        }

        static double BridgeMetres(EntityManager em, Entity segment, float length)
        {
            double metres = 0.0;
            if (!em.HasBuffer<RoadBridgeSpan>(segment)) return metres;
            foreach (RoadBridgeSpan s in em.GetBuffer<RoadBridgeSpan>(segment, isReadOnly: true)) metres += (s.T1 - s.T0) * (double)length;
            return metres;
        }

        /// <summary>
        /// What taking the bridges of a segment down costs, cents, and the days it takes; nothing for a road without any, or
        /// one so new that it goes at once and is refunded (<see cref="RoadCostRules.RefundDays"/>).
        /// </summary>
        public static long BridgeRemoval(EntityManager em, Entity segment, out int days)
        {
            days = 0;
            if (!BridgeOperations.IsBridged(em, segment)) return 0;
            long age = AgeMs(em, segment);
            if (age >= 0 && age < RoadCostRules.Current.RefundDays * Core.Calendar.GameCalendar.MsPerDay) return 0;
            BridgeOperations.Piece piece = BridgeOperations.PieceOf(em, segment);
            BridgeUpkeep rules = BridgeUpkeep.Current;
            days = ConstructionSpeeds.NowDays(rules.RemovalDays(piece.DeckArea));
            return rules.RemovalCents(piece.DeckArea, BridgeOperations.OverWater(em, piece));
        }

        /// <summary>What comes back for a road's walls when it goes, cents; less than nothing for old ones.</summary>
        public static long WallRefund(EntityManager em, Entity segment) => em.HasComponent<PersistentId>(segment)
            ? WaterworksSession.RoadWallDemolitionCents(em.GetComponentData<PersistentId>(segment).Value, WaterworksCommandRules.NowMs(em))
            : 0;
    }
}
