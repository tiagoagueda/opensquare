using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Planning;
using OpenSquare.Presentation.Tools;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The reference pictures on the toolbar (issue #700): the tool and its panel, with a
    /// thumbnail per picture (its file's name on mouse-over), the files to add, and for the
    /// picture picked its opacity, width, turn, show, lock, match to real size and remove.
    /// </summary>
    public static class ReferenceImageHud
    {
        const string PanelId = "reference-image";

        static PanelFrame s_Frame;

        public static void Register(ReferenceImageTool tool)
        {
            // Registered again (a new HUD or language): the old panel leaves the screen.
            s_Frame?.Close();
            s_Frame?.Root.RemoveFromHierarchy();
            s_Frame?.Dispose();
            s_Frame = null;
            if (tool == null) return;

            HudRegistry.Register(new HudTool
            {
                // This computer's own drawing aid: no office is needed.
                Id = "planning.reference-image", Group = "Planning", Order = 26,
                Name = "Reference image: a plan or old map under the city to trace",
                Icon = IconKind.Layers, LucideIcon = "image-down",
                IsActive = () => tool != null && tool.Armed,
                Toggle = () => tool.Arm(!tool.Armed),
                Hint = () => tool.Hint(),
            });

            // TRANSLATORS: The title of the reference pictures panel. Short text: keep the translation short too
            var frame = new PanelFrame(PanelId, HudSlot.Selected, IconKind.Layers, "Reference image", pinnable: false, scroll: true);
            s_Frame = frame;
            bool listing = false;

            var pictures = Ui.Box("os-row", "os-wrap-items");
            var add = Ui.Box("os-row");
            var files = Ui.Box("os-col");
            var edit = Ui.Box("os-row", "os-wrap-items", "os-mt-s");
            var sliders = Ui.Box("os-col");
            var match = Ui.Box("os-row", "os-mt-s");
            Label note = Ui.Raw(string.Empty, "os-note", "os-wrap");
            foreach (VisualElement part in new[] { pictures, add, files, edit, sliders, match, (VisualElement)note }) frame.Body.Add(part);

            Button Glyph(string glyph, [Localised] string tooltip, Action clicked)
            {
                Button button = Ui.IconButton(IconKind.Plus, tooltip, clicked);
                button.Clear();
                button.Add(new Icon(glyph));
                return button;
            }

            // TRANSLATORS: Tooltip of a slider: how strongly a reference picture (a plan or old map on the ground) shows, from faint to solid
            var opacity = new Slider(ReferenceImage.MinOpacity, ReferenceImage.MaxOpacity) { tooltip = Translations.T("Opacity"), fill = true };
            // TRANSLATORS: Tooltip of a slider that turns (rotates) a reference picture on the ground
            var turn = new Slider(0f, 359.9f) { tooltip = Translations.T("Turn"), fill = true };
            var width = new FloatField { tooltip = Translations.T("Width on the ground, metres"), isDelayed = true };
            var distance = new FloatField { tooltip = Translations.T("How far apart the two points really are, metres") };
            opacity.RegisterValueChangedCallback(e => tool.Edit(r => r.SetOpacity(e.newValue)));
            turn.RegisterValueChangedCallback(e => tool.Edit(r => r.SetRotation(e.newValue)));
            width.RegisterValueChangedCallback(e => tool.Edit(r => r.SetWidth(e.newValue)));
            sliders.Add(opacity);
            sliders.Add(turn);
            sliders.Add(width);
            match.Add(distance);
            match.Add(Glyph("check", "Set the picture to this size", () => tool.ApplyMatch(distance.value)));

            add.Add(Glyph("plus", "Add a picture from the reference pictures folder", () =>
            {
                listing = !listing;
                Show();
            }));
            add.Add(Glyph("folder-open", "Open the reference pictures folder", () =>
            {
                ReferenceImageTool.Files(); // makes the folder
                Application.OpenURL(new Uri(ReferenceImageTool.Folder).AbsoluteUri);
            }));
            add.Add(Glyph("copy", "Add the picture whose path you copied", () => tool.AddFile(GUIUtility.systemCopyBuffer)));

            void Show()
            {
                ReferenceImageSet set = ReferenceImages.Current;
                pictures.Clear();
                for (int i = 0; i < set.Images.Count; i++)
                {
                    int index = i;
                    var button = Ui.Plain(new Button(() => tool.Select(index)));
                    button.text = string.Empty;
                    button.style.width = 72;
                    button.style.height = 54;
                    Texture2D texture = tool.TextureOf(set.Images[i]);
                    if (texture != null) button.style.backgroundImage = new StyleBackground(texture);
                    button.tooltip = Ui.Defang(set.Images[i].Name);
                    button.SetSelected(i == tool.Selected);
                    pictures.Add(button);
                }

                files.Clear();
                if (listing)
                {
                    List<string> names = ReferenceImageTool.Files();
                    foreach (string name in names)
                    {
                        string file = name;
                        var button = Ui.Plain(new Button(() =>
                        {
                            listing = false;
                            tool.AddFile(file);
                            Show();
                        }));
                        button.text = file;
                        files.Add(button);
                    }

                    if (names.Count == 0) files.Add(Ui.Text("Put PNG or JPEG pictures in the folder.", "os-note", "os-wrap"));
                }

                edit.Clear();
                ReferenceImage r = tool.SelectedImage;
                sliders.SetShown(r != null);
                match.SetShown(r != null && tool.MatchStep == 3);
                if (r != null)
                {
                    edit.Add(Glyph(r.Visible ? "eye" : "eye-off", "Show or hide this picture", () => tool.Edit(p => p.Visible = !p.Visible)));
                    Button locked = Glyph("lock", "Locked: it cannot be dragged", () => tool.Edit(p => p.Locked = !p.Locked));
                    locked.SetSelected(r.Locked);
                    edit.Add(locked);
                    Button ruler = Glyph("ruler", "Match to real size: click two points and type how far apart they are", tool.StartMatch);
                    ruler.SetSelected(tool.MatchStep > 0);
                    edit.Add(ruler);
                    edit.Add(Glyph("trash-2", "Remove this picture", tool.RemoveSelected));
                    opacity.SetValueWithoutNotify(r.Opacity);
                    turn.SetValueWithoutNotify(r.Rotation);
                    width.SetValueWithoutNotify(r.Width);
                }

                note.text = tool.Refusal != null ? Translations.T(tool.Refusal) : string.Empty;
                note.SetShown(!string.IsNullOrEmpty(note.text));
            }

            bool shown = false, stale = false;
            int seen = -1;
            void Follow()
            {
                if (tool == null || s_Frame != frame) return;
                if (tool.Armed != shown)
                {
                    shown = tool.Armed;
                    if (shown)
                    {
                        listing = ReferenceImages.Current.Images.Count == 0;
                        seen = ReferenceImages.Revision;
                        Show();
                        frame.Open();
                    }
                    else frame.Close();
                }
                else if (shown && seen != ReferenceImages.Revision)
                {
                    // Changed from outside (the key, the console, a load); a drag keeps its own controls.
                    seen = ReferenceImages.Revision;
                    stale = true;
                }

                if (!shown || !stale || Dragging()) return;
                stale = false;
                Show();
            }

            static bool Dragging() => UnityEngine.InputSystem.Mouse.current?.leftButton.isPressed ?? false;

            // Closed by its button, or by another panel taking the slot: the tool goes with it.
            frame.Closed += () =>
            {
                shown = false;
                if (tool != null) tool.Arm(false);
            };
            // Edits from the panel raise this too; rebuilding under a held slider would break its drag.
            tool.Changed += () =>
            {
                if (s_Frame != frame || !shown) return;
                // While the button is held (a slider, or a picture just picked on the map) the panel waits for it.
                stale = Dragging();
                if (!stale) Show();
            };
            frame.Root.schedule.Execute(Follow).Every(150);
            HudRegistry.Register(new HudPanel { Id = PanelId, Root = frame.Root });
        }
    }
}
