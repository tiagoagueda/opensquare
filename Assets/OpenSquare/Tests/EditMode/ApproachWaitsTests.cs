using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Traffic;

namespace OpenSquare.Tests
{
    /// <summary>Each road's wait at a junction, and the incidents near a place, for the road and junction cards (issue #411). Plain .NET.</summary>
    public sealed class ApproachWaitsTests
    {
        [Test]
        public void ALanesWaitIsTheMeanOfWhatItsVehiclesWaited()
        {
            var waits = new ApproachWaits(4);
            waits.Record(1, 10 * SimConstants.TicksPerSecond);
            waits.Record(1, 20 * SimConstants.TicksPerSecond);
            (int count, float mean) = waits.At(1);
            Assert.That(count, Is.EqualTo(2));
            Assert.That(mean, Is.EqualTo(15f).Within(1e-3f));
            Assert.That(waits.At(0), Is.EqualTo((0, 0f)), "a lane nobody came from");
        }

        [Test]
        public void AnApproachAddsUpItsLanesOnceEach()
        {
            var waits = new ApproachWaits(4);
            waits.Record(0, 30 * SimConstants.TicksPerSecond);
            waits.Record(2, 0);
            waits.Record(3, 99 * SimConstants.TicksPerSecond);
            (int count, float mean) = waits.Sum(new[] { 0, 2, 2, 0 });
            Assert.That(count, Is.EqualTo(2));
            Assert.That(mean, Is.EqualTo(15f).Within(1e-3f));
        }

        [Test]
        public void LanesOutsideTheNetworkAndNegativeWaitsAreIgnored()
        {
            var waits = new ApproachWaits(2);
            waits.Record(-1, 50);
            waits.Record(5, 50);
            waits.Record(0, -50);
            Assert.That(waits.Sum(new[] { -1, 0, 1, 5 }), Is.EqualTo((1, 0f)));
        }

        [Test]
        public void IncidentsCountWhereTheyAreNearAnyPointAndTheWorstAreTold()
        {
            var records = new[]
            {
                new AccidentRecord(0f, 0f, RoadIncidentKind.Crash, RoadIncidentSeverity.DamageOnly, 1),
                new AccidentRecord(50f, 2f, RoadIncidentKind.Crash, RoadIncidentSeverity.Injury, 2),
                new AccidentRecord(100f, 0f, RoadIncidentKind.Crash, RoadIncidentSeverity.Fatal, 3),
                new AccidentRecord(51f, 0f, RoadIncidentKind.FloodStall, RoadIncidentSeverity.DamageOnly, 4),
                new AccidentRecord(500f, 0f, RoadIncidentKind.Crash, RoadIncidentSeverity.Fatal, 5),
            };

            AccidentsNear near = AccidentsNear.Of(records, new[] { (0f, 0f), (50f, 0f), (100f, 0f) }, 5f);
            Assert.That(near.Count, Is.EqualTo(4));
            Assert.That(near.Crashes, Is.EqualTo(3));
            Assert.That(near.WithInjuries, Is.EqualTo(2));
            Assert.That(near.Fatal, Is.EqualTo(1));
            Assert.That(AccidentsNear.Of(records, new (float, float)[0], 5f).Count, Is.Zero, "no place, nothing near it");
        }
    }
}
