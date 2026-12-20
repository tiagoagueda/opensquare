using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// How the city import treats a street that passes over or under another of a different OSM level (issues #1205, #1206,
    /// <see cref="OsmStreetPass"/>): never joined to it, whatever the heights, and the ground under a deck dug until
    /// the road under it fits. Free of Unity. What a player draws is joined by its heights, as before.
    /// </summary>
    public static class ImportPasses
    {
        /// <summary>How far off the line of either street a place may be and still be their crossing, metres: the built curves stray up to a metre from OSM's line each.</summary>
        public const float OffLine = 2.5f;

        /// <summary>The farthest along the streets a place may be from their crossing, metres: two that cross at a glancing angle.</summary>
        public const float Most = 30f;

        /// <summary>The least the ground stands too high under a deck before it is dug, metres.</summary>
        public const float LeastDig = 0.05f;

        /// <summary>
        /// Whether a built road at <paramref name="p"/> running along <paramref name="direction"/> (either way) is the other street of
        /// one of a piece's crossings on two levels, and which (<paramref name="pass"/>): the place lies on both streets' lines there,
        /// and the road runs more along the other street than along the piece.
        /// </summary>
        public static bool Find(IReadOnlyList<OsmStreetPass> passes, Vector2 p, Vector2 direction, out OsmStreetPass pass)
        {
            pass = default;
            if (passes == null) return false;
            float best = float.MaxValue;
            for (int i = 0; i < passes.Count; i++)
            {
                OsmStreetPass c = passes[i];
                Vector2 off = p - c.At;
                float d = off.Length();
                if (d >= best || d > Most || Off(off, c.Other) > OffLine || Off(off, c.Along) > OffLine) continue;
                if (Math.Abs(Vector2.Dot(direction, c.Other)) <= Math.Abs(Vector2.Dot(direction, c.Along))) continue;
                best = d;
                pass = c;
            }

            return best < float.MaxValue;
        }

        static float Off(Vector2 v, Vector2 line) => Math.Abs(v.X * line.Y - v.Y * line.X);

        /// <summary>A deck over a road: how far along the road it crosses, how far each way it reaches, and the most the road may stand at under it.</summary>
        public readonly struct Deck
        {
            public readonly float At, Reach, Most;

            public Deck(float at, float reach, float most)
            {
                At = at;
                Reach = reach;
                Most = most;
            }
        }

        /// <summary>
        /// The ground along a road dug so that it passes under <paramref name="decks"/>: flat under each, and up from there at
        /// <paramref name="grade"/> until it meets the ground. Never raised. <paramref name="along"/> and
        /// <paramref name="ground"/>: how far along the road each point is, and the ground there. Null where nothing is to dig.
        /// </summary>
        public static float[] Dug(IReadOnlyList<float> along, IReadOnlyList<float> ground, IReadOnlyList<Deck> decks, float grade)
        {
            float[] dug = null;
            for (int k = 0; k < along.Count; k++)
            {
                float most = float.MaxValue;
                foreach (Deck deck in decks) most = Math.Min(most, deck.Most + grade * Math.Max(0f, Math.Abs(along[k] - deck.At) - deck.Reach));
                if (ground[k] <= most + LeastDig) continue;
                if (dug == null)
                {
                    dug = new float[ground.Count];
                    for (int i = 0; i < dug.Length; i++) dug[i] = ground[i];
                }

                dug[k] = most;
            }

            return dug;
        }
    }
}
