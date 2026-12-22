using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Pins;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Tools;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Map pins on the toolbar (issue #806): the tool, a panel to write a pin's words and choose its
    /// colour and who sees it, and the pins this player sees, each with Go to and (their own) Remove.
    /// A pin's words are text another player wrote, so every label shows them as plain text
    /// (<see cref="Ui.Raw"/>, <see cref="Ui.PlainAll{T}"/>, issue #1051). On the map a pin shows its words
    /// only while the pointer is on it, in a small label by the pointer.
    /// </summary>
    public static class MapPinsHud
    {
        const string PanelId = "map-pins";

        static PanelFrame s_Frame;
        static GameObject s_Overlay;

        public static void Register(MapPinTool tool)
        {
            // Registered again (a new HUD or language): the old panel and label leave the screen.
            s_Frame?.Close();
            s_Frame?.Root.RemoveFromHierarchy();
            s_Frame?.Dispose();
            s_Frame = null;
            if (s_Overlay != null) Object.Destroy(s_Overlay);
            s_Overlay = null;
            if (tool == null) return;

            HudRegistry.Register(new HudTool
            {
                // Looking and writing only: no office is needed, any player may leave a note.
                Id = "planning.pins", Group = "Planning", Order = 25, Name = "Map pins: leave a note on the map", Icon = IconKind.Bookmark,
                IsActive = () => tool != null && tool.Armed,
                Toggle = () => tool.Arm(!tool.Armed),
                Hint = () => tool.Hint(),
            });

            // TRANSLATORS: A text in the map pins hud, beside the bookmark icon. Short text: keep the translation short too
            var frame = new PanelFrame(PanelId, HudSlot.Selected, IconKind.Bookmark, "Map pins", pinnable: false, scroll: true);
            s_Frame = frame;

            var words = Ui.PlainAll(new TextField { value = tool.Draft, maxLength = MapPinBook.MaxTextChars });
            words.tooltip = Translations.T("The words on the pin");
            words.RegisterValueChangedCallback(e => tool.Draft = e.newValue ?? string.Empty);
            frame.Body.Add(words);

            Button shared = null;
            Label note = null;
            VisualElement list = null;
            var swatches = new List<Button>();
            var colours = Ui.Box("os-row", "os-wrap-items");
            for (byte i = 0; i < MapPinBook.Colours; i++)
            {
                byte colour = i;
                Button swatch = Ui.Plain(new Button(() =>
                {
                    tool.Colour = colour;
                    Show();
                }));
                swatch.text = string.Empty;
                swatch.style.width = 22;
                swatch.style.height = 22;
                swatch.style.backgroundColor = UiColours.Of(ColourPalettes.View(ColourPalettes.Current, MapPinTool.Tones[i]));
                swatches.Add(swatch);
                colours.Add(swatch);
            }

            frame.Body.Add(colours);

            shared = Ui.IconButton(IconKind.Eye, "Everyone sees this pin (off: only you)", () =>
            {
                tool.Shared = !tool.Shared;
                Show();
            });
            colours.Add(shared);

            note = Ui.Raw(string.Empty, "os-note", "os-wrap");
            frame.Body.Add(note);
            list = Ui.Box("os-col");
            frame.Body.Add(list);

            void Show()
            {
                for (int i = 0; i < swatches.Count; i++) swatches[i].SetSelected(i == tool.Colour);
                shared.SetSelected(tool.Shared);
                note.text = tool.Refusal != null ? Translations.T(tool.Refusal) : string.Empty;
                note.SetShown(!string.IsNullOrEmpty(note.text));
                Rebuild(tool, list);
            }

            bool shown = false;
            void Follow()
            {
                if (tool == null || s_Frame != frame || tool.Armed == shown) return;
                shown = tool.Armed;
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
                if (tool != null) tool.Arm(false);
            };
            tool.Changed += () =>
            {
                if (s_Frame == frame && shown) Show();
            };
            frame.Root.schedule.Execute(Follow).Every(150);
            HudRegistry.Register(new HudPanel { Id = PanelId, Root = frame.Root });

            MakeHoverLabel(tool);
        }

        static void Rebuild(MapPinTool tool, VisualElement list)
        {
            list.Clear();
            int viewer = MapPinTool.Viewer;
            foreach (MapPin pin in MapPins.Current.Pins)
            {
                if (!MapPinBook.IsVisibleTo(pin, viewer)) continue;
                MapPin captured = pin;
                var row = Ui.Box("os-row", "os-mt-s");
                var dot = Ui.Box("os-dot");
                dot.style.width = 12;
                dot.style.height = 12;
                dot.style.backgroundColor = UiColours.Of(ColourPalettes.View(ColourPalettes.Current, MapPinTool.Tones[System.Math.Min((int)pin.Colour, MapPinBook.Colours - 1)]));
                row.Add(dot);
                row.Add(Ui.Raw(pin.Text, "os-grow"));
                row.Add(Ui.IconButton(IconKind.Follow, "Go to this pin", () => tool.GoTo(captured)));
                if (pin.Owner == viewer) row.Add(Ui.IconButton(IconKind.Bulldoze, "Take this pin down", () => tool.Remove(captured.Id)));
                list.Add(row);
            }
        }

        /// <summary>The label by the pointer that reads the pin under it, on its own document over the HUD.</summary>
        static void MakeHoverLabel(MapPinTool tool)
        {
            s_Overlay = new GameObject("Map pin label");
            VisualElement root = Ui.CreateDocument(s_Overlay, sortingOrder: HudLayers.Camera);
            Label label = Ui.Raw(string.Empty, "os-panel");
            label.pickingMode = PickingMode.Ignore;
            label.style.position = Position.Absolute;
            label.style.display = DisplayStyle.None;
            root.Add(label);
            root.schedule.Execute(() =>
            {
                if (tool == null || tool.Hovered == null || root.panel == null)
                {
                    label.style.display = DisplayStyle.None;
                    return;
                }

                label.text = tool.Hovered.Text;
                Vector2 at = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(tool.HoverScreen.x + 16f, Screen.height - tool.HoverScreen.y + 16f));
                label.style.left = at.x;
                label.style.top = at.y;
                label.style.display = DisplayStyle.Flex;
            }).Every(50);
        }
    }
}
