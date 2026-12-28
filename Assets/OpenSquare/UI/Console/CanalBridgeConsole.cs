using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Shipping;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>The <c>canalbridge</c> console command (#1765).</summary>
    static class CanalBridgeConsole
    {
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "canalbridge",
                Usage = "[<class 1-5> [twoway] [towpath] [concrete|steel] <x1> <z1> <x2> <z2> | drain <number> | fill <number> | remove <number>]",
                Help = "Lists the canal bridges, builds one straight between two waters at the same height for boats up to a waterway class (1 to 4, 5 for Va), one way at a time unless it is made for two, shuts its stop gates and drains it, fills it again, or takes one down.",
                Run = Run,
            });
        }

        static string Run(string[] args)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return Translations.T("No city is open.");
            EntityManager em = world.EntityManager;
            if (args.Length == 0 || args[0] == "list") return List(em);
            if (args[0] == "remove" || args[0] == "drain" || args[0] == "fill")
            {
                if (args.Length != 2 || !int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) || CanalBridgeLines.Find(em, number) == Entity.Null)
                {
                    return Translations.T("Use: canalbridge remove, drain or fill <number>.");
                }

                if (args[0] == "remove")
                {
                    CommandQueue.Enqueue(new RemoveCanalBridgeCommand(number));
                    // TRANSLATORS: Console output of the canal bridge command. {0} is the bridge's number
                    return Translations.T("Taking down canal bridge {0}.", number);
                }

                bool shut = args[0] == "drain";
                CommandQueue.Enqueue(new SetCanalBridgeGatesCommand(number, shut));
                // TRANSLATORS: Console output of the canal bridge command: its gates are shut and its water let out. {0} is the bridge's number
                return shut ? Translations.T("Draining canal bridge {0}.", number)
                    // TRANSLATORS: Console output of the canal bridge command: its gates are opened and the water let in. {0} is the bridge's number
                    : Translations.T("Filling canal bridge {0}.", number);
            }

            string use = Translations.T("Use: canalbridge <class 1-5> [twoway] [towpath] [concrete|steel] <x1> <z1> <x2> <z2>.");
            if (!int.TryParse(args[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int boat) || !CanalBridges.IsClass(boat)) return use;
            bool twoWay = false, towpath = false;
            BridgeForm form = BridgeForm.Standard;
            int at = 1;
            for (; at < args.Length; at++)
            {
                if (args[at] == "twoway") twoWay = true;
                else if (args[at] == "towpath") towpath = true;
                else if (args[at] == "concrete") form = BridgeForm.CanalBridgeConcrete;
                else if (args[at] == "steel") form = BridgeForm.CanalBridgeSteel;
                else break;
            }

            if (args.Length - at != 4) return use;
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

            string no = CanalBridgeLines.Check(em, line, boat, twoWay, towpath, form, GameSession.IsScenarioEditor, out CanalBridgePlan plan);
            if (no != null) return Translations.T(no);
            CommandQueue.Enqueue(new BuildCanalBridgeCommand(line, boat, twoWay, towpath, form));
            // TRANSLATORS: Console output of the canal bridge command. {0} is metres; {1} the metres of its longest span; {2} an amount of money; {3} days
            return Translations.T("Building a canal bridge: {0:0} m, its longest span {1:0} m, for {2}; it opens after {3} days.", plan.Length, plan.LongestSpan, DisplayUnits.Money(plan.CostCents / 100.0), plan.Days);
        }

        static string List(EntityManager em)
        {
            var sb = new StringBuilder();
            foreach ((Entity e, CanalBridge b) in CanalBridgeLines.All(em))
            {
                CanalBoatSize boat = TunnelLineProfiles.CanalBoats[math.clamp(b.Boat, 0, TunnelLineProfiles.CanalBoats.Length - 1)];
                // TRANSLATORS: Console output of the canal bridge command. {0} is its number; {1} its design (a concrete canal bridge); {2} its metres; {3} and {4} the largest boat's width and depth below the water in metres
                sb.AppendLine(Translations.T("Canal bridge {0}: {1}, {2:0} m, for boats up to {3:0.0} m wide and {4:0.0} m deep.",
                    b.Number, BuildProblemText.BridgeFormName(BridgeType.Girder, b.Form), b.To - b.From, boat.Beam, boat.Draught) + State(em, e, b));
            }

            return sb.Length > 0 ? sb.ToString().TrimEnd() : Translations.T("There are no canal bridges.");
        }

        static string State(EntityManager em, Entity e, in CanalBridge b)
        {
            // TRANSLATORS: Console output after a canal bridge's line: its works are still under way
            if (b.UnderConstruction) return " " + Translations.T("Being built.");
            // TRANSLATORS: Console output after a canal bridge's line: works are taking it down
            if (b.ComingDown) return " " + Translations.T("Being taken down.");
            // TRANSLATORS: Console output after a canal bridge's line: a disaster broke it
            if (CanalBridgeLines.Broken(em, e)) return " " + Translations.T("Broken: its trough is dry.");
            // TRANSLATORS: Console output after a canal bridge's line: the player shut its gates
            return b.Shut ? " " + Translations.T("Drained: its gates are shut.") : string.Empty;
        }
    }
}
