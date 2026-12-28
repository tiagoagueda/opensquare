using System.Collections.Generic;

namespace OpenSquare.UI
{
    /// <summary>Whether the tool in hand builds something that must keep away from dangerous goods (#1363). Part of <see cref="Hud"/>.</summary>
    public sealed partial class Hud
    {
        static bool AnyBuilds(IReadOnlyList<HudTool> tools)
        {
            for (int i = 0; i < tools.Count; i++)
            {
                if (Builds(tools[i]) && tools[i].IsActive()) return true;
            }

            return false;
        }

        /// <summary>
        /// Whether a tool puts up buildings, zones land for them or lays roads or tracks: not one that plans, paints, plants or
        /// shapes the ground. The props menu has landmarks too, and the roads and tracks menus tools that
        /// only paint orders, so those say so themselves (<see cref="HudTool.PutsUpBuildings"/>).
        /// </summary>
        public static bool Builds(HudTool tool) =>
            WorksOnTheMap(tool) && (tool.PutsUpBuildings?.Invoke() ?? !(tool.Group is "City" or "Planning" or "Plugins" or "Props" or "Road markings" or "Surfaces" or "Terrain"));
    }
}
