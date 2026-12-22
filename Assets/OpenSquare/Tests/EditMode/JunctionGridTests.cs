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

        [Test]
        public void SwitchCells_BranchAtEveryAngleASwitchAllows()
        {
            List<int[]> angles = JunctionGrid.SwitchAngles(5);
            Assert.That(angles.Count, Is.EqualTo(6), "5 to 30 degrees");
            Assert.That(angles[0], Is.EqualTo(new[] { 5, 175, 180 }));
            Assert.That(angles[angles.Count - 1], Is.EqualTo(new[] { 30, 150, 180 }));
            Assert.That(angles.All(a => a.Sum() == 360 && a[2] == 180), Is.True, "the main line runs straight through");
            Assert.That(JunctionGrid.SwitchAngles(45), Is.Empty);
        }

        [Test]
        public void SwitchCells_ReadTheirLinesAndSize()
        {
            Assert.That(JunctionGrid.TryParseSwitch("switch:rail.quad,rail.double#1:12", out string main, out string branch, out string size), Is.True);
            Assert.That((main, branch, size), Is.EqualTo(("rail.quad", "rail.double", "1:12")));
            Assert.That(JunctionGrid.TryParseSwitch("switch:rail.quad", out main, out branch, out size), Is.True);
            Assert.That((main, branch, size), Is.EqualTo(("rail.quad", "rail.quad", "auto")), "the branch is the main line's kind; the game's size");
            Assert.That(JunctionGrid.TryParseSwitch("rail.quad", out _, out _, out _), Is.False);

            Assert.That(JunctionGrid.SwitchSizeOf("auto"), Is.EqualTo(0));
            Assert.That(JunctionGrid.SwitchSizeOf("1:9"), Is.GreaterThan(0));
            Assert.That(JunctionGrid.SwitchSizeOf("R25"), Is.EqualTo(-1), "a tram switch is not a railway's");
            Assert.That(JunctionGrid.SwitchSizeOf("1:3"), Is.EqualTo(-1));

            List<string> every = JunctionGrid.ExpandSwitch("switch:rail.quad,rail.double#all");
            Assert.That(every.Count, Is.EqualTo(OpenSquare.Core.Rail.RailSwitches.Sizes.Count(z => !z.Tram)));
            Assert.That(every.Contains("switch:rail.quad,rail.double#1:65"), Is.True, "the longest");
            Assert.That(JunctionGrid.ExpandSwitch("switch:rail.quad"), Is.EqualTo(new[] { "switch:rail.quad" }));
        }
    }
}
