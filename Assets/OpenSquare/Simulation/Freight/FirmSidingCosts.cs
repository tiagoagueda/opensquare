using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>What the terminals cost and who pays (#1363), from the city as it is, for the month's close (<see cref="FirmSidingBook"/>).</summary>
    public static class FirmSidingCosts
    {
        /// <summary>Every terminal's bill as things are now; null in a city without a firm's siding.</summary>
        public static List<TerminalBill> Bills(EntityManager em, EconomyWorld economy) =>
            AnySiding(em) ? Bills(FreightTerminalStaff.Collect(em, economy)) : null;

        /// <summary>The bills of terminals as worked out for their staff.</summary>
        public static List<TerminalBill> Bills(IReadOnlyList<FreightStaffEntry> entries)
        {
            var bills = new List<TerminalBill>(entries.Count);
            foreach (FreightStaffEntry e in entries) bills.Add(new TerminalBill { PayingSite = e.PayingSite, PostId = e.PostId, UpkeepCentsPerYear = e.UpkeepCentsPerYear });
            return bills;
        }

        static bool AnySiding(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<FreightTerminal>());
            if (q.IsEmptyIgnoreFilter) return false;
            using NativeArray<FreightTerminal> terminals = q.ToComponentDataArray<FreightTerminal>(Allocator.Temp);
            foreach (FreightTerminal t in terminals)
            {
                if (t.FirmBuilding != 0) return true;
            }

            return false;
        }
    }
}
