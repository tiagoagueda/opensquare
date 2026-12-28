using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>What the card says of the sorting of wagons (#1364): how many a day, and the switch.</summary>
    public sealed partial class FreightTerminalInspector
    {
        /// <summary>Whether the player has the switch: once goods go from siding to siding by a yard too (#1364, steps 5 and 6).</summary>
        internal static readonly bool SortingSwitch = false;

        /// <summary>How many wagons a day it sorts; null where none are, and while the player does not have the switch.</summary>
        static VisualElement SortedTile(TerminalModel work)
        {
            int wagons = SortingSwitch && work.Sorts ? work.Figures(FreightTrackRules.Current, 0f, 0f).WagonsSortedPerDay : 0;
            if (wagons <= 0) return null;
            // TRANSLATORS: On the card of a railway yard where wagons are sorted into new trains. {0} is how many wagons a day its tracks are enough for.
            return Shown(FreightGlyphs.Of(FreightTrackRole.Bowl), IconKind.Freight, Translations.N(wagons, "Sorts up to {0} wagon a day", "Sorts up to {0} wagons a day"), false);
        }

        /// <summary>A sorting yard has no trains of its own: only what it sorts.</summary>
        static void FillYard(TerminalModel work, InspectView view)
        {
            if (!(SortedTile(work) is VisualElement sorted)) return;
            var row = Ui.Box("os-dock-option-row");
            row.Add(sorted);
            view.Add(row);
        }

        /// <summary>The wagons that stand there now, a tile for each place they go to next, as many as are drawn on its tracks (<see cref="YardWagons"/>).</summary>
        static void FillStanding(EntityManager em, BusService buses, TerminalModel work, InspectView view)
        {
            if (!work.Sorts || buses?.FreightBook == null) return;
            List<(long next, int wagons)> places = YardWagons.ByPlace(buses.FreightBook.BlocksAt(work.Key), buses.FreightPace);
            if (places.Count == 0) return;
            // TRANSLATORS: Heading on the card of a railway yard where wagons are sorted: the wagons that stand there now, for each place they go to.
            view.Section(IconKind.Freight, Translations.T("Wagons there"));
            var row = Ui.Box("os-dock-option-row");
            foreach ((long next, int wagons) in places)
            {
                Entity terminal = FreightQueries.TerminalByKey(em, next);
                bool inTown = terminal != Entity.Null;
                // TRANSLATORS: On the card of a railway yard, on mouse-over of the wagons that wait there for a train. {0} is how many; {1} is the name of the goods terminal they go to.
                string text = inTown ? Translations.N(wagons, "{0} wagon for {1}", "{0} wagons for {1}", wagons, FreightQueries.NameOf(em.GetComponentData<FreightTerminal>(terminal)))
                    // TRANSLATORS: On the card of a railway yard, on mouse-over of the wagons that wait there for a train out of the map. {0} is how many.
                    : Translations.N(wagons, "{0} wagon for beyond the map", "{0} wagons for beyond the map");
                row.Add(Shown(null, inTown ? IconKind.Freight : IconKind.Export, text, false));
            }

            view.Add(row);
        }

        /// <summary>A switch: whether wagons are sorted there; null where its tracks cannot, and while the player does not have it.</summary>
        static VisualElement SortingRow(TerminalModel model)
        {
            if (!SortingSwitch || (!model.CanSort && !model.Sorts)) return null;
            int number = model.Number;
            bool sorts = !model.Sorts;
            VisualElement row = Ui.Box("os-dock-option-row", "os-dock-option-row-next");
            // TRANSLATORS: Tooltip of a switch on the card of a railway yard: whether single wagons are taken out of trains there and put into others.
            string text = Translations.T("Sorts wagons into new trains");
            if (!model.CanSort) text += "\n" + Translations.T(TerminalModel.NoSorting);
            row.Add(FreightYardInspector.Tile(GlyphIcon(FreightGlyphs.Of(FreightTrackRole.Bowl), IconKind.Freight, !model.CanSort), null, text, model.Sorts,
                () => CommandQueue.Enqueue(new SetWagonSortingCommand(number, sorts))));
            return row;
        }
    }
}
