using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Saving;

namespace OpenSquare.Core.Terrain
{
    /// <summary>Optional detail terrain behind the pure waterworks ground interface.</summary>
    public interface IWaterworksDetailGround : IPitGround
    {
        TerrainDetail Detail { get; }
    }

    public sealed partial class Waterworks
    {
        sealed class GroundPatch
        {
            public int Owner;
            public float MinX, MinZ, MaxX, MaxZ;
            public readonly List<(int x, int z, float before, float after)> Coarse = new List<(int, int, float, float)>();
            // Absolute heights, not residuals: undoing a coarse edit must not move
            // a later structure whose residuals were based on that coarse ground.
            // One record per detail block the works graded (issue #1084), on the block's own grid.
            public readonly List<(DetailBlock before, DetailBlock after, DetailBlock owned)> Tiles = new List<(DetailBlock, DetailBlock, DetailBlock)>();

            /// <summary>Whether this patch graded the ground at a point (half-metres from the map's corner).</summary>
            public bool Owns(int hx, int hz)
            {
                foreach (var t in Tiles)
                {
                    if (t.owned.Contains(hx, hz) && t.owned.Sample(hx * .5f - t.owned.MinU, hz * .5f - t.owned.MinV) >= .5f) return true;
                }
                return false;
            }
        }

        /// <summary>
        /// The spacing (half-metres) the ground's detail has now inside a graded block's square: the finest
        /// block there, or the record's own spacing where there is none any more.
        /// </summary>
        static int CurrentSpacing(TerrainDetail detail, DetailBlock record)
        {
            const float inside = .25f;
            float x0 = detail.MinX + record.MinU + inside, z0 = detail.MinZ + record.MinV + inside;
            int finest = detail.FinestSpacingIn(x0, z0, x0 + record.SizeMetres - 2 * inside, z0 + record.SizeMetres - 2 * inside);
            return finest > 0 ? Math.Min(finest, record.Spacing) : record.Spacing;
        }

        readonly List<GroundPatch> m_Grading = new List<GroundPatch>();
        IPitGround m_GradingGround;

        void GradeWall(int owner, WallPlan plan, IPitGround ground)
        {
            // Concrete flood walls need no earth embankment or terrain undo record.
            if (plan.Kind == WallKind.FloodWall) return;
            float reach = Math.Max(ground.CellSize, plan.EarthBandM);
            if (plan.Kind == WallKind.Levee) reach = WaterworksDesign.LeveeCrestWidthM * .5f + WaterworksDesign.LeveeSlope * plan.MaxHeightM;
            float[] distances = AlongDistances(plan.Xs, plan.Zs);
            Grade(owner, ground, plan.Xs, plan.Zs, reach, 0, 0, plan.Changes, (distance, along, left, before, x, z) =>
            {
                if (distance > reach) return float.NaN;
                float top = plan.Tops == null ? plan.TopY : Interp(plan.Tops, distances, along);
                float foot = plan.Feet == null ? plan.FootY : Interp(plan.Feet, distances, along);
                if (plan.Kind == WallKind.Levee)
                    return Math.Max(before, top - Math.Max(0, distance - WaterworksDesign.LeveeCrestWidthM * .5f) / WaterworksDesign.LeveeSlope);
                bool high = left == plan.HighSideLeft;
                if (plan.Kind == WallKind.Quay)
                    return high ? (distance <= ground.CellSize ? Math.Max(before, top) : float.NaN) : Math.Min(before, foot);
                return high ? top : foot;
            });
        }

        void GradeCanal(int owner, CanalPlan plan, IPitGround ground) => GradeCanal(owner, plan, ground, Canal(owner)?.Widths);

