using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Fare checks on a stop's or station's card (#1549): beside each line calling, a picture of how its riders are
    /// checked there (gates, gates standing open, validators, unchecked, on board at the front or at every door), the
    /// words on mouse-over; and a warning row when the station lacks the gates or validators a line calling there needs.
    /// </summary>
    public static class StationFareCard
    {
        /// <summary>The picture of a check, its words on mouse-over; null for a line of an older save (nothing to show).</summary>
        public static VisualElement Mark(FareCheckAt at)
        {
            string glyph, tip;
            switch (at)
            {
                case FareCheckAt.Gates:
                    glyph = "ticket";
                    // TRANSLATORS: A tooltip on a station's card: how a line's fares are checked there
                    tip = Translations.T("Through the ticket gates");
                    break;
                case FareCheckAt.GatesOpen:
                    glyph = "ticket";
                    // TRANSLATORS: A tooltip on a station's card: the station is unstaffed, so its ticket gates stand open
                    tip = Translations.T("The gates stand open while the station is unstaffed: more ride without paying");
                    break;
                case FareCheckAt.Validators:
                    glyph = "nfc";
                    // TRANSLATORS: A tooltip on a station's card: how a line's fares are checked there
                    tip = Translations.T("At validators at the stop");
                    break;
                case FareCheckAt.Unchecked:
                    glyph = "triangle-alert";
                    // TRANSLATORS: A tooltip on a station's card: the line needs gates or validators the station does not have
                    tip = Translations.T("Unchecked: the station lacks the gates or validators this line needs");
                    break;
                case FareCheckAt.OnBoardFront:
                    glyph = "user-check";
                    // TRANSLATORS: A tooltip on a station's card: how a line's fares are checked there
                    tip = Translations.T("On board, past the driver");
                    break;
                case FareCheckAt.OnBoardAll:
                    glyph = "door-open";
                    // TRANSLATORS: A tooltip on a station's card: how a line's fares are checked there
                    tip = Translations.T("On board, at every door");
                    break;
                default:
                    return null;
            }

            var icon = new Icon(glyph).Classes("os-icon-sm");
            icon.tooltip = tip;
            icon.EnableInClassList("os-lines-warn", at == FareCheckAt.Unchecked || at == FareCheckAt.GatesOpen);
            return icon;
        }

        /// <summary>
        /// A drawn street stop's ticket validators (#1557): one picture button, on while it has them; the price, or that
        /// taking them off pays nothing back, on mouse-over. Nothing on other stops.
        /// </summary>
        public static void FillValidators(EntityManager em, Entity stop, InspectView view)
        {
            if (!TransportEditor.IsDrawnStreetStop(em, stop)) return;
            bool has = em.GetComponentData<StreetStop>(stop).HasValidators;
            Unity.Mathematics.float3 at = em.GetComponentData<TransportFacility>(stop).Position;
            var button = new Button(() => SentCommands.Send(new SetStreetStopValidatorsCommand(at, !has))) { name = "stop.validators" }; // named for scripted runs
            button.AddToClassList("os-icon-button");
            button.EnableInClassList("os-on", has);
            button.Add(new Icon("nfc"));
            button.tooltip = has
                // TRANSLATORS: A button's tooltip on a bus or tram stop's card (#1557): removes its ticket validators; no money back
                ? Translations.T("Ticket validators: take them off (nothing is paid back)")
                // TRANSLATORS: A button's tooltip on a bus or tram stop's card (#1557): puts ticket validators on it. {0} is money
                : Translations.T("Put ticket validators here, one for each vehicle that stands at once: {0}",
                    MunicipalBudget.Money(Core.GameSession.IsScenarioEditor ? 0L : TransportEditor.StreetStopValidatorsCents(em, stop)));
            var row = Ui.Box("os-row", "os-inspect-row");
            row.Add(button);
            view.Add(row);
        }

        /// <summary>The warning row for the parts the lines calling need and the station lacks; nothing when it has them.</summary>
        public static void Fill(EntityManager em, Entity stop, IEnumerable<Entity> lines, InspectView view)
        {
            if (stop == Entity.Null || lines == null) return;
            Dictionary<Entity, Entity> byFacility = LineFares.StationsByFacility(em);
            bool gates = false, validators = false;
            foreach (Entity line in lines)
            {
                if (LineFares.AtStop(em, line, stop, byFacility) != FareCheckAt.Unchecked) continue;
                StopFareEquipment here = LineFares.EquipmentAtStop(em, stop, line, byFacility);
                StationFare mode = FareChecks.ModeAt(LineFares.Get(em, line), here);
                gates |= mode == StationFare.Gates;
                validators |= mode == StationFare.Validators;
            }

            if (!gates && !validators) return;
            // TRANSLATORS: A warning on a station's card: a line's riders are not checked here. Short text: keep the translation short too
            view.Row(IconKind.Warning, Translations.T("Fares unchecked"),
                gates
                    // TRANSLATORS: The reason under "Fares unchecked"
                    ? Translations.T("A line calling here checks fares at ticket gates, and the station has none: add gates")
                    : TransportEditor.IsDrawnStreetStop(em, stop)
                    // TRANSLATORS: The reason under "Fares unchecked", on a bus or tram stop's card (#1557)
                    ? Translations.T("A line calling here checks fares at validators at the stop, and this stop has none: add validators")
                    // TRANSLATORS: The reason under "Fares unchecked"
                    : Translations.T("A line calling here checks fares at validators at the stop, and the station has none: add validators"),
                FactTone.Warning);
        }
    }
}
