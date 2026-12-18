using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Assets;

namespace OpenSquare.Tests
{
    /// <summary>The props tool's forest brush (issue #698). Pure: runs in .NET too.</summary>
    public class ForestBrushTests
    {
        static readonly float[] OneSpecies = { 1f };

        [Test]
        public void TheSameSeedPlantsTheSameWood()
        {
            List<BrushTree> a = ForestBrush.Scatter(100f, 200f, 30f, 300f, new[] { 1f, 2f }, 42UL, null, 2000);
            List<BrushTree> b = ForestBrush.Scatter(100f, 200f, 30f, 300f, new[] { 1f, 2f }, 42UL, null, 2000);
            Assert.That(a.Count, Is.GreaterThan(0));
            Assert.That(b.Count, Is.EqualTo(a.Count));
            for (int i = 0; i < a.Count; i++)
            {
                Assert.That(b[i].X, Is.EqualTo(a[i].X));
                Assert.That(b[i].Z, Is.EqualTo(a[i].Z));
                Assert.That(b[i].Species, Is.EqualTo(a[i].Species));
                Assert.That(b[i].Yaw, Is.EqualTo(a[i].Yaw));
            }

            List<BrushTree> c = ForestBrush.Scatter(100f, 200f, 30f, 300f, new[] { 1f, 2f }, 43UL, null, 2000);
            Assert.That(c[0].X == a[0].X && c[0].Z == a[0].Z, Is.False, "another seed, another wood");
        }

        [Test]
        public void TreesStayInsideTheBrushAndKeepTheirDistance()
        {
            float gap = ForestBrush.MinGap(400f);
            List<BrushTree> trees = ForestBrush.Scatter(0f, 0f, 25f, 400f, OneSpecies, 7UL, null, 2000);
            foreach (BrushTree t in trees)
            {
                Assert.That(t.X * t.X + t.Z * t.Z, Is.LessThanOrEqualTo(25f * 25f + 1e-3f));
                Assert.That(t.Yaw, Is.InRange(0f, 360f));
            }

            for (int i = 0; i < trees.Count; i++)
            {
                for (int j = i + 1; j < trees.Count; j++)
                {
                    float dx = trees[i].X - trees[j].X, dz = trees[i].Z - trees[j].Z;
                    Assert.That(dx * dx + dz * dz, Is.GreaterThanOrEqualTo(gap * gap - 1e-3f));
                }
            }
        }

        [Test]
        public void TheDensityIsNearlyReached()
        {
            // 300 trees a hectare over a 20 m disc: about 38.
            int target = ForestBrush.Target(20f, 300f);
            Assert.That(target, Is.EqualTo(38));
            List<BrushTree> trees = ForestBrush.Scatter(0f, 0f, 20f, 300f, OneSpecies, 1UL, null, 2000);
            Assert.That(trees.Count, Is.GreaterThanOrEqualTo(target * 8 / 10));
            Assert.That(trees.Count, Is.LessThanOrEqualTo(target));
        }

        [Test]
        public void TreesKeepClearOfTrunksAlreadyStanding()
        {
            var standing = new List<(float x, float z)>();
            for (int i = -10; i <= 10; i++)
            {
                for (int j = -10; j <= 10; j++) standing.Add((i * 6f, j * 6f));
            }

            float gap = ForestBrush.MinGap(800f);
            List<BrushTree> trees = ForestBrush.Scatter(0f, 0f, 20f, 800f, OneSpecies, 5UL, standing, 2000);
            foreach (BrushTree t in trees)
            {
                foreach ((float x, float z) in standing)
                {
                    Assert.That((t.X - x) * (t.X - x) + (t.Z - z) * (t.Z - z), Is.GreaterThanOrEqualTo(gap * gap - 1e-3f));
                }
            }
        }

        [Test]
        public void TreesAlreadyInsideCountTowardsTheDensity()
        {
            // 38 aimed for; ten already stand in the disc, so about 28 more.
            var standing = new List<(float x, float z)>();
            for (int i = 0; i < 10; i++) standing.Add((-15f + 3f * i, 0f));
            List<BrushTree> trees = ForestBrush.Scatter(0f, 0f, 20f, 300f, OneSpecies, 3UL, standing, 2000);
            Assert.That(trees.Count, Is.LessThanOrEqualTo(28));
            Assert.That(trees.Count, Is.GreaterThanOrEqualTo(20));

            // A wood already as dense as the brush gets nothing more.
            var full = new List<(float x, float z)>();
            for (int i = 0; i < 40; i++) full.Add((0f, 0f));
            Assert.That(ForestBrush.Scatter(0f, 0f, 20f, 300f, OneSpecies, 3UL, full, 2000), Is.Empty);
        }