        void GradeCanal(int owner, CanalPlan plan, IPitGround ground, float[] oldWidths)
        {
            float half = Max(plan.Widths) * .5f;
            float oldHalf = oldWidths == null ? half : Max(oldWidths) * .5f;
            float[] distances = AlongDistances(plan.Xs, plan.Zs);
            Grade(owner, ground, plan.Xs, plan.Zs, Math.Max(half, oldHalf) + ground.CellSize * 2, Min(plan.Widths) * .5f, half, plan.Changes, (distance, along, left, before, x, z) =>
            {
                float width = Interp(plan.Widths, distances, along) * .5f;
                float depth = Interp(plan.Depths, distances, along);
                float level = plan.Pounds[PoundIndex(plan.Pounds, along)].Level;
                if (distance <= width) return Math.Min(before, level - depth);
                if (oldWidths != null && distance <= Interp(oldWidths, distances, along) * .5f)
                    return Math.Max(before, level + WaterworksDesign.FreeboardM);
                if (distance > width + ground.CellSize) return float.NaN;
                if (plan.BankWaterAt != null && !float.IsNaN(plan.BankWaterAt(
                    CellOf(ground.MinX, ground.CellSize, ground.SamplesX, x),
                    CellOf(ground.MinZ, ground.CellSize, ground.SamplesZ, z)))) return float.NaN;
                float bank = level + WaterworksDesign.FreeboardM;
                if (plan.Bank == CanalBank.Earth) bank -= (distance - width) / WaterworksDesign.LeveeSlope;
                return Math.Max(before, bank);
            });
        }

        static float[] AlongDistances(float[] xs, float[] zs)
        {
            var distances = new float[xs.Length];
            for (int i = 1; i < xs.Length; i++)
                distances[i] = distances[i - 1] + (float)Math.Sqrt((xs[i] - xs[i - 1]) * (double)(xs[i] - xs[i - 1]) + (zs[i] - zs[i - 1]) * (double)(zs[i] - zs[i - 1]));
            return distances;
        }

        static float CoarseAt(IPitGround g, float x, float z)
        {
            float gx = Math.Max(0, Math.Min(g.SamplesX - 1, (x - g.MinX) / g.CellSize));
            float gz = Math.Max(0, Math.Min(g.SamplesZ - 1, (z - g.MinZ) / g.CellSize));
            int i = Math.Min((int)gx, g.SamplesX - 2), j = Math.Min((int)gz, g.SamplesZ - 2);
            float fx = gx - i, fz = gz - j;
            float At(int a, int b) => g.OriginalY(a, b) + g.Delta(a, b);
            float low = At(i, j) * (1 - fx) + At(i + 1, j) * fx;
            float high = At(i, j + 1) * (1 - fx) + At(i + 1, j + 1) * fx;
            return low * (1 - fz) + high * fz;
        }

