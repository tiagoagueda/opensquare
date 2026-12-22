using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>The <c>cablecar</c> console command: cable cars (see docs/COMMANDS.md and docs/TRANSIT.md, "Cable cars").</summary>
    static class CableCarConsoleCommands
    {
        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "cablecar",
                Usage = "[gondola | tricable | chairlift | chairlift.detachable | tbar | carpet <x1> <z1> <x2> <z2> [<x3> <z3>...] | remove <number>]",
                // TRANSLATORS: the cablecar console command's help, in the console's list of commands; keep ~x z as it is.
                Help = "Lists the cable cars and ski lifts, builds one through stations at the points given (in order; a point written ~x z is a bend: a tower that turns the line, or an angle station without passengers), or takes one down.",
                Run = Run,
            });
        }

        static EntityManager Em => World.DefaultGameObjectInjectionWorld.EntityManager;

        static string Run(string[] args)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return Translations.T("No city is open.");
            }

            string word = args.Length > 0 ? args[0].ToLowerInvariant() : null;
            switch (word)
            {
                case null:
                case "list":
                    return List();
                case "run":
                case "run-snow":
                {
                    // A ski run (#426) from its top to its foot, with snowmaking for run-snow.
                    if (args.Length < 5 || (args.Length - 1) % 2 != 0)
                    {
                        return Translations.T("Use: cablecar run|run-snow <x1> <z1> <x2> <z2> [<x3> <z3>...], from the top down.");
                    }

                    var points = new List<float3>();
                    for (int i = 1; i + 1 < args.Length; i += 2)
                    {
                        if (!float.TryParse(args[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                            || !float.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
                        {
                            // TRANSLATORS: Console output in the cable car console commands. {0} is the args
                            return Translations.T("'{0}' is not a number.", args[i] + " " + args[i + 1]);
                        }

                        points.Add(new float3(x, 0f, z));
                    }

                    bool snow = word == "run-snow";
                    string why = SkiRunEditor.Check(Em, points, snow, Core.GameSession.IsScenarioEditor, out SkiRuns.Plan plan);
                    if (why != null)
                    {
                        return Translations.T(why);
                    }

                    CommandQueue.Enqueue(new AddSkiRunCommand(points, snow));
                    // TRANSLATORS: Console output in the cable car console commands. {0} is the t; {1} is the length metres; {2} is the drop metres; {3} is an amount of money
                    return Translations.T("Laying a {0}: {1:0} m long, {2:0} m drop, for {3}.", Translations.T(SkiRuns.Name(plan.Grade)), plan.LengthMetres, plan.DropMetres,
                        MunicipalBudget.Money(plan.BuildCents));
                }

                case "remove-run":
                    if (args.Length != 2 || !int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int run) || SkiRunEditor.FindRun(Em, run) == Entity.Null)
                    {
                        return Translations.T("Use: cablecar remove-run <number> (a ski run's).");
                    }

                    CommandQueue.Enqueue(new RemoveSkiRunCommand(run));
                    // TRANSLATORS: Console output in the cable car console commands. {0} is the run
                    return Translations.T("Removing ski run {0}.", run);
                case "remove":
                    if (args.Length != 2 || !int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int number))
                    {
                        return Translations.T("Use: cablecar remove <number>.");
                    }

                    if (RopewayEditor.FindLine(Em, number) == Entity.Null)
                    {
                        // TRANSLATORS: Console output in the cable car console commands. {0} is the number
                        return Translations.T("There is no cable car {0}.", number);
                    }

                    CommandQueue.Enqueue(new RemoveCableCarLineCommand(number));
                    // TRANSLATORS: Console output in the cable car console commands. {0} is the number
                    return Translations.T("Taking down cable car {0}.", number);
                default:
                {
                    // A type by its id or short word: gondola, tricable, and the ski lifts chairlift, tbar, carpet... (#426).
                    RopewayType type = RopewayCatalog.Type(word) ?? RopewayCatalog.Type("cable." + word) ?? RopewayCatalog.Type("ski." + word);
                    if (type == null)
                    {
                        return Translations.T("Use: cablecar, cablecar gondola|tricable|chairlift|tbar|carpet <x1> <z1> <x2> <z2> [<x3> <z3>...] or cablecar remove <number>.");
                    }

                    if (args.Length < 5 || (args.Length - 1) % 2 != 0)
                    {
                        return Translations.T("Use: cablecar gondola|tricable <x1> <z1> <x2> <z2> [<x3> <z3>...].");
                    }

                    var stations = new List<float3>();
                    var bends = new List<bool>();
                    for (int i = 1; i + 1 < args.Length; i += 2)
                    {
                        // ~x z: a bend, not a station (#1144).
                        bool bend = args[i].StartsWith("~", System.StringComparison.Ordinal);
                        if (!float.TryParse(bend ? args[i].Substring(1) : args[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                            || !float.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
                        {
                            // TRANSLATORS: Console output in the cable car console commands. {0} is the args
                            return Translations.T("'{0}' is not a number.", args[i] + " " + args[i + 1]);
                        }

                        stations.Add(new float3(x, 0f, z));
                        bends.Add(bend);
                    }

                    var isStation = bends.ConvertAll(b => !b);
                    string check = RopewayEditor.Check(Em, type, stations, isStation, Core.GameSession.IsScenarioEditor, out RopewayLayout layout);
                    if (check != null)
                    {
                        return Translations.T(check);
                    }

                    CommandQueue.Enqueue(new AddCableCarLineCommand(type.Id, stations, bends, Core.GameSession.IsScenarioEditor));
                    // TRANSLATORS: Console output in the cable car console commands. {0} is the t; {1} is the rope metres; {2} is the towers; {3} is the capacity per hour; {4} is an amount of money
                    return Translations.T("Building a {0}: {1:0} m of rope, {2} towers, {3} people an hour each way, for {4}.",
                        Translations.T(type.Name), layout.RopeMetres, layout.Towers, type.CapacityPerHour, MunicipalBudget.Money(layout.BuildCents(type)));
                }
            }
        }

        static string List()
        {
            var sb = new StringBuilder();
            foreach ((Entity e, CableCarLine line) in RopewayEditor.Lines(Em))
            {
                RopewayType type = RopewayCatalog.Type(line.TypeId);
                if (type == null)
                {
                    continue;
                }

                RopewayLayout built = RopewayLayout.Of(RopewayEditor.Supports(Em, e));
                // TRANSLATORS: Console output in the cable car console commands. {0} is the number; {1} is the t; {2} is the stations; {3} is the rope metres; {4} is the towers; {5} is the riders this month; {6} is the riders last month; {7} is an amount of money
                sb.Append(Translations.T("Cable car {0}, {1}: {2} stations, {3:0} m, {4} towers; {5} riders this month ({6} last month), fares {7} this month.",
                    line.Number, Translations.T(type.Name), built.Stations, built.RopeMetres, built.Towers, line.RidersThisMonth, line.RidersLastMonth,
                    MunicipalBudget.Money(line.FaresThisMonthCents)));
                if (type.IsSkiLift)
                {
                    // TRANSLATORS: Console output in the cable car console commands. {0} is the t; {1} is the t
                    // The run down beside it, and whether it runs now: the wind, and the snow for a lift on it (#426).
                    sb.Append(' ').Append(Translations.T("The run beside it is a {0}; the lift is {1}.",
                        Translations.T(SkiRuns.Name(SkiRuns.BesideLift(built, Core.Terrain.MapSession.GroundHeight))), Translations.T(RopewayOperation.Describe(RopewaySystem.StatusNow(Em, type, e)))));
                }

                sb.Append('\n');
            }

            foreach ((Entity _, SkiRun run) in SkiRunEditor.Runs(Em))
            {
                // TRANSLATORS: Console output in the cable car console commands. {0} is the number; {1} is the t; {2} is the length metres
                sb.Append(Translations.T("Ski run {0}: a {1}, {2:0} m.", run.Number, Translations.T(SkiRuns.Name((PisteGrade)run.Grade)), run.LengthMetres));
                // TRANSLATORS: Console output in the cable car console commands. Short text: keep the translation short too
                if (run.Snowmaking) sb.Append(' ').Append(Translations.T("With snowmaking."));
                sb.Append('\n');
            }

            return sb.Length == 0 ? Translations.T("No cable cars yet.") : sb.ToString().TrimEnd();
        }
    }
}
