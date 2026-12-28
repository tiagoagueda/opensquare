using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Transport;
using OpenSquare.UI;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>What lorries on trains and the tools in hand tell the cards and the lines round dangerous goods (#1363).</summary>
    public class LoadAboardTests
    {
        [Test]
        public void EachLorryOfAShipmentKnowsItsOwnLoad()
        {
            var shuttles = new CarShuttles();
            var places = new List<ShuttleVehicle[]> { new[] { ShuttleVehicle.Lorry }, new[] { ShuttleVehicle.Lorry } };
            shuttles.Keep(7, new ShuttleTrain(places), 0f, 0f, 2000f, 0f, 120f, 130f, 600, 0);
            var journeys = new CarShuttleJourneys();
            GoodDef fuel = FreightFixtures.Good("fuel");
            void Start(long shipment) => journeys.StartLorry(shuttles, shipment, DeliveryVehicle.ArticulatedLorry, 60f, 7, 0, float2.zero, float2.zero, new float2(2000f, 0f), 10f, 1);
            Start(5);
            journeys.Carries(5, fuel, 25_000);
            Start(5);
            journeys.Carries(5, fuel, 20_000);
            Start(6);
            journeys.Carries(9, fuel, 1);
            var loads = new List<(string, long)>();
            foreach (ShuttleJourney j in journeys.Journeys.Values) loads.Add((j.Good?.Id, j.LoadKg));
            Assert.That(loads, Is.EqualTo(new[] { ("fuel", 25_000L), ("fuel", 20_000L), ((string)null, 0L) }), "the last was not that shipment's");
        }

        [Test]
        public void LinesAreShownForToolsThatBuild()
        {
            bool building = false;
            Assert.That(Hud.Builds(new HudTool { Group = "Roads" }), Is.True);
            Assert.That(Hud.Builds(new HudTool { Group = "Zoning" }), Is.True);
            Assert.That(Hud.Builds(new HudTool { Group = "Terrain" }), Is.False);
            Assert.That(Hud.Builds(new HudTool { Group = "Props" }), Is.False, "the forest brush");
            Assert.That(Hud.Builds(new HudTool { Group = "Roads", PutsUpBuildings = () => false }), Is.False, "one that paints speed limits");
            var single = new HudTool { Group = "Props", PutsUpBuildings = () => building };
            Assert.That(Hud.Builds(single), Is.False, "a bench in hand");
            building = true;
            Assert.That(Hud.Builds(single), Is.True, "a landmark in hand");
        }
    }
}
