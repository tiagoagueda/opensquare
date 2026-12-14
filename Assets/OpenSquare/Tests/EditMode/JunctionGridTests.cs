using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.UI;

namespace OpenSquare.Tests
{
    /// <summary>The junction test grid's shapes (issue #1122).</summary>
    public class JunctionGridTests
    {
        [TestCase(2, 5, 36)]
        [TestCase(3, 5, 432)]
        [TestCase(2, 15, 12)]
        [TestCase(3, 15, 48)]
        [TestCase(4, 15, 256)]
        [TestCase(4, 30, 29)]
        [TestCase(8, 30, 29)]
        public void Shapes_AreEveryDistinctRingOfGaps(int arms, int step, int count)
        {
            List<int[]> shapes = JunctionGrid.Shapes(arms, step);
            Assert.That(shapes.Count, Is.EqualTo(count));
            foreach (int[] shape in shapes)
            {
                Assert.That(shape.Length, Is.EqualTo(arms));
                Assert.That(shape.Sum(), Is.EqualTo(360));
                Assert.That(shape.All(g => g > 0 && g % step == 0), Is.True);
            }

            Assert.That(shapes.Select(s => string.Join(",", s)).Distinct().Count(), Is.EqualTo(count));
        }

        [Test]
        public void TwoArms_RunFromFiveDegreesToStraight()
        {
            List<int[]> shapes = JunctionGrid.Shapes(2, 5);
            Assert.That(shapes[0], Is.EqualTo(new[] { 5, 355 }));
            Assert.That(shapes[shapes.Count - 1], Is.EqualTo(new[] { 180, 180 }));
        }

        [TestCase(15, 6)]
        [TestCase(5, 18)]
        public void Crossings_AreTwoStraightLinesFromTheStepToSquare(int step, int count)
        {
            List<int[]> crossings = JunctionGrid.Crossings(step);
            Assert.That(crossings.Count, Is.EqualTo(count));
            Assert.That(crossings[0], Is.EqualTo(new[] { step, 180 - step, step, 180 - step }));
            Assert.That(crossings[crossings.Count - 1], Is.EqualTo(new[] { 90, 90, 90, 90 }));
            Assert.That(crossings.All(c => c.Sum() == 360 && c[0] + c[1] == 180), Is.True);
        }
    }
}
