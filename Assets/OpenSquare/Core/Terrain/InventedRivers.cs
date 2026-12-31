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
    /// lowest side (<see cref="MapLayouts.LakeOutlet"/>). A tributary
    /// (<see cref="RiverEnd.Joins"/>) ends at the floor and the water level of
    /// the river it joins, and below it that river's line is a wider line of
    /// its own (<see cref="MapLayouts.JoinedRiverWidth"/>, issue #957): the
    /// first line of every river comes first, in the rivers' order, then those
    /// pieces (<see cref="RiverOf"/>).
    /// </summary>
    internal sealed class InventedRivers
    {
        /// <summary>How fast a valley floor rises from the river's end, metres per metre.</summary>
        public const float Fall = MapLayouts.RiverFall;

        /// <summary>A valley floor's height over the sea where its river ends.</summary>
        public const float FloorAtEnd = MapLayouts.RiverFloorAtEnd;

        public readonly WaterFeatures Water = new WaterFeatures();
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
            var rivers = new InventedRivers(map.SeaLevel, MapLayouts.RiverWidth(s));

            // The rivers as their water flows: where they meet near the middle, they leave by the side whose edge is lowest.
            int exit = MapLayouts.ConfluenceExit(paths, (x, z) => raw(new float2(x, z)));
            List<RiverPath> flowing = MapLayouts.FlowOrder(paths, exit);
            int n = flowing.Count;
            var lines = new List<float2[]>(n);
            foreach (RiverPath path in flowing)
            {
                var points = new float2[path.Count];
                for (int k = 0; k < path.Count; k++) points[k] = new float2(path.X[k], path.Z[k]);
                lines.Add(points);
            }

            // The valley floors fall to where the water ends: the sea, the lake, the river a tributary joins (#957).
            float[][] floors = MapLayouts.RiverFloors(s, map.Width, map.Length, flowing);
            for (int i = 0; i < n; i++)
            {
                float2[] points = lines[i];
                for (int k = 1; k < points.Length; k++)
                {
                    rivers.m_A.Add(points[k - 1]);
                    rivers.m_B.Add(points[k]);
                    rivers.m_Floor.Add(new float2(map.SeaLevel + floors[i][k - 1], map.SeaLevel + floors[i][k]));
                }
            }

            float2 min = new float2(float.MaxValue), max = new float2(float.MinValue);
            for (int k = 0; k < rivers.m_A.Count; k++)
            {
                min = math.min(min, math.min(rivers.m_A[k], rivers.m_B[k]));
                max = math.max(max, math.max(rivers.m_A[k], rivers.m_B[k]));
            }

            rivers.m_Reach = new float4(min - rivers.m_ValleyHalf, max + rivers.m_ValleyHalf);

            // One line per river while the levels are worked out, so each falls the whole way.
            float depth = MapLayouts.RiverDepth(level);
            var whole = new WaterFeatures();
            foreach (float2[] points in lines)
            {
                whole.Lines.Add(new WaterLine { Kind = "river", Points = points, Width = rivers.m_Width, Depth = depth });
            }

            // Levels from the valley floor, as for a real place's rivers from its elevation.
            whole.SeaLevel = map.SeaLevel;
            whole.ComputeLevels(new ValleyElevation(rivers, raw), map);

            // Then where each river's water goes: the rivers it runs into first, so a tributary ends at their level.
            float lake = map.SeaLevel + MapLayouts.LakeLevel(s, map.Width, map.Length);
            var done = new bool[n];
            for (int pass = 0; pass <= n; pass++)
            {
                for (int i = 0; i < n; i++)
                {
                    int into = flowing[i].Into;
                    if (done[i] || (into >= 0 && into != i && !done[into] && pass < n)) continue;
                    EndAtItsWater(whole.Lines, flowing, i, lake, map.SeaLevel);
                    done[i] = true;
                }
            }

            // Below where tributaries join, a river carries their water on, wider: its line is cut there (#957).
            int[] total = MapLayouts.RiverSources(flowing, out int[] atStart);
            var extra = new List<WaterLine>();
            var extraOf = new List<int>();
            for (int i = 0; i < n; i++)
            {
                WaterLine line = whole.Lines[i];
                var joins = new SortedDictionary<int, int>(); // point where a tributary joins -> the rivers' water it brings
                for (int j = 0; j < n; j++)
                {
                    RiverPath q = flowing[j];
                    if (j == i || q.Into != i || q.End == RiverEnd.Confluence) continue;
                    int at = SplitAfter(line.Points, lines[j][lines[j].Length - 1]);
                    if (at >= line.Points.Length - 1) continue; // it joins at the very end: nothing below to widen

                    joins[at] = (joins.TryGetValue(at, out int had) ? had : 0) + total[j];
                }

                int carried = atStart[i], from = 0;
                WaterLine piece = Piece(line, 0, line.Points.Length - 1, MapLayouts.JoinedRiverWidth(s, carried));
                rivers.Water.Lines.Add(piece);
                rivers.m_RiverOf.Add(i);
                foreach (KeyValuePair<int, int> join in joins)
                {
                    // The piece so far ends where the tributary joins; the next one starts there, wider.
                    Trim(piece, line, from, join.Key);
                    from = join.Key;
                    carried += join.Value;
                    piece = Piece(line, from, line.Points.Length - 1, MapLayouts.JoinedRiverWidth(s, carried));
                    extra.Add(piece);
                    extraOf.Add(i);
                }
            }

            rivers.Water.Lines.AddRange(extra);
            rivers.m_RiverOf.AddRange(extraOf);
            rivers.Water.SeaLevel = map.SeaLevel;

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

        /// <summary>
        /// The rivers where the water of a map laid out by the seed drains (issues #958, #959): one per river of
        /// <paramref name="drainage"/>, along its cells, rounded off. Its valley floor is the worn ground along it,
        /// never rising downstream (from the lake's level for a lake's outlet); its water levels come from
        /// <see cref="WaterFeatures.ComputeLevels"/>, end at the level of the lake or river it runs into, and stand no
        /// higher than the lake it leaves. It widens downstream with the area it drains
        /// (<see cref="MapLayouts.DrainageRiverWidth"/>): a piece of its own each time it is half as wide again.
        /// Null when no water drains enough for a river. <paramref name="worn"/> is the ground before the rivers.
        /// With <paramref name="landforms"/> (issue #961) the rivers of a dry climate are beds with no water but where
        /// water from beyond the map runs, and those of a hot, wet one wind over their plains.
        /// </summary>
        public static InventedRivers FromDrainage(in ProceduralSettings s, in MapDefinition map, TerrainDrainage drainage, Func<float2, float> worn, LandformField landforms = null)
        {
            if (drainage == null || drainage.Rivers.Count == 0) return null;
            int n = drainage.Rivers.Count;
            Landform winds = landforms?.Meanders;
            float widen = winds != null ? winds.Widen : 1f;
            var rivers = new InventedRivers(map.SeaLevel, MapLayouts.DrainageSourceWidth(s) * widen);
            var oxbows = new List<Oxbow>();
            ProceduralSettings settings = s;
            float2 origin = map.Min, far = map.Max;
            // A cell's place, kept on the map (the grid's last row and column may lie a little past its edge).
            float2 At(int cell) => math.min(origin + new float2(cell % drainage.Width, cell / drainage.Width) * drainage.Cell, far);

            var lines = new List<float2[]>(n);
            for (int r = 0; r < n; r++)
            {
                DrainageRiver river = drainage.Rivers[r];
                int[] cells = river.Cells;
                var floors = new float[cells.Length];
                float floor = river.FromLake >= 0 ? drainage.LakeLevels[river.FromLake] : float.MaxValue;
                float least = s.Shape >= 4 ? LakeBelow(drainage, r) : float.MinValue;
                for (int k = 0; k < cells.Length; k++)
                {
                    float ground = math.max(drainage.Ground[cells[k]], least);
                    if (k == cells.Length - 1 && river.End == DrainageEnd.Lake) ground = math.max(ground, drainage.LakeLevels[river.Into]);
                    if (k == cells.Length - 1 && river.End == DrainageEnd.Sink) ground = math.max(ground, PanAt(cells[k])); // a pan is flat: no bed runs on into it
                    floor = math.min(floor, ground);
                    floors[k] = floor;
                }

                if (winds != null)
                {
                    var course = new float2[cells.Length];
                    for (int k = 0; k < cells.Length; k++) course[k] = At(cells[k]);
                    lines.Add(Winding(rivers, Rounded(course), cells, floors, r, winds, Width, settings.Seed, origin, far, oxbows));
                    continue;
                }

                for (int k = 1; k < cells.Length; k++)
                {
                    rivers.m_A.Add(At(cells[k - 1]));
                    rivers.m_B.Add(At(cells[k]));
                    rivers.m_Floor.Add(new float2(floors[k - 1], floors[k]));
                }

                var points = new float2[cells.Length];
                for (int k = 0; k < cells.Length; k++) points[k] = At(cells[k]);
                lines.Add(Rounded(points));
            }

            float PanAt(int cell)
            {
                float2 p = At(cell);
                return landforms == null ? float.NaN : landforms.PanLevelAt(p.x, p.y);
            }

            // A tributary ends on the river it joins, wherever that one winds to.
            for (int r = 0; winds != null && r < n; r++)
            {
                DrainageRiver river = drainage.Rivers[r];
                if (river.End == DrainageEnd.Joins && river.Into >= 0 && river.Into != r) lines[r][lines[r].Length - 1] = NearestOn(lines[river.Into], lines[r][lines[r].Length - 1]);
            }

            float2 min = new float2(float.MaxValue), max = new float2(float.MinValue);
            for (int k = 0; k < rivers.m_A.Count; k++)
            {
                min = math.min(min, math.min(rivers.m_A[k], rivers.m_B[k]));
                max = math.max(max, math.max(rivers.m_A[k], rivers.m_B[k]));
            }

            foreach (Oxbow oxbow in oxbows)
            {
                foreach (float2 p in oxbow.Ring)
                {
                    min = math.min(min, p);
                    max = math.max(max, p);
                }
            }

            rivers.m_Reach = new float4(min - rivers.m_ValleyHalf, max + rivers.m_ValleyHalf);

            // One line per river while the levels are worked out, so each falls the whole way.
            float depth = MapLayouts.RiverDepth(math.saturate(s.SeaShare));
            var whole = new WaterFeatures { SeaLevel = map.SeaLevel };
            foreach (float2[] points in lines)
            {
                whole.Lines.Add(new WaterLine { Kind = "river", Points = points, Width = rivers.m_Width, Depth = depth });
            }

            whole.ComputeLevels(new ValleyElevation(rivers, worn), map);

            // Where each river's water goes: the rivers it joins first, so a tributary ends at their level.
            var done = new bool[n];
            for (int pass = 0; pass <= n; pass++)
            {
                for (int i = 0; i < n; i++)
                {
                    DrainageRiver river = drainage.Rivers[i];
                    int into = river.End == DrainageEnd.Joins ? river.Into : -1;
                    if (done[i] || (into >= 0 && into != i && !done[into] && pass < n)) continue;
                    float[] surface = whole.Lines[i].Surface;
                    int last = surface.Length - 1;
                    if (river.FromLake >= 0)
                    {
                        float lake = drainage.LakeLevels[river.FromLake];
                        for (int k = 0; k <= last; k++) surface[k] = math.min(surface[k], lake);
                    }

                    float end = float.NaN;
                    if (river.End == DrainageEnd.Lake) end = drainage.LakeLevels[river.Into];
                    else if (into >= 0 && into != i) end = SurfaceNear(whole.Lines[into], whole.Lines[i].Points[last]);
                    if (!float.IsNaN(end))
                    {
                        for (int k = 0; k <= last; k++) surface[k] = math.max(surface[k], end);
                        surface[last] = end;
                    }

                    done[i] = true;
                }
            }

            // Wider downstream: a river's line is cut where it has grown half as wide again (#959).
            var extra = new List<WaterLine>();
            var extraOf = new List<int>();
            for (int i = 0; i < n; i++)
            {
                int[] cells = drainage.Rivers[i].Cells;
                WaterLine line = whole.Lines[i];
                int first = drainage.Rivers[i].FromLake >= 0 ? 1 : 0;
                float width = Width(cells[first]);
                bool dry = Dry(cells[first]);
                WaterLine piece = Piece(line, 0, line.Points.Length - 1, width);
                if (dry) DryOut(piece);
                rivers.Water.Lines.Add(piece);
                rivers.m_RiverOf.Add(i);
                int from = 0;
                for (int k = first + 1; k < cells.Length - 1; k++)
                {
                    float wider = Width(cells[k]);
                    bool dries = Dry(cells[k]);
                    if (wider < width * 1.5f && dries == dry) continue;
                    int at = SplitAfter(line.Points, At(cells[k]));
                    if (at <= from || at >= line.Points.Length - 1) continue;
                    Trim(piece, line, from, at);
                    from = at;
                    width = wider;
                    dry = dries;
                    piece = Piece(line, from, line.Points.Length - 1, width);
                    if (dry) DryOut(piece);
                    extra.Add(piece);
                    extraOf.Add(i);
                }
            }

            float Width(int cell) => widen * MapLayouts.DrainageRiverWidth(settings, drainage.Accumulation[cell], drainage.Options.RiverArea);

            // Water runs all year only where it comes in from beyond the map, or out of a lake that does not dry (#961).
            bool Dry(int cell) => landforms != null && landforms.DriesRivers && drainage.Fed != null && !drainage.Fed[cell];

            rivers.Water.Lines.AddRange(extra);
            rivers.m_RiverOf.AddRange(extraOf);
            rivers.Water.SeaLevel = map.SeaLevel;
            SetBounds(rivers.Water.Lines);
            foreach (Oxbow oxbow in oxbows) rivers.AddOxbow(oxbow, SurfaceNear(whole.Lines[oxbow.River], oxbow.By), worn);
            return rivers;
        }

        // The level of the lake a river's water runs into, itself or by the rivers it joins; no valley is cut below it, or the
        // flat ground beside the lake would lie under its water and be dry (generator 4, #1822). The least number for no lake.
        static float LakeBelow(TerrainDrainage drainage, int river)
        {
            for (int k = 0; k < drainage.Rivers.Count && river >= 0; k++)
            {
                DrainageRiver r = drainage.Rivers[river];
                if (r.End == DrainageEnd.Lake) return drainage.LakeLevels[r.Into];
                if (r.End != DrainageEnd.Joins) break;
                river = r.Into;
            }

            return float.MinValue;
        }

        // A dry bed (#961): shallower than a river's, with no water of its own.
        static void DryOut(WaterLine line)
        {
            line.Kind = WaterLine.WadiKind;
            line.Depth = math.min(line.Depth, 1.6f);
        }

        // A bend a winding river has cut off (#961): its outline, the river beside it and the place on the river it lies by.
        sealed class Oxbow
        {
            public float2[] Ring;
            public int River;
            public float2 By;
        }

        /// <summary>
        /// A river's course winding over the plains (issue #961): bends to one side and the other, each as long as
        /// half the landform's size in river widths, dying out where the valley is steep and at the river's ends. Some
        /// bends are cut off: the river runs almost straight past them and the old bend is left beside it. The valley
        /// follows the course. Drawn with parabolas, so every machine makes the same.
        /// </summary>
        static float2[] Winding(InventedRivers rivers, float2[] course, int[] cells, float[] floors, int river, Landform winds, Func<int, float> width,
            uint seed, float2 min, float2 max, List<Oxbow> oxbows)
        {
            float total = 0f;
            for (int k = 1; k < course.Length; k++) total += math.distance(course[k - 1], course[k]);
            float spacing = math.max(20f, math.clamp(winds.Size, 6f, 30f) * width(cells[cells.Length / 2]) / 14f);
            int count = math.max(2, (int)math.ceil(total / spacing) + 1);
            float step = total / (count - 1);
            var points = new float2[count];
            var cell = new float[count]; // where each point lies along the cells
            int seg = 1;
            float along = 0f;
            for (int k = 0; k < count; k++)
            {
                float want = math.min(k * step, total);
                while (seg < course.Length - 1 && along + math.distance(course[seg - 1], course[seg]) < want)
                {
                    along += math.distance(course[seg - 1], course[seg]);
                    seg++;
                }

                float t = math.saturate((want - along) / math.max(math.distance(course[seg - 1], course[seg]), 1e-3f));
                points[k] = math.lerp(course[seg - 1], course[seg], t);
                cell[k] = total > 0f ? want / total * (cells.Length - 1) : 0f;
            }

            uint salt = Geology.GeoNoise.Hash(seed ^ 0x3EA9D3u, (uint)river);
            var moved = (float2[])points.Clone();
            float phase = 0f;
            for (int k = 1; k < count - 1; k++)
            {
                int at = math.min((int)cell[k], cells.Length - 1);
                float w = width(cells[at]), wave = math.clamp(winds.Size, 6f, 30f) * w;
                phase += step / (0.5f * wave);
                int bend = (int)math.floor(phase);
                float t = phase - bend, side = (bend & 1) == 0 ? 1f : -1f;
                int lo = math.max(0, at - 4), hi = math.min(cells.Length - 1, at + 4);
                float fall = (floors[lo] - floors[hi]) / math.max((hi - lo) * total / math.max(cells.Length - 1, 1), 1f);
                float ends = math.saturate(math.min(k * step, total - k * step) / wave);
                float free = ends * (1f - math.smoothstep(0.004f, 0.014f, fall));
                float swing = math.min(winds.Height * w, 0.4f * rivers.m_ValleyHalf) * free * (0.6f + 0.4f * (float)Geology.GeoNoise.Unit(salt, bend, 1));
                bool cut = Geology.GeoNoise.Unit(salt, bend, 2) < winds.Share;
                if (cut) swing *= 0.3f;
                float2 tangent = math.normalizesafe(points[k + 1] - points[k - 1]);
                float2 normal = new float2(-tangent.y, tangent.x) * side;
                moved[k] = math.clamp(points[k] + normal * swing * 4f * t * (1f - t), min, max);

                bool middle = t <= 0.5f && t + step / (0.5f * wave) > 0.5f;
                if (!cut || !middle || free < 0.9f) continue;
                float radius = 0.19f * wave, half = 0.4f * w;
                float2 centre = moved[k] + normal * (1.2f * w + 10f);
                const int Steps = 12;
                var ring = new float2[2 * (Steps + 1)];
                bool inside = true;
                for (int e = 0; e <= Steps; e++)
                {
                    float u = 2f * e / Steps - 1f, d = 1f + u * u; // a half circle without sines
                    float2 way = tangent * (2f * u / d) + normal * ((1f - u * u) / d);
                    float thick = half * (1f - 0.75f * u * u);
                    ring[e] = centre + way * (radius + thick);
                    ring[ring.Length - 1 - e] = centre + way * (radius - thick);
                    inside &= math.all(ring[e] > min + 20f) && math.all(ring[e] < max - 20f);
                }

                if (inside) oxbows.Add(new Oxbow { Ring = ring, River = river, By = moved[k] });
            }

            for (int k = 1; k < count; k++)
            {
                rivers.m_A.Add(moved[k - 1]);
                rivers.m_B.Add(moved[k]);
                rivers.m_Floor.Add(new float2(FloorAt(cell[k - 1]), FloorAt(cell[k])));
            }

            return moved;

            float FloorAt(float c)
            {
                int i = math.min((int)c, floors.Length - 2);
                return math.lerp(floors[i], floors[i + 1], c - i);
            }
        }

        // A cut-off bend holds water at its river's level where the ground round it lies a little higher, and nothing where it does not or water stands already.
        void AddOxbow(Oxbow oxbow, float level, Func<float2, float> worn)
        {
            if (!(level > m_SeaLevel + 0.5f)) return;
            float2 lo = new float2(float.MaxValue), hi = new float2(float.MinValue);
            foreach (float2 p in oxbow.Ring)
            {
                float ground = Valley(p, worn(p));
                if (ground < level + 0.1f || ground > level + 3f) return;
                lo = math.min(lo, p);
                hi = math.max(hi, p);
                foreach (WaterLine line in Water.Lines)
                {
                    if (p.x < line.Bounds.x || p.x > line.Bounds.z || p.y < line.Bounds.y || p.y > line.Bounds.w) continue;
                    if (math.distance(NearestOn(line.Points, p), p) < line.Width * 0.5f + WaterFeatures.BankWidth) return;
                }
            }

            var area = new WaterArea { Kind = "oxbow", Surface = level, Bounds = new float4(lo, hi) };
            area.Rings.Add(oxbow.Ring);
            Water.Areas.Add(area);
        }

        static float2 NearestOn(float2[] points, float2 p)
        {
            float best = float.MaxValue;
            float2 nearest = p;
            for (int k = 1; k < points.Length; k++)
            {
                float2 a = points[k - 1], ab = points[k] - a;
                float2 q = a + ab * math.saturate(math.dot(p - a, ab) / math.max(math.dot(ab, ab), 1e-6f));
                if (math.distancesq(q, p) >= best) continue;
                best = math.distancesq(q, p);
                nearest = q;
            }

            return nearest;
        }

        // A course along grid cells, its corners cut twice (Chaikin), its ends kept.
        static float2[] Rounded(float2[] points)
        {
            for (int pass = 0; pass < 2 && points.Length > 2; pass++)
            {
                var cut = new List<float2>(points.Length * 2) { points[0] };
                for (int k = 0; k < points.Length - 1; k++)
                {
                    float2 a = points[k], b = points[k + 1];
                    if (k > 0) cut.Add(math.lerp(a, b, 0.25f));
                    if (k < points.Length - 2) cut.Add(math.lerp(a, b, 0.75f));
                }

                cut.Add(points[points.Length - 1]);
                points = cut.ToArray();
            }

            return points;
        }

        static void SetBounds(List<WaterLine> lines)
        {
            foreach (WaterLine line in lines)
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
        }

        // The river each of Water.Lines is part of (its index in MapLayouts.RiverPaths): the first piece of every river
        // comes first, in the rivers' order, then the pieces below where tributaries join.
        readonly List<int> m_RiverOf = new List<int>();

        /// <summary>The river (its index in <see cref="MapLayouts.RiverPaths"/>) a line of <see cref="Water"/> is part of.</summary>
        public int RiverOf(int line) => m_RiverOf[line];

        // A river's water surface where it ends meets the water it runs into, and never rises downstream: a river into the
        // lake ends at the lake's level and stands no lower; the outlet falls from the lake's level to the floor at its
        // end; a tributary ends at its river's level where it joins, and stands no lower.
        static void EndAtItsWater(List<WaterLine> lines, List<RiverPath> flowing, int i, float lake, float sea)
        {
            WaterLine line = lines[i];
            RiverPath path = flowing[i];
            float[] surface = line.Surface;
            int last = surface.Length - 1;
            if (path.End == RiverEnd.Outlet)
            {
                // From the lake's level at its start to the valley floor's at the end, falling all the way.
                float total = 0f;
                for (int k = 1; k < line.Points.Length; k++) total += math.distance(line.Points[k - 1], line.Points[k]);
                float fall = (lake - sea - MapLayouts.RiverFloorAtEnd) / math.max(total, 1f);
                float along = 0f;
                for (int k = 0; k <= last; k++)
                {
                    if (k > 0) along += math.distance(line.Points[k - 1], line.Points[k]);
                    surface[k] = math.max(sea, lake - along * fall);
                }

                return;
            }

            float end;
            if (path.End == RiverEnd.Lake) end = lake;
            else if (path.Into >= 0 && path.Into != i) end = SurfaceNear(lines[path.Into], line.Points[last]);
            else return;

            for (int k = 0; k <= last; k++) surface[k] = math.max(surface[k], end);
            surface[last] = end;
        }

        // A line's water surface at the point of it nearest p.
        static float SurfaceNear(WaterLine line, float2 p)
        {
            float best = float.MaxValue, level = line.Surface[0];
            for (int k = 1; k < line.Points.Length; k++)
            {
                float2 a = line.Points[k - 1], ab = line.Points[k] - a;
                float t = math.saturate(math.dot(p - a, ab) / math.max(math.dot(ab, ab), 1e-6f));
                float2 d = a + ab * t - p;
                if (math.dot(d, d) >= best) continue;
                best = math.dot(d, d);
                level = math.lerp(line.Surface[k - 1], line.Surface[k], t);
            }

            return level;
        }

        // Where a river's line is cut for a tributary joining at p: the first of its points past p, so p lies on the piece
        // above, which the tributary's water then flows into and on to the piece below (RiverFlow links a line's end to
        // the nearest other line, and a tie there could send the water back up).
        static int SplitAfter(float2[] points, float2 p)
        {
            float best = float.MaxValue, at = 0f;
            int seg = 0;
            for (int k = 1; k < points.Length; k++)
            {
                float2 a = points[k - 1], ab = points[k] - a;
                float t = math.saturate(math.dot(p - a, ab) / math.max(math.dot(ab, ab), 1e-6f));
                float2 d = a + ab * t - p;
                if (math.dot(d, d) >= best) continue;
                best = math.dot(d, d);
                seg = k - 1;
                at = t;
            }

            return at >= 0.999f ? seg + 2 : seg + 1;
        }

        // The points from..to of a line, with their water, as a line of its own.
        static WaterLine Piece(WaterLine line, int from, int to, float width)
        {
            var piece = new WaterLine { Kind = line.Kind, Width = width, Depth = line.Depth };
            Trim(piece, line, from, to);
            return piece;
        }

        static void Trim(WaterLine piece, WaterLine line, int from, int to)
        {
            int count = to - from + 1;
            piece.Points = new float2[count];
            piece.Surface = new float[count];
            Array.Copy(line.Points, from, piece.Points, 0, count);
            Array.Copy(line.Surface, from, piece.Surface, 0, count);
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
        public float HeightAt(in MapDefinition map, float2 p, float raw) => GroundAt(map, p, raw, out _);

        /// <summary>A river's water surface at a point, or NaN.</summary>
        public float SurfaceAt(in MapDefinition map, float2 p, float raw)
        {
            GroundAt(map, p, raw, out float surface);
            return surface;
        }

        /// <summary>The ground at a point with its river valley and bed, and the river's water surface there (or NaN), at once.</summary>
        public float GroundAt(in MapDefinition map, float2 p, float raw, out float surface)
        {
            float ground = Valley(p, raw);
            WaterFeatures.Evaluate(p, ref ground, out surface, Water.Lines, Water.Areas, map.CellSize);
            return ground;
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
    /// <summary>
    /// Water that knows its lakes (issue #958): which lake a point is in, -1 for none, the same on every machine.
    /// The river flow carries the rivers that run into a lake on down the river that leaves it.
    /// </summary>
    public interface ILakeSource
    {
        int LakeAt(in MapDefinition map, float2 xz);
    }

    public sealed class InventedWaterSource : IWaterSource, ILakeSource
    {
        readonly ProceduralHeightSource m_Source;

        public InventedWaterSource(ProceduralHeightSource source) => m_Source = source;

        /// <summary>The lake in a hollow at a point, or -1 (issue #958).</summary>
        public int LakeAt(in MapDefinition map, float2 xz) => m_Source.HollowLakeIdAt(map, xz);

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
            bool hollows = m_Source.DrainageFor(d)?.LakeLevels.Count > 0; // lakes where the water gathers (issue #959)
            int step = 1 << key.Level;
            for (int i = 0; i < surface.Length; i++)
            {
                if (!float.IsNaN(surface[i])) continue;
                if (lake || hollows)
                {
                    // A lake's water stands above the sea, over ground that may still be above the sea's level.
                    int gi = math.min(((key.X << HeightTile.Shift) + (i & HeightTile.Mask)) * step, d.SamplesX - 1);
                    int gj = math.min(((key.Z << HeightTile.Shift) + (i >> HeightTile.Shift)) * step, d.SamplesZ - 1);
                    float2 xz = d.Min + new float2(gi, gj) * d.CellSize;
                    float level = lake ? m_Source.LakeSurfaceAt(d, xz) : float.NaN;
                    if (float.IsNaN(level) && hollows) level = m_Source.HollowLakeAt(d, xz, heights[i]); // and a map laid out by side worn by water (#958)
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
