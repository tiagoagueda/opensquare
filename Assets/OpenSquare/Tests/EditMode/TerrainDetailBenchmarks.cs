using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What blocks inside a detail tile (issue #1084) and the 0.5 m level along
    /// kerbs (issue #1083) cost on a built-up district, against refining whole
    /// 64 m tiles to their finest spacing as before: samples held and bytes
    /// saved. A fixed street grid, so the numbers are the same on every run.
    /// </summary>
    [Category(Benchmark.Category)]
    public class TerrainDetailBenchmarks
    {
        const float Side = 1024f;    // the district, metres
        const float Street = 128f;   // between streets
        const float Kerb = 6f;       // half a street's width
        const float Grading = 20f;   // how far each side its cuttings and embankments reach
        const float EdgeBand = 0.75f; // as Terraformer.EdgeBand, which is not Unity-free

        /// <summary>
        /// Grades a grid of streets as road grading does: 2 m within
        /// <see cref="Grading"/> of each street, and on every other street,
        /// whose kerbs stand a step off the ground beside them, 0.5 m along
        /// the kerbs.
        /// </summary>
        static TerrainDetail District()
        {
            var d = new TerrainDetail(0f, 0f, Side, Side, 8f);
            float cell = TerrainDetail.Metres(TerrainDetail.CellHalves);
            for (int i = 1; i * Street < Side; i++)
            {
                float line = i * Street;
                bool stepped = i % 2 == 0;
                for (int axis = 0; axis < 2; axis++)
                {
                    // Across the street: d; along it: free.
                    float Across(float x, float z) => Math.Abs((axis == 0 ? x : z) - line);
                    Func<float, float, int> finer = null;
                    if (stepped) finer = (x, z) => Math.Abs(Across(x + cell * 0.5f, z + cell * 0.5f) - Kerb) <= cell * 0.5f + EdgeBand ? TerrainDetail.HalfMetre : 0;
                    var points = new List<DetailPoint>();
                    float a0 = line - Grading, a1 = line + Grading;
                    if (axis == 0) d.Plan(a0, 0f, a1, Side, TerrainDetail.TwoMetres, points.Add, finer);
                    else d.Plan(0f, a0, Side, a1, TerrainDetail.TwoMetres, points.Add, finer);
                    foreach (DetailPoint p in TerrainDetail.CoarseFirst(points, q => q.Grid))
                    {
                        d.SamplePosition(p.Grid, p.Sx, p.Sz, out float x, out float z);
                        float across = Across(x, z);
                        if (across > Grading) continue;
                        float bed = across <= Kerb ? -0.3f : -0.3f * (Grading - across) / (Grading - Kerb);
                        if (stepped && across > Kerb) bed += 0.4f;
                        d.SetResidual(p.Grid, p.Sx, p.Sz, bed + 0.01f * (float)Math.Sin(x * 0.05f + z * 0.03f));
                    }
                }
            }

            d.Commit();
            return d;
        }

        [Test]
        public void BlocksAndHalfMetreKerbsOfABuiltUpDistrict()
        {
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            TerrainDetail d = District();
            double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

            d.Count(out int blocks, out long samples);
            long wholeTiles = 0;
            foreach (DetailTile tile in d.SortedTiles())
            {
                long n = TerrainDetail.TileHalves / tile.FinestSpacing + 1;
                wholeTiles += n * n;
            }

            long bytes;
            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(stream)) d.Write(writer);
                bytes = stream.ToArray().LongLength;
            }

            TestContext.WriteLine(FormattableString.Invariant(
                $"[benchmark] detail of a {Side} m district, streets every {Street} m, kerbs at 0.5 m on every other one: {d.TileCount} tiles, {blocks} blocks, {samples} samples ({samples * 4 / 1024} KB), saved {bytes / 1024} KB in {ms:0} ms; whole tiles at their finest spacing would hold {wholeTiles} samples ({wholeTiles * 4 / 1024} KB)"));

            Assert.That(d.FinestSpacingIn(0f, 0f, Side, Side), Is.EqualTo(TerrainDetail.HalfMetre), "the kerbs are at 0.5 m");
            Assert.That(samples * 2, Is.LessThan(wholeTiles), "blocks hold under half of what whole tiles would");
            Assert.That(bytes, Is.LessThan(samples * 4 + d.TileCount * 8 + blocks * 2 + 64), "a save is the samples and little more");
        }

        /// <summary>
        /// The shore pass (issue #1085) on a 6 by 4 km coastal map at 8 m: a
        /// winding sea coast 1 in 30 and a river 24 m wide running inland,
        /// beaches on the south half, a town on the north, rocky banks on the
        /// river. How long it takes, and what it adds to a save.
        /// </summary>
        [Test]
        public void ShoresOfACoastalMap()
        {
            static float Coast(float z) => 2000f + 300f * (float)Math.Sin(z / 500f) + 80f * (float)Math.Sin(z / 90f);
            static float Height(float x, float z)
            {
                float ground = (x - Coast(z)) / 30f;
                if (x > Coast(z)) ground = Math.Min(ground, Math.Abs(z - 2000f) < 12f ? -1f : 0.5f + (Math.Abs(z - 2000f) - 12f) / 10f); // the river and its valley
                return ground;
            }

            var map = new ShoreDetailTests.Ground(0f, 0f, 6000f, 4000f, 8f, Height)
            {
                Cover = (x, z) => Math.Abs(z - 2000f) < 40f && x > Coast(z) + 20f ? ShoreKind.Rocky : z < 2000f ? ShoreKind.Beach : ShoreKind.Urban,
            };

            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            ShoreDetail.Result result = ShoreDetail.Build(map.Detail, map);
            double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

            map.Detail.Count(out int blocks, out long samples);
            long bytes;
            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(stream)) map.Detail.Write(writer);
                bytes = stream.ToArray().LongLength;
            }

            float shore = result.ShoreCells * 8f;
            TestContext.WriteLine(FormattableString.Invariant(
                $"[benchmark] shores of a 6 by 4 km coastal map at 8 m: {result.ShoreCells} shore cells (about {shore / 1000f:0.0} km), {map.Detail.TileCount} tiles, {blocks} blocks, {samples} samples, saved {bytes / 1024} KB ({bytes / Math.Max(1f, shore / 1000f) / 1024:0} KB a km) in {ms:0} ms"));

            Assert.That(result.ShoreCells, Is.GreaterThan(500));
            Assert.That(map.Detail.FinestSpacingIn(0f, 0f, 6000f, 1900f), Is.EqualTo(TerrainDetail.OneMetre), "the beaches at 1 m");
            Assert.That(map.Detail.SpacingAt(3000f, 2000f - 12f), Is.EqualTo(TerrainDetail.TwoMetres), "the river's rocky banks at 2 m");
            Assert.That(bytes / Math.Max(1f, shore / 1000f), Is.LessThan(1024 * 1024), "under a megabyte a kilometre of shore");
        }
    }
}
