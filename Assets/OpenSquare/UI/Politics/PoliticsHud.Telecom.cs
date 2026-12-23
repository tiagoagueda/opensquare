using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    // A telecom company's part of its card in the companies tab (issue #1412): its fibre and mobile subscribers, masts and
    // cable, and what the month brings in and costs as things stand; its two prices, with buttons for whoever sets them.
    public sealed partial class PoliticsHud
    {
        void TelecomRow(VisualElement into, string operatorId)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            TelecomOperatorRules rules = TelecomOperatorRules.Current;
            TelecomOperatorMonth month = TelecomCompanies.Month(world.EntityManager, operatorId);

            var network = Ui.Box("os-row", "os-politics-stats");
            // TRANSLATORS: A tooltip on a telecom company's card (issue #1412). {0} and {1} are counts
            network.Add(CompanyStat(IconKind.Cable, DisplayUnits.Count(month.FibreMilli / 1000), Translations.T("Fibre subscribers: {0} of the {1} premises its cables reach",
                DisplayUnits.Count(month.FibreMilli / 1000), DisplayUnits.Count(month.PremisesReached))));
            // TRANSLATORS: A tooltip on a telecom company's card (issue #1412). {0} and {1} are counts
            network.Add(CompanyStat(IconKind.Phone, DisplayUnits.Count(month.MobileMilli / 1000), Translations.T("Mobile subscribers: {0} of the {1} phones its masts serve best",
                DisplayUnits.Count(month.MobileMilli / 1000), DisplayUnits.Count(month.PhonesReachedMilli / 1000))));
            // TRANSLATORS: A tooltip on a telecom company's card (issue #1412). {0} is a count; {1} is a length
            network.Add(CompanyStat(IconKind.RadioTower, DisplayUnits.Count(month.Masts), Translations.T("Phone masts: {0}. Fibre cable: {1}",
                DisplayUnits.Count(month.Masts), DisplayUnits.Length(month.CableMetres))));
            long result = month.BillingCents - month.CostCents(rules);
            network.Add(CompanyStat(result >= 0 ? IconKind.Income : IconKind.Expense, Euros(result),
                // TRANSLATORS: A tooltip on a telecom company's card (issue #1412). {0} and {1} are amounts of money
                Translations.T("A month as things stand: subscribers pay {0}, its network and service cost {1}", Euros(month.BillingCents), Euros(month.CostCents(rules)))));
            into.Add(network);

            TelecomPrices prices = TelecomOperators.Current.PricesOf(operatorId, rules);
            bool sets = TelecomCompanies.OperatorPlayedBy(GovernanceSession.LocalPlayer, Permissions.UtilitiesOperator) == operatorId;
            var row = Ui.Box("os-row", "os-politics-stats");
            // TRANSLATORS: A tooltip on a telecom company's price (issue #1412). {0} is an amount of money
            Price(row, IconKind.Cable, prices.FibreCents, Translations.T("Fibre line, a month. Customers are used to {0}", Euros(rules.FibrePriceCents)), rules.FibrePriceCents, sets,
                cents => new TelecomPrices(cents, prices.MobileCents), operatorId, rules);
            // TRANSLATORS: A tooltip on a telecom company's price (issue #1412). {0} is an amount of money
            Price(row, IconKind.Phone, prices.MobileCents, Translations.T("Mobile phone, a month. Customers are used to {0}", Euros(rules.MobilePriceCents)), rules.MobilePriceCents, sets,
                cents => new TelecomPrices(prices.FibreCents, cents), operatorId, rules);
            into.Add(row);
        }

        /// <summary>One price, with a button to lower and one to raise it by a twentieth of the customary price.</summary>
        void Price(VisualElement row, IconKind icon, long cents, string tooltip, long customary, bool sets, System.Func<long, TelecomPrices> with, string operatorId, TelecomOperatorRules rules)
        {
            long step = System.Math.Max(1, customary / 20);
            TelecomPrices lower = with(System.Math.Max(0, cents - step)), higher = with(cents + step);
            if (sets)
            {
                Button less = Ui.IconButton(IconKind.Minus, "Lower the price", () => Act(new SetTelecomPricesCommand(operatorId, lower)), "os-lines-small");
                less.SetEnabled(cents > 0);
                row.Add(less);
            }

            row.Add(CompanyStat(icon, DisplayUnits.Money(cents / 100.0, "#,0.00"), tooltip));
            if (!sets) return;
            Button more = Ui.IconButton(IconKind.Plus, "Raise the price", () => Act(new SetTelecomPricesCommand(operatorId, higher)), "os-lines-small");
            more.SetEnabled(TelecomOperators.Allowed(higher, rules));
            row.Add(more);
        }
    }
}
