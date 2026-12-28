using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>The price the terraform brush shows (issue #1810).</summary>
    public class GroundStrokeTests
    {
        [Test]
        public void HoveringPricesTheGroundUnderThePointerAndAStrokeKeepsWhereItStarted()
        {
            Assert.That(GroundStroke.FlattenTo(false, 5f, 42f), Is.EqualTo(42f), "not the last stroke's height");
            Assert.That(GroundStroke.FlattenTo(true, 5f, 42f), Is.EqualTo(5f));
        }

        [Test]
        public void AStrokeAddsUpItsStepsAndTheNextStartsAtNothing()
        {
            var stroke = new GroundStroke();
            Assert.That(stroke.Any, Is.False);
            stroke.Add(10.0, 2.5, 5_000.0);
            stroke.Add(1.0, 0.0, 400.0);
            Assert.That(stroke.Any, Is.True);
            Assert.That(stroke.Cut, Is.EqualTo(11.0));
            Assert.That(stroke.Fill, Is.EqualTo(2.5));
            Assert.That(stroke.Cost, Is.EqualTo(5_400.0));
            Assert.That(GroundStroke.PerSecond(400.0, 10.0), Is.EqualTo(4_000.0));
            stroke.Begin();
            Assert.That(stroke.Any, Is.False);
            Assert.That(stroke.Cost, Is.EqualTo(0.0));
        }
    }
}
