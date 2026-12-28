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
    /// Trade by rack and tank with the base game's goods and wagons (#1363, phase 3): each product in and out, from a firm's
    /// money to the train and back, none in another's tank; and the same after a save half-way.
    /// </summary>
    public class DangerousGoodsTradeTests
    {
        static readonly string[] None = Array.Empty<string>();

        readonly List<ModPackage> m_Packages = new List<ModPackage>();
        AssetCatalog m_Catalog;

        [SetUp]
        public void SetUp()
        {
            RailRules.Current = null;
            FreightTrains.Clear();
            ResetRules(); // the game's own: racks, tanks and the flag can be drawn
            foreach (string id in new[] { "core.vehicles-germany", "core.freight-parts" }) m_Packages.Add(ModPackage.Open(Path.Combine(Packages, id)));
            m_Catalog = AssetCatalog.Build(m_Packages.ToArray(), new List<string>());
            AssetCatalog.Use(m_Catalog);
        }

        [TearDown]
        public void TearDown()
        {
            ResetRules();
            FreightTrains.Clear();
            AssetCatalog.Use(null);
            foreach (ModPackage p in m_Packages) p.Dispose();
            m_Packages.Clear();
        }

        /// <summary>A terminal with a long rack and a tank of 1 000 m3 for each product.</summary>
        static TerminalModel Racks(params TankProduct[] products) => Racks(10, products);

        static TerminalModel Racks(int positions, params TankProduct[] products)
        {
            TerminalModel t = Terminal(TankTown.Key, new MapPoint(200, 0), 410f);
            FreightPlaceRules rules = FreightPlaceRules.Current;
            foreach (TankProduct p in products)
            {
                bool gas = p == TankProduct.Gas;
                FreightStorageKind tank = gas ? FreightStorageKind.GasTank : FreightStorageKind.Tank;
                t.Places.Add(Place(gas ? LoadingPlaceKind.GasRack : LoadingPlaceKind.TankRack, positions, product: p));
                t.Stores.Add(new TerminalStore { Id = t.Stores.Count + 1, Kind = tank, Product = p, CapKg = rules.StorageKg(tank, 0f, 1_000, LoadingPlaceKind.None, p) });
            }

            return t;
        }

        [TestCase("crude_oil", TankProduct.Oil)]
        [TestCase("fuel", TankProduct.Oil)]
        [TestCase("chemicals", TankProduct.Chemicals)]
        [TestCase("milk", TankProduct.Food)]
        [TestCase("natural_gas", TankProduct.Gas)]
        public void AProductIsTradedInAndOutByItsRackAndTank(string good, TankProduct product)
        {
            StockClass stock = StockClasses.OfProduct(product);
            foreach (bool import in new[] { false, true })
            {
                string way = good + (import ? " in" : " out");
                var town = new TankTown(m_Catalog, Racks(product), import ? None : new[] { good }, import ? new[] { good } : None);
                bool used = false;
                // A train that is worked for hours stands for months of the calendar.
                for (int day = 0; day < 400; day++)
                {
                    town.Hours(24);
                    town.CheckNothingLost();
                    town.CheckRoom();
                    used |= town.World.GoodsThisMonth[town.Goods.GoodIndex(good, "test")].ConsumedMu > 0;
                }

                List<Shipment> sent = town.Carrier.Sent.Where(s => town.Goods.Goods[s.Good].Id == good).ToList();
                Assert.That(sent, Is.Not.Empty, way);
                Assert.That(sent.All(s => s.Mode == TransportMode.Rail && s.Terminal == TankTown.Key && s.Stock == stock), Is.True, way + ": all by its rack");
                Assert.That(sent.All(s => (s.FromFirm < 0) == import), Is.True, way);
                Assert.That(town.Carrier.OutKg, Is.GreaterThan(100_000), way + ": it came off the trains");
                Assert.That(town.Loadings, Is.Not.Empty, way);
                foreach (TankTown.Loading l in town.Loadings)
                {
                    Assert.That(l.AtEdge, Is.EqualTo(import), way);
                    Assert.That(l.Stock, Is.EqualTo(stock), way);
                    VehicleSpec wagon = m_Catalog.Find(l.Train.MiddleAssetId).Definition.Spec;
                    Assert.That((wagon.CargoKind, wagon.FoodGrade), Is.EqualTo((product == TankProduct.Gas ? "gas" : "liquid", product == TankProduct.Food)), way + ": its own wagons");
                }

                if (import)
                {
                    Assert.That(TankTown.Earned(town.Buyer(good)), Is.LessThan(0), way + ": the firm paid");
                    Assert.That(used, Is.True, way + ": and used it");
                }
                else
                {
                    Assert.That(TankTown.Earned(town.Seller(good)), Is.GreaterThan(0), way + ": the firm was paid");
                }
            }
        }

        [Test]
        public void OneOilRackBringsCrudeInAndTakesFuelOut()
        {
            // Two tanks: a tank holds one good until it is empty.
            TerminalModel work = Racks(TankProduct.Oil);
            TerminalStore second = work.Stores[0];
            second.Id = 2;
            work.Stores.Add(second);
            var town = new TankTown(m_Catalog, work, new[] { "fuel" }, new[] { "crude_oil" });
            for (int day = 0; day < 400; day++)
            {
                town.Hours(24);
                town.CheckNothingLost();
                town.CheckRoom();
            }

            Assert.That(town.Loadings.Any(l => l.AtEdge) && town.Loadings.Any(l => !l.AtEdge), Is.True);
            Assert.That(town.Loadings.All(l => l.Stock == StockClass.Oil), Is.True);
            Assert.That(TankTown.Earned(town.Seller("fuel")), Is.GreaterThan(0));
            Assert.That(TankTown.Earned(town.Buyer("crude_oil")), Is.LessThan(0));
        }

        [Test]
        public void EveryProductAtOneTerminalKeepsToItsOwnTankAndTrain()
        {
            var town = FourProducts();
            town.Hours(24 * 800);
            town.CheckNothingLost();
            foreach (Shipment s in town.Carrier.Sent) Assert.That(s.Stock, Is.EqualTo(StockClasses.Of(town.Goods.Goods[s.Good], false)));
            Assert.That(town.Loadings.Select(l => l.Stock).Distinct().OrderBy(s => s), Is.EqualTo(new[] { StockClass.Oil, StockClass.Chemicals, StockClass.FoodLiquid, StockClass.Gas }));
            foreach (TankTown.Loading l in town.Loadings)
            {
                Assert.That(StockClasses.Fits(l.Stock, m_Catalog.Find(l.Train.MiddleAssetId).Definition.Spec), Is.True, l.Stock.ToString());
            }
        }

        TankTown FourProducts(BinaryReader saved = null) =>
            new TankTown(m_Catalog, Racks(TankProduct.Oil, TankProduct.Chemicals, TankProduct.Food, TankProduct.Gas), new[] { "fuel", "milk" }, new[] { "chemicals", "natural_gas" }, saved);

        [Test]
        public void ASaveHalfWayGoesOnToTheSameBytes()
        {
            TankTown one = FourProducts();
            one.Carrier.ByLorry = true;
            for (int h = 0; h < 24 * 200 && !(one.AboardKg() > 0 && one.Carrier.OnLorriesKg() > 0 && one.Carrier.Book.Waiting.Count > 0); h++) one.Hours(1);
            Assert.That(one.AboardKg() > 0 && one.Carrier.OnLorriesKg() > 0, Is.True, "goods are aboard and on lorries");
            byte[] half = one.Save();
            TankTown two = FourProducts(new BinaryReader(new MemoryStream(half)));
            Assert.That(two.Save(), Is.EqualTo(half));
            for (int day = 0; day < 200; day += 5)
            {
                one.Hours(5 * 24);
                two.Hours(5 * 24);
                Assert.That(two.Save(), Is.EqualTo(one.Save()), $"day {day}");
                two.CheckNothingLost();
            }
        }

        [Test]
        public void ATankTrainIsWorkedBeyondTheMapByAsManyPositionsAsTheRackHas()
        {
            TerminalModel racks = Racks(4, TankProduct.Oil);
            TerminalTrains trains = TerminalTrains.Of(m_Catalog, new YardTrack(RailRules.StandardGaugeMm, false, false), racks, null, null, null);
            Assert.That((trains.PositionsBeyond(StockClass.Oil), trains.PositionsBeyond(StockClass.Gas), trains.PositionsBeyond(StockClass.General)), Is.EqualTo((4, 1, 1)));
            FreightRoute route = FreightCity.Route(TankTown.Line, FreightCity.NearEnd, racks);
            var book = new RailFreightBook { Goods = id => Goods.Good(id) };
            book.SetRoutes(new[] { route });
            TransitVehicleType train = trains.Train(StockClass.Oil);
            long kg = 8 * FreightTrains.WagonKg(train);
            book.Consign(new Consignment { Shipment = 1, Good = "fuel", Line = TankTown.Line, BoardKey = route.EdgeKey, AlightKey = route.YardKey, MassKg = kg, Cargo = CargoClass.Liquid, Stock = StockClass.Oil, ToFirm = 5 });
            TerminalVisit v = TerminalVisits.Call(book, trains, null, TankTown.Line, 0, route.EdgeKey, route.YardKey, 1, train, StockClass.Oil);
            Assert.That(book.AboardKg(TankTown.Line, 0), Is.EqualTo(kg));
            Assert.That(v.Seconds, Is.EqualTo(RailFreight.ShuntMinutes * 60 + 2 * FreightTrains.SecondsPerWagon(train, RailFreight.SecondsPerWagon)), "eight wagons, four at once");
        }

        [Test]
        public void ARackTakesOnlyItsOwnProduct()
        {
            var goods = new Dictionary<string, TankProduct>
            {
                ["crude_oil"] = TankProduct.Oil, ["fuel"] = TankProduct.Oil, ["chemicals"] = TankProduct.Chemicals, ["milk"] = TankProduct.Food, ["natural_gas"] = TankProduct.Gas,
            };
            foreach (TankProduct product in new[] { TankProduct.Oil, TankProduct.Chemicals, TankProduct.Food, TankProduct.Gas })
            {
                TerminalModel t = Racks(product);
                foreach (KeyValuePair<string, TankProduct> g in goods)
                {
                    StockClass stock = StockClasses.Of(Good(g.Key), false);
                    foreach (FreightDirection way in new[] { FreightDirection.Export, FreightDirection.Import }) Assert.That(t.Takes(Good(g.Key), way), Is.EqualTo(g.Value == product), $"{g.Key} at {product}");
                    Assert.That(t.CapKg(stock, null) > 0, Is.EqualTo(g.Value == product), $"{g.Key} at {product}");
                    Assert.That(t.KgPerHour(stock, true, 0) > 0, Is.EqualTo(g.Value == product), $"{g.Key} at {product}");
                }
            }
        }

        [TestCase(TankProduct.Oil, 78 * 850, 900 * 850)]
        [TestCase(TankProduct.Chemicals, 78 * 850, 900 * 850)]
        [TestCase(TankProduct.Food, 78 * 1_030, 900 * 1_030)]
        [TestCase(TankProduct.Gas, 90 * 450, 900 * 450)]
        public void RatesAndTanksGoByTheProductsWeight(TankProduct product, int kgPerHour, long tankKg)
        {
            TerminalModel t = Racks(2, product);
            StockClass stock = StockClasses.OfProduct(product);
            foreach (bool load in new[] { true, false })
            {
                Assert.That(t.KgPerHour(stock, load, 20), Is.EqualTo(2 * kgPerHour));
                Assert.That(t.KgPerHour(stock, load, 1), Is.EqualTo(kgPerHour), "one wagon at one position");
                Assert.That(t.PositionsOf(stock, load, 20), Is.EqualTo(2));
            }

            Assert.That(t.CapKg(stock, null), Is.EqualTo(tankKg + 2 * FreightPlaceRules.BufferKg(LoadingPlaceKind.TankRack)));
        }

        [Test]
        public void FoodAndOtherGoodsNeverFallBackOnEachOthersTanks()
        {
            using ModPackage german = ModPackage.Open(Path.Combine(Packages, "core.vehicles-germany"));
            AssetCatalog noMilk = AssetCatalog.Build(new[] { german }, new List<string>());
            var track = new YardTrack(RailRules.StandardGaugeMm, false, false);
            // Milk still waiting where only fuel wagons are left.
            TerminalTrains oil = TerminalTrains.Of(noMilk, track, Racks(TankProduct.Oil), null, null, null);
            Assert.That(oil.Usual, Is.EqualTo(StockClass.Oil));
            Assert.That(FreightTrains.CargoKindOf(oil.Default), Is.EqualTo("liquid"));
            Assert.That(FreightTrains.CargoKindOf(oil.Train(StockClass.FoodLiquid)), Is.EqualTo("container"), "milk goes in containers, not where fuel was");
            Assert.That(FreightTrains.CargoKindOf(oil.Train(StockClass.Livestock)), Is.EqualTo("container"), "nor does anything else ride in a tank");
            Assert.That(oil.Train(StockClass.None), Is.SameAs(oil.Default));
            // The same where the trains are gas trains.
            TerminalTrains gas = TerminalTrains.Of(m_Catalog, track, Racks(TankProduct.Gas), null, null, null);
            Assert.That(gas.Usual, Is.EqualTo(StockClass.Gas));
            Assert.That(FreightTrains.CargoKindOf(gas.Train(StockClass.Livestock)), Is.EqualTo("container").Or.EqualTo("livestock"), "boxed, or in a wagon of its own where one is loaded");
            // And what has no wagon of its own where the trains are milk trains.
            TerminalTrains milk = TerminalTrains.Of(m_Catalog, track, Racks(TankProduct.Food), null, null, null);
            Assert.That(milk.Usual, Is.EqualTo(StockClass.FoodLiquid));
            Assert.That(FreightTrains.CargoKindOf(milk.Train(StockClass.Livestock)), Is.EqualTo("container").Or.EqualTo("livestock"));
        }

        [Test]
        public void OldGoodsWithoutAnIdAreCarriedOnceAsTheirCargoSays()
        {
            // A liquid of an older save may have been milk or fuel: nobody knows, nobody checks, and it arrives once.
            TerminalModel work = Racks(TankProduct.Oil);
            FreightRoute route = FreightCity.Route(TankTown.Line, FreightCity.NearEnd, work);
            var old = new RailFreightBook();
            old.SetRoutes(new[] { route });
            old.Consign(new Consignment { Shipment = 1, Line = TankTown.Line, BoardKey = route.EdgeKey, AlightKey = route.YardKey, MassKg = 70_000, Cargo = CargoClass.Liquid, ToFirm = 5 });
            var stream = new MemoryStream();
            old.Write(new BinaryWriter(stream), 1);
            stream.Position = 0;
            var book = new RailFreightBook { Goods = id => Goods.Good(id) };
            book.SetRoutes(new[] { route });
            book.Read(new BinaryReader(stream), 1);

            TerminalTrains trains = TerminalTrains.Of(m_Catalog, new YardTrack(RailRules.StandardGaugeMm, false, false), work, null, null, null);
            var arrived = new List<FreightUnloaded>();
            var splits = new List<long>();
            TransitVehicleType train = trains.Default;
            StockClass stock = StockClass.None;
            for (int trip = 0; trip < 6; trip++)
            {
                bool edge = trip % 2 == 0;
                TerminalVisit v = TerminalVisits.Call(book, trains, edge ? null : work, TankTown.Line, 0, edge ? route.EdgeKey : route.YardKey, edge ? route.YardKey : route.EdgeKey, (ulong)(trip * 1_000 + 1), train, stock);
                (train, stock) = (v.Train, v.Stock);
                if (trip == 0) Assert.That((stock, book.AboardKg(TankTown.Line, 0)), Is.EqualTo((StockClass.Oil, 70_000L)));
                book.TakeUnloaded(arrived, splits);
            }

            Assert.That(splits, Is.Empty);
            Assert.That(arrived.Select(u => (u.Goods.Shipment, u.Goods.MassKg)), Is.EqualTo(new[] { (1L, 70_000L) }));
        }
    }
}
