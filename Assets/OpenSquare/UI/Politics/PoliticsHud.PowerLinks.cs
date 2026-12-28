using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    // A company's direct-current links on its card in the companies tab (issue #1756): its stations and cable, what they carry
    // and what a month brings in and costs as things stand.
    public sealed partial class PoliticsHud
    {
        void PowerLinkRow(VisualElement into, string id)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            PowerLinkMonth month = PowerLinkCompanies.Month(world.EntityManager, id);
            if (month.Stations == 0 && month.CableMetres <= 0) return;
            var row = Ui.Box("os-row", "os-politics-stats");
            // TRANSLATORS: A tooltip on the card of a company with direct-current power links. {0} is a count; {1} is a length
            row.Add(CompanyStat(IconKind.Transformer, DisplayUnits.Count(month.Stations), Translations.T("Converter stations: {0}. Direct-current cable: {1}",
                DisplayUnits.Count(month.Stations), DisplayUnits.Length(month.CableMetres))));
            string carried = DisplayUnits.Number(month.CarriedW / 1_000_000.0, "#,0.#") + " MW";
            // TRANSLATORS: A tooltip on the card of a company with direct-current power links. {0} is an amount of power, as 1,000 MW
            row.Add(CompanyStat(IconKind.PowerLine, carried, Translations.T("Its links carry {0} now", carried)));
            long result = month.RentCents - month.UpkeepCents;
            row.Add(CompanyStat(result >= 0 ? IconKind.Income : IconKind.Expense, Euros(result),
                // TRANSLATORS: A tooltip on the card of a company with direct-current power links. {0} and {1} are amounts of money
                Translations.T("A month as things stand: the difference in price between the ends of its links brings in {0}, upkeep costs {1}", Euros(month.RentCents), Euros(month.UpkeepCents))));
            into.Add(row);
        }
    }
}
