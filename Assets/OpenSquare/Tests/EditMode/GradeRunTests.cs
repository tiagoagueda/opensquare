using System;
using NUnit.Framework;
using OpenSquare.Core.Roads;

namespace OpenSquare.Tests
{
    /// <summary>A line laid at just its steepest grade is accepted, one steeper is not (#1293).</summary>
    public class GradeRunTests
    {
        const float Step = 4f;

        /// <summary>The steepest step, as the road plan measures it, of a line over an even slope whose middle the smoothing steepened.</summary>
        static float Steepest(float ground, float limit, int steps, float endError = 0f)
        {
            var height = new float[steps + 1];
            var run = new float[steps];
            for (int k = 0; k <= steps; k++)
            {
                height[k] = -ground * Step * k + 0.3f * (float)Math.Sin(Math.PI * 2.0 * k / steps);
                if (k < steps) run[k] = Step;
            }

            height[steps] = -ground * Step * steps - endError;
            float start = height[0], end = height[steps];
            GradeRun.Limit(height, run, limit);
            Assert.That(height[0], Is.EqualTo(start));
            Assert.That(height[steps], Is.EqualTo(end), "the junctions stay where they are");
            float steepest = 0f;
            for (int k = 0; k < steps; k++) steepest = Math.Max(steepest, Math.Abs(height[k + 1] - height[k]) / Step);
            return steepest;
        }

        [TestCase(0.12f)]
        [TestCase(0.138f)]
        public void ALineAtItsSteepestGradeIsWithinIt(float limit)
        {
            foreach (int steps in new[] { 5, 30, 75 })
            {
                Assert.That(Steepest(limit, limit, steps), Is.LessThanOrEqualTo(limit + 0.0001f), $"{steps} steps");
                Assert.That(Steepest(limit, limit, steps, 0.005f), Is.LessThanOrEqualTo(limit + ImportGores.GradeSlack), $"{steps} steps, its end rounded 5 mm down");
            }
        }

        [Test]
        public void ASteeperLineIsStillOverTheLimit()
        {
            foreach (int steps in new[] { 5, 30, 75 })
            {
                Assert.That(Steepest(0.125f, 0.12f, steps), Is.GreaterThanOrEqualTo(0.1249f), "12.5 % is not 12 %");
                Assert.That(Steepest(0.121f, 0.12f, steps), Is.GreaterThan(0.12f + ImportGores.GradeSlack), "nor is 12.1 %");
            }
        }

        [Test]
        public void AGentleLineIsLeftAsItIs()
        {
            var height = new[] { 0f, 0.1f, 0.3f, 0.4f };
            GradeRun.Limit(height, new[] { Step, Step, Step }, 0.12f);
            Assert.That(height, Is.EqualTo(new[] { 0f, 0.1f, 0.3f, 0.4f }));
        }
    }
}
