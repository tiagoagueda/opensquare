using System;
using System.Collections.Generic;
using System.Globalization;
using OpenSquare.Core.Roads.Markings;

namespace OpenSquare.Core.Roads.Paint
{
    /// <summary>
    /// Letters and pictures painted on a road (issue #1406), as convex shapes in the lane's own frame: metres
    /// right and forward from the middle of the text. The letters are the game's own, drawn with straight strokes
    /// on a grid of 4 by 6, stretched along the road so a driver reads them at a low angle. Capitals of the Latin
    /// alphabet, digits and a few signs; other scripts are a later step. Pure.
    /// </summary>
    public static class RoadLettering
    {
        /// <summary>The longest text, characters.</summary>
        public const int MaxLength = 24;

        /// <summary>Length of a letter along the road and its usual width, metres.</summary>
        public const float LetterLength = 2.4f, LetterWidth = 0.6f;

        /// <summary>A letter narrower than this is hard to read: the text goes on two lines instead, metres.</summary>
        public const float LeastWidth = 0.32f;

        const float GridX = 4f, GridY = 6f, Stroke = 0.7f;

        // Strokes on the grid: "x y x y ..." a line, "|" between lines.
        static readonly Dictionary<char, string> s_Glyphs = new Dictionary<char, string>
        {
            ['A'] = "0 0 0 4 2 6 4 4 4 0|0 2.5 4 2.5", ['B'] = "0 0 0 6 3 6 4 5 4 4 3 3 0 3|3 3 4 2 4 1 3 0 0 0",
            ['C'] = "4 5 3 6 1 6 0 5 0 1 1 0 3 0 4 1", ['D'] = "0 0 0 6 2.5 6 4 4.5 4 1.5 2.5 0 0 0",
            ['E'] = "4 6 0 6 0 0 4 0|0 3 3 3", ['F'] = "4 6 0 6 0 0|0 3 3 3", ['G'] = "4 5 3 6 1 6 0 5 0 1 1 0 3 0 4 1 4 3 2 3",
            ['H'] = "0 0 0 6|4 0 4 6|0 3 4 3", ['I'] = "2 0 2 6", ['J'] = "4 6 4 1 3 0 1 0 0 1", ['K'] = "0 0 0 6|4 6 0 2.5|1.5 3.8 4 0",
            ['L'] = "0 6 0 0 4 0", ['M'] = "0 0 0 6 2 3 4 6 4 0", ['N'] = "0 0 0 6 4 0 4 6", ['O'] = "1 0 0 1 0 5 1 6 3 6 4 5 4 1 3 0 1 0",
            ['P'] = "0 0 0 6 3 6 4 5 4 4 3 3 0 3", ['Q'] = "1 0 0 1 0 5 1 6 3 6 4 5 4 1 3 0 1 0|2.5 1.5 4 0",
            ['R'] = "0 0 0 6 3 6 4 5 4 4 3 3 0 3|2 3 4 0", ['S'] = "4 5 3 6 1 6 0 5 0 4 1 3 3 3 4 2 4 1 3 0 1 0 0 1", ['T'] = "0 6 4 6|2 6 2 0",
            ['U'] = "0 6 0 1 1 0 3 0 4 1 4 6", ['V'] = "0 6 2 0 4 6", ['W'] = "0 6 1 0 2 4 3 0 4 6", ['X'] = "0 0 4 6|0 6 4 0", ['Y'] = "0 6 2 3 4 6|2 3 2 0",
            ['Z'] = "0 6 4 6 0 0 4 0",
            ['0'] = "1 0 0 1 0 5 1 6 3 6 4 5 4 1 3 0 1 0", ['1'] = "1 5 2 6 2 0", ['2'] = "0 5 1 6 3 6 4 5 4 4 0 0 4 0",
            ['3'] = "0 5 1 6 3 6 4 5 4 4 3 3 1.5 3|3 3 4 2 4 1 3 0 1 0 0 1", ['4'] = "3 0 3 6 0 2 4 2", ['5'] = "4 6 0 6 0 3.5 3 3.5 4 2.5 4 1 3 0 1 0 0 1",
            ['6'] = "4 5 3 6 1 6 0 5 0 1 1 0 3 0 4 1 4 2.5 3 3.5 0 3.5", ['7'] = "0 6 4 6 1.5 0", ['8'] = "1 3 0 4 0 5 1 6 3 6 4 5 4 4 3 3 1 3 0 2 0 1 1 0 3 0 4 1 4 2 3 3",
            ['9'] = "0 1 1 0 3 0 4 1 4 5 3 6 1 6 0 5 0 3.5 1 2.5 4 2.5",
            ['-'] = "0.5 3 3.5 3", ['/'] = "0 0 4 6", ['!'] = "2 6 2 2|2 0.7 2 0", ['+'] = "2 1 2 5|0 3 4 3", ['.'] = "2 0.7 2 0",
        };

