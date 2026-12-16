using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Net;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The picture code on screen (#1165): its pictures from the atlas the
    /// game ships (<see cref="SessionCode.AtlasFile"/>), each with its name on
    /// mouse-over; a row showing a code; and the picker a joiner clicks a code
    /// in, eight slots in order over a grid of the whole set. The logic is in
    /// <see cref="SessionCode"/>; this only draws it.
    /// </summary>
    public static class SessionCodeView
    {
        static Texture2D s_Atlas;
        static Sprite[] s_Sprites;
        static bool s_Tried;
        static bool s_GridOpen;

        /// <summary>The sprite of picture <paramref name="index"/>; null when the atlas cannot be read.</summary>
        static Sprite SpriteOf(int index)
        {
            if (!s_Tried)
            {
                s_Tried = true;
                try
                {
                    byte[] png = File.ReadAllBytes(Path.Combine(Application.streamingAssetsPath, SessionCode.AtlasFile));
                    var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                    if (texture.LoadImage(png, true))
                    {
                        s_Atlas = texture;
                        s_Sprites = new Sprite[SessionCode.SetSize];
                    }
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    Debug.LogWarning("OpenSquare: cannot read the picture code's pictures: " + e.Message);
                }
            }

            if (s_Atlas == null || index < 0 || index >= SessionCode.SetSize)
            {
                return null;
            }

            if (s_Sprites[index] == null)
            {
                int cell = SessionCode.AtlasCell;
                int x = index % SessionCode.AtlasColumns * cell;
                int y = s_Atlas.height - (index / SessionCode.AtlasColumns + 1) * cell; // rows counted from the top
                s_Sprites[index] = Sprite.Create(s_Atlas, new Rect(x, y, cell, cell), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            }

            return s_Sprites[index];
        }

        /// <summary>Picture <paramref name="index"/>, its name in a tooltip; its emoji as text when the atlas is missing.</summary>
        public static VisualElement Picture(int index)
        {
            var e = Ui.Box("os-code-picture");
            Sprite sprite = SpriteOf(index);
            if (sprite != null)
            {
                e.style.backgroundImage = new StyleBackground(sprite);
            }
            else
            {
                e.Add(Ui.Raw(SessionCode.Pictures[index].Emoji));
            }

            e.tooltip = SessionCode.ShownName(SessionCode.Pictures[index].Name);
            return e;
        }

        /// <summary>A code's pictures in order, with a button that copies it as text (its names) to read out or paste.</summary>
        public static VisualElement Row(IReadOnlyList<int> code)
        {
            var row = Ui.Box("os-code-row");
            foreach (int i in code)
            {
                row.Add(Picture(i));
            }

            string names = SessionCode.ToNames(code, SessionCode.ShownName);
            row.tooltip = names;
            row.Add(Ui.IconButton(IconKind.CopyDay, "Copy the picture code as words", () => GUIUtility.systemCopyBuffer = names, "os-lead"));
            return row;
        }

        /// <summary>
        /// The picker: <see cref="SessionCode.Length"/> slots filled in the
        /// order clicked, a button that takes the last one back, one that
        /// shows or hides the grid of every picture, and the grid (shown
        /// until the code is whole). <paramref name="changed"/> hears the pictures
        /// chosen so far after each click; <paramref name="chosen"/> holds them
        /// (kept by the page, so they survive a rebuild).
        /// </summary>
        public static VisualElement Picker(List<int> chosen, Action changed)
        {
            var box = Ui.Box("os-col");
            var slots = Ui.Box("os-code-row");
            var grid = Ui.Box("os-code-grid");
            void ShowGrid() => grid.SetShown(s_GridOpen && chosen.Count < SessionCode.Length);

            void ShowSlots()
            {
                slots.Clear();
                for (int i = 0; i < SessionCode.Length; i++)
                {
                    slots.Add(i < chosen.Count ? Picture(chosen[i]) : Ui.Box("os-code-slot"));
                }

                Button back = Ui.IconButton(IconKind.Previous, "Take the last picture back", () =>
                {
                    if (chosen.Count == 0)
                    {
                        return;
                    }

                    chosen.RemoveAt(chosen.Count - 1);
                    ShowSlots();
                    changed?.Invoke();
                }, "os-lead");
                back.SetEnabled(chosen.Count > 0);
                slots.Add(back);
                Button open = Ui.IconButton(IconKind.Grid, "Show or hide the pictures to click", () =>
                {
                    s_GridOpen = !s_GridOpen;
                    ShowSlots();
                }, "os-lead");
                open.SetSelected(s_GridOpen);
                slots.Add(open);
                ShowGrid();
            }

            for (int i = 0; i < SessionCode.SetSize; i++)
            {
                int index = i;
                var cell = Ui.Plain(new Button(() =>
                {
                    if (chosen.Count >= SessionCode.Length)
                    {
                        return;
                    }

                    chosen.Add(index);
                    ShowSlots();
                    changed?.Invoke();
                }));
                cell.AddToClassList("os-code-cell");
                VisualElement picture = Picture(index);
                cell.tooltip = picture.tooltip;
                picture.tooltip = null;
                picture.pickingMode = PickingMode.Ignore;
                cell.Add(picture);
                grid.Add(cell);
            }

            ShowSlots();
            box.Add(slots);
            box.Add(grid);
            return box;
        }
    }
}
