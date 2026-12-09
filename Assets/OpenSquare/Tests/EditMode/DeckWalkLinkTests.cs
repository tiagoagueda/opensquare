using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Accessibility;
using OpenSquare.Core.Services;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests.EditMode
{
    /// <summary>
    /// The walking network's link from the ground to a deck (issue #824, M13 wave 6 lane B): a street on the ground
    /// whose end carries on as a viaduct rising 12 m over 400 m, a node every 100 m as the walking graph has them. A person
    /// walks to a stop or a door on the deck along the street and up the deck's own pavement, and the street that
    /// passes under the deck is no way up.
    /// </summary>
    public class DeckWalkLinkTests
    {
        const float Rise = 12f;

        /// <summary>
        /// Street nodes at x 0 to 1000 (y 0), deck nodes at x 1100 to 1400 (y 3 to 12), all joined; and a second street
        /// across at x 1250 (z -300 to 300, y 0) that passes under the deck and is joined to nothing else.
        /// </summary>
        static TravelGraph Approach(out int[] ground, out int[] deck, out int[] under)
        {
            var g = new TravelGraph();
            ground = new int[11];
            deck = new int[4];
            under = new int[3];
            float block = 100f / TravelSearch.WalkSpeed;
            for (int i = 0; i <= 10; i++)
            {
                ground[i] = g.AddNode(100f * i, 0f, true, 0f);
                if (i > 0) g.AddBothWays(ground[i - 1], ground[i], block);
            }

            int previous = ground[10];
            for (int i = 0; i < 4; i++)
            {
                deck[i] = g.AddNode(1100f + 100f * i, 0f, true, Rise * (i + 1) / 4f);
                g.AddBothWays(previous, deck[i], block);
                previous = deck[i];
            }

            for (int i = 0; i < 3; i++)
            {
                under[i] = g.AddNode(1250f, -300f + 300f * i, true, 0f);
                if (i > 0) g.AddBothWays(under[i - 1], under[i], 300f / TravelSearch.WalkSpeed);
            }

            return g;
        }

        static readonly float Reach = TransitModes.WalkReachMetres(TransitMode.Bus);

        [Test]
        public void AStopOnTheDeckIsWalkedFromTheDeckAndTheWalkComesDownToTheGround()
        {
            TravelGraph g = Approach(out int[] ground, out int[] deck, out int[] under);
            var walks = new StopWalks(g);

            // A stop 6 m up on the deck, 12 m beside it, over the street that crosses under.
            StopWalks.Walk walk = walks.From(1250f, 12f, Reach, 6f);
            Assert.That(walk, Is.Not.Null);
            Assert.That(walk.Nodes, Has.Member(deck[1]), "the deck's own pavement at its level");
            Assert.That(walk.Nodes, Has.No.Member(under[1]), "the street under the deck is not a start, 6 m below");
            Assert.That(walk.Nodes, Has.Member(ground[10]), "the walk goes down the deck to the street where the deck meets the ground");
            Assert.That(walk.Nodes, Has.Member(ground[9]), "and on along the street");
            Assert.That(walk.Nodes, Has.No.Member(under[0]), "the street under the deck joins nothing: no way up from it");
        }

        [Test]
        public void ADeckStopServesTheHomesAlongTheStreetItsDeckJoins()
        {
            TravelGraph g = Approach(out _, out _, out _);
            var stops = new List<(float x, float z)> { (1250f, 12f) };
            var sites = new List<ServiceSite>
            {
                new ServiceSite { Key = ServiceSite.KeyOf(900f, 10f), X = 900f, Z = 10f, Households = 2, Residents = 5 },
            };

            var catchment = new StopCatchment();
            catchment.Count(stops, new List<float> { 6f }, Reach, null, sites, new StopWalks(g));
            Assert.That(catchment.AlongStreets(0), Is.True);
            Assert.That(catchment.Households, Is.EqualTo(2), "350 m of street and deck from the stop, so passengers can walk to it");
        }
    }
}