        /// <summary>The text as it is painted: capitals, one space between words, none round them.</summary>
        public static string Clean(string text) =>
            string.Join(" ", (text ?? string.Empty).ToUpperInvariant().Split(new[] { ' ', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries));

        /// <summary>Whether it can be painted: not empty, not too long, and every character one of the game's letters.</summary>
        public static bool CanPaint(string text)
        {
            string clean = Clean(text);
            if (clean.Length == 0 || clean.Length > MaxLength) return false;
            foreach (char c in clean)
            {
                if (c != ' ' && !s_Glyphs.ContainsKey(c)) return false;
            }

            return true;
        }

        /// <summary>
        /// The lines a text takes in a lane: one when its letters stay wide enough, else a word a line, and how wide each
        /// letter is. The first word is the one a driver comes to first.
        /// </summary>
        public static List<string> Lines(string text, float laneWidth, out float letter)
        {
            string clean = Clean(text);
            float room = Math.Max(0.5f, laneWidth - 0.6f);
            letter = Fit(clean.Length, room);
            if (letter >= LeastWidth || clean.IndexOf(' ') < 0) return new List<string> { clean };
            var words = new List<string>(clean.Split(' '));
            int longest = 1;
            foreach (string word in words) longest = Math.Max(longest, word.Length);
            letter = Fit(longest, room);
            return words;
        }

        /// <summary>A letter's width when this many share the room, a quarter of a letter between them.</summary>
        static float Fit(int letters, float room) => Math.Min(LetterWidth, room / Math.Max(1f, letters * 1.35f - 0.35f));

        /// <summary>The shapes of a text in a lane this wide, <paramref name="scale"/> times the usual size, its middle at 0.</summary>
        public static void Text(string text, float laneWidth, float scale, List<ShapePoint[]> into)
        {
            List<string> lines = Lines(text, laneWidth, out float letter);
            letter *= scale;
            float length = LetterLength * scale, gap = length * 0.6f;
            float total = lines.Count * length + (lines.Count - 1) * gap;
            for (int n = 0; n < lines.Count; n++)
            {
                string line = lines[n];
                float width = letter * (line.Length * 1.35f - 0.35f), y = -total * 0.5f + n * (length + gap);
                for (int i = 0; i < line.Length; i++)
                {
                    if (line[i] != ' ' && s_Glyphs.TryGetValue(line[i], out string glyph))
                    {
                        Strokes(glyph, -width * 0.5f + i * letter * 1.35f, y, letter / GridX, length / GridY, Stroke, into);
                    }
                }
            }
        }

        /// <summary>Half the width and length a text takes, metres.</summary>
        public static void HalfSize(string text, float laneWidth, float scale, out float x, out float y)
        {
            List<string> lines = Lines(text, laneWidth, out float letter);
            int longest = 1;
            foreach (string line in lines) longest = Math.Max(longest, line.Length);
            x = letter * scale * (longest * 1.35f - 0.35f) * 0.5f;
            y = (lines.Count * LetterLength + (lines.Count - 1) * LetterLength * 0.6f) * scale * 0.5f;
        }

        /// <summary>Straight strokes on a grid, each a quad: <paramref name="x"/>, <paramref name="y"/> the grid's corner, <paramref name="sx"/>, <paramref name="sy"/> a step of it in metres.</summary>
        internal static void Strokes(string lines, float x, float y, float sx, float sy, float thick, List<ShapePoint[]> into)
        {
            foreach (string line in lines.Split('|'))
            {
                string[] numbers = line.Split(' ');
                for (int i = 0; i + 3 < numbers.Length; i += 2)
                {
                    float ax = Number(numbers[i]), ay = Number(numbers[i + 1]), bx = Number(numbers[i + 2]), by = Number(numbers[i + 3]);
                    float dx = bx - ax, dy = by - ay, d = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (d < 1e-4f) continue;
                    dx *= thick * 0.5f / d;
                    dy *= thick * 0.5f / d;
                    // Half a stroke longer at each end, so two strokes that meet leave no notch.
                    ax -= dx * 0.6f;
                    ay -= dy * 0.6f;
                    bx += dx * 0.6f;
                    by += dy * 0.6f;
                    into.Add(new[]
                    {
                        new ShapePoint(x + (ax - dy) * sx, y + (ay + dx) * sy), new ShapePoint(x + (bx - dy) * sx, y + (by + dx) * sy),
                        new ShapePoint(x + (bx + dy) * sx, y + (by - dx) * sy), new ShapePoint(x + (ax + dy) * sx, y + (ay - dx) * sy),
                    });
                }
            }
        }

        static float Number(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}
