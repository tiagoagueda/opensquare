using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The rolling road on the card of a freight terminal with a lorry ramp (#1363), as <see cref="ShuttleTerminalCard"/>
    /// shows a car shuttle: pictures, with the numbers on mouse-over, of the lorries queueing, the gate and its lanes, what a
    /// train takes, each train with how full it is, and what was carried. Also the card of one of its trains.
    /// </summary>
    static class RollingRoadCard
    {
        /// <summary>Whether a terminal's rolling road runs, by its key.</summary>
        public static bool Runs(World world, long key) => CarShuttleSystem.Of(world) is CarShuttleSystem system && system.RollingRoadOf(key, out ShuttleLine _, out int _, out RollingRoadFigures _);

        public static void Fill(World world, TerminalModel terminal, InspectView view)
        {
            if (!terminal.HasRamp) return;
            Heading(view);
            CarShuttleSystem system = CarShuttleSystem.Of(world);
            ShuttleLine line = null;
            int end = 0;
            RollingRoadFigures figures = default;
            bool runs = system != null && system.RollingRoadOf(terminal.Key, out line, out end, out figures);
            if (!runs)
            {
                view.Row(IconKind.Warning, Translations.T(RollingRoadFacts.Missing(terminal, false)), null, FactTone.Warning);
                return;
            }

            // TRANSLATORS: On the card of a railway terminal where lorries drive onto trains, outside its opening hours.
            if (system.RollingRoadClosed(line.Number)) view.Note(Translations.T("Closed now: lorries go by road until it opens, and those queueing wait."));
            string ramp = FreightGlyphs.Of(LoadingPlaceKind.RollingRoadRamp), park = FreightGlyphs.Of(FreightStorageKind.LorryPark);
            VisualElement queue = Ui.Box("os-dock-option-row");
            (int here, int coming) = RollingRoadLines.Queue(line.Ends[end], world.GetExistingSystemManaged<TrafficSystem>()?.Tick ?? 0);
            queue.Add(FreightTerminalInspector.Shown(null, IconKind.Freight, With(RollingRoadFacts.Queue(here, coming), Waiting(system, line.Ends[end])), false));
            long metres = line.Ends[end].QueueMetres(system.Shuttles.Rules);
            queue.Add(FreightTerminalInspector.Shown(park, IconKind.Wait, RollingRoadFacts.CheckIn(figures, metres, system.Shuttles.Rules.LorryMetres), metres >= figures.LaneMetres));
            queue.Add(FreightTerminalInspector.Shown(ramp, IconKind.Train, RollingRoadFacts.TrainOf(figures), false));
            queue.Add(FreightTerminalInspector.Shown(FreightGlyphs.Of(PlaceFlags.DangerousGoods), IconKind.Warning, HazardFacts.RollingRoad(terminal), !terminal.RollingRoadTakesDangerous));
            if (RollingRoadLines.OnlyRamp(terminal)) FreightTerminalInspector.AddBarred(terminal, queue); // else with its goods trains
            view.Add(queue);
            if (here + coming == 0 && RollingRoadFacts.NobodyQueues(line) is string why) view.Row(IconKind.Info, why, line.Asked > 0 ? RollingRoadFacts.Choices(line) : null);

            if (line.Runs.Count > 0)
            {
                VisualElement trains = Ui.Box("os-dock-option-row", "os-dock-option-row-next");
                foreach (ShuttleRun r in line.Runs) trains.Add(FreightTerminalInspector.Shown(null, IconKind.Train, With(RollingRoadFacts.Train(r, line.Train?.Places ?? 0, end), Aboard(system, r)), false));
                view.Add(trains);
            }

            VisualElement totals = Ui.Box("os-dock-option-row", "os-dock-option-row-next");
            totals.Add(FreightTerminalInspector.Shown(null, IconKind.Clock, RollingRoadFacts.Totals(line), false));
            view.Add(totals);
        }

        /// <summary>One of its trains: the lorries aboard, not a weight of goods.</summary>
        public static void Train(World world, BusService.Line line, BusService.Run run, InspectView view)
        {
            Heading(view);
            CarShuttleSystem system = CarShuttleSystem.Of(world);
            ShuttleLine lorries = system?.Shuttles.Find(line.Number);
            int places = system?.TrainOf(line.TypeOf(run))?.Places ?? 0, on = lorries != null && lorries.Beyond == 0 ? 1 : 0;
            ShuttleRun aboard = lorries?.FindRun(line.Runs.IndexOf(run));
            view.Row(IconKind.Freight, RollingRoadFacts.Train(aboard, places, on),
                // TRANSLATORS: A row in the vehicle inspector, for a train that carries lorries with their drivers.
                With(Translations.T("One lorry on each wagon; it runs between its terminal in town and the railway out of the map"), Aboard(system, aboard)));
            DangerousLoadCard.Lorries(world, aboard, view);
        }

        // The real lorries that wait at an end or drive there, and those aboard a train, where the calendar is fast (#1694).
        static string Waiting(CarShuttleSystem system, ShuttleTerminal end)
        {
            int drawn = 0, real = 0;
            long kg = 0;
            foreach (ShuttleArrival a in end.Waiting) Count(system, a.Ticket, a.Count, ref drawn, ref real, ref kg);
            return RollingRoadFacts.DrawnFor(drawn, real, kg);
        }

        static string Aboard(CarShuttleSystem system, ShuttleRun run)
        {
            if (system == null || run == null) return null;
            int drawn = 0, real = 0;
            long kg = 0;
            foreach (ShuttleLoad t in run.Tickets) Count(system, t.Ticket, t.Count, ref drawn, ref real, ref kg);
            return RollingRoadFacts.DrawnFor(drawn, real, kg);
        }

        static void Count(CarShuttleSystem system, long ticket, int count, ref int drawn, ref int real, ref long kg)
        {
            (int lorries, long goods) = system.Journeys.Real(ticket, count);
            drawn += count;
            real += lorries;
            kg += goods;
        }

        static string With(string text, string more) => more == null ? text : text + "\n" + more;

        static void Heading(InspectView view) =>
            // TRANSLATORS: Heading on the card of a railway terminal, and of a train: trains that carry whole lorries with their drivers.
            view.Section(IconKind.Freight, Translations.T("Rolling road"));
    }
}
