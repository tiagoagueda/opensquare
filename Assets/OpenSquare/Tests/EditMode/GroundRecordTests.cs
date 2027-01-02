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

            /// <summary>
            /// Cuts the ground down to <paramref name="level"/> over a rectangle and to a 1:1.5 slope beyond, never raising it,
            /// as a platform's cutting does: the map's samples, then the detail at <paramref name="spacing"/>, each cell at its own finer one.
            /// </summary>
            public GroundRecord Cut(float level, float x0, float z0, float x1, float z1, int spacing = TerrainDetail.OneMetre)
            {
                float To(float x, float z, float now)
                {
                    float dx = Math.Max(Math.Max(x0 - x, x - x1), 0f), dz = Math.Max(Math.Max(z0 - z, z - z1), 0f);
                    return Math.Min(now, level + (float)Math.Sqrt(dx * dx + dz * dz) / 1.5f);
                }

                var record = new GroundRecord();
                record.Look(this, 0, 0, 128, 128);
                var fine = new List<(DetailPoint at, float before, float after)>();
                Detail.Plan(0f, 0f, 64f, 64f, spacing, p =>
                {
                    Detail.SamplePosition(p.Grid, p.Sx, p.Sz, out float x, out float z);
                    fine.Add((p, Height(x, z), To(x, z, Height(x, z))));
                });
                fine.Sort((a, b) => b.at.Grid.CompareTo(a.at.Grid));
                foreach ((DetailPoint at, float before, float after) in fine)
                {
                    if (before - after > 0.001f) Detail.SetCellSpacing(at.CellX, at.CellZ, Math.Min(at.Spacing, CellSpacing(at.CellX, at.CellZ)));
                }

                for (int j = 0; j < Side; j++)
                for (int i = 0; i < Side; i++)
                {
                    float before = CoarseAt(i, j), after = To(i * Cell, j * Cell, before);
                    if (before - after < 0.01f) continue;
                    record.NoteCoarse(i, j, before, after);
                    SetCoarse(i, j, after);
                }

                foreach ((DetailPoint at, float _, float after) in fine) SetFine(at.Grid, at.Sx, at.Sz, after);
                Detail.Commit();
                record.NoteCells(this);
                return record;
            }

            public int[] CellSpacings()
            {
                var all = new List<int>();
                for (int z = 0; z < 128; z += TerrainDetail.CellHalves)
                for (int x = 0; x < 128; x += TerrainDetail.CellHalves) all.Add(CellSpacing(x, z));
                return all.ToArray();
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

        /// <summary>Undoes one of the gradings (in the order they were dug) and takes it from the list, as its platform goes.</summary>
        static void Undo(Ground ground, List<GroundRecord> dug, GroundRecord which)
        {
            int at = dug.IndexOf(which);
            which.PutBack(ground, dug.GetRange(at + 1, dug.Count - at - 1), dug.GetRange(0, at));
            ground.Detail.Commit();
            dug.RemoveAt(at);
        }

        /// <summary>A hillside with a knoll of finer ground on it.</summary>
        static Ground Hillside()
        {
            var ground = new Ground();
            for (int j = 0; j < 5; j++)
            for (int i = 0; i < 5; i++) ground.SetCoarse(i, j, 3f + 1.5f * i + 0.5f * j);
            for (int z = 40; z <= 56; z++)
            for (int x = 40; x <= 72; x++) ground.SetFine(TerrainDetail.HalfMetre, x, z, 8f + 0.2f * ((x + 2 * z) % 5));
            ground.Detail.Commit();
            return ground;
        }

        [Test]
        public void TwoCuttingsUndoneTheOldestFirstGiveTheOldGroundBack([Values] bool oldestFirst, [Values(20f, 34f)] float secondFrom)
        {
            // Two players' platforms (#1645): the second cutting goes deeper where it meets the first, over all of it or a part.
            Ground ground = Hillside();
            float[] before = ground.Heights();
            int[] spacings = ground.CellSpacings();
            GroundRecord first = ground.Cut(2f, 20f, 16f, 40f, 30f);
            float[] between = ground.Heights();
            GroundRecord second = ground.Cut(-1f, secondFrom, 20f, 50f, 34f);
            var dug = new List<GroundRecord> { first, second };

            Undo(ground, dug, oldestFirst ? first : second);
            if (oldestFirst) Assert.That(ground.Height(36f, 24f), Is.EqualTo(-1f).Within(1e-3f), "the second cutting stays as deep");
            else Same(ground.Heights(), between);
            Undo(ground, dug, dug[0]);
            Same(ground.Heights(), before);
            Assert.That(ground.CellSpacings(), Is.EqualTo(spacings), "and as fine as it was");
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void ThreeCuttingsComeBackInWhateverOrderTheyAreUndone()
        {
            int[][] orders = { new[] { 0, 1, 2 }, new[] { 0, 2, 1 }, new[] { 1, 0, 2 }, new[] { 1, 2, 0 }, new[] { 2, 0, 1 }, new[] { 2, 1, 0 } };
            int[] fine = { TerrainDetail.HalfMetre, TerrainDetail.OneMetre, TerrainDetail.TwoMetres, TerrainDetail.FourMetres };
            for (int seed = 0; seed < 5; seed++)
            foreach (int[] order in orders)
            foreach (bool oneMore in new[] { false, true })
            {
                var random = new Random(seed);
                Ground ground = Hillside();
                float[] before = ground.Heights();
                int[] spacings = ground.CellSpacings();
                var dug = new List<GroundRecord>();
                void Dig()
                {
                    float x = random.Next(4, 36), z = random.Next(4, 36);
                    // Now and then to the same level, as platforms on one track are.
                    dug.Add(ground.Cut(random.Next(-2, 3), x, z, x + random.Next(6, 24), z + random.Next(6, 24), fine[random.Next(4)]));
                }

                for (int n = 0; n < 3; n++) Dig();
                GroundRecord[] all = dug.ToArray();
                Undo(ground, dug, all[order[0]]);
                if (oneMore) Dig();   // a fourth in the ground the first undo left
                Undo(ground, dug, all[order[1]]);
                Undo(ground, dug, all[order[2]]);
                if (oneMore) Undo(ground, dug, dug[0]);

                string why = $"seed {seed}, order {string.Join(" ", order)}, one more {oneMore}";
                float[] after = ground.Heights();
                for (int i = 0; i < before.Length; i++)
                {
                    if (Math.Abs(after[i] - before[i]) > 5e-3f) Assert.Fail($"{why}: {after[i]} for {before[i]} at {i % 65}, {i / 65}");
                }

                // Two metres is what any grading works the ground at: a cell it left there without moving it is not noted.
                if (oneMore) continue;   // now and then a cell beside the fourth stays finer: its ground is right
                int[] now = ground.CellSpacings();
                for (int i = 0; i < now.Length; i++) Assert.That(now[i], Is.GreaterThanOrEqualTo(Math.Min(spacings[i], TerrainDetail.TwoMetres)), $"{why}, cell {i % 8}, {i / 8}");
            }
        }

        [Test]
        public void TheMiddleCuttingUndoneLeavesTheOneOnTopToGoBackToTheFirst()
        {
            Ground ground = Hillside();
            GroundRecord first = ground.Cut(2f, 20f, 16f, 40f, 30f);
            float[] trench = ground.Heights();
            GroundRecord second = ground.Cut(0f, 24f, 18f, 44f, 34f), third = ground.Cut(-2f, 28f, 10f, 36f, 28f);
            var dug = new List<GroundRecord> { first, second, third };
            Undo(ground, dug, second);
            Undo(ground, dug, third);
            Same(ground.Heights(), trench);
        }

        [Test]
        public void GroundSomethingElseMovedBetweenTwoCuttingsStays([Values(0f, 2f)] float secondLevel)
        {
            // A mound in the first trench, then the second cutting through it, deeper or to the same level: the mound comes back.
            Ground ground = Hillside();
            GroundRecord first = ground.Cut(2f, 20f, 16f, 40f, 30f, TerrainDetail.FourMetres);
            for (int z = 4; z <= 8; z++)
            for (int x = 5; x <= 10; x++) ground.SetFine(TerrainDetail.FourMetres, x, z, 5f);
            ground.Detail.Commit();
            GroundRecord second = ground.Cut(secondLevel, 20f, 16f, 40f, 30f, TerrainDetail.FourMetres);
            var dug = new List<GroundRecord> { first, second };
            Undo(ground, dug, first);
            Assert.That(ground.Height(28f, 24f), Is.EqualTo(secondLevel).Within(1e-3f), "the second cutting stands");
            Undo(ground, dug, second);
            Assert.That(ground.Height(28f, 24f), Is.EqualTo(5f).Within(1e-3f), "the mound is back");
        }

        [Test]
        public void ACuttingWhoseUndoRanOutIsWhatTheNextOneGoesBackTo()
        {
            Ground ground = Hillside();
            ground.Cut(2f, 20f, 16f, 40f, 30f);   // its record is dropped: it is there for good
            float[] trench = ground.Heights();
            GroundRecord second = ground.Cut(-1f, 30f, 20f, 50f, 34f);
            second.PutBack(ground, new List<GroundRecord>());
            Same(ground.Heights(), trench);
        }

        [Test]
        public void ACuttingElsewhereTakesNothingAndOneOnTopStaysWithinItsCells()
        {
            Ground ground = Hillside();
            GroundRecord first = ground.Cut(3f, 2f, 2f, 8f, 8f, TerrainDetail.TwoMetres);
            GroundRecord away = ground.Cut(3f, 50f, 50f, 60f, 60f, TerrainDetail.TwoMetres);
            GroundRecord over = ground.Cut(1f, 4f, 4f, 10f, 10f, TerrainDetail.FourMetres);
            GroundSample[] kept = away.Samples.ToArray();
            first.PutBack(ground, new List<GroundRecord> { away, over });
            Assert.That(away.Took, Is.False);
            Assert.That(away.Samples, Is.EqualTo(kept));
            Assert.That(over.Took, Is.True);

            // What a record can cost at the most: each place once, the 17 by 17 half metres of its cells.
            var places = new HashSet<(int, int, int)>();
            var cells = new HashSet<(int, int)>();
            foreach (GroundSample s in over.Samples)
            {
                Assert.That(places.Add((s.Grid, s.X, s.Z)), Is.True, "no place twice");
                if (s.Spacing != 0) cells.Add((s.X, s.Z));
            }

            Assert.That(over.Samples.Count, Is.LessThanOrEqualTo(cells.Count * 17 * 17 + 25));
        }

        [Test]
        public void NothingRecordedPutsNothingBack() => Assert.That(new GroundRecord().PutBack(new Ground()), Is.False);
    }
}
