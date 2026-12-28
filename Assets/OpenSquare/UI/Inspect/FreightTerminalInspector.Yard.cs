using OpenSquare.Commands;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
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
