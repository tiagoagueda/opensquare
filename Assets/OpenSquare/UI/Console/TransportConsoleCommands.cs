using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>The <c>parking</c> and <c>bus</c> console commands: car parks, depots, stops, lines and what they do (see docs/COMMANDS.md).</summary>
    static partial class TransportConsoleCommands
    {
        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "parking",
                Usage = "[stats] | ev | list | place surface|garage|underground [levels] | remove | zones | zone <district #> [fee <cents>|city] [limit <min>] [permits none|exempt|only] [permit <cents a year>] [motorcycles region|bays|car-bays|pavements] [motorcycle-fee share|free] | zone <district #> off",
                Help = "Parking: bays on the kerb and in car parks and how full they are, electric cars and the chargers, the car parks, placing one where the camera looks, or removing it; parking zones lists the districts' kerb rules, parking zone sets a district's kerb charge, time limit, residents' permits and where motorcycles park (the district panel does the same).",
                Run = Parking,
            });

            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "bus",
                Usage = "[stats] | list | lines | place depot|stop|shelter|layby|interchange|tram-depot|rail-depot|station|main-station|hs-station|coach-terminal | line <depot #> <stop #> <stop #>... [buses <n>] | wizard <depot #>|nearest <x> <z> <x> <z> [kind <kind>] | suggest [open <n>] | buses <line> <n> | shape <line> loop|twoway | timetable <line> standard|every <min>|peak <min> offpeak <min>|preset urban|frequent|suburban|rural|weekday|saturday|sunday <hh:mm-hh:mm/min>... | vehicle <line> <type> | mix <line> <type> <n> [<type> <n>...]|off | vehicles <line> | stops <line> <stop #>... | platforms <line> | pin <line> <stop #> <platform #>|off [back] | operator <line> <operator> | close <line> | outside <line> [near] <x> <z> [km]|off | through <x> <z> <x> <z> [stop #...] [kind <kind>|freight] [trains <n>] [km <near> <far>] [train <locomotive> <wagons>] | fleet [line] | buy <type> [n] [operator] | sell <vehicle #>...|idle|old | remove",
                Help = "Buses: depots, stops and lines; place a depot or stop where the camera looks, open a line through numbered stops (see bus list), set its buses, shape, timetable (period by period), bus type (or a mix of types: bus mix), stops or operator, or close it; bus platforms lists the drawn platform a train line stands at at each stop and the longest train it takes, bus pin chooses another (or off: the game's choice again); bus vehicles compares what each vehicle would need and cost on a line; bus fleet lists the vehicles owned (age, distance, condition, breakdowns, value), bus buy and bus sell buy and sell them; bus lines shows supply and demand per line. The lines panel (B) does the same with pictograms.",
                Run = Bus,
            });

            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "transit",
                Usage = "[stats] | yesterday | freight | import | journey <x> <z> <x> <z> [no-car] [no-bike] | diagram",
                Help = "Public transport and deliveries: how today's trips were made, riders, fares and costs, and vans and lorries at loading bays; import opens the map's real lines (GTFS feeds in its gtfs folder, else OpenStreetMap routes); journey says how residents would go from one point to another; diagram draws the lines as a metro map.",
                Run = Transit,
            });
        }

        static World World => World.DefaultGameObjectInjectionWorld;
        static EntityManager Em => World.EntityManager;

        static string Parking(string[] args)
        {
            string verb = args.Length > 0 ? args[0].ToLowerInvariant() : "stats";
            switch (verb)
            {
                case "stats":
                    return ParkingStats();
                case "ev":
                    return EvStats();
                case "list":
                    return List(t => t.IsParking);
                case "place":
                {
                    string kind = args.Length > 1 ? args[1].ToLowerInvariant() : "surface";
                    int levels = args.Length > 2 && int.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0;
                    return Place("parking." + kind, levels);
                }

                case "remove":
                    return Remove();
                case "zones":
                    return ParkingZones();
                case "zone":
                    return ParkingZone(args);
                default:
                    return Translations.T("Use: parking stats, parking ev, parking list, parking place surface|garage|underground [levels], parking remove, parking zones or parking zone <district #> [fee <cents>|city] [limit <min>] [permits none|exempt|only] [permit <cents a year>] [motorcycles region|bays|car-bays|pavements] [motorcycle-fee share|free] | off.");
            }
        }

        static string Bus(string[] args)
        {
            string verb = args.Length > 0 ? args[0].ToLowerInvariant() : "stats";
            switch (verb)
            {
                case "stats":
                    return BusStats();
                case "list":
                    return List(t => !t.IsParking, drawn: true) + "\n" + Lines();
                case "place":
                {
                    string what = args.Length > 1 ? args[1].ToLowerInvariant() : "stop";
                    return Place(what switch
                    {
                        "tram" or "tram-depot" => "tram.depot",
                        "rail-depot" or "train-depot" => "rail.depot",
                        "station" or "rail-station" => "rail.station",
                        "main-station" => "rail.station.main",
                        "hs-station" or "high-speed-station" => "rail.station.highspeed",
                        "coach" or "coach-terminal" or "terminal" => "coach.terminal",
                        _ => "bus." + what,
                    }, 0);
                }
                case "line":
                    return NewLine(args);
                case "through":
                    return NewThroughLine(args); // #1414: TransportConsoleCommands.ThroughLine.cs
                case "wizard":
                    return LineWizardConsole.Wizard(World, args); // #715
                case "suggest":
                    return LineWizardConsole.Suggest(World, args); // #716
                case "buses":
                {
                    if (args.Length < 3 || !int.TryParse(args[1], out int line) || !int.TryParse(args[2], out int buses))
                    {
                        return Translations.T("Use: bus buses <line> <number of buses>");
                    }

                    CommandQueue.Enqueue(new SetBusLineBusesCommand(line, buses));
                    // TRANSLATORS: Console output in the transport console commands. {0} is the line; {1} is the buses
                    return Translations.T("Line {0} will run {1} buses.", line, buses);
                }

                case "close":
                {
                    if (args.Length < 2 || !int.TryParse(args[1], out int line))
                    {
                        return Translations.T("Use: bus close <line>");
                    }

                    CommandQueue.Enqueue(new RemoveBusLineCommand(line));
                    // TRANSLATORS: Console output in the transport console commands. {0} is the line
                    return Translations.T("Closing line {0}.", line);
                }

                case "lines":
                    return LineStats(args.Length > 1 && args[1].ToLowerInvariant() == "yesterday");
                case "shape":
                {
                    if (args.Length < 3 || !int.TryParse(args[1], out int line) || (args[2].ToLowerInvariant() != "loop" && args[2].ToLowerInvariant() != "twoway"))
                    {
                        return Translations.T("Use: bus shape <line> loop|twoway");
                    }

                    LineShape shape = args[2].ToLowerInvariant() == "loop" ? LineShape.Loop : LineShape.TwoWay;
                    CommandQueue.Enqueue(new SetBusLineServiceCommand(line, shape: shape));
                    return shape == LineShape.Loop
                        // TRANSLATORS: Console output in the transport console commands. {0} is the line
                        ? Translations.T("Line {0} will run round its stops.", line)
                        // TRANSLATORS: Console output in the transport console commands. {0} is the line
                        : Translations.T("Line {0} will run out through its stops and back.", line);
                }

                case "timetable":
                    return SetTimetable(args);
                case "vehicle":
                {
                    if (args.Length < 3 || !int.TryParse(args[1], out int line))
                    {
                        // TRANSLATORS: Console output in the transport console commands. {0} is the vehicle types
                        return Translations.T("Use: bus vehicle <line> <type>, one of: {0}", VehicleTypes());
                    }

                    CommandQueue.Enqueue(new SetBusLineServiceCommand(line, vehicleType: args[2]));
                    // TRANSLATORS: Console output in the transport console commands. {0} is the line; {1} is the args
                    return Translations.T("Line {0} will run {1}.", line, args[2]);
                }

                case "mix":
                    return SetMix(args);
                case "vehicles":
                    return CompareVehicles(args);
                case "fleet":
                    return FleetList(args);
                case "buy":
                    return BuyVehicles(args);
                case "sell":
                    return SellVehicles(args);
                case "split":
                    return Split(args);
                case "stops":
                    return SetStops(args);
                case "platforms":
                    return LinePlatformList(args);
                case "pin":
                    return PinPlatform(args);
                case "outside":
                    return SetOutside(args);
                case "operator":
                {
                    if (args.Length < 3 || !int.TryParse(args[1], out int line))
                    {
                        // TRANSLATORS: Console output in the transport console commands. {0} is the operators
                        return Translations.T("Use: bus operator <line> <operator>, one of: {0}", Operators());
                    }

                    CommandQueue.Enqueue(new SetBusLineServiceCommand(line, operatorId: args[2]));
                    // TRANSLATORS: Console output in the transport console commands. {0} is the line; {1} is the args
                    return Translations.T("Line {0} will be run by {1}.", line, args[2]);
                }

                case "remove":
                    return Remove();
                default:
                    return Translations.T("Use: bus stats, bus list, bus lines, bus place depot|stop|shelter|tram-depot|rail-depot|station|main-station, bus line <depot #> <stop #>..., bus buses|shape|timetable|vehicle|vehicles|stops|operator <line> ..., bus close <line>, bus fleet, bus buy <type> [n], bus sell <vehicle #>|idle|old or bus remove.");
            }
        }

        /// <summary>bus mix &lt;line&gt; &lt;type&gt; &lt;n&gt; [&lt;type&gt; &lt;n&gt;...] | off: other vehicle types a line runs besides its own, and how many (#190).</summary>
        static string SetMix(string[] args)
        {
            // TRANSLATORS: Console output in the transport console commands. {0} is the vehicle types
            string usage = Translations.T("Use: bus mix <line> <type> <number> [<type> <number>...] | bus mix <line> off; the line's own type runs the rest. Types: {0}", VehicleTypes());
            if (args.Length < 3 || !int.TryParse(args[1], out int line))
            {
                return usage;
            }

            var mix = new List<(string, int)>();
            if (args[2].ToLowerInvariant() != "off")
            {
                if ((args.Length - 2) % 2 != 0)
                {
                    return usage;
                }

                for (int i = 2; i + 1 < args.Length; i += 2)
                {
                    if (!int.TryParse(args[i + 1], out int count))
                    {
                        return usage;
                    }

                    mix.Add((args[i], count));
                }
            }

            CommandQueue.Enqueue(new SetBusLineMixCommand(line, mix));
            return mix.Count == 0
                // TRANSLATORS: Console output in the transport console commands. {0} is the line
                ? Translations.T("Line {0} will run only its own vehicle type.", line)
                // TRANSLATORS: Console output in the transport console commands. {0} is the line
                : Translations.T("Line {0} will run a mixed fleet.", line);
        }

        /// <summary>bus outside &lt;line&gt; &lt;x&gt; &lt;z&gt; [km] | off: a coach line out of the map by the road end nearest (x, z), to a town km beyond (#185).</summary>
        static string SetOutside(string[] args)
        {
            string usage = Translations.T("Use: bus outside <line> [near] <x> <z> [km] | bus outside <line> off");
            bool near = args.Length > 2 && args[2].ToLowerInvariant() == "near"; // the end a line through the map comes in by (#1414)
            if (near)
            {
                var rest = new List<string>(args);
                rest.RemoveAt(2);
                args = rest.ToArray();
            }

            if (args.Length < 3 || !int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int line))
            {
                return usage;
            }

            if (args[2].ToLowerInvariant() == "off")
            {
                CommandQueue.Enqueue(new SetBusLineOutsideCommand(line, null));
                // TRANSLATORS: Console output in the transport console commands. {0} is the line
                return Translations.T("Line {0} will stay in town.", line);
            }

            if (args.Length < 4 || !float.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) ||
                !float.TryParse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
            {
                return usage;
            }

            int km = 0;
            if (args.Length > 4 && !int.TryParse(args[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out km))
            {
                return usage;
            }

            CommandQueue.Enqueue(new SetBusLineOutsideCommand(line, new float3(x, 0f, z), km, near));
            // TRANSLATORS: Console output in the transport console commands. {0} is the line; {1} is a value; {2} is a value
            return Translations.T("Line {0} will leave the map by the road nearest ({1:0}, {2:0}).", line, x, z);
        }

        static string SetTimetable(string[] args)
        {
            string usage = Translations.T("Use: bus timetable <line> standard | every <minutes> | peak <minutes> offpeak <minutes> | preset urban|frequent|suburban|rural|daynight | weekday|saturday|sunday <hh:mm-hh:mm/minutes>...");
            if (args.Length < 3 || !int.TryParse(args[1], out int line))
            {
                return usage;
            }

            string kind = args[2].ToLowerInvariant();
            if (kind == "preset" && args.Length > 3 && System.Enum.TryParse(args[3], true, out TimetablePreset preset))
            {
                CommandQueue.Enqueue(new SetBusLineTimetableCommand(line, Timetable.Preset(preset)));
                // TRANSLATORS: Console output in the transport console commands. {0} is the line; {1} is the to lower invariant
                return Translations.T("Line {0} will run the {1} timetable.", line, args[3].ToLowerInvariant());
            }

            if (kind == "weekday" || kind == "saturday" || kind == "sunday")
            {
                ServiceDay day = kind == "weekday" ? ServiceDay.Weekday : kind == "saturday" ? ServiceDay.Saturday : ServiceDay.Sunday;
                var periods = new List<ServicePeriod>();
                for (int i = 3; i < args.Length; i++)
                {
                    if (!TryParsePeriod(args[i], out ServicePeriod p))
                    {
                        return usage;
                    }

                    periods.Add(p);
                }

                Timetable t = CurrentTimetable(line);
                if (t == null)
                {
                    return Translations.T("There is no such line.");
                }

                try
                {
                    t.SetPeriods(day, periods);
                }
                catch (System.ArgumentException)
                {
                    return Translations.T("Periods must not overlap and must end by midnight.");
                }

                CommandQueue.Enqueue(new SetBusLineTimetableCommand(line, t));
                // TRANSLATORS: Console output in the transport console commands. {0} is the count; {1} is the line
                return Translations.N(periods.Count, "Line {1}: {0} service period on that day.", "Line {1}: {0} service periods on that day.", line);
            }
            if (kind == "standard")
            {
                CommandQueue.Enqueue(new SetBusLineServiceCommand(line, peakMinutes: 0, offPeakMinutes: 0));
                // TRANSLATORS: Console output in the transport console commands. {0} is the line
                return Translations.T("Line {0} will run the standard timetable.", line);
            }

            if (kind == "every" && args.Length > 3 && int.TryParse(args[3], out int every) && every > 0)
            {
                CommandQueue.Enqueue(new SetBusLineServiceCommand(line, peakMinutes: every, offPeakMinutes: every));
                // TRANSLATORS: Console output in the transport console commands. {0} is the line; {1} is the every
                return Translations.T("Line {0} will run every {1} minutes.", line, every);
            }

            if (kind == "peak" && args.Length > 5 && int.TryParse(args[3], out int peak) && args[4].ToLowerInvariant() == "offpeak" && int.TryParse(args[5], out int off) && peak > 0 && off > 0)
            {
                CommandQueue.Enqueue(new SetBusLineServiceCommand(line, peakMinutes: peak, offPeakMinutes: off));
                // TRANSLATORS: Console output in the transport console commands. {0} is the line; {1} is the peak; {2} is the off
                return Translations.T("Line {0} will run every {1} minutes at peak and {2} off-peak.", line, peak, off);
            }

            return usage;
        }

        /// <summary>"7:00-10:00/8": from, to, minutes between departures (0: none).</summary>
        static bool TryParsePeriod(string text, out ServicePeriod period)
        {
            period = default;
            string[] slash = text.Split('/');
            string[] range = slash[0].Split('-');
            if (slash.Length != 2 || range.Length != 2 || !TryParseClock(range[0], out int from) || !TryParseClock(range[1], out int to)
                || !int.TryParse(slash[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int minutes) || minutes < 0 || to <= from)
            {
                return false;
            }

            period = new ServicePeriod(from, to, minutes * 60);
            return true;
        }

        static bool TryParseClock(string text, out int minutes)
        {
            minutes = 0;
            string[] parts = text.Split(':');
            if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int h) || h < 0 || h > 24)
            {
                return false;
            }

            int m = 0;
            if (parts.Length > 1 && (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out m) || m < 0 || m > 59))
            {
                return false;
            }

            minutes = h * 60 + m;
            return minutes <= 24 * 60;
        }

        static Timetable CurrentTimetable(int number)
        {
            Entity e = TransportEditor.FindLine(Em, number);
            return e == Entity.Null ? null : TransportEditor.TimetableOf(Em, e, Em.GetComponentData<BusLine>(e)).Clone();
        }

        static long Today()
        {
            using EntityQuery query = Em.CreateEntityQuery(typeof(OpenSquare.Core.SimClock));
            return query.TryGetSingleton(out OpenSquare.Core.SimClock clock) ? Core.Calendar.GameCalendar.DayNumber(clock.CalendarMs) : 0;
        }

        static string FleetState(FleetVehicleState s) => s switch
        {
            // TRANSLATORS: Console output in the transport console commands. Short text: keep the translation short too
            FleetVehicleState.InService => Translations.T("in service"),
            // TRANSLATORS: Console output in the transport console commands. Short text: keep the translation short too
            FleetVehicleState.Spare => Translations.T("spare"),
            FleetVehicleState.Workshop => Translations.T("in the workshop"),
            FleetVehicleState.Charging => Translations.T("charging at the depot"),
            // TRANSLATORS: Console output in the transport console commands. Short text: keep the translation short too
            _ => Translations.T("idle"),
        };

        /// <summary>bus fleet [line]: every vehicle owned, or a line's.</summary>
        static string FleetList(string[] args)
        {
            TransportSystem transport = TransportSystem.Of(World);
            if (transport == null)
            {
                return Translations.T("There is no transport here.");
            }

            int only = args.Length > 1 && int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0;
            long day = Today();
            var sb = new StringBuilder();
            int count = 0, broken = 0;
            long value = 0;
            foreach (FleetVehicle v in transport.Fleet.Vehicles)
            {
                if (only != 0 && v.Line != only) continue;
                count++;
                if (v.State == FleetVehicleState.Workshop) broken++;
                long worth = FleetEconomics.ValueCents(v, day);
                value += worth;
                TransitVehicleType type = TransitVehicleCatalog.Type(v.TypeId);
                sb.Append('#').Append(v.Id.ToString(CultureInfo.InvariantCulture)).Append(' ');
                // TRANSLATORS: Console output in the transport console commands. {0} is the null; {1} is the operator id; {2} is the line; {3} is the fleet state; {4} is the age days; {5} is the metres; {6} is the condition bp; {7} is the breakdowns; {8} is an amount of money
                sb.Append(Translations.T("{0}, {1}, line {2}, {3}: {4:0.0} years, {5} km, condition {6} %, {7} breakdowns, worth {8}",
                    type != null ? Translations.T(type.Name) : v.TypeId, v.OperatorId, v.Line, FleetState(v.State),
                    v.AgeDays(day) / 365.0, v.Metres / 1000, v.ConditionBp / 100, v.Breakdowns, MunicipalBudget.Money(worth)));
                if (FleetEconomics.IsPastLife(v, day)) sb.Append(' ').Append(Translations.T("(past its service life)"));
                // TRANSLATORS: Console output in the transport console commands. {0} is a percentage
                if (BusBatteries.CapacityWh(v) > 0) sb.Append(' ').Append(Translations.T("battery {0} %", BusBatteries.Permille(v) / 10));
                sb.Append('\n');
            }

            // TRANSLATORS: Console output in the transport console commands. {0} is the count; {1} is the broken; {2} is an amount of money
            sb.Append(Translations.T("{0} vehicles, {1} in the workshop, worth {2}.", count, broken, MunicipalBudget.Money(value)));
            if (transport.Fleet.Short.Count > 0)
            {
                // TRANSLATORS: Console output in the transport console commands. {0} is a list of names, joined with commas
                sb.Append('\n').Append(Translations.T("Short of vehicles (not on sale, or not affordable): lines {0}.", string.Join(", ", transport.Fleet.Short)));
            }

            return sb.ToString();
        }

        /// <summary>bus buy &lt;type&gt; [n] [operator]</summary>
        static string BuyVehicles(string[] args)
        {
            if (args.Length < 2)
            {
                // TRANSLATORS: Console output in the transport console commands. {0} is the vehicle types
                return Translations.T("Use: bus buy <type> [number] [operator], type one of: {0}", VehicleTypes());
            }

            int count = args.Length > 2 && int.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int c) ? c : 1;
            string op = args.Length > 3 ? args[3] : null;
            CommandQueue.Enqueue(new BuyTransitVehiclesCommand(args[1], count, op));
            // TRANSLATORS: Console output in the transport console commands. {0} is the count; {1} is the args
            return Translations.T("Buying {0} × {1}.", count, args[1]);
        }

        /// <summary>bus sell &lt;vehicle #&gt;... | idle | old</summary>
        static string SellVehicles(string[] args)
        {
            TransportSystem transport = TransportSystem.Of(World);
            if (transport == null || args.Length < 2)
            {
                return Translations.T("Use: bus sell <vehicle #>... | idle | old");
            }

            long day = Today();
            var ids = new List<int>();
            string what = args[1].ToLowerInvariant();
            if (what == "idle" || what == "old")
            {
                foreach (FleetVehicle v in transport.Fleet.Vehicles)
                {
                    if (what == "idle" ? v.State == FleetVehicleState.Idle : FleetEconomics.IsPastLife(v, day)) ids.Add(v.Id);
                }
            }
            else
            {
                for (int i = 1; i < args.Length; i++)
                {
                    if (!int.TryParse(args[i].TrimStart('#'), NumberStyles.Integer, CultureInfo.InvariantCulture, out int id))
                    {
                        // TRANSLATORS: Console output in the transport console commands. {0} is the args
                        return Translations.T("'{0}' is not a number from bus fleet.", args[i]);
                    }

                    ids.Add(id);
                }
            }

            if (ids.Count == 0)
            {
                return Translations.T("No vehicles to sell.");
            }

            CommandQueue.Enqueue(new SellTransitVehiclesCommand(ids));
            // TRANSLATORS: Console output in the transport console commands. {0} is the count
            return Translations.N(ids.Count, "Selling {0} vehicle; lines that lose one buy a new one.", "Selling {0} vehicles; lines that lose one buy new ones.", ids.Count);
        }

        static string CompareVehicles(string[] args)
        {
            if (args.Length < 2 || !int.TryParse(args[1], out int number))
            {
                return Translations.T("Use: bus vehicles <line>");
            }

            BusService.Line line = TransportSystem.Of(World)?.Buses.LineByNumber(number);
            Timetable t = CurrentTimetable(number);
            if (line == null || t == null)
            {
                return Translations.T("There is no such line running.");
            }

            LineGeometry g = line.RoundGeometry; // as the lines panel compares them (#1698)
            var sb = new StringBuilder();
            // TRANSLATORS: Console output in the transport console commands. {0} is the number; {1} is the round km
            sb.Append(Translations.T("Line {0}: round {1:0.0} km", number, g.RoundKm)).Append('\n');
            foreach (FleetEstimate e in FleetEstimate.Compare(g, t, TransitVehicleCatalog.ChoicesForLine(line.Type)))
            {
                sb.Append(e.Type.Id == line.Type.Id ? "> " : "  ");
                // TRANSLATORS: Console output in the transport console commands. {0} is the t; {1} is the type; {2} is the vehicles; {3} is the fleet; {4} is the peak places per hour; {5} is an amount of money; {6} is an amount of money; {7} is an amount of money; {8} is the yearly co2 tonnes
                sb.Append(Translations.T("{0} ({1}): {2} in service, fleet {3} · {4} places an hour at peak · {5} a year ({6} running, {7} fleet) · {8:0.0} t CO2",
                    Translations.T(e.Type.Name), e.Type.Id, e.Vehicles, e.Fleet, e.PeakPlacesPerHour,
                    MunicipalBudget.Money(e.YearlyCents), MunicipalBudget.Money(e.YearlyRunningCents), MunicipalBudget.Money(e.YearlyFixedCents), e.YearlyCo2Tonnes));
                if (e.RangeVehicles > e.PeakVehicles)
                {
                    // TRANSLATORS: Console output in the transport console commands. {0} is the range vehicles
                    sb.Append(' ').Append(Translations.T("(range needs {0})", e.RangeVehicles));
                }

                sb.Append('\n');
            }

            return sb.ToString().TrimEnd();
        }

        /// <summary>bus platforms &lt;line&gt;: the drawn platform of each call, numbered as at its station, and the longest train the line takes (#1392).</summary>
        static string LinePlatformList(string[] args)
        {
            if (args.Length < 2 || !int.TryParse(args[1], out int number))
            {
                return Translations.T("Use: bus platforms <line>");
            }

            Entity line = TransportEditor.FindLine(Em, number);
            if (line == Entity.Null)
            {
                return Translations.T("There is no such line.");
            }

            var stops = new List<Entity>();
            foreach (BusLineStop s in Em.GetBuffer<BusLineStop>(line, true)) stops.Add(s.Stop);
            List<LineCall> calls = Simulation.Stations.LinePlatforms.Calls(Em, line, stops);
            var text = new StringBuilder();
            for (int i = 0; i < stops.Count; i++)
            {
                List<Entity> platforms = Simulation.Stations.LinePlatforms.PlatformsAt(Em, stops[i]);
                if (platforms.Count == 0)
                {
                    // TRANSLATORS: Console output of bus platforms. {0} is the number of a stop on the line.
                    text.AppendLine(Translations.T("Stop {0}: no drawn platforms", i + 1));
                    continue;
                }

                string Name(Entity p, bool pinned) => p == Entity.Null ? "-" : "#" + (platforms.IndexOf(p) + 1).ToString(CultureInfo.InvariantCulture) + " (" +
                    // TRANSLATORS: "pinned": the player chose this platform for the line's stop, so the game will not pick another. A short tag in a console list.
                    DisplayUnits.Length(Em.GetComponentData<Simulation.Stations.Platform>(p).Length) + (pinned ? ", " + Translations.T("pinned") : string.Empty) + ")";
                // TRANSLATORS: Console output of bus platforms. {0} is the number of a stop on the line; {1} its number of drawn platforms; {2} the platform the line's trains stand at; {3} the one on the way back.
                text.AppendLine(Translations.T("Stop {0}, {1} platforms: {2}, way back {3}", i + 1, platforms.Count,
                    Name(calls[i].Platform, calls[i].Pinned), Name(calls[i].PlatformBack != Entity.Null ? calls[i].PlatformBack : calls[i].Platform, calls[i].PinnedBack)));
            }

            LineTrainLimit limit = Simulation.Stations.LinePlatforms.Limit(Em, line);
            if (limit.IsLimited)
            {
                // TRANSLATORS: Console output of bus platforms. {0} is the length of the longest train the line takes; {1} the stop that sets it.
                text.AppendLine(Translations.T("Trains up to {0} long: stop {1} sets it.", DisplayUnits.Length(limit.Metres), limit.Call + 1));
            }

            return text.ToString().TrimEnd();
        }

        /// <summary>bus pin &lt;line&gt; &lt;stop #&gt; &lt;platform #&gt;|off [back]: pins the platform a line stands at at a stop (#1392, A1), numbered as bus platforms lists them.</summary>
        static string PinPlatform(string[] args)
        {
            if (args.Length < 4 || !int.TryParse(args[1], out int number) || !int.TryParse(args[2].TrimStart('#'), out int stop) || stop < 1)
            {
                return Translations.T("Use: bus pin <line> <stop #> <platform #>|off [back], numbers from bus platforms.");
            }

            Entity line = TransportEditor.FindLine(Em, number);
            if (line == Entity.Null || stop > Em.GetBuffer<BusLineStop>(line, true).Length)
            {
                return Translations.T("There is no such line.");
            }

            bool back = args.Length > 4 && args[4].ToLowerInvariant() == "back";
            long id = 0;
            if (args[3].ToLowerInvariant() != "off")
            {
                List<Entity> platforms = Simulation.Stations.LinePlatforms.PlatformsAt(Em, Em.GetBuffer<BusLineStop>(line, true)[stop - 1].Stop);
                if (!int.TryParse(args[3].TrimStart('#'), out int k) || k < 1 || k > platforms.Count)
                {
                    // TRANSLATORS: Console output of bus pin. {0} is what was typed.
                    return Translations.T("'{0}' is not a number from bus platforms.", args[3]);
                }

                id = (long)OpenSquare.Core.Saving.PersistentIds.Of(Em, platforms[k - 1]);
            }

            CommandQueue.Enqueue(new PinLinePlatformCommand(number, stop - 1, id, back));
            return id == 0
                // TRANSLATORS: Console output of bus pin. {0} is the line; {1} the stop.
                ? Translations.T("Line {0} will stand where the game chooses at stop {1}.", number, stop)
                // TRANSLATORS: Console output of bus pin. {0} is the line; {1} the stop; {2} the platform's number there.
                : Translations.T("Line {0} will stand at platform {2} at stop {1}.", number, stop, args[3].TrimStart('#'));
        }

        static string SetStops(string[] args)
        {
            if (args.Length < 4 || !int.TryParse(args[1], out int number))
            {
                return Translations.T("Use: bus stops <line> <stop #> <stop #>..., numbers from bus list.");
            }

            List<(Entity place, float3 at)> all = TransportEditor.NumberedPlaces(Em);
            var points = new List<float3>();
            for (int i = 2; i < args.Length; i++)
            {
                string token = args[i].TrimStart('#');
                if (!int.TryParse(token, out int n) || n < 1 || n > all.Count)
                {
                    // TRANSLATORS: Console output in the transport console commands. {0} is the args
                    return Translations.T("'{0}' is not a number from bus list.", args[i]);
                }

                points.Add(all[n - 1].at);
            }

            CommandQueue.Enqueue(new SetBusLineStopsCommand(number, points, 1f));
            // TRANSLATORS: Console output in the transport console commands. {0} is the count; {1} is the line's number
            return Translations.N(points.Count, "Line {1} will call at {0} stop.", "Line {1} will call at {0} stops.", number);
        }

        static string Split(string[] args)
        {
            if (args.Length != 2 || !int.TryParse(args[1], out int number)) return Translations.T("Use: bus split <line>.");
            bool fromAnother = false;
            if ((TransportEditor.StateLineReason(Em, number) ?? TransportEditor.SplitReason(Em, number, out fromAnother)) is string why) return Translations.T(why);
            CommandQueue.Enqueue(new SplitBusLineCommand(number));
            // TRANSLATORS: Console output in the transport console commands. {0} is a line's number
            if (fromAnother) return Translations.T("Line {0} will run from another depot until its way is open again.", number);
            // TRANSLATORS: Console output in the transport console commands. {0} is a line's number
            return Translations.T("Line {0} will run as two lines until its way is open again.", number);
        }

        static string VehicleTypes()
        {
            var ids = new List<string>();
            TransitVehicleCatalog.Refresh(Core.Assets.AssetCatalog.Current);
            foreach (TransitVehicleType t in TransitVehicleCatalog.Types)
            {
                if (TransitModes.GuidewayOf(t.Mode) == Guideway.Road || TransitSystems.Of(t.Mode).StreetTrack)
                {
                    ids.Add(t.Id);
                }
            }

            return string.Join(", ", ids);
        }

        static string Operators()
        {
            var ids = new List<string>();
            foreach (TransitOperator o in TransitRules.Current.Operators)
            {
                if (o.Kind != OperatorKind.Authority)
                {
                    ids.Add(o.Id);
                }
            }

            return string.Join(", ", ids);
        }

        static string Percent(int bp) => (bp / 100.0).ToString("0", CultureInfo.CurrentCulture) + " %";

        static string LineStats(bool yesterday)
        {
            BusService buses = TransportSystem.Of(World)?.Buses;
            if (buses == null || buses.Lines.Count == 0)
            {
                return Translations.T("No bus lines yet.");
            }

            var sb = new StringBuilder();
            IReadOnlyDictionary<int, LineDayStats> book = yesterday ? buses.Book.Yesterday : buses.Book.Today;
            int scale = buses.Book.TripsPerRider;
            foreach (BusService.Line line in buses.Lines)
            {
                book.TryGetValue(line.Number, out LineDayStats st);
                st ??= new LineDayStats();
                ServicePlan plan = line.Plan;
                int needed = plan.VehiclesFor(line.Def.Timetable.PeakHeadwaySeconds);
                // TRANSLATORS: Console output in the transport console commands. {0} is the number; {1} is the loop; {2} is the t; {3} is the count; {4} is the needed; {5} is the headway now; {6} is a value
                sb.Append(Translations.T("Line {0} ({1}, {2}): {3} buses, {4} needed at peak · every {5} min now · round {6} min",
                    // TRANSLATORS: Console output in the transport console commands. Short text: keep the translation short too
                    line.Number, line.Def.Shape == LineShape.Loop ? Translations.T("loop") : Translations.T("there and back"), Translations.T(line.Type.Name),
                    line.Runs.Count, needed, line.HeadwayNow > 0 ? (line.HeadwayNow / 60.0).ToString("0.#", CultureInfo.CurrentCulture) : "-",
                    (plan.CycleSeconds / 60.0).ToString("0", CultureInfo.CurrentCulture))).Append('\n');
                // TRANSLATORS: Console output in the transport console commands. {0} is the scale; {1} is the total boardings; {2} is a percentage; {3} is the max of; {4} is the capacity; {5} is the total denied; {6} is a value; {7} is the peak hour; {8} is the waiting for; {9} is an amount of money
                sb.Append("   ").Append(Translations.T("{0} riders ({1} simulated) · load {2}, peak {3} of {4} · {5} left behind · wait {6} min · busiest hour {7}:00 · {8} waiting now · fares {9}",
                    st.TotalBoardings * scale, st.TotalBoardings, Percent(st.LoadFactorBp), MaxOf(st.MaxLoad), line.Type.Capacity, st.TotalDenied * scale,
                    (st.AverageWaitSeconds / 60.0).ToString("0.#", CultureInfo.CurrentCulture), st.PeakHour < 0 ? 0 : st.PeakHour,
                    buses.Queues.WaitingFor(line.Number), MunicipalBudget.Money(st.FaresCents))).Append('\n');
                LineAccounts a = TransitAccounting.Settle(line.Operator, line.Type, new LineMonth { VehicleKm = st.VehicleKm, VehicleHours = st.VehicleHours, FaresCents = st.FaresCents });
                // TRANSLATORS: Console output in the transport console commands. {0} is the t; {1} is the vehicle km; {2} is an amount of money; {3} is a percentage
                sb.Append("   ").Append(Translations.T("{0}: {1:0} bus-km, running cost {2}, fares cover {3}",
                    Translations.T(line.Operator.Name), st.VehicleKm, MunicipalBudget.Money(a.OperatorCostCents), Percent(a.FareboxRatioBp(st.FaresCents)))).Append('\n');
            }

            return sb.ToString().TrimEnd();
        }

        static int MaxOf(int[] values)
        {
            int m = 0;
            foreach (int v in values) m = System.Math.Max(m, v);
            return m;
        }

        static string Transit(string[] args)
        {
            string verb = args.Length > 0 ? args[0].ToLowerInvariant() : "stats";
            switch (verb)
            {
                case "stats":
                case "yesterday":
                {
                    BusService buses = TransportSystem.Of(World)?.Buses;
                    if (buses == null)
                    {
                        return Translations.T("No public transport yet.");
                    }

                    ModeSplit m = verb == "yesterday" ? buses.Book.ModesYesterday : buses.Book.Modes;
                    var sb = new StringBuilder();
                    // TRANSLATORS: Console output in the transport console commands. {0} is the total; {1} is a percentage; {2} is a percentage; {3} is a percentage; {4} is a percentage; {5} is a percentage
                    sb.Append(Translations.T("{0} trips: walking {1}, cycling {2}, car {3}, public transport {4}, taxi {5}",
                        m.Total, Percent(m.ShareBp(TripMode.Walk)), Percent(m.ShareBp(TripMode.Bike)), Percent(m.ShareBp(TripMode.Car)), Percent(m.ShareBp(TripMode.PublicTransport)),
                        Percent(m.ShareBp(TripMode.Taxi)))).Append('\n');
                    // TRANSLATORS: Console output in the transport console commands. {0} is the no transit journey; {1} is the gave up; {2} is the transit demand system
                    sb.Append(Translations.T("{0} trips found no public transport journey · {1} riders gave up or were stranded · {2} riding now",
                        m.NoTransitJourney, m.GaveUp, World.GetExistingSystemManaged<TransitDemandSystem>()?.Riding ?? 0)).Append('\n');
                    // TRANSLATORS: Console output in the transport console commands. {0} is a number of trips
                    if (m.TurnedAway > 0) sb.Append(Translations.T("{0} trips turned away by a full platform", m.TurnedAway)).Append('\n');
                    TaxiFleet taxis = TaxiSystem.Of(World)?.Fleet;
                    if (taxis != null)
                    {
                        int ranks = 0;
                        foreach (TaxiRank _ in taxis.Ranks) ranks++;
                        // TRANSLATORS: Console output in the transport console commands. {0} is the count; {1} is the waiting; {2} is the ranks; {3} is the rides; {4} is the gave up; {5} is an amount of money
                        sb.Append(Translations.T("Taxis: {0} on the road ({1} waiting at {2} ranks) · {3} rides, {4} gave up waiting · {5} in fares",
                            taxis.Count, taxis.Waiting, ranks, taxis.Stats.Rides, taxis.Stats.GaveUp, MunicipalBudget.Money(taxis.Stats.FareCents))).Append('\n');
                    }

                    // Beside the taxis: ride-hailing, robotaxis and shared cars (#422 to #424).
                    OnDemandSystem onDemand = OnDemandSystem.Of(World);
                    if (onDemand != null)
                    {
                        // TRANSLATORS: Console output in the transport console commands. {0} is a percentage; {1} is a percentage
                        sb.Append(Translations.T("Booked by app {0}, shared cars {1}", Percent(m.ShareBp(TripMode.RideHail)), Percent(m.ShareBp(TripMode.CarShare)))).Append('\n');
                        foreach (OnDemandService s in onDemand.Mobility.Services)
                        {
                            MobilityServiceType type = MobilityCatalog.Type(s.TypeId);
                            OnDemandStats st = s.Stats;
                            // TRANSLATORS: Console output in the transport console commands. {0} is the null; {1} is the vehicles; {2} is the surge bp; {3} is the trips; {4} is a value; {5} is a value; {6} is the zone pickups; {7} is the kerb pickups; {8} is the accidents; {9} is an amount of money
                            sb.Append(Translations.T("{0}: {1} cars, fares at {2} % · {3} trips, {4} km empty of {5} km · {6} picked up at zones, {7} at the kerb · {8} collisions · {9} in fares",
                                type != null ? Translations.T(type.Name) : s.TypeId, s.Vehicles, s.SurgeBp / 100, st.Trips, (st.EmptyMetres / 1000).ToString(CultureInfo.InvariantCulture),
                                ((st.PaidMetres + st.EmptyMetres) / 1000).ToString(CultureInfo.InvariantCulture), st.ZonePickups, st.KerbPickups, st.Accidents,
                                MunicipalBudget.Money(st.FareCents))).Append('\n');
                        }
                    }
                    FareRules f = FareState.Effective(Em, TransitRules.Current.Fares);
                    // TRANSLATORS: Console output in the transport console commands. {0} is an amount of money; {1} is an amount of money; {2} is the transfer minutes
                    sb.Append(Translations.T("Fares: single {0}, monthly pass {1}, {2} minutes to change", MunicipalBudget.Money(f.SingleFor(0)), MunicipalBudget.Money(f.MonthlyPassCents), f.TransferMinutes));
                    if (f.Zones != null)
                    {
                        // TRANSLATORS: Console output in the transport console commands. {0} is the count; {1} is an amount of money
                        sb.Append('\n').Append(Translations.T("{0} fare zones, {1} more for each zone beyond the first", f.Zones.Count, MunicipalBudget.Money(f.PerZoneCents)));
                    }
                    return sb.ToString();
                }

                case "import":
                {
                    ImportTransitLinesCommand import = ImportTransitLinesCommand.EnqueueFromMap();
                    return import == null
                        ? Translations.T("This map has no real lines: add GTFS feeds (zip files) to its gtfs folder, or build the place again to download its OpenStreetMap routes.")
                        // TRANSLATORS: Console output in the transport console commands. {0} is the count
                        : Translations.T("Opening {0} real lines; the notifications say how many could run.", import.Lines.Count);
                }

                case "freight":
                {
                    TrafficFreightCarrier carrier = World.GetExistingSystemManaged<TrafficSystem>()?.Freight;
                    if (carrier == null)
                    {
                        return Translations.T("No deliveries yet.");
                    }

                    FreightStats st = carrier.Stats;
                    // TRANSLATORS: Console output in the transport console commands. {0} is the trucks on the road; {1} is the vehicles; {2} is the vehicles; {3} is the vehicles; {4} is the handled; {5} is the handled; {6} is the handled; {7} is the at loading zones; {8} is the no loading zone; {9} is the double parked; {10} is the bay wait seconds; {11} is the delivered; {12} is the estimated
                    string road = Translations.T("{0} on the road · sent {1} vans, {2} rigid lorries, {3} articulated · handled at the kerb {4}, in yards {5}, at docks {6} · {7} at loading zones, {8} with none near · {9} double-parked · {10:0} min queuing for bays · {11} delivered, {12} by estimate",
                        carrier.TrucksOnTheRoad, st.Vehicles[0], st.Vehicles[1], st.Vehicles[2], st.Handled[0], st.Handled[1], st.Handled[2], st.AtLoadingZones, st.NoLoadingZone, st.DoubleParked,
                        st.BayWaitSeconds / 60.0, st.Delivered, st.Estimated);
                    int couriers = st.Vehicles[(int)DeliveryVehicle.Motorcycle];
                    if (couriers > 0)
                    {
                        // TRANSLATORS: Console output in the transport console commands. {0} is the number of small loads couriers took by motorcycle
                        road += "\n" + Translations.T("{0} small loads by courier's motorcycle since the game was opened", couriers);
                    }

                    if (st.KerbStands > 0 || st.WindowWaits > 0)
                    {
                        // TRANSLATORS: Console output in the transport console commands. {0} is the kerb stands; {1} is the kerb stand seconds; {2} is the window waits; {3} is the window wait seconds
                        road += "\n" + Translations.T("Kerbside: {0} vans and lorries stood in the traffic lane to load (no loading bay free), {1:0.0} vehicle-hours in all · {2} lorries waited for a delivery window, {3:0.0} hours in all",
                            st.KerbStands, st.KerbStandSeconds / 3600.0, st.WindowWaits, st.WindowWaitSeconds / 3600.0);
                    }

                    Core.Transit.RailFreightStats rail = carrier.Rail.Stats;
                    long waitingKg = 0;
                    foreach (Core.Transit.Consignment c in carrier.Rail.Waiting) waitingKg += c.MassKg;
                    // TRANSLATORS: Console output in the transport console commands. {0} is the count; {1} is the shipments; {2} is the loadings; {3} is the kg carried; {4} is the waiting kg; {5} is the splits; {6} is the released
                    return road + "\n" + Translations.T("Freight trains: {0} services · {1} shipments by train · {2} loadings, {3:0} t carried · {4:0} t waiting · {5} loads split between trains · {6} handed on when their service went",
                        carrier.Rail.Routes.Count, rail.Shipments, rail.Loadings, rail.KgCarried / 1000.0, waitingKg / 1000.0, rail.Splits, rail.Released)
                        + "\n" + FreightSupplyFacts.Lines(carrier)
                        + "\n" + FreightYardsLine(carrier)
                        + "\n" + CargoShipsLine(carrier);
                }

                case "flows":
                    return CargoFlowLines();

                case "journey":
                    return JourneyConsole.Journey(World, args); // #717

                case "diagram":
                    NetworkDiagramPanel.Open(); // #675
                    return string.Empty;

                default:
                    return Translations.T("Use: transit, transit yesterday, transit freight, transit flows, transit import, transit journey or transit diagram.");
            }
        }

        /// <summary>Most flows <c>transit flows</c> lists.</summary>
        const int CargoFlowRows = 12;

        /// <summary>The cargo flow lens as text (#723, <see cref="CargoFlows"/>): the heaviest goods flows on their way, by origin, destination and carrier.</summary>
        static string CargoFlowLines()
        {
            if (!(EconomySession.Current is EconomyWorld economy))
            {
                return Translations.T("The economy starts with the first tick of a game.");
            }

            const int cell = CargoFlows.DefaultCellMetres;
            List<CargoFlow> all = CargoFlows.Aggregate(economy.ShipmentsOnTheWay, cell);
            if (all.Count == 0)
            {
                return Translations.T("No goods on their way.");
            }

            var sb = new StringBuilder();
            long[] byMode = CargoFlows.MassByMode(all);
            // TRANSLATORS: Console line (developer command) summing goods in transit. {0} to {4} are masses of goods, already with their unit, carried by road, train, ship, air and pipeline.
            sb.Append(Translations.T("Goods on their way: {0} by road, {1} by train, {2} by ship, {3} by air, {4} by pipeline (tonnes)",
                byMode[0] / 1000, byMode[1] / 1000, byMode[2] / 1000, byMode[3] / 1000, byMode[4] / 1000));
            for (int i = 0; i < all.Count && i < CargoFlowRows; i++)
            {
                CargoFlow f = all[i];
                // TRANSLATORS: Console line (developer command): a place on the map. {0} and {1} are map coordinates in metres (x east-west, z north-south); keep "x", "z" and "m" as they are or adapt them.
                string from = f.FromOutside ? Translations.T("beyond the map") : Translations.T("near x {0} m, z {1} m", f.FromCellX * cell, f.FromCellZ * cell);
                string to = f.ToOutside ? Translations.T("beyond the map") : Translations.T("near x {0} m, z {1} m", f.ToCellX * cell, f.ToCellZ * cell);
                // TRANSLATORS: Console line (developer command) about goods in transit; a means of transport, plural ("lorries" is trucks), used after "by".
                string how = f.Mode == TransportMode.Road ? Translations.T("lorries")
                    // TRANSLATORS: Console line (developer command) about goods in transit; a means of transport, plural, used as "by {3}" in the line "{0} t from {1} to {2} by {3}".
                    : f.Mode == TransportMode.Rail ? Translations.T("freight trains")
                    // TRANSLATORS: Console line (developer command) about goods in transit; a means of transport, plural (vessels at sea), used after "by".
                    : f.Mode == TransportMode.Sea ? Translations.T("ships")
                    // TRANSLATORS: Console line (developer command) about goods in transit; a means of transport, plural (aeroplanes), used after "by".
                    : f.Mode == TransportMode.Air ? Translations.T("planes")
                    // TRANSLATORS: Console line (developer command) about goods in transit; a means of transport (an oil or gas pipeline), used after "by".
                    : Translations.T("pipeline");
                // TRANSLATORS: Console line (developer command) about one flow of goods. {0} is a mass in tonnes, {1} and {2} places, {3} a means of transport (lorries, ships...), {4} a number of shipments.
                sb.Append('\n').Append(Translations.T("{0} t from {1} to {2} by {3}, {4} shipments", f.MassKg / 1000, from, to, how, f.Shipments));
            }

            return sb.ToString();
        }

        /// <summary>The freight yards' line of <c>transit freight</c> (#208): services at a yard or a station, trains in sidings.</summary>
        static string FreightYardsLine(TrafficFreightCarrier carrier)
        {
            int atYards = 0;
            foreach (Core.Transit.FreightRoute route in carrier.Rail.Routes)
            {
                if (route.LorryGates > 0) atYards++;
            }

            int inSidings = TransportSystem.Of(World)?.Buses.TrainsInSidings() ?? 0;
            // TRANSLATORS: Console output in the transport console commands. {0} is the at yards; {1} is the at yards; {2} is the in sidings
            return Translations.T("Freight yards: {0} services at a freight yard, {1} at a rail station · {2} trains in sidings now", atYards, carrier.Rail.Routes.Count - atYards, inSidings);
        }

        /// <summary>The cargo ships' line of <c>transit freight</c> (#216): services, ships at sea, alongside and at anchor, and what the ports handled.</summary>
        static string CargoShipsLine(TrafficFreightCarrier carrier)
        {
            Core.Transit.SeaFreightFleet sea = carrier.Sea;
            int berthed = 0, anchored = 0, atSea = 0;
            foreach (Core.Transit.CargoShip ship in sea.Ships)
            {
                if (ship.Phase == Core.Transit.ShipPhase.Berthed) berthed++;
                else if (ship.Phase == Core.Transit.ShipPhase.AtAnchor) anchored++;
                else atSea++;
            }

            long waitingKg = 0;
            foreach (Core.Transit.Consignment c in sea.Book.Waiting) waitingKg += c.MassKg;
            Core.Transit.SeaFreightStats st = sea.Stats;
            // TRANSLATORS: Console output in the transport console commands. {0} is the count; {1} is the at sea; {2} is the berthed; {3} is the anchored; {4} is the shipments; {5} is the port calls; {6} is the kg off; {7} is the kg on; {8} is the waiting kg; {9} is the anchor waits; {10} is the anchor seconds
            return Translations.T("Cargo ships: {0} services · {1} ships at sea, {2} alongside, {3} at anchor · {4} shipments by sea · {5} port calls, {6:0} t off and {7:0} t on · {8:0} t waiting · {9} waits at anchor, {10:0.0} hours in all",
                sea.Services.Count, atSea, berthed, anchored, sea.Book.Stats.Shipments, st.PortCalls, st.KgOff / 1000.0, st.KgOn / 1000.0, waitingKg / 1000.0, st.AnchorWaits, st.AnchorSeconds / 3600.0);
        }

        static string Place(string typeId, int levels)
        {
            TransportFacilityType type = TransportCatalog.Type(typeId);
            if (type == null)
            {
                // TRANSLATORS: Console output in the transport console commands. {0} is the type id
                return Translations.T("There is no '{0}'.", typeId);
            }

            float3 at = ViewCentre();
            float yaw = 0f;
            if (type.Kind != TransportFacilityKind.BusStop && !TransportEditor.BesideNearestRoad(Em, type, at, 150f, out at, out yaw))
            {
                return Translations.T("No road within 150 m of where the camera looks.");
            }

            string check = type.Kind == TransportFacilityKind.BusStop ? null : TransportEditor.Check(Em, type, at, yaw, false, levels);
            if (check != null)
            {
                return Translations.T(check);
            }

            CommandQueue.Enqueue(new PlaceTransportFacilityCommand(type.Id, at, yaw, levels));
            // TRANSLATORS: Console output in the transport console commands. {0} is the t; {1} is an amount of money
            return Translations.T("Placing {0} where the camera looks, for {1}.", Translations.T(type.Name),
                MunicipalBudget.Money(TransportEditor.CostCents(type, at, levels)));
        }

        static string Remove()
        {
            float3 at = ViewCentre();
            if (TransportEditor.FindFacility(Em, at, 20f) == Entity.Null)
            {
                return Translations.T("No car park, depot or stop where the camera looks.");
            }

            CommandQueue.Enqueue(new RemoveTransportFacilityCommand(at, 20f));
            return Translations.T("Removing what stands where the camera looks.");
        }

        /// <summary>The facilities of the kind asked, numbered as <c>bus line</c> takes them (by the order they were built); then with <paramref name="drawn"/> the stations drawn with the station tool (#1764).</summary>
        static string List(System.Func<TransportFacilityType, bool> which, bool drawn = false)
        {
            var sb = new StringBuilder();
            int number = 0;
            foreach ((Entity e, TransportFacility f) in TransportEditor.Facilities(Em))
            {
                number++;
                TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                if (type == null || !which(type))
                {
                    continue;
                }

                sb.Append('#').Append(number).Append(' ').Append(Translations.T(type.Name));
                if (type.IsUnderground)
                {
                    // TRANSLATORS: Console output in the transport console commands. {0} is the count
                    sb.Append(' ').Append(Translations.N(f.Levels, "({0} level)", "({0} levels)", f.Levels));
                }

                if (type.BusBays > 0)
                {
                    // TRANSLATORS: Console output in the transport console commands. {0} is the free bays; {1} is the bus bays
                    sb.Append(' ').Append(Translations.T("({0} of {1} bays free)", TransportEditor.FreeBays(Em, e), type.BusBays));
                }

                // TRANSLATORS: Console output in the transport console commands. {0} is the position; {1} is the position
                sb.Append(Translations.T(" at {0:0}, {1:0}", f.Position.x, f.Position.z)).Append('\n');
            }

            if (drawn)
            {
                List<(Entity place, float3 at)> places = TransportEditor.NumberedPlaces(Em);
                for (; number < places.Count; number++)
                {
                    (Entity station, float3 at) = places[number];
                    // TRANSLATORS: Console output in the transport console commands. {0} is the position; {1} is the position
                    sb.Append('#').Append(number + 1).Append(' ').Append(Em.GetComponentData<Simulation.Stations.Station>(station).Name.ToString())
                        .Append(Translations.T(" at {0:0}, {1:0}", at.x, at.z)).Append('\n');
                }
            }

            // TRANSLATORS: Console output in the transport console commands. Short text: keep the translation short too
            return sb.Length == 0 ? Translations.T("None yet.") : sb.ToString().TrimEnd();
        }

        static string Lines()
        {
            var sb = new StringBuilder();
            BusService service = TransportSystem.Of(World)?.Buses;
            foreach ((Entity e, BusLine line) in TransportEditor.Lines(Em))
            {
                int stops = Em.GetBuffer<BusLineStop>(e, true).Length;
                // TRANSLATORS: Console output in the transport console commands. {0} is the number; {1} is the stops; {2} is the buses
                sb.Append(Translations.T("Line {0}: {1} stops, {2} buses", line.Number, stops, line.Buses)).Append('\n');
            }

            return sb.Length == 0 ? Translations.T("No bus lines yet.") : sb.ToString().TrimEnd();
        }

        static string NewLine(string[] args)
        {
            List<(Entity place, float3 at)> all = TransportEditor.NumberedPlaces(Em);
            var points = new List<float3>();
            int buses = 2;
            Core.Transit.TransitMode? kind = null;
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i].ToLowerInvariant() == "buses" && i + 1 < args.Length && int.TryParse(args[i + 1], out int b))
                {
                    buses = b;
                    i++;
                    continue;
                }

                if (args[i].ToLowerInvariant() == "kind" && i + 1 < args.Length)
                {
                    if (!Core.Transit.LineKinds.TryParse(args[i + 1], out Core.Transit.TransitMode k))
                    {
                        // TRANSLATORS: Console output in the transport console commands. {0} is the args
                        return Translations.T("'{0}' is not a kind of line: bus, trolleybus, coach, tram, metro, commuter, intercity or high_speed.", args[i + 1]);
                    }

                    kind = k;
                    i++;
                    continue;
                }

                string token = args[i].TrimStart('#');
                if (!int.TryParse(token, out int n) || n < 1 || n > all.Count)
                {
                    // TRANSLATORS: Console output in the transport console commands. {0} is the args
                    return Translations.T("'{0}' is not a number from bus list.", args[i]);
                }

                points.Add(all[n - 1].at);
            }

            if (points.Count < 3)
            {
                return Translations.T("Use: bus line <depot #> <stop #> <stop #>... [buses <n>] [kind <metro|commuter|intercity|high_speed...>], numbers from bus list.");
            }

            CommandQueue.Enqueue(new AddBusLineCommand(points[0], points.GetRange(1, points.Count - 1), buses, 1f, kind));
            // TRANSLATORS: Console output in the transport console commands. {0} is the count; {1} is the count
            return Translations.N(points.Count - 1, "Opening a line through {0} stop with {1} buses.", "Opening a line through {0} stops with {1} buses.", buses);
        }

        static string ParkingStats()
        {
            ParkingTraffic parking = TransportSystem.Of(World)?.Parking;
            if (parking == null)
            {
                return Translations.T("No parking yet.");
            }

            ParkingSupply s = parking.Supply;
            ParkingStats st = parking.Stats;
            // TRANSLATORS: Console output in the transport console commands. {0} is the parked in; {1} is the capacity of; {2} is the parked in; {3} is the capacity of; {4} is the cars heading to bays; {5} is the parked; {6} is the no bay found; {7} is the bay lost; {8} is an amount of money
            string street = Translations.T(
                "Kerb: {0} of {1} bays taken · car parks: {2} of {3} · {4} cars on their way to a bay · {5} parked so far, {6} found no bay near, {7} lost their bay · charges {8}",
                s.ParkedIn(ParkingPlaceKind.Kerb), s.CapacityOf(ParkingPlaceKind.Kerb), s.ParkedIn(ParkingPlaceKind.CarPark), s.CapacityOf(ParkingPlaceKind.CarPark),
                parking.CarsHeadingToBays, st.Parked, st.NoBayFound, st.BayLost, DisplayUnits.Money(st.FeesCents / 100.0));
            Simulation.People.HouseholdTrafficStats households = Simulation.People.HouseholdTrafficSystem.Of(World)?.Stats;
            if (households == null)
            {
                return street;
            }

            // TRANSLATORS: Console output in the transport console commands. {0} is the parked in; {1} is the capacity of; {2} is the parked in buildings; {3} is the parked public; {4} is the no bay; {5} is the bay lost; {6} is the cars fetched
            return street + "\n" + Translations.T(
                "Buildings: {0} of {1} bays taken · households' cars parked so far: {2} in buildings, {3} in public bays, {4} found no bay, {5} lost their bay, {6} fetched home",
                s.ParkedIn(ParkingPlaceKind.Building), s.CapacityOf(ParkingPlaceKind.Building),
                households.ParkedInBuildings, households.ParkedPublic, households.NoBay, households.BayLost, households.CarsFetched)
                // TRANSLATORS: Console output in the transport console commands. {0} is the of; {1} is a number; {2} is the cruised; {3} is a number; {4} is a length; {5} is the cruise found bay; {6} is the parked illegally
                + "\n" + Translations.T(
                "Cruising for a space: {0} cars now · {1}% of car trips so far ({2}), {3} min and {4} each on average · {5} found a bay, {6} left at the roadside unlawfully",
                Simulation.People.HouseholdTrafficSystem.Of(World)?.CruisingNow ?? 0, DisplayUnits.Number(households.CruiseShare * 100, "0.#"), households.Cruised,
                DisplayUnits.Number(households.AverageCruiseSeconds / 60, "0.#"), DisplayUnits.Length(households.AverageCruiseMetres),
                households.CruiseFoundBay, households.ParkedIllegally);
        }

        /// <summary>The districts with kerb rules (issue #183), and what the rules did.</summary>
        static string ParkingZones()
        {
            ParkingTraffic parking = TransportSystem.Of(World)?.Parking;
            if (parking == null)
            {
                return Translations.T("No parking yet.");
            }

            var sb = new StringBuilder();
            Core.Terrain.TerrainMap map = Core.Terrain.MapSession.HasMap ? Core.Terrain.MapSession.Current : null;
            foreach (KeyValuePair<byte, ParkingZoneRules> e in parking.Zones.All)
            {
                string name = map?.Districts.Find(e.Key)?.Name ?? e.Key.ToString(CultureInfo.InvariantCulture);
                sb.Append(e.Key).Append(' ').Append(name).Append(": ").Append(e.Value).Append('\n');
            }

            ParkingRuleStats st = parking.Zones.Stats;
            // TRANSLATORS: Console output in the transport console commands. {0} is the count; {1} is the skipped permits; {2} is the skipped time limit; {3} is the cars charged; {4} is an amount of money; {5} is the permit parkings; {6} is an amount of money
            sb.Append(Translations.T(
                "{0} districts with kerb rules · {1} car trips passed over residents' bays, {2} bays with too short a time limit · {3} cars paid {4}, {5} parked on a permit · permits {6}",
                parking.Zones.Count, st.SkippedPermits, st.SkippedTimeLimit, st.CarsCharged, DisplayUnits.Money(st.ChargesCents / 100.0), st.PermitParkings,
                DisplayUnits.Money(st.PermitCents / 100.0)));
            return sb.ToString();
        }

        /// <summary><c>parking zone &lt;district #&gt; ...</c>: sets a district's kerb rules, starting from the ones it has.</summary>
        static string ParkingZone(string[] args)
        {
            ParkingTraffic parking = TransportSystem.Of(World)?.Parking;
            if (parking == null)
            {
                return Translations.T("No parking yet.");
            }

            if (args.Length < 2 || !byte.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out byte district))
            {
                return Translations.T("Use: parking zone <district #> [fee <cents>|city] [limit <min>] [permits none|exempt|only] [permit <cents a year>] [motorcycles region|bays|car-bays|pavements] [motorcycle-fee share|free], or parking zone <district #> off.");
            }

            ParkingZoneRules now = parking.Zones.Of(district);
            long fee = now.FeePerHourCents, permit = now.PermitCentsPerYear;
            int limit = now.MaxStayMinutes;
            ParkingPermits permits = now.Permits;
            Core.Traffic.MotorcycleParking motorcycles = now.Motorcycles; // issue #935
            bool motorcyclesFree = now.MotorcyclesFree;
            for (int i = 2; i < args.Length; i++)
            {
                string key = args[i].ToLowerInvariant();
                string value = i + 1 < args.Length ? args[i + 1].ToLowerInvariant() : null;
                switch (key)
                {
                    case "off":
                        fee = ParkingZoneRules.CityFee;
                        limit = 0;
                        permits = ParkingPermits.None;
                        permit = 0;
                        motorcycles = Core.Traffic.MotorcycleParking.Region;
                        motorcyclesFree = false;
                        continue;
                    case "fee" when value == "city":
                        fee = ParkingZoneRules.CityFee;
                        break;
                    case "fee" when long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long cents):
                        fee = cents;
                        break;
                    case "limit" when int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int minutes):
                        limit = minutes;
                        break;
                    case "permits" when value == "none" || value == "exempt" || value == "only":
                        permits = value == "none" ? ParkingPermits.None : value == "exempt" ? ParkingPermits.ResidentsExempt : ParkingPermits.ResidentsOnly;
                        break;
                    case "permit" when long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long yearly):
                        permit = yearly;
                        break;
                    case "motorcycles" when value == "region" || value == "bays" || value == "car-bays" || value == "pavements":
                        motorcycles = value == "region" ? Core.Traffic.MotorcycleParking.Region : value == "bays" ? Core.Traffic.MotorcycleParking.BaysOnly
                            : value == "car-bays" ? Core.Traffic.MotorcycleParking.CarBays : Core.Traffic.MotorcycleParking.Pavements;
                        break;
                    case "motorcycle-fee" when value == "share" || value == "free":
                        motorcyclesFree = value == "free";
                        break;
                    default:
                        return Translations.T("Use: parking zone <district #> [fee <cents>|city] [limit <min>] [permits none|exempt|only] [permit <cents a year>] [motorcycles region|bays|car-bays|pavements] [motorcycle-fee share|free], or parking zone <district #> off.");
                }

                i++;
            }

            var rules = new ParkingZoneRules(fee, limit, permits, permit, motorcycles, motorcyclesFree);
            string check = rules.Check();
            if (check != null)
            {
                return Translations.T(check);
            }

            CommandQueue.Enqueue(new SetDistrictParkingCommand(district, rules));
            // TRANSLATORS: Console output in the transport console commands. {0} is the district; {1} is the to string
            return Translations.T("Setting the kerb rules of district {0}: {1}.", district, rules.ToString());
        }

        static string EvStats()
        {
            ParkingTraffic parking = TransportSystem.Of(World)?.Parking;
            if (parking == null)
            {
                return Translations.T("No parking yet.");
            }

            EvFleet fleet = parking.Fleet;
            EvStats st = fleet.Stats;
            int cars = fleet.Cars.Count;
            long charge = 0;
            foreach (EvCar car in fleet.Cars)
            {
                charge += car.Permille;
            }

            // TRANSLATORS: Console output in the transport console commands. {0} is the cars; {1} is the cars; {2} is the cars charging; {3} is the bays for; {4} is the total watts; {5} is the destination charges; {6} is the charging stops; {7} is the no free charger; {8} is the stranded; {9} is the public wh; {10} is the home wh; {11} is the work wh; {12} is an amount of money
            return Translations.T(
                "{0} electric cars, {1} % charged on average · {2} plugged in at {3} kerb chargers ({4} kW now) · {5} charged at their destination, {6} stopped on the way, {7} found no free charger, {8} ran flat · kerb {9} kWh, home {10} kWh, work {11} kWh · charging fees {12}",
                cars, cars == 0 ? 0 : charge / cars / 10, parking.CarsCharging, parking.Supply.BaysFor(BayUse.EvCharging), ChargingGrid.TotalWatts / 1000,
                st.DestinationCharges, st.ChargingStops, st.NoFreeCharger, st.Stranded,
                st.PublicWh / 1000, st.HomeWh / 1000, st.WorkWh / 1000, DisplayUnits.Money(st.FeesCents / 100.0));
        }

        static string BusStats()
        {
            BusService buses = TransportSystem.Of(World)?.Buses;
            if (buses == null)
            {
                return Translations.T("No buses yet.");
            }

            BusStats st = buses.Stats;
            int riding = 0;
            foreach (BusService.Line line in buses.Lines)
            {
                riding += line.OnBoard;
            }

            // TRANSLATORS: Console output in the transport console commands. {0} is the count; {1} is the running; {2} is the riding; {3} is the stop calls; {4} is the riders arrived; {5} is the riders stranded; {6} is the no route; {7} is the lost
            string text = Translations.T("{0} lines, {1} buses on the road with {2} riders · {3} stop calls · {4} riders arrived, {5} gave up or stranded · {6} legs without a route · {7} buses lost on the way",
                buses.Lines.Count, buses.Running, riding, st.StopCalls, st.RidersArrived, st.RidersStranded, st.NoRoute, st.Lost);
            int electric = 0, unpowered = 0;
            foreach (BusService.Line line in buses.Lines)
            {
                if (line.Type.UsesWire)
                {
                    electric++;
                    if (!line.Powered) unpowered++;
                }
            }

            if (electric > 0)
            {
                // TRANSLATORS: Console output in the transport console commands. {0} is the electric; {1} is the unpowered; {2} is the no power; {3} is the battery legs
                text += "\n" + Translations.T("{0} tram and trolleybus lines, {1} without power on the wires · {2} departures held for want of power or battery · {3} trolleybus legs on the battery",
                    electric, unpowered, st.NoPower, st.BatteryLegs);
            }

            if (st.BayWaits > 0 || st.StreetSeconds > 0)
            {
                // TRANSLATORS: Console output in the transport console commands. {0} is the bay waits; {1} is the bay wait seconds; {2} is the street seconds
                text += "\n" + Translations.T("Stop bays: {0} times a bus found them all taken and waited, {1:0} min in all · {2:0.0} bus-hours standing in the traffic lane (kerbside bays and queues)",
                    st.BayWaits, st.BayWaitSeconds / 60.0, st.StreetSeconds / 3600.0);
            }

            if (st.OutsideIn > 0 || st.OutsideOut > 0 || st.OutsideTurnedAway > 0)
            {
                // TRANSLATORS: Console output in the transport console commands. {0} is the outside in; {1} is the outside out; {2} is the outside turned away
                text += "\n" + Translations.T("Beyond the map: {0} passengers came in and got off in town, {1} left the map, {2} left behind by full vehicles",
                    st.OutsideIn, st.OutsideOut, st.OutsideTurnedAway);
            }

            return text;
        }

        /// <summary>Where the camera looks, on the terrain (on sea level without a map).</summary>
        static float3 ViewCentre()
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                return float3.zero;
            }

            var ray = new Ray(camera.transform.position, camera.transform.forward);
            if (Core.Terrain.MapSession.HasMap && Core.Terrain.MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit))
            {
                return new float3(hit.x, 0f, hit.z);
            }

            var ground = new Plane(Vector3.up, Vector3.zero);
            return ground.Raycast(ray, out float distance) ? (float3)ray.GetPoint(distance) : new float3(camera.transform.position.x, 0f, camera.transform.position.z);
        }
    }
}
