using System;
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
    /// Where a monorail, ferry, cable car or funicular line's fares are checked, in the lines panel (#1554,
    /// <see cref="SetMoverFareCheckCommand"/>): the four pictures bus and rail lines have, and the share of riders who do
    /// not pay.
    /// </summary>
    public sealed partial class LinesPanel
    {
        /// <summary>The picked monorail's evasion last built into the panel: its stations' gates and validators change it without an edit of the line.</summary>
        int m_ShownMoverEvasion;

        void BuildMoverFareCheck(EntityManager em, NamedLineKind kind, int number)
        {
            Entity line = TransitLineNames.Find(em, kind, number);
            if (line == Entity.Null || !(MoverFares.ModeOf(kind) is TransitMode mode)) return;
            LineFareCheck check = LineFares.Get(em, line);
            int cars = kind == NamedLineKind.Monorail ? MonorailCatalog.Type(em.GetComponentData<MonorailLine>(line).TypeId)?.CarsPerTrain ?? 1 : 1;
            string Yearly(LineFareCheck c) => MunicipalBudget.Money(MoverFareChecks.YearlyCents(c, mode, 1, cars));

            var row = Ui.Box("os-row", "os-lines-section");
            row.name = "lines.mover-fare-check"; // for scripted runs
            // TRANSLATORS: A tooltip in the lines panel, for a monorail, ferry, cable car or funicular: its fares are checked at ticket gates in its stations or on its piers
            row.Add(MoverFareButton(kind, number, LineFareCheck.Gates, check, "ticket", Translations.T("Ticket gates at the stations or piers: few ride without paying")));
            // TRANSLATORS: A tooltip in the lines panel, for a monorail, ferry, cable car or funicular: its fares are checked at validators at its stations or piers
            row.Add(MoverFareButton(kind, number, LineFareCheck.Validators, check, "nfc", Translations.T("Validators at the stations or piers: more ride without paying than through gates")));
            Button crew = MoverFareButton(kind, number, LineFareCheck.FrontDoor, check, "user-check",
                // TRANSLATORS: A tooltip in the lines panel, for a monorail, ferry or funicular: riders show their ticket to the crew. {0} is money a year
                Translations.T("On board, past the crew: few evade. Validators: {0} a year each vehicle", Yearly(LineFareCheck.FrontDoor)));
            crew.SetEnabled(MoverFares.Crewed(em, line));
            row.Add(crew);
            row.Add(MoverFareButton(kind, number, LineFareCheck.AllDoors, check, "door-open",
                // TRANSLATORS: A tooltip in the lines panel, for a monorail, ferry, cable car or funicular: a validator at every door of the vehicles or cabins. {0} is money a year
                Translations.T("On board, at every door: more evasion. Validators: {0} a year each vehicle or cabin", Yearly(LineFareCheck.AllDoors))));

            if (check.IsSet)
            {
                int evasion = MoverFares.EvasionBp(em, line);
                var evaded = Ui.Box("os-row", "os-lines-stat");
                evaded.Add(new Icon(IconKind.Ban).Classes("os-lead-sm"));
                evaded.Add(Ui.Raw(DisplayUnits.Permille(evasion / 10), "os-stat-value"));
                // TRANSLATORS: A tooltip in the lines panel: share of riders who do not pay
                evaded.tooltip = Translations.T("Riders who do not pay, by how the line checks fares (more where gates stand open at an unstaffed station)");
                row.Add(evaded);
            }
            else
            {
                Ui.LocaliseTooltip(row, "Fares are checked as before: choose how, to plan gates, validators and evasion");
            }

            m_Detail.Add(row);
        }

        static Button MoverFareButton(NamedLineKind kind, int number, LineFareCheck mode, LineFareCheck current, string glyph, string tooltip)
        {
            var button = new Button(() => CommandQueue.Enqueue(new SetMoverFareCheckCommand(kind, number, mode)));
            button.AddToClassList("os-icon-button");
            button.EnableInClassList("os-on", current.Equals(mode));
            button.Add(new Icon(glyph));
            button.tooltip = tooltip;
            return button;
        }
    }
}
