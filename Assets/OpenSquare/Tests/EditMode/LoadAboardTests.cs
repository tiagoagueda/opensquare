using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Transport;
using OpenSquare.UI;
using Unity.Entities;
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
        public void ALorrysLoadsAreSavedAndAnOlderSaveHasOneRealLorrysLoad()
        {
            GoodsCatalog before = EconomySession.Catalog;
            IFiscalRules rules = EconomySession.Rules;
            using var world = new World("lorry loads");
            try
            {
                EconomySession.Prepare(FreightFixtures.Goods, null);
                var shuttles = new CarShuttles();
                shuttles.Keep(7, new ShuttleTrain(new List<ShuttleVehicle[]> { new[] { ShuttleVehicle.Lorry } }), 0f, 0f, 2000f, 0f, 120f, 130f, 600, 0);
                var journeys = new CarShuttleJourneys();
                journeys.StartLorry(shuttles, 5, DeliveryVehicle.ArticulatedLorry, 60f, 7, 0, float2.zero, float2.zero, new float2(2000f, 0f), 10f, 1);
                journeys.Carries(5, FreightFixtures.Good("fuel"), 18_000);
                // Several shipments on one lorry (#1694) fit the save already.
                foreach (ShuttleJourney j in journeys.Journeys.Values) j.Loads.Add(new ShuttleGoods { Shipment = 6, Kg = 2_000 });
                var warnings = new List<string>();
                byte[] saved;
                using (var ms = new MemoryStream())
                {
                    journeys.Write(new SaveWriter(world.EntityManager, ms, warnings));
                    saved = ms.ToArray();
                }

                ShuttleJourney Read(byte[] bytes, int version)
                {
                    using var ms = new MemoryStream(bytes);
                    var back = new CarShuttleJourneys();
                    back.Read(new SaveReader(world.EntityManager, ms, version, new Dictionary<ulong, Entity>(), warnings));
                    Assert.That(ms.Position, Is.EqualTo(bytes.Length), "all of it read");
                    ShuttleJourney only = null;
                    foreach (ShuttleJourney j in back.Journeys.Values) only = j;
                    return only;
                }

                ShuttleJourney now = Read(saved, new CarShuttleSaveSection().Version);
                Assert.That((now.Good?.Id, now.LoadKg), Is.EqualTo(("fuel", 20_000L)));
                Assert.That(now.Loads.ConvertAll(g => (g.Shipment, g.Kg)), Is.EqualTo(new[] { (5L, 18_000L), (6L, 2_000L) }));

                // Version 3 (#1695) had the same, without the tick a journey with no place is across (#1581).
                int lorry = 1 + 4 + ("fuel".Length + 1) + 4 + 2 * 16, head = saved.Length - lorry - 8;
                var third = new List<byte>(saved);
                third.RemoveRange(head, 8);
                ShuttleJourney three = Read(third.ToArray(), 3);
                Assert.That((three.Good?.Id, three.HandlingSeconds, three.Count, three.AcrossTick), Is.EqualTo(("fuel", 60f, 1, 0UL)));
                Assert.That(three.Loads.ConvertAll(g => (g.Shipment, g.Kg)), Is.EqualTo(new[] { (5L, 18_000L), (6L, 2_000L) }));

                // Version 2 had a lorry's shipment, vehicle and handling seconds; what comes before them is as in version 3.
                byte[] older;
                using (var ms = new MemoryStream())
                {
                    using var o = new BinaryWriter(ms);
                    o.Write(saved, 0, head);
                    o.Write(5L);
                    o.Write((byte)DeliveryVehicle.ArticulatedLorry);
                    o.Write(60f);
                    o.Flush();
                    older = ms.ToArray();
                }

                ShuttleJourney old = Read(older, 2);
                Assert.That((old.HandlingSeconds, old.Good), Is.EqualTo((60f, (GoodDef)null)), "nobody knows the shipment here");
                Assert.That(old.Loads.ConvertAll(g => (g.Shipment, g.Kg)), Is.EqualTo(new[] { (5L, Deliveries.PayloadKg(DeliveryVehicle.ArticulatedLorry)) }), "one real lorry's");
                Assert.That(warnings, Is.Empty);
            }
            finally
            {
                EconomySession.Prepare(before, rules);
            }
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
