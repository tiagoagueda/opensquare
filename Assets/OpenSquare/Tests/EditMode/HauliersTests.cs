using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>Hauliers as agents (issue #301): freight firms with fleets carry the city's road shipments for a price per tonne-km.</summary>
    public class HauliersTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 3, 2);
        const long Hour = EconomyMath.MsPerHour;

        const int Grain = 0, Advice = 1, Bread = 2, Haulage = 3;

        static GoodsCatalog Catalog(int[] fleetPerWorkerMilli)
        {
            var c = new GoodsCatalog();
            c.Add(new GoodDef { Id = "grain", Sector = GoodSector.Primary, Cargo = CargoClass.Bulk, WorldPriceCents = 230_00 });
            c.Add(new GoodDef { Id = "advice", Sector = GoodSector.Service, Cargo = CargoClass.None, Unit = "h", WorldPriceCents = 60_00 });
            c.Add(new GoodDef { Id = "bread", Cargo = CargoClass.General, WorldPriceCents = 3000_00 });
            c.Add(new GoodDef { Id = EconomyWorld.HaulageGoodId, Sector = GoodSector.Service, Cargo = CargoClass.None, Unit = "1000 tkm", WorldPriceCents = 120_00 });
            var farm = new IndustryDef { Id = "farm", LandUse = "agricultural", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2 };
            farm.Outputs.Add(new GoodRate(Grain, 1000));
            c.Add(farm);
            var bakery = new IndustryDef { Id = "bakery", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 4 };
            bakery.Inputs.Add(new GoodRate(Grain, 400));
            bakery.Outputs.Add(new GoodRate(Bread, 250));
            c.Add(bakery);
            var haulier = new IndustryDef
            {
                Id = "haulier", Kind = IndustryKind.Office, SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2,
                FleetPerWorkerMilli = fleetPerWorkerMilli,
            };
            haulier.Outputs.Add(new GoodRate(Haulage, 2000));
            c.Add(haulier);
            return c;
        }

        static EconomyWorld World(GoodsCatalog catalog)
        {
            var services = new EconomyServices { Households = new NoHouseholds(), Sites = new VirtualSites() };
            var links = new FixedConnections();
            links.Set(new[] { new ExternalLinkView { Id = 1, Mode = TransportMode.Road, Position = new MapPoint(-5000, 0), RegionId = 0 } });
            services.Connections = links;
            return new EconomyWorld(catalog, new FixedFiscalRules(), services, 5, Start);
        }

        static void RunHours(EconomyWorld w, long hours)
        {
            long now = w.NowMs;
            for (long h = 0; h < hours; h++) w.Step(now += Hour);
        }

        static Firm Open(EconomyWorld w, string industry, string landUse, MapPoint near, int workers)
        {
            var sites = (VirtualSites)w.Services.Sites;
            sites.TryFindSite(landUse, 1, 200, null, near, out FirmSite site);
            Firm f = w.Found(w.Catalog.Industry(industry), site);
            // Staff it by hand: there are no households.
            for (int i = 0; i < workers; i++) f.Employees.Add(new Employee { PersonId = -1000 - f.Id * 100 - i, HouseholdId = -1, Skill = SkillLevel.Basic, RegionId = -1 });
            return f;
        }

        /// <summary>A farm full of grain, a haulier's depot <paramref name="depotM"/> away, and <paramref name="bakeries"/> bakeries next to the farm.</summary>
        static (EconomyWorld w, Firm farm, Firm haulier, List<Firm> bakeries) Town(int[] fleet, long depotM, int bakeries, int haulierWorkers = 2)
        {
            EconomyWorld w = World(Catalog(fleet));
            Firm farm = Open(w, "farm", "agricultural", new MapPoint(0, 0), 0);
            farm.Stock[Grain] = 200_000;
            Firm haulier = Open(w, "haulier", "industrial", new MapPoint((int)depotM, 0), haulierWorkers);
            var list = new List<Firm>();
            for (int i = 0; i < bakeries; i++) list.Add(Open(w, "bakery", "industrial", new MapPoint(300, 100 * i), 4));
            return (w, farm, haulier, list);
        }

        static byte[] Save(EconomyWorld world)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) world.Write(w);
            return stream.ToArray();
        }

        [Test]
        public void AFleetFollowsTheWorkers()
        {
            var i = new IndustryDef { FleetPerWorkerMilli = new[] { 250, 300, 250 } };
            Assert.That(EconomyWorld.FleetFor(i, 10), Is.EqualTo(new[] { 3, 3, 3 }), "2.5, 3 and 2.5 rounded");
            Assert.That(EconomyWorld.FleetFor(i, 1), Is.EqualTo(new[] { 0, 1, 0 }), "always at least one vehicle, of the kind it runs most");
            Assert.That(EconomyWorld.FleetFor(i, 0), Is.EqualTo(new[] { 0, 0, 0 }), "nobody to drive");
            Assert.That(EconomyWorld.FleetFor(new IndustryDef(), 10), Is.EqualTo(new[] { 0, 0, 0 }), "not a haulier");
        }

        [Test]
        public void ALocalHaulierCarriesAndIsPaidByTheTonneKm()
        {
            (EconomyWorld w, Firm farm, Firm haulier, List<Firm> bakeries) = Town(new[] { 0, 1000, 0 }, 500, 1);
            RunHours(w, 72);

            HaulierFleet fleet = w.FleetOf(haulier.Id);
            Assert.That(fleet, Is.Not.Null);
            Assert.That(fleet.Fleet.Count, Is.EqualTo(2), "a rigid lorry per worker");
            Assert.That(fleet.Jobs, Is.GreaterThan(0), "the bakery's grain went with the haulier");
            Assert.That(fleet.KgKm, Is.GreaterThan(0));
            Assert.That(w.HaulsByLocalHauliers, Is.EqualTo(fleet.Jobs));
            Assert.That(haulier.ThisMonth.Sales, Is.GreaterThan(0), "the freight charge stays in the city: the haulier is paid");
            Assert.That(bakeries[0].Stock[Grain] + bakeries[0].InTransit[Grain], Is.GreaterThan(0), "the grain arrives");
            Assert.That(farm.Stock[Grain], Is.LessThan(200_000));
            Assert.That(w.GoodsThisMonth[Haulage].ImportValueCents, Is.EqualTo(0), "nothing went with outside hauliers");
        }

        [Test]
        public void WithoutAHaulierTheFreightLeavesTheCity()
        {
            (EconomyWorld w, _, Firm haulier, List<Firm> bakeries) = Town(new[] { 0, 1000, 0 }, 500, 1, haulierWorkers: 0);
            RunHours(w, 48);
            Assert.That(w.HaulsByLocalHauliers, Is.EqualTo(0), "a haulier without drivers takes no job");
            Assert.That(w.HaulsByOutsideHauliers, Is.GreaterThan(0));
            Assert.That(w.GoodsThisMonth[Haulage].ImportValueCents, Is.EqualTo(bakeries[0].ThisMonth.Freight), "outside hauliers' charge, counted as haulage bought outside");
            Assert.That(haulier.ThisMonth.Sales, Is.EqualTo(0));
        }

        [Test]
        public void AHaulierAskingMoreThanOutsideGetsNoWork()
        {
            (EconomyWorld w, _, Firm haulier, _) = Town(new[] { 0, 1000, 0 }, 500, 1);
            haulier.Price[Haulage] = 1_000_00; // ten times the road rate
            w.Step(w.NowMs + Hour); // the first morning prices move by 2 % at most
            haulier.Price[Haulage] = 1_000_00;
            RunHours(w, 30);
            Assert.That(w.HaulsByOutsideHauliers, Is.GreaterThan(0));
            Assert.That(w.FleetOf(haulier.Id)?.Jobs ?? 0, Is.EqualTo(0));
        }

        [Test]
        public void ShipmentsWaitForTheLorriesAndABookedOutFleetSendsThemOutside()
        {
            // One lorry, 60 km away: each job is some four hours out and back.
            (EconomyWorld w, _, Firm haulier, List<Firm> bakeries) = Town(new[] { 0, 500, 0 }, 60_000, 12);
            bool sawWaiting = false;
            for (int h = 0; h < 48; h++)
            {
                RunHours(w, 1);
                sawWaiting |= w.ShipmentsWaitingForVehicles > 0;
            }

            HaulierFleet fleet = w.FleetOf(haulier.Id);
            Assert.That(fleet.Fleet.Count, Is.EqualTo(1));
            Assert.That(sawWaiting, "the grain waited for the lorry to come from the depot");
            Assert.That(fleet.WaitMs, Is.GreaterThan(fleet.Jobs * Hour), "each shipment waited over an hour for its lorry");
            Assert.That(w.HaulsByOutsideHauliers, Is.GreaterThan(0), "with the lorry booked 12 hours ahead, the rest went with outside hauliers");
            Assert.That(bakeries.All(b => b.Stock[Grain] + b.InTransit[Grain] > 0), "every bakery got its grain, one way or the other");
        }

        [Test]
        public void AWaitingShipmentLeavesWhenTheLorryIsAtTheDoor()
        {
            (EconomyWorld w, _, _, List<Firm> bakeries) = Town(new[] { 0, 500, 0 }, 60_000, 1);
            Firm bakery = bakeries[0];
            long pickup = 0;
            long shipment = -1;
            for (int h = 0; h < 30 && shipment < 0; h++)
            {
                RunHours(w, 1);
                var inbound = new List<Shipment>();
                w.ShipmentsOf(bakery.Id, inbound, null);
                foreach (Shipment s in inbound)
                {
                    if (w.IsWaitingForVehicles(s.Id, out pickup)) shipment = s.Id;
                }
            }

            Assert.That(shipment, Is.GreaterThan(0), "the bakery's grain is sold and waits for the lorry");
            Assert.That(pickup, Is.GreaterThan(w.NowMs + Hour), "the lorry is two hours away");
            // It leaves in the first hour the lorry is at the door before the half hour.
            while (pickup >= w.NowMs + Hour + Hour / 2) RunHours(w, 1);
            Assert.That(w.IsWaitingForVehicles(shipment, out _), Is.True, "not before the lorry is there");
            RunHours(w, 1);
            Assert.That(w.IsWaitingForVehicles(shipment, out _), Is.False, "loaded and on its way");
            Assert.That(w.TryGetShipment(shipment, out Shipment onTheWay) && onTheWay.DispatchedMs == w.NowMs, "it leaves this hour");
        }

        /// <summary>Lorries that say how many days they are on the way (#1694), and are there as soon as others.</summary>
        sealed class SlowLorries : IFreightCarrier, IDeliveryDays
        {
            readonly DirectFreight m_Lorries = new DirectFreight();
            public int Days;
            public bool TakesDays => Days > 0;
            public int Pace => 1;
            public int DaysOnTheWay(long shipment) => Days;
            public int SeaDays(MapPoint link, GoodDef good, MapPoint buyer) => Days;
            public void Dispatch(in Shipment shipment) => m_Lorries.Dispatch(shipment);
            public void CollectDelivered(long calendarMs, List<long> deliveredIds) => m_Lorries.CollectDelivered(calendarMs, deliveredIds);
        }

        [Test]
        public void ABuyerLearnsTheDaysOnTheWayWhenTheLorryLeaves()
        {
            (EconomyWorld w, _, _, List<Firm> bakeries) = Town(new[] { 0, 500, 0 }, 60_000, 1);
            w.Services.Freight = new SlowLorries { Days = 3 };
            Firm bakery = bakeries[0];
            bakery.DeliveryDays[Grain] = 2;
            for (int h = 0; h < 48 && w.ShipmentsWaitingForVehicles == 0; h++) RunHours(w, 1);
            Assert.That(w.ShipmentsWaitingForVehicles, Is.GreaterThan(0));
            Assert.That(bakery.DeliveryDays[Grain], Is.EqualTo(2), "nothing learnt yet, and nothing forgotten");
            for (int h = 0; h < 24 && w.ShipmentsWaitingForVehicles > 0; h++) RunHours(w, 1);
            Assert.That(bakery.DeliveryDays[Grain], Is.EqualTo(3));
        }

        /// <summary>A carrier that says what a trip takes on its roads (#1694, #1949); its lorries are there as soon as others.</summary>
        sealed class RoadLorries : IFreightCarrier, IRoadTimes
        {
            readonly DirectFreight m_Lorries = new DirectFreight();
            public int Drive = -1, Queue;
            public const int Loading = 300, Unloading = 420;
            public readonly List<(bool unloading, long inSeconds)> Asked = new List<(bool, long)>();

            /// <summary>Depots a day's drive away by road, however near they look, and every trip asked for.</summary>
            public readonly HashSet<MapPoint> Cut = new HashSet<MapPoint>();
            public readonly List<(MapPoint from, MapPoint to)> Drives = new List<(MapPoint, MapPoint)>();

            public int DriveSeconds(MapPoint from, MapPoint to, DeliveryVehicle vehicle)
            {
                Drives.Add((from, to));
                return Cut.Contains(from) ? 24 * 3_600 : Drive;
            }

            public int BaySeconds(in Shipment shipment, DeliveryLoad load, bool unloading, long inSeconds)
            {
                Asked.Add((unloading, inSeconds));
                return (int)System.Math.Max(0, Queue - inSeconds) + (unloading ? Unloading : Loading);
            }

            public void Dispatch(in Shipment shipment) => m_Lorries.Dispatch(shipment);
            public void CollectDelivered(long calendarMs, List<long> deliveredIds) => m_Lorries.CollectDelivered(calendarMs, deliveredIds);
        }

        /// <summary>The first job of a town's one lorry: the seconds it is away for it, and those until it is at the seller's door.</summary>
        static (long away, long toDoor) FirstJob(IFreightCarrier carrier)
        {
            (EconomyWorld w, _, Firm haulier, _) = Town(new[] { 0, 500, 0 }, 1_000, 1);
            w.Services.Freight = carrier;
            for (int h = 0; h < 48 && (w.FleetOf(haulier.Id)?.Jobs ?? 0) == 0; h++) RunHours(w, 1);
            HaulierFleet fleet = w.FleetOf(haulier.Id);
            Assert.That((fleet.Jobs, fleet.Loads), Is.EqualTo((1L, 1L)));
            return ((fleet.Fleet[0].FreeAtMs - w.NowMs) / 1_000, fleet.WaitMs / 1_000);
        }

        [Test]
        public void ALorryIsAwayForAsLongAsItsTripTakesOnTheRoads()
        {
            var roads = new RoadLorries { Drive = 600 };
            Assert.That(FirstJob(roads), Is.EqualTo((3L * 600 + RoadLorries.Loading + RoadLorries.Unloading, 600L)));
            Assert.That(roads.Asked, Is.EqualTo(new[] { (false, 600L), (true, 600L + RoadLorries.Loading + 600) }), "each bay as it will be when the lorry is there");

            Assert.That(FirstJob(new RoadLorries { Drive = 1_500 }).away, Is.EqualTo(3L * 1_500 + RoadLorries.Loading + RoadLorries.Unloading), "a jam");
            Assert.That(FirstJob(new RoadLorries { Drive = 600, Queue = 3_600 }).away, Is.EqualTo(3_600L + RoadLorries.Loading + 600 + RoadLorries.Unloading + 600), "a full bay: the queue is over by the time it unloads");
        }

        [Test]
        public void WithoutARoadItIsTheStraightLine()
        {
            (long away, long toDoor) straight = FirstJob(new SlowLorries());
            Assert.That(straight.away, Is.GreaterThan(30L * 60), "half an hour to load, and the way");
            Assert.That(FirstJob(new RoadLorries()), Is.EqualTo(straight));
            Assert.That(FirstJob(new DirectFreight()), Is.EqualTo(straight));
        }

        /// <summary>The first job in a town of one lorry per haulier, the nearest first, when the first <paramref name="cut"/> cannot be there in time by road: who has it (-1 is outside) and the depots whose drives were asked for.</summary>
        static (int taken, int[] asked, int drives) FirstJobOf(int cut, int hauliers, bool roads = true, int cheapest = -1)
        {
            (EconomyWorld w, _, Firm first, _) = Town(new[] { 0, 500, 0 }, 1_000, 1);
            var all = new List<Firm> { first };
            for (int i = 1; i < hauliers; i++) all.Add(Open(w, "haulier", "industrial", new MapPoint(1_000 + 1_000 * i, 0), 2));
            var lorries = new RoadLorries { Drive = 600 };
            for (int i = 0; i < cut; i++) lorries.Cut.Add(all[i].Position);
            if (roads) w.Services.Freight = lorries;
            for (int h = 0; h < 48 && w.HaulsByLocalHauliers + w.HaulsByOutsideHauliers == 0; h++)
            {
                for (int i = 0; i < all.Count; i++) all[i].Price[Haulage] = i == cheapest ? 90_00 : 100_00;
                RunHours(w, 1);
            }

            Assert.That(w.HaulsByLocalHauliers + w.HaulsByOutsideHauliers, Is.EqualTo(1), "one job");
            int taken = all.FindIndex(f => (w.FleetOf(f.Id)?.Jobs ?? 0) > 0);
            int[] asked = lorries.Drives.Select(d => all.FindIndex(f => f.Position.Equals(d.from))).Where(i => i >= 0).ToArray();
            return (taken, asked, lorries.Drives.Count);
        }

        [Test]
        public void RoutesAreSearchedOnlyForTheHaulierChosen()
        {
            (int taken, int[] asked, int drives) = FirstJobOf(0, 5);
            Assert.That(taken, Is.EqualTo(0), "the nearest by the straight line");
            Assert.That(asked, Is.EqualTo(new[] { 0 }));
            Assert.That(drives, Is.EqualTo(3), "to the pickup, loaded, and back: nobody else's");

            (taken, asked, drives) = FirstJobOf(0, 5, cheapest: 3);
            Assert.That(taken, Is.EqualTo(3), "a lower price goes before a nearer depot");
            Assert.That(asked, Is.EqualTo(new[] { 3 }));
            Assert.That(drives, Is.EqualTo(3));
        }

        [Test]
        public void WhenTheChosenCannotBeThereByRoadTheNextIsTriedUpToThree()
        {
            (int taken, int[] asked, _) = FirstJobOf(1, 5);
            Assert.That(taken, Is.EqualTo(1));
            Assert.That(asked, Is.EqualTo(new[] { 0, 1 }));

            (taken, asked, _) = FirstJobOf(2, 5, cheapest: 1);
            Assert.That(taken, Is.EqualTo(2));
            Assert.That(asked, Is.EqualTo(new[] { 1, 0, 2 }), "the cheapest, then the nearest");

            (taken, asked, _) = FirstJobOf(EconomyWorld.HauliersTried, 5);
            Assert.That(taken, Is.EqualTo(-1), "the fourth could, but is not looked up: outside hauliers");
            Assert.That(asked, Is.EqualTo(new[] { 0, 1, 2 }));
        }

        [Test]
        public void WithoutRoadsTheChoiceIsTheSame()
        {
            Assert.That(FirstJobOf(0, 5, roads: false).taken, Is.EqualTo(0));
            Assert.That(FirstJobOf(0, 5, roads: false, cheapest: 3).taken, Is.EqualTo(3));
        }

        [Test]
        public void HauliersAreSavedAndTheGameGoesOnTheSame()
        {
            (EconomyWorld original, _, Firm haulier, _) = Town(new[] { 0, 500, 0 }, 60_000, 12);
            for (int h = 0; h < 48 && original.ShipmentsWaitingForVehicles == 0; h++) RunHours(original, 1);
            Assert.That(original.ShipmentsWaitingForVehicles, Is.GreaterThan(0), "saved with a shipment waiting");
            byte[] saved = Save(original);

            var loaded = new EconomyWorld(original.Catalog, new FixedFiscalRules(), new EconomyServices(), original.Seed, 0);
            using (var r = new BinaryReader(new MemoryStream(saved))) loaded.Read(r);
            Assert.That(Save(loaded), Is.EqualTo(saved), "reading and writing again gives the same bytes");
            Assert.That(loaded.FleetOf(haulier.Id).Jobs, Is.EqualTo(original.FleetOf(haulier.Id).Jobs));
            Assert.That(loaded.ShipmentsWaitingForVehicles, Is.EqualTo(original.ShipmentsWaitingForVehicles));

            RunHours(original, 24 * 5);
            RunHours(loaded, 24 * 5);
            Assert.That(Save(loaded), Is.EqualTo(Save(original)), "the loaded game goes on exactly like the original");
        }

        [Test]
        public void ContentGivesTheFleet()
        {
            static Dictionary<string, object> Root(Dictionary<string, object> fleet) => new Dictionary<string, object>
            {
                ["goods"] = new List<object>
                {
                    new Dictionary<string, object> { ["id"] = "haulage", ["sector"] = "service", ["unit"] = "1000 tkm", ["price"] = 120.0 },
                },
                ["industries"] = new List<object>
                {
                    new Dictionary<string, object>
                    {
                        ["id"] = "haulier", ["kind"] = "office",
                        ["outputs"] = new Dictionary<string, object> { ["haulage"] = 2.0 },
                        ["fleet"] = fleet,
                    },
                },
            };

            var c = new GoodsCatalog();
            GoodsContentReader.Read(c, Root(new Dictionary<string, object> { ["van"] = 0.25, ["articulated_lorry"] = 0.5 }), "test");
            IndustryDef haulier = c.Industry("haulier");
            Assert.That(haulier.IsHaulier);
            Assert.That(haulier.FleetPerWorkerMilli, Is.EqualTo(new[] { 250, 0, 500 }));
            Assert.That(c.Good("haulage").WorldPriceCents, Is.EqualTo(120_00), "0.12 a tonne-km");

            var ex = Assert.Throws<GoodsContentReader.ContentException>(() =>
                GoodsContentReader.Read(new GoodsCatalog(), Root(new Dictionary<string, object> { ["tractor"] = 1.0 }), "test"));
            StringAssert.Contains("tractor", ex.Message);
        }
    }
}
