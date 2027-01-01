using System.Text;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.UI
{
    /// <summary>
    /// The <c>shuttle</c> console command (#1197; docs/COMMANDS.md, docs/TRANSIT.md "Car shuttles"):
    /// the car-shuttle lines, their places, the vehicles queueing at each end and aboard, their totals, and the journeys under way.
    /// </summary>
    static class ShuttleConsoleCommands
    {
        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "shuttle",
                Usage = "",
                Help = "Lists the car shuttles (rail lines whose trains carry road vehicles) and the rolling roads (lorries on freight trains out of the map): places a train, vehicles queueing at each terminal and aboard, and those carried.",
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
                return Translations.T("No car shuttles: open a rail line between two car-shuttle terminals with a train that carries road vehicles (the Channel Tunnel's shuttles).");
            }

            var sb = new StringBuilder();
            foreach (ShuttleLine l in system.Shuttles.Lines)
            {
                if (system.IsRollingRoad(l.Number))
                {
                    sb.Append(RollingRoadFacts.Line(l, system.RollingRoadClosed(l.Number))).Append('\n');
                    sb.Append("  ").Append(RollingRoadFacts.Choices(l));
                    if (RollingRoadFacts.NobodyQueues(l) is string why) sb.Append(". ").Append(why);
                    sb.Append('\n');
                    continue;
                }

                int places = l.Train?.Places ?? 0;
                int aboard = 0;
                foreach (ShuttleRun r in l.Runs) aboard += r.Aboard;
                // TRANSLATORS: one line of the shuttle console command: {0} the rail line's number, {1} vehicle places a train, {2} and {3} vehicles queueing at its first and far terminal, {4} vehicles aboard its trains, {5} driven on, {6} driven off at the far end, {7} left behind when a train or the line stopped. {8} is " (not running now)" or nothing.
                sb.Append(Translations.T("Line {0}: {1} places a train; queueing {2} and {3}; aboard {4}; driven on {5}, off {6}, left behind {7}{8}",
                    l.Number, places, l.Ends[0].Vehicles, l.Ends[1].Vehicles, aboard, l.Boarded, l.DrivenOff, l.Stranded,
                    // TRANSLATORS: added to a line of the shuttle console command when the shuttle does not run now; starts with a space.
                    l.Running ? string.Empty : Translations.T(" (not running now)")));
                // Which ends are terminals (#1197): an ordinary station at an end takes nobody.
                if (!l.Ends[0].IsTerminal || !l.Ends[1].IsTerminal)
                {
                    // TRANSLATORS: added to a line of the shuttle console command when one end of the car shuttle is an ordinary station, so its trains run empty; starts with a space.
                    sb.Append(Translations.T(" (an end is not a car-shuttle terminal: nobody boards)"));
                }
                else if (l.Beyond >= 0)
                {
                    // TRANSLATORS: added to a line of the shuttle console command when one end of the car shuttle is beyond the map edge; starts with a space.
                    sb.Append(Translations.T(" (to beyond the map)"));
                }

                sb.Append('\n');
            }

            CarShuttleJourneys j = system.Journeys;
            // TRANSLATORS: last line of the shuttle console command: journeys with car shuttles under way, {0} people's car trips, {1} lorries, {2} coaches (driving to a terminal, queueing, aboard or driving on).
            sb.Append(Translations.T("Under way: {0} car trips, {1} lorries, {2} coaches",
                j.CountOf(ShuttleRider.Trip), j.CountOf(ShuttleRider.Lorry), j.CountOf(ShuttleRider.Coach))).Append('\n');

            return sb.ToString().TrimEnd();
        }
    }
}
