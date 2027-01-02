using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Where the network diagram writes the names of its stations (issue #675):
    /// right of the station, else left, above or below it, and not at all where
    /// every side is taken. In pixels, down the screen; first come, first served.
    /// </summary>
    public static class DiagramLabels
    {
        public struct Label
        {
            /// <summary>The middle of the station and how far its mark reaches from it.</summary>
            public float X, Y, Reach;

            public float Width, Height;

            /// <summary>Set by <see cref="Place"/>: whether there is room, and the label's upper left corner.</summary>
            public bool Shown;
            public float Left, Top;
        }

        const float Square = 64f, Air = 2f;

        /// <summary>The text size the room for a name was measured at, and that room: a letter's width and a line's height, pixels.</summary>
        public const float MeasuredTextSize = 11f, LetterWidth = 6.2f, LineHeight = 14f;

        /// <summary>The label of a name of so many letters at a text size (#1997): near enough for making room, without a pass of layout.</summary>
        public static Label Named(float x, float y, float reach, int letters, float textSize)
        {
            float scale = textSize / MeasuredTextSize;
            return new Label { X = x, Y = y, Reach = reach, Width = letters * LetterWidth * scale + 4f, Height = LineHeight * scale };
        }

        /// <summary>Places the labels in the order given: the ones that matter most first. No label covers another, or another station's mark.</summary>
        public static void Place(Label[] labels)
        {
            var taken = new Dictionary<(int x, int y), List<(float left, float top, float right, float bottom, int of)>>();
            for (int i = 0; i < labels.Length; i++)
            {
                Label l = labels[i];
                Take(l.X - l.Reach, l.Y - l.Reach, l.X + l.Reach, l.Y + l.Reach, i);
            }

            for (int i = 0; i < labels.Length; i++)
            {
                Label l = labels[i];
                for (int side = 0; side < 4 && !l.Shown; side++)
                {
                    l.Left = side == 0 ? l.X + l.Reach + Air : side == 1 ? l.X - l.Reach - Air - l.Width : l.X - l.Width * 0.5f;
                    l.Top = side == 2 ? l.Y - l.Reach - Air - l.Height : side == 3 ? l.Y + l.Reach + Air : l.Y - l.Height * 0.5f;
                    l.Shown = Free(l.Left, l.Top, l.Left + l.Width, l.Top + l.Height, i);
                }

                if (l.Shown) Take(l.Left, l.Top, l.Left + l.Width, l.Top + l.Height, -1);
                labels[i] = l;
            }

            void Take(float left, float top, float right, float bottom, int of)
            {
                for (int x = At(left); x <= At(right); x++)
                {
                    for (int y = At(top); y <= At(bottom); y++)
                    {
                        if (!taken.TryGetValue((x, y), out var list)) taken[(x, y)] = list = new List<(float, float, float, float, int)>();
                        list.Add((left, top, right, bottom, of));
                    }
                }
            }

            bool Free(float left, float top, float right, float bottom, int own)
            {
                for (int x = At(left); x <= At(right); x++)
                {
                    for (int y = At(top); y <= At(bottom); y++)
                    {
                        if (!taken.TryGetValue((x, y), out var list)) continue;
                        foreach ((float l, float t, float r, float b, int of) in list)
                        {
                            if (of != own && left < r && right > l && top < b && bottom > t) return false;
                        }
                    }
                }

                return true;
            }
        }

        static int At(float pixels) => (int)Math.Floor(pixels / Square);
    }
}
