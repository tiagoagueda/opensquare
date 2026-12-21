using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.People;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.People;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace OpenSquare.UI.Economy
{
    /// <summary>
    /// The Economy manager's Housing tab (issue #490): the homes standing empty, the social housing stock and its
    /// rules (the console's <c>housing</c>), and taking the selected building into social housing or giving it back
    /// to the market, through the console's commands.
    /// </summary>
    public sealed partial class EconomyPanels
    {
        void BuildHousing()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                m_Body.Add(Ui.Text("No game is running.", "os-dim"));
                return;
            }

            EntityManager em = world.EntityManager;
            SocialHousingRules rules = SocialHousingRules.Current;
            int homes = 0, vacant = 0;
            if (CityMarkets.Housing is ZonedHousingMarket market)
            {
                homes = market.SocialHomes;
                vacant = market.SocialVacant;
            }

            var buildings = new List<int>();
            SocialHousingOps.HomeNumbers(em, buildings);

            var top = Ui.Box("os-row", "os-wrap");
            top.Add(Stat(IconKind.Home, DisplayUnits.Count(CityMarkets.Housing?.VacantHomes ?? 0), "Homes standing empty in the city"));
            m_Body.Add(top);

            m_Body.Add(Section(IconKind.Home, "Social housing: homes let below the market to households on low incomes"));
            var stock = Ui.Box("os-row", "os-wrap");
            stock.Add(Stat(IconKind.Building, DisplayUnits.Count(buildings.Count), "Social housing buildings"));
            // TRANSLATORS: "Social homes": A row in a panel in the economy panels, beside the home icon. Short text: keep the translation short too
            stock.Add(Stat(IconKind.Home, DisplayUnits.Count(homes), "Social homes"));
            stock.Add(Stat(IconKind.Vacant, DisplayUnits.Count(vacant), "Social homes empty"));
            stock.Add(Stat(IconKind.Expense, Money(Difficulty.Upkeep(rules.MonthlyUpkeepCents(homes))), "Upkeep a month"));
            m_Body.Add(stock);

            long wage = ZonedHousingMarket.MinimumWageCents();
            // TRANSLATORS: A text in the economy panels. {0} is an amount of money; {1} is an amount of money; {2} is a percentage; {3} is an amount of money
            string terms = Translations.T("Let to households earning up to {0} a month (one person), {1} more for each further member; rent {2} of income, at least {3}.",
                               Money(rules.IncomeCeilingCents(1, wage)), Money(wage * rules.ExtraMemberPermille / 1000),
                               DisplayUnits.Permille(rules.RentSharePercent * 10), Money(rules.MinimumRentCents))
                           // TRANSLATORS: A text in the economy panels. {0} is a percentage
                           + "\n" + Translations.T("The municipality pays {0} of costs.", DisplayUnits.Permille(rules.MunicipalCostShareBp / 10));
            // TRANSLATORS: A text in the economy panels, beside the info icon. {0} is a percentage
            m_Body.Add(Line(new Icon(IconKind.Info), terms, Cell(Translations.T("Rent {0} of income", DisplayUnits.Permille(rules.RentSharePercent * 10)), "os-dim")));

            if (!rules.PlayerRuns)
            {
                m_Body.Add(Ui.Text("Social housing is not the municipality's to run under these rules.", "os-dim", "os-wrap"));
                return;
            }

            // The selected building: into social housing, or back to the market.
            Entity building = SelectedBuilding.Get(out EntityManager selected);
            if (building == Entity.Null)
            {
                m_Body.Add(SelectedBuilding.Hint("Select a block of flats or houses on the map to take it into social housing."));
                return;
            }

            float2 at = SelectedBuilding.Point(selected, building);
            string check = SocialHousingOps.CheckBuilding(selected, building, out int homeId, out Building b);
            Label name = Cell(SelectedBuilding.Name(selected, building), "os-econ-strong");
            if (check != null)
            {
                m_Body.Add(Line(new Icon(IconKind.Building), Translations.T(check), name, Cell(Translations.T(check), "os-dim", "os-econ-right")));
                return;
            }

            if (SocialHousingOps.Contains(selected, homeId))
            {
                VisualElement social = Line(new Icon(IconKind.Home), Translations.T("Social housing: give it back to the housing market; its tenants stay."), name,
                    Ui.Box("os-grow"),
                    Small(IconKind.Minus, "Give it back to the housing market", () => CommandQueue.Enqueue(new ReleaseSocialHousingCommand(at))));
                social.name = "housing.release";
                m_Body.Add(social);
                return;
            }

            string price = Money(rules.MunicipalShare(rules.PriceCents(b.HousingArea)));
            VisualElement take = Line(new Icon(IconKind.Building),
                // TRANSLATORS: A text in the economy panels, beside the building icon. {0} is the count; {1} is the price
                Translations.N(b.Homes, "{0} home; the municipality pays {1} to take it into social housing.", "{0} homes; the municipality pays {1} to take it into social housing.", price),
                name, Cell(price, "os-econ-right"),
                Small(IconKind.Plus, "Take it into social housing", () => CommandQueue.Enqueue(new TakeIntoSocialHousingCommand(at))));
            take.name = "housing.take";
            m_Body.Add(take);
        }
    }
}
