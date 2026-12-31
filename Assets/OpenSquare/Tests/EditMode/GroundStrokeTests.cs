using NUnit.Framework;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Setup;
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

        [Test]
        public void TheCardHasTheClicksPriceThenTheStrokes()
        {
            CostQuote idle = GroundStroke.Quote(400.0, 150.0, 2_500.0);
            Assert.That(idle.CostCents, Is.EqualTo(40_000L));
            var lines = CostPreview.Lines(idle, true);
            Assert.That(lines.Count, Is.EqualTo(3));
            Assert.That(lines[0], Is.EqualTo(DisplayUnits.Money(400.0)));
            Assert.That(lines[1], Does.Contain(DisplayUnits.Money(150.0)), "the relaying in it");
            Assert.That(lines[2], Does.Contain(DisplayUnits.Money(2_500.0)), "a second of holding");
            Assert.That(CostPreview.Lines(GroundStroke.Quote(400.0, 0.0, 0.0), true), Is.EqualTo(new[] { DisplayUnits.Money(400.0) }), "a slope is one click");
            Assert.That(CostPreview.HasSomethingToShow(GroundStroke.Quote(0.0, 0.0, 0.0)), Is.False, "nothing to move");

            var stroke = new GroundStroke();
            Assert.That(GroundStroke.Quote(400.0, 0.0, 0.0, stroke).CostCents, Is.EqualTo(40_000L), "held, and nothing moved yet");
            stroke.Add(10.0, 0.0, 5_000.0);
            lines = CostPreview.Lines(GroundStroke.Quote(400.0, 0.0, 4_000.0, stroke), true);
            Assert.That(lines.Count, Is.EqualTo(2));
            Assert.That(lines[0], Does.Contain(DisplayUnits.Money(5_000.0)));
        }
    }
}
