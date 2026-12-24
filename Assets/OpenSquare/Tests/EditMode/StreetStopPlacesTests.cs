using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Drawn street stops beside each other in the game (#1401, #1402): a median used from both sides, the ramps a new
    /// crossing keeps off, a drawn platform's own length, and a bus stop on a median beside tram track. The rules are
    /// tested in .NET (<c>StreetStopOverlapTests</c>).
    /// </summary>
    public class StreetStopPlacesTests
    {
        [SetUp]
        [TearDown]
        public void Reset() => PlatformRules.Current = null;

        /// <summary>The street runs along +x from here: metres along it start here, and its right is −z.</summary>
        const float Start = -500f;

        static void Street(TrafficTestWorld w, CrossSection section) =>
            w.Apply(new BuildRoadCommand(Bezier3.Line(new float3(Start, 0f, 0f), new float3(500f, 0f, 0f)), section));

        static Entity Draw(TrafficTestWorld w, float from, float to, float across, StreetStopServes serves)
        {
            var command = new DrawStreetStopCommand(new float3(Start + (from + to) * 0.5f, 0f, -across), from, to, across, serves, true, true, true, false);
            Assert.That(command.Validate(), Is.Null);
            w.Apply(command);
            Assert.That(command.Reason, Is.Null, $"drawn at {from} to {to}, {across} across");
            return command.Stop;
        }

        [Test]
        public void AMedianBuswayTakesAStopOnEachSide()
        {
            using var w = new TrafficTestWorld("Median both sides");
            Street(w, RoadPresets.Get(RoadPresets.BusRapidTransitAvenue));
            StreetStop forward = w.Em.GetComponentData<StreetStop>(Draw(w, 400f, 440f, 1.5f, StreetStopServes.Buses));
            StreetStop backward = w.Em.GetComponentData<StreetStop>(Draw(w, 400f, 440f, -1.5f, StreetStopServes.Buses));
            Assert.That(forward.Layout, Is.EqualTo(StreetStopLayout.Median));
            Assert.That(backward.Layout, Is.EqualTo(StreetStopLayout.Median));
            Assert.That(backward.Side, Is.EqualTo(-forward.Side));

            var third = new DrawStreetStopCommand(new float3(Start + 420f, 0f, -1.5f), 405f, 435f, 1.5f, StreetStopServes.Buses, true, true, true, false);
            w.Apply(third);
            Assert.That(third.Reason, Is.EqualTo(StreetStopPlan.Overlaps), "that side is taken");
        }

        [Test]
        public void ADrawnIslandIsAsLongAsDrawnAndKeepsItsRampsFree()
        {
            using var w = new TrafficTestWorld("Drawn length");
            Street(w, RoadPresets.Get(RoadPresets.TramAvenue));
            // The far one first: each new crossing splits the street beyond its stop.
            foreach ((float from, float to) in new[] { (640f, 700f), (400f, 412f) })
            {
                Entity stop = Draw(w, from, to, 4.5f, StreetStopServes.Trams);
                StreetStop drawn = w.Em.GetComponentData<StreetStop>(stop);
                Assert.That(drawn.Layout, Is.EqualTo(StreetStopLayout.Island));
                Assert.That(TransportEditor.StopLayout(w.Em, stop, out Entity street, out float t), Is.Not.Null);
                Assert.That(TransportEditor.PlatformLength(w.Em, stop, street, t, TransportEditor.LongestTrams(w.Em)), Is.EqualTo(drawn.Length),
                    "the model and the lanes go by one length");
                Assert.That(drawn.Length, Is.EqualTo(to - from).Within(0.1f));

                float ramp = TransportEditor.StreetStopRampMetres(w.Em, stop);
                Assert.That(ramp, Is.GreaterThan(3f));
                IslandStreetEnds ends = TransportEditor.IslandEndsOf(w.Em, drawn.Segment);
                Assert.That(ends.Keep.Count, Is.EqualTo(1));
                Assert.That(ends.Keep[0].from, Is.EqualTo(drawn.From - ramp).Within(1e-3f), "a new crossing keeps off the ramps");
                Assert.That(ends.Keep[0].to, Is.EqualTo(drawn.To + ramp).Within(1e-3f));
            }
        }

        [Test]
        public void ABusMedianBesideTramTrackIsABusStop()
        {
            const LaneDirection F = LaneDirection.Forward, B = LaneDirection.Backward, Both = LaneDirection.Both;
            var section = new CrossSection("test.busmedian", "Bus median beside track", RoadClass.Arterial, 50f / 3.6f, new[]
            {
                new LaneSpec(LaneType.Sidewalk, Both, 3f), new LaneSpec(LaneType.Driving, B, 3.25f), new LaneSpec(LaneType.Median, Both, 2f),
                new LaneSpec(LaneType.LightRail, B, 3.2f, Surface.Setts), new LaneSpec(LaneType.LightRail, F, 3.2f, Surface.Setts),
                new LaneSpec(LaneType.Median, Both, 2f), new LaneSpec(LaneType.Driving, F, 3.25f), new LaneSpec(LaneType.Sidewalk, Both, 3f),
            });
            using var w = new TrafficTestWorld("Bus median beside track");
            Street(w, section);
            Entity stop = Draw(w, 400f, 430f, 5.5f, StreetStopServes.Buses);
            Assert.That(w.Em.GetComponentData<StreetStop>(stop).Layout, Is.EqualTo(StreetStopLayout.Median));
            Assert.That(TransportEditor.BusesCallAt(w.Em, stop), Is.True, "bus lines may call there");
            Assert.That(TransportEditor.OnIsland(w.Em, stop), Is.False);
            Assert.That(TransportEditor.BesideTramTrack(w.Em, stop), Is.False, "trams do not");
            Assert.That(TransportEditor.StopsInStreets(w.Em), Is.Empty, "and the lanes are not bent round a tram island");
        }
    }
}
