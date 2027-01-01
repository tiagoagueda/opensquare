using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Goals;
using OpenSquare.Core.Services;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Every building a home can use counts (#1864), and every trip ends somewhere real (#1863): the share-out of places,
    /// what it says about homes left out, and how outings and shoppers choose.
    /// </summary>
    public class CoverageAndPlacesTests
    {
        static ServiceRegistry Registry()
        {
            var r = new ServiceRegistry();
            foreach (string id in new[] { "parks", "civic", "health", "education.primary", "post" }) r.Register(new ServiceCategory(id, id));
            r.Register(new ServiceType { Id = "parks.playground", CategoryId = "parks", Capacity = 1000, RangeMetres = 600, Effects = { new ServiceEffect(ServiceEffects.Leisure, 15), new ServiceEffect(ServiceEffects.Quality, 2) } });
            r.Register(new ServiceType { Id = "parks.town", CategoryId = "parks", Capacity = 5000, RangeMetres = 2000, Effects = { new ServiceEffect(ServiceEffects.Leisure, 60), new ServiceEffect(ServiceEffects.Quality, 8) } });
            r.Register(new ServiceType { Id = "civic.hall", CategoryId = "civic", Capacity = 5000, RangeMetres = 9000, Effects = { new ServiceEffect(ServiceEffects.Quality, 3) } });
            r.Register(new ServiceType { Id = "civic.library", CategoryId = "civic", Capacity = 5000, RangeMetres = 1500, Effects = { new ServiceEffect(ServiceEffects.Leisure, 30), new ServiceEffect(ServiceEffects.Quality, 3), new ServiceEffect(ServiceEffects.Learning, 5) } });
            r.Register(new ServiceType { Id = "health.clinic", CategoryId = "health", Capacity = 100, RangeMetres = 1000, Effects = { new ServiceEffect(ServiceEffects.Healthcare, 80) } });
            r.Register(new ServiceType { Id = "education.primary", CategoryId = "education.primary", Demand = ServiceDemand.PrimaryPupils, Capacity = 50, RangeMetres = 1000, Effects = { new ServiceEffect(ServiceEffects.School, 75), new ServiceEffect(ServiceEffects.Quality, 3) } });
            r.Register(new ServiceType { Id = "post.sorting", CategoryId = "post", Demand = ServiceDemand.Mail, Capacity = 9000, RangeMetres = 9000 });
            r.Register(new ServiceType { Id = "post.office", CategoryId = "post", Demand = ServiceDemand.Households, Capacity = 9000, RangeMetres = 1000 });
            return r;
        }

        static ServicePoint Point(ServiceRegistry r, int id, string type, float x, float z = 0f, int staffing = 10_000) =>
            new ServicePoint { Id = id, TypeKey = r.Find(type).Key, X = x, Z = z, StaffingBp = staffing, Open = true };

        static ServiceSite Home(float x, float z = 0f, int residents = 10, int primary = 0) => new ServiceSite
        {
            Key = ServiceSite.KeyOf(x, z), X = x, Z = z, Households = 1, Residents = residents, Pupils = primary, PrimaryPupils = primary,
        };

        static ServiceCoverageMap Assign(ServiceRegistry r, IReadOnlyList<ServiceSite> homes, params ServicePoint[] points) => ServiceCoverageMap.Assign(r, homes, points);

        [Test]
        public void APlaygroundNextDoorDoesNotTakeTheBigParkAway()
        {
            ServiceRegistry r = Registry();
            ServiceSite[] homes = { Home(0f) };
            ServicePoint park = Point(r, 1, "parks.town", 500f), playground = Point(r, 2, "parks.playground", 20f);

            ServiceCoverageMap map = Assign(r, homes, park, playground);

            Assert.That(map.Score(0f, 0f, ServiceEffects.Leisure), Is.EqualTo(60));
            Assert.That(map.Score(0f, 0f, ServiceEffects.Quality), Is.EqualTo(8));
            Assert.That(map.ServedBy(0f, 0f, "parks"), Is.EqualTo(1));
            Assert.That(map.Load(1), Is.EqualTo(10), "one place for each resident, however many effects");
            Assert.That(map.Load(2), Is.EqualTo(0), "nobody takes a place at the one that gives less");
            Assert.That(map.Score(1f, 0f, ServiceEffects.Leisure), Is.EqualTo(60), "a place that was no home is told the same");
        }

        [Test]
        public void ATownHallDoesNotTakeTheLibraryAway()
        {
            ServiceRegistry r = Registry();
            ServiceCoverageMap map = Assign(r, new[] { Home(0f) }, Point(r, 1, "civic.hall", 50f), Point(r, 2, "civic.library", 500f));
            Assert.That(map.Score(0f, 0f, ServiceEffects.Leisure), Is.EqualTo(30));
            Assert.That(map.Score(0f, 0f, ServiceEffects.Learning), Is.EqualTo(5));
            Assert.That(map.Score(0f, 0f, ServiceEffects.Quality), Is.EqualTo(3));
        }

        [Test]
        public void AFullBuildingSendsTheFarHomeToTheNextBest()
        {
            ServiceRegistry r = Registry();
            ServiceSite near = Home(100f, residents: 60), far = Home(300f, residents: 60);
            ServicePoint full = Point(r, 1, "health.clinic", 0f);
            Assert.That(Assign(r, new[] { near, far }, full).ServedBy(far.X, 0f, "health"), Is.EqualTo(0));

            ServiceCoverageMap two = Assign(r, new[] { near, far }, full, Point(r, 2, "health.clinic", 1200f));
            Assert.That((two.ServedBy(near.X, 0f, "health"), two.ServedBy(far.X, 0f, "health")), Is.EqualTo((1, 2)));
            Assert.That(two.Score(far.X, 0f, ServiceEffects.Healthcare), Is.InRange(1, 79), "farther, so less of it");
        }

        [Test]
        public void HomesLeftOutAreToldWhy()
        {
            ServiceRegistry r = Registry();
            ServiceSite near = Home(100f, residents: 60), full = Home(300f, residents: 60), away = Home(5000f), childless = Home(6000f);
            ServiceSite[] homes = { near, full, away, childless };
            ServiceCoverageMap map = Assign(r, homes, Point(r, 1, "health.clinic", 0f), Point(r, 2, "education.primary", 0f));

            Assert.That(map.GapAt(near, "health"), Is.EqualTo(ServiceGap.None));
            Assert.That(map.GapAt(full, "health"), Is.EqualTo(ServiceGap.Full));
            Assert.That(map.GapAt(away, "health"), Is.EqualTo(ServiceGap.OutOfReach));
            Assert.That(map.GapAt(childless, "education.primary"), Is.EqualTo(ServiceGap.None), "no children there");

            // A second clinic put up during the month: the home gets a place there at the next month's start, so nothing is full.
            ServiceCoverageMap more = map.WithPoints(new[] { Point(r, 1, "health.clinic", 0f), Point(r, 2, "education.primary", 0f), Point(r, 3, "health.clinic", 400f) });
            Assert.That(more.GapAt(full, "health"), Is.EqualTo(ServiceGap.None));
            Assert.That(more.GapAt(away, "health"), Is.EqualTo(ServiceGap.OutOfReach));

            var left = new List<(ServiceSite site, ServiceGap gap)>();
            Assert.That(ServiceCoverageLayer.LeftOut(map, homes, "health", left), Is.EqualTo((60L, 20L)));
            Assert.That(left.Select(l => l.gap), Is.EqualTo(new[] { ServiceGap.Full, ServiceGap.OutOfReach, ServiceGap.OutOfReach }));
        }

        [Test]
        public void TheShareServedIsOfThoseTheServiceIsFor()
        {
            ServiceRegistry r = Registry();
            ServiceSite[] homes = { Home(100f, primary: 4), Home(200f), Home(5000f, primary: 1) };
            ServiceCoverageMap map = Assign(r, homes, Point(r, 1, "education.primary", 0f));
            Assert.That(ServedShares.ShareBp(map, homes, "education.primary"), Is.EqualTo(8_000), "the home without children is not counted");

            Func<ServiceSite, int>[] clients = ServedShares.ClientsByCategory(r);
            Assert.That(clients[r.CategoryIndex("education.primary")](homes[0]), Is.EqualTo(4));
            Assert.That(clients[r.CategoryIndex("health")](homes[0]), Is.EqualTo(10));
            Assert.That(clients[r.CategoryIndex("post")](homes[0]), Is.EqualTo(1), "the post offices' clients, not the sorting centre's, which has none at home");
        }

        static readonly string[] s_Effects = { ServiceEffects.Leisure, ServiceEffects.Quality, ServiceEffects.Learning, ServiceEffects.Healthcare, ServiceEffects.School };

        static List<ServiceSite> RandomHomes(Random draw, int count)
        {
            var homes = new Dictionary<long, ServiceSite>();
            for (int i = 0; i < count; i++)
            {
                int residents = draw.Next(1, 9);
                ServiceSite s = Home(draw.Next(-1500, 1500), draw.Next(-1500, 1500), residents, draw.Next(0, Math.Min(3, residents)));
                homes[s.Key] = s;
            }

            return homes.Values.ToList();
        }

        static List<ServicePoint> RandomBuildings(Random draw, ServiceRegistry r, int count)
        {
            var points = new List<ServicePoint>();
            for (int i = 1; i <= count; i++)
            {
                string type = r.Types[draw.Next(r.Types.Count)].Id;
                points.Add(Point(r, i, type, draw.Next(-1500, 1500), draw.Next(-1500, 1500), draw.Next(4, 11) * 1000));
            }

            return points;
        }

        [Test]
        public void ANewBuildingNeverLowersAHomesScoreWhileThereIsRoom()
        {
            ServiceRegistry r = Registry();
            for (int seed = 0; seed < 300; seed++)
            {
                var draw = new Random(seed);
                // At most 4 homes of 8 people, 2 of them pupils: no building can be short of room, not even a clinic at the worst staffing (40 places).
                List<ServiceSite> homes = RandomHomes(draw, draw.Next(1, 5));
                List<ServicePoint> all = RandomBuildings(draw, r, 12);
                ServiceCoverageMap before = ServiceCoverageMap.Assign(r, homes, new List<ServicePoint>());
                for (int n = 1; n <= all.Count; n++)
                {
                    ServiceCoverageMap after = ServiceCoverageMap.Assign(r, homes, all.Take(n).ToList());
                    foreach (ServiceSite home in homes)
                    {
                        foreach (string effect in s_Effects)
                        {
                            Assert.That(after.Score(home.X, home.Z, effect), Is.GreaterThanOrEqualTo(before.Score(home.X, home.Z, effect)),
                                "seed " + seed + ", building " + n + " (" + r.Find(all[n - 1].TypeKey).Id + "), " + effect);
                        }
                    }

                    before = after;
                }
            }
        }

        [Test]
        public void LoadsAddUpToThePeopleServedAndNeverPassTheRoom()
        {
            ServiceRegistry r = Registry();
            int fullOnes = 0;
            for (int seed = 0; seed < 60; seed++)
            {
                var draw = new Random(seed);
                List<ServiceSite> homes = RandomHomes(draw, 120);
                List<ServicePoint> points = RandomBuildings(draw, r, 25);
                ServiceCoverageMap map = ServiceCoverageMap.Assign(r, homes, points);
                foreach (ServicePoint p in points)
                {
                    ServiceType t = r.Find(p.TypeKey);
                    var only = new HashSet<int> { p.Id };
                    int served = homes.Where(h => map.ServedByAnyOf(h.X, h.Z, only)).Sum(h => h.DemandFor(t.Demand));
                    Assert.That(map.Load(p.Id), Is.EqualTo(served), "seed " + seed + ", " + t.Id);
                    Assert.That(served, Is.LessThanOrEqualTo(t.Capacity * (long)p.StaffingBp / 10_000), "seed " + seed + ", " + t.Id);
                    if (t.Id == "health.clinic" && served > 30) fullOnes++;
                }

                foreach (ServiceSite home in homes)
                {
                    if (map.GapAt(home, "health") != ServiceGap.Full) continue;
                    // A home told "full" is refused by every clinic in reach: none has room for it.
                    foreach (ServicePoint p in points.Where(p => r.Find(p.TypeKey).Id == "health.clinic"))
                    {
                        if (!StraightLineReach.Instance.TryReach(r.Find(p.TypeKey), p, home.X, home.Z, out _, out _)) continue;
                        Assert.That(map.Load(p.Id) + home.Residents, Is.GreaterThan(100L * p.StaffingBp / 10_000), "seed " + seed);
                    }
                }
            }

            Assert.That(fullOnes, Is.GreaterThan(10), "the layouts do fill clinics");
        }

        static byte[] Bytes(ServiceCoverageMap map)
        {
            using var s = new MemoryStream();
            using (var w = new BinaryWriter(s)) map.Write(w);
            return s.ToArray();
        }

        [Test]
        public void TheOrderHomesAndBuildingsAreGivenInDoesNotMatter()
        {
            ServiceRegistry r = Registry();
            for (int seed = 0; seed < 20; seed++)
            {
                var draw = new Random(seed);
                List<ServiceSite> homes = RandomHomes(draw, 120);
                List<ServicePoint> points = RandomBuildings(draw, r, 25);
                byte[] first = Bytes(ServiceCoverageMap.Assign(r, homes, points));
                byte[] again = Bytes(ServiceCoverageMap.Assign(r, homes.OrderBy(_ => draw.Next()).ToList(), points.OrderBy(_ => draw.Next()).ToList()));
                Assert.That(again, Is.EqualTo(first), "seed " + seed);
            }
        }

        [Test]
        public void TheAssignmentIsReadBack()
        {
            ServiceRegistry r = Registry();
            var draw = new Random(5);
            List<ServiceSite> homes = RandomHomes(draw, 60);
            List<ServicePoint> points = RandomBuildings(draw, r, 20);
            ServiceCoverageMap map = ServiceCoverageMap.Assign(r, homes, points);
            byte[] saved = Bytes(map);
            using var reader = new BinaryReader(new MemoryStream(saved));
            ServiceCoverageMap read = ServiceCoverageMap.Read(reader, r, points);
            Assert.That(reader.BaseStream.Position, Is.EqualTo(saved.Length));
            Assert.That(Bytes(read), Is.EqualTo(saved));
            foreach (ServiceSite h in homes)
            {
                foreach (string effect in s_Effects) Assert.That(read.Score(h.X, h.Z, effect), Is.EqualTo(map.Score(h.X, h.Z, effect)));
            }
        }

        [Test]
        public void ASaveWithOneBuildingACategoryKeepsItUntilTheNextMonth()
        {
            ServiceRegistry r = Registry();
            ServiceSite home = Home(0f);
            ServicePoint[] points = { Point(r, 1, "civic.hall", 50f), Point(r, 2, "civic.library", 500f), Point(r, 3, "parks.playground", 20f), Point(r, 4, "parks.town", 500f) };
            using var s = new MemoryStream();
            var w = new BinaryWriter(s);
            // As services.buildings wrote it up to version 3: the categories, then a building of each for every home, then the loads.
            w.Write(3);
            w.Write("civic");
            w.Write("gone");
            w.Write("parks");
            w.Write(1);
            w.Write(home.Key);
            w.Write(1);
            w.Write(9);
            w.Write(3);
            w.Write(2);
            w.Write(1);
            w.Write(10);
            w.Write(3);
            w.Write(10);
            w.Flush();
            long length = s.Length;
            s.Position = 0;
            ServiceCoverageMap map = ServiceCoverageMap.Read(new BinaryReader(s), r, points, byCategory: true);

            Assert.That(s.Position, Is.EqualTo(length));
            Assert.That((map.ServedBy(0f, 0f, "civic"), map.ServedBy(0f, 0f, "parks")), Is.EqualTo((1, 3)));
            Assert.That(map.Score(0f, 0f, ServiceEffects.Leisure), Is.EqualTo(15), "the playground, as the save had it");
            Assert.That(map.Score(0f, 0f, ServiceEffects.Quality), Is.EqualTo(3 + 2));
            Assert.That(map.Load(3), Is.EqualTo(10));
            Assert.That(ServiceCoverageMap.Assign(r, new[] { home }, points).Score(0f, 0f, ServiceEffects.Leisure), Is.EqualTo(90), "the library's and the big park's from the next month");
        }

        [Test]
        public void AnOpenStaffedSchoolNeverCountsForLessThanTheOneOutside()
        {
            Assert.That(Schooling.CityPlaceQuality(75, 10_000), Is.EqualTo(75));
            Assert.That(Schooling.CityPlaceQuality(75, 2_000), Is.EqualTo(Schooling.StandInQuality));
            Assert.That(Schooling.LearningBonus(75, 5), Is.EqualTo(80));
            Assert.That(Schooling.LearningBonus(98, 5), Is.EqualTo(100));
            Assert.That(Schooling.LearningBonus(50, 0), Is.EqualTo(50));
            Assert.That(Schooling.StudyDays(5), Is.EqualTo(5 * Schooling.StudyDaysPerPoint));
        }

        [Test]
        public void OutingsGoWhereThereIsMostToDoUntilItFillsUp()
        {
            ServiceRegistry r = Registry();
            ServicePoint park = Point(r, 1, "parks.town", 600f), playground = Point(r, 2, "parks.playground", 50f), far = Point(r, 3, "parks.town", 4000f);
            LeisurePlaces places = LeisurePlaces.From(ServiceCoverageMap.Empty(r, new[] { park, playground, far, Point(r, 4, "health.clinic", 10f) }));
            Assert.That(places.Count, Is.EqualTo(3), "a clinic is no outing");

            int toPark = 0;
            for (ulong person = 1; person <= 100; person++)
            {
                Assert.That(places.TryPick(0f, 0f, person, 7, 1, out ServicePoint to), Is.True);
                Assert.That(to.Id, Is.Not.EqualTo(3), "out of reach");
                if (to.Id == 1) toPark++;
            }

            Assert.That(toPark, Is.GreaterThan(50), "45 points more are worth a walk of 550 m to most");
            Assert.That(places.VisitsTo(1), Is.EqualTo(toPark));

            for (ulong person = 101; person <= 20_000; person++) places.TryPick(0f, 0f, person, 7, 1, out _);
            Assert.That(places.TryPick(0f, 0f, 20_001, 7, 1, out _), Is.False, "full for the day");
            Assert.That(places.VisitsTo(1), Is.EqualTo(2 * 5000 * LeisurePlaces.OutingsPer100Places / 100), "twice its outings a day, as a shop");
            Assert.That(LeisurePlaces.From(null).TryPick(0f, 0f, 1, 7, 1, out _), Is.False);
        }

        [Test]
        public void TheNearestShopIsTheSameLookedUpByGridOrOneByOne()
        {
            var draw = new Random(3);
            var venues = new TripVenues();
            var shops = new List<MapPoint>();
            for (int i = 0; i < 400; i++)
            {
                var at = new MapPoint(draw.Next(-9000, 9000), draw.Next(-9000, 9000));
                shops.Add(at);
                venues.Add(new Venue { Kind = VenueKind.Shop, FirmId = i, Position = at, Hours = new OpeningHours(540, 1200, OpeningHours.EveryDay), CapacityPerDay = 50 });
            }

            for (int i = 0; i < 300; i++)
            {
                var from = new MapPoint(draw.Next(-12000, 12000), draw.Next(-12000, 12000));
                long reach = draw.Next(100, 4000);
                long nearest = shops.Min(s => s.DistanceTo(from));
                bool found = venues.TryNearest(VenueKind.Shop, from, reach, out Venue shop);
                Assert.That(found, Is.EqualTo(nearest <= reach));
                if (found) Assert.That(shop.Position.DistanceTo(from), Is.EqualTo(nearest));
            }

            Assert.That(venues.TryNearest(VenueKind.Nightlife, new MapPoint(0, 0), 99_000, out _), Is.False);
        }

        [Test]
        public void TheWayOutIsTheNearestRoadOrRailwayThatCarriesPeople()
        {
            var connections = new FixedConnections();
            connections.Set(new[]
            {
                new ExternalLinkView { Id = 1, Mode = TransportMode.Road, Position = new MapPoint(-5000, 0) },
                new ExternalLinkView { Id = 2, Mode = TransportMode.Rail, Position = new MapPoint(3000, 0) },
                new ExternalLinkView { Id = 3, Mode = TransportMode.Rail, Position = new MapPoint(100, 0), CommutersPerDay = -1 },
            });
            var economy = new EconomyWorld(new GoodsCatalog(), new FixedFiscalRules(), new EconomyServices { Connections = connections }, 7, 0);
            economy.Step(EconomyMath.MsPerHour);
            Assert.That(economy.TryWayOut(new MapPoint(0, 0), out int link, out MapPoint gate), Is.True);
            Assert.That((link, gate.X), Is.EqualTo((2, 3000)), "the freight-only track beside it takes nobody");
            Assert.That(economy.TryWayOut(new MapPoint(-4000, 0), out link, out _), Is.True);
            Assert.That(link, Is.EqualTo(1));

            var island = new EconomyWorld(new GoodsCatalog(), new FixedFiscalRules(), new EconomyServices(), 7, 0);
            island.Step(EconomyMath.MsPerHour);
            Assert.That(island.TryWayOut(new MapPoint(0, 0), out _, out _), Is.False);
        }
    }
}
