using OpenSquare.Core.Localization;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The car shuttle on a car-shuttle terminal's card (#1197, docs/TRANSIT.md "Car shuttles"): a
    /// click on the terminal (<see cref="TransitStopInspector"/>) shows, as pictures with the numbers
    /// on mouse-over, the cars, coaches and lorries queueing there, the check-in and its lanes, each
    /// of the line's trains with how full it is, and what the terminal has carried.
    /// </summary>
    static class ShuttleTerminalCard
    {
        public static void Fill(EntityManager em, Entity stop, TransportFacilityType type, InspectView view)
        {
            if (type == null || !type.IsShuttleTerminal) return;
            // TRANSLATORS: heading on a car-shuttle terminal's card: the trains that carry road vehicles from here.
            view.Section(IconKind.Traffic, Translations.T("Car shuttle"));
            CarShuttleSystem system = CarShuttleSystem.Of(em.World);
            long key = (long)PersistentIds.Of(em, stop);
            if (system == null || !system.TerminalOf(key, out ShuttleLine line, out int end))
            {
                // TRANSLATORS: on a car-shuttle terminal's card when no line ends there.
                view.Note(Translations.T("No car shuttle ends here yet: open a rail line from here to another car-shuttle terminal with a train that carries road vehicles."));
                return;
            }

            ShuttleTerminal here = line.Ends[end];
            if (!line.Running)
            {
                // TRANSLATORS: on a car-shuttle terminal's card when its line is not running now.
                view.Note(Translations.T("The car shuttle does not run now."));
            }

            if (!line.Ends[1 - end].IsTerminal)
            {
                // TRANSLATORS: on a car-shuttle terminal's card when the line's other end is an ordinary station.
                view.Note(Translations.T("The line's other end is an ordinary station: road vehicles cannot board there, so nobody books."));
            }

            int cars = 0, coaches = 0, lorries = 0;
            foreach (ShuttleArrival a in here.Waiting)
            {
                if (a.Kind == ShuttleVehicle.Coach) coaches += a.Count;
                else if (a.Kind == ShuttleVehicle.Lorry) lorries += a.Count;
                else cars += a.Count;
            }

            // The queue: what waits, then the check-in and the lanes.
            VisualElement queue = Ui.Box("os-dock-option-row");
            // TRANSLATORS: A tile on a car-shuttle terminal's card (#1197). {0} is the count
            Tile(queue, IconKind.Traffic, Translations.N(cars, "{0} car queueing", "{0} cars queueing"));
            // TRANSLATORS: A tile on a car-shuttle terminal's card (#1197). {0} is the count
            Tile(queue, IconKind.Coach, Translations.N(coaches, "{0} coach queueing", "{0} coaches queueing"));
            // TRANSLATORS: A tile on a car-shuttle terminal's card (#1197). {0} is the count
            Tile(queue, IconKind.Freight, Translations.N(lorries, "{0} lorry queueing", "{0} lorries queueing"));
            long metres = here.QueueMetres(system.Shuttles.Rules);
            // TRANSLATORS: mouse-over on a car-shuttle terminal's card: {0} check-in booths, {1} and {2} the lengths of queueing lane taken and in all (with their units).
            Tile(queue, IconKind.Wait, Translations.T("{0} check-in booths; {1} of {2} of queueing lanes taken", here.Booths, DisplayUnits.Length(metres), DisplayUnits.Length(here.LaneMetres)));
            view.Add(queue);

            // Its trains, each with how full it is and where its vehicles are bound.
            VisualElement trains = Ui.Box("os-dock-option-row", "os-dock-option-row-next");
            int places = line.Train?.Places ?? 0;
            foreach (ShuttleRun r in line.Runs)
            {
                string bound = r.BoundFor == end
                    // TRANSLATORS: mouse-over on a train of a car shuttle, on a terminal's card: its vehicles come here.
                    ? Translations.T("bound here")
                    // TRANSLATORS: mouse-over on a train of a car shuttle, on a terminal's card: its vehicles go to the line's other end.
                    : Translations.T("bound for the other end");
                // TRANSLATORS: mouse-over on a train of a car shuttle: {0} vehicles aboard, {1} places, {2} "bound here" or "bound for the other end".
                Tile(trains, IconKind.Train, Translations.T("{0} of {1} places taken, {2}", r.Aboard, places, bound));
            }

            if (line.Runs.Count > 0) view.Add(trains);

            // What it has carried, and the journeys under way by who rides.
            VisualElement totals = Ui.Box("os-dock-option-row", "os-dock-option-row-next");
            // TRANSLATORS: mouse-over on a car-shuttle terminal's card: vehicles driven onto and off the line's trains, and left behind when a train or the line stopped.
            Tile(totals, IconKind.Clock, Translations.T("Driven on {0}, driven off {1}, left behind {2}", line.Boarded, line.DrivenOff, line.Stranded));
            view.Add(totals);
        }

        static void Tile(VisualElement row, IconKind icon, string tooltip)
        {
            var tile = new VisualElement();
            tile.AddToClassList("os-option");
            tile.AddToClassList("os-dock-tile");
            tile.Add(new Icon(icon));
            tile.tooltip = tooltip;
            row.Add(tile);
        }
    }
}
