using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using static OpenSquare.Tests.FreightCity;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The usual stock that does not wait for a slow way (#2121) where more goes on around it: hauliers' lorries that come later,
    /// sellers in town with little each, little money, a calendar that is slowed down, a sorting yard, and older or damaged saves.
    /// </summary>
    public class SlowWayTests
    {
        const int Coal = 1, Other = 3;
        const int Day = 24, Month = 720, Quarter = 2160;

        [SetUp]
        public void SetUp() => FreightPlaceRules.Set(AllKinds());

        [TearDown]
        public void TearDown() => ResetRules();

        static long Daily(FreightCity c) => 40_000L * c.Mill.Employees.Count;

        static long Usual(FreightCity c) => Daily(c) * c.World.Tuning.InputStockDays;

        static ExternalLinkView Road(MapPoint at) => new ExternalLinkView { Id = 2, Mode = TransportMode.Road, Position = at };

        static ExternalLinkView Sea => new ExternalLinkView { Id = 3, Mode = TransportMode.Sea, Position = NearEnd };

        /// <summary>Farm and mill as ever, with a fourth good and an industry that offers it or coal; a mill uses the fourth too if it is no service.</summary>
        static GoodsCatalog With(GoodDef other, IndustryDef more = null)
        {
            var c = new GoodsCatalog();
            c.Add(new GoodDef { Id = "grain", Sector = GoodSector.Primary, Cargo = CargoClass.Bulk, WorldPriceCents = 230_00 });
            c.Add(new GoodDef { Id = "coal", Sector = GoodSector.Primary, Cargo = CargoClass.Bulk, WorldPriceCents = 90_00 });
            c.Add(new GoodDef { Id = "flour", Sector = GoodSector.Primary, Cargo = CargoClass.General, WorldPriceCents = 400_00 });
            c.Add(other);
            var farm = new IndustryDef { Id = "farm", LandUse = "agricultural", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2 };
            farm.Outputs.Add(new GoodRate(0, 1_000));
            c.Add(farm);
            var mill = new IndustryDef { Id = "mill", LandUse = "industrial", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2 };
            mill.Inputs.Add(new GoodRate(Coal, 40_000));
            if (!other.IsService) mill.Inputs.Add(new GoodRate(Other, 40_000));
            mill.Outputs.Add(new GoodRate(2, 1));
            c.Add(mill);
            if (more != null) c.Add(more);
            return c;
        }

        static GoodDef Salt => new GoodDef { Id = "salt", Sector = GoodSector.Primary, Cargo = CargoClass.Bulk, WorldPriceCents = 90_00 };

        static GoodDef Haulage => new GoodDef { Id = EconomyWorld.HaulageGoodId, Sector = GoodSector.Service, Cargo = CargoClass.None, Unit = "1000 tkm", WorldPriceCents = 120_00 };

        static Firm Open(FreightCity c, string industry, MapPoint near, int workers)
        {
            var sites = (VirtualSites)c.World.Services.Sites;
            IndustryDef def = c.World.Catalog.Industry(industry);
            Assert.That(sites.TryFindSite(def.LandUse, 1, 200, null, near, out FirmSite site), Is.True);
            Firm f = c.World.Found(def, site);
            for (int i = 0; i < workers; i++) f.Employees.Add(new Employee { PersonId = -1_000 - f.Id * 100 - i, HouseholdId = -1, Skill = SkillLevel.Basic, RegionId = -1 });
            return f;
        }

        /// <summary>Coal by a railway whose trains never come, or by road in three days with a haulier whose lorries stand an hour or two away.</summary>
        static FreightCity ByHaulier()
        {
            var haulier = new IndustryDef { Id = "haulier", Kind = IndustryKind.Office, LandUse = "industrial", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2, FleetPerWorkerMilli = new[] { 0, 0, 20_000 } };
            haulier.Outputs.Add(new GoodRate(Other, 2_000));
            var c = new FreightCity(new[] { Rail(1, NearEnd), Road(NearEnd) }, new[] { Route(1, NearEnd, Bulk(11, 200, 1_000_000)) }, catalog: With(Haulage, haulier));
            Firm firm = Open(c, "haulier", new MapPoint(60_000, 0), 2);
            firm.Cash = 10_000_000_00;
            firm.Price[Other] = 100_00;
            c.Carrier.RoadDays = 3;
            c.Carrier.Pace = c.Carrier.Rooms.Pace = Month;
            c.Carrier.Rooms.Refresh(c.Carrier.Now);
            return c;
        }

        [Test]
        public void WaitingForAHauliersLorryTeachesNothingOfTheQuickerWay([Values(0, 3)] int known)
        {
            FreightCity c = ByHaulier();
            int byRail = c.Carrier.Rooms.Days(1, c.World.Catalog.Goods[Coal], c.Mill.Position, c.Mill.SiteId, FreightDirection.Import);
            Assert.That(byRail, Is.GreaterThan(20));
            c.Mill.DeliveryDays[Coal] = byRail; // its last train is used up
            c.Mill.QuickDays[Coal] = known;
            bool waited = false;
            for (int h = 0; h < 24 * 30; h++)
            {
                c.Hours(1);
                waited |= c.World.ShipmentsWaitingForVehicles > 0;
                Assert.That(c.Mill.QuickDays[Coal], Is.LessThanOrEqualTo(3), "hour " + h);
                if (h >= 48) Assert.That(c.Mill.Stock[Coal], Is.GreaterThan(0), "hour " + h);
            }

            Assert.That(waited, Is.True);
            Assert.That(c.Mill.QuickDays[Coal], Is.EqualTo(3));
            Assert.That(c.Mill.DeliveryDays[Coal], Is.EqualTo(byRail));
        }

        [Test]
        public void SellersInTownWithLittleEachDoNotKeepAFirmFromTheShip([Values(3, 7)] int sellers)
        {
            var pit = new IndustryDef { Id = "pit", LandUse = "industrial", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2 };
            pit.Outputs.Add(new GoodRate(Coal, 1_000));
            var c = new FreightCity(new[] { Sea }, new FreightRoute[0], catalog: With(Haulage, pit));
            c.Carrier.ShipDays = 18;
            List<Firm> pits = Enumerable.Range(0, sellers).Select(i => Open(c, "pit", new MapPoint(7_000, 100 * i), 0)).ToList();
            for (int h = 0; h < 24 * 10; h++)
            {
                foreach (Firm p in pits)
                {
                    p.Price[Coal] = 100_00; // no more than outside, but it is a longer way by lorry than by ship
                    if (h % 24 == 0) p.Stock[Coal] = 5_000;
                }

                c.Hours(1);
            }

            List<Shipment> sent = c.Carrier.Sent.Where(s => s.ToFirm == c.Mill.Id).ToList();
            Assert.That(sent.Count(s => s.FromFirm >= 0), Is.GreaterThanOrEqualTo(3), "they do sell it some");
            Assert.That(sent.Where(s => s.Mode == TransportMode.Sea).Sum(s => s.QuantityMu), Is.GreaterThan(18 * Daily(c)));
            Assert.That(c.Mill.Stock[Coal], Is.GreaterThan(Daily(c)));
        }

        /// <summary>With a road beside the ship, or alone: what three pits do not have comes by it, at any pace.</summary>
        [Test]
        public void SellersInTownWithLittleEachDoNotKeepAFirmFromTheRoad([Values] bool ship)
        {
            var pit = new IndustryDef { Id = "pit", LandUse = "industrial", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2 };
            pit.Outputs.Add(new GoodRate(Coal, 1_000));
            var c = new FreightCity(ship ? new[] { Sea, Road(NearEnd) } : new[] { Road(NearEnd) }, new FreightRoute[0], catalog: With(Haulage, pit));
            c.Carrier.ShipDays = 18;
            List<Firm> pits = Enumerable.Range(0, 3).Select(i => Open(c, "pit", new MapPoint(1_500, 100 * i), 0)).ToList();
            for (int h = 0; h < 24 * 10; h++)
            {
                foreach (Firm p in pits)
                {
                    p.Price[Coal] = 90_00;
                    if (h % 24 == 0) p.Stock[Coal] = 5_000;
                }

                c.Hours(1);
                if (h >= 24) Assert.That(c.Mill.Stock[Coal], Is.GreaterThan(Daily(c)), "hour " + h);
            }

            Assert.That(c.Carrier.Sent.Count(s => s.ToFirm == c.Mill.Id && s.FromFirm >= 0), Is.GreaterThanOrEqualTo(3), "they do sell it some");
        }

        [Test]
        public void WhatIsForTheQuickWaysDaysLeavesMoneyForTheOtherGoods()
        {
            var c = new FreightCity(new[] { Rail(1, NearEnd), Road(NearEnd) }, new[] { Route(1, NearEnd, Bulk(11, 200, 1_000_000)) }, catalog: With(Salt));
            c.Carrier.RoadDays = 8;
            c.Carrier.Pace = c.Carrier.Rooms.Pace = Quarter;
            c.Carrier.Rooms.Refresh(c.Carrier.Now);
            c.Hours(24 * 5);
            Assert.That(c.Mill.QuickDays[Coal], Is.EqualTo(8));
            Assert.That(c.Mill.QuickDays[Other], Is.EqualTo(8));
            Assert.That(c.World.ShipmentsOnTheWay.Count(s => s.Late && s.ToFirm == c.Mill.Id), Is.GreaterThanOrEqualTo(2), "both are on the rails");

            // Its shelves are empty, and it has the money for the usual stock of both and a little more.
            int before = c.Carrier.Sent.Count;
            c.Mill.Stock[Coal] = c.Mill.Stock[Other] = 0;
            c.Mill.Cash = EconomyMath.Value(Usual(c), 100_00) * 5 / 2;
            c.Hours(24);
            long Bought(int good) => c.Carrier.Sent.Skip(before).Where(s => s.ToFirm == c.Mill.Id && s.Good == good && s.Mode == TransportMode.Road).Sum(s => s.QuantityMu);
            Assert.That(Bought(Coal), Is.GreaterThanOrEqualTo(Usual(c)));
            Assert.That(Bought(Other), Is.GreaterThanOrEqualTo(Usual(c) * 9 / 10), "kept for it at outside prices, without the freight");

            // With plenty it orders for the days of the road as well.
            before = c.Carrier.Sent.Count;
            c.Mill.Stock[Coal] = c.Mill.Stock[Other] = 0;
            c.Mill.Cash = 10_000_000_00;
            c.Hours(24);
            Assert.That(Bought(Coal), Is.GreaterThan(Usual(c) + 6 * Daily(c)));
        }

        /// <summary>A mill that bought by a road of thirty days, at a quarter an hour, beside a port.</summary>
        static FreightCity SlowRoadAndPort(BinaryReader saved = null)
        {
            var c = new FreightCity(new[] { Sea, Road(NearEnd) }, new FreightRoute[0], saved: saved);
            c.Carrier.Pace = Quarter;
            c.Carrier.RoadDays = 30;
            c.Carrier.ShipDays = 44;
            return c;
        }

        [Test]
        public void WhenTheCalendarIsSlowedTheQuickerWayIsQuickAgain()
        {
            FreightCity c = SlowRoadAndPort();
            c.Hours(24 * 5);
            Assert.That(c.Mill.QuickDays[Coal], Is.EqualTo(30));

            void Slow(FreightCity city)
            {
                city.Carrier.Pace = Day;
                city.Carrier.RoadDays = 0;
                city.Carrier.ShipDays = 18;
            }

            // Saved after the calendar was slowed and before the economy's next hour: the same as without the save.
            Slow(c);
            FreightCity back = SlowRoadAndPort(new BinaryReader(new MemoryStream(Bytes(c.Write))));
            Slow(back);
            back.Carrier.Now = c.Carrier.Now;
            c.Hours(1);
            back.Hours(1);
            Assert.That(c.Mill.QuickDays[Coal], Is.EqualTo(1), "thirty days at a quarter an hour are eight hours");
            Assert.That(Bytes(back.World.Write), Is.EqualTo(Bytes(c.World.Write)));

            c.Mill.Stock[Coal] = 0;
            int before = c.Carrier.Sent.Count;
            c.Hours(24);
            Assert.That(c.Carrier.Sent.Skip(before).Where(s => s.ToFirm == c.Mill.Id && s.Mode == TransportMode.Road).Sum(s => s.QuantityMu), Is.GreaterThanOrEqualTo(Usual(c) - Daily(c)), "its stock does not wait for a ship");

            // Faster again: what it knows is too short until it orders, not too long.
            c.Carrier.Pace = Quarter;
            c.Hours(1);
            Assert.That(c.Mill.QuickDays[Coal], Is.LessThanOrEqualTo(1));
        }

        /// <summary>A bulk terminal whose wagons go by a sorting yard 2 km off, and from there to the far end of the railway; or to it directly.</summary>
        static FreightCity ByYard(bool yard)
        {
            const long Yard = 50;
            FreightRoute trip = Route(1, yard ? new MapPoint(-2_000, 0) : FarEnd, Bulk(11, 200, 1_000_000));
            trip.Trains = 1;
            var routes = new List<FreightRoute> { trip };
            var c = new FreightCity(new[] { Rail(1, FarEnd), Road(FarEnd) }, routes);
            c.Carrier.Pace = c.Carrier.Rooms.Pace = Day;
            if (yard)
            {
                trip.EdgeKey = Yard;
                trip.Leg = WagonloadLeg.Trip;
                var through = new FreightRoute { Line = 2, YardKey = Yard, Yard = trip.Edge, EdgeKey = 1_002, Edge = FarEnd, Trains = 1, Leg = WagonloadLeg.Through };
                c.Carrier.Book.Terms = new WagonloadTerms { Pace = () => Day };
                c.Carrier.Book.SetYards(new[] { new SortingYard { Key = Yard, Number = 50, At = trip.Edge, Open = true, WagonsPerDay = 100, TrainsHeld = 3, WagonsHeld = 90, TrainWagons = 30 } });
                c.Carrier.Book.SetRoutes(new[] { trip, through });
            }

            c.Carrier.Rooms.Refresh(c.Carrier.Now);
            return c;
        }

        [Test]
        public void AtADayAnHourWagonsByASortingYardCanBeLate()
        {
            // One train to the yard and one from it, each of which may just have left: a day more than a works keeps.
            FreightCity direct = ByYard(false), sorted = ByYard(true);
            int Days(FreightCity c) => c.Carrier.Rooms.Days(1, c.World.Catalog.Goods[Coal], c.Mill.Position, c.Mill.SiteId, FreightDirection.Import);
            Assert.That(Days(direct), Is.InRange(1, direct.World.Tuning.InputStockDays));
            Assert.That(Days(sorted), Is.EqualTo(5));
            direct.Hours(72);
            sorted.Hours(72);
            Assert.That(direct.Carrier.Sent.Where(s => s.ToFirm == direct.Mill.Id).Select(s => s.Mode), Is.All.EqualTo(TransportMode.Rail));
            List<Shipment> sent = sorted.Carrier.Sent.Where(s => s.ToFirm == sorted.Mill.Id).ToList();
            Assert.That(sent[0].Mode, Is.EqualTo(TransportMode.Road), "the usual stock");
            Assert.That(sent.Where(s => s.Mode == TransportMode.Rail).Sum(s => s.QuantityMu), Is.InRange(3 * Daily(sorted), 6 * Daily(sorted)), "the days of the way by rail");
            Assert.That(sorted.Mill.Stock[Coal], Is.GreaterThan(0));
        }

        // ---- saves -----------------------------------------------------------------------

        static byte[] Bytes(Action<BinaryWriter> write)
        {
            var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) write(w);
            return stream.ToArray();
        }

        static EconomyWorld Load(byte[] bytes)
        {
            var world = new EconomyWorld(FreightCity.Catalog, new FixedFiscalRules(), new EconomyServices(), 3, 0);
            using (var r = new BinaryReader(new MemoryStream(bytes))) world.Read(r);
            return world;
        }

        static FreightCity OnTheRails(int hours)
        {
            var c = new FreightCity(new[] { Rail(1, NearEnd) }, new[] { Route(1, NearEnd, Bulk(11, 200, 1_000_000)) });
            c.Carrier.Pace = c.Carrier.Rooms.Pace = Month;
            c.Carrier.Rooms.Refresh(c.Carrier.Now);
            c.Hours(hours);
            return c;
        }

        [Test]
        public void WhatWasPaidAheadIsWorkedOutAgainForASaveOfVersion16()
        {
            FreightCity c = OnTheRails(24 * 33);
            byte[] bytes = Bytes(c.World.Write);
            Assert.That(c.Mill.AheadCents, Is.GreaterThan(0));
            int quick = c.World.Firms.Sum(f => f.QuickDays.Count(d => d > 0)), late = c.World.ShipmentsOnTheWay.Count(s => s.Late);
            Assert.That(c.World.Firms.Last(f => f.AheadCents != 0), Is.SameAs(c.Mill));

            // By the older formula it was less: here next to nothing.
            int at = bytes.Length - (4 + 8 * late) - (4 + 12 * quick) - 8;
            Assert.That(BitConverter.ToInt64(bytes, at), Is.EqualTo(c.Mill.AheadCents));
            BitConverter.GetBytes(1L).CopyTo(bytes, at);
            Assert.That(Load(bytes).Firms[c.Mill.Id].AheadCents, Is.EqualTo(1), "one of today is taken as it is");
            BitConverter.GetBytes(15).CopyTo(bytes, 0);
            long counted = Load(bytes).Firms[c.Mill.Id].AheadCents;
            Assert.That(counted, Is.GreaterThan(1));
            BitConverter.GetBytes(16).CopyTo(bytes, 0);
            Assert.That(Load(bytes).Firms[c.Mill.Id].AheadCents, Is.EqualTo(counted));
        }

        [Test]
        public void ALateShipmentToAFirmThatIsNotThereIsADamagedSave([Values(16, 17)] int version)
        {
            FreightCity c = OnTheRails(48);
            byte[] bytes = Bytes(c.World.Write);
            Shipment s = c.World.ShipmentsOnTheWay.First(x => x.Late);
            byte[] key = Bytes(w =>
            {
                w.Write(s.Id);
                w.Write(s.Good);
                w.Write(s.QuantityMu);
                w.Write(s.MassKg);
                w.Write(s.From.X);
                w.Write(s.From.Z);
                w.Write(s.To.X);
                w.Write(s.To.Z);
                w.Write(s.FromFirm);
            });
            int at = Enumerable.Range(0, bytes.Length - key.Length).First(i => key.Select((b, k) => bytes[i + k] == b).All(same => same)) + key.Length;
            Assert.That(BitConverter.ToInt32(bytes, at), Is.EqualTo(s.ToFirm));
            BitConverter.GetBytes(999).CopyTo(bytes, at);
            BitConverter.GetBytes(version).CopyTo(bytes, 0);
            Assert.Throws<InvalidDataException>(() => Load(bytes));
        }
    }
}
