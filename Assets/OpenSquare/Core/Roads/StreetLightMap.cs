using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// Where the streets are lit at night (issue #435): the metres of lit and
    /// unlit road in each <see cref="CellMetres"/> cell, and from them how
    /// dark a place is, 0 (every street around lit, or no street at all) to 1
    /// (every street around unlit). A place reads its own cell and the eight
    /// around it, so a home beside a dark street feels it.
    ///
    /// Two effects read it, both modest: crime's darkness (<c>Crime.DarknessShare</c>,
    /// up to 30 % more crime where every street is dark) and walking at night
    /// (<see cref="NightWalkFactor"/>, a walk through dark streets feels up to
    /// <see cref="DarkWalkShare"/> longer while the lamps would be on).
    ///
    /// Plain C# and deterministic: lengths are whole decimetres, so the order
    /// the roads are added in changes nothing.
    /// </summary>
    public sealed class StreetLightMap
    {
        /// <summary>Cell size, metres: the crime layer's.</summary>
        public const float CellMetres = 32f;

        /// <summary>How far apart a road is sampled when it is added, metres.</summary>
        public const float SampleMetres = 8f;

        /// <summary>How much longer a walk through dark streets feels at night (0.25: a quarter).</summary>
        public const float DarkWalkShare = 0.25f;

        readonly Dictionary<long, (long lit, long unlit)> m_Cells = new Dictionary<long, (long, long)>();

        /// <summary>Whether any road on it is unlit: without one, nothing is dark.</summary>
        public bool AnyUnlit { get; private set; }

        /// <summary>Counts <paramref name="metres"/> of road at a point, lit or not.</summary>
        public void Add(float x, float z, float metres, bool lit)
        {
            if (!(metres > 0f) || float.IsNaN(x) || float.IsNaN(z)) return;
            long decimetres = (long)Math.Round(metres * 10.0);
            if (decimetres <= 0) return;
            long key = Key(Cell(x), Cell(z));
            m_Cells.TryGetValue(key, out (long lit, long unlit) c);
            if (lit) c.lit += decimetres;
            else
            {
                c.unlit += decimetres;
                AnyUnlit = true;
            }

            m_Cells[key] = c;
        }

        /// <summary>
        /// Counts a straight stretch of road from (x0, z0) to (x1, z1),
        /// <paramref name="metres"/> long, sampled every <see cref="SampleMetres"/>.
        /// </summary>
        public void AddStretch(float x0, float z0, float x1, float z1, float metres, bool lit)
        {
            if (!(metres > 0f)) return;
            int samples = Math.Max(1, (int)Math.Ceiling(metres / SampleMetres));
            float each = metres / samples;
            for (int i = 0; i < samples; i++)
            {
                float t = (i + 0.5f) / samples;
                Add(x0 + (x1 - x0) * t, z0 + (z1 - z0) * t, each, lit);
            }
        }

        /// <summary>How dark the streets around a place are, 0 to 1: the unlit share of the road in its cell and the eight around it.</summary>
        public float Darkness(float x, float z)
        {
            if (!AnyUnlit) return 0f;
            int cx = Cell(x), cz = Cell(z);
            long lit = 0, unlit = 0;
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (!m_Cells.TryGetValue(Key(cx + dx, cz + dz), out (long lit, long unlit) c)) continue;
                    lit += c.lit;
                    unlit += c.unlit;
                }
            }

            return unlit == 0 ? 0f : (float)((double)unlit / (lit + unlit));
        }

        /// <summary>
        /// How much longer a walk between two places feels (1: no longer):
        /// the mean darkness of its two ends times <see cref="DarkWalkShare"/>,
        /// times <paramref name="lampsOn"/> (0 by day to 1 at night, the
        /// photocells' <c>NightLights.StreetLights</c>).
        /// </summary>
        public static float NightWalkFactor(float darknessFrom, float darknessTo, float lampsOn)
        {
            float dark = Clamp01((Clamp01(darknessFrom) + Clamp01(darknessTo)) * 0.5f);
            return 1f + DarkWalkShare * dark * Clamp01(lampsOn);
        }

        static float Clamp01(float v) => v > 0f ? (v < 1f ? v : 1f) : 0f;

        static int Cell(float v) => (int)Math.Floor(v / CellMetres);

        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;
    }
}
