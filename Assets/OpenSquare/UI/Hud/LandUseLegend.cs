using System;
using System.Linq;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Presentation.Tools;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The legend of the land-use plan (L): every class with its colour on the
    /// map. The rows are brushes: click one, then paint. In the scenario editor
    /// (F9) the plan changes as the brush moves; in a game a stroke is a
    /// request that goes through politics where the ruleset says. Below the
    /// rows: the brush size, undo (Ctrl+Z), what came of the last request, and
    /// how many changes are waiting for a decision (striped on the map).
    /// </summary>
    public static class LandUseLegend
    {
        public static VisualElement Build(LandUseTool tool)
        {
            // TRANSLATORS: A map lens title in the land use legend, beside the land use icon. Short text: keep the translation short too
            var legend = new MapLegend(IconKind.LandUse, "Land-use plan", () => tool.Show(false), lens: "landuse");
            bool? editor = null;

            legend.SetEntries(((LandUse[])Enum.GetValues(typeof(LandUse))).Select(use => new MapLegend.Entry
            {
                Colour = LandUsePlan.Colour(use),
                Name = Name(use),
                IsPicked = () => tool != null && tool.Brush == use,
                Pick = () => tool.Pick(tool.Brush == use ? (LandUse?)null : use),
            }));

            var tools = Ui.Box("os-row", "os-mt-s");
            // TRANSLATORS: A button label in the land use legend, beside the minus icon
            tools.Add(Ui.IconButton(IconKind.Minus, "Smaller brush ([)", () => tool.ResizeBrush(false), "os-quiet"));
            Label size = Ui.Raw(string.Empty, "os-legend-name", "os-grow");
            tools.Add(size);
            // TRANSLATORS: A button label in the land use legend, beside the plus icon
            tools.Add(Ui.IconButton(IconKind.Plus, "Larger brush (])", () => tool.ResizeBrush(true), "os-quiet"));
            Button undo = Ui.IconButton(IconKind.Restore, "Undo the last change (Ctrl+Z)", () => tool.Undo(), "os-quiet");
            tools.Add(undo);
            legend.AddBelow(tools);
            Label status = Ui.Raw(string.Empty, "os-note", "os-legend-note");
            legend.AddBelow(status);

            void Refresh()
            {
                legend.Root.SetShown(tool != null && tool.Shown);
                if (tool == null || !tool.Shown) return;

                // The scenario editor can be switched on and off (F9) while the legend is up.
                if (editor != GameSession.IsScenarioEditor)
                {
                    editor = GameSession.IsScenarioEditor;
                    legend.SetNote(editor.Value
                        ? Translations.T("Pick a class, then paint on the map; [ and ] change the brush size.")
                        : Translations.T("Pick a class and paint the change you want: each stroke is a proposal, decided as the ruleset says."));
                }

                size.text = DisplayUnits.Length(tool.Radius);
                undo.SetEnabled(tool.CanUndo);
                string said = tool.Status;
                string text = said != null ? Translations.T(said) : string.Empty;
                double wood = tool.WoodAtRisk;
                if (wood >= 0.05)
                {
                    // TRANSLATORS: A text in the land use legend, while the brush is over woods. {0} is an area
                    string risk = Translations.T("{0} of woods here could be built on. They stand until something is built.", DisplayUnits.Area(wood * 10_000.0));
                    text = text.Length > 0 ? text + "\n" + risk : risk;
                }

                int pending = tool.PendingCount;
                if (pending > 0)
                {
                    // TRANSLATORS: A text in the land use legend. {0} is the count
                    // The changes waiting for politics are striped on the map in their new class's colour.
                    string waiting = Translations.N(pending, "{0} plan change waiting for a decision: striped on the map.",
                        "{0} plan changes waiting for a decision: striped on the map.");
                    text = text.Length > 0 ? text + "\n" + waiting : waiting;
                }

                status.text = text;
                status.SetShown(text.Length > 0);
                legend.Refresh();
            }

            legend.Root.schedule.Execute(Refresh).Every(200);
            Refresh();
            return legend.Root;
        }

        /// <summary>The class's name in the player's language.</summary>
        public static string Name(LandUse use) => use switch
        {
            // TRANSLATORS: A text in the land use legend. Short text: keep the translation short too
            LandUse.Residential => Translations.T("Residential"),
            // TRANSLATORS: A text in the land use legend. Short text: keep the translation short too
            LandUse.Commercial => Translations.T("Commercial"),
            // TRANSLATORS: A text in the land use legend. Short text: keep the translation short too
            LandUse.IndustrialLight => Translations.T("Light industry"),
            // TRANSLATORS: A text in the land use legend. Short text: keep the translation short too
            LandUse.IndustrialHeavy => Translations.T("Heavy industry"),
            // TRANSLATORS: A text in the land use legend. Short text: keep the translation short too
            LandUse.Agricultural => Translations.T("Agricultural"),
            // TRANSLATORS: A text in the land use legend. Short text: keep the translation short too
            LandUse.Natural => Translations.T("Natural"),
            // TRANSLATORS: A text in the land use legend. Short text: keep the translation short too
            LandUse.Protected => Translations.T("Protected reserve"),
            // TRANSLATORS: A text in the land use legend. Short text: keep the translation short too
            LandUse.Park => Translations.T("Park"),
            // TRANSLATORS: A text in the land use legend. Short text: keep the translation short too
            LandUse.Transport => Translations.T("Transport"),
            // TRANSLATORS: A text in the land use legend. Short text: keep the translation short too
            _ => Translations.T("Unplanned"),
        };
    }
}
