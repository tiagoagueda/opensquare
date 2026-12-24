using OpenSquare.Commands;
using OpenSquare.Core.Economy;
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
    /// of the line's trains with how full it is, what the terminal has carried, and the line's fares.
    /// </summary>
    static class ShuttleTerminalCard
    {
        public static void Fill(EntityManager em, Entity stop, TransportFacilityType type, InspectView view)
        {
            if (type == null || !type.IsShuttleTerminal) return;
            // TRANSLATORS: heading on a car-shuttle terminal's card: the trains that carry road vehicles from here.
            view.Section(IconKind.Traffic, Translations.T("Car shuttle"));
            InfrastructureOwnerCard.Fill(em, stop, em.GetComponentData<TransportFacility>(stop).Position, false, view); // whose it is (#1414)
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
            // The year (#1414): its vehicles, trains on time and the wait.
            ShuttleMonth year = system.Records.Year();
            // TRANSLATORS: mouse-over on a car-shuttle terminal's card: real vehicles that took the car shuttles in the last twelve months: {0} cars, {1} coaches, {2} lorries.
            Tile(totals, IconKind.Calendar, Translations.T("Last twelve months: {0} cars, {1} coaches, {2} lorries", DisplayUnits.Count(year.Cars), DisplayUnits.Count(year.Coaches), DisplayUnits.Count(year.Lorries)));
            if (year.PunctualityBp >= 0)
            {
                // TRANSLATORS: mouse-over on a car-shuttle terminal's card. {0} is a percentage: the trains that left a terminal on time in the last twelve months.
                Tile(totals, IconKind.Check, Translations.T("{0} of the trains left on time in the last twelve months", DisplayUnits.Permille(year.PunctualityBp / 10)));
            }

            view.Add(totals);
            Fares(em, system, line, view);
            Crossing(system, line, end, view);
        }

        // The through traffic (#1414): for each kind of vehicle, how much of what crossed took the shuttle rather than the ferry.
        static void Crossing(CarShuttleSystem system, ShuttleLine line, int end, InspectView view)
        {
            CrossingDemandRules rules = system.Shuttles.Rules.Crossing;
            CrossingDemand crossings = system.Crossings;
            if (rules == null || !rules.Any || crossings.EndAt(line, 0) < 0) return;
            foreach (ShuttleVehicle kind in new[] { ShuttleVehicle.Car, ShuttleVehicle.Coach, ShuttleVehicle.Lorry })
            {
                if (rules.AYear(kind) <= 0) continue;
                CrossingCounts now = crossings.ThisMonth, last = crossings.LastMonth;
                // TRANSLATORS: mouse-over on a car-shuttle terminal's card, on a bar for one kind of vehicle (the picture: car, coach or lorry): what the vehicles that wanted to cross did this month, all numbers of vehicles. {0} took the shuttle, {1} took the ferry, {2} did not travel, {3} of the ferry's had been turned away at the shuttle terminal.
                string tip = Translations.T("This month: {0} by shuttle, {1} by ferry, {2} stayed at home; {3} turned away at the terminal",
                    DisplayUnits.Count(now.Shuttle(kind)), DisplayUnits.Count(now.Ferry(kind)), DisplayUnits.Count(now.Home(kind)), DisplayUnits.Count(now.TurnedAway(kind)));
                if (last.SharePermille(kind) >= 0)
                {
                    // TRANSLATORS: second line of the mouse-over on a car-shuttle terminal's card: how many vehicles of one kind crossed last month, {0} by shuttle and {1} by ferry.
                    tip += "\n" + Translations.T("Last month: {0} by shuttle, {1} by ferry", DisplayUnits.Count(last.Shuttle(kind)), DisplayUnits.Count(last.Ferry(kind)));
                }

                var row = Ui.Box("os-row", "os-lines-section");
                IconKind icon = kind == ShuttleVehicle.Coach ? IconKind.Coach : kind == ShuttleVehicle.Lorry ? IconKind.Freight : IconKind.Traffic;
                row.Add(new Icon(icon).Classes("os-lead-sm"));
                row.Add(new Icon(IconKind.Train).Classes("os-lead-sm"));
                row.Add(HarvestCards.Bar(System.Math.Max(0, now.SharePermille(kind)), tip));
                row.Add(new Icon(IconKind.Ferry).Classes("os-lead-sm"));
                row.tooltip = tip;
                view.Add(row);
            }
        }

        // Its fares (#1414): a row for each kind of vehicle its trains take, on ordinary days and in the peak season, with cheaper and dearer.
        static void Fares(EntityManager em, CarShuttleSystem system, ShuttleLine line, InspectView view)
        {
            if (line.Train == null) return;
            ShuttleFares fares = system.Shuttles.FaresOf(line);
            ShuttleFares rules = ShuttleFares.From(system.Shuttles.Rules);
            bool editable = TransportEditor.StateLineReason(em, line.Number) == null;
            foreach (ShuttleVehicle kind in new[] { ShuttleVehicle.Car, ShuttleVehicle.Coach, ShuttleVehicle.Lorry })
            {
                if (line.Train.PlacesFor(kind) <= 0) continue;
                var row = Ui.Box("os-row", "os-lines-section");
                // A tenth of the rules' fare a click, whatever the currency.
                long step = System.Math.Max(1, rules.FareOf(kind, false) / 10);
                IconKind icon = kind == ShuttleVehicle.Coach ? IconKind.Coach : kind == ShuttleVehicle.Lorry ? IconKind.Freight : IconKind.Traffic;
                Price(row, icon, line.Number, fares, kind, false, step, editable);
                Price(row, IconKind.Sun, line.Number, fares, kind, true, step, editable);
                view.Add(row);
            }

            if (editable && line.Fares.HasValue)
            {
                int number = line.Number;
                var back = Ui.Box("os-row", "os-lines-section");
                back.Add(Ui.IconButton(IconKind.Restore, "Back to the rules' fares", () => CommandQueue.Enqueue(new SetShuttleFaresCommand(number))));
                view.Add(back);
            }
        }

        static void Price(VisualElement row, IconKind icon, int number, ShuttleFares fares, ShuttleVehicle kind, bool peak, long step, bool editable)
        {
            long cents = fares.FareOf(kind, peak);
            if (editable)
            {
                Button down = Ui.IconButton(IconKind.Minus, "Cheaper", () => CommandQueue.Enqueue(new SetShuttleFaresCommand(number, fares.With(kind, peak, cents - step))));
                down.SetEnabled(cents > 0);
                row.Add(down);
            }

            var value = Ui.Box("os-row", "os-lines-stat");
            value.Add(new Icon(icon).Classes("os-lead-sm"));
            value.Add(Ui.Raw(MunicipalBudget.Money(cents), "os-stat-value"));
            value.tooltip = peak
                // TRANSLATORS: mouse-over on a price on a car-shuttle terminal's card: what a vehicle (the row's picture: car, coach or lorry) pays on days when many people travel.
                ? Translations.T("Fare a vehicle in the peak season: summer holidays, festivals")
                // TRANSLATORS: mouse-over on a price on a car-shuttle terminal's card: what a vehicle (the row's picture: car, coach or lorry) pays outside the peak season.
                : Translations.T("Fare a vehicle on ordinary days, its people included");
            row.Add(value);
            if (!editable) return;
            Button up = Ui.IconButton(IconKind.Plus, "Dearer", () => CommandQueue.Enqueue(new SetShuttleFaresCommand(number, fares.With(kind, peak, cents + step))));
            up.SetEnabled(cents < ShuttleFares.MaxCents);
            row.Add(up);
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
