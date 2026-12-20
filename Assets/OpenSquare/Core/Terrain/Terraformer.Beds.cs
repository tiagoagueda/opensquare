using System;
using System.Collections.Generic;
using Unity.Mathematics;
using ImportPhases = OpenSquare.Core.Roads.ImportPhases;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// Many road beds graded at once (#1238), for the last touch of an import's motorways: hundreds of beds that overlap
    /// and mostly find the ground right already. Graded one by one (<see cref="GradeRoadBed"/>) each worked out every detail
    /// sample within 45 m of it, nine in ten of which stayed as they were, and committed the map for itself.
    /// </summary>
    public static partial class Terraformer
    {
        /// <summary>A road's bed on the ground: its centre line at the road's height, half its width, and the roads beside it whose ground stays.</summary>
        public sealed class Bed
        {
            public float3[] Line;
            public float HalfWidth;
            public KeptBeds Keep;
        }

        /// <summary>Ground this close to where a bed wants it is right already, metres (#1238, <see cref="GradeBeds"/>).</summary>
        public const float BedTolerance = 0.02f;

        /// <summary>Half-metres between the samples that tell whether a cell's ground is right already.</summary>
        const int LookSpacing = TerrainDetail.TwoMetres;

        const int LooksPerSide = TerrainDetail.CellHalves / LookSpacing;

        /// <summary>An 8 m cell of the detail layer that beds may change.</summary>
        sealed class BedCell
        {
            public int X, Z;

            /// <summary>The beds, in order, and the pieces of each that can be the nearest to a point in the cell.</summary>
            public readonly List<(int Bed, List<int> Pieces)> Beds = new List<(int, List<int>)>();

            /// <summary>The ground in it now, and after the beds so far, lies between these.</summary>
            public float Low, High;

            /// <summary>Its 2 m squares, a bit each: those a kerb passes through, and those where one is off.</summary>
            public int Kerbs, Off;

            /// <summary>Its block of the detail layer (null where there is none), its minimum corner, and layers 0 + 1 at its corners, which lie in one cell of the map.</summary>
            public DetailBlock Block;
            public float2 Corner;
            public float4 Coarse;
            public bool InOne;

            /// <summary>The ground now at a point in it, as the map reads it.</summary>
            public float GroundAt(TerrainMap map, float2 p)
            {
                float2 off = p - Corner, g = off / TerrainDetail.Metres(TerrainDetail.CellHalves);
                if (!InOne || math.any(g < 0f) || math.any(g > 1f)) return map.HeightAt(p);
                float coarse = math.lerp(math.lerp(Coarse.x, Coarse.y, g.x), math.lerp(Coarse.z, Coarse.w, g.x), g.y);
                return Block == null ? coarse : coarse + Block.Sample(off.x + X * Side - Block.MinU, off.y + Z * Side - Block.MinV);
            }

            const float Side = TerrainDetail.CellHalves * 0.5f;

            /// <summary>The ground at the points looked at, row by row, and what the beds change of it.</summary>
            public readonly float[] Ground = new float[(LooksPerSide + 1) * (LooksPerSide + 1)], Change = new float[(LooksPerSide + 1) * (LooksPerSide + 1)];
        }

        /// <summary>
        /// Grades the ground under many beds as <see cref="GradeRoadBed"/> would one after the other, free of charge, and
        /// commits it once. Looks at the ground every 2 m and along the beds' kerbs first, and works out only the squares
        /// that are more than <see cref="BedTolerance"/> off; so the ground comes out within that of the one-by-one way but
        /// for the odd sliver. Returns whether any ground moved.
        /// </summary>
        public static bool GradeBeds(TerrainMap map, IReadOnlyList<Bed> beds)
        {
            int spacing = GradingSpacing(map);
            if (spacing == 0 || spacing % LookSpacing != 0)
            {
                bool any = false;
                foreach (Bed bed in beds) any |= GradeRoadBed(map, bed.Line, null, 0f, bed.HalfWidth, TerraformContext.ScenarioEditor, keep: bed.Keep).Applied;
                return any;
            }

            long clock = ImportPhases.Start();
            float flat = TerrainDetail.Metres(spacing) * 0.5f;
            List<(int i, int j, float change)> coarse = CoarseOfBeds(map, beds);
            List<BedCell> cells = CellsOfBeds(map, beds, flat);
            // The samples inside the cells, which are one block's alone, and those on their edges.
            var inner = new List<DetailTarget>();
            var targets = new List<DetailTarget>();
            foreach (BedCell cell in cells) WorkOut(map, beds, cell, spacing, flat, inner, targets);
            targets = TerrainDetail.CoarseFirst(targets, t => t.Grid);
            ImportPhases.Stop("grading: detail samples worked out", clock);
            if (coarse.Count == 0 && inner.Count == 0 && targets.Count == 0) return false;

            clock = ImportPhases.Start();
            float size = TerrainDetail.Metres(TerrainDetail.CellHalves) * 0.5f;
            float4 area = MoveUnderDetail(map, coarse, spacing);
            // Each cell to its own spacing before any sample is written, as ApplyDetail does; then the cells' insides, so that
            // a block refined for a sample on its edge is refined with its new samples in it.
            Refine(inner);
            Refine(targets);
            DetailBlock block = null;
            int cellX = int.MinValue, cellZ = int.MinValue;
            foreach (DetailTarget t in inner)
            {
                if (t.CellX != cellX || t.CellZ != cellZ)
                {
                    float2 at = CellCentre(map.Detail, cellX = t.CellX, cellZ = t.CellZ);
                    block = map.Detail.BlockAt(at.x, at.y);
                    area = Union(area, new float4(at - size, at + size));
                }

                int x = (t.Sx * t.Grid - block.X) / block.Spacing, z = (t.Sz * t.Grid - block.Z) / block.Spacing;
                block.Set(x, z, block[x, z] + t.Target - t.Before);
            }

            foreach (DetailTarget t in targets)
            {
                map.SetDetailHeight(t.Grid, t.Sx, t.Sz, t.Target);
                float2 p = map.DetailSamplePosition(t.Grid, t.Sx, t.Sz);
                area = Union(area, new float4(p, p));
            }

            map.CommitDeltas(area);
            ImportPhases.Stop("grading: ground written and committed", clock);
            return true;

            void Refine(List<DetailTarget> samples)
            {
                int x = int.MinValue, z = int.MinValue;
                foreach (DetailTarget t in samples)
                {
                    if (t.CellX == x && t.CellZ == z) continue;
                    float2 at = CellCentre(map.Detail, x = t.CellX, z = t.CellZ);
                    map.Detail.RefineAt(at.x, at.y, t.Spacing);
                }
            }
        }

        /// <summary>What the beds change of the map's own cells' corners, one bed after the other, as <see cref="Corridor"/> does.</summary>
        static List<(int i, int j, float change)> CoarseOfBeds(TerrainMap map, IReadOnlyList<Bed> beds)
        {
            MapDefinition d = map.Definition;
            var at = new Dictionary<long, int>();
            var changes = new List<(int i, int j, float change)>();
            foreach (Bed bed in beds)
            {
                float flat = bed.HalfWidth + d.CellSize * 0.5f, reach = flat + MaxEmbankmentWidth;
                BoxOf(bed.Line, reach, out float2 min, out float2 max);
                int2 lo = math.max((int2)math.floor((min - d.Min) / d.CellSize), 0);
                int2 hi = math.min((int2)math.ceil((max - d.Min) / d.CellSize), new int2(d.SamplesX - 1, d.SamplesZ - 1));
                for (int j = lo.y; j <= hi.y; j++)
                {
                    for (int i = lo.x; i <= hi.x; i++)
                    {
                        long key = CellKey(i, j);
                        bool known = at.TryGetValue(key, out int index);
                        float ground = map.Sample(0, i, j) + (known ? changes[index].change : 0f);
                        float graded = CorridorHeight(bed.Line, null, 0f, flat, reach, d.Min + new float2(i, j) * d.CellSize, ground, false, null, true, bed.Keep);
                        if (math.abs(graded - ground) < 0.01f) continue;
                        if (known)
                        {
                            changes[index] = (i, j, changes[index].change + graded - ground);
                        }
                        else
                        {
                            at[key] = changes.Count;
                            changes.Add((i, j, graded - ground));
                        }
                    }
                }
            }

            return changes;
        }

        /// <summary>The detail layer's cells the beds may change, by the bounds of <see cref="QuietCell"/>, with the stretches of kerb in them that are off.</summary>
        static List<BedCell> CellsOfBeds(TerrainMap map, IReadOnlyList<Bed> beds, float flat)
        {
            const float margin = 0.02f;
            MapDefinition d = map.Definition;
            TerrainDetail detail = map.Detail;
            float side = TerrainDetail.Metres(TerrainDetail.CellHalves);
            var corner = new float2(detail.MinX, detail.MinZ);
            int2 last = (int2)math.ceil(new float2(detail.Width, detail.Length) / side) - 1;
            var at = new Dictionary<long, BedCell>();
            var cells = new List<BedCell>();
            var away = new List<float>();
            for (int b = 0; b < beds.Count; b++)
            {
                float3[] line = beds[b].Line;
                float bedFlat = beds[b].HalfWidth + flat, reach = bedFlat + MaxEmbankmentWidth;
                BoxOf(line, reach, out float2 min, out float2 max);
                int2 lo = math.max((int2)math.floor((min - corner) / side), 0), hi = math.min((int2)math.floor((max - corner) / side), last);
                for (int z = lo.y; z <= hi.y; z++)
                {
                    for (int x = lo.x; x <= hi.x; x++)
                    {
                        float2 low = corner + new float2(x, z) * side, high = low + side;
                        float2 centre = (low + high) * 0.5f;
                        float closest = float.MaxValue;
                        away.Clear();
                        for (int k = 1; k < line.Length; k++)
                        {
                            float2 a = line[k - 1].xz, ab = line[k].xz - a;
                            float t = math.saturate(math.dot(centre - a, ab) / math.max(math.dot(ab, ab), 1e-6f));
                            float off = math.distance(centre, a + ab * t);
                            away.Add(off);
                            closest = math.min(closest, off);
                        }

                        float nearest = closest - side * 0.70711f - margin;
                        if (nearest > reach) continue;
                        float within = closest + side * 1.41422f + 2f * margin, roadLow = float.MaxValue, roadHigh = float.MinValue;
                        for (int k = 0; k < away.Count; k++)
                        {
                            if (away[k] > within) continue;
                            roadLow = math.min(roadLow, math.min(line[k].y, line[k + 1].y));
                            roadHigh = math.max(roadHigh, math.max(line[k].y, line[k + 1].y));
                        }

                        long key = CellKey(x, z);
                        if (!at.TryGetValue(key, out BedCell cell))
                        {
                            at[key] = cell = new BedCell { X = x, Z = z };
                            GroundRange(map, low, high, out cell.Low, out cell.High);
                        }

                        float slack = math.max(0f, nearest - bedFlat) * EmbankmentSlope;
                        if (cell.Low >= roadHigh - slack - BedTolerance && cell.High <= roadLow + slack + BedTolerance) continue;
                        var pieces = new List<int>();
                        for (int k = 0; k < away.Count; k++)
                        {
                            if (away[k] <= within) pieces.Add(k);
                        }

                        if (cell.Beds.Count == 0) cells.Add(cell);
                        cell.Beds.Add((b, pieces));
                        cell.Low = math.min(cell.Low, roadLow);
                        cell.High = math.max(cell.High, roadHigh);
                    }
                }
            }

            foreach (BedCell cell in cells) Look(map, beds, cell, flat);

            // A strip narrower than the 2 m looked at may be off where the rule changes: at the beds' own kerbs, and beside the roads they leave alone.
            var seen = new HashSet<KeptBeds.Strip>();
            foreach (Bed bed in beds)
            {
                for (int k = 1; k < bed.Line.Length; k++) LookAlong(bed.Line[k - 1].xz, bed.Line[k].xz, bed.HalfWidth);
                if (bed.Keep == null) continue;
                foreach (KeptBeds.Strip strip in bed.Keep.Strips)
                {
                    if (!seen.Add(strip)) continue;
                    for (int k = 1; k < strip.X.Length; k++)
                    {
                        LookAlong(new float2(strip.X[k - 1], strip.Z[k - 1]), new float2(strip.X[k], strip.Z[k]), strip.HalfWidth + KeptBeds.Margin + 0.1f);
                    }
                }
            }

            return cells;

            void LookAlong(float2 a, float2 b, float off)
            {
                float length = math.distance(a, b);
                if (length < 1e-3f) return;
                float2 across = new float2(b.y - a.y, a.x - b.x) / length;
                int steps = math.max(1, (int)math.ceil(length));
                for (int s = 0; s < steps; s++)
                {
                    for (int way = -1; way <= 1; way += 2)
                    {
                        float2 edge = math.lerp(a, b, (s + 0.5f) / steps) + across * (way * off);
                        if (math.any(edge <= d.Min) || math.any(edge >= d.Max)) continue;
                        if (!at.TryGetValue(KeyAt(edge), out BedCell cell) || cell.Beds.Count == 0) continue;
                        bool known = true;
                        for (int o = -1; o <= 1; o++)
                        {
                            float2 p = edge + across * o;
                            if (!at.TryGetValue(KeyAt(p), out BedCell beside)) continue;
                            int bit = Square(beside, p);
                            beside.Kerbs |= bit;
                            known &= (beside.Off & bit) != 0;
                        }

                        if (known || math.abs(Graded(map, beds, cell, flat, edge, out float before) - before) <= BedTolerance) continue;
                        for (int o = -1; o <= 1; o++)
                        {
                            float2 p = edge + across * o;
                            if (!at.TryGetValue(KeyAt(p), out BedCell beside)) continue;
                            beside.Off |= Square(beside, p);
                        }
                    }
                }
            }

            int Square(BedCell cell, float2 p)
            {
                int2 square = math.clamp((int2)math.floor((p - corner - new float2(cell.X, cell.Z) * side) / TerrainDetail.Metres(LookSpacing)), 0, LooksPerSide - 1);
                return 1 << (square.y * LooksPerSide + square.x);
            }

            long KeyAt(float2 p)
            {
                var c = (int2)math.floor((p - corner) / side);
                return CellKey(c.x, c.y);
            }
        }

        /// <summary>Bounds of the ground in a rectangle: layers 0 + 1 between the corners of the map's cells over it, and the detail's residuals.</summary>
        static void GroundRange(TerrainMap map, float2 low, float2 high, out float min, out float max)
        {
            MapDefinition d = map.Definition;
            var last = new int2(d.SamplesX - 1, d.SamplesZ - 1);
            int2 lo = math.clamp((int2)math.floor((low - d.Min) / d.CellSize), 0, last), hi = math.clamp((int2)math.ceil((high - d.Min) / d.CellSize), 0, last);
            min = float.MaxValue;
            max = float.MinValue;
            for (int j = lo.y; j <= hi.y; j++)
            {
                for (int i = lo.x; i <= hi.x; i++)
                {
                    float h = map.Sample(0, i, j);
                    min = math.min(min, h);
                    max = math.max(max, h);
                }
            }

            map.Detail.ResidualRangeIn(low.x, low.y, high.x, high.y, out float residualLow, out float residualHigh);
            min += residualLow;
            max += residualHigh;
        }

        /// <summary>The height the beds over a cell give a point in it, one after the other.</summary>
        static float Graded(TerrainMap map, IReadOnlyList<Bed> beds, BedCell cell, float flat, float2 p, out float before, int count = int.MaxValue)
        {
            float height = before = cell.GroundAt(map, p);
            for (int c = 0; c < cell.Beds.Count && c < count; c++)
            {
                (int b, List<int> pieces) = cell.Beds[c];
                Bed bed = beds[b];
                float bedFlat = bed.HalfWidth + flat;
                height = CorridorHeight(bed.Line, null, 0f, bedFlat, bedFlat + MaxEmbankmentWidth, p, height, false, pieces, true, bed.Keep);
            }

            return height;
        }

        /// <summary>Works out a cell's ground every <see cref="LookSpacing"/> and notes the squares between them that are off.</summary>
        static void Look(TerrainMap map, IReadOnlyList<Bed> beds, BedCell cell, float flat)
        {
            const int row = LooksPerSide + 1;
            MapDefinition d = map.Definition;
            float2 corner = cell.Corner = CellCentre(map.Detail, cell.X * TerrainDetail.CellHalves, cell.Z * TerrainDetail.CellHalves) - TerrainDetail.Metres(TerrainDetail.CellHalves) * 0.5f;
            float2 far = corner + TerrainDetail.Metres(TerrainDetail.CellHalves);
            float2 first = math.floor((corner - d.Min) / d.CellSize + 1e-3f), last = math.ceil((far - d.Min) / d.CellSize - 1e-3f);
            if (math.all(far <= d.Max) && math.all(last - first == 1f))
            {
                cell.InOne = true;
                cell.Block = map.Detail.BlockAt(corner.x + 0.25f, corner.y + 0.25f);
                cell.Coarse = new float4(map.CoarseHeightAt(corner), map.CoarseHeightAt(new float2(far.x, corner.y)), map.CoarseHeightAt(new float2(corner.x, far.y)), map.CoarseHeightAt(far));
            }

            for (int v = 0; v < row; v++)
            {
                for (int u = 0; u < row; u++)
                {
                    float2 p = new float2(map.Detail.MinX, map.Detail.MinZ) +
                               new float2(cell.X * LooksPerSide + u, cell.Z * LooksPerSide + v) * TerrainDetail.Metres(LookSpacing);
                    if (math.any(p > d.Max)) continue;
                    int k = v * row + u;
                    cell.Change[k] = Graded(map, beds, cell, flat, p, out cell.Ground[k]) - cell.Ground[k];
                }
            }

            for (int z = 0; z < LooksPerSide; z++)
            {
                for (int x = 0; x < LooksPerSide; x++)
                {
                    int k = z * row + x;
                    if (math.abs(cell.Change[k]) > BedTolerance || math.abs(cell.Change[k + 1]) > BedTolerance ||
                        math.abs(cell.Change[k + row]) > BedTolerance || math.abs(cell.Change[k + row + 1]) > BedTolerance) cell.Off |= 1 << (z * LooksPerSide + x);
                }
            }
        }

        /// <summary>Adds the samples of a cell that the beds move: those looked at, every <see cref="LookSpacing"/>, and all others of the squares that are off.</summary>
        static void WorkOut(TerrainMap map, IReadOnlyList<Bed> beds, BedCell cell, int spacing, float flat, List<DetailTarget> inner, List<DetailTarget> targets)
        {
            if (cell.Off == 0) return;
            const int size = TerrainDetail.CellHalves, row = LooksPerSide + 1;
            TerrainDetail detail = map.Detail;
            int lastX = (int)math.round(detail.Width * TerrainDetail.HalvesPerMetre), lastZ = (int)math.round(detail.Length * TerrainDetail.HalvesPerMetre);
            int hx = cell.X * size, hz = cell.Z * size;
            float2 centre = CellCentre(detail, hx, hz);
            int asked = spacing;
            DetailBlock block = detail.BlockAt(centre.x, centre.y);
            if (block != null) asked = math.min(asked, block.Spacing);
            if (asked > TerrainDetail.HalfMetre)
            {
                for (int c = 0; c < cell.Beds.Count; c++)
                {
                    // Beside the kerb as the beds before it leave the ground.
                    int b = cell.Beds[c].Bed, before = c;
                    if (!KerbCell(map, beds[b].Line, null, beds[b].HalfWidth, centre, TerrainDetail.Metres(size), p => Graded(map, beds, cell, flat, p, out _, before))) continue;
                    asked = TerrainDetail.HalfMetre;
                    break;
                }
            }

            for (int v = 0; v <= size; v += LookSpacing)
            {
                for (int u = 0; u <= size; u += LookSpacing)
                {
                    if (u % asked == 0 && v % asked == 0) Add(u, v, cell.Ground[v / LookSpacing * row + u / LookSpacing], cell.Change[v / LookSpacing * row + u / LookSpacing]);
                }
            }

            if (asked >= LookSpacing) return;
            float h00 = 0f, h10 = 0f, h01 = 0f, h11 = 0f;
            for (int z = 0; z < LooksPerSide; z++)
            {
                for (int x = 0; x < LooksPerSide; x++)
                {
                    if (!Off(x, z)) continue;
                    // The far edges are the next square's, but where that is left out.
                    int endU = (x + 1) * LookSpacing - (x + 1 < LooksPerSide && Off(x + 1, z) ? asked : 0);
                    int endV = (z + 1) * LookSpacing - (z + 1 < LooksPerSide && Off(x, z + 1) ? asked : 0);
                    bool plain = asked == TerrainDetail.HalfMetre && (cell.Kerbs & (1 << (z * LooksPerSide + x))) == 0 && Plain(x * LookSpacing, z * LookSpacing);
                    for (int v = z * LookSpacing; v <= endV; v += asked)
                    {
                        for (int u = x * LookSpacing; u <= endU; u += asked)
                        {
                            if (u % LookSpacing == 0 && v % LookSpacing == 0) continue;
                            float ground;
                            float change = plain ? Between(u - x * LookSpacing, v - z * LookSpacing) - (ground = Ground(u, v)) : Change(u, v, out ground);
                            Add(u, v, ground, change);
                        }
                    }
                }
            }

            bool Off(int x, int z) => (cell.Off & (1 << (z * LooksPerSide + x))) != 0;

            float Change(int u, int v, out float ground)
            {
                ground = 0f;
                if (hx + u > lastX || hz + v > lastZ) return 0f;
                return Graded(map, beds, cell, flat, new float2(detail.MinX + (hx + u) * 0.5f, detail.MinZ + (hz + v) * 0.5f), out ground) - ground;
            }

            float Ground(int u, int v) => cell.GroundAt(map, new float2(detail.MinX + (hx + u) * 0.5f, detail.MinZ + (hz + v) * 0.5f));

            // Whether the graded ground of a square runs straight between its corners: then most of its samples need no working out.
            bool Plain(int u, int v)
            {
                if (hx + u + LookSpacing > lastX || hz + v + LookSpacing > lastZ) return false;
                const int half = LookSpacing / 2;
                int c = v / LookSpacing * row + u / LookSpacing;
                h00 = cell.Ground[c] + cell.Change[c];
                h10 = cell.Ground[c + 1] + cell.Change[c + 1];
                h01 = cell.Ground[c + row] + cell.Change[c + row];
                h11 = cell.Ground[c + row + 1] + cell.Change[c + row + 1];
                return Straight(half, half) && Straight(half, 0) && Straight(0, half) && Straight(LookSpacing, half) && Straight(half, LookSpacing);

                bool Straight(int du, int dv) => math.abs(Change(u + du, v + dv, out float ground) + ground - Between(du, dv)) <= BedTolerance * 0.5f;
            }

            float Between(int du, int dv) => math.lerp(math.lerp(h00, h10, du / (float)LookSpacing), math.lerp(h01, h11, du / (float)LookSpacing), dv / (float)LookSpacing);

            void Add(int u, int v, float ground, float change)
            {
                bool edge = u % size == 0 || v % size == 0;
                if (!edge && !(math.abs(change) >= 0.001f)) return;   // on an edge it is written all the same: a coarser block beside may have moved it
                int grid = TerrainDetail.GridOf(hx + u, hz + v);
                (edge ? targets : inner).Add(new DetailTarget { Grid = grid, Sx = (hx + u) / grid, Sz = (hz + v) / grid, Spacing = asked, CellX = hx, CellZ = hz, Target = ground + change, Before = ground });
            }
        }

        /// <summary>Writes layer 1's changes with the ground above left where it was: the detail takes them back. Returns the area written.</summary>
        static float4 MoveUnderDetail(TerrainMap map, List<(int i, int j, float change)> changes, int spacing)
        {
            if (changes.Count == 0) return new float4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
            MapDefinition d = map.Definition;
            TerrainDetail detail = map.Detail;
            float side = TerrainDetail.Metres(TerrainDetail.CellHalves);
            var corner = new float2(detail.MinX, detail.MinZ);
            int2 last = (int2)math.ceil(new float2(detail.Width, detail.Length) / side) - 1;
            int2 lo = new int2(int.MaxValue), hi = new int2(int.MinValue);
            var known = new HashSet<long>();
            var refined = new List<float2>();
            foreach ((int i, int j, float _) in changes)
            {
                lo = math.min(lo, new int2(i, j));
                hi = math.max(hi, new int2(i, j));
                // Every cell of the map with this corner needs samples to take the change back with.
                float2 p = d.Min + new float2(i, j) * d.CellSize;
                int2 from = math.max((int2)math.floor((p - d.CellSize - corner) / side), 0), to = math.min((int2)math.ceil((p + d.CellSize - corner) / side) - 1, last);
                for (int z = from.y; z <= to.y; z++)
                {
                    for (int x = from.x; x <= to.x; x++)
                    {
                        if (!known.Add(CellKey(x, z))) continue;
                        float2 centre = corner + (new float2(x, z) + 0.5f) * side;
                        detail.RefineAt(centre.x, centre.y, spacing);
                        refined.Add(centre);
                    }
                }
            }

            lo -= 1;
            hi += 1;
            int width = hi.x - lo.x + 2;
            var moved = new float[width * (hi.y - lo.y + 2)];
            foreach ((int i, int j, float change) in changes)
            {
                moved[(j - lo.y) * width + i - lo.x] = change;
                map.SetDelta(i, j, map.Delta(i, j) + change);
            }

            detail.Shift(refined, (x, z) =>
            {
                // As TerrainMap reads between the corners.
                float2 g = (new float2(x, z) - d.Min) / d.CellSize - (float2)lo;
                if (!(g.x >= 0f && g.y >= 0f && g.x <= hi.x - lo.x && g.y <= hi.y - lo.y)) return 0f;
                int i = (int)g.x, j = (int)g.y, at = j * width + i;
                float a = moved[at], b = moved[at + 1], c = moved[at + width], e = moved[at + width + 1];
                return a == 0f && b == 0f && c == 0f && e == 0f ? 0f : -math.lerp(math.lerp(a, b, g.x - i), math.lerp(c, e, g.x - i), g.y - j);
            });
            return new float4(d.Min + (float2)lo * d.CellSize, d.Min + (float2)hi * d.CellSize);
        }

        static void BoxOf(float3[] line, float reach, out float2 min, out float2 max)
        {
            min = new float2(float.MaxValue);
            max = new float2(float.MinValue);
            foreach (float3 p in line)
            {
                min = math.min(min, p.xz);
                max = math.max(max, p.xz);
            }

            min -= reach;
            max += reach;
        }
    }
}
