using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Simulation.Transport;

namespace OpenSquare.UI
{
    /// <summary>
    /// The airport tool's offer to level the ground (issue #1429; docs/AVIATION.md "Gradients"): an option of the submenu,
    /// on by default, that only acts where the ground's slopes refuse what is drawn; the earthworks show in the quote
    /// before the click. Off, the refusal says what levelling would cost.
    /// </summary>
    public static partial class PathToolsHud
    {
        static bool s_LevelGround = true;

        static void AirportGradingOption(string group) =>
            // TRANSLATORS: Tooltip of an option in the airport tool's submenu; the parts are runways, taxiways and stands
            WorksOption(group, "airport", 405, "transport.airport.option.level", "Level ground too steep for an airport's parts, priced as earthworks: click to turn it on or off",
                IconKind.Mountain, LevelName, () => s_LevelGround = !s_LevelGround);

        static string LevelName()
        {
            // TRANSLATORS: An option of the airport tool's submenu is on: steep ground is levelled. Short text: keep the translation short too
            if (s_LevelGround) return Translations.T("levelled");
            // TRANSLATORS: An option of the airport tool's submenu is off: the ground is left as it is. Short text: keep the translation short too
            return Translations.T("as it is");
        }

        /// <summary>A refusal, and where levelling the ground would take it away while the option is off, what that costs (<paramref name="ask"/> checks again with levelling).</summary>
        static string WithLevelOffer(string reason, Func<(string reason, AirportEditor.Levelling levelling)> ask)
        {
            if (s_LevelGround || !AirportGradients.LevellingHelps(reason)) return reason;
            (string still, AirportEditor.Levelling levelling) = ask();
            if (still != null || levelling == null) return reason;
            // TRANSLATORS: Follows a refusal of the airport tool ("The ground is too steep for a taxiway here."). {0} is an amount of money
            return Translations.T(reason) + " " + Translations.T("Levelling it would cost {0}: turn it on in the submenu.", Money(levelling.Cents));
        }

        /// <summary>What a quote adds: the earthworks, else the first gradient that is over its preferred value.</summary>
        static string GradingQuote(AirportEditor.Levelling levelling, IEnumerable<AirportFinding> gradients)
        {
            // TRANSLATORS: Follows the price of an airport or one of its parts in the airport tool's hint. {0} is an amount of money
            if (levelling != null) return " " + Translations.T("Levelling the ground: {0} more.", Money(levelling.Cents));
            foreach (AirportFinding f in gradients ?? Enumerable.Empty<AirportFinding>())
            {
                if (f.Level == FindingLevel.Warn) return " " + Translations.T(f.Message, f.Args);
            }

            return string.Empty;
        }
    }
}
