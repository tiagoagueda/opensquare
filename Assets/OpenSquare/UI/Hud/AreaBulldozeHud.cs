using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Tools;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Clearing an area on the toolbar (issue #689): the tool, and its panel
    /// with what to take (roads, buildings, props, trees, utilities, stops and stations, walls and canals, underground), how
    /// many of each the rectangle holds, and the button that confirms.
    /// </summary>
    public static class AreaBulldozeHud
    {
        const string PanelId = "area-bulldoze";

        static PanelFrame s_Frame;

        public static void Register(AreaBulldozeTool tool)
        {
            // Registered again (a new HUD or language): the old panel leaves the screen.
            s_Frame?.Close();
            s_Frame?.Root.RemoveFromHierarchy();
            s_Frame?.Dispose();
            s_Frame = null;
            if (tool == null) return;

            HudRegistry.Register(new HudTool
            {
                // Not "road.": each thing removed is checked against the office that may remove it.
                Id = "bulldoze.area", Group = "Roads", Order = 0, Name = "Clear an area", Icon = IconKind.Bulldoze, LucideIcon = "square-dashed",
                IsActive = () => tool != null && tool.Active,
                Toggle = () => tool.SetActive(!tool.Active),
                Hint = () => tool.Hint(),
            });

            var frame = new PanelFrame(PanelId, HudSlot.Selected, IconKind.Bulldoze, "Clear an area", pinnable: false, scroll: false);
            s_Frame = frame;

            var kinds = new List<(DemolitionFilter kind, Button button)>();
            var row = Ui.Box("os-row", "os-wrap-items");
            void Kind(DemolitionFilter kind)
            {
                var button = Ui.Plain(new Button(() => tool.Toggle(kind)));
                kinds.Add((kind, button));
                row.Add(button);
            }

            Kind(DemolitionFilter.Roads);
            Kind(DemolitionFilter.Buildings);
            Kind(DemolitionFilter.Props);
            Kind(DemolitionFilter.Trees);
            Kind(DemolitionFilter.Utilities);
            Kind(DemolitionFilter.Transport);
            Kind(DemolitionFilter.Waterworks);
            Kind(DemolitionFilter.Woodland);
            Kind(DemolitionFilter.Underground);
            frame.Body.Add(row);

            Label summary = Ui.Raw(string.Empty, "os-note", "os-wrap");
            frame.Body.Add(summary);
            var buttons = Ui.Box("os-row");
            // TRANSLATORS: A button label in the area bulldoze hud (element os-primary). Short text: keep the translation short too
            Button remove = Ui.Button("Remove", tool.Confirm, "os-primary");
            buttons.Add(remove);
            // TRANSLATORS: A button label in the area bulldoze hud. Short text: keep the translation short too
            buttons.Add(Ui.Button("Cancel", tool.Clear));
            frame.Body.Add(buttons);

            void Show()
            {
                foreach ((DemolitionFilter kind, Button button) in kinds)
                {
                    // TRANSLATORS: A label in the area bulldoze hud. {0} is the name; {1} is a number
                    button.text = tool.Found == null ? Name(kind) : Translations.T("{0} ({1})", Name(kind), tool.Found.Count(kind));
                    button.SetSelected(tool.Takes(kind));
                }

                summary.text = Summary(tool);
                buttons.SetShown(tool.Waiting);
                remove.SetEnabled(tool.Chosen.Count > 0 && !tool.TooDear);
            }

            bool shown = false;
            void Follow()
            {
                if (tool == null || s_Frame != frame) return;
                if (tool.Active == shown) return;
                shown = tool.Active;
                if (shown)
                {
                    Show();
                    frame.Open();
                }
                else
                {
                    frame.Close();
                }
            }

            // Closed by its button, or by another panel taking the slot: the tool goes with it.
            frame.Closed += () =>
            {
                shown = false;
                if (tool != null) tool.SetActive(false);
            };
            tool.Changed += () =>
            {
                if (s_Frame == frame) Show();
            };
            frame.Root.schedule.Execute(Follow).Every(150);
            HudRegistry.Register(new HudPanel { Id = PanelId, Root = frame.Root });
        }

        static string Name(DemolitionFilter kind) => kind switch
        {
            // TRANSLATORS: A text in the area bulldoze hud. Short text: keep the translation short too
            DemolitionFilter.Roads => Translations.T("Roads"),
            // TRANSLATORS: A text in the area bulldoze hud. Short text: keep the translation short too
            DemolitionFilter.Buildings => Translations.T("Buildings"),
            // TRANSLATORS: A text in the area bulldoze hud. Short text: keep the translation short too
            DemolitionFilter.Props => Translations.T("Props"),
            // TRANSLATORS: A text in the area bulldoze hud. Short text: keep the translation short too
            DemolitionFilter.Trees => Translations.T("Trees"),
            // TRANSLATORS: A text in the area bulldoze hud. Short text: keep the translation short too
            DemolitionFilter.Utilities => Translations.T("Utilities"),
            DemolitionFilter.Transport => Translations.T("Stops and stations"),
            DemolitionFilter.Waterworks => Translations.T("Walls and canals"),
            // TRANSLATORS: A text in the area bulldoze hud. Short text: keep the translation short too
            DemolitionFilter.Woodland => Translations.T("Natural woodland"),
            // TRANSLATORS: A text in the area bulldoze hud. Short text: keep the translation short too
            _ => Translations.T("Underground"),
        };

        static string Summary(AreaBulldozeTool tool)
        {
            if (!tool.Waiting) return Translations.T("Choose what to take, then drag a rectangle on the map.");
            int comeBack = 0;
            foreach (AreaBulldoze.Item item in tool.Chosen)
            {
                // Props, trees, stops, walls, canals and platforms (with their track) can be put back.
                if (item.AssetId != null || item.Remake != null || item.Command is ClearPlatformsCommand) comeBack++;
            }

            var lines = new List<string>
            {
                tool.Chosen.Count == 0
                    ? Translations.T("Nothing of what is chosen is inside.")
                    : comeBack > 0
                        // TRANSLATORS: A text in the area bulldoze hud. {0} is the count; {1} is the come back
                        ? Translations.T("To remove: {0}. Undo (Ctrl+Z) puts back {1} of them (props, trees, stops, platforms, walls and canals) for what taking them gave back, for a minute; the rest stays gone.", tool.Chosen.Count, comeBack)
                        // TRANSLATORS: A text in the area bulldoze hud. {0} is the count
                        : Translations.T("To remove: {0}. There is no undo.", tool.Chosen.Count),
            };
            if (tool.WoodlandReason() is string woods) lines.Add(woods);
            // TRANSLATORS: A text in the area bulldoze hud. {0} is the count
            if (tool.Found.ProtectedWoodland > 0) lines.Add(Translations.N(tool.Found.ProtectedWoodland, "{0} stand of woodland on protected land stays.", "{0} stands of woodland on protected land stay.",
                DisplayUnits.Count(tool.Found.ProtectedWoodland)));
            // TRANSLATORS: A text in the area bulldoze hud (#1580): drawn platforms, and the track beside them, that are not taken. {0} is how many
            if (tool.Found.PlatformsStay > 0) lines.Add(Translations.N(tool.Found.PlatformsStay,
                "{0} platform and its track stay: a line stops there, it belongs to a landmark, or it is not wholly inside.",
                "{0} platforms and their track stay: lines stop there, they belong to a landmark, or they are not wholly inside.",
                DisplayUnits.Count(tool.Found.PlatformsStay)));
            // TRANSLATORS: A text in the area bulldoze hud. {0} is the left out
            if (tool.LeftOut > 0) lines.Add(Translations.T("{0} more are over the limit of one go: drag again for them.", tool.LeftOut));
            // TRANSLATORS: A text in the area bulldoze hud. {0} is the not allowed
            if (tool.NotAllowed > 0) lines.Add(Translations.T("{0} are not your office's to remove.", tool.NotAllowed));
            // TRANSLATORS: A text in the area bulldoze hud. {0} is the hidden
            if (tool.Found.Hidden > 0) lines.Add(Translations.T("{0} lie right on something else and stay this time.", tool.Found.Hidden));
            return string.Join("\n", lines);
        }
    }
}
