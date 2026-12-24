using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Zoning;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// Who pays for a firm's own siding (#1363): the firm in its building, by the premises there, and the city while there is
    /// none. The economy knows a firm by its premises' id, a siding its building by the persistent id: here one is found from
    /// the other.
    /// </summary>
    public static class FirmSidingCosts
    {
        /// <summary>The premises in a building whose firm pays for the siding there; -1 when no firm is in it.</summary>
        public static int PayingSite(EntityManager em, Entity building)
        {
            if (building == Entity.Null || !em.Exists(building) || !em.HasComponent<FirmSiteSlot>(building)) return -1;
            FirmSiteSlot slot = em.GetComponentData<FirmSiteSlot>(building);
            return slot.FirmId >= 0 ? slot.Id : -1;
        }

        /// <summary>The buildings that have one of the sidings among <paramref name="models"/>, by persistent id.</summary>
        internal static Dictionary<long, Entity> Buildings(EntityManager em, List<TerminalModel> models)
        {
            var wanted = new HashSet<long>();
            foreach (TerminalModel m in models)
            {
                if (m.Firm != 0) wanted.Add(m.Firm);
            }

            return Buildings(em, wanted);
        }

        /// <summary>The building of every site with a siding of its own, as the terminals know it (its persistent id).</summary>
        public static void Buildings(EntityManager em, Dictionary<long, long> into)
        {
            foreach (KeyValuePair<long, Entity> b in Buildings(em, WithSidings(em))) into[em.GetComponentData<FirmSiteSlot>(b.Value).Id] = b.Key;
        }

        static HashSet<long> WithSidings(EntityManager em)
        {
            var buildings = new HashSet<long>();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<FreightTerminal>());
            if (q.IsEmptyIgnoreFilter) return buildings;
            using NativeArray<FreightTerminal> terminals = q.ToComponentDataArray<FreightTerminal>(Allocator.Temp);
            foreach (FreightTerminal t in terminals)
            {
                if (t.FirmBuilding != 0) buildings.Add(t.FirmBuilding);
            }

            return buildings;
        }

        static Dictionary<long, Entity> Buildings(EntityManager em, HashSet<long> wanted)
        {
            var found = new Dictionary<long, Entity>();
            if (wanted.Count == 0) return found;
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<FirmSiteSlot>(), ComponentType.ReadOnly<PersistentId>());
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            using NativeArray<PersistentId> ids = q.ToComponentDataArray<PersistentId>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                if (wanted.Contains((long)ids[i].Value)) found[(long)ids[i].Value] = entities[i];
            }

            return found;
        }

        /// <summary>Every terminal's bill as things are now, for the month's close; null in a city without a firm's siding.</summary>
        public static List<TerminalBill> Bills(EntityManager em, EconomyWorld economy) =>
            WithSidings(em).Count > 0 ? Bills(FreightTerminalStaff.Collect(em, economy)) : null;

        /// <summary>The bills of terminals as worked out for their staff.</summary>
        public static List<TerminalBill> Bills(IReadOnlyList<FreightStaffEntry> entries)
        {
            var bills = new List<TerminalBill>(entries.Count);
            foreach (FreightStaffEntry e in entries) bills.Add(new TerminalBill { PayingSite = e.PayingSite, PostId = e.PostId, UpkeepCentsPerYear = e.UpkeepCentsPerYear });
            return bills;
        }
    }
}
