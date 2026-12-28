using System.Globalization;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>The <c>funicular</c> console command: funiculars (see docs/COMMANDS.md and docs/TRANSIT.md, "Funiculars").</summary>
    static class FunicularConsoleCommands
    {
        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "funicular",
                Usage = "[street | hill <heading> <length> | street | hill <x1> <z1> [<bend x> <bend z> ...] <x2> <z2> [tunnel [<from depth> <to depth> [<bend depth>|- ...]]] [bridge <design> [<piers>]] [with <choices>] | remove]",
                // TRANSLATORS: the funicular console command's help, in the console's list of commands.
                Help = "Lists the funiculars, builds one from where the camera looks (a heading in degrees and a length in metres across the map, or two points with the bends between them), or takes up the one there. With tunnel, a hill line goes into the ground: metres below it at each station, and at each bend, where the grade changes. With bridge and a design's name as road bridge takes them, its bridges are of that design, on piers as road piers takes them.",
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
                    return Remove();
                case "street":
                case "hill":
                {
                    // The choices for its tunnels stand last (#1763), the design of its bridges before them (#1765).
                    if (LineTunnelConsole.Cut(ref args, out Core.Underground.LineTunnelWish wish) is string wrong) return wrong;
                    if (LineBridgeWords(ref args, out Core.Roads.Bridges.BridgeAsk bridges) is string notOne) return notOne;

                    // "tunnel" and its depths after the points (#1679).
                    var dig = new FunicularDig { Bridges = bridges };
                    int points = System.Array.FindIndex(args, x => x.ToLowerInvariant() == "tunnel");
                    if (points > 0)
                    {
                        dig.Tunnel = true;
                        var depths = new System.Collections.Generic.List<float>();
                        for (int i = points + 1; i < args.Length; i++)
                        {
                            float d = float.NaN;
                            if (args[i] != "-" && !float.TryParse(args[i], NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                            {
                                // TRANSLATORS: Console output in the funicular console commands. {0} is the args
                                return Translations.T("'{0}' is not a number.", args[i]);
                            }

                            depths.Add(d);
                        }

                        if (depths.Count > 0 && !float.IsNaN(depths[0])) dig.BottomDepth = depths[0];
                        if (depths.Count > 1 && !float.IsNaN(depths[1])) dig.TopDepth = depths[1];
                        if (depths.Count > 2) dig.BendDepths = depths.GetRange(2, depths.Count - 2).ToArray();
                    }
                    else
                    {
                        points = args.Length;
                    }

                    float[] n = new float[points - 1];
                    for (int i = 1; i < points; i++)
                    {
                        if (!float.TryParse(args[i], NumberStyles.Float, CultureInfo.InvariantCulture, out n[i - 1]))
                        {
                            // TRANSLATORS: Console output in the funicular console commands. {0} is the args
                            return Translations.T("'{0}' is not a number.", args[i]);
                        }
                    }

                    float3 from, to;
                    var bends = new System.Collections.Generic.List<float3>();
                    if (n.Length >= 4 && n.Length % 2 == 0)
                    {
                        // Two stations, and the bends between them in order (#1144).
                        from = new float3(n[0], 0f, n[1]);
                        to = new float3(n[n.Length - 2], 0f, n[n.Length - 1]);
                        for (int i = 2; i + 2 < n.Length; i += 2) bends.Add(new float3(n[i], 0f, n[i + 1]));
                    }
                    else if (n.Length == 2)
                    {
                        from = ViewCentre();
                        float yaw = math.radians(n[0]);
                        to = from + new float3(math.sin(yaw), 0f, math.cos(yaw)) * n[1];
                    }
                    else
                    {
                        // TRANSLATORS: the funicular console command's usage; keep the words in <> and the command words as they are: x and z are coordinates.
                        return Translations.T("Use: funicular street|hill <heading> <length>, or funicular street|hill <x1> <z1> [<bend x> <bend z> ...] <x2> <z2>.");
                    }

                    return Place("funicular." + word, from, to, bends, dig, wish);
                }

                default:
                    return Translations.T("Use: funicular, funicular street|hill <heading> <length>, funicular street|hill <x1> <z1> <x2> <z2> or funicular remove.");
            }
        }

        static string Place(string typeId, float3 from, float3 to, System.Collections.Generic.List<float3> bends, FunicularDig dig, Core.Underground.LineTunnelWish wish)
        {
            FunicularType type = Funiculars.Type(typeId);
            if (type == null)
            {
                // TRANSLATORS: Console output in the funicular console commands. {0} is the type id
                return Translations.T("There is no '{0}'.", typeId);
            }

            string check = FunicularLines.Check(Em, type, from, to, bends, dig, wish, Core.GameSession.IsScenarioEditor, out FunicularProfile p, out float3 _, out float3 _, out FunicularTrack _, out Core.Underground.LineTunnelPlan _, out Core.Roads.Bridges.LineBridgePlan over);
            if (check != null)
            {
                return Translations.T(check);
            }

            CommandQueue.Enqueue(new PlaceFunicularCommand(type.Id, from, to, bends, dig, Core.GameSession.IsScenarioEditor, wish));
            // TRANSLATORS: Console output in the funicular console commands. {0} is the t; {1} is the length m; {2} is the rise m; {3} is the average gradient pct; {4} is the steepest gradient pct; {5} is the capacity per hour; {6} is an amount of money
            string text = Translations.T("Building a {0}: {1:0} m of track climbing {2:0} m ({3:0.#} %, steepest {4:0.#} %), {5} riders an hour, for {6}.",
                Translations.T(type.Name), p.LengthM, p.RiseM, p.AverageGradientPct, p.SteepestGradientPct,
                Funiculars.CapacityPerHour(type, p.LengthM), MunicipalBudget.Money(Funiculars.BuildCostCents(type, p)));
            if (p.TunnelM > 0f)
            {
                // TRANSLATORS: Console output: the part of a line in tunnel. {0} is a length in metres, {1} an amount of money (part of the price before), {2} a number of days
                text += " " + Translations.T("{0:0} m in tunnel for {1}, dug in {2} days.", p.TunnelM, MunicipalBudget.Money(p.TunnelCents), p.TunnelDays);
            }

            return text + BridgesText(over);
        }

        /// <summary>Takes "bridge &lt;design&gt; [&lt;piers&gt;]" off the end of a line's words (#1765); what is wrong with it, or null.</summary>
        internal static string LineBridgeWords(ref string[] args, out Core.Roads.Bridges.BridgeAsk ask)
        {
            ask = default;
            int at = System.Array.FindIndex(args, x => x.ToLowerInvariant() == "bridge");
            if (at < 0) return null;
            string design = at + 1 < args.Length ? args[at + 1].ToLowerInvariant() : null;
            if (!RoadConsoleCommands.TryDesign(design, out Core.Roads.Bridges.BridgeStyle style, out Core.Roads.Bridges.BridgeForm form))
            {
                // TRANSLATORS: a console answer: the words "road bridge" takes. {0} is a list of them, which stay as they are.
                return Translations.T("Bridges: {0}.", "auto, " + RoadConsoleCommands.DesignWords());
            }

            int pier = at + 2 < args.Length ? RoadConsoleCommands.PierForm(args[at + 2].ToLowerInvariant()) : 0;
            if (pier < 0)
            {
                var forms = (Core.Roads.Bridges.BridgePierForm[])System.Enum.GetValues(typeof(Core.Roads.Bridges.BridgePierForm));
                // TRANSLATORS: a console answer: the words "road piers" takes. {0} is a list of them, which stay as they are.
                return Translations.T("Piers: {0}.", string.Join(", ", System.Linq.Enumerable.Select(forms, Core.Roads.Bridges.BridgePiers.Word)));
            }

            ask = new Core.Roads.Bridges.BridgeAsk(style, form, (Core.Roads.Bridges.BridgePierForm)pier);
            System.Array.Resize(ref args, at);
            return null;
        }

        /// <summary>What a line's bridges add to the sentence with its price, or nothing.</summary>
        internal static string BridgesText(Core.Roads.Bridges.LineBridgePlan plan) => plan == null || plan.Pieces.Count == 0 ? string.Empty
            // TRANSLATORS: Console output: the part of a monorail or funicular on bridges. {0} is a length in metres, {1} the longest span in metres, {2} an amount of money (part of the price before)
            : " " + Translations.T("{0:0} m on bridges, spans up to {1:0} m, for {2}.", plan.Length, plan.Main.Length, MunicipalBudget.Money(plan.CostCents));

        static string Remove()
        {
            float3 at = ViewCentre();
            if (FunicularLines.Find(Em, at, 30f) == Entity.Null)
            {
                return Translations.T("No funicular where the camera looks.");
            }

            CommandQueue.Enqueue(new RemoveFunicularCommand(at, 30f));
            return Translations.T("Taking up the funicular where the camera looks.");
        }

        static string List()
        {
            var sb = new StringBuilder();
            foreach ((Entity _, Funicular f) in FunicularLines.All(Em))
            {
                FunicularType type = f.TypeInfo;
                if (type == null)
                {
                    continue;
                }

                // TRANSLATORS: Console output in the funicular console commands. {0} is the t; {1} is the number; {2} is the bottom; {3} is the bottom; {4} is the top; {5} is the top; {6} is the length m; {7} is the rise m; {8} is the riders yesterday; {9} is an amount of money; {10} is an amount of money; {11} is the riders today
                sb.Append(Translations.T("{0} {1} from {2:0}, {3:0} up to {4:0}, {5:0}: {6:0} m climbing {7:0} m; yesterday {8} riders, fares {9}, costs {10}; today so far {11} riders.",
                    Translations.T(type.Name), f.Number, f.Bottom.x, f.Bottom.z, f.Top.x, f.Top.z, f.LengthM, f.RiseM,
                    f.RidersYesterday, MunicipalBudget.Money(f.FaresYesterday), MunicipalBudget.Money(f.CostYesterday), f.RidersToday));
                sb.Append('\n');
            }

            return sb.Length == 0 ? Translations.T("No funiculars yet.") : sb.ToString().TrimEnd();
        }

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