        [Test]
        public void TheMixFollowsItsWeightsAndTheCapHolds()
        {
            List<BrushTree> trees = ForestBrush.Scatter(0f, 0f, 100f, 800f, new[] { 3f, 0f, 1f }, 9UL, null, 500);
            Assert.That(trees.Count, Is.EqualTo(500));
            int[] counts = new int[3];
            foreach (BrushTree t in trees) counts[t.Species]++;
            Assert.That(counts[1], Is.EqualTo(0), "a species weighed 0 is never planted");
            Assert.That(counts[0], Is.InRange(300, 450));
            Assert.That(counts[2], Is.InRange(50, 200));
        }

        [Test]
        public void NothingIsPlantedWithoutASpecies()
        {
            Assert.That(ForestBrush.Scatter(0f, 0f, 20f, 300f, new float[0], 1UL, null, 2000), Is.Empty);
            Assert.That(ForestBrush.Scatter(0f, 0f, 20f, 300f, null, 1UL, null, 2000), Is.Empty);
            Assert.That(ForestBrush.Scatter(0f, 0f, 20f, 300f, new[] { 0f }, 1UL, null, 2000), Is.Empty);
        }

        [Test]
        public void ThinningLeavesTheDensityTheSameWayEverywhere()
        {
            var ids = new List<int>();
            for (int i = 1; i <= 1000; i++) ids.Add(i);
            List<int> taken = ForestBrush.Thin(ids, 400, 77UL);
            Assert.That(taken.Count, Is.EqualTo(600));
            Assert.That(ForestBrush.Thin(ids, 400, 77UL), Is.EqualTo(taken));
            Assert.That(ForestBrush.Thin(ids, 400, 78UL), Is.Not.EqualTo(taken), "another seed, other trees");

            // The order they are listed in does not change which go.
            var reversed = new List<int>(ids);
            reversed.Reverse();
            Assert.That(ForestBrush.Thin(reversed, 400, 77UL), Is.EqualTo(taken));
            Assert.That(ForestBrush.Thin(ids, 1000, 77UL), Is.Empty);
            Assert.That(ForestBrush.Thin(ids, 2000, 77UL), Is.Empty);
            Assert.That(ForestBrush.Thin(ids, 0, 77UL).Count, Is.EqualTo(1000));
        }

        [Test]
        public void DensityStepsUpAndDownWithinTheRange()
        {
            Assert.That(ForestBrush.StepDensity(300f, 1), Is.EqualTo(400f));
            Assert.That(ForestBrush.StepDensity(300f, -1), Is.EqualTo(200f));
            Assert.That(ForestBrush.StepDensity(800f, 1), Is.EqualTo(800f));
            Assert.That(ForestBrush.StepDensity(50f, -1), Is.EqualTo(50f));
            Assert.That(ForestBrush.StepDensity(250f, 1), Is.EqualTo(400f));
        }

        [Test]
        public void EachTreeIsDrawnWithinFifteenPercentOfItsModel()
        {
            List<BrushTree> trees = ForestBrush.Scatter(0f, 0f, 60f, 400f, OneSpecies, 9UL, null, 2000);
            float least = float.MaxValue, most = float.MinValue;
            foreach (BrushTree t in trees)
            {
                Assert.That(t.Size, Is.InRange(ForestBrush.MinSize, ForestBrush.MaxSize));
                Assert.That(t.Size * 100f, Is.EqualTo((float)System.Math.Round(t.Size * 100f)).Within(1e-3f), "to a hundredth");
                least = System.Math.Min(least, t.Size);
                most = System.Math.Max(most, t.Size);
            }

            Assert.That(least, Is.LessThan(0.9f), "some smaller");
            Assert.That(most, Is.GreaterThan(1.1f), "some larger");
            List<BrushTree> again = ForestBrush.Scatter(0f, 0f, 60f, 400f, OneSpecies, 9UL, null, 2000);
            for (int i = 0; i < trees.Count; i++) Assert.That(again[i].Size, Is.EqualTo(trees[i].Size), "the same on every machine");
        }

        [Test]
        public void ASizeIsSnappedAndKeptWithinTheSpread()
        {
            Assert.That(ForestBrush.SnapSize(1.234f), Is.EqualTo(1.15f));
            Assert.That(ForestBrush.SnapSize(0.5f), Is.EqualTo(0.85f));
            Assert.That(ForestBrush.SnapSize(1.0449f), Is.EqualTo(1.04f).Within(1e-6f));
            Assert.That(ForestBrush.SnapSize(float.NaN), Is.EqualTo(1f));
            Assert.That(ForestBrush.SnapSize(float.PositiveInfinity), Is.EqualTo(1f));
        }
    }
}
