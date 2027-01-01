using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>
    /// How high the water of a real place stands (issue #1820), worked out from the ground: rivers and canals
    /// (<see cref="Flowing"/>), lakes, ponds and reservoirs (<see cref="StillWaterSurvey"/>). Only water the sea
    /// reaches is held at or above the sea. Inland water keeps its own level, also below the sea (a polder's canals,
    /// the Dead Sea), and stays <see cref="ApartFromSea"/> away from exactly sea level, which marks the tidal sea
    /// (<c>MapDefinition.IsTidal</c>). Places the data says nothing about are left out, not taken for the sea floor.
    /// Unity-free; tested in .NET (<c>WaterLevelsTests</c>).
    /// </summary>
    public static class WaterLevels
    {
        /// <summary>Ground this close under the sea, metres, still counts as a river mouth where the river runs on into the sea (as <see cref="GeoElevationSource"/>'s near-zero samples).</summary>
        public const float NearSea = 0.3f;

        /// <summary>How far inland water stays from sea level, metres: one step of the stored heights.</summary>
        public const float ApartFromSea = 0.1f;

        /// <summary>A line this far below the sea, metres, that comes to ground above the sea has been lifted there by a pump or a lock: it starts again from that ground.</summary>
        public const float LiftedAbove = 2f;

        /// <summary>Points either way along a line whose lowest ground is taken for the water's.</summary>
        const int Window = 4;

        /// <summary>The level of water the sea does not reach: its own, but never so near sea level that it would be taken for the sea.</summary>
        public static float Inland(float level, float seaLevel) =>
            Math.Abs(level - seaLevel) < ApartFromSea ? seaLevel - ApartFromSea : level;

        /// <summary>
        /// The surface along a river, canal or ditch from the ground along it (NaN where nothing is known).
        /// <paramref name="reached"/> says where the sea reaches the line; <paramref name="drop"/> is how far the water
        /// stands under its banks. The surface never rises downstream, but where the sea reaches it and where the line
        /// is lifted out of ground below the sea: more than <see cref="LiftedAbove"/> inland, any depth where it runs on into
        /// the sea. A river from above the sea that runs into it crosses a shallower dip at sea level: a pit in the data, or
        /// low land it passes between its banks.
        /// </summary>
        public static void Flowing(float[] ground, bool[] reached, float drop, float seaLevel, float[] surface)
        {
            int n = ground.Length;

            // Lowest ground within about 50 m either way: trees and bridges in a surface model sit above the water, the
            // low points are the water.
            var low = new float[n];
            float known = float.NaN;
            for (int i = 0; i < n; i++)
            {
                float v = float.NaN;
                for (int k = Math.Max(0, i - Window); k <= Math.Min(n - 1, i + Window); k++)
                {
                    if (!float.IsNaN(ground[k]) && !(ground[k] >= v)) v = ground[k];
                }

                if (float.IsNaN(v)) v = known; // past the data: as the last ground known
                if (float.IsNaN(known) && !float.IsNaN(v))
                {
                    for (int k = 0; k < i; k++) low[k] = v; // before the first of it
                }

                known = v;
                low[i] = v;
            }

            int lastReached = -1;
            for (int i = 0; i < n; i++)
            {
                if (float.IsNaN(low[i])) low[i] = seaLevel;
                if (reached[i]) lastReached = i;
            }

            // Water flows from the first point to the last.
            float running = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                bool toSea = i < lastReached;
                if (toSea && i > 0 && !reached[i] && running >= seaLevel - NearSea && low[i] < seaLevel - NearSea) CrossDip(low, reached, i, seaLevel);
                running = Math.Min(running, low[i]);
                if (reached[i]) running = Math.Max(running, seaLevel);
                else if (low[i] >= seaLevel && running < seaLevel - (toSea ? NearSea : LiftedAbove)) running = low[i];

                // Above the sea its water is no lower than the sea; below it, it sinks under its banks step by step, with no jump between.
                float level = running >= seaLevel
                    ? Math.Max(seaLevel, running - drop)
                    : running - Math.Min(drop, seaLevel - running);
                bool mouth = reached[i] || (i < lastReached && running >= seaLevel - NearSea);
                surface[i] = mouth ? Math.Max(seaLevel, level) : Inland(level, seaLevel);
            }
        }

        /// <summary>Raises a dip that starts at a point to sea level, unless it is deeper than <see cref="LiftedAbove"/> (a polder the line drops into).</summary>
        static void CrossDip(float[] low, bool[] reached, int from, float seaLevel)
        {
            int end = from;
            for (; end < low.Length && !reached[end] && low[end] < seaLevel; end++)
            {
                if (low[end] < seaLevel - LiftedAbove) return;
            }

            for (int k = from; k < end; k++) low[k] = seaLevel;
        }

        /// <summary>An <c>ele</c> tag in metres above the sea ("176", "-430.5 m", "577 ft"), or NaN.</summary>
        public static float ParseElevation(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return float.NaN;
            string t = text.Trim().ToLowerInvariant().Replace(',', '.');
            float scale = 1f;
            if (t.EndsWith("ft", StringComparison.Ordinal)) { scale = 0.3048f; t = t.Substring(0, t.Length - 2); }
            else if (t.EndsWith("m", StringComparison.Ordinal)) t = t.Substring(0, t.Length - 1);
            return float.TryParse(t.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && v * scale > -500f && v * scale < 9000f
                ? v * scale
                : float.NaN;
        }
    }

    /// <summary>
    /// The level of one lake, pond or reservoir (issue #1820): a low percentile of the ground inside its outline, which
    /// ignores a few pits and the odd tree in a surface model, or the lowest rim of a pond (#1117). Only places with
    /// ground count: a great lake reaches far past the tiles a map needs. With none inside, the lowest ground along its
    /// shore on the map; then its <c>ele</c> tag. Used by <see cref="WaterFeatures"/> and <see cref="OsmDams"/> alike,
    /// so a dam's full level is its lake's.
    /// </summary>
    public sealed class StillWaterSurvey
    {
        /// <summary>The share of the ground inside a lake that lies under its level.</summary>
        public const float LowShare = 0.2f;

        /// <summary>The bounds of its outline, map metres.</summary>
        public float MinX, MinZ, MaxX, MaxZ;

        /// <summary>Whether a point lies in it.</summary>
        public Func<float, float, bool> Contains;

        /// <summary>The points of its outline.</summary>
        public IEnumerable<(float x, float z)> Shore;

        /// <summary>The ground at a point, metres; NaN where nothing is known. The sea counts as sea level, not as its floor.</summary>
        public Func<float, float, float> Ground;

        /// <summary>Whether the sea reaches a point; null when that is not known, and then no water stands below the sea.</summary>
        public Func<float, float, bool> Reached;

        public float CellSize = 8f, SeaLevel;

        /// <summary>Half the map's sides, metres; 0 when not known.</summary>
        public float HalfWidth, HalfLength;

        /// <summary>Its <c>ele</c> tag, metres above the sea, or NaN.</summary>
        public float Ele = float.NaN;

        /// <summary>A pond: level at the lowest ground of its rim and its inside.</summary>
        public bool LowestRim;

        readonly List<float> m_Values = new List<float>();
        int m_Reached;

        public float Level()
        {
            m_Values.Clear();
            m_Reached = 0;
            Sample(MinX, MinZ, MaxX, MaxZ);
            if (m_Values.Count == 0 && HalfWidth > 0f && HalfLength > 0f)
            {
                // Smaller than the sample grid, or all of it past the tiles but a strip: a finer grid over the part on the map.
                Sample(Math.Max(MinX, -HalfWidth), Math.Max(MinZ, -HalfLength), Math.Min(MaxX, HalfWidth), Math.Min(MaxZ, HalfLength));
            }

            float level = float.NaN;
            if (m_Values.Count > 0)
            {
                m_Values.Sort();
                level = m_Values[LowestRim ? 0 : (int)((m_Values.Count - 1) * LowShare)];
            }

            if (LowestRim || m_Values.Count == 0)
            {
                bool inside = m_Values.Count > 0;
                foreach ((float x, float z) in Shore)
                {
                    if (!inside && !LowestRim && HalfWidth > 0f && (Math.Abs(x) > HalfWidth || Math.Abs(z) > HalfLength)) continue;
                    float g = Known(x, z);
                    if (float.IsNaN(g)) continue;
                    if (!inside) Count(x, z, g);
                    if (!(g >= level)) level = g;
                }
            }

            if (float.IsNaN(level))
            {
                if (float.IsNaN(Ele)) return SeaLevel;
                level = SeaLevel + Ele;
                return Reached == null ? Math.Max(SeaLevel, level) : WaterLevels.Inland(level, SeaLevel);
            }

            bool sea = Reached == null || m_Reached * 2 >= m_Values.Count;
            return sea ? Math.Max(SeaLevel, level) : WaterLevels.Inland(level, SeaLevel);
        }

        void Sample(float minX, float minZ, float maxX, float maxZ)
        {
            // Counted steps, not a float that grows (#1073): far-off or broken bounds never hang this. At most 81 samples each way.
            if (!Finite(minX) || !Finite(minZ) || !Finite(maxX) || !Finite(maxZ) || maxX < minX || maxZ < minZ) return;
            float step = Math.Max(Math.Max(CellSize, 1e-3f), Math.Max(maxX - minX, maxZ - minZ) / 80f);
            int nz = OsmDams.SampleCount(maxZ - minZ, step), nx = OsmDams.SampleCount(maxX - minX, step);
            for (int iz = 0; iz < nz; iz++)
            {
                float z = minZ + iz * step;
                for (int ix = 0; ix < nx; ix++)
                {
                    float x = minX + ix * step;
                    if (!Contains(x, z)) continue;
                    float g = Ground(x, z);
                    if (!float.IsNaN(g)) Count(x, z, g);
                }
            }
        }

        void Count(float x, float z, float ground)
        {
            m_Values.Add(ground);
            if (Reached != null && Reached(x, z)) m_Reached++;
        }

        float Known(float x, float z) => Finite(x) && Finite(z) ? Ground(x, z) : float.NaN;

        static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
