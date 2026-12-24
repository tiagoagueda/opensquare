using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;

namespace OpenSquare.Core.Roads.Paint
{
    /// <summary>One picture that can be painted on a road.</summary>
    public sealed class RoadSymbol
    {
        /// <summary>Its key in saves and commands. Never changes.</summary>
        public string Key;

        /// <summary>Its name, marked for translation, and its Lucide pictogram.</summary>
        public string Name, Icon;

        /// <summary>Its width and length as painted, metres.</summary>
        public float Width, Length;

        internal Action<List<ShapePoint[]>> Draw;
    }

    /// <summary>
    /// The pictures painted on roads (issue #1406): a bicycle, a person walking, a wheelchair, a charging plug's
    /// bolt, arrows, a diamond. The game's own drawings, as convex shapes round the picture's middle, metres right
    /// and forward. Pure.
    /// </summary>
    public static class RoadSymbols
    {
        public const string Bicycle = "bicycle", Person = "person", Wheelchair = "wheelchair", Charging = "charging", Cross = "cross", Diamond = "diamond";

        static readonly List<RoadSymbol> s_All = new List<RoadSymbol>
        {
            // TRANSLATORS: A picture painted on a road (#1406). Short text: keep the translation short too
            Drawn(Bicycle, Translations.Mark("Bicycle"), "bike", 1f, 1.8f, Bike),
            // TRANSLATORS: A picture painted on a road (#1406): a person walking. Short text: keep the translation short too
            Drawn(Person, Translations.Mark("Person walking"), "footprints", 0.8f, 1.8f, Walker),
            // TRANSLATORS: A picture painted on a road (#1406). Short text: keep the translation short too
            Drawn(Wheelchair, Translations.Mark("Wheelchair"), "accessibility", 1.1f, 1.4f, Chair),
            // TRANSLATORS: A picture painted on a road (#1406): electric cars charge here. Short text: keep the translation short too
            Drawn(Charging, Translations.Mark("Charging"), "zap", 0.9f, 1.6f, Bolt),
            // TRANSLATORS: A picture painted on a road (#1406): a diamond marks a lane for shared cars or buses. Short text: keep the translation short too
            Drawn(Diamond, Translations.Mark("Diamond"), "diamond", 1f, 3f, Lozenge),
            // TRANSLATORS: A picture painted on a road (#1406): a cross of two bars, for ambulances. Short text: keep the translation short too
            Drawn(Cross, Translations.Mark("Cross"), "ambulance", 1.2f, 1.2f, Plus),
            // TRANSLATORS: A picture painted on a road (#1406): an arrow for driving straight on. Short text: keep the translation short too
            Turning("arrow", TurnMask.Straight, Translations.Mark("Arrow straight on"), "os-turn-straight"),
            // TRANSLATORS: A picture painted on a road (#1406): an arrow for turning left. Short text: keep the translation short too
            Turning("arrow-left", TurnMask.Left, Translations.Mark("Arrow left"), "os-turn-left"),
            // TRANSLATORS: A picture painted on a road (#1406): an arrow for turning right. Short text: keep the translation short too
            Turning("arrow-right", TurnMask.Right, Translations.Mark("Arrow right"), "os-turn-right"),
            // TRANSLATORS: A picture painted on a road (#1406): an arrow with two heads, straight on and to the left. Short text: keep the translation short too
            Turning("arrow-straight-left", TurnMask.Straight | TurnMask.Left, Translations.Mark("Arrow straight on and left"), "split"),
            // TRANSLATORS: A picture painted on a road (#1406): an arrow with two heads, straight on and to the right. Short text: keep the translation short too
            Turning("arrow-straight-right", TurnMask.Straight | TurnMask.Right, Translations.Mark("Arrow straight on and right"), "join"),
        };

        /// <summary>In the order the tools offer them.</summary>
        public static IReadOnlyList<RoadSymbol> All => s_All;

        /// <summary>The picture with this key, or null.</summary>
        public static RoadSymbol Of(string key)
        {
            foreach (RoadSymbol s in s_All)
            {
                if (s.Key == key) return s;
            }

            return null;
        }

        /// <summary>The shapes of a picture at <paramref name="scale"/> times its usual size, its middle at 0; none for an unknown key.</summary>
        public static void Shapes(string key, float scale, List<ShapePoint[]> into)
        {
            RoadSymbol symbol = Of(key);
            if (symbol == null) return;
            int first = into.Count;
            symbol.Draw(into);
            if (Math.Abs(scale - 1f) < 1e-4f) return;
            for (int i = first; i < into.Count; i++)
            {
                for (int k = 0; k < into[i].Length; k++) into[i][k] = new ShapePoint(into[i][k].X * scale, into[i][k].Y * scale);
            }
        }

