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
using OpenSquare.Core.Regions;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Live animals as goods of their own (#1365): by rail only up a livestock ramp and with pens to wait in, in their own
    /// wagons; by road in a livestock lorry, or a plain one while none is loaded; and what older saves have on the way still
    /// arrives. Wagon and lorries are made here, so no shipped model matters. Plain .NET.
    /// </summary>
    public class LivestockTests
    {
        static readonly string[] None = Array.Empty<string>();

        readonly List<ModPackage> m_Packages = new List<ModPackage>();

        [SetUp]
        public void SetUp()
        {
            RailRules.Current = null;
            FreightTrains.Clear();
            ActiveRegions.Reset();
            ResetRules();
        }

        [TearDown]
        public void TearDown()
        {
            ActiveRegions.Reset();
            ResetRules();
            FreightTrains.Clear();
            AssetCatalog.Use(null);
            foreach (ModPackage p in m_Packages) p.Dispose();
            m_Packages.Clear();
        }

        /// <summary>A catalogue of the German trains and what the test makes: assets by id, as asset.toml.</summary>
        AssetCatalog With(Dictionary<string, string> made, bool trains = true)
        {
            var files = new Dictionary<string, string>();
            foreach (KeyValuePair<string, string> a in made)
            {
                files[$"assets/{a.Key}/asset.toml"] = a.Value;
                files[$"assets/{a.Key}/model.glb"] = "x";
            }

            m_Packages.Add(ModPackage.FromMemory("id = \"test.animals\"\nname = \"t\"\nversion = \"1.0.0\"\n", files));
            if (trains) m_Packages.Add(ModPackage.Open(Path.Combine(Packages, "core.vehicles-germany")));
            var errors = new List<string>();
            AssetCatalog c = AssetCatalog.Build(m_Packages.ToArray(), errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            AssetCatalog.Use(c);
            return c;
        }

        /// <summary>The parcel wagon, as if it carried animals.</summary>
        static string Wagon() => File.ReadAllText(Path.Combine(Packages, "core.freight-parts", "assets", "parcel-wagon", "asset.toml"))
            .Replace("id = \"parcel-wagon\"", "id = \"animal-wagon\"").Replace("cargo_kind = \"parcels\"", "cargo_kind = \"livestock\"");

        static string Lorry(string id, double length, string role = "other", string kind = "livestock", string top = "") =>
            $"id = \"{id}\"\ntype = \"vehicle\"\nmodel = \"model.glb\"\nwidth_m = 2.55\ndepth_m = {FormattableString.Invariant($"{length:0.0#}")}\nheight_m = 3.9\n{top}[vehicle]\nmode = \"road\"\nrole = \"{role}\"\ncargo_kind = \"{kind}\"\n";

        static TerminalModel Ramp(bool pens = true, bool ramp = true)
        {
            TerminalModel t = Terminal(TankTown.Key, new MapPoint(200, 0), 410f);
            if (ramp) t.Places.Add(Place(LoadingPlaceKind.LivestockRamp, 2));
            if (!pens) return t;
            TerminalStore pen = Store(FreightStorageKind.Pen, 600);
            pen.Id = 1;
            t.Stores.Add(pen);
            return t;
        }

        [Test]
        public void TheNewClassComesLastSoSavedNumbersKeepTheirMeaning()
        {
            Assert.That((int)CargoClass.Livestock, Is.EqualTo((int)CargoClass.Timber + 1));
            Assert.That(Enum.GetValues(typeof(CargoClass)).Cast<CargoClass>().Max(), Is.EqualTo(CargoClass.Livestock));
            Assert.That((byte)StockClass.Livestock, Is.EqualTo(11), "it is in saves of the terminals");
        }

        [Test]
        public void AnimalsAreAClassAndAKindOfWagonOfTheirOwn()
        {
            GoodDef animals = Good("livestock");
            Assert.That(animals.Cargo, Is.EqualTo(CargoClass.Livestock));
            Assert.That(animals.Containerised, Is.False);
            Assert.That(Goods.Goods.Where(g => g.Cargo == CargoClass.Livestock).Select(g => g.Id), Is.EqualTo(new[] { "livestock" }));
            Assert.That(StockClasses.Of(animals, false), Is.EqualTo(StockClass.Livestock));
            Assert.That(FreightTrains.CargoKindOf(CargoClass.Livestock), Is.EqualTo("livestock"));
            Assert.That(VehicleSpec.CargoKinds, Has.Member("livestock"));
        }

        [Test]
        public void ATerminalTakesAnimalsWithARampAndPensOnly()
        {
            GoodDef animals = Good("livestock");
            foreach (FreightDirection way in new[] { FreightDirection.Export, FreightDirection.Import })
            {
                TerminalModel whole = Ramp();
                Assert.That(whole.Takes(animals, way), Is.True, way.ToString());
                Assert.That(whole.StockOf(animals), Is.EqualTo(StockClass.Livestock));
                Assert.That(whole.WhyNot(animals, way), Is.EqualTo(GoodRefusal.None));
                Assert.That(whole.Takes(Good("textiles"), way), Is.False, "a ramp is for nothing else");
                Assert.That(whole.CapKg(StockClass.Livestock, "livestock"), Is.GreaterThanOrEqualTo(600_000));

                Assert.That(Ramp(pens: false).Takes(animals, way), Is.False, "no pens to wait in");
                Assert.That(Ramp(pens: false).WhyNot(animals, way), Is.EqualTo(GoodRefusal.NoStore));
                Assert.That(Ramp(ramp: false).WhyNot(animals, way), Is.EqualTo(GoodRefusal.NoPlace));

                TerminalModel dock = Terminal(1, default, 400f, Place(LoadingPlaceKind.GoodsDockRail, 4), Place(LoadingPlaceKind.ContainerPad), Place(LoadingPlaceKind.TrailerTransfer));
                dock.Stores.Add(Store(FreightStorageKind.Shed, 1_000));
                Assert.That(dock.Takes(animals, way), Is.False, "not over a goods dock");
                Assert.That(dock.WhyNot(animals, way), Is.EqualTo(GoodRefusal.NoPlace));
                Assert.That(dock.Takes(Good("textiles"), way), Is.True, "the rest as before");

                TerminalModel noWagon = Ramp();
                noWagon.Wagons = 1u << (int)StockClass.General;
                Assert.That(noWagon.WhyNot(animals, way), Is.EqualTo(GoodRefusal.NoWagon));
            }
        }

        [Test]
        public void AnimalsAreTradedInAndOutUpTheRampInTheirOwnWagons()
        {
            AssetCatalog catalog = With(new Dictionary<string, string> { ["animal-wagon"] = Wagon() });
            foreach (bool import in new[] { false, true })
            {
                string way = import ? "in" : "out";
                var town = new TankTown(catalog, Ramp(), import ? None : new[] { "livestock" }, import ? new[] { "livestock" } : None);
                for (int day = 0; day < 400; day++)
                {
                    town.Hours(24);
                    town.CheckNothingLost();
                    town.CheckRoom();
                }

                List<Shipment> sent = town.Carrier.Sent.Where(s => town.Goods.Goods[s.Good].Id == "livestock").ToList();
                Assert.That(sent, Is.Not.Empty, way);
                Assert.That(sent.All(s => s.Mode == TransportMode.Rail && s.Terminal == TankTown.Key && s.Stock == StockClass.Livestock), Is.True, way);
                // Less than of oil or milk in the same time: the test's wagon takes 13 t.
                Assert.That(town.Carrier.OutKg, Is.GreaterThan(50_000), way + ": it came off the trains");
                Assert.That(town.Loadings, Is.Not.Empty, way);
                foreach (TankTown.Loading l in town.Loadings)
                {
                    Assert.That((l.AtEdge, l.Stock), Is.EqualTo((import, StockClass.Livestock)), way);
                    Assert.That(l.Train.MiddleAssetId, Is.EqualTo("test.animals/animal-wagon"), way);
                }
            }
        }

        [Test]
        public void OverADockNoAnimalsAreBookedByRail()
        {
            AssetCatalog catalog = With(new Dictionary<string, string> { ["animal-wagon"] = Wagon() });
            TerminalModel dock = Terminal(TankTown.Key, new MapPoint(200, 0), 410f, Place(LoadingPlaceKind.GoodsDockRail, 6));
            TerminalStore shed = Store(FreightStorageKind.Shed, 3_000);
            shed.Id = 1;
            dock.Stores.Add(shed);
            var town = new TankTown(catalog, dock, new[] { "livestock", "textiles" }, None);
            for (int day = 0; day < 60; day++) town.Hours(24);
            string[] byRail = town.Carrier.Sent.Where(s => s.Mode == TransportMode.Rail).Select(s => town.Goods.Goods[s.Good].Id).Distinct().ToArray();
            Assert.That(byRail, Is.EqualTo(new[] { "textiles" }));
        }

        /// <summary>
        /// Animals an older game sent as general goods, and some with no class noted at all, wait at a dock that takes none now:
        /// each arrives, once and whole.
        /// </summary>
        [Test]
        public void WhatOlderSavesHaveOnTheWayStillArrives()
        {
            foreach (StockClass was in new[] { StockClass.General, StockClass.None })
            {
                TerminalModel work = Terminal(TankTown.Key, new MapPoint(200, 0), 410f, Place(LoadingPlaceKind.GoodsDockRail, 4));
                FreightRoute route = FreightCity.Route(TankTown.Line, FreightCity.NearEnd, work);
                var old = new RailFreightBook();
                old.SetRoutes(new[] { route });
                old.Consign(new Consignment { Shipment = 1, Good = "livestock", Stock = was, Line = TankTown.Line, BoardKey = route.EdgeKey, AlightKey = route.YardKey, MassKg = 70_000, Cargo = CargoClass.General, ToFirm = 5 });
                old.Consign(new Consignment { Shipment = 2, Good = "livestock", Stock = was, Line = TankTown.Line, BoardKey = route.YardKey, AlightKey = route.EdgeKey, MassKg = 40_000, Cargo = CargoClass.General, ToFirm = -1 });
                var stream = new MemoryStream();
                old.Write(new BinaryWriter(stream), 1);
                stream.Position = 0;
                var book = new RailFreightBook { Goods = id => Goods.Good(id) };
                book.SetRoutes(new[] { route });
                book.Read(new BinaryReader(stream), 1);

                AssetCatalog catalog = With(new Dictionary<string, string> { ["animal-wagon"] = Wagon() });
                TerminalTrains trains = TerminalTrains.Of(catalog, new YardTrack(RailRules.StandardGaugeMm, false, false), work, null, null, null);
                var arrived = new List<FreightUnloaded>();
                var splits = new List<long>();
                TransitVehicleType train = trains.Default;
                StockClass stock = StockClass.None;
                for (int trip = 0; trip < 8; trip++)
                {
                    bool edge = trip % 2 == 0;
                    TerminalVisit v = TerminalVisits.Call(book, trains, edge ? null : work, TankTown.Line, 0, edge ? route.EdgeKey : route.YardKey, edge ? route.YardKey : route.EdgeKey, (ulong)(trip * 100_000 + 1), train, stock);
                    (train, stock) = (v.Train, v.Stock);
                    book.TakeUnloaded(arrived, splits);
                }

                Assert.That(splits, Is.Empty, was.ToString());
                Assert.That(arrived.Select(u => (u.Goods.Shipment, u.Goods.MassKg)), Is.EquivalentTo(new[] { (1L, 70_000L), (2L, 40_000L) }), was.ToString());
                TearDown();
            }
        }

        [Test]
        public void ARailShipmentOfAnOlderSaveKeepsItsServiceAndItsClass()
        {
            TerminalModel dock = Terminal(TankTown.Key, new MapPoint(200, 0), 410f, Place(LoadingPlaceKind.GoodsDockRail, 4));
            FreightRoute route = FreightCity.Route(TankTown.Line, FreightCity.NearEnd, dock);
            var book = new RailFreightBook { Goods = id => Goods.Good(id) };
            book.SetRoutes(new[] { route });
            GoodDef animals = Good("livestock");
            foreach (long terminal in new[] { 0L, TankTown.Key })
            {
                foreach (StockClass was in new[] { StockClass.General, StockClass.None })
                {
                    var s = new Shipment { Id = 4, MassKg = 20_000, FromFirm = 3, ToFirm = -1, From = new MapPoint(500, 0), To = FreightCity.NearEnd, Mode = TransportMode.Rail, Terminal = terminal, Stock = was };
                    Assert.That(RailDispatch.TryRoute(book, s, animals, out FreightRoute found), Is.True, $"{terminal} {was}");
                    Assert.That(found.Line, Is.EqualTo(TankTown.Line));
                    Assert.That(RailDispatch.StockOf(s, animals, found), Is.EqualTo(was == StockClass.None ? StockClass.Livestock : was));
                }
            }
        }

        [Test]
        public void AnimalsWalkOnFasterThanPalletsAreCarriedAndSlowerFromTheKerb()
        {
            float dock = Deliveries.RateKgPerMinute(CargoClass.Livestock, BayKind.Dock), kerb = Deliveries.RateKgPerMinute(CargoClass.Livestock, BayKind.Kerbside);
            Assert.That(dock * 60f, Is.EqualTo(80_000f).Within(5_000f), "as a railway's ramp");
            Assert.That(kerb, Is.EqualTo(dock / 2f));
        }

        // ---- the lorries ---------------------------------------------------------------------

        [Test]
        public void ALivestockLorryIsChosenByWhatItCarriesAndItsLength()
        {
            AssetCatalog c = With(new Dictionary<string, string>
            {
                ["cattle-rigid"] = Lorry("cattle-rigid", 10.04), ["cattle-artic"] = Lorry("cattle-artic", 16.54),
                ["road-train"] = Lorry("road-train", 53.85, "lorry"), ["box"] = Lorry("box", 10.0, "other", "general"), ["plain"] = Lorry("plain", 10.0, "lorry"),
            }, trains: false);
            for (long shipment = 0; shipment < 40; shipment++)
            {
                Assert.That(LorryLoads.LivestockAsset(c, DeliveryVehicle.RigidLorry, seed: shipment), Is.EqualTo("test.animals/cattle-rigid"));
                Assert.That(LorryLoads.LivestockAsset(c, DeliveryVehicle.ArticulatedLorry, seed: shipment), Is.EqualTo("test.animals/cattle-artic"));
            }

            Assert.That(LorryLoads.LivestockAsset(c, DeliveryVehicle.Van), Is.Null, "a van has no slats");
            Assert.That(LorryLoads.LivestockAsset(c, DeliveryVehicle.Motorcycle), Is.Null);
        }

        [Test]
        public void WithoutALivestockLorryThereIsNoneAndAPlainOneGoes()
        {
            Assert.That(LorryLoads.LivestockAsset(null, DeliveryVehicle.RigidLorry), Is.Null);
            Assert.That(LorryLoads.LivestockAsset(new AssetCatalog(), DeliveryVehicle.RigidLorry), Is.Null);
            AssetCatalog c = With(new Dictionary<string, string> { ["cattle-rigid"] = Lorry("cattle-rigid", 10.04) }, trains: false);
            Assert.That(LorryLoads.LivestockAsset(c, DeliveryVehicle.ArticulatedLorry), Is.Null, "a rigid lorry is no articulated one");
        }

        [Test]
        public void OfSeveralLorriesTheShipmentPicksOneOfTheRegionAndTheSide()
        {
            AssetCatalog c = With(new Dictionary<string, string>
            {
                ["any"] = Lorry("any", 10.0), ["asia-a"] = Lorry("asia-a", 9.0, top: "regions = [\"east-asia\"]\n"), ["asia-b"] = Lorry("asia-b", 9.5, top: "regions = [\"east-asia\"]\n"),
                ["left"] = Lorry("left", 10.0, top: "traffic_side = \"left\"\n"), ["africa"] = Lorry("africa", 10.0, top: "regions = [\"africa\"]\n"),
            }, trains: false);
            string[] Seen(TrafficSide side) => Enumerable.Range(1, 200).Select(i => LorryLoads.LivestockAsset(c, DeliveryVehicle.RigidLorry, side, i)).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray();

            Assert.That(Seen(TrafficSide.Right), Has.No.Member("test.animals/left"));
            Assert.That(Seen(TrafficSide.Left), Has.Member("test.animals/left"));
            Assert.That(Enumerable.Range(1, 200).Select(i => LorryLoads.LivestockAsset(c, DeliveryVehicle.RigidLorry, seed: i)),
                Is.EqualTo(Enumerable.Range(1, 200).Select(i => LorryLoads.LivestockAsset(c, DeliveryVehicle.RigidLorry, seed: i))), "the same every time");

            ActiveRegions.Set(new[] { "east-asia" }, false, string.Empty);
            Assert.That(Seen(TrafficSide.Right), Is.EqualTo(new[] { "test.animals/asia-a", "test.animals/asia-b" }), "the region's own first");
        }
    }
}