        void Grade(int owner, IPitGround ground, float[] xs, float[] zs, float reach, float faceMin, float faceMax,
            List<(int i, int j, float delta)> coarse, Func<float, float, bool, float, float, float, float> shape)
        {
            m_GradingGround = ground;
            var patch = new GroundPatch { Owner = owner, MinX = float.MaxValue, MinZ = float.MaxValue, MaxX = float.MinValue, MaxZ = float.MinValue };
            for (int i = 0; i < xs.Length; i++)
            {
                patch.MinX = Math.Min(patch.MinX, xs[i] - reach - ground.CellSize * 2);
                patch.MinZ = Math.Min(patch.MinZ, zs[i] - reach - ground.CellSize * 2);
                patch.MaxX = Math.Max(patch.MaxX, xs[i] + reach + ground.CellSize * 2);
                patch.MaxZ = Math.Max(patch.MaxZ, zs[i] + reach + ground.CellSize * 2);
            }
            foreach (var c in coarse) patch.Coarse.Add((c.i, c.j, ground.Delta(c.i, c.j), c.delta));
            TerrainDetail detail = (ground as IWaterworksDetailGround)?.Detail;
            var targets = new List<(int spacing, int x, int z, float height)>();
            if (detail != null && detail.Allows(TerrainDetail.OneMetre))
            {
                // Each 8 m cell near the works at a spacing for how near its face is (issue #1083: 0.5 m at
                // a quay's or wall's edge), refined first; then every block that holds one is graded whole.
                // This avoids holes where fine and coarse bands share a block.
                float size = TerrainDetail.Metres(TerrainDetail.CellHalves);
                int lastX = (int)Math.Ceiling(detail.Width / size) - 1, lastZ = (int)Math.Ceiling(detail.Length / size) - 1;
                int x0 = Math.Max(0, (int)Math.Floor((patch.MinX - detail.MinX) / size) - 1);
                int z0 = Math.Max(0, (int)Math.Floor((patch.MinZ - detail.MinZ) / size) - 1);
                int x1 = Math.Min(lastX, (int)Math.Floor((patch.MaxX - detail.MinX) / size) + 1);
                int z1 = Math.Min(lastZ, (int)Math.Floor((patch.MaxZ - detail.MinZ) / size) + 1);
                var centres = new List<(float x, float z)>();
                // Only the cells near the line, not every one of its box: a long slanted line's box is most of a map (issue #1810).
                foreach (LineCell near in WorksLine.CellsNear(lastX + 1, lastZ + 1, detail.MinX + .5f * size, detail.MinZ + .5f * size, size, xs, zs,
                             reach + ground.CellSize * 2 + size))
                {
                    int cx = near.I, cz = near.J;
                    if (cx < x0 || cx > x1 || cz < z0 || cz > z1) continue;
                    float x = detail.MinX + (cx + .5f) * size, z = detail.MinZ + (cz + .5f) * size;
                    WorksLine.Nearest(xs, zs, x, z, out float distance, out _, out _);
                    // Any width along a varying canal may put a bank in this cell.
                    float faceDistance = Math.Max(faceMin - distance, distance - faceMax);
                    float nearest = Math.Max(0, faceDistance - size * .707107f);
                    if (distance - size * .707107f > reach + ground.CellSize * 2) continue;
                    int spacing = detail.SpacingFor(nearest <= FaceBandM ? .5f : nearest <= 4 ? 1 : nearest <= 12 ? 2 : 4);
                    detail.RefineAt(x, z, spacing);
                    centres.Add((x, z));
                }
                // Where a graded block meets a coarser one, refine that one along the edge first, so writing the
                // finer block's edge never refines a block after its record is taken (the records stay its grid).
                List<DetailBlock> blocks = BlocksOver(detail, centres);
                for (int pass = 0; pass < 8; pass++)
                {
                    bool refined = false;
                    foreach (DetailBlock block in blocks) refined |= RefineAcross(detail, block);
                    if (!refined) break;
                    blocks = BlocksOver(detail, centres);
                }
                foreach (DetailBlock block in blocks)
                {
                    int spacing = block.Spacing, n = block.SamplesPerSide;
                    var original = new DetailBlock(block.X, block.Z, block.Size, spacing);
                    var graded = new DetailBlock(block.X, block.Z, block.Size, spacing);
                    var owned = new DetailBlock(block.X, block.Z, block.Size, spacing);
                    for (int j = 0; j < n; j++)
                    for (int i = 0; i < n; i++)
                    {
                        int sx = block.X / spacing + i, sz = block.Z / spacing + j;
                        detail.SamplePosition(spacing, sx, sz, out float x, out float z);
                        float before = CoarseAt(ground, x, z) + detail.ResidualAt(x, z);
                        WorksLine.Nearest(xs, zs, x, z, out float distance, out float along, out bool left);
                        float requested = shape(distance, along, left, before, x, z);
                        float after = float.IsNaN(requested) ? before : requested;
                        original.Set(i, j, before);
                        graded.Set(i, j, after);
                        owned.Set(i, j, float.IsNaN(requested) ? 0 : 1);
                        targets.Add((spacing, sx, sz, after));
                    }
                    patch.Tiles.Add((original, graded, owned));
                }
            }
            // Commit once, after both layers, so water and the renderer never see an intermediate slope.
            foreach (var c in coarse) ground.SetDelta(c.i, c.j, c.delta);
            foreach (var t in CoarseFirst(targets))
            {
                detail.SamplePosition(t.spacing, t.x, t.z, out float x, out float z);
                detail.SetResidual(t.spacing, t.x, t.z, t.height - CoarseAt(ground, x, z));
            }
            m_Grading.Add(patch);
            ground.Commit(patch.MinX, patch.MinZ, patch.MaxX, patch.MaxZ);
        }

