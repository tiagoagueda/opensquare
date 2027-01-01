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
    /// Slow supply lines (#1694): goods by rail are days of the calendar on the way when it runs faster than the trains, so firms
    /// order that much further ahead, terminals take that much more, and each lorry at a yard stands for several.
    /// </summary>
    public class SupplyOrderTests
    {
        const int Coal = 1;

        /// <summary>A week and a month an hour (<see cref="TransitSampling.Factor"/>).</summary>
        const int Week = 168, Month = 720;

        [SetUp]
        public void SetUp() => FreightPlaceRules.Set(AllKinds());

        [TearDown]
        public void TearDown() => ResetRules();

        static FreightRoute Track(long tonnes = 1_000_000) => Route(1, NearEnd, Bulk(11, 200, tonnes));

        static FreightCity City(int pace, FreightRoute route, params ExternalLinkView[] more)
        {
            var c = new FreightCity(new[] { Rail(1, NearEnd) }.Concat(more).ToList(), new[] { route });
            c.Carrier.Rooms.Pace = pace;
            return c;
        }

        /// <summary>What the mill burns a day, and the four days' it likes to keep.</summary>
        static long Daily(FreightCity c) => 40_000L * c.Mill.Employees.Count;

        static long Usual(FreightCity c) => Daily(c) * c.World.Tuning.InputStockDays;

        static long Has(FreightCity c) => c.Mill.Stock[Coal] + c.Mill.InTransit[Coal];

        [Test]
        public void TheDaysOfAWayGoByThePace()
        {
            Assert.That(DeliveryTimes.Days(3_600, 1), Is.Zero);
            Assert.That(DeliveryTimes.Days(3_600, 24), Is.EqualTo(1));
            Assert.That(DeliveryTimes.Days(3_600, Week), Is.EqualTo(7));
            Assert.That(DeliveryTimes.Days(3_600, Month), Is.EqualTo(30));
            Assert.That(DeliveryTimes.Days(-5, 0), Is.Zero);
            FreightRoute few = Track(), many = Track();
            few.Trains = 1;
            many.Trains = 4;
            var firm = new MapPoint(300, 0);
            Assert.That(DeliveryTimes.RailSeconds(few, firm), Is.GreaterThan(DeliveryTimes.RailSeconds(many, firm)), "a longer wait for a train");
            Assert.That(DeliveryTimes.RailSeconds(many, new MapPoint(5_000, 0)), Is.GreaterThan(DeliveryTimes.RailSeconds(many, firm)), "a longer way by lorry");
        }

        [Test]
        public void AFirmOrdersForTheDaysOnTheWay([Values(Week, Month)] int pace)
        {
            FreightRoute route = Track();
            FreightCity c = City(pace, route);
            c.Hours(72);
            int days = DeliveryTimes.RailDays(route, c.Mill.Position, pace);
            Assert.That(days, Is.GreaterThan(0));
            Assert.That(c.Mill.DeliveryDays[Coal], Is.EqualTo(days));
            long target = Usual(c) + Daily(c) * System.Math.Min(days, c.World.Tuning.MostDeliveryDays);
            Assert.That(Has(c), Is.LessThanOrEqualTo(target), "no more than that, however often it looks");
            Assert.That(Has(c), Is.GreaterThanOrEqualTo(target - Usual(c) * 4 / 10));
        }

        [Test]
        public void WithTheCalendarAsSlowAsTheTrainsItOrdersAsItAlwaysDid()
        {
            FreightCity c = City(1, Track());
            c.Hours(72);
            Assert.That(c.Mill.DeliveryDays.Max(), Is.Zero);
            Assert.That(Has(c), Is.InRange(Usual(c) * 6 / 10, Usual(c)));
        }

        [Test]
        public void ItOrdersNoFurtherAheadThanTheMost()
        {
            FreightCity c = City(Month, Track());
            c.World.Tuning.MostDeliveryDays = 3;
            c.Hours(72);
            Assert.That(c.Mill.DeliveryDays[Coal], Is.GreaterThan(3));
            Assert.That(Has(c), Is.InRange(Usual(c) + 1, Usual(c) + 3 * Daily(c)));
        }

        static void PayAMonth(Firm firm, long cents)
        {
            for (int i = 0; i < firm.Employees.Count; i++)
            {
                Employee e = firm.Employees[i];
                e.MonthlyWageCents = cents;
                firm.Employees[i] = e;
            }
        }

        [Test]
        public void WhatIsForTheWayIsBoughtWithWhatItCanSpare()
        {
            FreightCity c = City(Month, Track());
            PayAMonth(c.Mill, 4_000_000_00);
            c.Hours(49);
            Assert.That(c.Mill.DeliveryDays[Coal], Is.GreaterThan(0));
            Assert.That(c.Mill.Cash, Is.GreaterThan(0));
            Assert.That(Has(c), Is.GreaterThan(Usual(c)), "ten million less eight are to spare");

            FreightCity poor = City(Month, Track());
            PayAMonth(poor.Mill, 6_000_000_00);
            poor.Hours(49);
            Assert.That(poor.Mill.DeliveryDays[Coal], Is.GreaterThan(0));
            Assert.That(Has(poor), Is.InRange(Usual(poor) * 6 / 10, Usual(poor)), "the wages come first; the usual stock is bought as ever");
        }

        /// <summary>The town's goods, but the mill uses salt as it does coal: both come from outside.</summary>
        static GoodsCatalog WithSalt()
        {
            var c = new GoodsCatalog();
            c.Add(new GoodDef { Id = "grain", Sector = GoodSector.Primary, Cargo = CargoClass.Bulk, WorldPriceCents = 230_00 });
            c.Add(new GoodDef { Id = "coal", Sector = GoodSector.Primary, Cargo = CargoClass.Bulk, WorldPriceCents = 90_00 });
            c.Add(new GoodDef { Id = "flour", Sector = GoodSector.Primary, Cargo = CargoClass.General, WorldPriceCents = 400_00 });
            c.Add(new GoodDef { Id = "salt", Sector = GoodSector.Primary, Cargo = CargoClass.Bulk, WorldPriceCents = 90_00 });
            var farm = new IndustryDef { Id = "farm", LandUse = "agricultural", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2 };
            farm.Outputs.Add(new GoodRate(0, 1_000));
            c.Add(farm);
            var mill = new IndustryDef { Id = "mill", LandUse = "industrial", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2 };
            mill.Inputs.Add(new GoodRate(Coal, 40_000));
            mill.Inputs.Add(new GoodRate(3, 40_000));
            mill.Outputs.Add(new GoodRate(2, 1));
            c.Add(mill);
            return c;
        }

        [Test]
        public void TheUsualStockOfEveryGoodComesBeforeWhatIsForTheWay()
        {
            var c = new FreightCity(new[] { Rail(1, NearEnd) }, new[] { Track() }, catalog: WithSalt());
            c.Carrier.Rooms.Pace = Month;
            c.Mill.DeliveryDays[Coal] = c.Mill.DeliveryDays[3] = 30;
            long usual = EconomyMath.Value(Usual(c), 90_00);
            c.Mill.Cash = usual * 4; // enough for both and some days, not for thirty of the first
            c.Hours(2);
            Assert.That(Has(c), Is.GreaterThan(Usual(c)), "some of the coal is for the way");
            Assert.That(c.Mill.Stock[3] + c.Mill.InTransit[3], Is.GreaterThanOrEqualTo(Usual(c) * 6 / 10), "and there was money for the salt");
        }

        [Test]
        public void GoodsPaidForAheadAreNoLoss()
        {
            // The first month a firm orders ahead it pays for that on top. Its sales are set, to leave less than that missing or more.
            Firm Reviewed(int missingHalves)
            {
                FreightCity c = City(Month, Track());
                while (GameCalendar.MonthNumber(c.World.NowMs + EconomyMath.MsPerHour) == GameCalendar.MonthNumber(c.World.NowMs)) c.Hours(1);
                Assert.That(c.Mill.DeliveryDays[Coal], Is.GreaterThan(20));
                long ahead = EconomyMath.Value(System.Math.Min(c.Mill.InTransit[Coal], Daily(c) * c.Mill.DeliveryDays[Coal]), 90_00);
                c.Mill.ThisMonth.Rent += ahead * 2; // so that it sold something in both cases
                c.Mill.ThisMonth.Sales = c.Mill.ThisMonth.Costs - c.Mill.ThisMonth.Exports - ahead * missingHalves / 2;
                Assert.That(c.Mill.ThisMonth.Revenue, Is.GreaterThan(0));
                c.Hours(1);
                Assert.That(c.Mill.LastMonth.Profit, Is.LessThan(0), "in its books, which show what it paid");
                return c.Mill;
            }

            Firm fine = Reviewed(1), losing = Reviewed(3);
            Assert.That(fine.AheadCents, Is.GreaterThan(0));
            Assert.That(fine.LossMonths, Is.Zero);
            Assert.That(losing.LossMonths, Is.EqualTo(1), "a real loss is one still");
        }

        [Test]
        public void ALinkThatIsThereWithinTheDayBringsOnlyTheUsual()
        {
            // The town's only terminal takes boxes: the coal comes by road.
            FreightRoute boxes = Route(1, NearEnd, Terminal(11, new MapPoint(200, 0), 410f, Place(LoadingPlaceKind.ContainerPad)));
            FreightCity c = City(Month, boxes, new ExternalLinkView { Id = 2, Mode = TransportMode.Road, Position = NearEnd });
            c.Hours(2);
            c.Mill.DeliveryDays[Coal] = 30;
            c.Hours(72);
            Assert.That(Has(c), Is.InRange(1, Usual(c)));
            Assert.That(c.Mill.DeliveryDays[Coal], Is.LessThan(30), "each quick order halves what it reckons with");
        }

        /// <summary>A town whose coal comes by road: its only terminal takes boxes.</summary>
        static FreightCity ByRoad(int days)
        {
            FreightRoute boxes = Route(1, NearEnd, Terminal(11, new MapPoint(200, 0), 410f, Place(LoadingPlaceKind.ContainerPad)));
            FreightCity c = City(Month, boxes, new ExternalLinkView { Id = 2, Mode = TransportMode.Road, Position = NearEnd });
            c.Carrier.RoadDays = days;
            return c;
        }

        [Test]
        public void ByRoadAFirmOrdersForTheDaysOnTheWayToo()
        {
            FreightCity c = ByRoad(5);
            c.Hours(72);
            Assert.That(c.Mill.DeliveryDays[Coal], Is.EqualTo(5));
            long target = Usual(c) + 5 * Daily(c);
            Assert.That(Has(c), Is.InRange(target - Usual(c) * 4 / 10, target));

            // A quicker road: each order halves the days, down to what it takes now.
            c.Carrier.RoadDays = 1;
            c.Hours(24 * 20);
            Assert.That(c.Mill.DeliveryDays[Coal], Is.EqualTo(1));
            Assert.That(Has(c), Is.LessThanOrEqualTo(Usual(c) + Daily(c)));
        }

        [Test]
        public void WhatIsForTheWayByRoadIsBoughtWithWhatItCanSpareToo()
        {
            FreightCity poor = ByRoad(5);
            PayAMonth(poor.Mill, 6_000_000_00);
            poor.Hours(49);
            Assert.That(poor.Mill.DeliveryDays[Coal], Is.EqualTo(5));
            Assert.That(Has(poor), Is.InRange(1, Usual(poor)));
        }

        [Test]
        public void WithNobodyToBuyFromItIsShortOfItsUsualStockAlone()
        {
            // A town whose railway is gone, with ten days' coal at the mill; it still reckons with the days of the railway, or never did.
            FreightCity Town(bool learned)
            {
                FreightCity c = City(Month, Track());
                c.Hours(49);
                Assert.That(c.Mill.DeliveryDays[Coal], Is.GreaterThan(20));
                c.CutOff();
                c.Mill.InTransit[Coal] = 0;
                c.Mill.Stock[Coal] = 10 * Daily(c);
                if (!learned) c.Mill.DeliveryDays[Coal] = 0;
                return c;
            }

            FreightCity slow = Town(true), plain = Town(false);
            int days = slow.Mill.DeliveryDays[Coal];
            long unmet = slow.World.GoodsThisMonth[Coal].UnmetMu, last = 0;
            Assert.That(unmet, Is.Zero);
            for (int day = 1; day <= 25; day++)
            {
                slow.Hours(24);
                plain.Hours(24);
                GoodStats a = slow.World.GoodsThisMonth[Coal], b = plain.World.GoodsThisMonth[Coal];
                Assert.That(a.UnmetMu, Is.EqualTo(b.UnmetMu), "missing by day " + day);
                Assert.That(a.ImportValueCents - a.ImportCents, Is.EqualTo(b.ImportValueCents - b.ImportCents), "room for a maker by day " + day);
                if (day == 5) Assert.That(a.UnmetMu, Is.Zero, "its shelves are full enough");
                last = a.UnmetMu - unmet;
                unmet = a.UnmetMu;
            }

            Assert.That(slow.Mill.Stock[Coal], Is.LessThan(Daily(slow)));
            Assert.That(last, Is.GreaterThan(Usual(slow) * 6 / 10).And.LessThanOrEqualTo(Usual(slow)), "a day");
            Assert.That(slow.Mill.DeliveryDays[Coal], Is.EqualTo(days), "nothing was bought: nothing learnt");
        }

        [Test]
        public void ALinkThatIsFullForNowIsNoShortage([Values(0, 30)] int days)
        {
            FreightCity c = City(1, Track(100));
            c.Hours(2);
            c.Mill.DeliveryDays[Coal] = days;
            c.Hours(72);
            GoodStats coal = c.World.GoodsThisMonth[Coal];
            Assert.That(c.Mill.InTransit[Coal], Is.InRange(1L, Usual(c) - 1), "the terminal has no room for more");
            Assert.That(coal.ImportedMu, Is.GreaterThan(0));
            Assert.That(coal.UnmetMu, Is.Zero);
            Assert.That(coal.ImportValueCents, Is.EqualTo(coal.ImportCents));
        }

        [Test]
        public void ATerminalHasRoomForTheDaysBetweenItsTrains()
        {
            FreightRoute route = Track(100);
            var uses = new List<TerminalUse>();
            FreightCity slow = City(1, route), fast = City(Month, route);
            slow.Carrier.Rooms.Uses(route.Work, 0, uses);
            long once = uses.Single(u => u.Stock == StockClass.Bulk).CapKg;
            Assert.That(once, Is.EqualTo(100_000));
            uses.Clear();
            fast.Carrier.Rooms.Uses(route.Work, 0, uses);
            long turns = 1 + DeliveryTimes.RailDays(route, route.Yard, Month);
            Assert.That(uses.Single(u => u.Stock == StockClass.Bulk).CapKg, Is.EqualTo(once * turns));
            slow.Hours(48);
            fast.Hours(48);
            Assert.That(slow.Mill.InTransit[Coal], Is.LessThanOrEqualTo(2 * once));
            Assert.That(fast.Mill.InTransit[Coal], Is.GreaterThan(2 * once));
        }

        [Test]
        public void TheDaysAreSavedAndAnOlderSaveHasNone()
        {
            FreightRoute route = Track();
            FreightCity c = City(Month, route);
            c.Hours(24 * 33); // over a month's end, so that it was reviewed
            int known = c.World.Firms.Sum(f => f.DeliveryDays.Count(d => d > 0));
            Assert.That(known, Is.GreaterThan(0));
            int ahead = c.World.Firms.Count(f => f.AheadCents != 0);
            Assert.That(c.Mill.AheadCents, Is.GreaterThan(0));
            byte[] all = Bytes(c.World.Write);
            EconomyWorld back = Load(all);
            Assert.That(back.Firms[c.Mill.Id].DeliveryDays, Is.EqualTo(c.Mill.DeliveryDays));
            Assert.That(back.Firms[c.Mill.Id].AheadCents, Is.EqualTo(c.Mill.AheadCents));
            Assert.That(Bytes(back.Write), Is.EqualTo(all));

            // Version 15: without what was paid ahead (how many, then firm and cents of each) and the days of a quicker way, of which
            // there are none, at their end. It is worked out.
            Assert.That(c.World.Firms.Sum(f => f.QuickDays.Sum()), Is.Zero);
            byte[] before = all.Take(all.Length - 4 - 4 - 4 - 12 * ahead).ToArray();
            System.BitConverter.GetBytes(15).CopyTo(before, 0);
            EconomyWorld counted = Load(before);
            Assert.That(counted.Firms[c.Mill.Id].DeliveryDays, Is.EqualTo(c.Mill.DeliveryDays));
            Assert.That(counted.Firms[c.Mill.Id].AheadCents, Is.GreaterThan(0), "no jump at the next review");

            // Version 13: without the days before that too (how many, then firm, good and days of each). Before the first month's
            // end, since the months of the history were shorter then (version 15).
            c = City(Month, Track());
            c.Hours(48);
            known = c.World.Firms.Sum(f => f.DeliveryDays.Count(d => d > 0));
            Assert.That(known, Is.GreaterThan(0));
            Assert.That(c.World.Firms.Count(f => f.AheadCents != 0), Is.Zero);
            Assert.That(c.World.History, Is.Empty);
            all = Bytes(c.World.Write);
            byte[] old = all.Take(all.Length - 4 - 4 - 4 - 4 - 12 * known).ToArray();
            System.BitConverter.GetBytes(13).CopyTo(old, 0);
            EconomyWorld older = Load(old);
            Assert.That(older.Firms[c.Mill.Id].DeliveryDays, Is.EqualTo(new int[Catalog.Goods.Count]));
            Assert.That(older.Firms[c.Mill.Id].InTransit[Coal], Is.EqualTo(c.Mill.InTransit[Coal]));
        }

        /// <summary>A town whose coal comes by rail, the cheapest way, or by road in three days.</summary>
        static FreightCity ByBoth(BinaryReader saved = null)
        {
            FreightRoute route = Track();
            var c = new FreightCity(new[] { Rail(1, NearEnd), new ExternalLinkView { Id = 2, Mode = TransportMode.Road, Position = NearEnd } }, new[] { route }, saved: saved);
            c.Carrier.RoadDays = 3;
            c.Carrier.Rooms.Pace = Month;
            c.Carrier.Rooms.Refresh(c.Carrier.Now);
            return c;
        }

        [Test]
        public void UntilTheTrainComesItsUsualStockIsBoughtByRoad()
        {
            // No train comes here: what goes by rail stays on the way.
            FreightCity c = ByBoth();
            c.Hours(24 * 5);
            int days = c.Mill.DeliveryDays[Coal];
            Assert.That(days, Is.GreaterThan(20), "it reckons with the railway");
            Assert.That(c.Mill.QuickDays[Coal], Is.EqualTo(3), "and with the road");
            long byRail = c.Carrier.Sent.Where(s => s.Mode == TransportMode.Rail && s.ToFirm == c.Mill.Id).Sum(s => s.QuantityMu);
            Assert.That(byRail, Is.InRange(Daily(c) * (days - 4), Daily(c) * days), "the days on the way go by rail");
            for (int day = 0; day < 20; day++)
            {
                c.Hours(24);
                Assert.That(c.Mill.Stock[Coal], Is.GreaterThanOrEqualTo(Daily(c)), "day " + day);
                Assert.That(c.Mill.Stock[Coal] + c.Mill.InTransit[Coal] - byRail, Is.LessThanOrEqualTo(Usual(c) + 3 * Daily(c)), "no more than it needs by road");
            }

            Assert.That(c.Mill.DeliveryDays[Coal], Is.EqualTo(days), "what came by road taught it nothing of the railway");
        }

        [Test]
        public void TheDaysOfTheQuickerWayAreSavedAndAnOlderSaveHasNone()
        {
            FreightCity c = ByBoth();
            c.Hours(24 * 9);
            Assert.That(c.Mill.QuickDays[Coal], Is.GreaterThan(0));
            byte[] all = Bytes(c.World.Write);
            FreightCity back = ByBoth(new BinaryReader(new MemoryStream(Bytes(c.Write))));
            Assert.That(back.Mill.QuickDays, Is.EqualTo(c.Mill.QuickDays));
            Assert.That(Bytes(back.World.Write), Is.EqualTo(all));
            back.Carrier.Now = c.Carrier.Now;
            back.Carrier.Rooms.Refresh(back.Carrier.Now);
            c.Hours(24 * 9);
            back.Hours(24 * 9);
            Assert.That(Bytes(back.World.Write), Is.EqualTo(Bytes(c.World.Write)), "and it goes on the same");

            // Version 16: without them at the end (how many, then firm, good and days of each) and the late shipments (how many, then the id of each).
            int late = c.World.ShipmentsOnTheWay.Count(s => s.Late);
            Assert.That(late, Is.GreaterThan(0));
            byte[] before = all.Take(all.Length - 4 - 12 - 4 - 8 * late).ToArray();
            System.BitConverter.GetBytes(16).CopyTo(before, 0);
            EconomyWorld older = Load(before);
            Assert.That(older.Firms[c.Mill.Id].QuickDays, Is.EqualTo(new int[Catalog.Goods.Count]));
            Assert.That(older.Firms[c.Mill.Id].DeliveryDays[Coal], Is.GreaterThan(0));
        }

        static ExternalLinkView Sea => new ExternalLinkView { Id = 3, Mode = TransportMode.Sea, Position = NearEnd };

        [Test]
        public void ByShipItOrdersForTheDaysOnTheWayAtADayAnHourToo()
        {
            // At a day an hour nothing by road is days on the way; ships come weeks apart.
            var c = new FreightCity(new[] { Sea }, new FreightRoute[0]);
            c.Carrier.ShipDays = 18;
            c.Hours(72);
            Assert.That(c.Mill.DeliveryDays[Coal], Is.EqualTo(18));
            Assert.That(Has(c), Is.InRange(Usual(c) * 6 / 10 + 18 * Daily(c), Usual(c) + 18 * Daily(c)));
        }

        [Test]
        public void UntilTheShipComesItsUsualStockIsBoughtByRoad()
        {
            var c = new FreightCity(new[] { Sea, new ExternalLinkView { Id = 2, Mode = TransportMode.Road, Position = NearEnd } }, new FreightRoute[0]);
            c.Carrier.ShipDays = 18;
            c.Hours(24 * 4);
            List<Shipment> sent = c.Carrier.Sent.Where(s => s.ToFirm == c.Mill.Id).ToList();
            List<Shipment> first = sent.Where(s => s.DispatchedMs == sent[0].DispatchedMs).ToList();
            Assert.That(first, Is.All.Matches<Shipment>(s => s.Mode == TransportMode.Road));
            Assert.That(first.Sum(s => s.QuantityMu), Is.EqualTo(Usual(c)), "the usual stock at once");
            Assert.That(c.Mill.DeliveryDays[Coal], Is.EqualTo(18));
            Assert.That(c.Mill.QuickDays[Coal], Is.EqualTo(1));
            Assert.That(sent.Where(s => s.Mode == TransportMode.Sea).Sum(s => s.QuantityMu), Is.InRange(14 * Daily(c), 22 * Daily(c)), "and by sea for later");
            Assert.That(c.Mill.Stock[Coal], Is.GreaterThan(Daily(c)));
        }

        static byte[] Bytes(System.Action<BinaryWriter> write)
        {
            var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) write(w);
            return stream.ToArray();
        }

        static EconomyWorld Load(byte[] bytes)
        {
            var world = new EconomyWorld(Catalog, new FixedFiscalRules(), new EconomyServices(), 3, 0);
            using (var r = new BinaryReader(new MemoryStream(bytes))) world.Read(r);
            return world;
        }

        [Test]
        public void ALorryTakesTheGoodsOfAsManyAsItStandsFor()
        {
            foreach (long kg in new[] { 0L, 50, 1_400, 5_000, 25_000, 55_000, 640_000 })
            {
                Assert.That(Deliveries.Split(kg, 1), Is.EqualTo(Deliveries.Split(kg)));
                Assert.That(Deliveries.Split(kg, Month).Sum(l => l.MassKg), Is.EqualTo(System.Math.Max(1, kg)));
                Assert.That(Deliveries.Split(kg, Month).Count, Is.EqualTo(1));
            }

            Assert.That(Deliveries.Split(5_000, Month).Single().Vehicle, Is.EqualTo(DeliveryVehicle.RigidLorry), "of the kind that would go");
            DeliveryLoad one = Deliveries.Split(640_000, Month).Single();
            Assert.That((one.Vehicle, one.StandsFor), Is.EqualTo((DeliveryVehicle.ArticulatedLorry, 26L)));
            Assert.That(Deliveries.Split(640_000, 24).Select(l => (l.MassKg, l.StandsFor)), Is.EqualTo(new[] { (600_000L, 24L), (40_000L, 2L) }));
            Assert.That(Deliveries.SplitInVans(14_000, 24).Single().StandsFor, Is.EqualTo(10));
            Assert.That(Deliveries.Split(55_000).Select(l => l.StandsFor), Is.All.EqualTo(1));
        }

        [Test]
        public void AGateHandlesTheSameTonnesADayAtEveryPace()
        {
            float alone = Deliveries.Split(500_000).Sum(l => Deliveries.HandlingSeconds(l, CargoClass.General, BayKind.Dock));
            foreach (int pace in new[] { 1, 24, Week, Month })
            {
                float together = Deliveries.Split(500_000, pace).Sum(l => TrailerLorries.HandlingSeconds(l, CargoClass.General, BayKind.Dock, true, StockClass.Box, pace));
                Assert.That(together * pace, Is.EqualTo(alone).Within(1f), "seconds of the calendar");
            }

            var trailers = new DeliveryLoad { Vehicle = DeliveryVehicle.ArticulatedLorry, MassKg = 100_000 };
            Assert.That(TrailerLorries.HandlingSeconds(trailers, CargoClass.General, BayKind.Dock, true, StockClass.Trailer, Week) * Week, Is.EqualTo(4f * FreightPlaceRules.Current.TrailerDropSeconds).Within(0.1f));

            // Sent at a month an hour, there when the player has slowed to a day an hour: no longer than one lorry stands.
            DeliveryLoad many = Deliveries.Split(2_500_000, Month).Single();
            Assert.That(Deliveries.HandlingSeconds(many, CargoClass.General, BayKind.Dock, 24),
                Is.EqualTo(Deliveries.HandlingSeconds(new DeliveryLoad { Vehicle = many.Vehicle, MassKg = 25_000 }, CargoClass.General, BayKind.Dock)).Within(0.1f));
        }
    }
}
