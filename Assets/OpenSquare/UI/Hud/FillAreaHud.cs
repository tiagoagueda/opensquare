using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Tools;

namespace OpenSquare.UI
{
    /// <summary>
    /// The fill cheat over an area on the toolbar (issue #879): drag a rectangle and its
    /// buildings fill with households and workers at once. Offered only when the game
    /// started with <see cref="Cheats.FillBuildings"/>; the tool itself is <see cref="FillAreaTool"/>.
    /// </summary>
    public static class FillAreaHud
    {
        public static void Register(FillAreaTool tool)
        {
            if (tool == null || !(GameSetup.Current?.Has(Cheats.FillBuildings) ?? false)) return;
            HudRegistry.Register(new HudTool
            {
                Id = "cheat.fillarea", Group = "City", Order = 90, Name = "Fill an area at once (cheat)", Icon = IconKind.Person, LucideIcon = "users",
                IsActive = () => tool != null && tool.Active,
                Toggle = () => tool.SetActive(!tool.Active),
                Hint = () => tool.Hint(),
            });
        }
    }
}
