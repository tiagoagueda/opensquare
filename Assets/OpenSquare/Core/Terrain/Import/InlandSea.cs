using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>
    /// An inland sea whose shore OpenStreetMap draws as a coastline although it does not lie at sea level (issue
    /// #1820): the Caspian, 28 m below it. Such a coastline must not raise its land to high water, and the water beside
    /// it is no part of the tidal sea. Its level is that of the flat ground on the coastline's sea side (elevation data
    /// levels water), and it covers the flat ground at that level joined to it. Unity-free; tested in .NET.
    /// </summary>
    public sealed class InlandSea
    {
        /// <summary>How far from the coastline its sea side is looked at, metres: past the 30 to 90 m steps of the elevation data.</summary>
        public static readonly float[] LookM = { 60f, 120f, 240f };

        /// <summary>A coastline whose sea side lies further than this below the sea, metres, is an inland sea's: no tide leaves the open sea so low in elevation data, which gives it as 0 m.</summary>
        public const float BelowSea = 2f;

        /// <summary>Ground within this of the level is its flat water, metres.</summary>
        public const float FlatWithin = 0.3f;

        /// <summary>The spacing of its grid, metres (as the sea's).</summary>
        public const float Spacing = 32f;

        /// <summary>The water's level, metres.</summary>
        public float Level { get; private set; }

        readonly float m_MinX, m_MinZ;
        readonly int m_Width, m_Height;
        bool[] m_Water;

        InlandSea(float minX, float minZ, int width, int height)
        {
            m_MinX = minX;
            m_MinZ = minZ;
            m_Width = width;
            m_Height = height;
        }

        /// <summary>
        /// Looks at the sea side (the right) of a piece of coastline from a to b. True when an inland sea lies there:
        /// the sea reaches none of it and most of it lies far below sea level. The places looked at go into <paramref name="found"/>.
        /// </summary>
        public static bool Beside(float ax, float az, float bx, float bz, Func<float, float, float> ground, Func<float, float, bool> reached,
            float seaLevel, List<(float x, float z, float ground)> found)
        {
            float dx = bx - ax, dz = bz - az, length = (float)Math.Sqrt(dx * dx + dz * dz);
            if (!(length > 0f) || float.IsInfinity(length)) return false;
            int pieces = Math.Max(1, Math.Min(64, (int)(length / 120f)));
            int from = found.Count, below = 0;
            for (int k = 0; k < pieces; k++)
            {
                float t = (k + 0.5f) / pieces;
                foreach (float d in LookM)
                {
                    float x = ax + dx * t + dz / length * d, z = az + dz * t - dx / length * d;
                    float g = ground(x, z);
                    if (float.IsNaN(g)) continue;
                    if (reached(x, z))
                    {
                        found.RemoveRange(from, found.Count - from);
                        return false;
                    }

                    found.Add((x, z, g));
                    if (g < seaLevel - BelowSea) below++;
                }
            }

            int seen = found.Count - from;
            if (seen > 0 && below * 2 > seen) return true;
            found.RemoveRange(from, seen);
            return false;
        }

        /// <summary>The inland sea beside the places <see cref="Beside"/> found, over a map of these sides; null when they are not flat water.</summary>
        public static InlandSea Fill(List<(float x, float z, float ground)> found, float mapWidth, float mapLength, Func<float, float, float> ground)
        {
            if (found.Count == 0) return null;
            var heights = new List<float>(found.Count);
            foreach ((float _, float _, float g) in found) heights.Add(g);
            heights.Sort();
            float level = heights[heights.Count / 2];

            int w = (int)Math.Ceiling(mapWidth / Spacing) + 1, h = (int)Math.Ceiling(mapLength / Spacing) + 1;
            var sea = new InlandSea(-mapWidth * 0.5f, -mapLength * 0.5f, w, h) { Level = level };
            var state = new byte[w * h]; // 0 not looked at, 1 water, 2 land
            var queue = new Queue<int>();

            void Look(int i, int j)
            {
                if (i < 0 || j < 0 || i >= w || j >= h || state[j * w + i] != 0) return;
                float g = ground(Math.Min(sea.m_MinX + i * Spacing, mapWidth * 0.5f), Math.Min(sea.m_MinZ + j * Spacing, mapLength * 0.5f));
                bool water = Math.Abs(g - level) <= FlatWithin;
                state[j * w + i] = water ? (byte)1 : (byte)2;
                if (water) queue.Enqueue(j * w + i);
            }

            foreach ((float x, float z, float g) in found)
            {
                if (Math.Abs(g - level) > FlatWithin) continue;
                double i = Math.Round((x - sea.m_MinX) / Spacing), j = Math.Round((z - sea.m_MinZ) / Spacing);
                if (i >= 0 && j >= 0 && i < w && j < h) Look((int)i, (int)j);
            }

            if (queue.Count == 0) return null;
            while (queue.Count > 0)
            {
                int k = queue.Dequeue(), i = k % w, j = k / w;
                Look(i + 1, j);
                Look(i - 1, j);
                Look(i, j + 1);
                Look(i, j - 1);
            }

            sea.m_Water = new bool[w * h];
            for (int k = 0; k < state.Length; k++) sea.m_Water[k] = state[k] == 1;
            return sea;
        }

        /// <summary>Whether its water covers a point with this ground: at its level or lower, beside a wet cell of its grid.</summary>
        public bool Covers(float x, float z, float ground) =>
            ground <= Level + FlatWithin && SeaRule.Reaches(m_Water, m_Width, m_Height, (x - m_MinX) / Spacing, (z - m_MinZ) / Spacing);
    }
}
