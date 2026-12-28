using System;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Underground;
using OpenSquare.Presentation.Tools;

namespace OpenSquare.UI
{
    /// <summary>
    /// The row of the roads and the tracks menus for what a new bridge carries under its deck (#1765): the tunnels' buttons
    /// and the same choice of lines (<see cref="RoadTool.Lines"/>), shown while drawing in the air. A line the design in
    /// hand can never carry is greyed with the reason; what hangs on the bridge drawn, its length and its room, the plan
    /// says before the click.
    /// </summary>
    public sealed partial class Hud
    {
        static void RegisterBridgeLines(string group, string prefix, int order, Func<bool> shown)
        {
            foreach (BoreLine each in BoreLines.All)
            {
                BoreLine line = each;
                HudRegistry.Register(new HudMenuOption
                {
                    Id = prefix + "bridge.line." + BoreLines.Key(line).Replace('_', '-'), Group = group, Row = "bridge-lines", Order = order, LucideIcon = BoreLines.Icon(line),
                    // TRANSLATORS: The name of the buttons in the roads and tracks menus, while drawing a bridge, that choose the pipes and cables it carries under its deck
                    Name = Translations.Mark("Lines under new bridges"),
                    // TRANSLATORS: Tooltip of a button in the roads and tracks menus, while drawing a bridge. {0} is a pipe or cable, such as "Water main"
                    Tooltip = () => Translations.T("New bridges carry: {0}", Translations.T(BoreLines.Name(line))),
                    // Lit for a line the bridge will carry: one chosen, or one the road or track in hand has under it anyway.
                    IsSelected = () => RoadTool.Lines.Has(line) || BoreLines.Of(RoadTool.Section).Has(line),
                    Select = () => RoadTool.Lines = RoadTool.Lines.With(line, !RoadTool.Lines.Has(line)),
                    Price = () => RoadTool.Section == null ? HudPrice.None : HudPrice.PerKm(BoreLines.LayCents(RoadTool.Section, line, 1000.0)),
                    Refusal = () => RoadTool.LineRefusal(line),
                    Shown = () => shown() && BoreLines.Offered(line),
                });
            }
        }
    }
}
