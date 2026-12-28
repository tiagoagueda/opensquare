using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// The limits a wall's or canal's own numbers keep to (issue #1810). A
    /// peer's command is made without the tool that draws it, so its band,
    /// heights, points and length are checked before anything walks the
    /// ground; and every place the works reach, not the line alone, is asked
    /// about before they may be built. Reads the numbers only, so every
    /// machine answers alike. English, for the log.
    /// </summary>
    public static class WorksLimits
    {
        /// <summary>Widest strip levelled either side of a retaining wall, or dredged before a quay, metres (the tools use 16 and 24).</summary>
        public const float MaxBandM = 64f;

        /// <summary>Most samples of the ground one wall or canal may touch.</summary>
        public const int MaxCells = 800_000;

        /// <summary>Furthest from the map's middle a point may be, and the highest a level may be, metres.</summary>
        public const float MaxCoordinate = 1_000_000f, MaxHeight = 10_000f;

        /// <summary>Metres between the places asked about along a line.</summary>
        public const float PlaceStepM = 50f;

        /// <summary>Null when a wall's numbers keep to their limits, else which does not. NaN stands for "the usual" in the levels and the band.</summary>
        public static string Wall(IReadOnlyList<(float x, float z)> line, float top, float foot, float band) =>
            Line(line, WaterworksDesign.MaxWallLengthM)
            ?? Level("Top", top) ?? Level("Foot", foot)
            ?? (float.IsNaN(band) || band >= 0f && band <= MaxBandM ? null : $"Band {band} is not from 0 to {MaxBandM}");

        /// <summary>Null when a canal's numbers keep to their limits, else which does not.</summary>
        public static string Canal(IReadOnlyList<(float x, float z)> line, IReadOnlyList<float> widths, IReadOnlyList<float> depths) =>
            Line(line, WaterworksDesign.MaxCanalLengthM)
            ?? Each("Width", widths, WaterworksDesign.MinCanalWidthM, WaterworksDesign.MaxCanalWidthM)
            ?? Each("Depth", depths, WaterworksDesign.MinCanalDepthM, WaterworksDesign.MaxCanalDepthM);

        /// <summary>Whether works that long, reaching so far either side, touch no more ground than they may on a map of that cell.</summary>
        public static bool FitsCells(float lengthM, float reachM, float cellM)
        {
            double cell = Math.Max(0.1, cellM), reach = Math.Max(cell, reachM);
            return (lengthM + 2.0 * reach) * 2.0 * reach / (cell * cell) <= MaxCells;
        }

        /// <summary>
        /// How far from its line a canal moves ground on a map of that cell,
        /// metres: its channel, one sample wide at least, and the bank on the
        /// samples next to it.
        /// </summary>
        public static float CanalReachM(float halfWidthM, float cellM) => cellM > 0f ? Math.Max(halfWidthM, 0.71f * cellM) + 1.4143f * cellM : halfWidthM;

        /// <summary>How far from its line a wall levels ground on a map of that cell, metres: its band, one sample at least.</summary>
        public static float BandReachM(float bandM, float cellM) => Math.Max(bandM, cellM);

        /// <summary>
        /// The places works along a line touch: each point, one at least every
        /// <see cref="PlaceStepM"/> between them, both edges there, and as far
        /// again beyond both ends. The edges are as far
        /// from the line as <paramref name="left"/> and <paramref name="right"/>
        /// say at that point. Nothing for a line out of its limits.
        /// </summary>
        public static IEnumerable<(float x, float z)> Places(IReadOnlyList<(float x, float z)> line, Func<float, float, float> left, Func<float, float, float> right)
        {
            if (Line(line, WaterworksDesign.MaxCanalLengthM) != null) yield break;
            for (int k = 0; k < line.Count; k++)
            {
                (float x, float z) a = line[k], b = line[Math.Min(k + 1, line.Count - 1)];
                bool last = k == line.Count - 1;
                if (last && k > 0)
                {
                    a = line[k - 1]; // the last point, along the last stretch
                    b = line[k];
                }

                double dx = b.x - a.x, dz = b.z - a.z, len = Math.Sqrt(dx * dx + dz * dz);
                int pieces = last ? 1 : Math.Max(1, (int)Math.Ceiling(len / PlaceStepM));
                for (int p = 0; p < pieces; p++)
                {
                    double t = last && k > 0 ? 1.0 : p / (double)pieces;
                    float x = (float)(a.x + dx * t), z = (float)(a.z + dz * t);
                    yield return (x, z);
                    if (len < 1e-3) continue;
                    float nx = (float)(-dz / len), nz = (float)(dx / len); // to the left
                    float l = Edge(left, x, z), r = Edge(right, x, z), beyond = Math.Max(l, r);
                    if (beyond > 0f && k == 0 && p == 0) yield return (x - nz * beyond, z + nx * beyond);
                    if (beyond > 0f && last) yield return (x + nz * beyond, z - nx * beyond);
                    if (l > 0f) yield return (x + nx * l, z + nz * l);
                    if (r > 0f) yield return (x - nx * r, z - nz * r);
                }
            }
        }

        static float Edge(Func<float, float, float> reach, float x, float z)
        {
            float r = reach?.Invoke(x, z) ?? 0f;
            return r > 0f ? Math.Min(r, WaterworksDesign.MaxCanalWidthM) : 0f;
        }

        static string Line(IReadOnlyList<(float x, float z)> line, float maxLength)
        {
            if (line == null) return "Line is missing";
            if (line.Count > WaterworksDesign.MaxPoints) return $"Line has {line.Count} points, more than {WaterworksDesign.MaxPoints}";
            double length = 0;
            for (int k = 0; k < line.Count; k++)
            {
                (float x, float z) = line[k];
                if (!(Math.Abs(x) <= MaxCoordinate) || !(Math.Abs(z) <= MaxCoordinate)) return $"Point {k} ({x}, {z}) is off any map";
                if (k == 0) continue;
                double dx = x - line[k - 1].x, dz = z - line[k - 1].z;
                length += Math.Sqrt(dx * dx + dz * dz);
            }

            return length <= maxLength * 1.001 ? null : $"Length {length} is more than {maxLength}";
        }

        static string Level(string what, float y) =>
            float.IsNaN(y) || Math.Abs(y) <= MaxHeight ? null : $"{what} {y} is not from {-MaxHeight} to {MaxHeight}";

        static string Each(string what, IReadOnlyList<float> values, float min, float max)
        {
            if (values == null) return null; // the usual
            if (values.Count > WaterworksDesign.MaxPoints) return $"{what} has {values.Count} values, more than {WaterworksDesign.MaxPoints}";
            foreach (float v in values)
            {
                if (!(v >= min && v <= max)) return $"{what} {v} is not from {min} to {max}";
            }

            return null;
        }
    }
}
