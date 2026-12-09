using System;
using System.Collections.Generic;
using OpenSquare.Core.Terrain.Import;
using Unity.Mathematics;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// The falling rivers of an invented map laid out by side (issue #892),
    /// made as a real place's rivers are: <see cref="MapLayouts.RiverPaths"/>
    /// gives their middle lines; the ground along them is lowered into a
    /// valley whose floor falls towards the river's end; their water levels
    /// come from <see cref="WaterFeatures.ComputeLevels"/> (they follow the
    /// valley floor and never rise downstream), and the same
    /// <see cref="WaterFeatures"/> carves their beds and gives their wet
    /// samples. The lines are the map's <see cref="TerrainMap.WaterLines"/>, so
    /// their flows come from the rain as on real maps (#393, #581). Everything
    /// follows from the settings and the map's size, so every player makes the
    /// same rivers. A lake in the middle stands above the sea: the rivers that
    /// run into it end at its level, and its outlet falls from its level to the
    /// lowest side (<see cref="MapLayouts.LakeOutlet"/>).
    /// </summary>
    internal sealed class InventedRivers
    {
        /// <summary>How fast a valley floor rises from the river's end, metres per metre.</summary>
        public const float Fall = MapLayouts.RiverFall;

        /// <summary>A valley floor's height over the sea where its river ends.</summary>
        public const float FloorAtEnd = MapLayouts.RiverFloorAtEnd;

        public readonly WaterFeatures Water = new WaterFeatures();
        readonly List<WaterArea> m_NoAreas = new List<WaterArea>();
        readonly float m_SeaLevel, m_Width, m_ValleyHalf;
        float4 m_Reach; // every point the valleys touch

        // The valleys' segments, with the height of the valley floor at each end of the segment.
        readonly List<float2> m_A = new List<float2>(), m_B = new List<float2>();
        readonly List<float2> m_Floor = new List<float2>();

        InventedRivers(float seaLevel, float width)
        {
            m_SeaLevel = seaLevel;
            m_Width = width;
            m_ValleyHalf = math.clamp(width * 5f, 200f, 1000f);
        }

        /// <summary>The rivers of a map, or null when its layout has none. <paramref name="raw"/> is the ground before the rivers.</summary>
        public static InventedRivers Build(in ProceduralSettings s, in MapDefinition map, Func<float2, float> raw)
        {
            List<RiverPath> paths = MapLayouts.RiverPaths(s, map.Width, map.Length);
            if (paths.Count == 0) return null;
            float level = math.saturate(s.SeaShare);
            var rivers = new InventedRivers(map.SeaLevel, MapLayouts.RiverWidth(level));

            // Each path as points in the direction the water flows.
            var lines = new List<float2[]>();
            int exit = -1;
            bool confluence = paths.Exists(p => p.End == RiverEnd.Confluence);
            if (confluence)
            {
                // The rivers meet near the middle and leave by the side whose edge is lowest.
                float lowest = float.MaxValue;
                for (int i = 0; i < paths.Count; i++)
                {
                    float h = raw(new float2(paths[i].X[0], paths[i].Z[0]));
                    if (h < lowest) { lowest = h; exit = i; }
                }
            }

            for (int i = 0; i < paths.Count; i++)
            {
                RiverPath path = paths[i];
                var points = new float2[path.Count];
                for (int k = 0; k < path.Count; k++) points[k] = new float2(path.X[k], path.Z[k]);
                if (i == exit) Array.Reverse(points); // from where the rivers meet, out by its side
                lines.Add(points);
            }

            // How each river ends, and the lake's level: the valley floors fall to where the water ends.
            float lake = MapLayouts.LakeLevel(s, map.Width, map.Length);
            var ends = new List<RiverEnd>();
            foreach (RiverPath p in paths) ends.Add(p.End);

            // Distances along each river to where its water ends: tributaries go on along the exit.
            float exitLength = exit >= 0 ? Length(lines[exit]) : 0f;
            for (int i = 0; i < lines.Count; i++)
            {
                float2[] points = lines[i];
                float after = confluence && i != exit ? exitLength : 0f;
                var down = new float[points.Length];
                down[points.Length - 1] = after;
                for (int k = points.Length - 2; k >= 0; k--) down[k] = down[k + 1] + math.distance(points[k], points[k + 1]);

                // The floor's height at the end, and how fast it rises from there. A river into the lake ends at the
                // lake's level; the outlet starts there and falls, whatever its length, to the sea's.
                float end = ends[i] == RiverEnd.Lake ? lake : FloorAtEnd;
                float fall = ends[i] == RiverEnd.Outlet ? (lake - FloorAtEnd) / math.max(down[0], 1f) : Fall;
                for (int k = 1; k < points.Length; k++)
                {
                    rivers.m_A.Add(points[k - 1]);
                    rivers.m_B.Add(points[k]);
                    rivers.m_Floor.Add(new float2(map.SeaLevel + end + down[k - 1] * fall, map.SeaLevel + end + down[k] * fall));
                }
            }

            float2 min = new float2(float.MaxValue), max = new float2(float.MinValue);
            for (int k = 0; k < rivers.m_A.Count; k++)
            {
                min = math.min(min, math.min(rivers.m_A[k], rivers.m_B[k]));
                max = math.max(max, math.max(rivers.m_A[k], rivers.m_B[k]));
            }

            rivers.m_Reach = new float4(min - rivers.m_ValleyHalf, max + rivers.m_ValleyHalf);

            float depth = MapLayouts.RiverDepth(level);
            foreach (float2[] points in lines)
            {
                rivers.Water.Lines.Add(new WaterLine { Kind = "river", Points = points, Width = rivers.m_Width, Depth = depth });
            }

            // Levels from the valley floor, as for a real place's rivers from its elevation.
            rivers.Water.SeaLevel = map.SeaLevel;
            rivers.Water.ComputeLevels(new ValleyElevation(rivers, raw), map);
            for (int i = 0; i < rivers.Water.Lines.Count; i++)
            {
                WaterLine line = rivers.Water.Lines[i];
                if (ends[i] == RiverEnd.Lake)
                {
                    // The lake's water is where it ends: the river never runs below it.
                    for (int k = 0; k < line.Surface.Length; k++) line.Surface[k] = math.max(line.Surface[k], map.SeaLevel + lake);
                }
                else if (ends[i] == RiverEnd.Outlet)
                {
                    // From the lake's level at its start to the valley floor's at the end, falling all the way.
                    float total = 0f;
                    for (int k = 1; k < line.Points.Length; k++) total += math.distance(line.Points[k - 1], line.Points[k]);
                    float fall = (lake - FloorAtEnd) / math.max(total, 1f);
                    float along = 0f;
                    for (int k = 0; k < line.Points.Length; k++)
                    {
                        if (k > 0) along += math.distance(line.Points[k - 1], line.Points[k]);
                        line.Surface[k] = math.max(map.SeaLevel, map.SeaLevel + lake - along * fall);
                    }
                }
            }

            foreach (WaterLine line in rivers.Water.Lines)
            {
                float2 lo = new float2(float.MaxValue), hi = new float2(float.MinValue);
                foreach (float2 p in line.Points)
                {
                    lo = math.min(lo, p);
                    hi = math.max(hi, p);
                }

                float margin = math.max(line.Width, line.Width * 0.5f + 7.5f + WaterFeatures.BankWidth);
                line.Bounds = new float4(lo - margin, hi + margin);
            }

            return rivers;
        }

        static float Length(float2[] points)
        {
            float length = 0f;
            for (int k = 1; k < points.Length; k++) length += math.distance(points[k - 1], points[k]);
            return length;
        }

        sealed class ValleyElevation : IElevation
        {
            readonly InventedRivers m_Rivers;
            readonly Func<float2, float> m_Raw;

            public ValleyElevation(InventedRivers rivers, Func<float2, float> raw)
            {
                m_Rivers = rivers;
                m_Raw = raw;
            }

            public float HeightAt(in MapDefinition map, float2 xz) => m_Rivers.Valley(xz, m_Raw(xz));
        }

        /// <summary>The ground lowered into the valley of the nearest river: towards its floor near it, untouched past the valley's edge or below the floor.</summary>
        public float Valley(float2 p, float height)
        {
            if (p.x < m_Reach.x || p.x > m_Reach.z || p.y < m_Reach.y || p.y > m_Reach.w) return height;
            float best = float.MaxValue, floor = 0f;
            for (int k = 0; k < m_A.Count; k++) Nearest(p, k, ref best, ref floor);
            return Lower(height, math.sqrt(best), floor);
        }

        void Nearest(float2 p, int k, ref float best, ref float floor)
        {
            float2 a = m_A[k], ab = m_B[k] - a;
            float t = math.saturate(math.dot(p - a, ab) / math.max(math.dot(ab, ab), 1e-6f));
            float2 d = a + ab * t - p;
            float dsq = math.dot(d, d);
            if (dsq < best)
            {
                best = dsq;
                floor = math.lerp(m_Floor[k].x, m_Floor[k].y, t);
            }
        }

        float Lower(float height, float distance, float floor)
        {
            if (distance >= m_ValleyHalf) return height;
            if (height <= floor) return height;
            return math.lerp(floor, height, math.smoothstep(0.5f * m_Width, m_ValleyHalf, distance));
        }

        /// <summary>The ground at a point with its river valley and bed, from the ground before the rivers.</summary>
        public float HeightAt(in MapDefinition map, float2 p, float raw)
        {
            float ground = Valley(p, raw);
            WaterFeatures.Evaluate(p, ref ground, out float _, Water.Lines, m_NoAreas, map.CellSize);
            return ground;
        }

        /// <summary>A river's water surface at a point, or NaN.</summary>
        public float SurfaceAt(in MapDefinition map, float2 p, float raw)
        {
            float ground = Valley(p, raw);
            WaterFeatures.Evaluate(p, ref ground, out float surface, Water.Lines, m_NoAreas, map.CellSize);
            return surface;
        }

        /// <summary>
        /// Lowers a tile of ground before the rivers into their valleys and
        /// beds, and fills <paramref name="surface"/> with the rivers' water
        /// (NaN elsewhere). Carving again ground already carved changes nothing,
        /// so the water source can call it on the map's own tile.
        /// </summary>
        public void Apply(in MapDefinition map, TileKey key, float[] heights, float[] surface, bool valleys)
        {
            int step = 1 << key.Level;
            float spacing = map.CellSize * step;
            float2 origin = map.Min + new float2(key.X, key.Z) * HeightTile.Size * spacing;
            float extent = spacing * HeightTile.Size;
            MapDefinition m = map;

            float2 Position(int i, int j)
            {
                int gi = math.min(((key.X << HeightTile.Shift) + i) * step, m.SamplesX - 1);
                int gj = math.min(((key.Z << HeightTile.Shift) + j) * step, m.SamplesZ - 1);
                return m.Min + new float2(gi, gj) * m.CellSize;
            }

            bool touches = origin.x <= m_Reach.z && origin.x + extent >= m_Reach.x && origin.y <= m_Reach.w && origin.y + extent >= m_Reach.y;
            if (!touches)
            {
                Array.Fill(surface, float.NaN);
                return;
            }

            if (valleys) LowerTile(origin, extent, heights, Position);
            Water.FillTile(origin, spacing, HeightTile.Size, heights, surface, Position, map.CellSize);
        }

        // The valleys over a tile, with the segments binned so each sample looks at those near it only.
        void LowerTile(float2 origin, float extent, float[] heights, Func<int, int, float2> position)
        {
            const int Bins = 16;
            float binSize = extent / Bins;
            var bins = new List<int>[Bins * Bins];
            for (int k = 0; k < m_A.Count; k++)
            {
                float2 lo = math.min(m_A[k], m_B[k]) - m_ValleyHalf, hi = math.max(m_A[k], m_B[k]) + m_ValleyHalf;
                if (hi.x < origin.x || lo.x > origin.x + extent || hi.y < origin.y || lo.y > origin.y + extent) continue;
                int2 b0 = math.clamp((int2)math.floor((lo - origin) / binSize), 0, Bins - 1);
                int2 b1 = math.clamp((int2)math.floor((hi - origin) / binSize), 0, Bins - 1);
                for (int bz = b0.y; bz <= b1.y; bz++)
                for (int bx = b0.x; bx <= b1.x; bx++)
                    (bins[bz * Bins + bx] ??= new List<int>()).Add(k);
            }

            for (int j = 0; j < HeightTile.Size; j++)
            {
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    float2 p = position(i, j);
                    int2 bin = math.clamp((int2)math.floor((p - origin) / binSize), 0, Bins - 1);
                    List<int> list = bins[bin.y * Bins + bin.x];
                    if (list == null) continue;
                    float best = float.MaxValue, floor = 0f;
                    foreach (int k in list) Nearest(p, k, ref best, ref floor);
                    int cell = (j << HeightTile.Shift) + i;
                    heights[cell] = Lower(heights[cell], math.sqrt(best), floor);
                }
            }
        }
    }

    /// <summary>
    /// The water of an invented map with rivers: the rivers' wet samples
    /// (<see cref="InventedRivers"/>), and the sea and lakes wherever the
    /// ground is below sea level, as <see cref="SeaWaterSource"/>.
    /// </summary>
    public sealed class InventedWaterSource : IWaterSource
    {
        readonly ProceduralHeightSource m_Source;

        public InventedWaterSource(ProceduralHeightSource source) => m_Source = source;

        public void FillTile(TerrainMap map, TileKey key, float[] surface)
        {
            HeightTile ground = map.GetBaseTile(key.Level, key.X, key.Z);
            var heights = (float[])ground.Heights.Clone();
            MapDefinition d = map.Definition;
            InventedRivers rivers = m_Source.RiversFor(d);
            if (rivers != null) rivers.Apply(d, key, heights, surface, false);
            else Array.Fill(surface, float.NaN);

            float sea = d.SeaLevel;
            bool lake = m_Source.Settings.Layout == MapLayout.Sides && m_Source.Settings.Middle == MiddleKind.Lake;
            int step = 1 << key.Level;
            for (int i = 0; i < surface.Length; i++)
            {
                if (!float.IsNaN(surface[i])) continue;
                if (lake)
                {
                    // A lake's water stands above the sea, over ground that may still be above the sea's level.
                    int gi = math.min(((key.X << HeightTile.Shift) + (i & HeightTile.Mask)) * step, d.SamplesX - 1);
                    int gj = math.min(((key.Z << HeightTile.Shift) + (i >> HeightTile.Shift)) * step, d.SamplesZ - 1);
                    float level = m_Source.LakeSurfaceAt(d, d.Min + new float2(gi, gj) * d.CellSize);
                    if (!float.IsNaN(level))
                    {
                        surface[i] = level;
                        continue;
                    }
                }

                if (heights[i] < sea) surface[i] = sea;
            }
        }

        public void Dispose()
        {
        }
    }
}
