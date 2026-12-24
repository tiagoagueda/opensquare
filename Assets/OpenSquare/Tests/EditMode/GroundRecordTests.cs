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

            public int SpacingAt(int grid, int sx, int sz)
            {
                Detail.SamplePosition(grid, sx, sz, out float x, out float z);
                int coarsest = 0;
                foreach (float dx in new[] { -0.1f, 0.1f })
                foreach (float dz in new[] { -0.1f, 0.1f })
                {
                    int s = Detail.SpacingAt(x + dx, z + dz);
                    coarsest = Math.Max(coarsest, s == 0 ? TerrainDetail.CoarsestSpacing : s);
                }

                return coarsest;
            }

            public List<(int grid, int sx, int sz)> FineOver(IReadOnlyList<GroundSample> samples)
            {
                var found = new List<(int grid, int sx, int sz)>();
                Detail.Plan(0f, 0f, 64f, 64f, TerrainDetail.CoarsestSpacing, p => found.Add((p.Grid, p.Sx, p.Sz)));
                found.Sort((a, b) => a.grid != b.grid ? b.grid.CompareTo(a.grid) : a.sz != b.sz ? a.sz.CompareTo(b.sz) : a.sx.CompareTo(b.sx));
                return found;
            }

            /// <summary>Digs a flat trench <paramref name="depth"/> deep between x 20 and 40 as a corridor does: the map's samples in it, then the 1 m detail of the whole square.</summary>
            public GroundRecord Dig(float depth)
            {
                var record = new GroundRecord();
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
                    record.NoteFine(grid, sx, sz, before, after);
                    SetFine(grid, sx, sz, after);
                }

                Detail.Commit();
                record.NoteSpacings(this);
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
