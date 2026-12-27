using System.Globalization;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Territory;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>The <c>territory</c> console command: the governed municipality and its neighbours, and redrawing the boundary in the scenario editor (see docs/COMMANDS.md).</summary>
    static class TerritoryConsole
    {
        const string UsageText = "Usage: territory [<x> <z>] | paint <number> <x> <z> [radius] | govern <number> | release <number> [residents jobs] | annex <number> <x> <z> [radius] | merge <number> | sides <number> [road|heavyrail|lightrail|tram|metro] [default|left|right|reverse]";

        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "territory",
                Usage = "[<x> <z>] | paint <number> <x> <z> [radius] | govern <number> | release <number> [residents jobs] | annex <number> <x> <z> [radius] | merge <number> | sides <number> [road|heavyrail|lightrail|tram|metro] [default|left|right|reverse]",
                Help = "Shows the governed municipality, its neighbours and which one is where the camera looks (or at a map point); or redraws the boundary in the scenario editor (1 the governed municipality, 2 to 254 a neighbour, 0 none); or takes a neighbour over, simulating it in full, or sums it again; or proposes annexing a neighbour's land within a radius, or merging with a neighbour; or shows, or in the scenario editor and in god mode sets, the side of the road and track that what is built in a municipality is laid out for.",
                Run = Run,
            });
        }

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        static string Run(string[] args)
        {
            if (!MapSession.HasMap)
            {
                return Translations.T("No map is open.");
            }

            TerrainMap map = MapSession.Current;
            if (args.Length > 0 && args[0].ToLowerInvariant() == "paint")
            {
                return Paint(args);
            }

            if (args.Length > 0 && (args[0].ToLowerInvariant() == "govern" || args[0].ToLowerInvariant() == "release"))
            {
                return Govern(map, args);
            }

            if (args.Length > 0 && (args[0].ToLowerInvariant() == "annex" || args[0].ToLowerInvariant() == "merge"))
            {
                return Grow(map, args);
            }

            if (args.Length > 0 && args[0].ToLowerInvariant() == "sides")
            {
                return Sides(map, args);
            }

            float2 at;
            if (args.Length >= 2)
            {
                if (!float.TryParse(args[0], NumberStyles.Float, Inv, out float x) || !float.TryParse(args[1], NumberStyles.Float, Inv, out float z))
                {
                    return UsageText;
                }

                at = new float2(x, z);
            }
            else
            {
                at = ViewCentre(map);
            }

            TerritorySet territory = map.Territory;
            var sb = new StringBuilder();
            // TRANSLATORS: Console output in the territory console. Short text: keep the translation short too
            string governed = TerritoryLayer.NameOf(map, TerritorySet.Governed) ?? Translations.T("the municipality");
            switch (territory.Kind)
            {
                case TerritoryKind.Imported:
                    // TRANSLATORS: Console output in the territory console. {0} is the governed; {1} is the admin level; {2} is the is null or empty
                    sb.Append(Translations.T("Governed: {0} (OpenStreetMap admin_level {1}, {2}).", governed, territory.AdminLevel,
                        string.IsNullOrEmpty(territory.Country) ? "?" : territory.Country));
                    break;
                case TerritoryKind.Default:
                    // TRANSLATORS: Console output in the territory console. {0} is the governed
                    sb.Append(Translations.T("Governed: {0}, with four neighbours around it.", governed));
                    break;
                default:
                    sb.Append(Translations.T("Governed: the whole map."));
                    break;
            }

            NeighbourSet neighbours = NeighbourSession.Of(map);
            foreach (Municipality m in territory.All)
            {
                if (m.Number == TerritorySet.Governed) continue;
                sb.Append('\n').Append("  ").Append(m.Number.ToString(Inv)).Append(": ")
                    // TRANSLATORS: Console output in the territory console. Short text: keep the translation short too
                    .Append(string.IsNullOrEmpty(m.Name) ? Translations.T("Neighbouring municipality") : m.Name);
                if (neighbours != null && neighbours.IsGoverned(m.Number)) sb.Append(' ').Append(Translations.T("(governed, simulated in full)"));
                else if (neighbours != null && neighbours.Find(m.Number) == null) sb.Append(' ').Append(Translations.T("(merged into the municipality)"));
            }

            byte here = TerritoryLayer.At(map, at);
            string where = here == TerritorySet.Governed ? governed
                // TRANSLATORS: Console output in the territory console. Short text: keep the translation short too
                : here == TerritorySet.Outside ? Translations.T("no municipality")
                // TRANSLATORS: Console output in the territory console. Short text: keep the translation short too
                : TerritoryLayer.NameOf(map, here) ?? Translations.T("Neighbouring municipality");
            // TRANSLATORS: Console output in the territory console. {0} is the to string; {1} is the to string; {2} is the where
            sb.Append('\n').Append(Translations.T("At {0}, {1}: {2}.", at.x.ToString("0", Inv), at.y.ToString("0", Inv), where));
            return sb.ToString();
        }

        static string Paint(string[] args)
        {
            if (args.Length < 4 || !byte.TryParse(args[1], NumberStyles.Integer, Inv, out byte value) ||
                !float.TryParse(args[2], NumberStyles.Float, Inv, out float x) || !float.TryParse(args[3], NumberStyles.Float, Inv, out float z))
            {
                return UsageText;
            }

            float radius = 200f;
            if (args.Length > 4 && !float.TryParse(args[4], NumberStyles.Float, Inv, out radius))
            {
                return UsageText;
            }

            if (!Core.GameSession.IsScenarioEditor)
            {
                return Translations.T("The municipal boundary can only be changed in the scenario editor.");
            }

            if (value > TerritorySet.LastNeighbour)
            {
                return UsageText;
            }

            CommandQueue.Enqueue(new PaintTerritoryCommand(new float2(x, z), radius, value));
            // TRANSLATORS: Console output in the territory console. {0} is the to string; {1} is the to string; {2} is the to string
            return Translations.T("Redrawing the boundary within {0} m of {1}, {2}.", radius.ToString("0", Inv), x.ToString("0", Inv), z.ToString("0", Inv));
        }

        /// <summary>Shows or sets the sides an area asks for (issue #1729): of one kind of network, or of all of them.</summary>
        static string Sides(TerrainMap map, string[] args)
        {
            if (args.Length < 2 || args.Length > 4 || !byte.TryParse(args[1], NumberStyles.Integer, Inv, out byte number))
            {
                return UsageText;
            }

            Municipality area = map.Territory.Find(number);
            if (area == null)
            {
                return Translations.T("There is no such municipality on this map.");
            }

            if (args.Length == 2)
            {
                var now = new StringBuilder();
                foreach (SideNetwork n in DrivingSideEdits.Networks)
                {
                    if (now.Length > 0) now.Append('\n');
                    now.Append(DrivingSideEdits.Word(n)).Append(": ").Append(DrivingSideEdits.Word(DrivingSideEdits.Of(area.Sides, n)));
                }

                return now.ToString();
            }

            var network = SideNetwork.Road;
            if (!DrivingSideEdits.TryParse(args[args.Length - 1], out DrivingSide side) || (args.Length == 4 && !DrivingSideEdits.TryParse(args[2], out network)))
            {
                return UsageText;
            }

            if (!DrivingSideEdits.Allowed(Core.GameSession.IsScenarioEditor))
            {
                return Translations.T(DrivingSideUndo.NotAllowed);
            }

            CommandQueue.Enqueue(new SetAreaSidesCommand(number, args.Length == 4 ? DrivingSideEdits.With(area.Sides, network, side) : DrivingSides.All(side)));
            // TRANSLATORS: Console output: the side of the road was set for what is built in a municipality from now on. {0} is its name or number
            return Translations.T("What is built in {0} from now on keeps to the sides asked for.", string.IsNullOrEmpty(area.Name) ? number.ToString(Inv) : area.Name);
        }

        /// <summary>Takes a neighbour over (simulated in full) or sums it again (issue #305).</summary>
        static string Govern(TerrainMap map, string[] args)
        {
            if (args.Length < 2 || !byte.TryParse(args[1], NumberStyles.Integer, Inv, out byte number) || !TerritorySet.IsNeighbour(number))
            {
                return UsageText;
            }

            bool govern = args[0].ToLowerInvariant() == "govern";
            int residents = -1, jobs = -1;
            if (!govern && args.Length >= 4 &&
                (!int.TryParse(args[2], NumberStyles.Integer, Inv, out residents) || !int.TryParse(args[3], NumberStyles.Integer, Inv, out jobs) || residents < 0 || jobs < 0))
            {
                return UsageText;
            }

            if (map.Territory.Find(number) == null)
            {
                // TRANSLATORS: Console output in the territory console. {0} is the to string
                return Translations.T("There is no neighbour {0}.", number.ToString(Inv));
            }

            CommandQueue.Enqueue(new GovernNeighbourCommand(number, govern, residents, jobs));
            // TRANSLATORS: Console output in the territory console. Short text: keep the translation short too
            string name = TerritoryLayer.NameOf(map, number) ?? Translations.T("Neighbouring municipality");
            return govern
                // TRANSLATORS: Console output in the territory console. {0} is a name
                ? Translations.T("{0} will be governed and simulated in full.", name)
                // TRANSLATORS: Console output in the territory console. {0} is a name
                : Translations.T("{0} will be summed again.", name);
        }

        /// <summary>Proposes annexing a neighbour's land within a radius, or merging with a neighbour (issue #337): through politics, like the player's other decisions.</summary>
        static string Grow(TerrainMap map, string[] args)
        {
            if (args.Length < 2 || !byte.TryParse(args[1], NumberStyles.Integer, Inv, out byte number) || !TerritorySet.IsNeighbour(number))
            {
                return UsageText;
            }

            if (map.Territory.Find(number) == null)
            {
                // TRANSLATORS: Console output in the territory console. {0} is the to string
                return Translations.T("There is no neighbour {0}.", number.ToString(Inv));
            }

            // TRANSLATORS: Console output in the territory console. Short text: keep the translation short too
            string name = TerritoryLayer.NameOf(map, number) ?? Translations.T("Neighbouring municipality");
            if (args[0].ToLowerInvariant() == "merge")
            {
                CommandQueue.Enqueue(new MergeNeighbourCommand(number));
                // TRANSLATORS: Console output in the territory console. {0} is a name
                return Translations.T("Proposing to merge with {0}.", name);
            }

            if (args.Length < 4 || !float.TryParse(args[2], NumberStyles.Float, Inv, out float x) || !float.TryParse(args[3], NumberStyles.Float, Inv, out float z))
            {
                return UsageText;
            }

            float radius = 300f;
            if (args.Length > 4 && !float.TryParse(args[4], NumberStyles.Float, Inv, out radius))
            {
                return UsageText;
            }

            CommandQueue.Enqueue(new AnnexTerritoryCommand(number, new float2(x, z), radius));
            // TRANSLATORS: Console output in the territory console. {0} is a name; {1} is the to string; {2} is the to string; {3} is the to string
            return Translations.T("Proposing to annex the land of {0} within {1} m of {2}, {3}.", name, radius.ToString("0", Inv), x.ToString("0", Inv), z.ToString("0", Inv));
        }

        /// <summary>Where the camera looks, on the terrain.</summary>
        static float2 ViewCentre(TerrainMap map)
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                return float2.zero;
            }

            var ray = new Ray(camera.transform.position, camera.transform.forward);
            return map.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit)
                ? hit.xz
                : new float2(camera.transform.position.x, camera.transform.position.z);
        }
    }
}
