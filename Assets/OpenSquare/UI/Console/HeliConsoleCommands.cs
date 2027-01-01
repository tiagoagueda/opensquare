using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>
    /// The <c>heli</c> console command (issue #425; docs/COMMANDS.md, docs/TRANSIT.md
    /// "Passenger helicopters"): the pads, the shuttle lines and their days, and
    /// opening and closing a line between two pads.
    /// </summary>
    static class HeliConsoleCommands
    {
        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "heli",
                Usage = "[pads | ports | presets | place <preset> <x> <z> [<heading>] | unplace <x> <z> | corridors | line <from pad> <to pad> [<type>] | remove <number>]",
                Help = "Lists the helicopter shuttle lines, the pads they may use (heliports, rooftop helipads, airports) or the flight corridors drawn, opens a line between two pads, or closes one.",
                Run = Run,
            });
        }

        static string Run(string[] args)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            HeliShuttleSystem system = HeliShuttleSystem.Of(world);
            if (system == null)
            {
                return Translations.T("No city is open.");
            }

            string word = args.Length > 0 ? args[0].ToLowerInvariant() : "list";
            switch (word)
            {
                case "pads":
                {
                    Dictionary<long, HeliPad> pads = system.Pads(world.EntityManager, out int airport);
                    if (pads.Count == 0) return Translations.T("No helipads: place a heliport (props, core.europe-airports) or a building with a rooftop helipad.");
                    var sb = new StringBuilder();
                    foreach (HeliPad p in pads.Values.OrderBy(p => p.Id))
                    {
                        // TRANSLATORS: Console output in the heli console commands. {0} is a value; {1} is a value; {2} is a value; {3} is the airport; {4} is the passengers
                        sb.Append(Translations.T("Pad {0} at {1}, {2}{3}{4}", p.Id, ((int)p.X).ToString(CultureInfo.InvariantCulture), ((int)p.Z).ToString(CultureInfo.InvariantCulture),
                            // TRANSLATORS: Console output in the heli console commands. Short text: keep the translation short too
                            p.Airport ? Translations.T(" (the airport)") : string.Empty, p.Passengers ? string.Empty : Translations.T(" (emergency services only)")));
                        // TRANSLATORS: Console output in the heli console commands, after a pad: it is in a dense part of the town, where only helicopters with two engines may fly. Short text: keep the translation short too
                        if (p.Congested) sb.Append(Translations.T(" (congested area)"));
                        sb.Append('\n');
                    }

                    return sb.ToString().TrimEnd();
                }

                case "presets":
                {
                    // The ready-made heliports and vertiports (#1423).
                    var sb = new StringBuilder();
                    foreach (AirportPreset p in AirportPresets.Heliports)
                    {
                        // TRANSLATORS: Console output in the heli console commands. {0} is the preset's id; {1} is its name; {2} is the number of pads; {3} is the design helicopter's length in metres
                        sb.Append(Translations.T("{0}: {1}, {2} pads for helicopters of {3} m", p.Id, Translations.T(p.Name), p.Pads, ((int)p.PadDM).ToString(CultureInfo.InvariantCulture))).Append('\n');
                    }

                    return sb.ToString().TrimEnd();
                }

                case "ports":
                {
                    if (system.Heliports.Count == 0) return Translations.T("No heliports or vertiports built from parts. Use: heli place <preset> <x> <z>.");
                    var sb = new StringBuilder();
                    foreach (Heliport h in system.Heliports.All)
                    {
                        // TRANSLATORS: Console output in the heli console commands. {0} is the heliport's number; {1} is its preset's id; {2} is the number of pads; {3} is the x coordinate; {4} is the z coordinate
                        sb.Append(Translations.T("Heliport {0}: {1}, {2} pads at {3}, {4}", h.Number, h.PresetId, h.Plan.Count(AirportPartKind.HeliPad),
                            ((int)h.At.x).ToString(CultureInfo.InvariantCulture), ((int)h.At.z).ToString(CultureInfo.InvariantCulture))).Append('\n');
                        foreach (AirportFinding f in HeliportReview.Check(h.Plan)) sb.Append("  ").Append(f.English).Append('\n');
                    }

                    return sb.ToString().TrimEnd();
                }

                case "place":
                {
                    if (args.Length < 4 || AirportPresets.Find(args[1])?.Kind != AirportPresetKind.Heliport
                        || !float.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float px) || !float.TryParse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float pz))
                    {
                        return Translations.T("Use: heli place <preset> <x> <z> [<heading>] (heli presets lists them).");
                    }

                    float heading = 0f;
                    if (args.Length > 4 && !float.TryParse(args[4], NumberStyles.Float, CultureInfo.InvariantCulture, out heading)) return Translations.T("Use: heli place <preset> <x> <z> [<heading>] (heli presets lists them).");
                    CommandQueue.Enqueue(new PlaceHeliportCommand(args[1], new float2(px, pz), heading));
                    // TRANSLATORS: Console output in the heli console commands. {0} is the preset's id; {1} is the x coordinate; {2} is the z coordinate
                    return Translations.T("Building heliport {0} at {1}, {2}.", args[1], ((int)px).ToString(CultureInfo.InvariantCulture), ((int)pz).ToString(CultureInfo.InvariantCulture));
                }

                case "unplace":
                {
                    if (args.Length != 3 || !float.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float ux) || !float.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float uz))
                    {
                        return Translations.T("Use: heli unplace <x> <z>.");
                    }

                    CommandQueue.Enqueue(new RemoveHeliportCommand(new float2(ux, uz)));
                    return Translations.T("Taking down the heliport there.");
                }

                case "line":
                {
                    if (args.Length < 3 || !long.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long from)
                        || !long.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out long to))
                    {
                        return Translations.T("Use: heli line <from pad> <to pad> [<type>].");
                    }

                    string type = args.Length > 3 ? args[3] : TransportContent.Current.Helicopters.All.FirstOrDefault()?.Id;
                    CommandQueue.Enqueue(new AddHeliLineCommand(type, from, to));
                    // TRANSLATORS: Console output in the heli console commands. {0} is the from; {1} is a value
                    return Translations.T("Opening a helicopter shuttle between pads {0} and {1}.", from, to);
                }

                case "corridors":
                {
                    // The flight corridors the player drew (#425).
                    if (system.Lines.Corridors.Count == 0) return Translations.T("No flight corridors drawn: the lines follow the water and the main roads.");
                    var sb = new StringBuilder();
                    foreach (KeyValuePair<int, List<(float x, float z)>> c in system.Lines.Corridors.All)
                    {
                        // TRANSLATORS: Console output in the heli console commands. {0} is the key; {1} is the count; {2} is a value; {3} is a value
                        sb.Append(Translations.T("Corridor {0}: {1} points from {2}, {3}", c.Key, c.Value.Count,
                            ((int)c.Value[0].x).ToString(CultureInfo.InvariantCulture), ((int)c.Value[0].z).ToString(CultureInfo.InvariantCulture))).Append('\n');
                    }

                    return sb.ToString().TrimEnd();
                }

                case "remove":
                    if (args.Length != 2 || !int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int number))
                    {
                        return Translations.T("Use: heli remove <number>.");
                    }

                    CommandQueue.Enqueue(new RemoveHeliLineCommand(number));
                    // TRANSLATORS: Console output in the heli console commands. {0} is the number
                    return Translations.T("Closing helicopter line {0}.", number);

                default:
                {
                    if (system.Lines.Count == 0) return Translations.T("No helicopter shuttle lines. Use: heli line <from pad> <to pad>.");
                    var sb = new StringBuilder();
                    Dictionary<long, HeliPad> pads = system.Pads(world.EntityManager, out _);
                    foreach (HeliLine l in system.Lines.Lines)
                    {
                        HelicopterServiceType t = TransportContent.Current.Helicopters.Find(l.TypeId);
                        HeliShuttleDay d = l.Stats.LastDay;
                        // TRANSLATORS: Console output in the heli console commands. {0} is the number; {1} is the null; {2} is the from pad; {3} is the to pad; {4} is the flying; {5} is the departures; {6} is the passengers; {7} is the airport passengers; {8} is an amount of money; {9} is an amount of money
                        sb.Append(Translations.T("Line {0}: {1}, pads {2} to {3}{4} · last day {5} flights, {6} passengers ({7} to or from planes), {8} in fares, {9} in costs",
                            // TRANSLATORS: Console output in the heli console commands. Short text: keep the translation short too
                            l.Number, t != null ? Translations.T(t.Name) : l.TypeId, l.FromPad, l.ToPad, l.Flying ? string.Empty : Translations.T(" (not flying)"),
                            d.Departures, d.Passengers, d.AirportPassengers, MunicipalBudget.Money(d.FareCents), MunicipalBudget.Money(d.CostCents)));
                        // The town has closed in on one of its pads (#1444): it flies on (#1728).
                        if (HeliLineSet.OutgrownWarning(l, id => pads.TryGetValue(id, out HeliPad p) ? p : (HeliPad?)null, id => TransportContent.Current.Helicopters.Find(id)) is string warning)
                            sb.Append(" · ").Append(Translations.T(warning));
                        // Its way over the town (#425).
                        HeliRoute r = l.Route;
                        if (r != null && r.Ok && r.ViaCorridor) sb.Append(Translations.T(" · round the dense town by a corridor"));
                        // TRANSLATORS: Console output in the heli console commands. {0} is a value
                        else if (r != null && r.Ok && r.High) sb.Append(Translations.T(" · over the dense town at {0} m", (int)r.CruiseM));
                        else if (r != null && !r.Ok) sb.Append(Translations.T(" · no corridor round the dense town"));
                        sb.Append('\n');
                    }

                    return sb.ToString().TrimEnd();
                }
            }
        }
    }
}