        // Openings cut through the earth bank as well as removing the water crest.
        // Intact elevations stay in the patch for repairs and eventual removal.
        void UpdateLeveeOpening(WaterWall wall)
        {
            if (wall.Kind != WallKind.Levee || !(m_GradingGround is IWaterworksDetailGround ground)) return;
            var targets = new List<(int spacing, int x, int z, float height)>();
            for (int k = 0; k < m_Grading.Count; k++)
            {
                var patch = m_Grading[k];
                if (patch.Owner != wall.Id) continue;
                foreach (var pair in patch.Tiles)
                {
                    DetailBlock record = pair.after;
                    int spacing = CurrentSpacing(ground.Detail, record);
                    int n = DetailBlock.SamplesFor(record.Size, spacing);
                    for (int j = 0; j < n; j++)
                    for (int i = 0; i < n; i++)
                    {
                        float u = i * spacing * .5f, v = j * spacing * .5f;
                        if (pair.owned.Sample(u, v) < .5f) continue;
                        int hx = record.X + i * spacing, hz = record.Z + j * spacing;
                        bool newer = false;
                        for (int later = k + 1; later < m_Grading.Count && !newer; later++)
                            newer = m_Grading[later].Owns(hx, hz);
                        if (newer) continue;
                        int sx = hx / spacing, sz = hz / spacing;
                        ground.Detail.SamplePosition(spacing, sx, sz, out float x, out float z);
                        WorksLine.Nearest(wall.Xs, wall.Zs, x, z, out _, out float along, out _);
                        float original = pair.before.Sample(u, v), intact = pair.after.Sample(u, v);
                        float target = Open(wall, along, ground.CellSize) ? original : intact;
                        float current = CoarseAt(ground, x, z) + ground.Detail.ResidualAt(x, z);
                        if (Math.Abs(current - target) < .0001f) continue;
                        if (Math.Abs(current - original) >= .0001f && Math.Abs(current - intact) >= .0001f) continue;
                        targets.Add((spacing, sx, sz, target));
                    }
                }
                foreach (var t in CoarseFirst(targets))
                {
                    ground.Detail.SamplePosition(t.spacing, t.x, t.z, out float x, out float z);
                    ground.Detail.SetResidual(t.spacing, t.x, t.z, t.height - CoarseAt(ground, x, z));
                }
                if (targets.Count > 0) ground.Commit(patch.MinX, patch.MinZ, patch.MaxX, patch.MaxZ);
                targets.Clear();
            }
        }

        /// <param name="forecast">Only to know what moves (<see cref="MovesOfRemoval"/>, on a <see cref="TrialGround"/>): the records stay as they are.</param>
        void RestoreGrading(int owner, IPitGround ground, bool forecast = false)
        {
            if (ground == null) return; // Legacy callers leave their earthworks in place.
            TerrainDetail detail = (ground as IWaterworksDetailGround)?.Detail;
            for (int k = m_Grading.Count - 1; k >= 0; k--)
            {
                GroundPatch patch = m_Grading[k];
                if (patch.Owner != owner) continue;
                var targets = new List<(int spacing, int x, int z, float height)>();
                if (detail != null)
                foreach (var pair in patch.Tiles)
                {
                    DetailBlock record = pair.after;
                    int spacing = CurrentSpacing(detail, record);
                    int n = DetailBlock.SamplesFor(record.Size, spacing);
                    for (int j = 0; j < n; j++)
                    for (int i = 0; i < n; i++)
                    {
                        int hx = record.X + i * spacing, hz = record.Z + j * spacing;
                        int sx = hx / spacing, sz = hz / spacing;
                        detail.SamplePosition(spacing, sx, sz, out float x, out float z);
                        float height = CoarseAt(ground, x, z) + detail.ResidualAt(x, z);
                        float u = i * spacing * .5f, v = j * spacing * .5f;
                        if (pair.owned.Sample(u, v) >= .5f)
                        {
                            float before = pair.before.Sample(u, v), after = pair.after.Sample(u, v);
                            bool dependant = false;
                            for (int later = k + 1; later < m_Grading.Count; later++)
                            {
                                if (m_Grading[later].Owner == owner) continue; // gone already
                                // Transfer the original surface through the undo chain, including
                                // an identical later wall which did not need to move the ground:
                                // into every record of the next patch that holds the point (blocks share edges).
                                foreach (var nextPair in m_Grading[later].Tiles)
                                {
                                    if (!nextPair.owned.Contains(hx, hz) || nextPair.owned.Sample(hx * .5f - nextPair.owned.MinU, hz * .5f - nextPair.owned.MinV) < .5f) continue;
                                    dependant = true;
                                    if (forecast) continue;
                                    nextPair.before.Refine(spacing);
                                    int ni = (hx - nextPair.before.X) / nextPair.before.Spacing, nj = (hz - nextPair.before.Z) / nextPair.before.Spacing;
                                    if (Math.Abs(nextPair.before[ni, nj] - after) < .0001f)
                                        nextPair.before.Set(ni, nj, before);
                                }
                                if (dependant) break;
                            }
                            if (!dependant && Math.Abs(height - after) < .0001f) height = before;
                        }
                        targets.Add((spacing, sx, sz, height));
                    }
                }
                foreach (var c in patch.Coarse)
                {
                    bool dependant = false;
                    for (int later = k + 1; later < m_Grading.Count; later++)
                    {
                        var next = m_Grading[later];
                        if (next.Owner == owner) continue;
                        int at = next.Coarse.FindIndex(v => v.x == c.x && v.z == c.z);
                        if (at < 0) continue;
                        var sample = next.Coarse[at];
                        if (!forecast && Math.Abs(sample.before - c.after) < .0001f)
                            next.Coarse[at] = (sample.x, sample.z, c.before, sample.after);
                        dependant = true;
                        break;
                    }
                    if (!dependant && Math.Abs(ground.Delta(c.x, c.z) - c.after) < .0001f)
                        ground.SetDelta(c.x, c.z, c.before);
                }
                // Preserve absolute elevations of later work and player edits while
                // rebasing their residuals onto the restored coarse terrain.
                foreach (var t in CoarseFirst(targets))
                {
                    detail.SamplePosition(t.spacing, t.x, t.z, out float x, out float z);
                    float residual = t.height - CoarseAt(ground, x, z);
                    if (Math.Abs(residual) < .00001f) residual = 0;
                    detail.SetResidual(t.spacing, t.x, t.z, residual);
                }
                if (!forecast) m_Grading.RemoveAt(k);
                ground.Commit(patch.MinX, patch.MinZ, patch.MaxX, patch.MaxZ);
            }
        }

