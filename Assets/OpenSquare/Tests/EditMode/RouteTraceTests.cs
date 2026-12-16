using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Traffic;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Route tracing (#666): vehicles seen on a road are counted once each, with
    /// the trips they stand for, along their way ahead and behind, through the
    /// traced junction's turns, by kind, and at their ends in a 100 m grid.
    /// </summary>
    public class RouteTraceTests
    {
        [Test]
        public void EachVehicleCountsOnceWithItsWeight()
        {
            var trace = new RouteTrace();
            Assert.That(trace.Add(7, 3, TraceKind.Work, new[] { 10, 11, 12 }, new[] { 4, 5 }), Is.True);
            Assert.That(trace.Add(7, 3, TraceKind.Work, new[] { 10, 11, 12 }, new[] { 4, 5 }), Is.False, "seen again on the next look");
            Assert.That(trace.Add(8, 1, TraceKind.Freight, new[] { 10, 13, 13 }, null), Is.True);

            Assert.That(trace.Vehicles, Is.EqualTo(2));
            Assert.That(trace.Trips, Is.EqualTo(4));
            Assert.That(trace.Sampled, Is.True, "a vehicle stood for three trips");
            Assert.That(trace.Count(TraceKind.Work), Is.EqualTo(3));
            Assert.That(trace.Count(TraceKind.Freight), Is.EqualTo(1));
            Assert.That(trace.Count(TraceKind.School), Is.EqualTo(0));
            Assert.That(trace.Ahead[10], Is.EqualTo(4));
            Assert.That(trace.Ahead[11], Is.EqualTo(3));
            Assert.That(trace.Ahead[13], Is.EqualTo(1), "a lane twice in one route counts once");
            Assert.That(trace.Behind[4], Is.EqualTo(3));
            Assert.That(trace.Behind.ContainsKey(13), Is.False);
            Assert.That(trace.Busiest, Is.EqualTo(4));
            Assert.That(trace.Add(9, 0, TraceKind.Service, null, null), Is.True);
            Assert.That(trace.Trips, Is.EqualTo(5), "a weight of 0 counts as one trip");

            trace.Clear();
            Assert.That(trace.Vehicles, Is.EqualTo(0));
            Assert.That(trace.Ahead, Is.Empty);
            Assert.That(trace.Sampled, Is.False);
            Assert.That(trace.Add(7, 1, TraceKind.Work, null, null), Is.True, "cleared: seen afresh");
        }

        [Test]
        public void JunctionTurnsAreCountedByTheVehiclesThatTookThem()
        {
            var trace = new RouteTrace();
            trace.Add(1, 2, TraceKind.Work, new[] { 100, 501 }, null, turn: 501);
            trace.Add(2, 1, TraceKind.Shopping, new[] { 100, 502 }, null, turn: 502);
            trace.Add(3, 1, TraceKind.Leisure, new[] { 100, 501 }, null, turn: 501);
            trace.Add(4, 1, TraceKind.Leisure, new[] { 100 }, null);
            Assert.That(trace.Turns[501], Is.EqualTo(3));
            Assert.That(trace.Turns[502], Is.EqualTo(1));
            Assert.That(trace.Turns.Count, Is.EqualTo(2));
        }

        [Test]
        public void EndsAreSummedInAHundredMetreGrid()
        {
            var trace = new RouteTrace();
            trace.Add(1, 2, TraceKind.Work, null, null, -1, new TracePlace(TraceEnd.Home, 10f, 10f), new TracePlace(TraceEnd.Work, 510f, 10f));
            trace.Add(2, 1, TraceKind.Work, null, null, -1, new TracePlace(TraceEnd.Home, 40f, 70f), new TracePlace(TraceEnd.Work, 520f, 20f));
            trace.Add(3, 1, TraceKind.Work, null, null, -1, new TracePlace(TraceEnd.Home, 150f, 10f), new TracePlace(TraceEnd.Edge, 0f, 3999f));

            var discs = trace.Discs();
            Assert.That(discs.Count, Is.EqualTo(4));
            TraceDisc homes = discs.Single(d => d.Kind == TraceEnd.Home && d.X < 100f);
            Assert.That(homes.Origin, Is.True);
            Assert.That(homes.Count, Is.EqualTo(3));
            Assert.That(homes.X, Is.EqualTo((10f * 2 + 40f) / 3).Within(1e-4), "the mean place, weighted");
            Assert.That(homes.Z, Is.EqualTo((10f * 2 + 70f) / 3).Within(1e-4));
            TraceDisc work = discs.Single(d => d.Kind == TraceEnd.Work);
            Assert.That(work.Origin, Is.False);
            Assert.That(work.Count, Is.EqualTo(3));
            Assert.That(discs[0].Count, Is.GreaterThanOrEqualTo(discs[discs.Count - 1].Count), "the most first");
            Assert.That(trace.Discs().Select(d => (d.X, d.Z, d.Kind)), Is.EqualTo(discs.Select(d => (d.X, d.Z, d.Kind))), "always in the same order");
        }

        [Test]
        public void ATraceKeepsAtMostItsVehicles()
        {
            var trace = new RouteTrace();
            for (int i = 0; i < RouteTrace.MaxVehicles; i++) Assert.That(trace.Add(i, 1, TraceKind.Service, null, null), Is.True);
            Assert.That(trace.Full, Is.True);
            Assert.That(trace.Add(RouteTrace.MaxVehicles, 1, TraceKind.Service, null, null), Is.False);
            Assert.That(trace.Vehicles, Is.EqualTo(RouteTrace.MaxVehicles));
        }

        [Test]
        public void WidthsAndTheWayBehind()
        {
            Assert.That(RouteTrace.HalfWidth(100, 100, 0.5f, 5f), Is.EqualTo(5f));
            Assert.That(RouteTrace.HalfWidth(25, 100, 0.5f, 5f), Is.EqualTo(2.75f).Within(1e-5));
            Assert.That(RouteTrace.HalfWidth(0, 100, 0.5f, 5f), Is.EqualTo(0.5f));
            Assert.That(RouteTrace.BehindReachesOrigin(0f, 0f, 100f, 0f), Is.True);
            Assert.That(RouteTrace.BehindReachesOrigin(0f, 0f, 300f, 0f), Is.False, "routed again on the way: the start is not known");
        }
    }
}
