using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// The <c>sea</c> console command (issue #1424; docs/COMMANDS.md, docs/AVIATION.md "Seaplane
    /// bases"): the seaplane bases and lines, building a ready-made base where the camera looks,
    /// checking the base there, and opening and closing lines. The twin of <c>heli</c>.
    /// </summary>
    static class SeaplaneConsoleCommands
    {
        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "sea",
                Usage = "[presets | preset <id> [heading] [length] [left | right] | check | night on|off | remove <base> | line <from base> <to base> [<type>] | closeline <number>]",
                Help = "Lists the seaplane bases and lines, lists the ready-made bases, builds one with its first waterlane's middle where the camera looks (a heading in degrees, a length in metres, the shore to the left or right of the heading), checks the base there (the water's depth, the waterlane's length and width, the shipping channels), turns its night flights on or off, takes a base down, opens a line between two bases or closes one.",
                Run = Run,
            });
        }

        static EntityManager Em => World.DefaultGameObjectInjectionWorld.EntityManager;

        static string Run(string[] args)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            SeaplaneSystem system = SeaplaneSystem.Of(world);
            if (system == null)
            {
                return Translations.T("No city is open.");
            }

            string word = args.Length > 0 ? args[0].ToLowerInvariant() : "list";
            switch (word)
            {
                case "presets":
                    return Presets();
                case "preset":
                {
                    AirportPreset preset = args.Length > 1 ? SeaplanePresets.Find(args[1]) : null;
                    if (preset == null) return Presets();
                    float heading = 0f, length = 0f;
                    int side = 1;
                    for (int i = 2; i < args.Length; i++)
                    {
                        string a = args[i].ToLowerInvariant();
                        if (a == "left") side = -1;
                        else if (a == "right") side = 1;
                        else if (!float.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out float v))
                        {
                            // TRANSLATORS: Console output in the sea console commands. {0} is what was typed
                            return Translations.T("'{0}' is not a number.", a);
                        }
                        else if (i == 2) heading = v;
                        else length = v;
                    }

                    float2 at = ViewCentre().xz;
                    string why = SeaplaneSystem.CheckPreset(Em, preset, at, heading, length, side, Core.GameSession.IsScenarioEditor, out SeaplaneBase b);
                    if (why != null) return Translations.T(why);
                    CommandQueue.Enqueue(new PlaceSeaplaneBaseCommand(preset.Id, at, heading, length, side));
                    // TRANSLATORS: Console output in the sea console commands. {0} is the base's name; {1} is the waterlane's length m; {2} is the berths; {3} is an amount of money
                    return Translations.T("Building a {0}: waterlane {1:0} m, {2} berths, for {3}.", Translations.T(preset.Name), b.LongestLaneM, b.Berths, MunicipalBudget.Money(SeaplanePartCatalog.PlanPriceCents(b)));
                }

                case "check":
                case "night":
                case "remove":
                {
                    float3 at = ViewCentre();
                    SeaplaneBase here = system.Book.Nearest(at.x, at.z, 1_500f);
                    if (word == "remove")
                    {
                        if (args.Length != 2 || !int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int number)) return Translations.T("Use: sea remove <base>.");
                        CommandQueue.Enqueue(new RemoveSeaplaneBaseCommand(number));
                        // TRANSLATORS: Console output in the sea console commands. {0} is the base's number
                        return Translations.T("Closing seaplane base {0}.", number);
                    }

                    if (here == null) return Translations.T("No seaplane base where the camera looks.");
                    if (word == "night")
                    {
                        if (args.Length != 2 || (args[1] != "on" && args[1] != "off")) return Translations.T("Use: sea night on|off.");
                        here.NightOps = args[1] == "on";
                        system.Book.Touch();
                        return here.NightOps ? Translations.T("Night flights are on at this base: its lines may fly after dark when both bases are lit.") : Translations.T("Night flights are off at this base: day only.");
                    }

                    List<AirportFinding> found = SeaplaneReview.Check(here, SeaplaneSystem.DepthAt, SeaplaneSystem.Channels(), SeaplaneSystem.NeedsOfAsset(here.DesignAircraft));
                    if (found.Count == 0) return Translations.T("Nothing wrong with this seaplane base.");
                    var sb = new StringBuilder();
                    foreach (AirportFinding f in found) sb.Append(f.Level == FindingLevel.Refuse ? "! " : "- ").Append(Translations.T(f.Message, f.Args)).Append('\n');
                    return sb.ToString().TrimEnd();
                }

                case "line":
                {
                    if (args.Length < 3 || !int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int from)
                        || !int.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int to))
                    {
                        return Translations.T("Use: sea line <from base> <to base> [<type>].");
                    }

                    string type = args.Length > 3 ? args[3] : TransportContent.Current.SeaplaneServices.All.FirstOrDefault()?.Id;
                    CommandQueue.Enqueue(new AddSeaplaneLineCommand(type, from, to));
                    // TRANSLATORS: Console output in the sea console commands. {0} is the from base; {1} is the to base
                    return Translations.T("Opening a seaplane line between bases {0} and {1}.", from, to);
                }

                case "closeline":
                    if (args.Length != 2 || !int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int line)) return Translations.T("Use: sea closeline <number>.");
                    CommandQueue.Enqueue(new RemoveSeaplaneLineCommand(line));
                    // TRANSLATORS: Console output in the sea console commands. {0} is the line's number
                    return Translations.T("Closing seaplane line {0}.", line);

                default:
                    return List(system);
            }
        }

        static string Presets()
        {
            var sb = new StringBuilder();
            foreach (AirportPreset p in SeaplanePresets.All)
            {
                // TRANSLATORS: Console output in the sea console commands. {0} is the preset's id; {1} is its name; {2} is the waterlanes; {3} is the berths
                sb.Append(Translations.T("{0}: {1}, {2} waterlanes, {3} berths", p.Id, Translations.T(p.Name), p.Lanes, p.Berths)).Append('\n');
            }

            return sb.ToString().TrimEnd();
        }

        static string List(SeaplaneSystem system)
        {
            if (system.Book.Count == 0) return Translations.T("No seaplane bases. Use: sea preset <id>.");
            var sb = new StringBuilder();
            foreach (SeaplaneBase b in system.Book.Bases)
            {
                (float x, float z) = b.Middle;
                // TRANSLATORS: Added after a seaplane base's line in the sea console command's list when the base is lit for flights after dark.
                string night = b.NightOps ? Translations.T(" · night flights") : string.Empty;
                // TRANSLATORS: Console output in the sea console commands. {0} is the base's number; {1} is its name; {2} is x; {3} is z; {4} is the waterlane m; {5} is the berths; {6} is the night flag
                sb.Append(Translations.T("Base {0}: {1} at {2}, {3} · waterlane {4:0} m, {5} berths{6}", b.Id, string.IsNullOrEmpty(b.Name) ? Translations.T("seaplane base") : b.Name,
                    (int)x, (int)z, b.LongestLaneM, b.Berths, night)).Append('\n');
            }

            foreach (SeaplaneLine l in system.Lines.Lines)
            {
                SeaplaneServiceType t = TransportContent.Current.SeaplaneServices.Find(l.TypeId);
                HeliShuttleDay d = l.Stats.LastDay;
                // TRANSLATORS: Console output in the sea console commands. {0} is the line's number; {1} is the type; {2} is the from base; {3} is the to base; {4} is the not-flying note; {5} is the departures; {6} is the passengers; {7} is the fares; {8} is the costs
                sb.Append(Translations.T("Line {0}: {1}, bases {2} to {3}{4} · last day {5} flights, {6} passengers, {7} in fares, {8} in costs",
                    l.Number, t != null ? Translations.T(t.Name) : l.TypeId, l.FromBase, l.ToBase, l.Flying ? string.Empty : Translations.T(" (not flying)"),
                    d.Departures, d.Passengers, MunicipalBudget.Money(d.FareCents), MunicipalBudget.Money(d.CostCents))).Append('\n');
            }

            return sb.ToString().TrimEnd();
        }

        static float3 ViewCentre()
        {
            Camera camera = Camera.main;
            if (camera == null) return float3.zero;
            var ray = new Ray(camera.transform.position, camera.transform.forward);
            if (MapSession.HasMap && MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit)) return new float3(hit.x, 0f, hit.z);
            return float3.zero;
        }
    }
}
