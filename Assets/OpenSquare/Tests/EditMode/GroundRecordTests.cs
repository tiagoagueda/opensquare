using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>The ground a grading changed, put back sample by sample (#1536).</summary>
    public class GroundRecordTests
    {
        /// <summary>A 64 m square of ground on 16 m cells, with the detail layer over it.</summary>
        sealed class Ground : IRecordedGround
        {
            const float Cell = 16f;
            const int Side = 5;
            readonly float[] m_Coarse = new float[Side * Side];
            public readonly TerrainDetail Detail = new TerrainDetail(0f, 0f, 64f, 64f, Cell);

            public float CoarseAt(int i, int j) => m_Coarse[j * Side + i];
            public void SetCoarse(int i, int j, float delta) => m_Coarse[j * Side + i] = delta;

            float Coarse(float x, float z)
            {
                int i = Math.Min((int)(x / Cell), Side - 2), j = Math.Min((int)(z / Cell), Side - 2);
                float u = x / Cell - i, v = z / Cell - j;
                return (CoarseAt(i, j) * (1 - u) + CoarseAt(i + 1, j) * u) * (1 - v) + (CoarseAt(i, j + 1) * (1 - u) + CoarseAt(i + 1, j + 1) * u) * v;
            }

            public float Height(float x, float z) => Coarse(x, z) + Detail.ResidualAt(x, z);

            public float FineAt(int grid, int sx, int sz)
            {
                Detail.SamplePosition(grid, sx, sz, out float x, out float z);
                return Height(x, z);
            }

            public void SetFine(int grid, int sx, int sz, float height)
            {
                Detail.SamplePosition(grid, sx, sz, out float x, out float z);
                Detail.SetResidual(grid, sx, sz, height - Coarse(x, z));
            }

            public bool Follows(int grid, int sx, int sz)
            {
                Detail.SamplePosition(grid, sx, sz, out float x, out float z);
                foreach (float dx in new[] { -0.1f, 0.1f })
                foreach (float dz in new[] { -0.1f, 0.1f })
                {
                    if (Detail.SpacingAt(x + dx, z + dz) > grid) return true;
                }

                return false;
            }

            public int CellSpacing(int hx, int hz)
            {
                int s = Detail.SpacingAt(hx * 0.5f + 4f, hz * 0.5f + 4f);
                return s == 0 ? TerrainDetail.CoarsestSpacing : s;
            }

            public void SetCellSpacing(int hx, int hz, int spacing) => Detail.SetCellSpacing(hx, hz, spacing);

            public List<(int grid, int sx, int sz)> FineOver(IReadOnlyList<GroundSample> samples)
            {
                var found = new List<(int grid, int sx, int sz)>();
                Detail.Plan(0f, 0f, 64f, 64f, TerrainDetail.CoarsestSpacing, p =>
                {
                    Detail.SamplePosition(p.Grid, p.Sx, p.Sz, out float x, out float z);
                    if (Detail.SpacingAt(x, z) != 0) found.Add((p.Grid, p.Sx, p.Sz));   // as the map: none where there is no detail
                });
                found.Sort((a, b) => a.grid != b.grid ? b.grid.CompareTo(a.grid) : a.sz != b.sz ? a.sz.CompareTo(b.sz) : a.sx.CompareTo(b.sx));
                return found;
            }

            /// <summary>Digs a flat trench <paramref name="depth"/> deep between x 20 and 40 as a corridor does: the map's samples in it, then the 1 m detail of the whole square.</summary>
            public GroundRecord Dig(float depth)
            {
                var record = new GroundRecord();
                record.Look(this, 0, 0, 128, 128);
                var fine = new List<(int grid, int sx, int sz, float before, float after)>();
                Detail.Plan(0f, 0f, 64f, 64f, TerrainDetail.OneMetre, p =>
                {
                    Detail.SamplePosition(p.Grid, p.Sx, p.Sz, out float x, out float z);
                    float before = Height(x, z);
                    fine.Add((p.Grid, p.Sx, p.Sz, before, x >= 20f && x <= 40f ? before - depth : before));
                });
                fine.Sort((a, b) => b.grid.CompareTo(a.grid));
                for (int j = 0; j < Side; j++)
                {
                    record.NoteCoarse(2, j, CoarseAt(2, j), CoarseAt(2, j) - depth);
                    SetCoarse(2, j, CoarseAt(2, j) - depth);
                }

                foreach ((int grid, int sx, int sz, float before, float after) in fine)
                {
                    SetFine(grid, sx, sz, after);
                }

                Detail.Commit();
                record.NoteCells(this);
                return record;
            }

            public float[] Heights()
            {
                var all = new List<float>();
                for (float z = 0f; z <= 64f; z += 1f)
                for (float x = 0f; x <= 64f; x += 1f) all.Add(Height(x, z));
                return all.ToArray();
            }
        }

        static void Same(float[] got, float[] want)
        {
            for (int i = 0; i < want.Length; i++) Assert.That(got[i], Is.EqualTo(want[i]).Within(1e-3f), $"at {i % 65}, {i / 65}");
        }

        [Test]
        public void TheGroundGoesBackAsItWas()
        {
            var ground = new Ground();
            ground.SetCoarse(1, 1, 3f);
            ground.SetFine(TerrainDetail.TwoMetres, 14, 9, 5f);   // ground worked before, inside what is dug
            ground.Detail.Commit();
            float[] before = ground.Heights();
            GroundRecord record = ground.Dig(6f);
            Assert.That(ground.Height(30f, 30f), Is.EqualTo(before[30 * 65 + 30] - 6f).Within(1e-3f));
            Assert.That(record.PutBack(ground), Is.True);
            Same(ground.Heights(), before);
            Assert.That(ground.CoarseAt(2, 2), Is.EqualTo(0f), "exactly: the map's own ground is not marked as changed");
        }

        [Test]
        public void GroundDugFlatBesideFinerWorkGoesBackBetweenItsSamplesToo()
        {
            // As behind a track (#1536): half-metre detail in some cells, coarser beside it, all of it dug level.
            var ground = new Ground();
            for (int z = 0; z <= 128; z++)
            for (int x = 48; x <= 64; x++) ground.SetFine(TerrainDetail.HalfMetre, x, z, 0.3f * ((x + z) % 3) + x * 0.05f);
            for (int z = 0; z <= 32; z++)
            for (int x = 17; x <= 32; x++) ground.SetFine(TerrainDetail.TwoMetres, x, z, 3f + z % 2);
            ground.Detail.Commit();
            float[] before = Fine(ground);

            var record = new GroundRecord();
            record.Look(ground, 0, 0, 128, 128);
            for (int z = 0; z <= 128; z++)
            for (int x = 40; x <= 96; x++) ground.SetFine(TerrainDetail.HalfMetre, x, z, 0f);
            ground.Detail.Commit();
            record.NoteCells(ground);
            Assert.That(ground.CellSpacing(48, 48), Is.EqualTo(TerrainDetail.CoarsestSpacing), "dug level: merged");

            Assert.That(record.PutBack(ground), Is.True);
            ground.Detail.Commit();
            float[] after = Fine(ground);
            for (int i = 0; i < before.Length; i++) Assert.That(after[i], Is.EqualTo(before[i]).Within(1e-3f), $"at {i % 257 * 0.25f}, {i / 257 * 0.25f}");

            static float[] Fine(Ground g)
            {
                var all = new float[257 * 257];
                for (int i = 0; i < all.Length; i++) all[i] = g.Height(i % 257 * 0.25f, i / 257 * 0.25f);
                return all;
            }
        }

        [Test]
        public void AMoundDugExactlyLevelComesBackThoughItsDetailWasDropped()
        {
            var ground = new Ground();
            for (int z = 4; z <= 12; z++)
            for (int x = 4; x <= 12; x++) ground.SetFine(TerrainDetail.FourMetres, x, z, 5f);
            ground.Detail.Commit();
            float[] before = ground.Heights();
            var record = new GroundRecord();
            record.Look(ground, 0, 0, 128, 128);
            for (int z = 4; z <= 12; z++)
            for (int x = 4; x <= 12; x++) ground.SetFine(TerrainDetail.FourMetres, x, z, 0f);
            ground.Detail.Commit();
            Assert.That(ground.Detail.TileCount, Is.EqualTo(0), "level: no detail left");
            record.NoteCells(ground);
            Assert.That(record.PutBack(ground), Is.True);
            Same(ground.Heights(), before);
        }

        [Test]
        public void ADigUndoneOnTopLeavesTheFirstOneToGoBack()
        {
            // The newer dig works a cell finer; its undo puts the ground back, and the cell as coarse as it was.
            var ground = new Ground();
            ground.SetCoarse(3, 1, 4f);
            float[] before = ground.Heights();
            GroundRecord first = ground.Dig(4f);
            float[] between = ground.Heights();
            var second = new GroundRecord();
            second.Look(ground, 0, 0, 128, 128);
            for (int x = 49; x < 64; x++) ground.SetFine(TerrainDetail.HalfMetre, x, 57, -9f);
            ground.Detail.Commit();
            second.NoteCells(ground);
            second.PutBack(ground);
            Same(ground.Heights(), between);
            Assert.That(ground.CellSpacing(48, 48), Is.EqualTo(TerrainDetail.OneMetre));
            ground.Detail.SetCellSpacing(48, 48, TerrainDetail.HalfMetre);   // finer again without moving: nobody's work
            first.PutBack(ground);
            Same(ground.Heights(), before);
        }

        [Test]
        public void TwoDigsGoBackTheNewestFirst()
        {
            var ground = new Ground();
            float[] before = ground.Heights();
            GroundRecord first = ground.Dig(4f);
            float[] between = ground.Heights();
            GroundRecord second = ground.Dig(2f);
            second.PutBack(ground);
            Same(ground.Heights(), between);
            first.PutBack(ground);
            Same(ground.Heights(), before);
        }

        [Test]
        public void GroundMovedSinceStaysAsItIs()
        {
            var ground = new Ground();
            GroundRecord record = ground.Dig(6f);
            ground.SetFine(TerrainDetail.OneMetre, 30, 30, 2f);   // somebody's mound in the trench
            record.PutBack(ground);
            Assert.That(ground.Height(30f, 30f), Is.EqualTo(2f).Within(1e-3f), "the mound stays");
            Assert.That(ground.Height(32f, 32f), Is.EqualTo(0f).Within(1e-3f), "the ground round it goes back");
        }

        [Test]
        public void GroundWorkedFinerSinceKeepsItsHeightsWithoutSpikes()
        {
            var ground = new Ground();
            GroundRecord record = ground.Dig(6f);
            ground.SetFine(TerrainDetail.HalfMetre, 57, 57, -5f);   // at 28.5 m: its block goes to half a metre
            ground.Detail.Commit();
            record.PutBack(ground);
            Assert.That(ground.Height(28.5f, 28.5f), Is.EqualTo(-5f).Within(1e-3f));
            Assert.That(ground.Height(27f, 27f), Is.EqualTo(-6f).Within(1e-3f), "the rest of its block stays with it");
            Assert.That(ground.Height(27.5f, 27.5f), Is.EqualTo(-6f).Within(1e-3f), "the samples between too");
            Assert.That(ground.Height(36f, 50f), Is.EqualTo(0f).Within(1e-3f), "elsewhere the ground goes back");
        }

        [Test]
        public void NothingRecordedPutsNothingBack() => Assert.That(new GroundRecord().PutBack(new Ground()), Is.False);
    }
}