        void WriteGrading(BinaryWriter writer)
        {
            writer.Write(m_Grading.Count);
            foreach (GroundPatch p in m_Grading)
            {
                writer.Write(p.Owner); writer.Write(p.MinX); writer.Write(p.MinZ); writer.Write(p.MaxX); writer.Write(p.MaxZ);
                writer.Write(p.Coarse.Count);
                foreach (var c in p.Coarse) { writer.Write(c.x); writer.Write(c.z); writer.Write(c.before); writer.Write(c.after); }
                writer.Write(p.Tiles.Count);
                foreach (var pair in p.Tiles) { WriteTile(writer, pair.before); WriteTile(writer, pair.after); WriteTile(writer, pair.owned); }
            }
        }

        /// <summary>The blocks holding the cells (their centres), each once, in the cells' order.</summary>
        static List<DetailBlock> BlocksOver(TerrainDetail detail, List<(float x, float z)> centres)
        {
            var blocks = new List<DetailBlock>();
            var seen = new HashSet<DetailBlock>(); // membership only: the order is the cells'
            foreach ((float x, float z) in centres)
            {
                DetailBlock block = detail.BlockAt(x, z);
                if (seen.Add(block)) blocks.Add(block);
            }
            return blocks;
        }

        /// <summary>
        /// Refines each block beside <paramref name="block"/> that is coarser than it, where a sample on their
        /// shared edge is not on the coarser one's grid. Returns whether anything was refined.
        /// </summary>
        static bool RefineAcross(TerrainDetail detail, DetailBlock block)
        {
            bool refined = false;
            int s = block.Spacing;
            for (int t = s; t < block.Size; t += s)
            {
                foreach ((int hx, int hz, float ox, float oz) in new[]
                {
                    (block.X, block.Z + t, -.25f, 0f), (block.X + block.Size, block.Z + t, .25f, 0f),
                    (block.X + t, block.Z, 0f, -.25f), (block.X + t, block.Z + block.Size, 0f, .25f),
                })
                {
                    float x = detail.MinX + (hx + ox) * .5f, z = detail.MinZ + (hz + oz) * .5f;
                    if (x < detail.MinX || z < detail.MinZ || x > detail.MinX + detail.Width || z > detail.MinZ + detail.Length) continue;
                    DetailBlock beside = detail.BlockAt(x, z);
                    if (beside == null || beside.Spacing <= s || ((hx - beside.X) % beside.Spacing == 0 && (hz - beside.Z) % beside.Spacing == 0)) continue;
                    detail.RefineAt(x, z, s);
                    refined = true;
                }
            }
            return refined;
        }

        /// <summary>Half the width of the band along a quay's, wall's or bank's face graded at 0.5 m (issue #1083), metres.</summary>
        const float FaceBandM = 1f;

