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
