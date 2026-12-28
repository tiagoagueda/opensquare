using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    public class WaterPondTests
    {
        static float[] Square(float x, float z, float side) => new[] { x, z, x + side, z, x + side, z + side, x, z + side };

        static float TriangleArea(float[] ring, List<int> t)
        {
            double sum = 0.0;
            for (int k = 0; k < t.Count; k += 3)
            {
                int a = t[k], b = t[k + 1], c = t[k + 2];
                double cross = (ring[2 * b] - ring[2 * a]) * (double)(ring[2 * c + 1] - ring[2 * a + 1])
                    - (ring[2 * b + 1] - ring[2 * a + 1]) * (double)(ring[2 * c] - ring[2 * a]);
                // Clockwise seen from above, as the water mesh wants.
                Assert.That(cross, Is.LessThan(0.0), "triangle runs clockwise");
                sum += -cross * 0.5;
            }

            return (float)sum;
        }

        [Test]
        public void ASquareIsTwoTrianglesCoveringItsWholeArea()
        {
            float[] ring = Square(0f, 0f, 10f);
            var t = new List<int>();
            Assert.That(WaterPonds.Triangulate(ring, t), Is.True);
            Assert.That(t.Count, Is.EqualTo(6));
            Assert.That(TriangleArea(ring, t), Is.EqualTo(100f).Within(0.01f));
        }

        [Test]
        public void ARingInEitherDirectionAndWithAClosingPointGivesTheSameArea()
        {
            float[] ccw = Square(0f, 0f, 10f);
            float[] cw = { 0f, 0f, 0f, 10f, 10f, 10f, 10f, 0f, 0f, 0f }; // clockwise, closed
            var a = new List<int>();
            var b = new List<int>();
            Assert.That(WaterPonds.Triangulate(ccw, a), Is.True);
            Assert.That(WaterPonds.Triangulate(cw, b), Is.True);
            Assert.That(TriangleArea(cw, b), Is.EqualTo(TriangleArea(ccw, a)).Within(0.01f));
            Assert.That(b.Count, Is.EqualTo(6), "the closing point is not a corner of its own");
        }

        [Test]
        public void ABentPondIsCutWithoutCoveringItsDentAndTheTrianglesAddUpToItsArea()
        {
            // An L shape: 10 x 10 with the top right 5 x 5 taken out. 75 square metres.
            float[] ring = { 0f, 0f, 10f, 0f, 10f, 5f, 5f, 5f, 5f, 10f, 0f, 10f };
            var t = new List<int>();
            Assert.That(WaterPonds.Triangulate(ring, t), Is.True);
            Assert.That(TriangleArea(ring, t), Is.EqualTo(75f).Within(0.01f));
            Assert.That(WaterPonds.SignedArea(ring), Is.EqualTo(75f).Within(0.01f));
        }

        [Test]
        public void ACircleOfManyPointsKeepsItsAreaAndEveryTriangleStaysInside()
        {
            const int n = 200;
            const float r = 30f;
            var ring = new float[n * 2];
            for (int i = 0; i < n; i++)
            {
                double a = i * 2.0 * System.Math.PI / n;
                ring[2 * i] = (float)(r * System.Math.Cos(a));
                ring[2 * i + 1] = (float)(r * System.Math.Sin(a));
            }

            var t = new List<int>();
            Assert.That(WaterPonds.Triangulate(ring, t), Is.True);
            Assert.That(t.Count, Is.EqualTo((n - 2) * 3));
            Assert.That(TriangleArea(ring, t), Is.EqualTo(WaterPonds.SignedArea(ring)).Within(0.5f));
        }

        [Test]
        public void ARingWithNoAreaOrTooFewPointsIsNotCut()
        {
            var t = new List<int>();
            Assert.That(WaterPonds.Triangulate(new[] { 0f, 0f, 5f, 0f, 10f, 0f }, t), Is.False, "all on a line");
            Assert.That(WaterPonds.Triangulate(new[] { 0f, 0f, 5f, 0f }, t), Is.False);
            Assert.That(WaterPonds.Triangulate(null, t), Is.False);
            Assert.That(t, Is.Empty);
        }

        [Test]
        public void ARingThatCrossesItselfStillEnds()
        {
            // A bow tie: no clean ears, but it must not loop for ever or throw.
            var t = new List<int>();
            Assert.DoesNotThrow(() => WaterPonds.Triangulate(new[] { 0f, 0f, 10f, 10f, 10f, 0f, 0f, 10f }, t));
        }

        [Test]
        public void AVeryLongRingIsThinnedToTheLimit()
        {
            int n = WaterPonds.MaxRingPoints * 3;
            var ring = new float[n * 2];
            for (int i = 0; i < n; i++)
            {
                double a = i * 2.0 * System.Math.PI / n;
                ring[2 * i] = (float)(50.0 * System.Math.Cos(a));
                ring[2 * i + 1] = (float)(50.0 * System.Math.Sin(a));
            }

            var t = new List<int>();
            Assert.That(WaterPonds.Triangulate(ring, t), Is.True);
            Assert.That(t.Count, Is.LessThanOrEqualTo((WaterPonds.MaxRingPoints - 2) * 3));
        }

        [Test]
        public void APondHoldsThePointsInsideItsOutlineAndNotAnIsland()
        {
            var pond = new WaterPond { Surface = 12f };
            pond.Rings.Add(Square(0f, 0f, 40f));
            pond.Rings.Add(Square(15f, 15f, 10f)); // an island
            pond.UpdateBounds();
            Assert.That(pond.Contains(5f, 5f), Is.True);
            Assert.That(pond.Contains(20f, 20f), Is.False, "the island is dry");
            Assert.That(pond.Contains(41f, 5f), Is.False);
            Assert.That(pond.OuterArea, Is.EqualTo(1600f).Within(0.5f));
        }

        /// <summary>Area of the triangles (points are x, z pairs), checking each runs clockwise from above.</summary>
        static float PointsArea(List<float> pts, List<int> t) => TriangleArea(pts.ToArray(), t);

        static bool AnyTriangleHolds(List<float> pts, List<int> t, float x, float z)
        {
            for (int k = 0; k < t.Count; k += 3)
            {
                float[] px = new float[3], pz = new float[3];
                for (int c = 0; c < 3; c++) { px[c] = pts[2 * t[k + c]]; pz[c] = pts[2 * t[k + c] + 1]; }
                float d1 = (px[1] - px[0]) * (z - pz[0]) - (pz[1] - pz[0]) * (x - px[0]);
                float d2 = (px[2] - px[1]) * (z - pz[1]) - (pz[2] - pz[1]) * (x - px[1]);
                float d3 = (px[0] - px[2]) * (z - pz[2]) - (pz[0] - pz[2]) * (x - px[2]);
                if ((d1 < 0f && d2 < 0f && d3 < 0f) || (d1 > 0f && d2 > 0f && d3 > 0f)) return true;
            }

            return false;
        }

        static WaterPond Island()
        {
            var pond = new WaterPond { Surface = 12f };
            pond.Rings.Add(Square(0f, 0f, 40f));
            pond.Rings.Add(Square(15f, 15f, 10f));
            pond.UpdateBounds();
            return pond;
        }

        [Test]
        public void APondWithAnIslandDrawsNoTrianglesOverTheIsland()
        {
            WaterPond pond = Island();
            var pts = new List<float>();
            var t = new List<int>();
            Assert.That(WaterPonds.Triangulate(pond, pts, t), Is.True);
            Assert.That(PointsArea(pts, t), Is.EqualTo(1500f).Within(0.5f), "1600 less the island's 100");
            foreach (float c in new[] { 16f, 20f, 24f }) Assert.That(AnyTriangleHolds(pts, t, c, 20f), Is.False, "island at " + c);
            Assert.That(AnyTriangleHolds(pts, t, 5.3f, 7.1f), Is.True);
            Assert.That(AnyTriangleHolds(pts, t, 35.3f, 20.7f), Is.True);
            Assert.That(AnyTriangleHolds(pts, t, 20.7f, 35.3f), Is.True);
        }

        [Test]
        public void TheGridMaskLeavesTheIslandDry()
        {
            // TerrainRenderer.MaskPonds asks Contains, and the grid fill is the same even-odd test.
            WaterPond pond = Island();
            Assert.That(pond.Contains(20f, 20f), Is.False);
            Assert.That(pond.Contains(10f, 20f), Is.True);
        }

        [Test]
        public void SeveralIslandsAndAnIslandInAnIslandAreAllCutOutOfTheWaterAndNothingElse()
        {
            var pond = new WaterPond { Surface = 3f };
            pond.Rings.Add(Square(0f, 0f, 100f));
            pond.Rings.Add(Square(10f, 10f, 20f));          // island A
            pond.Rings.Add(Square(60f, 20f, 30f));          // island B
            pond.Rings.Add(Square(68f, 28f, 14f));          // water again inside B
            pond.Rings.Add(Square(70f, 70f, 10f));          // island C, listed last, clockwise
            pond.Rings[4] = new[] { 70f, 70f, 70f, 80f, 80f, 80f, 80f, 70f };
            pond.UpdateBounds();
            var pts = new List<float>();
            var t = new List<int>();
            Assert.That(WaterPonds.Triangulate(pond, pts, t), Is.True);
            Assert.That(PointsArea(pts, t), Is.EqualTo(10000f - 400f - 900f + 196f - 100f).Within(1f));
            Assert.That(AnyTriangleHolds(pts, t, 20f, 20f), Is.False);
            Assert.That(AnyTriangleHolds(pts, t, 62f, 40f), Is.False);
            Assert.That(AnyTriangleHolds(pts, t, 75f, 75f), Is.False);
            Assert.That(AnyTriangleHolds(pts, t, 75.3f, 35.7f), Is.True, "the water inside the second island's ring");
            Assert.That(AnyTriangleHolds(pts, t, 50.3f, 50.7f), Is.True);
            foreach (float x in new[] { 1.3f, 98.7f, 40.3f }) Assert.That(AnyTriangleHolds(pts, t, x, 95.2f), Is.True);
        }

        [Test]
        public void AnIslandOnTheLeftOfAPondOfManyPointsIsStillCutOut()
        {
            var ring = new List<float>();
            for (int i = 0; i < 300; i++)
            {
                double a = i * System.Math.PI * 2.0 / 300.0;
                ring.Add((float)(50.0 + 40.0 * System.Math.Cos(a)));
                ring.Add((float)(50.0 + 40.0 * System.Math.Sin(a)));
            }

            var pond = new WaterPond { Surface = 1f };
            pond.Rings.Add(ring.ToArray());
            pond.Rings.Add(Square(25f, 45f, 8f)); // near the left rim
            pond.UpdateBounds();
            var pts = new List<float>();
            var t = new List<int>();
            Assert.That(WaterPonds.Triangulate(pond, pts, t), Is.True);
            Assert.That(AnyTriangleHolds(pts, t, 29f, 49f), Is.False);
            Assert.That(PointsArea(pts, t), Is.EqualTo(System.Math.PI * 1600.0 - 64.0).Within(25.0));
        }

        [Test]
        public void APondFileWrittenBeforeIslandsWereCutStillReadsAndItsInnerRingStaysAHole()
        {
            // The file format is unchanged (version 1): rings are kept in order and filled even-odd.
            string folder = Path.Combine(Path.GetTempPath(), "ospond-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                using (var writer = new BinaryWriter(new System.IO.Compression.DeflateStream(File.Create(Path.Combine(folder, WaterPonds.FileName)), System.IO.Compression.CompressionLevel.Optimal)))
                {
                    writer.Write(0x5057534Fu);
                    writer.Write(1);
                    writer.Write(1);
                    writer.Write(7.5f);
                    writer.Write(2);
                    foreach (float[] ring in new[] { Square(0f, 0f, 40f), Square(15f, 15f, 10f) })
                    {
                        writer.Write(ring.Length / 2);
                        foreach (float v in ring) writer.Write(v);
                    }
                }

                List<WaterPond> ponds = WaterPonds.Read(folder);
                Assert.That(ponds.Count, Is.EqualTo(1));
                Assert.That(ponds[0].Surface, Is.EqualTo(7.5f));
                Assert.That(ponds[0].Contains(20f, 20f), Is.False);
                var pts = new List<float>();
                var t = new List<int>();
                Assert.That(WaterPonds.Triangulate(ponds[0], pts, t), Is.True);
                Assert.That(PointsArea(pts, t), Is.EqualTo(1500f).Within(0.5f));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Test]
        public void ThePondsFileReadsBackWhatWasWrittenAndAnEmptyListLeavesNoFile()
        {
            string folder = Path.Combine(Path.GetTempPath(), "osquare-ponds-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                var pond = new WaterPond { Surface = 42.5f };
                pond.Rings.Add(Square(100f, 200f, 30f));
                pond.UpdateBounds();
                WaterPonds.Write(folder, new[] { pond });

                List<WaterPond> back = WaterPonds.Read(folder);
                Assert.That(back.Count, Is.EqualTo(1));
                Assert.That(back[0].Surface, Is.EqualTo(42.5f));
                Assert.That(back[0].Rings[0], Is.EqualTo(pond.Rings[0]));
                Assert.That(back[0].Contains(110f, 210f), Is.True);

                var lake = new WaterPond { Surface = 12f };
                lake.Rings.Add(Square(1000f, 2000f, 900f));
                lake.Rings.Add(Square(1300f, 2300f, 100f));   // an island
                lake.UpdateBounds();
                WaterPonds.Write(folder, new[] { lake }, WaterPonds.LakesFileName);
                List<WaterPond> lakes = WaterPonds.Read(folder, WaterPonds.LakesFileName);
                Assert.That(lakes.Count, Is.EqualTo(1), "lakes have a file of their own (#1814)");
                Assert.That(lakes[0].Contains(1100f, 2100f), Is.True);
                Assert.That(lakes[0].Contains(1350f, 2350f), Is.False);
                Assert.That(WaterPonds.Read(folder)[0].Surface, Is.EqualTo(42.5f), "beside the ponds'");

                WaterPonds.Write(folder, new List<WaterPond>());
                Assert.That(WaterPonds.Read(folder), Is.Empty);
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        [Test]
        public void AMapWithoutAPondsFileHasNoPonds()
        {
            Assert.That(WaterPonds.Read(Path.Combine(Path.GetTempPath(), "osquare-no-ponds-" + System.Guid.NewGuid().ToString("N"))), Is.Empty);
        }

        [Test]
        public void APondsFileThatIsNotOneIsRefused()
        {
            string folder = Path.Combine(Path.GetTempPath(), "osquare-ponds-bad-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, WaterPonds.FileName), new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
                Assert.Throws<InvalidDataException>(() => WaterPonds.Read(folder));
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        [Test]
        public void ThePondThresholdsAreStated()
        {
            Assert.That(WaterPonds.MaxExtent, Is.EqualTo(120f));
            Assert.That(WaterPonds.MinDrawnArea, Is.EqualTo(16f));
        }
    }
}
