using System.Collections.Generic;
using OpenSquare.Core.Economy;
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
    /// The dangerous goods aboard a train or a lorry (#1363) on its card: the placards it carries, with the goods, their weight
    /// and what their class is on mouse-over. Nothing for other loads.
    /// </summary>
    static class DangerousLoadCard
    {
        static readonly List<(string id, long kg)> s_Load = new List<(string, long)>();

        static IReadOnlyList<GoodDef> Goods => EconomySession.Catalog?.Goods;

        /// <summary>The goods train of a line.</summary>
        public static void Train(World world, BusService.Line line, BusService.Run run, InspectView view)
        {
            s_Load.Clear();
            TransportSystem.Of(world)?.Buses?.FreightAboard(line, run, s_Load);
            Show(view);
        }

        /// <summary>The lorries aboard a train of a rolling road.</summary>
        public static void Lorries(World world, ShuttleRun run, InspectView view)
        {
            s_Load.Clear();
            CarShuttleJourneys journeys = CarShuttleSystem.Of(world)?.Journeys;
            if (run == null || journeys == null) return;
            foreach (ShuttleLoad t in run.Tickets)
            {
                if (journeys.Journeys.TryGetValue(t.Ticket, out ShuttleJourney j)) Add(j);
            }

            Show(view);
        }

        /// <summary>A lorry on its way to or from a train that carries lorries: no delivery of its own meanwhile. False when it is none.</summary>
        public static bool Riding(World world, int agent, InspectView view)
        {
            CarShuttleJourneys journeys = CarShuttleSystem.Of(world)?.Journeys;
            if (journeys == null) return false;
            foreach (ShuttleJourney j in journeys.Journeys.Values)
            {
                if (j.Agent != agent || j.Rider != ShuttleRider.Lorry) continue;
                s_Load.Clear();
                Add(j);
                Show(view);
                return true;
            }

            return false;
        }

        /// <summary>One delivery's goods.</summary>
        public static void Delivery(GoodDef good, long kg, InspectView view)
        {
            if (good == null) return;
            s_Load.Clear();
            s_Load.Add((good.Id, kg));
            Show(view);
        }

        // What the lorry has aboard, as it was loaded and is saved (#1695).
        static void Add(ShuttleJourney j)
        {
            if (j.Rider == ShuttleRider.Lorry && j.Good != null && j.LoadKg > 0) s_Load.Add((j.Good.Id, j.LoadKg));
        }

        static void Show(InspectView view)
        {
            VisualElement tiles = Tiles(HazardFacts.Dangerous(s_Load, Goods));
            if (tiles != null) view.Add(tiles);
        }

        /// <summary>A placard for each class of each good, with the good on mouse-over; null for no goods.</summary>
        public static VisualElement Tiles(List<(GoodDef good, long kg)> dangerous)
        {
            if (dangerous.Count == 0) return null;
            VisualElement row = Ui.Box("os-dock-option-row");
            foreach ((GoodDef good, long kg) in dangerous)
            {
                foreach (UnClass c in HazardFacts.In(good.UnClasses)) row.Add(FreightTerminalInspector.Shown(FreightGlyphs.Of(c), IconKind.Warning, HazardFacts.Load(good, kg), false));
            }

            return row;
        }
    }
}
