using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Shipping;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>The <c>canaltunnel</c> console command (#1679).</summary>
    static class CanalTunnelConsole
    {
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "canaltunnel",
                Usage = "[<class 1-5> [twoway] [towpath] <x1> <z1> <x2> <z2>... [with <choices>] | remove <number>]",
                Help = "Lists the canal tunnels, digs one through a hill between two waters at the same height for boats up to a waterway class (1 to 4, 5 for Va), one way at a time unless it is made for two, or fills one in.",
                Run = Run,
            });
        }

        static string Run(string[] args)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return Translations.T("No city is open.");
            EntityManager em = world.EntityManager;
            if (args.Length == 0 || args[0] == "list") return List(em);
            if (args[0] == "remove")
            {
                if (args.Length != 2 || !int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) || CanalTunnelLines.Find(em, number) == Entity.Null)
                {
                    return Translations.T("Use: canaltunnel remove <number>.");
                }

                CommandQueue.Enqueue(new RemoveCanalTunnelCommand(number));
                // TRANSLATORS: Console output of the canal tunnel command. {0} is the tunnel's number
                return Translations.T("Filling in canal tunnel {0}.", number);
            }

            if (LineTunnelConsole.Cut(ref args, out LineTunnelWish wish) is string wrong) return wrong;
            string use = Translations.T("Use: canaltunnel <class 1-5> [twoway] [towpath] <x1> <z1> <x2> <z2>...");
            if (!int.TryParse(args[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int boat) || !CanalTunnels.IsClass(boat)) return use;
            bool twoWay = false, towpath = false;
            int at = 1;
            for (; at < args.Length; at++)
            {
                if (args[at] == "twoway") twoWay = true;
                else if (args[at] == "towpath") towpath = true;
                else break;
            }

            if ((args.Length - at) % 2 != 0 || args.Length - at < 4 || (args.Length - at) / 2 > CanalTunnels.MaxPoints) return use;
            var line = new List<float2>();
            for (; at < args.Length; at += 2)
            {
                if (!float.TryParse(args[at], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                    || !float.TryParse(args[at + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
                {
                    return use;
                }

                line.Add(new float2(x, z));
            }

            string no = CanalTunnelLines.Check(em, line, boat, twoWay, towpath, out LineTunnelPlan plan, out float _, out long cents, wish);
            if (no != null) return Translations.T(no);
            CommandQueue.Enqueue(new DigCanalTunnelCommand(line, boat, twoWay, towpath, OpenSquare.Core.GameSession.IsScenarioEditor, wish));
            // TRANSLATORS: Console output of the canal tunnel command. {0} is metres; {1} the most metres below the ground; {2} an amount of money; {3} days
            return Translations.T("Digging a canal tunnel: {0:0} m, up to {1:0} m deep, for {2}; it opens after {3} days.", plan.Length, plan.Deepest, DisplayUnits.Money(cents / 100.0), plan.Days);
        }

        static string List(EntityManager em)
        {
            var sb = new StringBuilder();
            foreach ((Entity e, CanalTunnel t) in CanalTunnelLines.All(em))
            {
                CanalBoatSize b = TunnelLineProfiles.CanalBoats[math.clamp(t.Boat, 0, TunnelLineProfiles.CanalBoats.Length - 1)];
                // TRANSLATORS: Console output of the canal tunnel command. {0} is its number; {1} metres of tunnel; {2}, {3} and {4} the largest boat's width, depth below and height above the water in metres
                sb.AppendLine(Translations.T("Canal tunnel {0}: {1:0} m, for boats up to {2:0.0} m wide, {3:0.0} m deep and {4:0.0} m high.",
                    t.Number, LineTunnels.Total(em, e).metres, b.Beam, b.Draught, b.AirDraught)
                    // TRANSLATORS: Console output after a canal tunnel's line: its works are still under way
                    + (LineTunnels.UnderConstruction(em, e) ? " " + Translations.T("Being dug.") : string.Empty));
            }

            return sb.Length > 0 ? sb.ToString().TrimEnd() : Translations.T("There are no canal tunnels.");
        }
    }
}
