using OpenSquare.Core.Localization;
using OpenSquare.Presentation.Tools;

namespace OpenSquare.UI
{
    /// <summary>
    /// How a rebuild's works are done (issue #730), beside the upgrade tool: a lane kept open, which
    /// takes longer and costs its traffic management, or the road closed. The lane editor has the
    /// same choice with its figures.
    /// </summary>
    static class RoadWorksHud
    {
        public static void Register()
        {
            void Option(string id, [Localised] string name, string icon, bool close, int order) => HudRegistry.Register(new HudMenuOption
            {
                Id = id, Group = "Roads", Row = "works", Order = order, Name = name, LucideIcon = icon,
                IsSelected = () => RoadTool.CloseRoadForWorks == close,
                Select = () => RoadTool.CloseRoadForWorks = close,
            });

            Option("road.works.open", "Keep a lane open during the works: a quarter longer, a tenth dearer", "traffic-cone", false, 370);
            Option("road.works.closed", "Close the road for the works: sooner, and traffic goes round", "construction", true, 371);
        }
    }
}
