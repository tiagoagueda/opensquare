using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Accessibility;
using OpenSquare.Core.Routing;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Issue #824, CI's bus-stop-service check: people living by a street ride a line from a stop on it to a stop on a
    /// viaduct, as the check's trip planner probe asks (walking weighs 20 times as much), at the check's own points.
    /// </summary>
    public class DeckStopJourneyTests
    {
        // CI run 636's start point: the check's points are metres from it.
        const float OriginX = 546f;
        const float OriginZ = 334f;
        const float DeckHeight = 14f;

        /// <summary>
        /// As the check builds it, shifted by the start point: a street along z 850 from 300 to 1000 on the ground, then a
        /// viaduct on to 1400 that is 14 m up from 1100; stops at 400 (street), 1150 and 1300 (deck), 12 m off the road.
        /// </summary>
        static RouteGraph City()
        {
            var walk = new TravelGraph();
            int previous = -1;
            for (float x = 300f; x <= 1400.5f; x += 50f)
            {
                float y = x <= 1000f ? 0f : System.Math.Min(DeckHeight, (x - 1000f) * DeckHeight / 100f);
                int n = walk.AddNode(OriginX + x, OriginZ + 850f, true, y);
                if (previous >= 0) walk.AddBothWays(previous, n, 50f / TravelSearch.WalkSpeed);
                previous = n;
            }

            var lines = new TransitGraph();
            lines.AddStop(1, OriginX + 400f, OriginZ + 862f);
            lines.AddStop(2, OriginX + 1150f, OriginZ + 862f, DeckHeight);
            lines.AddStop(3, OriginX + 1300f, OriginZ + 862f, DeckHeight);
            var def = new TransitLine { Id = 1, Mode = TransitMode.Bus, Shape = LineShape.TwoWay };
            def.Outbound.AddRange(new long[] { 1, 2, 3 });
            int legs = def.RoundStops().Count;
            lines.AddLine(TransitGraph.Line.Of(def, Enumerable.Repeat(60f, legs).ToList(), Enumerable.Repeat(400f, legs).ToList(), 300));
            return RouteGraphBuilder.Build(walk, null, null, lines);
        }

        /// <summary>The probe's costs (TransitDemandSystem.ProbeJourney): a person's, with walking 20 times as heavy.</summary>
        static RouteCosts ProbeCosts()
        {
            var costs = new RouteCosts();
            costs.WalkWeight *= 20f;
            return costs;
        }

        [Test]
        public void APersonFromTheHomesRidesTheLineToTheDeckStop()
        {
            var search = new RouteSearch(City());
            var q = new RouteQuery(OriginX + 350f, OriginZ + 850f, OriginX + 1300f, OriginZ + 862f, RouteModes.Walk | RouteModes.Transit) { ToHeight = DeckHeight };
            Journey journey = search.Find(q, ProbeCosts())?.ToJourney();

            Assert.That(journey, Is.Not.Null, "the best way rides the line");
            Assert.That(journey.BoardStops[0], Is.EqualTo(1L));
            Assert.That(journey.AlightStops[journey.AlightStops.Count - 1], Is.EqualTo(3L), "off at the deck stop");
        }

        [Test]
        public void TheSameTripAskedAtGroundHeightStillRidesToTheDeckStop()
        {
            var search = new RouteSearch(City());
            var q = new RouteQuery(OriginX + 350f, OriginZ + 850f, OriginX + 1300f, OriginZ + 862f, RouteModes.Walk | RouteModes.Transit);
            Journey journey = search.Find(q, ProbeCosts())?.ToJourney();

            Assert.That(journey, Is.Not.Null);
            Assert.That(journey.AlightStops[journey.AlightStops.Count - 1], Is.EqualTo(3L));
        }

        [Test]
        public void TheChecksPointsTakenAsWorldPositionsRideNothing()
        {
            // CI runs 601 to 636: expect-bus-journey passed the script's points to the planner without the start point,
            // 570 m away from the homes and 620 m from the deck stop, so the planner found no way and the step failed with
            // "the best way rides nothing". The step now takes its points as every other step does.
            var search = new RouteSearch(City());
            var q = new RouteQuery(350f, 850f, 1300f, 862f, RouteModes.Walk | RouteModes.Transit);

            Assert.That(search.Find(q, ProbeCosts()), Is.Null);
        }
    }
}
