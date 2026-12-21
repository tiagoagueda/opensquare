using System;
using System.Globalization;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Simulation.Roads;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>
    /// The <c>movable</c> console command (#39): lists the movable bridges with
    /// their state and counts, opens one, and sets its opening rules (through
    /// the command queue, as the traffic office's orders).
    /// </summary>
    public static class MovableBridgeConsole
    {
        public static void Register() => ConsoleCommands.Register(new ConsoleCommand
        {
            Name = "movable",
            Usage = "[<n> open | <n> request | <n> timetable <hh:mm> [<hh:mm>...] | <n> ban <hh:mm>-<hh:mm> [...] | <n> rushhour | <n> noban | <n> trains on|off | <n> emergency on|off]",
            Help = "Lists the movable bridges (bascule, swing, lift) with how open each is, its openings, the traffic held and the boats through; opens one once, or sets when it opens: on request, to a timetable, never in bans or the rush hours, holding back for trains and emergency vehicles.",
            Run = Run,
        });

        // After the console's own commands (SubsystemRegistration).
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void RegisterAtStart() => Register();

        static string Run(string[] args)
        {
            MovableBridges bridges = MovableBridgeSession.Bridges;
            if (args.Length == 0) return List(bridges);
            if (!int.TryParse(args[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) || bridges.Find(id) == null)
            {
                // TRANSLATORS: Console output in the movable bridge console. {0} is the args
                return Translations.T("There is no movable bridge {0}.", args[0]);
            }

            MovableBridge b = bridges.Find(id);
            var at = new float3(b.Site.X, b.Site.Y, b.Site.Z);
            if (args.Length == 1) return Describe(b);
            OpeningRules rules = b.Rules.Clone();
            switch (args[1].ToLowerInvariant())
            {
                case "open":
                    CommandQueue.Enqueue(new OpenMovableBridgeCommand(at));
                    // TRANSLATORS: Console output in the movable bridge console. {0} is a value
                    return Translations.T("Movable bridge {0} will open.", id);
                case "request":
                    rules.OnRequest = true;
                    break;
                case "timetable":
                    rules.OnRequest = false;
                    rules.Timetable.Clear();
                    for (int i = 2; i < args.Length; i++)
                    {
                        if (!TryMinute(args[i], out int m)) return Translations.T("Times are hh:mm, such as 10:30.");
                        rules.Timetable.Add(m);
                    }

                    break;
                case "ban":
                    rules.Bans.Clear();
                    for (int i = 2; i < args.Length; i++)
                    {
                        string[] ends = args[i].Split('-');
                        if (ends.Length != 2 || !TryMinute(ends[0], out int from) || !TryMinute(ends[1], out int to))
                        {
                            return Translations.T("Bans are hh:mm-hh:mm, such as 07:30-09:30.");
                        }

                        rules.Bans.Add((from, to));
                    }

                    break;
                case "rushhour":
                    rules.Bans = OpeningRules.RushHourBan().Bans;
                    break;
                case "noban":
                    rules.Bans.Clear();
                    break;
                case "trains":
                case "emergency":
                    if (args.Length < 3 || (args[2] != "on" && args[2] != "off")) return Translations.T("Say on or off.");
                    if (args[1].ToLowerInvariant() == "trains") rules.TrainPriority = args[2] == "on";
                    else rules.EmergencyPriority = args[2] == "on";
                    break;
                default:
                    // TRANSLATORS: Console output in the movable bridge console. {0} is the args
                    return Translations.T("Unknown: {0}.", args[1]);
            }

            CommandQueue.Enqueue(new SetMovableBridgeRulesCommand(at, rules));
            // TRANSLATORS: Console output in the movable bridge console. {0} is a value
            return Translations.T("Movable bridge {0}: new opening rules.", id);
        }

        static bool TryMinute(string text, out int minute)
        {
            minute = 0;
            string[] hm = (text ?? string.Empty).Split(':');
            if (hm.Length != 2 || !int.TryParse(hm[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int h) ||
                !int.TryParse(hm[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int m) || h < 0 || h > 23 || m < 0 || m > 59)
            {
                return false;
            }

            minute = h * 60 + m;
            return true;
        }

        static string List(MovableBridges bridges)
        {
            if (bridges.Count == 0) return Translations.T("There are no movable bridges.");
            var text = new StringBuilder();
            foreach (MovableBridge b in bridges.All)
            {
                if (text.Length > 0) text.Append('\n');
                text.Append(Describe(b));
            }

            return text.ToString();
        }

        static string Describe(MovableBridge b)
        {
            string kind = b.Site.Kind switch
            {
                // TRANSLATORS: Console output in the movable bridge console. Short text: keep the translation short too
                MovableKind.Bascule => Translations.T("bascule"),
                // TRANSLATORS: Console output in the movable bridge console. Short text: keep the translation short too
                MovableKind.Swing => Translations.T("swing"),
                // TRANSLATORS: Console output in the movable bridge console. Short text: keep the translation short too
                MovableKind.VerticalLift => Translations.T("vertical lift"),
                _ => "?",
            };
            string phase = b.Phase switch
            {
                // TRANSLATORS: Console output in the movable bridge console. Short text: keep the translation short too
                MovablePhase.Warning => Translations.T("barriers down"),
                // TRANSLATORS: Console output in the movable bridge console. Short text: keep the translation short too
                MovablePhase.Opening => Translations.T("opening"),
                // TRANSLATORS: Console output in the movable bridge console. Short text: keep the translation short too
                MovablePhase.Open => Translations.T("open"),
                // TRANSLATORS: Console output in the movable bridge console. Short text: keep the translation short too
                MovablePhase.Closing => Translations.T("closing"),
                // TRANSLATORS: Console output in the movable bridge console. Short text: keep the translation short too
                _ => Translations.T("shut"),
            };
            // TRANSLATORS: Console output in the movable bridge console. Short text: keep the translation short too
            string open = float.IsPositiveInfinity(b.Site.OpenClearance) ? Translations.T("unlimited") : $"{b.Site.OpenClearance:0.#} m";
            // TRANSLATORS: "on request": Console output in the movable bridge console. Short text: keep the translation short too | "timetable": Console output in the movable bridge console. Short text: keep the translation short too
            string rules = b.Rules.OnRequest ? Translations.T("on request") : Translations.T("timetable");
            // TRANSLATORS: Console output in the movable bridge console. {0} is a value; {1} is the kind; {2} is the round; {3} is the phase; {4} is the round; {5} is the closed clearance; {6} is the open; {7} is the rules; {8} is the count; {9} is the openings; {10} is the stopped seconds; {11} is the boats passed; {12} is the count; {13} is the vehicle seconds held; {14} is the peak held
            return Translations.T("{0}: {1}, {2} m, {3} ({4} %) · headroom {5:0.#} m shut, {6} open · {7}, {8} bans · {9} openings, road shut {10} min, {11} boats through, {12} waiting, traffic held {13} vehicle-minutes (at most {14})",
                b.Id, kind, Math.Round(b.Site.Span), phase, Math.Round(b.Openness * 100f), b.Site.ClosedClearance, open, rules, b.Rules.Bans.Count,
                b.Openings, b.StoppedSeconds / 60, b.BoatsPassed, b.Requests.Count, b.VehicleSecondsHeld / 60, b.PeakHeld);
        }
    }
}
