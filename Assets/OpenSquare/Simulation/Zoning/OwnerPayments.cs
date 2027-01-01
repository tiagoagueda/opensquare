using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.People;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.People;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Zoning
{
    /// <summary>
    /// Paying whoever owns a building that is about to come down: the city for
    /// one it demolishes (issue #1792, <c>DemolitionCompensation</c>) and a
    /// developer for one it replaces (issue #1866, <see cref="RedevelopmentSystem"/>).
    /// The money goes to the households that own their homes there, less what
    /// they owe the bank, to the firm that owns its premises, or to the
    /// building's own account, which is its landlord's. Where it comes from is
    /// the caller's business. Main thread; each household gets its own share,
    /// so their order does not matter.
    /// </summary>
    public static class OwnerPayments
    {
        /// <summary>
        /// What a developer pays for the building, cents: the asking price of
        /// every home of an owner-occupied one (what its owners would get from
        /// any buyer, <see cref="HomeSalesOps.Sell"/>); for a landlord's or a
        /// firm's, and where the market has no price, its value as the city
        /// would pay it (<see cref="DemolitionRules.CompensationCents"/>).
        /// Nothing for a ruin, for a building nobody uses or for a public one.
        /// </summary>
        public static long PurchaseCents(EntityManager em, Entity building)
        {
            Building b = em.GetComponentData<Building>(building);
            BuildingOwner owner = OwnerOf(em, building, b);
            long value = DemolitionRules.CompensationCents(new DemolitionFacts
            {
                Owner = owner.Kind,
                Finished = !em.HasComponent<UnderConstruction>(building),
                InUse = HasFirm(em, building) || LivedIn(em, building),
                Ruin = RuinClearanceSystem.IsRuined(em, building),
                FloorAreaM2 = b.FloorArea,
                PlotAreaM2 = b.Plot.Area,
            });
            if (value <= 0 || owner.Kind != OwnerKind.OwnerOccupiers) return value;
            if (!(CityMarkets.Housing is ZonedHousingMarket market) || !market.EntityManager.Equals(em)) return value;
            long asking = market.AskingPrice(HomeIds.ForBuilding(PersistentIds.Of(em, building)));
            return asking > 0 ? asking * b.Homes : value;
        }

        /// <summary>
        /// Pays <paramref name="cents"/> to the owner of <paramref name="building"/>
        /// and ends the deeds of the households that owned their homes in it, so
        /// each is paid once. Call it right before the building starts coming
        /// down, while the households still live there.
        /// </summary>
        public static void Pay(EntityManager em, Entity building, long cents)
        {
            if (cents <= 0) return;
            Building b = em.GetComponentData<Building>(building);
            BuildingOwner owner = OwnerOf(em, building, b);
            long left = cents;
            if (owner.Kind == OwnerKind.OwnerOccupiers) left -= PayHouseholds(em, building, b.Homes, cents);
            else if (owner.Kind == OwnerKind.Firm && (EconomySession.Current?.CompensateFirm(owner.OwnerId, cents) ?? false)) left = 0;

            owner.BalanceCents += left;
            if (em.HasComponent<BuildingOwner>(building)) em.SetComponentData(building, owner);
            else em.AddComponentData(building, owner);
        }

        /// <summary>Pays the households that own their homes in the building, and ends their deeds; returns what they and their banks got.</summary>
        static long PayHouseholds(EntityManager em, Entity building, int homes, long cents)
        {
            var owners = new List<Entity>();
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadWrite<Household>()))
            using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
            using (NativeArray<Household> households = query.ToComponentDataArray<Household>(Allocator.Temp))
            {
                for (int i = 0; i < entities.Length; i++)
                {
                    // Unknown: a household of an older save, which owns its home when the building is owner-occupied.
                    if (households[i].HomeBuilding == building && households[i].Tenure != HomeTenure.Tenant) owners.Add(entities[i]);
                }
            }

            long share = DemolitionRules.ShareCents(cents, homes, owners.Count);
            foreach (Entity e in owners)
            {
                Household h = em.GetComponentData<Household>(e);
                h.CashCents += DemolitionRules.ToOwnerCents(share, h.MortgageCents);
                HomeSalesOps.EndDeed(ref h, HomeTenure.Tenant);
                em.SetComponentData(e, h);
            }

            return share * owners.Count;
        }

        /// <summary>Who owns the building: its owner record, or for one finished so lately that it has none, the owner it is about to get (<see cref="BuildingOwnershipSystem.Sync"/>'s choice).</summary>
        public static BuildingOwner OwnerOf(EntityManager em, Entity building, in Building b)
        {
            BuildingOwner owner = em.HasComponent<BuildingOwner>(building) ? em.GetComponentData<BuildingOwner>(building) : default;
            if (owner.Kind != OwnerKind.None) return owner;
            using EntityQuery clocks = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            uint seed = clocks.TryGetSingleton(out SimClock clock) ? clock.WorldSeed : 0;
            ulong id = em.HasComponent<PersistentId>(building) ? em.GetComponentData<PersistentId>(building).Value : 0;
            int homeId = id == 0 ? -1 : HomeIds.ForBuilding(id);
            bool social = homeId >= 0 && SocialHousingOps.Contains(em, homeId);
            owner.Kind = BuildingOwnership.Choose(OwnershipRules.Current, BuildingOwners.Facts(b, social), seed, id, out owner.OwnerId);
            return owner;
        }

        /// <summary>A firm has its premises in the building.</summary>
        public static bool HasFirm(EntityManager em, Entity building) =>
            em.HasComponent<FirmSiteSlot>(building) && em.GetComponentData<FirmSiteSlot>(building).FirmId >= 0;

        static bool LivedIn(EntityManager em, Entity building)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Household>());
            using NativeArray<Household> households = query.ToComponentDataArray<Household>(Allocator.Temp);
            foreach (Household h in households)
            {
                if (h.HomeBuilding == building) return true;
            }

            return false;
        }
    }
}
