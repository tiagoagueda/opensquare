using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Accessibility;
using OpenSquare.Core.Routing;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>Stations off level crossings and the line refusal that says the most (issue #881); stops on decks reached by the deck's pavement (issue #824).</summary>
    public class StationStopRulesTests
    {
        // A platform 160 m long and 4 m wide along x, at the origin, 0 m up.
        static bool Crossed(IReadOnlyList<(float x, float y, float z)> street, float halfWidth = 4f) =>
            StationRules.StreetCrossesPlatform(0f, 0f, 0f, 1f, 2f, 80f, 0f, street, halfWidth);

        [Test]
        public void AStreetOnTheLevelAcrossThePlatformRefusesTheStation()
        {
            var across = new List<(float, float, float)> { (10f, 0f, -20f), (10f, 0f, 0f), (10f, 0f, 20f) };
            Assert.That(Crossed(across), Is.True);
            Assert.That(StationRules.PlatformCrossedMessage, Is.EqualTo("A street crosses its platform: place the station clear of the level crossing."),
                "the reason the cursor gives before the click (#632)");
        }

        [Test]
        public void AStreetClearOfOrFarAboveThePlatformDoesNot()
        {
            var beside = new List<(float, float, float)> { (100f, 0f, -20f), (100f, 0f, 20f) };
            Assert.That(Crossed(beside), Is.False, "past the platform's end");
            var bridge = new List<(float, float, float)> { (10f, 12f, -20f), (10f, 12f, 0f), (10f, 12f, 20f) };
            Assert.That(Crossed(bridge), Is.False, "a bridge 12 m above passes over it");
            var tunnel = new List<(float, float, float)> { (10f, -9f, 0f) };
            Assert.That(Crossed(tunnel), Is.False, "a tunnel under it");
            var edge = new List<(float, float, float)> { (50f, 0f, 5f) };
            Assert.That(Crossed(edge, 2f), Is.False, "the street's edge is 3 m from the platform's");
            Assert.That(Crossed(edge, 4f), Is.True, "a wider street whose kerb reaches the platform");
        }

        [Test]
        public void ARefusedLineGivesTheReasonOfTheVehicleThatGotFurthest()
        {
            var refusal = new LineRefusal();
            Assert.That(refusal.Reason, Is.Null);
            refusal.Offer("cannot get from the depot to stop 1", 0);   // the default gauge cannot even leave the depot
            refusal.Offer("cannot get from stop 1 to stop 2", 1);       // the Iberian-gauge train gets as far as the crossing
            refusal.Offer("cannot get from the depot to stop 1", 0);
            Assert.That(refusal.Reason, Is.EqualTo("cannot get from stop 1 to stop 2"));
            Assert.That(refusal.Reached, Is.EqualTo(1));
        }

        [Test]
        public void TheFirstReasonStandsWhenNoVehicleGotFurther()
        {
            var refusal = new LineRefusal();
            refusal.Offer("first", 2);
            refusal.Offer("second", 2);
            refusal.Offer("third", 1);
            Assert.That(refusal.Reason, Is.EqualTo("first"));
        }

        [Test]
        public void AReasonThatNamesTheCauseComesBeforeOneThatDoesNotAsFarAlong()
        {
            var refusal = new LineRefusal();
            Assert.That(refusal.Offer("no way from the depot", 0), Is.True);   // a tram of another gauge than the track's
            Assert.That(refusal.Offer("too steep from the depot", 0, true), Is.True, "the one of its gauge says why (#1339)");
            Assert.That(refusal.Offer("too steep for another too", 0, true), Is.False, "the first of those stands");
            Assert.That(refusal.Offer("no way from the depot", 0), Is.False);
            Assert.That(refusal.Reason, Is.EqualTo("too steep from the depot"));
            Assert.That(refusal.Offer("no way from stop 1", 1), Is.True, "further along still comes first");
            Assert.That(refusal.Offer("too steep from the depot", 0, true), Is.False);
            Assert.That(refusal.Reason, Is.EqualTo("no way from stop 1"));
        }

        /// <summary>A street on the ground along z = 0 (x 0 to 300) and a deck along z = 10, 20 m up (x 0 to 300), not joined.</summary>
        static TravelGraph StreetAndDeck(out int[] ground, out int[] deck)
        {
            var g = new TravelGraph();
            ground = new int[4];
            deck = new int[4];
            for (int i = 0; i < 4; i++)
            {
                ground[i] = g.AddNode(100f * i, 0f, true, 0f);
                deck[i] = g.AddNode(100f * i, 10f, true, 20f);
            }

            for (int i = 0; i < 3; i++)
            {
                g.AddBothWays(ground[i], ground[i + 1], 80f);
                g.AddBothWays(deck[i], deck[i + 1], 80f);
            }

            return g;
        }

        [Test]
        public void AWalkToAStopOnADeckStartsFromTheDecksPavementNotTheGroundBelow()
        {
            TravelGraph g = StreetAndDeck(out int[] ground, out int[] deck);
            var walks = new StopWalks(g);
            float reach = TransitModes.WalkReachMetres(TransitMode.Bus);

            // A stop 20 m up, 5 m from the street under it and 5 m from the deck's pavement.
            StopWalks.Walk onDeck = walks.From(100f, 5f, reach, 20f);
            Assert.That(onDeck.Nodes, Has.Member(deck[1]));
            Assert.That(onDeck.Nodes, Has.No.Member(ground[1]), "the street 20 m below is not walked up to");

            // The same place taken as a stop on the ground (no height asked): the nearer street.
            StopWalks.Walk onGround = walks.From(100f, 0.5f, reach);
            Assert.That(onGround.Nodes, Has.Member(ground[1]));
        }

        [Test]
        public void ADeckStopWithNoWalkwayAtItsLevelIsNotCutOff()
        {
            var g = new TravelGraph();
            int a = g.AddNode(0f, 0f, true, 0f);
            int b = g.AddNode(100f, 0f, true, 0f);
            g.AddBothWays(a, b, 80f);
            StopWalks.Walk walk = new StopWalks(g).From(10f, 5f, 400f, 20f);
            Assert.That(walk.Nodes, Has.Member(a), "the nearest nodes stand when none is at its level");
        }

        [Test]
        public void AGroundStopUnderADeckStopIsNotAStepAway()
        {
            Assert.That(StationRules.StepsBetween(float.NaN, float.NaN, 20f), Is.True, "two stops on the ground");
            Assert.That(StationRules.StepsBetween(float.NaN, 20f, 20f), Is.False, "from the ground to a deck 20 m up");
            Assert.That(StationRules.StepsBetween(20f, 20.5f, 30f), Is.True, "two stops on the same deck");
            Assert.That(StationRules.StepsBetween(20f, 40f, 30f), Is.False, "two decks one above the other");

            // In the route graph: the stop on the street and the one on the deck over it are linked by no direct transfer.
            TravelGraph walk = StreetAndDeck(out _, out _);
            var lines = new TransitGraph();
            lines.AddStop(1, 100f, 2f);
            lines.AddStop(2, 100f, 8f, 20f);
            RouteGraph routes = RouteGraphBuilder.Build(walk, null, null, lines);
            int transfers = 0;
            for (int n = 0; n < routes.NodeCount; n++)
            {
                if (routes.Layer(n) != RouteLayer.Stop) continue;
                routes.EdgesFrom(n, out int start, out int end);
                for (int e = start; e < end; e++)
                {
                    if (routes.Layer(routes.Edge(e).To) == RouteLayer.Stop) transfers++;
                }
            }

            Assert.That(transfers, Is.EqualTo(0), "from the deck to the street under it is by the walkways, not through the air");
        }
    }
}