        static RoadSymbol Drawn(string key, string name, string icon, float width, float length, Action<List<ShapePoint[]>> draw) =>
            new RoadSymbol { Key = key, Name = name, Icon = icon, Width = width, Length = length, Draw = draw };

        /// <summary>A lane arrow, its middle at 0 both ways (one that only turns reaches out to one side of its stem).</summary>
        static RoadSymbol Turning(string key, TurnMask turns, string name, string icon)
        {
            var arrow = new List<ShapePoint[]>();
            JunctionMarkingRules.Arrow(turns, arrow);
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            foreach (ShapePoint[] part in arrow)
            {
                foreach (ShapePoint p in part)
                {
                    x0 = Math.Min(x0, p.X);
                    x1 = Math.Max(x1, p.X);
                    y0 = Math.Min(y0, p.Y);
                    y1 = Math.Max(y1, p.Y);
                }
            }

            float midX = (x0 + x1) * 0.5f, midY = (y0 + y1) * 0.5f;
            return Drawn(key, name, icon, x1 - x0, y1 - y0, into =>
            {
                foreach (ShapePoint[] part in arrow)
                {
                    var moved = new ShapePoint[part.Length];
                    for (int k = 0; k < moved.Length; k++) moved[k] = new ShapePoint(part[k].X - midX, part[k].Y - midY);
                    into.Add(moved);
                }
            });
        }

        static void Ring(float x, float y, float radius, float thick, List<ShapePoint[]> into, float squash = 1f)
        {
            const int Sides = 12;
            for (int i = 0; i < Sides; i++)
            {
                double a = 2 * Math.PI * i / Sides, b = 2 * Math.PI * (i + 1) / Sides;
                float inner = radius - thick;
                into.Add(new[]
                {
                    new ShapePoint(x + inner * (float)Math.Sin(b), y + inner * squash * (float)Math.Cos(b)), new ShapePoint(x + inner * (float)Math.Sin(a), y + inner * squash * (float)Math.Cos(a)),
                    new ShapePoint(x + radius * (float)Math.Sin(a), y + radius * squash * (float)Math.Cos(a)), new ShapePoint(x + radius * (float)Math.Sin(b), y + radius * squash * (float)Math.Cos(b)),
                });
            }
        }

        static void Dot(float x, float y, float radius, List<ShapePoint[]> into)
        {
            var ring = new ShapePoint[8];
            for (int i = 0; i < ring.Length; i++)
            {
                double a = -2 * Math.PI * i / ring.Length;
                ring[i] = new ShapePoint(x + radius * (float)Math.Sin(a), y + radius * (float)Math.Cos(a));
            }

            into.Add(ring);
        }

        static void Lines(string lines, float thick, List<ShapePoint[]> into) => RoadLettering.Strokes(lines, 0f, 0f, 1f, 1f, thick, into);

        static void Bike(List<ShapePoint[]> into)
        {
            Ring(-0.28f, -0.45f, 0.22f, 0.06f, into, 1.9f);
            Ring(0.28f, -0.45f, 0.22f, 0.06f, into, 1.9f);
            Lines("-0.28 -0.45 -0.12 0.2 0.18 0.2 0 -0.45 -0.28 -0.45|0 -0.45 -0.12 0.2 -0.14 0.4|-0.22 0.4 -0.06 0.4|0.28 -0.45 0.16 0.45 0.28 0.5", 0.07f, into);
        }

        static void Walker(List<ShapePoint[]> into)
        {
            Dot(0.02f, 0.75f, 0.14f, into);
            Lines("0.02 0.5 0 -0.1 0.24 -0.8|0 -0.1 -0.24 -0.8|-0.28 0 0.02 0.45 0.3 0.05", 0.13f, into);
        }

        static void Chair(List<ShapePoint[]> into)
        {
            Dot(-0.18f, 0.6f, 0.11f, into);
            Lines("-0.18 0.42 -0.14 -0.05 0.22 -0.05 0.34 -0.5 0.5 -0.45|-0.16 0.2 0.16 0.2", 0.1f, into);
            Ring(-0.05f, -0.28f, 0.36f, 0.08f, into, 1.05f);
        }

        static void Bolt(List<ShapePoint[]> into)
        {
            into.Add(new[] { new ShapePoint(0.18f, 0.8f), new ShapePoint(-0.36f, -0.12f), new ShapePoint(0.06f, -0.02f) });
            into.Add(new[] { new ShapePoint(-0.18f, -0.8f), new ShapePoint(0.36f, 0.12f), new ShapePoint(-0.06f, 0.02f) });
        }

        static void Lozenge(List<ShapePoint[]> into) => Lines("0 -1.45 0.45 0 0 1.45 -0.45 0 0 -1.45", 0.12f, into);

        static void Plus(List<ShapePoint[]> into) => Lines("0 -0.45 0 0.45|-0.45 0 0.45 0", 0.3f, into);
    }
}
