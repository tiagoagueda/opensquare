using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;

namespace OpenSquare.UI
{
    /// <summary>What the cards and the <c>freight sidings</c> console command say of a firm's own railway siding (#1363), Unity-free so it can be tested. The texts are translated already; names given in English.</summary>
    public static class FirmSidingFacts
    {
        /// <summary>Whose siding it is, and why it is closed.</summary>
        /// <param name="industry">What the firm in the building is; null when there is none.</param>
        /// <param name="building">Its building stands.</param>
        /// <param name="open">The firm there has goods.</param>
        public static string Whose(string industry, bool building, bool open) =>
            // TRANSLATORS: On the card of a firm's own railway siding whose building was pulled down.
            !building ? Translations.T("Closed: its building is gone. It opens for the firm of the next building on this land.")
            // TRANSLATORS: On the card of a firm's own railway siding. The building it belongs to is empty.
            : industry == null ? Translations.T("Closed: no firm is in its building. It opens for the next one there.")
            // TRANSLATORS: On the card of a firm's own railway siding. {0} is what the firm is, such as "Steelworks".
            : open ? Translations.T("The own siding of: {0}", Translations.T(industry))
            // TRANSLATORS: On the card of a firm's own railway siding. {0} is what the firm is, such as "Hairdresser".
            : Translations.T("Closed: the firm in its building has no goods ({0}). It opens for the next one that has.", Translations.T(industry));

        public static string Upkeep(bool open) => open
            // TRANSLATORS: On the card of a firm's own railway siding: who pays for it.
            ? Translations.T("The firm pays its upkeep and its workers")
            // TRANSLATORS: On the card of a firm's own railway siding that is closed: who pays for it.
            : Translations.T("The city pays its upkeep until a firm with goods is there");

        /// <summary>What a tonne costs to load or unload there, and at a public terminal.</summary>
        public static string Handling(long cents, long elsewhereCents)
        {
            // Never dearer than a terminal: only what is saved is taken off there.
            if (elsewhereCents > 0 && cents > elsewhereCents) cents = elsewhereCents;
            // TRANSLATORS: On the card of a firm's own railway siding: loading or unloading goods. {0} is money.
            string text = Translations.T("Handling: {0} a tonne, and no lorry", MunicipalBudget.Money(cents));
            // TRANSLATORS: On the card of a firm's own railway siding, under what loading a tonne costs there. {0} is money.
            return elsewhereCents > cents ? text + "\n" + Translations.T("At a goods terminal: {0}", MunicipalBudget.Money(elsewhereCents)) : text;
        }

        /// <summary>The firm's goods that it takes, and those it does not, which go by lorry.</summary>
        public static string Goods(IReadOnlyList<string> taken, IReadOnlyList<string> not)
        {
            string List(IReadOnlyList<string> names) => string.Join(", ", names.Select(n => Translations.T(n)));
            string text = taken.Count == 0
                // TRANSLATORS: On the card of a firm's own railway siding: its loading places are for other goods than the firm's.
                ? Translations.T("It takes none of the firm's goods: draw a loading place for them")
                // TRANSLATORS: On the card of a firm's own railway siding. {0} is a list of the firm's goods that go by train there.
                : Translations.T("Takes: {0}", List(taken));
            // TRANSLATORS: On the card of a firm's own railway siding. {0} is a list of the firm's goods that no loading place there can handle.
            return not.Count == 0 ? text : text + "\n" + Translations.T("Not taken here: {0}", List(not));
        }

        /// <summary>The row on the card of the building and of its firm.</summary>
        public static string Has(bool open) => open
            // TRANSLATORS: A row on the card of a firm or its building. Short text: keep the translation short too
            ? Translations.T("Own railway siding")
            // TRANSLATORS: A row on the card of a firm or its building. Short text: keep the translation short too
            : Translations.T("Own railway siding, closed");

        /// <param name="missing">What it still needs, English; null when it is open.</param>
        public static string HasTip(string missing)
        {
            // TRANSLATORS: Mouse-over of the row that says a firm has a railway siding.
            string look = Translations.T("Click to look at the siding.");
            return missing == null ? look : Translations.T(missing) + "\n" + look;
        }

        /// <summary>A line of the console's list.</summary>
        public static string Line(int number, string industry, bool building, bool open, string missing)
        {
            string text = number + ": " + Whose(industry, building, open);
            if (open && missing != null) text += " · " + Translations.T(missing);
            return text + " · " + Upkeep(open);
        }
    }
}