        /// <summary>Detail writes with the coarsest grid first (issue #1084), each moved onto the coarsest grid that holds it.</summary>
        static List<(int spacing, int x, int z, float height)> CoarseFirst(List<(int spacing, int x, int z, float height)> targets)
        {
            var onGrid = new List<(int spacing, int x, int z, float height)>(targets.Count);
            foreach (var t in targets)
            {
                int hx = t.x * t.spacing, hz = t.z * t.spacing, grid = TerrainDetail.GridOf(hx, hz);
                onGrid.Add((grid, hx / grid, hz / grid, t.height));
            }
            return TerrainDetail.CoarseFirst(onGrid, t => t.spacing);
        }

        /// <summary>Version 10 (issue #1084): a graded block's corner and side in half-metres and its spacing in half-metres. Before: a 64 m tile and metres.</summary>
        const int BlockRecordsVersion = 10;

        static void WriteTile(BinaryWriter writer, DetailBlock block)
        {
            writer.Write(block != null);
            if (block == null) return;
            writer.Write(block.X); writer.Write(block.Z); writer.Write(block.Size); writer.Write(block.Spacing);
            foreach (float residual in block.Residuals) writer.Write(residual);
        }

        static DetailBlock ReadTile(BinaryReader reader, int version)
        {
            if (!reader.ReadBoolean()) return null;
            int x, z, size, spacing;
            if (version < BlockRecordsVersion)
            {
                int tx = reader.ReadInt32(), tz = reader.ReadInt32(), metres = reader.ReadInt32();
                if (tx < 0 || tz < 0 || tx > int.MaxValue / TerrainDetail.TileHalves || tz > int.MaxValue / TerrainDetail.TileHalves || (metres != 1 && metres != 2 && metres != 4))
                    throw new InvalidDataException("Invalid waterworks detail tile");
                x = tx * TerrainDetail.TileHalves; z = tz * TerrainDetail.TileHalves; size = TerrainDetail.TileHalves; spacing = metres * TerrainDetail.HalvesPerMetre;
            }
            else
            {
                x = reader.ReadInt32(); z = reader.ReadInt32(); size = reader.ReadInt32(); spacing = reader.ReadInt32();
                if ((size != 16 && size != 32 && size != 64 && size != 128) || x < 0 || z < 0 || x % size != 0 || z % size != 0 || !TerrainDetail.IsSpacing(spacing))
                    throw new InvalidDataException("Invalid waterworks detail block");
            }
            int n = DetailBlock.SamplesFor(size, spacing);
            BoundedRead.Check(reader, (long)n * n, 4, what: "a waterworks detail block");
            var values = new float[n * n];
            for (int i = 0; i < values.Length; i++) values[i] = reader.ReadSingle();
            return new DetailBlock(x, z, size, spacing, values);
        }

        void ReadGrading(BinaryReader reader, int version)
        {
            m_Grading.Clear();
            if (version < 4) return;
            int count = BoundedRead.Count(reader, 28, what: "waterworks ground patches");
            for (int k = 0; k < count; k++)
            {
                var p = new GroundPatch { Owner = reader.ReadInt32(), MinX = reader.ReadSingle(), MinZ = reader.ReadSingle(), MaxX = reader.ReadSingle(), MaxZ = reader.ReadSingle() };
                int coarse = BoundedRead.Count(reader, 16, what: "waterworks coarse samples");
                for (int i = 0; i < coarse; i++) p.Coarse.Add((reader.ReadInt32(), reader.ReadInt32(), reader.ReadSingle(), reader.ReadSingle()));
                // The smallest record is an 8 m block at 4 m (3 by 3 samples); before version 10, a 64 m tile at 4 m.
                int tiles = BoundedRead.Count(reader, version < BlockRecordsVersion ? 3 * (13 + 4 * 17 * 17) : 3 * (17 + 4 * 3 * 3), what: "waterworks detail backups");
                for (int i = 0; i < tiles; i++)
                {
                    DetailBlock before = ReadTile(reader, version), after = ReadTile(reader, version), owned = ReadTile(reader, version);
                    if (before == null || after == null || owned == null || before.X != after.X || before.Z != after.Z || owned.X != after.X || owned.Z != after.Z
                        || before.Size != after.Size || owned.Size != after.Size)
                        throw new InvalidDataException("Invalid waterworks detail backup");
                    p.Tiles.Add((before, after, owned));
                }
                m_Grading.Add(p);
            }
        }
    }
}
