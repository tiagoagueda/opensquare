using System;
using System.Collections.Generic;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// The <c>linetunnel</c> console command (#1763): the tunnels of funiculars, monorails and canals, their entrances and
    /// utility lines; and the words after <c>with</c> that say how a new one's tunnels are built.
    /// </summary>
    static class LineTunnelConsole
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "linetunnel",
                Usage = "[entrance <headwall|sloped|cliff|box|arch> | mouth [auto|cutting|straight] | lines [<line> [on|off]]]",
                // TRANSLATORS: Help of a console command, in the console's list of commands
                Help = "Lists the tunnels of funiculars, monorails and canals. For the one where the camera looks: builds another entrance at its nearer end, changes how the line comes to it, or shows, lays and takes out the utility lines through it (a canal's carries none).",
                Run = Run,
            });
        }

        static string Money(long cents) => DisplayUnits.Money(cents / 100.0);

        static string Run(string[] args)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return Translations.T("No city is open.");
            EntityManager em = world.EntityManager;
            string word = args.Length > 0 ? args[0].ToLowerInvariant() : "list";
            if (word == "list") return List(em);
            float3 at = ViewCentre();
            LineTunnels.Tunnel tunnel = LineTunnels.Find(em, at, 100f);
            if (tunnel == null) return Translations.T("There is no tunnel of a funicular, monorail or canal there.");
            if (word == "entrance" && args.Length == 2) return Entrance(em, tunnel, at, args[1]);
            if (word == "mouth" && args.Length <= 2) return Mouth(em, tunnel, at, args);
            if (word == "lines" && args.Length <= 3) return Lines(em, tunnel, args);
            // TRANSLATORS: Console output: how to use the command. The command words are typed as they are: do not translate them
            return Translations.T("Use: linetunnel, linetunnel entrance <headwall|sloped|cliff|box|arch>, linetunnel mouth [auto|cutting|straight] or linetunnel lines [<line> [on|off]].");
        }

        static string List(EntityManager em)
        {
            var sb = new StringBuilder();
            foreach (Entity e in LineTunnels.Lines(em))
            {
                foreach (LineTunnels.Tunnel t in LineTunnels.TunnelsOf(em, e))
                {
                    string what = t.Use == TunnelUse.Funicular ? Translations.T("Funicular tunnel") : t.Use == TunnelUse.Monorail ? Translations.T("Monorail tunnel") : Translations.T("Canal tunnel");
                    // TRANSLATORS: Console output, one tunnel of a funicular, a monorail or a canal. {0} is what it is, such as "Monorail tunnel"; {1} its length; {2} to {5} are map coordinates in metres; {6} and {7} the kinds of its two entrances
                    sb.Append(Translations.T("{0}: {1} from {2:0}, {3:0} to {4:0}, {5:0}; entrances: {6}, {7}.", what, DisplayUnits.Length(t.Length), t.A.x, t.A.z, t.B.x, t.B.z,
                        PortalName(t.PortalA), PortalName(t.PortalB)));
                    if (LineTunnels.UnderConstruction(em, e)) sb.Append(' ').Append(Translations.T("Being dug."));
                    string names = Names(LineTunnels.LinesOf(em, t));
                    // TRANSLATORS: Console output about a tunnel of a funicular or a monorail. {0} is a list of utility lines, such as "Water main, Fibre"
                    if (names.Length > 0) sb.Append(' ').Append(Translations.T("It carries: {0}.", names));
                    sb.Append('\n');
                }
            }

            return sb.Length > 0 ? sb.ToString().TrimEnd() : Translations.T("There are no tunnels of funiculars, monorails or canals.");
        }

        // TRANSLATORS: Console output, in place of the kind of a tunnel's entrance: the tunnel ends at a station below ground. Short text: keep the translation short too
        static string PortalName(TunnelPortalKind kind) => kind == TunnelPortalKind.Auto ? Translations.T("a station below ground") : Translations.T(TunnelPortals.Name(kind));

        static string Names(BoreLineSet lines)
        {
            var names = new List<string>();
            foreach (BoreLine line in BoreLines.In(lines)) names.Add(Translations.T(BoreLines.Name(line)));
            return string.Join(", ", names);
        }

        static string Entrance(EntityManager em, LineTunnels.Tunnel tunnel, float3 at, string word)
        {
            // TRANSLATORS: Console output: the kinds of entrance a tunnel of a funicular, a monorail or a canal may have. The words are typed as they are: do not translate them
            if (!TryEntrance(word, out TunnelPortalKind kind) || kind == TunnelPortalKind.Auto) return Translations.T("Entrances: headwall, sloped, cliff, box, arch.");
            bool atEnd = SetLineTunnelEntranceCommand.AtEnd(tunnel, at);
            string problem = SetLineTunnelEntranceCommand.Check(em, tunnel, atEnd, kind, GameSession.IsScenarioEditor, out long cents, out int days);
            if (problem != null) return Translations.T(problem);
            CommandQueue.Enqueue(new SetLineTunnelEntranceCommand(atEnd ? tunnel.B : tunnel.A, kind));
            return Translations.T("{0}: {1}, {2} days.", Translations.T(TunnelPortals.Name(kind)), Money(cents), days);
        }

        static string Mouth(EntityManager em, LineTunnels.Tunnel tunnel, float3 at, string[] args)
        {
            bool atEnd = SetLineTunnelEntranceCommand.AtEnd(tunnel, at);
            MouthApproach now = LineTunnels.ApproachOf(em, tunnel, atEnd), asked = now == MouthApproach.Straight ? MouthApproach.Cutting : MouthApproach.Straight;
            // TRANSLATORS: Console output: the words after the colon are typed as they are, do not translate them
            if (args.Length > 1 && !TryApproach(args[1], out asked)) return Translations.T("Ways to a tunnel's entrance: auto, cutting, straight.");
            LineMouthChange change = SetLineTunnelMouthCommand.Check(em, tunnel, atEnd, asked, GameSession.IsScenarioEditor);
            string there = Translations.T(TunnelMouthPlacing.Name(now));
            string name = Translations.T(TunnelMouthPlacing.Name(change.Problem == null ? change.To : asked));
            string other = change.Problem != null ? name + ". " + Translations.T(change.Problem) : Translations.T("{0}: {1}, {2} days.", name, Money(change.Cents), change.Days);
            if (args.Length == 1) return there + ". " + other;
            if (change.Problem == null) CommandQueue.Enqueue(new SetLineTunnelMouthCommand(atEnd ? tunnel.B : tunnel.A, asked));
            return other;
        }

        static bool TryApproach(string word, out MouthApproach approach) => Enum.TryParse(word, true, out approach) && Enum.IsDefined(typeof(MouthApproach), approach);

        static string Lines(EntityManager em, LineTunnels.Tunnel tunnel, string[] args)
        {
            BoreLineSet carried = LineTunnels.LinesOf(em, tunnel);
            if (args.Length == 1)
            {
                // TRANSLATORS: Console output about a tunnel of a funicular or a monorail
                string text = carried == BoreLineSet.None ? Translations.T("It carries no utility lines.") : Translations.T("It carries: {0}.", Names(carried));
                BoreLineSet laying = LineTunnels.LinesBeingLaid(em, tunnel);
                return laying == BoreLineSet.None ? text : text + " " + Translations.T("Being laid: {0}.", Names(laying));
            }

            string state = args.Length > 2 ? args[2].ToLowerInvariant() : null;
            if (!BoreLines.TryParse(args[1], out BoreLine line) || (state != null && state != "on" && state != "off"))
            {
                // TRANSLATORS: Console output: how to use the command. The command words are typed as they are: do not translate them
                return Translations.T("Use: linetunnel lines [<line> [on|off]]. Lines: water, sewer, storm, lv, mv, hv, transmission, dc, dc2, gas, heating, fibre, telephone, cable-tv.");
            }

            bool on = state == null ? !carried.Has(line) : state == "on", asState = GovernanceSession.LocalMay(Permissions.StateGrid);
            string name = Translations.T(BoreLines.Name(line));
            string problem = SetLineTunnelLineCommand.Check(em, tunnel, line, on, GameSession.IsScenarioEditor, asState, out long cents, out int days, out BoreLineWorks works);
            if (problem != null) return Translations.T("{0}. {1}", name, Translations.T(problem));
            string closed = days <= 0 ? string.Empty : " " + Translations.T(BoreLines.WorksNote(works, false));
            if (state == null)
            {
                return (on ? Translations.T("{0}: lay it through the tunnel for {1}, {2} days.", name, Money(cents), days)
                    : Translations.T("{0}: runs through the tunnel. Take it out for {1}, {2} days.", name, Money(cents), days)) + closed;
            }

            CommandQueue.Enqueue(new SetLineTunnelLineCommand(tunnel.A, line, on) { AsState = asState });
            return (on ? Translations.T("Laying it through the tunnel: {0}, for {1}, {2} days.", name, Money(cents), days)
                : Translations.T("Taking it out of the tunnel: {0}, for {1}, {2} days.", name, Money(cents), days)) + closed;
        }

        static bool TryEntrance(string word, out TunnelPortalKind kind)
        {
            kind = word.ToLowerInvariant() switch
            {
                "headwall" => TunnelPortalKind.Headwall,
                "sloped" => TunnelPortalKind.Sloped,
                "cliff" => TunnelPortalKind.CliffFace,
                "box" => TunnelPortalKind.OpenBox,
                "arch" => TunnelPortalKind.Arch,
                _ => TunnelPortalKind.Auto,
            };
            return kind != TunnelPortalKind.Auto || string.Equals(word, "auto", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Takes <c>with</c> and the words after it off a command that builds a line with tunnels:
        /// <c>dig=cut|tbm|blast|immersed</c>, <c>bores=one|twin|service|arch</c>, <c>start=</c> and <c>end=</c> an entrance
        /// (<c>entrances=</c> both), <c>mouths=auto|cutting|straight</c> for both or two of them with a comma between, <c>lines=water,fibre</c>, <c>ramp=</c> for a monorail and <c>walls</c>. Returns what is wrong, translated, or null.
        /// </summary>
        internal static string Cut(ref string[] args, out LineTunnelWish wish)
        {
            wish = default;
            int with = Array.FindIndex(args, x => string.Equals(x, "with", StringComparison.OrdinalIgnoreCase));
            if (with < 0) return null;
            for (int i = with + 1; i < args.Length; i++)
            {
                if (Read(args[i].ToLowerInvariant(), ref wish)) continue;
                // TRANSLATORS: Console output about the choices for the tunnels of a new funicular, monorail or canal. {0} is what the player typed. The words after it are typed as they are: do not translate them
                return Translations.T("'{0}' is not a choice for the tunnel. After with: dig=cut|tbm|blast|immersed, bores=one|twin|service|arch, start=, end= or entrances=headwall|sloped|cliff|box|arch, mouths=auto|cutting|straight (or two of them for the first and the last: straight,cutting), lines=water,fibre..., ramp=10 to 100 (per cent of the steepest a monorail climbs), walls.", args[i]);
            }

            Array.Resize(ref args, with);
            return null;
        }

        static bool Read(string word, ref LineTunnelWish wish)
        {
            if (word == "walls") return wish.Walls = true;
            int equals = word.IndexOf('=');
            if (equals < 0) return false;
            string value = word.Substring(equals + 1);
            switch (word.Substring(0, equals))
            {
                case "dig":
                    switch (value)
                    {
                        case "auto": wish.Dig = 0; return true;
                        case "cut": wish.Dig = LineTunnelWish.DigOf(DigMethod.CutAndCover); return true;
                        case "tbm": wish.Dig = LineTunnelWish.DigOf(DigMethod.TunnelBoring); return true;
                        case "blast": wish.Dig = LineTunnelWish.DigOf(DigMethod.DrillAndBlast); return true;
                        case "immersed": wish.Dig = LineTunnelWish.DigOf(DigMethod.ImmersedTube); return true;
                        default: return false;
                    }
                case "bores":
                    switch (value)
                    {
                        case "auto": (wish.Layout, wish.Form) = (TunnelLayout.Auto, TunnelForm.Auto); return true;
                        case "one": (wish.Layout, wish.Form) = (TunnelLayout.SingleBore, TunnelForm.Plain); return true;
                        case "twin": (wish.Layout, wish.Form) = (TunnelLayout.TwinBore, TunnelForm.Plain); return true;
                        case "service": (wish.Layout, wish.Form) = (TunnelLayout.TwinBore, TunnelForm.ServiceBore); return true;
                        case "arch": (wish.Layout, wish.Form) = (TunnelLayout.SingleBore, TunnelForm.FlatArch); return true;
                        default: return false;
                    }
                case "ramp": return byte.TryParse(value, out wish.Ramp) && wish.Ramp >= LineTunnelWish.GentlestRamp && wish.Ramp <= 100;
                case "start": return TryEntrance(value, out wish.PortalStart);
                case "end": return TryEntrance(value, out wish.PortalEnd);
                case "entrances":
                    if (!TryEntrance(value, out TunnelPortalKind both)) return false;
                    (wish.PortalStart, wish.PortalEnd) = (both, both);
                    return true;
                case "mouths":
                    string[] ways = value.Split(',');
                    if (ways.Length > 2 || !TryApproach(ways[0], out MouthApproach first) || !TryApproach(ways[ways.Length - 1], out MouthApproach last)) return false;
                    (wish.ApproachStart, wish.ApproachEnd) = (first, last);
                    return true;
                case "lines":
                    foreach (string each in value.Split(','))
                    {
                        if (!BoreLines.TryParse(each, out BoreLine line)) return false;
                        wish.Lines = wish.Lines.With(line);
                    }

                    return true;
                default: return false;
            }
        }

        static float3 ViewCentre()
        {
            Camera camera = Camera.main;
            if (camera == null) return float3.zero;
            var ray = new Ray(camera.transform.position, camera.transform.forward);
            return MapSession.HasMap && MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit)
                ? hit : (float3)camera.transform.position;
        }
    }
}
