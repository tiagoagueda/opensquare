using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;
using OpenSquare.Core.Roads.Paint;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Surfaces;
using OpenSquare.Simulation.Surfaces;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>
    /// The console's <c>surface</c> and <c>path</c> (issues #701 and #702): plazas, painted areas, strips,
    /// stamps and freehand paths by coordinates, with the same commands the tools send.
    /// </summary>
    public static class SurfaceConsole
    {
        const string SurfaceUsage = "list | plaza <paving> <x> <z> ... | area <surface> <x> <z> ... | strip <surface> <width> <x> <z> ... | stamp <stamp> <x> <z> [turn] [size] | remove <number>";
        const string PaintUsage = "box <x> <z> | hatching <x> <z> ... | clear <x> <z> <x> <z> | lane <red|green|blue|yellow|none> <x> <z> | text <word> <x> <z> [size] | symbol <picture> <x> <z> [size]";
        const string PathUsage = "<preset> <x> <z> <x> <z> ... [over] [bridge <design> [<piers>]]";

        const string CrossingUsage = "<x> <z> ramps|stairs|lifts [bridge <design> [<piers>]]";

        public static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "surface", Usage = SurfaceUsage,
                Help = "Lists the plazas, painted ground and stamps with their numbers, lays one through map points (metres), or removes one.",
                Run = Surface,
            });
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "paint", Usage = PaintUsage,
                Help = "Paints a road marking at map points (metres), as the marking tools do: a box over a junction, a hatched island, a stretch of lane kept clear or coloured, a word or a picture. 'surface remove' takes one away.",
                Run = PaintRoad,
            });
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "path", Usage = PathUsage,
                Help = "Builds a smooth path through map points (metres), as the free path tool does with a stroke. The preset is a path's: footpath, trail, steps. With 'over' it passes over every road and railway; 'bridge' chooses the design of its bridges.",
                Run = Path,
            });
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "crossing-bridge", Usage = CrossingUsage,
                Help = "Builds a footbridge or cycle bridge in place of the level crossing of a path at a map point (metres), with ramps, stairs, or stairs and lifts at its ends, as the crossing's card does.",
                Run = CrossingBridge,
            });
        }

        static string Surface(string[] args)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return Translations.T("No map is open.");
            EntityManager em = world.EntityManager;
            switch (args.Length > 0 ? args[0].ToLowerInvariant() : "list")
            {
                case "list": return List(SurfaceLayerState.Find(em));
                case "remove" when args.Length == 2 && uint.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint id):
                    // TRANSLATORS: Answer of the console: {0} is the number of a plaza, a strip or a stamp
                    if (SurfaceLayerState.Find(em)?.Get(id) == null) return Translations.T("There is no painted surface {0}.", id);
                    SentCommands.Send(new RemoveSurfaceCommand(id));
                    return Translations.T("Removed.");
                case "plaza" when args.Length >= 8 && Points(args, 2, args.Length, out float2[] plaza):
                    return Lay(em, new PaintSurfaceCommand(SurfaceKind.Plaza, Key("surface.", args[1]), plaza));
                case "area" when args.Length >= 8 && Points(args, 2, args.Length, out float2[] area):
                    return Lay(em, new PaintSurfaceCommand(SurfaceKind.Area, Key("surface.", args[1]), area));
                case "strip" when args.Length >= 7 && Number(args[2], out float width) && Points(args, 3, args.Length, out float2[] line):
                    return Lay(em, new PaintSurfaceCommand(SurfaceKind.Strip, Key("surface.", args[1]), line, width));
                case "stamp" when args.Length >= 4 && args.Length <= 6 && Points(args, 2, 4, out float2[] at):
                    float turn = 0f, size = 1f;
                    if (args.Length > 4 && !Number(args[4], out turn) || args.Length > 5 && !Number(args[5], out size)) break;
                    return Lay(em, new PaintSurfaceCommand(SurfaceKind.Stamp, Key("stamp.", args[1]), at, 0f, turn, size));
            }

            // TRANSLATORS: Console output. {0} is how a console command is typed: its name and words, not translated
            return Translations.T("Usage: {0}", "surface " + SurfaceUsage);
        }

        /// <summary>The <c>paint</c> command (#1406): road markings by coordinates.</summary>
        static string PaintRoad(string[] args)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return Translations.T("No map is open.");
            EntityManager em = world.EntityManager;
            RoadMarkingStyle style = RoadMarkingStyles.Active;
            string Of(MarkingColour colour) => colour == MarkingColour.Yellow ? RoadPaints.Yellow : RoadPaints.White;
            string what = args.Length > 0 ? args[0].ToLowerInvariant() : string.Empty;
            float2[] at;
            switch (what)
            {
                case "box" when args.Length == 3 && Points(args, 1, 3, out at):
                    Entity node = RoadPaintSiting.JunctionAt(em, at[0]);
                    PaintSurfaceCommand box = node == Entity.Null ? null : RoadPaintHud.BoxCommand(em, node);
                    return box == null ? Translations.T("A box goes where three roads or more meet.") : Lay(em, box);
                case "hatching" when args.Length >= 7 && Points(args, 1, args.Length, out at):
                    return Lay(em, new PaintSurfaceCommand(SurfaceKind.Hatching, Of(style.HatchColour), at));
                case "clear" when args.Length == 5 && Points(args, 1, 5, out at):
                    if (!RoadPaintSiting.LaneAt(em, at[0], out RoadPaintSiting.LanePlace first) || !RoadPaintSiting.LaneAt(em, at[1], out RoadPaintSiting.LanePlace last)) break;
                    return Lay(em, new PaintSurfaceCommand(SurfaceKind.KeepClear, Of(style.BoxColour), new[] { first.At, last.At }, first.Width));
                case "lane" when args.Length == 4 && Points(args, 2, 4, out at):
                    if (!RoadPaintSiting.LaneAt(em, at[0], out RoadPaintSiting.LanePlace lane)) return Translations.T("It goes along a lane.");
                    return Lay(em, new PaintSurfaceCommand(SurfaceKind.LaneTint, Key("paint.", args[1]), RoadPaintSiting.LineOf(em, lane), lane.Width));
                case "text" when (args.Length == 4 || args.Length == 5) && Points(args, 2, 4, out at):
                case "symbol" when (args.Length == 4 || args.Length == 5) && Points(args, 2, 4, out at):
                    float size = 1f;
                    if (args.Length == 5 && !Number(args[4], out size)) break;
                    bool on = RoadPaintSiting.LaneAt(em, at[0], out RoadPaintSiting.LanePlace under);
                    bool word = what == "text";
                    // An underscore stands for the space in "LOOK_RIGHT": words split the line.
                    return Lay(em, new PaintSurfaceCommand(word ? SurfaceKind.RoadText : SurfaceKind.RoadSymbol, Of(style.LaneColour), new[] { on ? under.At : at[0] },
                        word ? args[1].Replace('_', ' ') : args[1].ToLowerInvariant(), on ? under.Width : 0f, on ? under.Yaw : 0f, size));
            }

            // TRANSLATORS: Console output. {0} is how a console command is typed: its name and words, not translated
            return Translations.T("Usage: {0}", "paint " + PaintUsage);
        }

        static string Lay(EntityManager em, PaintSurfaceCommand command)
        {
            string reason = command.Validate() ?? command.Refusal(em, out long _);
            if (reason != null) return Translations.T(reason);
            command.Refusal(em, out long cents);
            SentCommands.Send(command);
            // TRANSLATORS: Console output: painted ground or a plaza is laid. {0} is an amount of money
            return Translations.T("Laid for {0}.", DisplayUnits.Money(cents / 100.0));
        }

        static string List(SurfaceLayer layer)
        {
            if (layer == null || layer.Count == 0) return Translations.T("Nothing is painted or paved.");
            return string.Join("\n", layer.Items.OrderBy(i => i.Id).Take(200).Select(i =>
                string.Format(CultureInfo.InvariantCulture, "{0}: {1} {2} ({3:0}, {4:0})", i.Id, i.Kind, i.Material, i.World[0].x, i.World[0].y)));
        }

        static string CrossingBridge(string[] args)
        {
            // TRANSLATORS: Console output. {0} is how a console command is typed: its name and words, not translated
            string usage = Translations.T("Usage: {0}", "crossing-bridge " + CrossingUsage);
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return Translations.T("No map is open.");
            if (FunicularConsoleCommands.LineBridgeWords(ref args, out Core.Roads.Bridges.BridgeAsk bridges) is string wrong) return wrong;
            if (args.Length != 3 || !Points(args, 0, 2, out float2[] at) || !System.Enum.TryParse(args[2], true, out Simulation.Roads.CrossingEnds ends) || !System.Enum.IsDefined(typeof(Simulation.Roads.CrossingEnds), ends)) return usage;
            var command = new BuildCrossingBridgeCommand(new float3(at[0].x, 0f, at[0].y), ends, bridges);
            EntityManager em = world.EntityManager;
            Entity node = Simulation.Roads.RoadNetworkEditor.FindNode(em, command.Point, BuildCrossingBridgeCommand.Radius);
            Simulation.Roads.CrossingBridgePlan plan = BuildCrossingBridgeCommand.Plan(em, node, ends, bridges, command.Context);
            if (plan.Reason != null) return plan.Reason;
            SentCommands.Send(command);
            // TRANSLATORS: Console output: a footbridge is being built. {0} is its length with its ramps or stairs; {1} an amount of money
            return Translations.T("Building {0} of footbridge for {1}.", DisplayUnits.Length(plan.Length), DisplayUnits.Money(BuildCrossingBridgeCommand.BillCents(em, plan, command.Context) / 100.0));
        }

        static string Path(string[] args)
        {
            // TRANSLATORS: Console output. {0} is how a console command is typed: its name and words, not translated
            string usage = Translations.T("Usage: {0}", "path " + PathUsage);
            if (FunicularConsoleCommands.LineBridgeWords(ref args, out Core.Roads.Bridges.BridgeAsk bridges) is string wrong) return wrong;   // #1765
            bool over = args.Length > 0 && string.Equals(args[args.Length - 1], "over", System.StringComparison.OrdinalIgnoreCase);
            if (over) System.Array.Resize(ref args, args.Length - 1);
            if (args.Length < 5 || !Points(args, 1, args.Length, out float2[] points)) return usage;
            CrossSection section = RoadPresets.Get(args[0].Contains('.') ? args[0] : "core." + args[0]);
            if (!BuildFreePathCommand.Takes(section)) return Translations.T("That is not a path.");
            var trail = new List<float2>();
            foreach (float2 p in points) FreePaths.Extend(trail, p);
            List<Bezier3> pieces = FreePaths.Fit(trail);
            if (pieces.Count == 0) return Translations.T("It is too short.");
            SentCommands.Send(new BuildFreePathCommand(pieces.ToArray(), section, Core.GameSession.TerraformContext, over, bridges));
            // TRANSLATORS: Console output: a path is being built. {0} is a distance with its unit
            return Translations.T("Building {0} of path.", DisplayUnits.Length(FreePaths.LengthOf(pieces)));
        }

        /// <summary>"setts" for "surface.setts": the prefix may be left out.</summary>
        static string Key(string prefix, string word) => word.Contains('.') ? word : prefix + word.ToLowerInvariant();

        static bool Number(string text, out float value) =>
            float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && math.isfinite(value);

        static bool Points(string[] args, int from, int to, out float2[] points)
        {
            points = null;
            if ((to - from) % 2 != 0) return false;
            var read = new float2[(to - from) / 2];
            for (int i = 0; i < read.Length; i++)
            {
                if (!Number(args[from + 2 * i], out float x) || !Number(args[from + 2 * i + 1], out float z)) return false;
                read[i] = new float2(x, z);
            }

            points = read;
            return true;
        }
    }
}
