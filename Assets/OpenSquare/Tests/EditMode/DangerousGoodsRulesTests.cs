using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transit;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The flags of places and stores (#1363, 2.11): dangerous goods need theirs at both, chilled goods get only the room with
    /// sockets, and a rolling road takes tank lorries where its ramp and lorry park are both flagged.
    /// </summary>
    public class FlaggedRoomTests
    {
        const long Key = 11;
        const PlaceFlags Danger = PlaceFlags.DangerousGoods, Cold = PlaceFlags.Reefer;
        static readonly GoodDef Cloth = Made("cloth", CargoClass.General, boxed: true), Acid = Made("acid", CargoClass.General, UnClass.C8, true),
            Fish = Made("cold_fish", CargoClass.Refrigerated, boxed: true), Vaccine = Made("vaccine", CargoClass.Refrigerated, UnClass.C62, true);

        [SetUp, TearDown]
        public void Reset() => ResetRules();

        sealed class Site
        {
            public readonly TerminalModel Work;
            public readonly TerminalRooms Rooms;

            public Site(PlaceFlags pad, params TerminalStore[] stores)
            {
                Work = Terminal(Key, new MapPoint(200, 0), 410f, Place(LoadingPlaceKind.ContainerPad, 1, pad));
                Work.Stores.AddRange(stores);
                var goods = new[] { Cloth, Acid, Fish, Vaccine }.ToDictionary(g => g.Id);
                var book = new RailFreightBook { Goods = id => goods.TryGetValue(id, out GoodDef g) ? g : null };
                book.SetRoutes(new[] { FreightCity.Route(1, FreightCity.NearEnd, Work) });
                Rooms = new TerminalRooms(book, (int id, out MapPoint at) => { at = FreightCity.NearEnd; return id == 1; }, () => 500);
                Rooms.Refresh(0);
            }

            public bool Carries(GoodDef good) => Rooms.Carries(1, good, default, 0, FreightDirection.Import) && Rooms.Carries(1, good, default, 0, FreightDirection.Export);

            public long Room(GoodDef good) => Rooms.RoomKg(1, good, default, 0, FreightDirection.Import, long.MaxValue);

            /// <summary>Books goods to come: they count as on their way.</summary>
            public void Book(GoodDef good, long kg)
            {
                var into = new List<TerminalBooking>();
                Rooms.Book(1, good, default, 0, FreightDirection.Import, kg, into);
                Assert.That(into.Single().Terminal, Is.EqualTo(Key), good.Id);
            }
        }

        static TerminalStore Stack(long tonnes, PlaceFlags flags = PlaceFlags.None) => Store(FreightStorageKind.ContainerStack, tonnes, flags);

        [Test]
        public void DangerousGoodsNeedTheFlagAtThePlaceAndTheStore()
        {
            Assert.That(new Site(PlaceFlags.None, Stack(500)).Carries(Acid), Is.False, "neither");
            Assert.That(new Site(Danger, Stack(500)).Carries(Acid), Is.False, "only the place");
            Assert.That(new Site(PlaceFlags.None, Stack(500, Danger)).Carries(Acid), Is.False, "only the store");
            Assert.That(new Site(Danger, Stack(500, Danger)).Carries(Acid), Is.True, "both");
            Assert.That(new Site(Danger).Carries(Acid), Is.True, "no store at all: beside the place itself");
            Assert.That(new Site(Danger, Stack(500)).Carries(Cloth), Is.True, "other goods as ever");
        }

        [Test]
        public void ItSaysWhyAGoodIsNotTaken()
        {
            GoodRefusal Why(TerminalModel work, GoodDef good) => work.WhyNot(good, FreightDirection.Export);
            Assert.That(Why(new Site(Danger, Stack(500, Danger)).Work, Acid), Is.EqualTo(GoodRefusal.None));
            Assert.That(Why(new Site(PlaceFlags.None, Stack(500)).Work, Acid), Is.EqualTo(GoodRefusal.NoPlace));
            TerminalModel work = new Site(Danger, Stack(500)).Work;
            Assert.That(Why(work, Acid), Is.EqualTo(GoodRefusal.NoStore));
            Assert.That(work.LacksStoreFor(work.Places[0], Acid), Is.True, "its card can say why");
            Assert.That(work.LacksStoreFor(work.Places[0], Cloth), Is.False);
            Assert.That(new Site(PlaceFlags.None, Stack(500)).Work is TerminalModel bare && bare.LacksStoreFor(bare.Places[0], Acid), Is.False, "nobody asked for them");
            TerminalModel cold = new Site(Danger | Cold, Stack(100, Danger)).Work;
            Assert.That(cold.LacksStoreFor(cold.Places[0], Vaccine), Is.True, "it lacks the other flag");

            TerminalModel gas = Terminal(1, default, 200f, Place(LoadingPlaceKind.GasRack, 1, product: TankProduct.Gas));
            GoodDef natural = Good("natural_gas");
            Assert.That(Why(gas, natural), Is.EqualTo(GoodRefusal.None));
            gas.TooLong = 1u << (int)StockClass.Gas;
            Assert.That(Why(gas, natural), Is.EqualTo(GoodRefusal.TooLong), "the track is too short for the wagon there is");
            gas.Wagons &= ~(1u << (int)StockClass.Gas);
            Assert.That(Why(gas, natural), Is.EqualTo(GoodRefusal.NoWagon));
        }

        [Test]
        public void DangerousGoodsInAShedToo()
        {
            GoodDef paint = Made("paint", CargoClass.General, UnClass.C3);
            foreach (bool place in new[] { false, true })
            {
                foreach (bool store in new[] { false, true })
                {
                    TerminalModel t = Terminal(1, default, 410f, Place(LoadingPlaceKind.GoodsDockRail, 2, place ? Danger : PlaceFlags.None));
                    t.Stores.Add(Store(FreightStorageKind.Shed, 100, store ? Danger : PlaceFlags.None));
                    Assert.That(t.Takes(paint, FreightDirection.Export), Is.EqualTo(place && store), $"{place} {store}");
                }
            }
        }

        [Test]
        public void ADangerousGoodThatMustBeColdNeedsBothFlagsAtOneStore()
        {
            Assert.That(new Site(Danger | Cold, Stack(100, Danger), Stack(100, Cold)).Carries(Vaccine), Is.False);
            Assert.That(new Site(Danger | Cold, Stack(100, Danger | Cold)).Carries(Vaccine), Is.True);
        }

        [Test]
        public void FlaggedGoodsGetOnlyTheRoomWithTheirFlag()
        {
            // The pad's own wagon load of 60 t is flagged with it.
            long pad = FreightPlaceRules.BufferKg(LoadingPlaceKind.ContainerPad);
            var site = new Site(Danger, Stack(500), Stack(100, Danger));
            Assert.That(site.Room(Cloth), Is.EqualTo(600_000 + pad));
            Assert.That(site.Room(Acid), Is.EqualTo(100_000 + pad));
            var cold = new Site(Cold, Stack(500), Stack(80, Cold));
            Assert.That(cold.Room(Fish), Is.EqualTo(80_000 + pad), "no sockets elsewhere");
            Assert.That(new Site(Cold, Stack(500)).Room(Fish), Is.EqualTo(pad), "from the lorry to the train only");
        }

        [Test]
        public void GoodsSharingFlaggedRoomAreCountedTogether()
        {
            long pad = FreightPlaceRules.BufferKg(LoadingPlaceKind.ContainerPad);
            var site = new Site(Danger | Cold, Stack(500), Stack(100, Danger), Stack(100, Danger | Cold));
            Assert.That((site.Room(Acid), site.Room(Fish), site.Room(Vaccine)), Is.EqualTo((200_000 + pad, 100_000 + pad, 100_000 + pad)));
            // On its way: twice the room may be promised, so what is promised comes off double the room.
            site.Book(Fish, 2 * (100_000 + pad));
            Assert.That(site.Room(Fish), Is.Zero);
            Assert.That(site.Room(Vaccine), Is.Zero, "the fish has the only cold room");
            Assert.That(site.Room(Acid), Is.EqualTo(200_000), "the stack without sockets, twice");
            Assert.That(site.Room(Cloth), Is.EqualTo(700_000 + pad), "still under its stock's cap");
            site.Book(Acid, 200_000);
            Assert.That(site.Room(Acid), Is.Zero);
            Assert.That(site.Room(Cloth), Is.EqualTo(700_000 + pad));
        }

        [Test]
        public void OtherGoodsDoNotTakeTheFlaggedRoomWhileThereIsRoomElsewhere()
        {
            long pad = FreightPlaceRules.BufferKg(LoadingPlaceKind.ContainerPad);
            var site = new Site(Danger, Stack(500), Stack(100, Danger));
            site.Book(Cloth, 1_000_000);
            Assert.That(site.Room(Acid), Is.EqualTo(100_000 + pad));
            site.Book(Cloth, 220_000);
            Assert.That(site.Room(Acid), Is.EqualTo(2 * (600_000 + pad) - 1_220_000), "all but that is full");
        }

        [Test]
        public void ParcelsNeverCarryDangerousGoodsAndTrailersOnlyWithTheFlag()
        {
            var parcels = new TerminalModel { Parcels = true };
            parcels.Places.Add(Place(LoadingPlaceKind.ParcelPlatform, 4, Danger));
            GoodDef cloth = Good("textiles"), acid = Made("acid", CargoClass.General, UnClass.C8, true);
            acid.Air = cloth.Air;
            Assert.That(parcels.TakesParcels(cloth), Is.True);
            Assert.That(parcels.TakesParcels(acid), Is.False);
            foreach (bool flagged in new[] { false, true })
            {
                PlaceFlags flags = flagged ? Danger : PlaceFlags.None;
                TerminalModel t = Terminal(1, default, 410f, Place(LoadingPlaceKind.TrailerTransfer, 2, flags));
                t.Stores.Add(Store(FreightStorageKind.TrailerPark, 200, flags));
                Assert.That(t.StockOf(acid), Is.EqualTo(flagged ? StockClass.Trailer : StockClass.None));
            }
        }

        [Test]
        public void ARollingRoadTakesDangerousGoodsWhereRampAndLorryParkAreFlagged()
        {
            foreach (bool ramp in new[] { false, true })
            {
                foreach (bool park in new[] { false, true })
                {
                    TerminalModel t = Terminal(1, default, 410f, Place(LoadingPlaceKind.RollingRoadRamp, 1, ramp ? Danger : PlaceFlags.None));
                    t.Stores.Add(new TerminalStore { Kind = FreightStorageKind.LorryPark, Bays = 8, Flags = park ? Danger : PlaceFlags.None });
                    Assert.That(t.RollingRoadTakesDangerous, Is.EqualTo(ramp && park), $"{ramp} {park}");
                }
            }

            Assert.That(Terminal(1, default, 410f, Place(LoadingPlaceKind.RollingRoadRamp, 1, Danger)).RollingRoadTakesDangerous, Is.False, "nowhere to wait");
        }

        [Test]
        public void ExplosivesNeverRideAndOtherDangerousGoodsWhereTheyMay()
        {
            var plain = new RollingRoadSite { Line = 1 };
            var flagged = new RollingRoadSite { Line = 2, DangerousGoods = true };
            foreach (string id in new[] { "fuel", "crude_oil", "chemicals", "natural_gas" })
            {
                Assert.That((RollingRoads.MayRide(Good(id), plain), RollingRoads.MayRide(Good(id), flagged)), Is.EqualTo((false, true)), id);
            }

            foreach (string id in new[] { "milk", "textiles" }) Assert.That(RollingRoads.MayRide(Good(id), plain) && RollingRoads.MayRide(Good(id), flagged), Is.True, id);
            for (UnClass c = UnClass.C11; c <= UnClass.C16; c++) Assert.That(RollingRoads.MayRide(Made("bombs", CargoClass.General, c), flagged), Is.False, c.ToString());
            GoodDef also = Made("rockets", CargoClass.General, UnClass.C3);
            also.UnSubsidiary = UnClass.C13;
            Assert.That(RollingRoads.MayRide(also, flagged), Is.False, "nor what is an explosive besides");
            Assert.That(RollingRoads.MayRide(null, flagged), Is.False);
        }
    }

    /// <summary>
    /// Trains formed by RID 7.5.3 as the services load them (#1363): at a terminal, at the map's edge, late, and at an old yard.
    /// </summary>
    public class DangerousTrainTests
    {
        const long Yard = 11, Edge = 1_001;
        const int Line = 1;
        const long Wagon = RailFreight.KgPerWagon;
        static readonly GoodDef Bombs = Made("bombs", CargoClass.General, UnClass.C11, true), Paint = Made("paint", CargoClass.General, UnClass.C3, true),
            Cloth = Made("cloth", CargoClass.General, boxed: true);

        TerminalModel m_Work;
        TerminalTrains m_Trains;
        RailFreightBook m_Book;

        [SetUp]
        public void SetUp()
        {
            ResetRules();
            RailRules.Current = null;
            FreightTrains.Clear();
            // Room for a locomotive and four container wagons.
            m_Work = Terminal(Yard, default, 110f, Place(LoadingPlaceKind.ContainerPad, 2, PlaceFlags.DangerousGoods));
            m_Trains = TerminalTrains.Of(null, new YardTrack(RailRules.StandardGaugeMm, false, false), m_Work, null, null, null);
            m_Book = new RailFreightBook { Goods = id => id == "bombs" ? Bombs : id == "paint" ? Paint : id == "cloth" ? Cloth : null };
            m_Book.SetRoutes(new[] { FreightCity.Route(Line, FreightCity.NearEnd, m_Work) });
        }

        [TearDown]
        public void TearDown()
        {
            ResetRules();
            FreightTrains.Clear();
        }

        void Put(long shipment, string good, long kg, bool atEdge) => m_Book.Consign(new Consignment
        {
            Shipment = shipment, Good = good, Line = Line, BoardKey = atEdge ? Edge : Yard, AlightKey = atEdge ? Yard : Edge, MassKg = kg, Cargo = CargoClass.General, Stock = StockClass.Box, ToFirm = atEdge ? 5 : -1,
        });

        TerminalVisit Call(bool edge, int run, ulong tick = 1) =>
            TerminalVisits.Call(m_Book, m_Trains, edge ? null : m_Work, Line, run, edge ? Edge : Yard, edge ? Yard : Edge, tick, m_Trains.Default, StockClass.Box);

        [Test]
        public void ExplosivesKeepAWagonFromWhatBurnsAtBothEnds([Values] bool edge)
        {
            Assert.That(m_Trains.Default, Is.SameAs(RailFreight.TrainOf(4)));
            Put(1, "paint", Wagon, edge);
            Put(2, "bombs", 200_000, edge);
            Call(edge, 0);
            Assert.That(m_Book.AboardKg(Line, 0), Is.EqualTo(3 * Wagon), "a wagon of paint, an empty one, two of explosives");
            Assert.That(m_Book.WaitingKg(Line), Is.EqualTo(200_000 - 2 * Wagon));
            Call(edge, 1);
            Assert.That(m_Book.AboardKg(Line, 1), Is.EqualTo(200_000 - 2 * Wagon), "the rest by the next train");
            Assert.That(m_Book.WaitingKg(Line), Is.Zero);
        }

        [Test]
        public void HarmlessGoodsAreTheGap()
        {
            Put(1, "paint", Wagon, false);
            Put(2, "cloth", Wagon, false);
            Put(3, "bombs", 200_000, false);
            Call(false, 0);
            Assert.That(m_Book.AboardKg(Line, 0), Is.EqualTo(4 * Wagon), "no wagon goes empty");
        }

        [Test]
        public void WhatComesLateIsFormedWithTheRest()
        {
            Put(1, "bombs", 3 * Wagon, false);
            TerminalVisit v = Call(false, 0);
            Assert.That(m_Book.AboardKg(Line, 0), Is.EqualTo(3 * Wagon));
            Put(2, "paint", 10_000, false);
            StockClass stock = v.Stock;
            Assert.That(TerminalVisits.LoadLate(m_Book, m_Trains, Line, 0, Yard, Edge, 9, v.Train, ref stock), Is.Zero, "no wagon would be left between");
            Put(3, "cloth", 10_000, false);
            Assert.That(TerminalVisits.LoadLate(m_Book, m_Trains, Line, 0, Yard, Edge, 9, v.Train, ref stock), Is.EqualTo(10_000));
        }

        [Test]
        public void ATrainWithoutExplosivesIsFilledByWeight()
        {
            Put(1, "paint", 100_000, false);
            Put(2, "cloth", 300_000, false);
            Call(false, 0);
            Assert.That(m_Book.AboardKg(Line, 0), Is.EqualTo(4 * Wagon));
        }

        [Test]
        public void AnOldYardsTrainIsFormedByItsOwnWagons()
        {
            using ModPackage german = ModPackage.Open(Path.Combine(Packages, "core.vehicles-germany"));
            AssetCatalog catalog = AssetCatalog.Build(new[] { german }, new List<string>());
            TransitVehicleType train = FreightTrains.Make(catalog.Find("core.vehicles-germany/de-freight-diesel"), catalog.Find("core.vehicles-germany/de-hopper-wagon"), 6);
            long wagon = FreightTrains.WagonKg(train);
            Assert.That(FreightTrains.CargoKg(train), Is.EqualTo(6 * wagon));
            Assert.That(wagon, Is.Not.EqualTo(Wagon), "else this says nothing");
            Put(1, "paint", 1_000, false);
            Put(2, "bombs", 10 * wagon, false);
            Assert.That(TerminalVisits.LoadOld(m_Book, Line, 0, Yard, 1, train, null), Is.EqualTo(1_000 + 4 * wagon), "one of paint, one empty, four of explosives");
            Assert.That(TerminalVisits.LoadOld(m_Book, Line, 0, Yard, 2, train, null), Is.Zero, "nor late");

            // Without explosives by weight, as ever, whatever the wagons.
            Put(3, "cloth", 10 * wagon, false);
            Assert.That(TerminalVisits.LoadOld(m_Book, Line, 1, Yard, 3, null, CargoClass.Timber), Is.Zero, "a timber train takes timber only");
            m_Book.Goods = null;
            Assert.That(TerminalVisits.LoadOld(m_Book, Line, 1, Yard, 3, train, null), Is.EqualTo(6 * wagon));
        }
    }
}
