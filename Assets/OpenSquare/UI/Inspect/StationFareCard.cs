using System.Collections.Generic;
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

        /// <summary>The warning row for the parts the lines calling need and the station lacks; nothing when it has them.</summary>
        public static void Fill(EntityManager em, Entity stop, IEnumerable<Entity> lines, InspectView view)
        {
            if (stop == Entity.Null || lines == null) return;
            Dictionary<Entity, Entity> byFacility = LineFares.StationsByFacility(em);
            bool gates = false, validators = false;
            foreach (Entity line in lines)
            {
                if (LineFares.AtStop(em, line, stop, byFacility) != FareCheckAt.Unchecked) continue;
                StopFareEquipment here = LineFares.Equipment(em, LineFares.StationOfStop(em, stop, byFacility), line);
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
                    // TRANSLATORS: The reason under "Fares unchecked"
                    : Translations.T("A line calling here checks fares at validators at the stop, and the station has none: add validators"),
                FactTone.Warning);
        }
    }
}
