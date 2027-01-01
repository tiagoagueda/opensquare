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
    /// <see cref="DueCents"/>, so what is shown is what is paid. Who gets the
    /// money is <see cref="OwnerPayments"/>' business, as when a developer pays (#1866).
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
                Owner = OwnerPayments.OwnerOf(em, building, b).Kind,
                Finished = !em.HasComponent<UnderConstruction>(building),
                FloorAreaM2 = b.FloorArea,
                PlotAreaM2 = b.Plot.Area,
                InUse = true,
            };
            if (DemolitionRules.CompensationCents(facts) == 0) return 0; // the cheap questions first
            facts.Ruin = RuinClearanceSystem.IsRuined(em, building);
            facts.InUse = OwnerPayments.HasFirm(em, building) || (livedIn?.Contains(building) ?? ExpropriationOps.HouseholdsIn(em, building) > 0);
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

            OwnerPayments.Pay(em, building, cents);
        }

        /// <summary>The neighbours' reaction to a building in use coming down (<see cref="DemolitionAnger"/>).</summary>
        public static void React(EntityManager em, Entity building)
        {
            Building b = em.GetComponentData<Building>(building);
            var at = new MapPoint((int)math.round(b.Footprint.Centre.x), (int)math.round(b.Footprint.Centre.y));
            DemolitionAnger.React(PoliticsSession.Current, at, ExpropriationOps.HouseholdsIn(em, building), OwnerPayments.HasFirm(em, building) ? b.Jobs : 0);
        }
    }
}
