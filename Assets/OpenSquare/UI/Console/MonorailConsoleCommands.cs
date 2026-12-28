using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>The <c>monorail</c> console command: monorails (see docs/COMMANDS.md and docs/TRANSIT.md, "Monorails").</summary>
    static class MonorailConsoleCommands
    {
        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "monorail",
                Usage = "[straddle | suspended <x1> <z1> [via] <x2> <z2>... [tunnel [<depth>|- ...] [stations <depth>|- ...]] [bridge <design> [<piers>]] [with <choices>] | trains <number> <count> | remove <number> | depot <x> <z> <yard x> <yard z> | depot remove <number>]",
                Help = "Lists the monorails and their depots, builds one through stations at the points given (in order; a point after 'via' is a bend, not a station; after 'tunnel' it goes straight on through hills between its stations, or dives as many metres under the ground between them as the numbers say, one for each pair of stations, - for a pair above ground, and after 'stations' puts each station so many metres below ground, 0 as shallow as it can be, - for one above; after 'bridge' and a design's name its bridges are of that design, on piers of the form named after it), sets a line's trains, takes one down, or builds or takes down a depot (its switch at the first point on a line's beam, its yard toward the second).",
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
                case "remove":
                {
                    if (args.Length != 2 || !int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int number))
                    {
                        return Translations.T("Use: monorail remove <number>.");
                    }

                    if (MonorailEditor.FindLine(Em, number) == Entity.Null)
                    {
                        // TRANSLATORS: Console output in the monorail console commands. {0} is the number
                        return Translations.T("There is no monorail {0}.", number);
                    }

                    CommandQueue.Enqueue(new RemoveMonorailLineCommand(number));
                    // TRANSLATORS: Console output in the monorail console commands. {0} is the number
                    return Translations.T("Taking down monorail {0}.", number);
                }

                case "trains":
                {
                    if (args.Length != 3 || !int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int number)
                        || !int.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int trains) || trains < 1)
                    {
                        return Translations.T("Use: monorail trains <number> <count>.");
                    }

                    if (MonorailEditor.FindLine(Em, number) == Entity.Null)
                    {
                        // TRANSLATORS: Console output in the monorail console commands. {0} is the number
                        return Translations.T("There is no monorail {0}.", number);
                    }

                    CommandQueue.Enqueue(new SetMonorailTrainsCommand(number, trains));
                    // TRANSLATORS: Console output in the monorail console commands. {0} is the number; {1} is the trains
                    return Translations.T("Monorail {0} is to run {1} trains (as many as its signalling allows).", number, trains);
                }

                case "straddle":
                case "suspended":
                    return Build("monorail." + word, args);
                case "depot":
                    return Depot(args);   // #1145
                default:
                    return Translations.T("Use: monorail, monorail straddle|suspended <x1> <z1> [via] <x2> <z2>..., monorail trains <number> <count> or monorail remove <number>.");
            }
        }

        static string Build(string typeId, string[] args)
        {
            // The choices for its tunnels stand last (#1763), the design of its bridges before them (#1765).
            if (LineTunnelConsole.Cut(ref args, out LineTunnelWish wish) is string wrong) return wrong;
            if (FunicularConsoleCommands.LineBridgeWords(ref args, out Core.Roads.Bridges.BridgeAsk bridges) is string notOne) return notOne;
            var points = new List<float3>();
            var stations = new List<bool>();
            bool bend = false;
            var depths = new List<float>();
            var stationDepths = new List<float>();
            for (int i = 1; i < args.Length; i++)
            {
                if (string.Equals(args[i], "tunnel", System.StringComparison.OrdinalIgnoreCase))
                {
                    // #1679: the rest are depths, one for each pair of stations; after "stations", one for each station.
                    List<float> into = depths;
                    for (i++; i < args.Length; i++)
                    {
                        if (string.Equals(args[i], "stations", System.StringComparison.OrdinalIgnoreCase)) into = stationDepths;
                        else if (args[i] == "-") into.Add(float.NaN);
                        else if (float.TryParse(args[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float d) && d >= 0f && d <= MonorailTunnels.DeepestDive) into.Add(d);
                        // TRANSLATORS: Console output in the monorail console commands. {0} is what the player typed; {1} is the most metres
                        else return Translations.T("'{0}' is not a depth (0 to {1:0} m, or - for none).", args[i], MonorailTunnels.DeepestDive);
                    }

                    if (depths.Count == 0 && stationDepths.Count == 0) depths.Add(0f);
                    break;
                }

                if (string.Equals(args[i], "via", System.StringComparison.OrdinalIgnoreCase))
                {
                    bend = true;
                    continue;
                }

                if (i + 1 >= args.Length
                    || !float.TryParse(args[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                    || !float.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
                {
                    // TRANSLATORS: Console output in the monorail console commands. {0} is the args
                    return Translations.T("'{0}' is not a point (two numbers).", args[i]);
                }

                points.Add(new float3(x, 0f, z));
                stations.Add(!bend);
                bend = false;
                i++;
            }

            MonorailType type = MonorailCatalog.Type(typeId);
            string check = MonorailEditor.Check(Em, type, points, stations, depths, Core.GameSession.IsScenarioEditor, out MonorailLayout layout, stationDepths, wish, bridges);
            if (check != null)
            {
                return Translations.T(check);
            }

            double cycle = layout.CycleSeconds(type);
            int trains = Monorails.DefaultTrains(type, cycle);
            int headway = Monorails.HeadwaySeconds(cycle, trains);
            CommandQueue.Enqueue(new AddMonorailLineCommand(type.Id, points, stations, depths, 0, Core.GameSession.IsScenarioEditor, stationDepths, wish, bridges));
            // TRANSLATORS: Console output in the monorail console commands. {0} is the t; {1} is the beam metres; {2} is the piers; {3} is the stations; {4} is the trains; {5} is the headway; {6} is the capacity per hour; {7} is a value; {8} is an amount of money
            return Translations.T("Building a {0}: {1:0} m of beam on {2} piers, {3} stations, {4} trains every {5} s ({6} people an hour each way), {7:0} min end to end, for {8}.",
                Translations.T(type.Name), layout.BeamMetres, layout.Piers, layout.Stations, trains, headway,
                Monorails.CapacityPerHour(type, headway), (cycle / 2.0 - MonorailJunctions.TerminusSeconds(type)) / 60.0, MunicipalBudget.Money(layout.BuildCents(type, trains)))
                + (layout.Tunnels == null ? string.Empty
                    // TRANSLATORS: Console output in the monorail console commands, after what the line costs. {0} is metres of tunnel; {1} the most metres below the ground; {2} an amount of money; {3} days
                    : " " + Translations.T("Of that {0:0} m in tunnel, up to {1:0} m deep, for {2}; it opens after {3} days.",
                        layout.Tunnels.Length, layout.Tunnels.Deepest, MunicipalBudget.Money(layout.Tunnels.CostCents + layout.CuttingCents + layout.AccessCents), layout.Tunnels.Days))
                + FunicularConsoleCommands.BridgesText(layout.Bridges);
        }

        // monorail depot <x> <z> <yard x> <yard z> | monorail depot remove <number> (#1145)
        static string Depot(string[] args)
        {
            if (args.Length == 3 && string.Equals(args[1], "remove", System.StringComparison.OrdinalIgnoreCase))
            {
                if (!int.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) || MonorailDepotEditor.FindDepot(Em, number) == Entity.Null)
                {
                    // TRANSLATORS: Console output of the monorail depot command (#1145). {0} is the number the player typed
                    return Translations.T("There is no monorail depot {0}.", args[2]);
                }

                CommandQueue.Enqueue(new RemoveMonorailDepotCommand(number));
                // TRANSLATORS: Console output of the monorail depot command (#1145). {0} is the depot's number
                return Translations.T("Taking down monorail depot {0}.", number);
            }

            var v = new float[4];
            if (args.Length != 5)
            {
                return Translations.T("Use: monorail depot <x> <z> <yard x> <yard z>, or monorail depot remove <number>.");
            }

            for (int i = 0; i < 4; i++)
            {
                if (!float.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]))
                {
                    return Translations.T("Use: monorail depot <x> <z> <yard x> <yard z>, or monorail depot remove <number>.");
                }
            }

            var click = new float3(v[0], 0f, v[1]);
            var yard = new float3(v[2], 0f, v[3]);
            string check = MonorailDepotEditor.Check(Em, null, click, yard, Core.GameSession.IsScenarioEditor, out MonorailDepotLayout layout, out int line);
            if (check != null)
            {
                return Translations.T(check);
            }

            MonorailType type = MonorailCatalog.Type(Em.GetComponentData<MonorailLine>(MonorailEditor.FindLine(Em, line)).TypeId);
            CommandQueue.Enqueue(new AddMonorailDepotCommand(null, click, yard));
            // TRANSLATORS: Console output of the monorail depot command (#1145). {0} is the line's number; {1} the trains it holds; {2} and {3} lengths in metres; {4} the number of piers; {5} an amount of money
            return Translations.T("Building a depot for monorail {0}: {1} trains, a {2:0} m ramp, {3:0} m of beam on {4} piers, for {5}.",
                line, layout.Bays, layout.RampMetres, layout.AccessMetres, layout.Piers, MunicipalBudget.Money(layout.BuildCents(type)));
        }

        static string List()
        {
            var sb = new StringBuilder();
            foreach ((Entity e, MonorailLine line) in MonorailEditor.Lines(Em))
            {
                MonorailType type = MonorailCatalog.Type(line.TypeId);
                if (type == null)
                {
                    continue;
                }

                MonorailLayout built = MonorailEditor.Built(Em, e);
                double cycle = built.CycleSeconds(type);
                int trains = MonorailDepotEditor.InService(Em, line.Number);   // only those its depots have room for (#1145)
                // TRANSLATORS: Console output in the monorail console commands. {0} is the number; {1} is the t; {2} is the stations; {3} is the beam metres; {4} is the trains; {5} is the headway seconds; {6} is the riders this month; {7} is the riders last month; {8} is an amount of money; {9} is an amount of money
                sb.Append(Translations.T("Monorail {0}, {1}: {2} stations, {3:0} m, {4} trains every {5} s; {6} riders this month ({7} last month), fares {8}, running costs {9} this month.",
                    line.Number, Translations.T(type.Name), built.Stations, built.BeamMetres, trains, Monorails.HeadwaySeconds(cycle, trains),
                    line.RidersThisMonth, line.RidersLastMonth, MunicipalBudget.Money(line.FaresThisMonthCents), MunicipalBudget.Money(line.RunningThisMonthCents)));
                if (line.NoDepot)
                {
                    sb.Append(' ').Append(Translations.T("Built before depots: it keeps its trains anywhere."));
                }
                else if (trains < Monorails.ClampTrains(type, cycle, line.Trains))
                {
                    // TRANSLATORS: Console output of the monorail command (#1145). {0} is the count of trains
                    sb.Append(' ').Append(Translations.T("{0} trains wait for room in a depot.", Monorails.ClampTrains(type, cycle, line.Trains) - trains));
                }

                sb.Append('\n');
            }

            foreach ((Entity e, MonorailDepot d) in MonorailDepotEditor.Depots(Em))
            {
                // TRANSLATORS: Console output listing monorail depots (#1145). {0} is the depot's number; {1} the line's number; {2} the trains it holds
                sb.Append(Translations.T("Monorail depot {0}, on monorail {1}: {2} trains.", d.Number, d.Line, d.Bays)).Append('\n');
            }

            return sb.Length == 0 ? Translations.T("No monorails yet.") : sb.ToString().TrimEnd();
        }
    }
}
