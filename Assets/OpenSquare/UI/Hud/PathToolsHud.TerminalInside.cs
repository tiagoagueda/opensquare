using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Presentation.Transport;

namespace OpenSquare.UI
{
    /// <summary>The submenu's switch of the terminals' inside view (issue #1450; <see cref="TerminalView"/>).</summary>
    public static partial class PathToolsHud
    {
        static void InsideOption(string group) =>
            WorksOption(group, "airport", 416, "transport.airport.option.inside", "Shows the inside of the terminals up to one floor, with their processors and passengers: click for the next floor",
                IconKind.Eye, () => TerminalView.Floors == 0
                    // TRANSLATORS: In the airport tool's submenu: the view of the terminals' inside is off. Short text: keep the translation short too
                    ? Translations.T("off")
                    : TerminalView.Floors + " / " + TerminalBlocks.MaxFloors,
                () => TerminalView.Floors = (TerminalView.Floors + 1) % (TerminalBlocks.MaxFloors + 1), () => TerminalView.Floors > 0);
    }
}
