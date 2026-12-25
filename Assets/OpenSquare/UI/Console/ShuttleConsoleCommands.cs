using System.Globalization;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Economy;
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
                Usage = "[fare <line> <car | coach | lorry> <fare> [<peak fare>] | fare <line> default | own <terminal | tunnel> <x> <z> <operator | none>]",
                Help = "Lists the car shuttles (rail lines whose trains carry road vehicles) and the rolling roads (lorries on freight trains out of the map): places a train, vehicles queueing at each terminal and aboard, those carried and the fares; or sets a line's fares, or hands the terminal or railway tunnel at a point to a company.",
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

            if (args.Length > 0 && args[0].ToLowerInvariant() == "own") return Own(args);
            if (args.Length > 0) return Fare(system, args);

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
                ShuttleFares f = system.Shuttles.FaresOf(l);
                // TRANSLATORS: under a line of the shuttle console command, its fares a vehicle, all amounts of money: {0} a car, {1} a coach, {2} a lorry on ordinary days; {3}, {4} and {5} the same in the peak season. Starts with two spaces.
                sb.Append(Translations.T("  Fares: car {0}, coach {1}, lorry {2}; in the peak season {3}, {4}, {5}", MunicipalBudget.Money(f.Car), MunicipalBudget.Money(f.Coach),
                    MunicipalBudget.Money(f.Lorry), MunicipalBudget.Money(f.PeakCar), MunicipalBudget.Money(f.PeakCoach), MunicipalBudget.Money(f.PeakLorry))).Append('\n');
            }

            CarShuttleJourneys j = system.Journeys;
            // TRANSLATORS: last line of the shuttle console command: journeys with car shuttles under way, {0} people's car trips, {1} lorries, {2} coaches (driving to a terminal, queueing, aboard or driving on).
            sb.Append(Translations.T("Under way: {0} car trips, {1} lorries, {2} coaches",
                j.CountOf(ShuttleRider.Trip), j.CountOf(ShuttleRider.Lorry), j.CountOf(ShuttleRider.Coach))).Append('\n');

            ShuttleMonth year = system.Records.Year();
            // TRANSLATORS: in the shuttle console command's answer: real vehicles that took the car shuttles in the last twelve months: {0} cars, {1} coaches, {2} lorries.
            sb.Append(Translations.T("Last twelve months: {0} cars, {1} coaches, {2} lorries", year.Cars, year.Coaches, year.Lorries)).Append('\n');
            // TRANSLATORS: in the shuttle console command's answer: {0} trains left a terminal on time, of {1} due, in the last twelve months; {2} is the longest average wait of any of those months, in minutes.
            sb.Append(Translations.T("Trains on time: {0} of {1}; longest average wait of a month: {2} min", year.TrainsOnTime, year.TrainsDue, system.Records.LongestWaitMinutes())).Append('\n');
            Crossing(system, sb);
            return sb.ToString().TrimEnd();
        }

        // The through traffic over the crossing (#1414), when the rules have any: this month's and last month's vehicles, by kind.
        static void Crossing(CarShuttleSystem system, StringBuilder sb)
        {
            CrossingDemandRules rules = system.Shuttles.Rules.Crossing;
            if (rules == null || !rules.Any) return;
            // TRANSLATORS: in the shuttle console command's answer: vehicles of the through traffic on their way (driving to a terminal, queueing, aboard or driving on); each stands for {1} real ones.
            sb.Append(Translations.T("Through traffic: {0} on their way, each for {1} vehicles", system.Journeys.CountOf(ShuttleRider.Crossing), system.TimeScale)).Append('\n');
            // TRANSLATORS: heading in the shuttle console command's answer, over the numbers of vehicles that crossed.
            Month(sb, Translations.T("This month"), system.Crossings.ThisMonth);
            // TRANSLATORS: heading in the shuttle console command's answer, over the numbers of vehicles that crossed.
            Month(sb, Translations.T("Last month"), system.Crossings.LastMonth);
        }

        static void Month(StringBuilder sb, string title, CrossingCounts c)
        {
            const ShuttleVehicle car = ShuttleVehicle.Car, coach = ShuttleVehicle.Coach, lorry = ShuttleVehicle.Lorry;
            sb.Append(title).Append('\n');
            // TRANSLATORS: in the shuttle console command's answer, under "This month": vehicles that crossed by car shuttle: {0} cars, {1} coaches, {2} lorries. Starts with two spaces.
            sb.Append(Translations.T("  By shuttle: {0} cars, {1} coaches, {2} lorries", c.Shuttle(car), c.Shuttle(coach), c.Shuttle(lorry))).Append('\n');
            // TRANSLATORS: in the shuttle console command's answer, under "This month": vehicles that crossed by ferry: {0} cars, {1} coaches, {2} lorries. Starts with two spaces.
            sb.Append(Translations.T("  By ferry: {0} cars, {1} coaches, {2} lorries", c.Ferry(car), c.Ferry(coach), c.Ferry(lorry))).Append('\n');
            // TRANSLATORS: in the shuttle console command's answer, under "This month": vehicles that wanted to cross but did not travel: {0} cars, {1} coaches, {2} lorries. Starts with two spaces.
            sb.Append(Translations.T("  Stayed at home: {0} cars, {1} coaches, {2} lorries", c.Home(car), c.Home(coach), c.Home(lorry))).Append('\n');
            // TRANSLATORS: in the shuttle console command's answer, under "This month": vehicles that found the shuttle terminal full or closed and went by ferry instead: {0} cars, {1} coaches, {2} lorries. Starts with two spaces.
            sb.Append(Translations.T("  Turned away at the terminal: {0} cars, {1} coaches, {2} lorries", c.TurnedAway(car), c.TurnedAway(coach), c.TurnedAway(lorry))).Append('\n');
        }

        // shuttle fare <line> <kind> <fare> [<peak fare>] | default: one fare for the whole year, or one for ordinary days and one for the peak season.
        static string Fare(CarShuttleSystem system, string[] args)
        {
            string usage = Translations.T("Use: shuttle fare <line> <car|coach|lorry> <fare> [<peak fare>], or shuttle fare <line> default.");
            if (args[0].ToLowerInvariant() != "fare" || args.Length < 3 || !int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int number)) return usage;
            ShuttleLine line = system.Shuttles.Find(number);
            if (line == null) return Translations.T("That line is no car shuttle.");
            if (args.Length == 3 && args[2].ToLowerInvariant() == "default")
            {
                CommandQueue.Enqueue(new SetShuttleFaresCommand(number));
                // TRANSLATORS: Console output of the shuttle command. {0} is a rail line's number.
                return Translations.T("Line {0} goes back to the rules' fares.", number);
            }

            ShuttleVehicle kind = ShuttlePlaces.Parse(args[2].ToLowerInvariant());
            if (kind == ShuttleVehicle.None || args.Length < 4 || args.Length > 5 || !TryCents(args[3], out long cents)) return usage;
            long peak = cents;
            if (args.Length == 5 && !TryCents(args[4], out peak)) return usage;
            CommandQueue.Enqueue(new SetShuttleFaresCommand(number, system.Shuttles.FaresOf(line).With(kind, false, cents).With(kind, true, peak)));
            // TRANSLATORS: Console output of the shuttle command. {0} is a rail line's number, {1} and {2} amounts of money: a vehicle's fare on ordinary days and in the peak season.
            return Translations.T("Line {0}: {1} a vehicle, {2} in the peak season.", number, MunicipalBudget.Money(cents), MunicipalBudget.Money(peak));
        }

        // shuttle own <terminal | tunnel> <x> <z> <operator | none>
        static string Own(string[] args)
        {
            string what = args.Length == 5 ? args[1].ToLowerInvariant() : null;
            if ((what != "terminal" && what != "tunnel") ||
                !float.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) || !float.TryParse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
            {
                return Translations.T("Use: shuttle own <terminal|tunnel> <x> <z> <operator|none>.");
            }

            string id = args[4].ToLowerInvariant() == "none" ? null : args[4];
            CommandQueue.Enqueue(new SetInfrastructureOwnerCommand(new Unity.Mathematics.float3(x, 0f, z), what == "tunnel", id));
            // TRANSLATORS: Console output of the shuttle command: a terminal or a tunnel at a point is being handed over
            return Translations.T("Handing it over.");
        }

        static bool TryCents(string text, out long cents)
        {
            cents = 0;
            if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal amount) || amount > ShuttleFares.MaxCents / 100) return false;
            cents = (long)decimal.Round(amount * 100);
            return true;
        }
    }
}
