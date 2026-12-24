using System;
using System.Collections.Generic;
using OpenSquare.Core.Terrain.Layers;

namespace OpenSquare.Core.Air
{
    /// <summary>A straight piece of a noise ring on the map, metres, the louder side on its left; <see cref="Level"/> is the place of its level in the list asked for.</summary>
    public readonly struct NoiseRingPiece
    {
        public readonly float X0, Z0, X1, Z1;
        public readonly int Level;

        public NoiseRingPiece(float x0, float z0, float x1, float z1, int level)
        {
            X0 = x0;
            Z0 = z0;
            X1 = x1;
            Z1 = z1;
            Level = level;
        }
    }

    /// <summary>
    /// The noise rings round the airports (issue #1435): the lines on which the layer <see cref="AirportNoise.LayerName"/>
    /// has a level, cut out of its cells (marching squares, each crossing placed between two cells by their values).
    /// Plain arithmetic; the same layer always gives the same pieces in the same order.
    /// </summary>
    public static class AirportNoiseRings
    {
        /// <summary>The levels drawn, dB, quietest first: the ruleset's contours (55, 60, 65, 70) and, where they are not among them, the levels zoning warns and refuses from.</summary>
        public static List<double> Levels(NoiseRules rules)
        {
            rules = rules ?? NoiseRules.Default;
            List<double> levels = AirportNoise.ContourLevels(rules);
            foreach (double zoning in new[] { rules.ZoneWarnDb, rules.ZoneRefuseDb })
            {
                if (zoning > 0 && !levels.Exists(l => Math.Abs(l - zoning) < 0.01)) levels.Add(zoning);
            }

            levels.Sort();
            return levels;
        }

        /// <summary>The pieces of every level's rings; none for a layer that is empty or missing.</summary>
        public static List<NoiseRingPiece> Pieces(NumberLayer layer, IReadOnlyList<double> levels)
        {
            var pieces = new List<NoiseRingPiece>();
            if (layer == null || layer.IsEmpty || levels == null || levels.Count == 0) return pieces;
            for (int tj = 0; tj < layer.TilesZ; tj++)
            {
                for (int ti = 0; ti < layer.TilesX; ti++)
                {
                    // A square between four cells may have its louder corner in the next tile; ground with no tile near is silent.
                    if (!Has(layer, ti, tj) && !Has(layer, ti + 1, tj) && !Has(layer, ti, tj + 1) && !Has(layer, ti + 1, tj + 1)) continue;
                    int i1 = Math.Min((ti + 1) << NumberLayer.TileShift, layer.CellsX - 1), j1 = Math.Min((tj + 1) << NumberLayer.TileShift, layer.CellsZ - 1);
                    for (int j = tj << NumberLayer.TileShift; j < j1; j++)
                    {
                        for (int i = ti << NumberLayer.TileShift; i < i1; i++) Square(layer, i, j, levels, pieces);
                    }
                }
            }

            return pieces;
        }

        static bool Has(NumberLayer layer, int ti, int tj) => ti < layer.TilesX && tj < layer.TilesZ && layer.HasTile(ti, tj);

        static void Square(NumberLayer layer, int i, int j, IReadOnlyList<double> levels, List<NoiseRingPiece> pieces)
        {
            // The corners in turn: (0,0), (1,0), (1,1), (0,1); side k runs from corner k to the next.
            float a = layer.Get(i, j), b = layer.Get(i + 1, j), c = layer.Get(i + 1, j + 1), d = layer.Get(i, j + 1);
            float low = Math.Min(Math.Min(a, b), Math.Min(c, d)), high = Math.Max(Math.Max(a, b), Math.Max(c, d));
            for (int n = 0; n < levels.Count; n++)
            {
                double level = levels[n];
                if (high < level || low >= level) continue;
                int inside = (a >= level ? 1 : 0) | (b >= level ? 2 : 0) | (c >= level ? 4 : 0) | (d >= level ? 8 : 0);
                // Two louder corners across from each other: joined when the middle is as loud, else each cut off alone.
                bool joined = (inside == 5 || inside == 10) && (a + b + c + d) / 4.0 >= level;
                switch (inside)
                {
                    case 1: Add(0, 3); break;
                    case 2: Add(1, 0); break;
                    case 3: Add(1, 3); break;
                    case 4: Add(2, 1); break;
                    case 5: if (joined) { Add(0, 1); Add(2, 3); } else { Add(0, 3); Add(2, 1); } break;
                    case 6: Add(2, 0); break;
                    case 7: Add(2, 3); break;
                    case 8: Add(3, 2); break;
                    case 9: Add(0, 2); break;
                    case 10: if (joined) { Add(3, 0); Add(1, 2); } else { Add(1, 0); Add(3, 2); } break;
                    case 11: Add(1, 2); break;
                    case 12: Add(3, 1); break;
                    case 13: Add(0, 1); break;
                    case 14: Add(3, 0); break;
                }

                void Add(int from, int to)
                {
                    (float x0, float z0) = Crossing(from);
                    (float x1, float z1) = Crossing(to);
                    if (x0 != x1 || z0 != z1) pieces.Add(new NoiseRingPiece(x0, z0, x1, z1, n));
                }

                // Always from the lower cell to the higher one, so the squares on both sides of a side put the point in the same place.
                (float x, float z) Crossing(int side)
                {
                    switch (side)
                    {
                        case 0: return (Between(layer.CellX(i), layer.CellX(i + 1), a, b, level), layer.CellZ(j));
                        case 1: return (layer.CellX(i + 1), Between(layer.CellZ(j), layer.CellZ(j + 1), b, c, level));
                        case 2: return (Between(layer.CellX(i), layer.CellX(i + 1), d, c, level), layer.CellZ(j + 1));
                        default: return (layer.CellX(i), Between(layer.CellZ(j), layer.CellZ(j + 1), a, d, level));
                    }
                }
            }
        }

        static float Between(float from, float to, float atFrom, float atTo, double level)
        {
            double span = atTo - (double)atFrom;
            double t = Math.Abs(span) < 1e-9 ? 0.5 : (level - atFrom) / span;
            return (float)(from + (to - (double)from) * Math.Max(0, Math.Min(1, t)));
        }
    }
}
