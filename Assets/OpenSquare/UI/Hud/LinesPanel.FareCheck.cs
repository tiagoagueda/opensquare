using OpenSquare.Commands;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Where a line's fares are checked, in the lines panel (#1549, <see cref="SetLineFareCheckCommand"/>): four picture
    /// buttons, names and effects on mouse-over: ticket gates at its stations, validators at its stops, on board past the
    /// driver, on board at every door (with what the validators cost each vehicle), and the share of riders who do not pay
    /// (#1512), marked where a station lacks the part the line needs. A line of an older save has none chosen and runs as
    /// before until one is.
    /// </summary>
    public sealed partial class LinesPanel
    {
        void BuildFareCheck(int number, LineInfo info)
        {
            if (info.Type == null || TransitSystems.Of(info.Type.Mode).Freight) return;
            if (!TryWorld(out EntityManager em, out BusService service)) return;
            LineFareCheck check = LineFares.Get(em, info.Entity);
            var row = Ui.Box("os-row", "os-lines-section");
            row.name = "lines.fare-check"; // for scripted runs

            // TRANSLATORS: A tooltip in the lines panel: a line's fares are checked at ticket gates in its stations (a closed system)
            row.Add(FareButton(number, LineFareCheck.Gates, check, "ticket", Translations.T("Ticket gates at the stations: few ride without paying, but each station needs gates, and staff to keep them shut")));
            // TRANSLATORS: A tooltip in the lines panel: a line's fares are checked at validators at its stops (an open system)
            row.Add(FareButton(number, LineFareCheck.Validators, check, "nfc", Translations.T("Validators at the stops: riders board at every door without delay; inspectors keep evasion down. Each stop needs validators")));
            long front = TransportSystem.ValidatorYearlyCents(LineFareCheck.FrontDoor, info.Type);
            long all = TransportSystem.ValidatorYearlyCents(LineFareCheck.AllDoors, info.Type);
            bool driverless = FareChecks.Refusal(LineFareCheck.FrontDoor, info.Type) != null;
            Button frontButton = FareButton(number, LineFareCheck.FrontDoor, check, "user-check",
                // TRANSLATORS: A tooltip in the lines panel: riders board at the front door and show their ticket to the driver. {0} is money a year
                Translations.T("On board, past the driver: riders board at the front door, slower but few evade. Validators: {0} a year each vehicle", MunicipalBudget.Money(front)));
            frontButton.SetEnabled(!driverless);
            row.Add(frontButton);
            row.Add(FareButton(number, LineFareCheck.AllDoors, check, "door-open",
                // TRANSLATORS: A tooltip in the lines panel: a validator at every door of the vehicles. {0} is money a year
                Translations.T("On board, at every door: a validator by each door, quicker boarding but more evasion. Validators: {0} a year each vehicle", MunicipalBudget.Money(all))));

            if (check.IsSet)
            {
                int evasion = service?.EvasionBpOf(number) ?? 0;
                var evaded = Ui.Box("os-row", "os-lines-stat");
                evaded.Add(new Icon(IconKind.Ban).Classes("os-lead-sm"));
                evaded.Add(Ui.Raw(DisplayUnits.Permille(evasion / 10), "os-stat-value"));
                bool missing = service != null && service.UncheckedCallsOf(number) > 0;
                evaded.EnableInClassList("os-lines-warn", missing);
                evaded.tooltip = missing
                    // TRANSLATORS: A tooltip in the lines panel: share of riders who do not pay, and why it is high
                    ? Translations.T("Riders who do not pay. Some stations lack the gates or validators this line needs: its riders go unchecked there")
                    // TRANSLATORS: A tooltip in the lines panel: share of riders who do not pay
                    : Translations.T("Riders who do not pay, by how the line checks fares (more where gates stand open at an unstaffed station)");
                row.Add(evaded);
            }
            else
            {
                // TRANSLATORS: A tooltip in the lines panel for a line from an older save: no fare check chosen yet
                Ui.LocaliseTooltip(row, "Fares are checked as before: choose how, to plan gates, validators and evasion");
            }

            m_Detail.Add(row);
        }

        static Button FareButton(int number, LineFareCheck mode, LineFareCheck current, string glyph, string tooltip)
        {
            LineFareCheck chosen = mode;
            var button = new Button(() => CommandQueue.Enqueue(new SetLineFareCheckCommand(number, chosen)));
            button.AddToClassList("os-icon-button");
            button.EnableInClassList("os-on", current.Equals(mode));
            button.Add(new Icon(glyph));
            button.tooltip = tooltip;
            return button;
        }
    }
}
