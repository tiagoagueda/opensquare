using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Underground;
using OpenSquare.Presentation.Terrain;
using OpenSquare.Presentation.Underground;

namespace OpenSquare.UI
{
    /// <summary>
    /// The underground view on the toolbar: one button opening see-through
    /// (x-ray) and cut-away (slice) pictograms, with the slice's depth and its
    /// up and down arrows in a second row. Also listed with the overlays.
    /// </summary>
    public static class UndergroundHud
    {
        public static void Register()
        {
            // TRANSLATORS: A name or label in the underground hud. Short text: keep the translation short too
            string group = Translations.Mark("Underground");

            void View(string id, [Localised] string name, IconKind icon, string key, UndergroundViewMode mode) => HudRegistry.Register(new HudTool
            {
                Id = id, Group = group, Order = 60, Name = name, Icon = icon, Key = key,
                IsActive = () => UndergroundView.Mode == mode,
                Toggle = () => UndergroundView.SetMode(UndergroundView.Mode == mode ? UndergroundViewMode.Off : mode),
                Hint = UndergroundView.Hint,
            });
            View("underground.xray", "See through the ground (U)", IconKind.Underground, "U", UndergroundViewMode.XRay);
            View("underground.slice", "Cut the ground away to a depth (U, then I and K)", IconKind.Lower, null, UndergroundViewMode.Slice);

            // The water surface hidden, to see the beds under it (#1267); with the views above, a tunnel under a river shows whole.
            HudRegistry.Register(new HudTool
            {
                Id = "underground.nowater", Group = group, Order = 60, Name = "Hide the water, to see the beds (Shift+I)", Icon = IconKind.Water, Key = "Shift+I",
                IsActive = () => WaterView.Hidden,
                Toggle = WaterView.Toggle,
                Hint = WaterView.Hint,
            });

            HudRegistry.Register(new HudMenuOption
            {
                Id = "underground.slice.up", Group = group, Row = "slice", Order = 100, Name = "Cut shallower (I)", Icon = IconKind.Raise,
                Select = () => UndergroundView.StepSlice(-1),
            });
            HudRegistry.Register(new HudMenuOption
            {
                Id = "underground.slice.depth", Group = group, Row = "slice", Order = 101, Name = "Depth of the cut", LucideIcon = "ruler",
                Value = () => "−" + DisplayUnits.Length(UndergroundView.SliceDepth),
            });
            HudRegistry.Register(new HudMenuOption
            {
                Id = "underground.slice.down", Group = group, Row = "slice", Order = 102, Name = "Cut deeper (K)", Icon = IconKind.Lower,
                Select = () => UndergroundView.StepSlice(1),
            });

            // TRANSLATORS: A text in the underground hud, beside the underground icon. Short text: keep the translation short too
            HudRegistry.Register(new HudMenu { Group = group, Name = "Underground", Icon = IconKind.Underground });
            HudRegistry.Register(new HudOverlay
            {
                // TRANSLATORS: A text in the underground hud, beside the underground icon. Short text: keep the translation short too
                Id = "underground", Name = "Underground", Icon = IconKind.Underground,
                IsShown = () => UndergroundView.Mode != UndergroundViewMode.Off,
                Show = shown => UndergroundView.SetMode(shown ? UndergroundViewMode.XRay : UndergroundViewMode.Off),
            });

            // TRANSLATORS: A map lens title in the underground hud, beside the underground icon. Short text: keep the translation short too
            // Its legend: what the see-through view draws, in the colours it draws them (issue #479).
            var legend = new MapLegend(IconKind.Underground, "Underground", () => UndergroundView.SetMode(UndergroundViewMode.Off), lens: "underground");
            MapModeLegend.Host(legend, "underground.legend", () => UndergroundView.Mode != UndergroundViewMode.Off, Rows);
        }

        /// <summary>Each kind of work below ground in the colour the view draws it.</summary>
        static IEnumerable<MapLegend.Entry> Rows() => new[]
        {
            // TRANSLATORS: A row in a panel in the underground hud. Short text: keep the translation short too
            MapModeLegend.Row(UndergroundView.BucketColour(UndergroundView.Water), Translations.T("Water pipe")),
            // TRANSLATORS: A row in a panel in the underground hud. Short text: keep the translation short too
            MapModeLegend.Row(UndergroundView.BucketColour(UndergroundView.Power), Translations.T("Power cable")),
            // TRANSLATORS: A row in a panel in the underground hud. Short text: keep the translation short too
            MapModeLegend.Row(UndergroundView.BucketColour(UndergroundView.Sewage), Translations.T("Sewer")),
            // TRANSLATORS: A row in a panel in the underground hud. Short text: keep the translation short too
            MapModeLegend.Row(UndergroundView.BucketColour(UndergroundView.Heating), Translations.T("District heating")),
            // TRANSLATORS: A row in a panel in the underground hud. Short text: keep the translation short too
            MapModeLegend.Row(UndergroundView.BucketColour(UndergroundView.Fibre), Translations.T("Fibre cable")),
            // TRANSLATORS: A row in a panel in the underground hud. Short text: keep the translation short too
            MapModeLegend.Row(UndergroundView.BucketColour(UndergroundView.Gas), Translations.T("Gas main")),
            // TRANSLATORS: A row in a panel in the underground hud. Short text: keep the translation short too
            MapModeLegend.Row(UndergroundView.BucketColour(UndergroundView.OtherLine), Translations.T("Other pipes")),
            // TRANSLATORS: A row in a panel in the underground hud. Short text: keep the translation short too
            MapModeLegend.Row(UndergroundView.BucketColour(UndergroundView.Foundation), Translations.T("Foundations")),
            // TRANSLATORS: A row in a panel in the underground hud. Short text: keep the translation short too
            MapModeLegend.Row(UndergroundView.BucketColour(UndergroundView.CarPark), Translations.T("Car park")),
            // TRANSLATORS: A row in a panel in the underground hud. Short text: keep the translation short too
            MapModeLegend.Row(UndergroundView.BucketColour(UndergroundView.Tunnel), Translations.T("Tunnel")),
            // TRANSLATORS: A row in a panel in the underground hud. Short text: keep the translation short too
            MapModeLegend.Row(UndergroundView.BucketColour(UndergroundView.Station), Translations.T("Station")),
            // TRANSLATORS: A row in a panel in the underground hud. Short text: keep the translation short too
            MapModeLegend.Row(UndergroundView.BucketColour(UndergroundView.Gallery), Translations.T("Utility gallery")),
            // TRANSLATORS: A row in a panel in the underground hud. Short text: keep the translation short too
            MapModeLegend.Row(UndergroundView.BucketColour(UndergroundView.Platform), Translations.T("Platform")),
            // TRANSLATORS: A row in a panel in the underground hud. Short text: keep the translation short too
            MapModeLegend.Row(UndergroundView.BucketColour(UndergroundView.Train), Translations.T("Underground train")),
        };
    }
}
