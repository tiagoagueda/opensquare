using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Traffic;
using OpenSquare.Presentation.Tools;
using OpenSquare.Presentation.Traffic;

namespace OpenSquare.UI
{
    /// <summary>
    /// Lorry routes (issue #736): the brush in the roads menu with what it paints, and the lorry map
    /// mode with its legend. A row of the legend takes up the brush with its order.
    /// </summary>
    static class LorryRoutesHud
    {
        static MapLegend s_Legend;

        public static void Register(RoadTool road)
        {
            HudRegistry.Register(new HudTool
            {
                Id = "road.lorries", Group = "Roads", Order = 0, Name = "Lorry routes: where lorries go through", Icon = IconKind.Freight, LucideIcon = "truck",
                PutsUpBuildings = () => false,
                IsActive = () => road != null && road.CurrentMode == RoadTool.Mode.LorryRoutes,
                Toggle = () => road.SetMode(road.CurrentMode == RoadTool.Mode.LorryRoutes ? RoadTool.Mode.None : RoadTool.Mode.LorryRoutes),
                Hint = () => road.Hint(),
            });

            void Paint(LorryBan order)
            {
                RoadTool.LorryOrder = order;
                if (road.CurrentMode != RoadTool.Mode.LorryRoutes) road.SetMode(RoadTool.Mode.LorryRoutes);
            }

            void Option(string id, [Localised] string name, string icon, LorryBan order, int place) => HudRegistry.Register(new HudMenuOption
            {
                Id = id, Group = "Roads", Row = "lorries", Order = place, Name = name, LucideIcon = icon,
                IsSelected = () => RoadTool.LorryOrder == order,
                Select = () => Paint(order),
            });

            Option("road.lorries.route", "Lorry route", "truck", LorryBan.Route, 350);
            Option("road.lorries.access", "No through lorries: access only", "octagon", LorryBan.ExceptAccess, 351);
            Option("road.lorries.closed", "No lorries at all", "ban", LorryBan.All, 352);
            Option("road.lorries.clear", "No order: take it away", "undo-2", LorryBan.None, 353);

            HudRegistry.Register(new HudOverlay
            {
                // TRANSLATORS: A map mode and the title of its legend: the roads marked for lorries to go through the town
                Id = "lorries", Name = "Lorry routes", Icon = IconKind.Freight,
                IsShown = () => LorryMapView.Shown,
                Show = shown => LorryMapView.Shown = shown,
            });

            // Registered again (a new HUD): the old legend leaves the screen.
            s_Legend?.Root.RemoveFromHierarchy();
            // TRANSLATORS: A map mode and the title of its legend: the roads marked for lorries to go through the town
            var legend = new MapLegend(IconKind.Freight, "Lorry routes", () => Close(road), lens: "lorries");
            s_Legend = legend;
            string language = null;
            ColourPalette palette = ColourPalettes.Current;
            UnitSystem units = DisplayUnits.System;
            var metres = new double[LorryMapView.Metres.Length];

            void Refresh()
            {
                legend.Root.SetShown(LorryMapView.Visible);
                if (!LorryMapView.Visible) return;
                bool same = language == Translations.Language && palette == ColourPalettes.Current && units == DisplayUnits.System;
                for (int i = 0; i < metres.Length; i++)
                {
                    same &= metres[i] == LorryMapView.Metres[i];
                    metres[i] = LorryMapView.Metres[i];
                }

                if (same)
                {
                    legend.Refresh();
                    return;
                }

                language = Translations.Language;
                palette = ColourPalettes.Current;
                units = DisplayUnits.System;
                MapLegend.Entry Row(LorryRoad kind, string name, LorryBan order) => new MapLegend.Entry
                {
                    Id = "lorries." + kind.ToString().ToLowerInvariant(),
                    Colour = LorryMapView.ColourOf(kind),
                    Name = name + "  " + DisplayUnits.Length(metres[(int)kind]),
                    IsPicked = () => RoadTool.PaintingLorryRoutes && RoadTool.LorryOrder == order,
                    Pick = () => Paint(order),
                };
                legend.SetEntries(new[]
                {
                    // TRANSLATORS: A row of the lorry map's legend, before its length. Short text: keep the translation short too
                    Row(LorryRoad.Route, Translations.T("Lorry route"), LorryBan.Route),
                    // TRANSLATORS: A row of the lorry map's legend, before its length. Short text: keep the translation short too
                    Row(LorryRoad.Open, Translations.T("Open to lorries"), LorryBan.None),
                    // TRANSLATORS: A row of the lorry map's legend, before its length. Short text: keep the translation short too
                    Row(LorryRoad.Access, Translations.T("Access only"), LorryBan.ExceptAccess),
                    // TRANSLATORS: A row of the lorry map's legend, before its length. Short text: keep the translation short too
                    Row(LorryRoad.Closed, Translations.T("No lorries"), LorryBan.All),
                });
            }

            legend.Root.schedule.Execute(Refresh).Every(250);
            Refresh();
            HudRegistry.Register(new HudPanel { Id = "lorries.legend", Root = legend.Root });
        }

        static void Close(RoadTool road)
        {
            LorryMapView.Shown = false;
            if (road != null && road.CurrentMode == RoadTool.Mode.LorryRoutes) road.SetMode(RoadTool.Mode.None);
        }
    }
}
