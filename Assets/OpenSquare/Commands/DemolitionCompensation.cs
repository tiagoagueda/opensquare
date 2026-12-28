using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.People;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.People;
using OpenSquare.Simulation.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>What pulling one building down would cost the city now (<see cref="DemolitionCompensation.Quote"/>).</summary>
    public struct DemolitionQuote
    {
        /// <summary>There is a building that can be pulled down.</summary>
        public bool Any;

        /// <summary>The compensation to its owner, cents.</summary>
        public long CompensationCents;

        /// <summary>The survey and salvage of a protected building, cents.</summary>
        public long HeritageCents;

        /// <summary>A protected building: it goes to politics first.</summary>
        public bool NeedsApproval;

        /// <summary>Why it cannot be done now (English, marked), or null.</summary>
        public string Refusal;

        public long TotalCents => CompensationCents + HeritageCents;
    }

    /// <summary>
    /// Paying the owner of a private building the city pulls down (issue
    /// #1792; <see cref="DemolitionRules"/>). <see cref="DemolishBuildingCommand"/>,
    /// the demolish tool's price and the area bulldozer's bill all ask
    /// <see cref="DueCents"/>, so what is shown is what is paid. The money goes
    /// to the households that own their homes there (less what they owe the
    /// bank), to the firm that owns its premises, or to the building's own
    /// account, which is its landlord's.
    /// </summary>
    public static class DemolitionCompensation
    {
        /// <summary>
        /// What the owner of <paramref name="building"/> is owed if it comes down now, cents: nothing in the
        /// scenario editor (<paramref name="editor"/>), with god mode, or in a world with no budget to pay from.
        /// <paramref name="livedIn"/> (<see cref="LivedIn"/>) saves looking through the households for each of many buildings.
        /// </summary>
        public static long DueCents(EntityManager em, Entity building, bool editor, HashSet<Entity> livedIn = null)
        {
            if (editor || building == Entity.Null || EconomySession.Current?.Budget == null || GameSetup.Current.Has(Cheats.GodModeGovernment)) return 0;
            if (em.HasComponent<UnderDemolition>(building)) return 0;
            Building b = em.GetComponentData<Building>(building);
            var facts = new DemolitionFacts
            {
                Owner = OwnerOf(em, building, b).Kind,
                Finished = !em.HasComponent<UnderConstruction>(building),
                FloorAreaM2 = b.FloorArea,
                PlotAreaM2 = b.Plot.Area,
                InUse = true,
            };
            if (DemolitionRules.CompensationCents(facts) == 0) return 0; // the cheap questions first
            facts.Ruin = RuinClearanceSystem.IsRuined(em, building);
            facts.InUse = HasFirm(em, building) || (livedIn?.Contains(building) ?? ExpropriationOps.HouseholdsIn(em, building) > 0);
            return DemolitionRules.CompensationCents(facts);
        }

        /// <summary>Every building a household lives in.</summary>
        public static HashSet<Entity> LivedIn(EntityManager em)
        {
            var found = new HashSet<Entity>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Household>());
            using NativeArray<Household> households = query.ToComponentDataArray<Household>(Allocator.Temp);
            foreach (Household h in households)
            {
                if (h.HomeBuilding != Entity.Null) found.Add(h.HomeBuilding);
            }

            return found;
        }

        static bool HasFirm(EntityManager em, Entity building) =>
            em.HasComponent<FirmSiteSlot>(building) && em.GetComponentData<FirmSiteSlot>(building).FirmId >= 0;

        /// <summary>What demolishing the building under a point would cost, for the tool's card before the click.</summary>
        public static DemolitionQuote Quote(EntityManager em, float2 point, bool editor)
        {
            var quote = new DemolitionQuote();
            Entity building = HeritageProtection.BuildingAt(em, point);
            if (building == Entity.Null || em.HasComponent<UnderDemolition>(building)) return quote;
            quote.Any = true;
            if (editor) return quote;
            quote.CompensationCents = DueCents(em, building, false);
            if (!em.HasComponent<UnderConstruction>(building) && ExpropriationOps.IsProtectedHeritage(em, building))
            {
                quote.HeritageCents = HeritageDemolition.CostCents(em.GetComponentData<Building>(building).FloorArea);
                quote.NeedsApproval = !GameSetup.Current.Has(Cheats.GodModeGovernment) && PoliticsSession.Current != null;
            }

            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (quote.TotalCents > 0 && budget != null && !budget.CanAfford(quote.TotalCents)) quote.Refusal = Translations.Mark("The city cannot afford it.");
            return quote;
        }

        /// <summary>
        /// Pays <paramref name="cents"/> (<see cref="DueCents"/>) from the city's budget to the owner of
        /// <paramref name="building"/>. Call it right before the building starts coming down, once nothing can refuse that.
        /// </summary>
        public static void Pay(EntityManager em, Entity building, long cents)
        {
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (budget == null || cents <= 0) return;
            budget.Pay(DemolitionRules.Line, cents);

            Building b = em.GetComponentData<Building>(building);
            BuildingOwner owner = OwnerOf(em, building, b);
            long left = cents;
            if (owner.Kind == OwnerKind.OwnerOccupiers) left -= PayHouseholds(em, building, b.Homes, cents);
            else if (owner.Kind == OwnerKind.Firm && EconomySession.Current.CompensateFirm(owner.OwnerId, cents)) left = 0;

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
        static BuildingOwner OwnerOf(EntityManager em, Entity building, in Building b)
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

        /// <summary>The neighbours' reaction to a building in use coming down (<see cref="DemolitionAnger"/>).</summary>
        public static void React(EntityManager em, Entity building)
        {
            Building b = em.GetComponentData<Building>(building);
            var at = new MapPoint((int)math.round(b.Footprint.Centre.x), (int)math.round(b.Footprint.Centre.y));
            DemolitionAnger.React(PoliticsSession.Current, at, ExpropriationOps.HouseholdsIn(em, building), HasFirm(em, building) ? b.Jobs : 0);
        }
    }
}
