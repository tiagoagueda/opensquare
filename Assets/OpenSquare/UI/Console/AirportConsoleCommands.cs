using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>The <c>airport</c> console command: airports (see docs/COMMANDS.md and docs/AVIATION.md).</summary>
    static partial class AirportConsoleCommands
    {
        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "airport",
                Usage = "[regional | international [heading] [length] [left | right] | preset <id> [heading] [length] [left | right] [level] | presets | parts | check | fuel [disrupt pipeline|road <days>] | convert | owner city|concession | removepart <id> | runways | runway <id> mixed|arrivals|departures | addrunway <offset> [stagger] [level] | handling | handler add licensed|self [name] [#rrggbb] | handler remove <id> | handler colour <id> #rrggbb | yard <id> [handler <id>] [electric <%>] [fleet <%>] | terminal | processors [<kind> <count> [building]] | staff | cargo [room <shed> <kind> <m²> | grade <shed> <grade> | docks <building> [doors]] | inside off|1|2|3 | remove]",
                Help = "Lists the airports, builds one with its runway's middle where the camera looks (a heading in degrees, a length in metres, the terminal to the left or right of the heading), builds a ready-made airport of parts, lists the presets, lists or checks the parts of the airport there, converts an old airport there to parts, sets who runs it, takes a part away, lists its ground handlers and vehicle yards, licenses or withdraws a handler or sets its colour, sets a yard's handler, electric share and fleet, shows its terminal's capacity link by link, sets how many desks, lanes, belts or shops a terminal hall has, lists its staff by employer, shows its cargo and sets a cargo shed's rooms, grade and truck docks, draws the terminals open to show their inside, or closes the one there.",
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
                    float3 at = ViewCentre();
                    if (AirportEditor.Book(Em).FindAt(at.x, at.z) == null)
                    {
                        return Translations.T("No airport where the camera looks.");
                    }

                    CommandQueue.Enqueue(new RemoveAirportCommand(at.xz));
                    return Translations.T("Closing the airport where the camera looks.");
                }

                case "presets":
                    return Presets();
                case "preset":
                {
                    if (args.Length < 2 || AirportPresets.Find(args[1]) == null)
                    {
                        return Presets();
                    }

                    bool level = TakeLevel(ref args);
                    if (!Numbers(args, 2, out float heading, out float length, out int side, out string bad))
                    {
                        return bad;
                    }

                    return PlacePreset(AirportPresets.Find(args[1]), ViewCentre().xz, heading, length, side, level);
                }

                case "parts":
                case "check":
                case "fuel":
                case "convert":
                case "owner":
                case "removepart":
                case "runways":
                case "runway":
                case "addrunway":
                case "handling":
                case "handler":
                case "yard":
                case "terminal":
                case "processors":
                case "staff":
                case "cargo":
                {
                    float3 at = ViewCentre();
                    Airport a = AirportEditor.Book(Em).FindAt(at.x, at.z);
                    if (a == null)
                    {
                        return Translations.T("No airport where the camera looks.");
                    }

                    return IsHandling(word) ? Handling(word, a, args) : IsTerminal(word) ? Terminal(word, a, args) : word == "cargo" ? Cargo(a, args) : Here(word, a, args);
                }

                case "inside":
                    return Inside(args);
                case "regional":
                case "international":
                {
                    AirportType type = Airports.Type("airport." + word);
                    float heading = 0f, length = 0f;
                    int side = 1;
                    if (args.Length > 1 && !float.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out heading))
                    {
                        // TRANSLATORS: Console output in the airport console commands. {0} is the args
                        return Translations.T("'{0}' is not a number.", args[1]);
                    }

                    if (args.Length > 2 && !float.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out length))
                    {
                        // TRANSLATORS: Console output in the airport console commands. {0} is the args
                        return Translations.T("'{0}' is not a number.", args[2]);
                    }

                    if (args.Length > 3)
                    {
                        side = args[3].ToLowerInvariant() == "left" ? -1 : 1;
                    }

                    return Place(type, ViewCentre().xz, heading, length, side);
                }

                default:
                    return Translations.T("Use: airport, airport regional|international [heading] [length] [left|right], airport preset <id> [heading] [length] [left|right] [level], airport presets|parts|check|convert, airport owner city|concession, airport removepart <id>, airport runways, airport runway <id> mixed|arrivals|departures, airport addrunway <offset> [stagger] [level], airport terminal|processors|staff|cargo, airport inside off|1|2|3, or airport remove.");
            }
        }

        /// <summary>Takes the word "level" (level the ground first, issue #1429) out of the arguments, wherever it stands after the first; whether it was there.</summary>
        static bool TakeLevel(ref string[] args)
        {
            int at = System.Array.FindIndex(args, 1, a => string.Equals(a, "level", System.StringComparison.OrdinalIgnoreCase));
            if (at < 0) return false;
            var rest = new System.Collections.Generic.List<string>(args);
            rest.RemoveAt(at);
            args = rest.ToArray();
            return true;
        }

        /// <summary>The heading, length and side from <paramref name="args"/> from <paramref name="from"/> on.</summary>
        static bool Numbers(string[] args, int from, out float heading, out float length, out int side, out string bad)
        {
            heading = 0f;
            length = 0f;
            side = 1;
            bad = null;
            if (args.Length > from && !float.TryParse(args[from], NumberStyles.Float, CultureInfo.InvariantCulture, out heading))
            {
                // TRANSLATORS: Console output in the airport console commands. {0} is the args
                bad = Translations.T("'{0}' is not a number.", args[from]);
                return false;
            }

            if (args.Length > from + 1 && !float.TryParse(args[from + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out length))
            {
                // TRANSLATORS: Console output in the airport console commands. {0} is the args
                bad = Translations.T("'{0}' is not a number.", args[from + 1]);
                return false;
            }

            if (args.Length > from + 2)
            {
                side = args[from + 2].ToLowerInvariant() == "left" ? -1 : 1;
            }

            return true;
        }

        static string Presets()
        {
            var sb = new StringBuilder();
            foreach (AirportPreset p in AirportPresets.All)
            {
                AirportPlan plan = AirportPresets.Build(p, new AirportRunway(0f, 0f, 90f, p.DefaultRunwayM, 45f, 0f, 0f), 1);
                // TRANSLATORS: Console output in the airport console commands. {0} is a preset's id; {1} its name; {2} to {4} runway lengths in metres; {3} the default; {5} the number of parts; {6} an amount of money
                sb.Append(Translations.T("{0}: {1}, runway {2} to {4} m ({3} m), {5} parts, about {6}.",
                    p.Id, Translations.T(p.Name), p.MinRunwayM, p.DefaultRunwayM, p.MaxRunwayM, plan.Parts.Count, MunicipalBudget.Money(plan.CostCents)));
                sb.Append('\n');
            }

            return sb.ToString().TrimEnd();
        }

        static string PlacePreset(AirportPreset preset, float2 at, float heading, float length, int side, bool level)
        {
            string check = AirportEditor.CheckPreset(Em, preset, at, heading, length, side, Core.GameSession.IsScenarioEditor, level, out AirportLayout layout, out AirportEditor.Levelling levelling);
            if (check != null)
            {
                return Translations.T(check);
            }

            CommandQueue.Enqueue(new PlaceAirportPresetCommand(preset.Id, at, heading, length, side, Core.GameSession.IsScenarioEditor, level));
            AirportCapacity c = AirportReview.Capacity(layout);
            // TRANSLATORS: Console output in the airport console commands. {0} is the airport's name; {1} is a name (of the runway); {2} is the length m; {3} is the stands; {4} is the passengers per year; {5} is an amount of money
            return Translations.T("Building a {0}: runway {1}, {2:0} m, {3} stands, about {4} passengers a year, for {5}.",
                Translations.T(preset.Name), layout.Runway.Name, layout.Runway.LengthM, layout.Stands.Count, c.PassengersPerYear,
                MunicipalBudget.Money(layout.Plan.CostCents + (levelling?.Cents ?? 0)));
        }

        /// <summary>
        /// An airport of parts' runways (issue #1419): each with its part's
        /// number, designators, length and use, then how each pair works together
        /// and the movements an hour they make.
        /// </summary>
        static string Runways(Airport a)
        {
            AirportLayout layout = a.WholeLayout;
            var sb = new StringBuilder();
            IReadOnlyList<LaidRunway> all = layout.Runways;
            IReadOnlyList<RunwayEnd> ends = layout.RunwayEnds;
            for (int i = 0; i < all.Count; i++)
            {
                LaidRunway r = all[i];
                string names = ends.Count > 2 * i + 1 ? ends[2 * i].Designator + "/" + ends[2 * i + 1].Designator : "";
                // TRANSLATORS: Console output of airport runways. {0} is a part's number; {1} the runway's designators (as 09L/27R); {2} its length, m; {3} mixed, arrivals or departures (not translated)
                sb.Append(Translations.T("{0}: {1}, {2:0} m, {3}", r.PartId, names, r.Geometry.LengthM, r.Use.ToString().ToLowerInvariant())).Append('\n');
            }

            for (int i = 0; i < all.Count; i++)
            {
                for (int j = i + 1; j < all.Count; j++)
                {
                    RunwayPair pair = RunwayLayout.Pair(all[i].ToFlightRunway(), all[j].ToFlightRunway());
                    // TRANSLATORS: Console output of airport runways. {0} and {1} are runway part numbers; {2} how they work together (not translated: Independent, Segregated, Dependent, Departures, Close, TooClose, Crossing, Converging); {3} metres apart
                    sb.Append(Translations.T("{0} and {1}: {2}, {3:0} m apart", all[i].PartId, all[j].PartId, pair.Link, pair.SeparationM)).Append('\n');
                }
            }

            AirportCapacity c = AirportReview.Capacity(layout);
            // TRANSLATORS: Console output of airport runways. {0} is take-offs and landings an hour of all the runways together
            sb.Append(Translations.T("Runway movements: {0} an hour.", c.RunwayMovementsPerHour));
            return sb.ToString();
        }

        /// <summary>The commands on the airport where the camera looks.</summary>
        static string Here(string word, Airport a, string[] args)
        {
            switch (word)
            {
                case "convert":
                    if (!a.IsLegacy)
                    {
                        return Translations.T("This airport is already built from parts.");
                    }

                    CommandQueue.Enqueue(new ConvertAirportCommand(a.Number));
                    // TRANSLATORS: Console output in the airport console commands. {0} is the airport's number
                    return Translations.T("Converting airport {0} to parts.", a.Number);
                case "owner":
                {
                    string who = args.Length > 1 ? args[1].ToLowerInvariant() : "";
                    if (who != "city" && who != "concession")
                    {
                        return Translations.T("Use: airport owner city|concession.");
                    }

                    CommandQueue.Enqueue(new SetAirportOwnershipCommand(a.Number, who == "city" ? AirportOwnership.City : AirportOwnership.Concession));
                    return who == "city"
                        // TRANSLATORS: Console output in the airport console commands. {0} is the airport's number
                        ? Translations.T("The city runs airport {0}.", a.Number)
                        // TRANSLATORS: Console output in the airport console commands. {0} is the airport's number
                        : Translations.T("A concession runs airport {0}.", a.Number);
                }

                case "removepart":
                {
                    if (args.Length < 2 || !int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int id))
                    {
                        return Translations.T("Use: airport removepart <id>.");
                    }

                    CommandQueue.Enqueue(new RemoveAirportPartCommand(a.Number, id));
                    // TRANSLATORS: Console output in the airport console commands. {0} is a part's number; {1} the airport's
                    return Translations.T("Taking part {0} away from airport {1}.", id, a.Number);
                }
            }

            if (a.IsLegacy)
            {
                return Translations.T("This airport has the old fixed layout: airport convert turns it into parts.");
            }

            switch (word)
            {
                case "runways":
                    return Runways(a);
                case "runway":
                {
                    RunwayUse use = args.Length > 2 ? args[2].ToLowerInvariant() switch
                    {
                        "mixed" => RunwayUse.Mixed,
                        "arrivals" => RunwayUse.Arrivals,
                        "departures" => RunwayUse.Departures,
                        _ => (RunwayUse)255,
                    } : (RunwayUse)255;
                    if (args.Length < 3 || !int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) || (int)use == 255)
                    {
                        return Translations.T("Use: airport runway <id> mixed|arrivals|departures.");
                    }

                    CommandQueue.Enqueue(new SetRunwayUseCommand(a.Number, id, use));
                    // TRANSLATORS: Console output in the airport console commands. {0} is a runway part's number; {1} the airport's; {2} mixed, arrivals or departures (not translated: the command's word)
                    return Translations.T("Runway {0} of airport {1} now takes {2}.", id, a.Number, args[2].ToLowerInvariant());
                }

                case "addrunway":
                {
                    bool level = args.Length > 1 && TakeLevel(ref args);
                    // A runway beside the first, offset across it (+ to its right) and staggered along it, as long as it (issue #1419).
                    if (args.Length < 2 || !float.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float offset))
                    {
                        return Translations.T("Use: airport addrunway <offset> [stagger] [level].");
                    }

                    float stagger = 0f;
                    if (args.Length > 2) float.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out stagger);
                    AirportRunway rw = a.Runway;
                    var part = new AirportPart { Kind = AirportPartKind.Runway, Letter = a.Plan.First(AirportPartKind.Runway)?.Letter ?? CodeLetter.C };
                    rw.ToWorld(-rw.LengthM * 0.5f + stagger, offset, out float x0, out float z0);
                    rw.ToWorld(rw.LengthM * 0.5f + stagger, offset, out float x1, out float z1);
                    part.Points.Add((x0, z0));
                    part.Points.Add((x1, z1));
                    string reason = AirportEditor.CheckPart(Em, a, part, Core.GameSession.IsScenarioEditor, level, out AirportEditor.Levelling levelling);
                    if (reason != null)
                    {
                        return Translations.T(reason);
                    }

                    CommandQueue.Enqueue(new AddAirportPartCommand(a.Number, part, Core.GameSession.IsScenarioEditor, level));
                    // TRANSLATORS: Console output in the airport console commands. {0} is the airport's number; {1} is a price
                    return Translations.T("Adding a runway to airport {0}, for {1}.", a.Number, MunicipalBudget.Money(AirportPartCatalog.PriceCents(part) + (levelling?.Cents ?? 0)));
                }
            }

            var sb = new StringBuilder();
            if (word == "fuel")
            {
                if (args.Length > 1) return FuelDisruption(a, args);
                FuelStatus f = AirportFuel.Status(a.Plan, AirportEditor.Book(Em).Day);
                if (f.Farms == 0)
                {
                    return Translations.T("This airport has no fuel farm: its fuel is not counted.");
                }

                // TRANSLATORS: Console output in the airport console commands. {0} is the fuel farms; {1} the tanks; {2} the stock in m³; {3} the usable storage in m³; {4} the days of cover ('no demand yet' before the first landing); {5} the state of the stock
                sb.Append(Translations.T("{0} fuel farms, {1} tanks: {2} of {3} m³, cover {4} days, {5}.", f.Farms, f.Tanks, f.StockL / 1000, f.CapacityL / 1000,
                    double.IsInfinity(f.CoverDays) ? "-" : f.CoverDays.ToString("0.0", CultureInfo.InvariantCulture), f.Level));
                // TRANSLATORS: Console output in the airport console commands. {0} is the average m³ used a day; {1} the m³ a day the pipelines can bring; {2} the m³ a day the road tankers can bring; {3} the days the tanks have been empty
                sb.Append('\n').Append(Translations.T("Uses {0} m³ a day; pipeline {1} m³, road tankers {2} m³ a day; {3} days empty.", f.DemandPerDayL / 1000, f.PipelineL / 1000, f.RoadL / 1000, f.DryDays));
                // TRANSLATORS: Console output in the airport console commands. {0} is the m³ of fuel a day tank trains can bring
                if (f.RailL > 0) sb.Append('\n').Append(Translations.T("By rail: up to {0} m³ a day.", f.RailL / 1000));
                AppendFuelSupply(sb, a);
                return sb.ToString();
            }

            if (word == "parts")
            {
                foreach (AirportPart p in a.Plan.Parts)
                {
                    // TRANSLATORS: Console output in the airport console commands. {0} is a part's number; {1} its kind; {2} its letter; {3} its price
                    sb.Append(Translations.T("{0}: {1} {2}, {3}", p.Id, p.Kind, p.Letter, MunicipalBudget.Money(p.CostCents)));
                    if (!p.IsOpenOn(AirportEditor.Book(Em).Day))
                    {
                        // TRANSLATORS: Console output in the airport console commands: the part is still being built.
                        sb.Append(Translations.T(" (being built)"));
                    }

                    sb.Append('\n');
                }

                return sb.ToString().TrimEnd();
            }

            System.Collections.Generic.List<AirportFinding> findings = WithFuelSurroundings(a, AirportReview.Check(a.WholeLayout));
            findings.AddRange(AirportEditor.GradientFindings(a.WholeLayout)); // issue #1429
            foreach (AirportFinding f in findings)
            {
                sb.Append(f.Level == FindingLevel.Refuse ? "✗ " : "! ").Append(Translations.T(f.Message, f.Args));
                // TRANSLATORS: Console output in the airport console commands. {0} is a part's number
                if (f.PartId != 0) sb.Append(Translations.T(" (part {0})", f.PartId));
                sb.Append('\n');
            }

            FireCover fire = AirportReview.Fire(a.Layout, AirportEditor.Book(Em).Day);
            // TRANSLATORS: Console output in the airport console commands. {0} is the fire category; {1} seconds to the runway's far end
            sb.Append(Translations.T("Fire cover: category {0}, {1:0} s to the runway.", fire.Category, fire.DriveSeconds));
            return sb.ToString().TrimEnd();
        }

        static string Place(AirportType type, float2 at, float heading, float length, int side)
        {
            string check = AirportEditor.Check(Em, type, at, heading, length, side, Core.GameSession.IsScenarioEditor, out AirportLayout layout);
            if (check != null)
            {
                return Translations.T(check);
            }

            CommandQueue.Enqueue(new PlaceAirportCommand(type.Id, at, heading, length, side));
            AirportCapacity c = Airports.Capacity(type, (int)layout.Runway.LengthM, layout.Runway.Elevation);
            // TRANSLATORS: Console output in the airport console commands. {0} is the t; {1} is a name (of the runway); {2} is the length m; {3} is the stands; {4} is the passengers per year; {5} is an amount of money
            return Translations.T("Building a {0}: runway {1}, {2:0} m, {3} stands, about {4} passengers a year, for {5}.",
                Translations.T(type.Name), layout.Runway.Name, layout.Runway.LengthM, type.Stands, c.PassengersPerYear,
                MunicipalBudget.Money(Airports.BuildCostCents(type, (int)layout.Runway.LengthM)));
        }

        static string List()
        {
            var sb = new StringBuilder();
            foreach (Airport a in AirportEditor.Book(Em).All)
            {
                AirportType type = a.Type;
                if (type == null)
                {
                    continue;
                }

                AirportCapacity c = a.Capacity;
                int stands = a.IsLegacy ? type.Stands : a.Layout?.Stands.Count ?? 0;
                // TRANSLATORS: Console output in the airport console commands. {0} is the t; {1} is the number; {2} is a name (of the runway); {3} is the length m; {4} is the centre x; {5} is the centre z; {6} is the stands; {7} is the passengers per hour; {8} is the passengers per year; {9} is the limit name
                sb.Append(Translations.T("{0} {1}: runway {2}, {3:0} m at {4:0}, {5:0}; {6} stands; {7} passengers an hour, {8} a year (limited by the {9}).",
                    Translations.T(type.Name), a.Number, a.Runway.Name, a.Runway.LengthM, a.Runway.CentreX, a.Runway.CentreZ, stands,
                    c.PassengersPerHour, c.PassengersPerYear, LimitName(c.Limit)));
                sb.Append('\n');
            }

            return sb.Length == 0 ? Translations.T("No airports yet.") : sb.ToString().TrimEnd();
        }

        static string LimitName(AirportLimit limit) => limit switch
        {
            // TRANSLATORS: Console output in the airport console commands. Short text: keep the translation short too
            AirportLimit.Runway => Translations.T("runway"),
            // TRANSLATORS: Console output in the airport console commands. Short text: keep the translation short too
            AirportLimit.Stands => Translations.T("stands"),
            // TRANSLATORS: Console output in the airport console commands: no parallel taxiway limits it. Short text: keep the translation short too
            AirportLimit.Taxiways => Translations.T("taxiways"),
            // TRANSLATORS: Console output in the airport console commands: no control tower limits it. Short text: keep the translation short too
            AirportLimit.Tower => Translations.T("missing tower"),
            // TRANSLATORS: Console output in the airport console commands: no airliner can use it. Short text: keep the translation short too
            AirportLimit.Aircraft => Translations.T("aircraft it can take"),
            // TRANSLATORS: Console output in the airport console commands. Short text: keep the translation short too
            _ => Translations.T("terminal"),
        };

        static float3 ViewCentre()
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                return float3.zero;
            }

            var ray = new Ray(camera.transform.position, camera.transform.forward);
            if (MapSession.HasMap && MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit))
            {
                return new float3(hit.x, 0f, hit.z);
            }

            var ground = new Plane(Vector3.up, Vector3.zero);
            return ground.Raycast(ray, out float distance) ? (float3)ray.GetPoint(distance) : new float3(camera.transform.position.x, 0f, camera.transform.position.z);
        }
    }
}
