using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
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
        const string PathUsage = "<preset> <x> <z> <x> <z> ...";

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
                Name = "path", Usage = PathUsage,
                Help = "Builds a smooth path through map points (metres), as the free path tool does with a stroke. The preset is a path's: footpath, trail, steps.",
                Run = Path,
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

        static string Path(string[] args)
        {
            // TRANSLATORS: Console output. {0} is how a console command is typed: its name and words, not translated
            string usage = Translations.T("Usage: {0}", "path " + PathUsage);
            if (args.Length < 5 || !Points(args, 1, args.Length, out float2[] points)) return usage;
            CrossSection section = RoadPresets.Get(args[0].Contains('.') ? args[0] : "core." + args[0]);
            if (!BuildFreePathCommand.Takes(section)) return Translations.T("That is not a path.");
            var trail = new List<float2>();
            foreach (float2 p in points) FreePaths.Extend(trail, p);
            List<Bezier3> pieces = FreePaths.Fit(trail);
            if (pieces.Count == 0) return Translations.T("It is too short.");
            SentCommands.Send(new BuildFreePathCommand(pieces.ToArray(), section));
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
