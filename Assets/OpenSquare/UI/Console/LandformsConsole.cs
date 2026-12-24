using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Terrain;

namespace OpenSquare.UI
{
    /// <summary>The <c>landforms</c> console command: which landforms the map was made with, and where its volcanoes, pans and dry beds lie (issue #961, see docs/COMMANDS.md).</summary>
    static class LandformsConsole
    {
        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "landforms",
                Usage = "",
                Help = "Lists the landforms the invented map was made with, by its climate and rock, and where its volcanoes, pans and dry river beds lie.",
                Run = _ => Run(),
            });
        }

        const int Most = 12;

        static string Run()
        {
            TerrainMap map = MapSession.Current;
            if (map == null) return Translations.T("No map is open.");
            LandformField field = map.Landforms;
            // TRANSLATORS: Console output: the open map was made without dunes, volcanoes and other landforms
            if (field == null) return Translations.T("This map has no landforms.");

            CultureInfo inv = CultureInfo.InvariantCulture;
            var lines = new List<string>();
            foreach (Landform f in field.Set.Forms)
            {
                Landform known = LandformCatalog.Current.All.FirstOrDefault(k => k.Id == f.Id);
                lines.Add(string.Format(inv, "{0}: {1} · {2:0.##} · {3:0} m · {4:0} m", f.Id, known != null ? known.Name : Landform.FormWords[(int)f.Form], f.Share, f.Size, f.Height));
            }

            foreach (LandformCone cone in field.Cones.Take(Most))
                lines.Add(string.Format(inv, "volcano: {0:0} {1:0} · {2:0} m · {3:0} m", cone.X, cone.Z, cone.Radius, cone.Height));
            int dry = 0;
            foreach (Core.Terrain.Import.WaterLine line in map.WaterLines ?? System.Array.Empty<Core.Terrain.Import.WaterLine>())
            {
                if (!line.IsDry || line.Points == null || line.Points.Length == 0 || dry++ >= Most) continue;
                lines.Add(string.Format(inv, "dry bed: {0:0} {1:0}", line.Points[line.Points.Length / 2].x, line.Points[line.Points.Length / 2].y));
            }

            foreach ((float x, float z) in field.Pans().Take(Most)) lines.Add(string.Format(inv, "pan: {0:0} {1:0}", x, z));
            return string.Join("\n", lines);
        }
    }
}
