using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Services;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests.EditMode
{
    /// <summary>The walking catchments shown while a line is drawn (issue #724).</summary>
    public class StopCatchmentTests
    {
        static ServiceSite Home(float x, int households = 1, int residents = 2) =>
            new ServiceSite { Key = ServiceSite.KeyOf(x, 0f), X = x, Households = households, Residents = residents };

        [Test]
        public void HomesWithinAWalkAreCountedOnceAndNewOnesApart()
        {
            var sites = new List<ServiceSite> { Home(100f, 3, 7), Home(450f), Home(1_400f), Home(5_000f) };
            var stops = new List<(float x, float z)> { (0f, 0f), (200f, 0f), (1_000f, 0f) };
            var served = new List<StopCatchment.Served> { new StopCatchment.Served(600f, 0f, 200f) };

            var catchment = new StopCatchment();
            catchment.Count(stops, TransitModes.WalkReachMetres(TransitMode.Bus), served, sites);

            Assert.That(catchment.Households, Is.EqualTo(5), "the home near two stops counts once; the far one not at all");
            Assert.That(catchment.Residents, Is.EqualTo(11));
            Assert.That(catchment.NewHouseholds, Is.EqualTo(4), "an open line's stop reaches the home at 450 m");
            Assert.That(catchment.NewResidents, Is.EqualTo(9));
            Assert.That(catchment.Newly.Count, Is.EqualTo(2));
        }

        [Test]
        public void AFartherWalkReachesMoreAndNoStopsReachNobody()
        {
            var sites = new List<ServiceSite> { Home(800f) };
            var stops = new List<(float x, float z)> { (0f, 0f) };
            var catchment = new StopCatchment();
            catchment.Count(stops, TransitModes.WalkReachMetres(TransitMode.Bus), null, sites);
            Assert.That(catchment.Households, Is.Zero);
            catchment.Count(stops, TransitModes.WalkReachMetres(TransitMode.Metro), null, sites);
            Assert.That(catchment.NewHouseholds, Is.EqualTo(1));
            catchment.Count(new List<(float x, float z)>(), 900f, null, sites);
            Assert.That(catchment.Households, Is.Zero);
            Assert.That(catchment.Newly, Is.Empty);
        }

        [Test]
        public void AStopOnADeckIsWalkedFromAtItsOwnLevel()
        {
            // A street on the ground (y 0) and, above its middle, a deck (y 20) that goes only the other way.
            var g = new OpenSquare.Core.Accessibility.TravelGraph();
            int w = g.AddNode(-200f, 0f, true, 0f), m = g.AddNode(0f, 0f, true, 0f), e = g.AddNode(200f, 0f, true, 0f);
            int deck = g.AddNode(0f, 10f, true, 20f), deckEnd = g.AddNode(-300f, 10f, true, 20f);
            float block = 200f / OpenSquare.Core.Accessibility.TravelSearch.WalkSpeed;
            g.AddBothWays(w, m, block);
            g.AddBothWays(m, e, block);
            g.AddBothWays(deck, deckEnd, 300f / OpenSquare.Core.Accessibility.TravelSearch.WalkSpeed);
            var sites = new List<ServiceSite> { Home(200f) };
            var stops = new List<(float x, float z)> { (0f, 10f) };
            float reach = TransitModes.WalkReachMetres(TransitMode.Bus);

            var ground = new StopCatchment();
            ground.Count(stops, new List<float> { float.NaN }, reach, null, sites, new StopWalks(g));
            Assert.That(ground.Households, Is.EqualTo(1), "from the ground the street is walked");

            var onDeck = new StopCatchment();
            onDeck.Count(stops, new List<float> { 20f }, reach, null, sites, new StopWalks(g));
            Assert.That(onDeck.Households, Is.Zero, "from the deck only the deck is walked, and it leads away");
        }
    }
}
