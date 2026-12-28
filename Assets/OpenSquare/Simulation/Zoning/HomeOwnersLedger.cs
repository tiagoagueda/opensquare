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
    /// The private owners of homes as the property tax sees them (issue
    /// #1781): what each building has let or empty, and its owner's account
    /// (<see cref="BuildingOwner.BalanceCents"/>), which pays. A flat whose
    /// household owns it is that household's to pay for. Buildings of the
    /// municipality and the state, the social stock and abandoned buildings
    /// (nobody pays their upkeep either) are left out. Main thread, in home
    /// number order.
    /// </summary>
    public sealed class HomeOwnersLedger : IHomeOwners
    {
        readonly EntityManager m_EntityManager;
        readonly Dictionary<int, Entity> m_Buildings = new Dictionary<int, Entity>();

        public HomeOwnersLedger(EntityManager entityManager)
        {
            m_EntityManager = entityManager;
        }

        public void GetLetHomes(List<LetHomes> into)
        {
            m_Buildings.Clear();
            HousingMarketSystem.CountAfterLoad(m_EntityManager);
            if (!(CityMarkets.Housing is ZonedHousingMarket market)) return;
            Dictionary<Entity, int> owned = OwnedByResidents();
            using EntityQuery query = m_EntityManager.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<BuildingOwner>(), ComponentType.ReadOnly<PersistentId>() },
                None = new[] { ComponentType.ReadOnly<UnderConstruction>(), ComponentType.ReadOnly<UnderDemolition>() },
            });
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<Building> buildings = query.ToComponentDataArray<Building>(Allocator.Temp);
            using NativeArray<BuildingOwner> owners = query.ToComponentDataArray<BuildingOwner>(Allocator.Temp);
            using NativeArray<PersistentId> ids = query.ToComponentDataArray<PersistentId>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                int homeId = HomeIds.ForBuilding(ids[i].Value);
                if (buildings[i].Homes <= 0 || homeId < 0 || !BuildingOwnership.KeepsAccount(owners[i].Kind) || market.IsSocial(homeId)) continue;
                if (BuildingCondition.IsAbandoned(m_EntityManager, entities[i]) || !market.TryGetBuilding(homeId, out int homes, out int occupied)) continue;
                owned.TryGetValue(entities[i], out int residents);
                into.Add(new LetHomes
                {
                    Id = homeId,
                    Position = HouseholdDirectory.ToMapPoint(market.Get(homeId).Position),
                    Let = System.Math.Max(0, occupied - residents),
                    Empty = System.Math.Max(0, homes - occupied),
                    HomeValueCents = market.AskingPrice(homeId),
                });
                m_Buildings[homeId] = entities[i];
            }

            into.Sort((a, b) => a.Id.CompareTo(b.Id));
        }

        /// <summary>How many households own the home they live in, by building.</summary>
        Dictionary<Entity, int> OwnedByResidents()
        {
            var owned = new Dictionary<Entity, int>();
            using EntityQuery query = m_EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Household>());
            using NativeArray<Household> households = query.ToComponentDataArray<Household>(Allocator.Temp);
            foreach (Household h in households)
            {
                if (h.HomeBuilding == Entity.Null || !HomeSalesOps.OwnsHome(m_EntityManager, h)) continue;
                owned.TryGetValue(h.HomeBuilding, out int n);
                owned[h.HomeBuilding] = n + 1;
            }

            return owned;
        }

        public void Charge(int id, long cents)
        {
            if (!m_Buildings.TryGetValue(id, out Entity building) || !m_EntityManager.HasComponent<BuildingOwner>(building)) return;
            BuildingOwner owner = m_EntityManager.GetComponentData<BuildingOwner>(building);
            owner.BalanceCents -= cents;
            m_EntityManager.SetComponentData(building, owner);
        }
    }
}
