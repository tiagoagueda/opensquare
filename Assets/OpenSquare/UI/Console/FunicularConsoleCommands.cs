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
                Usage = "[street | hill <heading> <length> | street | hill <x1> <z1> [<bend x> <bend z> ...] <x2> <z2> [tunnel [<from depth> <to depth> [<bend depth>|- ...]]] [with <choices>] | remove]",
                // TRANSLATORS: the funicular console command's help, in the console's list of commands.
                Help = "Lists the funiculars, builds one from where the camera looks (a heading in degrees and a length in metres across the map, or two points with the bends between them), or takes up the one there. With tunnel, a hill line goes into the ground: metres below it at each station, and at each bend, where the grade changes.",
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
                    if (LineTunnelConsole.Cut(ref args, out Core.Underground.LineTunnelWish wish) is string wrong) return wrong;
                    // "tunnel" and its depths after the points (#1679).
                    var dig = new FunicularDig();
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

            string check = FunicularLines.Check(Em, type, from, to, bends, dig, wish, Core.GameSession.IsScenarioEditor, out FunicularProfile p, out float3 _, out float3 _, out FunicularTrack _, out Core.Underground.LineTunnelPlan _);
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

            return text;
        }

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
