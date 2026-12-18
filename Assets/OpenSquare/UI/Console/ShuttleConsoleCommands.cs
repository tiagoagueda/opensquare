using System.Text;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.UI
{
    /// <summary>
    /// The <c>shuttle</c> console command (#1197; docs/COMMANDS.md, docs/TRANSIT.md "Car shuttles"):
    /// the car-shuttle lines, their places, the vehicles queueing at each end and aboard, and their totals.
    /// </summary>
    static class ShuttleConsoleCommands
    {
        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "shuttle",
                Usage = "",
                Help = "Lists the car shuttles (rail lines whose trains carry road vehicles): places a train, vehicles queueing at each terminal and aboard, and those carried.",
                Run = Run,
            });
        }

        static string Run(string[] args)
        {
            CarShuttleSystem system = CarShuttleSystem.Of(World.DefaultGameObjectInjectionWorld);
            if (system == null)
            {
                return Translations.T("No city is open.");
            }

            if (system.Shuttles.Lines.Count == 0)
            {
                // TRANSLATORS: console answer of the shuttle command when the city has no car shuttle (a rail line whose trains carry cars or lorries between two terminals).
                return Translations.T("No car shuttles: open a rail line between two stations with a train that carries road vehicles (the Channel Tunnel's shuttles).");
            }

            var sb = new StringBuilder();
            foreach (ShuttleLine l in system.Shuttles.Lines)
            {
                int places = l.Train?.Places ?? 0;
                int aboard = 0;
                foreach (ShuttleRun r in l.Runs) aboard += r.Aboard;
                // TRANSLATORS: one line of the shuttle console command: {0} the rail line's number, {1} vehicle places a train, {2} and {3} vehicles queueing at its first and far terminal, {4} vehicles aboard its trains, {5} driven on, {6} driven off at the far end, {7} left behind when a train or the line stopped. {8} is " (not running now)" or nothing.
                sb.Append(Translations.T("Line {0}: {1} places a train; queueing {2} and {3}; aboard {4}; driven on {5}, off {6}, left behind {7}{8}",
                    l.Number, places, l.Ends[0].Vehicles, l.Ends[1].Vehicles, aboard, l.Boarded, l.DrivenOff, l.Stranded,
                    // TRANSLATORS: added to a line of the shuttle console command when the shuttle does not run now; starts with a space.
                    l.Running ? string.Empty : Translations.T(" (not running now)"))).Append('\n');
            }

            return sb.ToString().TrimEnd();
        }
    }
}
