using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The commands that build funiculars and cable cars that bend (issue
    /// #1144): what they carry, and that a hostile number of bends is refused
    /// before any planning.
    /// </summary>
    public class BendingMoverCommandTests
    {
        [Test]
        public void AFunicularCarriesItsBendsAndRefusesTooMany()
        {
            var straight = new PlaceFunicularCommand("funicular.street", new float3(0, 0, 0), new float3(0, 40, 260), true);
            Assert.That(straight.Bends, Is.Not.Null);
            Assert.That(straight.Bends.Length, Is.EqualTo(0));
            Assert.That(straight.Validate(), Is.Null);

            var bent = new PlaceFunicularCommand("funicular.street", new float3(0, 0, 0), new float3(100, 0, 100), new[] { new float3(100, 0, 0) }, true);
            Assert.That(bent.Bends, Is.EqualTo(new[] { new float3(100, 0, 0) }));
            Assert.That(bent.Validate(), Is.Null);

            float3[] many = Enumerable.Range(0, PlaceFunicularCommand.MaxBends + 1).Select(i => new float3(i, 0, i)).ToArray();
            var hostile = new PlaceFunicularCommand("funicular.street", new float3(0, 0, 0), new float3(100, 0, 100), many, true);
            Assert.That(hostile.Validate(), Is.Not.Null);
            Assert.That(CommandLimits.Problem(hostile), Is.Not.Null);
        }

        [Test]
        public void ACableCarSaysWhichPointsAreBendsAndRefusesTooMany()
        {
            float3[] points = { new float3(0, 0, 0), new float3(0, 0, 600), new float3(300, 0, 1100) };
            var stations = new AddCableCarLineCommand("cable.gondola", points, true);
            Assert.That(stations.IsStation(), Is.EqualTo(new[] { true, true, true }), "an older command: every point a station");

            var bend = new AddCableCarLineCommand("cable.gondola", points, new[] { false, true, false }, true);
            Assert.That(bend.IsStation(), Is.EqualTo(new[] { true, false, true }));
            Assert.That(bend.Validate(), Is.Null);

            float3[] many = Enumerable.Range(0, AddCableCarLineCommand.MaxPoints + 1).Select(i => new float3(0, 0, i * 200)).ToArray();
            var hostile = new AddCableCarLineCommand("cable.gondola", many, null, true);
            Assert.That(hostile.Validate(), Is.Not.Null);
            Assert.That(CommandLimits.Problem(hostile), Is.Not.Null);
        }
    }
}
