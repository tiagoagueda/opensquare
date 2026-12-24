using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Stations;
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
        /// <summary>Stations named in the evasion's tooltip; more are an ellipsis.</summary>
        const int MostUncheckedNamed = 8;

        /// <summary>The evasion and unchecked calls last built into the panel.</summary>
        (int evasionBp, int uncheckedCalls) m_ShownFareCheck;

        /// <summary>
        /// The selected line's evasion and unchecked calls as it runs now. A station's staff change the transport version a tick
        /// before the lines are built again with it, so the panel watches these too.
        /// </summary>
        (int evasionBp, int uncheckedCalls) FareCheckOf(BusService service) =>
            service == null ? default : (service.EvasionBpOf(m_Selected), service.UncheckedCallsOf(m_Selected));

        /// <summary>The line's stops without the gates or validators it needs, numbered as in the panel's list of stops, with their stations' names (a drawn street stop's kind, #1557); null for none.</summary>
        static string UncheckedStations(EntityManager em, Entity line)
        {
            var names = new List<string>();
            foreach ((int index, Entity station) in LineFares.UncheckedStops(em, line))
            {
                if (names.Count == MostUncheckedNamed)
                {
                    names.Add("…");
                    break;
                }

                names.Add((index + 1).ToString(Translations.Culture) + ". " + NameOfUnchecked(em, station));
            }

            return names.Count == 0 ? null : string.Join(", ", names);
        }

        static string NameOfUnchecked(EntityManager em, Entity place)
        {
            if (em.HasComponent<Station>(place)) return PlatformGuard.NameOf(em.GetComponentData<Station>(place));
            string id = em.GetComponentData<TransportFacility>(place).Type.ToString();
            return Translations.T(Core.Transport.TransportCatalog.Type(id)?.Name ?? id);
        }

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

            int withoutDriver = driverless || !check.Equals(LineFareCheck.FrontDoor) ? 0 : DriverlessInMix(info);
            if (withoutDriver > 0)
            {
                // #1577: a mixed line past the driver: its driverless vehicles check at every door.
                var mixed = Ui.Box("os-row", "os-lines-stat");
                mixed.name = "lines.fare-check.driverless"; // for scripted runs
                mixed.Add(new Icon("door-open").Classes("os-lead-sm"));
                mixed.Add(Ui.Raw(withoutDriver.ToString(Translations.Culture), "os-stat-value"));
                // TRANSLATORS: A tooltip in the lines panel, on a line whose riders pay the driver but which also runs driverless vehicles. {0} is how many of its vehicles are driverless
                mixed.tooltip = Translations.T("Vehicles without a driver: {0}. Their riders board at every door, with a validator by each; the driven vehicles keep past the driver", withoutDriver);
                row.Add(mixed);
            }

            if (check.IsSet)
            {
                int evasion = service?.EvasionBpOf(number) ?? 0;
                var evaded = Ui.Box("os-row", "os-lines-stat");
                evaded.Add(new Icon(IconKind.Ban).Classes("os-lead-sm"));
                evaded.Add(Ui.Raw(DisplayUnits.Permille(evasion / 10), "os-stat-value"));
                bool missing = service != null && service.UncheckedCallsOf(number) > 0;
                evaded.EnableInClassList("os-lines-warn", missing);
                string where = missing ? UncheckedStations(em, info.Entity) : null;
                evaded.tooltip = where != null
                    // TRANSLATORS: A tooltip in the lines panel: share of riders who do not pay, and why it is high. {0} is a list of the line's stops, each its number on the line and its station's name, comma-separated
                    ? Translations.T("Riders who do not pay. These stops lack the gates or validators this line needs, so its riders go unchecked there: {0}", where)
                    : missing
                    // TRANSLATORS: A tooltip in the lines panel: share of riders who do not pay, and why it is high
                    ? Translations.T("Riders who do not pay. Some stops lack the gates or validators this line needs: its riders go unchecked there")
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

        /// <summary>Vehicles without a driver among the other types a line runs (#1577).</summary>
        static int DriverlessInMix(LineInfo info)
        {
            int n = 0;
            if (info.Mix == null) return 0;
            foreach ((string type, int count) in info.Mix)
            {
                TransitVehicleType t = TransitVehicleCatalog.Type(type);
                if (t != null && t.Autonomous) n += count;
            }

            return n;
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
