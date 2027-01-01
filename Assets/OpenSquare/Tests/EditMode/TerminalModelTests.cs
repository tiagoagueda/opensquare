using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>What a freight terminal takes, stores, works and which train fits it (#1363).</summary>
    public class TerminalModelTests
    {
        const float Loco = 20f, Wagon = 20f;

        [SetUp, TearDown]
        public void Reset() => ResetRules();

        static TerminalModel Yard(params TerminalPlace[] places) => Terminal(1, default, 400f, places);

        [Test]
        public void GoodsGoBoxedThenByTrailerThenLoose()
        {
            GoodDef textiles = Good("textiles"), loose = Made("loose", CargoClass.General), livestock = Good("livestock");
            TerminalModel t = Yard(Place(LoadingPlaceKind.GoodsDockRail), Place(LoadingPlaceKind.TrailerTransfer), Place(LoadingPlaceKind.ContainerPad));
            Assert.That(t.StockOf(textiles), Is.EqualTo(StockClass.Box));
            Assert.That(t.StockOf(textiles, s => s == StockClass.Box ? 0 : 1), Is.EqualTo(StockClass.Trailer), "the stack is full");
            Assert.That(t.StockOf(textiles, s => 0), Is.EqualTo(StockClass.Box), "all full: the first");
            Assert.That(t.StockOf(loose), Is.EqualTo(StockClass.General), "never boxed");
            Assert.That(t.StockOf(livestock), Is.EqualTo(StockClass.None), "animals need a ramp and pens (#1365)");
            t.Wagons = 1u << (int)StockClass.General;
            Assert.That(t.StockOf(textiles), Is.EqualTo(StockClass.General), "no container wagon on this gauge");
            t.Wagons = 0;
            Assert.That(t.Takes(textiles, FreightDirection.Export), Is.False);
        }

        [Test]
        public void APitTakesNoExports()
        {
            TerminalModel t = Yard(Place(LoadingPlaceKind.BulkPit));
            GoodDef grain = Good("grain");
            Assert.That(t.Takes(grain, FreightDirection.Import), Is.True);
            Assert.That(t.Takes(grain, FreightDirection.Export), Is.False);
            Assert.That(t.StockOf(grain), Is.EqualTo(StockClass.Bulk));
            Assert.That(t.Takes(null, FreightDirection.Import), Is.False);
            Assert.That(Yard(Place(LoadingPlaceKind.BulkPit, 0)).Takes(grain, FreightDirection.Import), Is.False, "no position");
            Assert.That(Yard(Place(LoadingPlaceKind.GoodsDockRoad)).Takes(Good("textiles"), FreightDirection.Export), Is.False, "doors work lorries, not trains");
        }

        [Test]
        public void ParcelTerminalsTakeParcelsOnly()
        {
            TerminalModel t = Yard(Place(LoadingPlaceKind.ParcelPlatform, 4));
            t.Parcels = true;
            GoodDef textiles = Good("textiles");
            Assert.That(t.Takes(textiles, FreightDirection.Export), Is.False);
            Assert.That(t.TakesParcels(textiles), Is.True);
            Assert.That(t.TakesParcels(Good("grain")), Is.False);
            Assert.That(t.TakesParcels(Good("chemicals")), Is.False, "dangerous goods never go as parcels");
            t.Parcels = false;
            Assert.That(t.TakesParcels(textiles), Is.False);
        }

        [Test]
        public void StoresAndPlacesHoldTheirClasses()
        {
            TerminalModel t = Yard(Place(LoadingPlaceKind.ContainerPad, 2), Place(LoadingPlaceKind.GoodsDockRail));
            t.Stores.Add(Store(FreightStorageKind.ContainerStack, 500));
            t.Stores.Add(Store(FreightStorageKind.Shed, 100));
            t.Stores.Add(Store(FreightStorageKind.Shed, 30, PlaceFlags.Reefer));
            TerminalStore silo = Store(FreightStorageKind.Silo, 1_000);
            silo.GoodId = "grain";
            t.Stores.Add(silo);
            t.Stores.Add(Store(FreightStorageKind.Silo, 500));
            Assert.That(t.CapKg(StockClass.Box, "textiles"), Is.EqualTo(500_000 + 2 * RailFreight.KgPerWagon));
            Assert.That(t.CapKg(StockClass.General, "textiles"), Is.EqualTo(130_000 + RailFreight.KgPerWagon));
            Assert.That(t.CapKg(StockClass.Chilled, "fish"), Is.EqualTo(30_000 + RailFreight.KgPerWagon), "only cold rooms");
            Assert.That(t.CapKg(StockClass.Bulk, "grain"), Is.EqualTo(1_500_000));
            Assert.That(t.CapKg(StockClass.Bulk, "coal"), Is.EqualTo(500_000), "the other silo holds grain");
            Assert.That(t.CapKg(StockClass.Bulk, null), Is.EqualTo(1_500_000));
            Assert.That(t.CapKg(StockClass.Gas, null), Is.Zero);
        }

        [Test]
        public void SpeedIsThePlacesTogetherAsTheTrainAndStaffAllow()
        {
            TerminalModel t = Yard(Place(LoadingPlaceKind.GoodsDockRail, 4));
            Assert.That(t.KgPerHour(StockClass.General, true, 16), Is.EqualTo(124_000));
            Assert.That(t.KgPerHour(StockClass.General, true, 2), Is.EqualTo(62_000), "one position a wagon");
            Assert.That(t.KgPerHour(StockClass.Box, true, 16), Is.Zero);
            t.Staffing = 0.5f;
            Assert.That(t.KgPerHour(StockClass.General, true, 16), Is.EqualTo(62_000));
            t.Staffing = 0f;
            Assert.That(t.KgPerHour(StockClass.General, true, 16), Is.EqualTo(31_000), "never under a quarter");
        }

        [Test]
        public void LorriesUseTheDoorsElseTheGate()
        {
            TerminalModel t = Yard(Place(LoadingPlaceKind.ContainerPad));
            t.GateLanes = 2;
            Assert.That(t.LorryDocks, Is.EqualTo(2));
            t.Places.Add(Place(LoadingPlaceKind.GoodsDockRoad, 6));
            Assert.That(t.LorryDocks, Is.EqualTo(6));
            Assert.That(new TerminalModel().LorryDocks, Is.EqualTo(1));
        }

        [Test]
        public void ItOpensWithAPlaceAGateAndAConnection()
        {
            TerminalModel t = Yard(Place(LoadingPlaceKind.ContainerPad));
            Assert.That(t.Missing, Is.Null);
            t.GateLanes = 0;
            Assert.That(t.Missing, Is.Not.Null, "no way in for lorries");
            t.Places.Add(Place(LoadingPlaceKind.GoodsDockRoad));
            Assert.That(t.Missing, Is.Null, "doors do for a gate");
            t.Connected = false;
            Assert.That(t.Missing, Is.Not.Null);
            t.LegacyAccess = true;
            Assert.That(t.Missing, Is.Null, "the old yard's way in");
            t.Tracks.Clear();
            Assert.That(t.Missing, Is.Not.Null.And.EqualTo(t.Figures(null, Loco, Wagon).Missing));

            TerminalModel ramp = Yard(Place(LoadingPlaceKind.RollingRoadRamp), Place(LoadingPlaceKind.GoodsDockRoad));
            ramp.Tracks[0] = new TerminalTrack { Role = FreightTrackRole.Loading, Length = 400f, HasRamp = true };
            Assert.That(ramp.RollingRoadOpen, Is.True);
            ramp.GateLanes = 0;
            Assert.That(ramp.RollingRoadOpen, Is.False, "lorries do not reach the train through the doors");
        }

        [Test]
        public void GoodsAndLorriesEachNeedTheirOwnTrackToReachTheLine()
        {
            TerminalModel t = Yard(Place(LoadingPlaceKind.ContainerPad), Place(LoadingPlaceKind.RollingRoadRamp));
            t.Tracks.Add(new TerminalTrack { Role = FreightTrackRole.Loading, Length = 400f, HasRamp = true });
            t.GateLanes = 1;
            var all = new[] { t };
            ulong both = TerminalModel.TracksMark(all);
            t.RampConnected = false;
            Assert.That((t.Missing == null, t.RollingRoadOpen), Is.EqualTo((true, false)), "the ramp's track is not joined");
            Assert.That(TerminalModel.TracksMark(all), Is.Not.EqualTo(both));
            t.LegacyAccess = true;
            Assert.That(t.RollingRoadOpen, Is.False, "the old yard's way in does not lead to a ramp");
            t.LegacyAccess = false;
            (t.Connected, t.RampConnected) = (false, true);
            Assert.That((t.Missing == null, t.RollingRoadOpen), Is.EqualTo((false, true)), "the goods track is not joined");
        }

        [Test]
        public void TheTrainFillsTheLoadingTracksAndIsCutOverThem()
        {
            TerminalModel t = Yard(Place(LoadingPlaceKind.ContainerPad));
            TerminalFigures f = t.Figures(null, Loco, Wagon);
            Assert.That(f.UsableMetres, Is.EqualTo(390f));
            Assert.That(f.Wagons, Is.EqualTo(18));
            Assert.That(f.TrainMetres, Is.EqualTo(380f));
            Assert.That((f.Cuts, f.TrainsHeld), Is.EqualTo((0, 1)));
            Assert.That(f.Missing, Is.Null);

            t.Tracks.Add(new TerminalTrack { Role = FreightTrackRole.Loading, Length = 200f, HasPlace = true });
            t.Tracks.Add(new TerminalTrack { Role = FreightTrackRole.Loading, Length = 900f });
            f = t.Figures(null, Loco, Wagon);
            Assert.That(f.UsableMetres, Is.EqualTo(580f), "a track without a place loads nothing");
            Assert.That((f.Wagons, f.Cuts), Is.EqualTo((28, 1)));
            Assert.That(f.TrainsHeld, Is.EqualTo(2), "it holds trains all the same: 1 470 m of 580");

            t.Tracks.Add(new TerminalTrack { Role = FreightTrackRole.Loading, Length = 900f, HasPlace = true });
            f = t.Figures(null, Loco, Wagon);
            Assert.That((f.Wagons, f.Cuts), Is.EqualTo((36, 0)), "the region's 740 m train on the longest track");
        }

        [Test]
        public void SomethingMissingIsNamed()
        {
            var t = new TerminalModel { GateLanes = 1, Connected = true };
            t.Tracks.Add(new TerminalTrack { Role = FreightTrackRole.Loading, Length = 400f });
            string noPlace = t.Figures(null, Loco, Wagon).Missing;
            Assert.That(noPlace, Is.Not.Null);
            t = Yard(Place(LoadingPlaceKind.ContainerPad));
            t.GateLanes = 0;
            string noGate = t.Figures(null, Loco, Wagon).Missing;
            Assert.That(noGate, Is.Not.Null.And.Not.EqualTo(noPlace));
            t.Firm = 7;
            Assert.That(t.Figures(null, Loco, Wagon).Missing, Is.Null, "a firm's siding needs none");
            t.NeedsConnection = true;
            string notPaid = t.Figures(null, Loco, Wagon).Missing;
            Assert.That(notPaid, Is.Not.Null.And.Not.EqualTo(noGate), "a ready-made terminal waits for its points");
            t.Connected = false;
            Assert.That(t.Figures(null, Loco, Wagon).Missing, Is.Not.Null.And.Not.EqualTo(noGate).And.Not.EqualTo(notPaid), "first a line to join");
            t.LegacyAccess = true;
            Assert.That(t.Figures(null, Loco, Wagon).Missing, Is.Null, "a converted yard keeps its old way in");
        }

        [Test]
        public void ATerminalNobodyPaidTheConnectionOfIsClosed()
        {
            FreightPlaceRules.Set(AllKinds());
            TerminalModel t = Yard(Place(LoadingPlaceKind.ContainerPad), Place(LoadingPlaceKind.RollingRoadRamp));
            t.Tracks.Add(new TerminalTrack { Role = FreightTrackRole.Loading, Length = 700f, HasRamp = true });
            t.Key = 1;
            t.GateLanes = 1;
            t.Connected = true;
            var ends = new List<(long, MapPoint)> { (11, new MapPoint(-5_000, 0)) };
            GoodDef good = Good("textiles");
            var atEnd = new[] { new RouteCandidate { Line = 5, Key = 1, Work = t } };
            int Lines() => FreightServicePlan.Lines(new[] { new FreightPlace { Key = 1, Work = t } }, new FreightPlace[0], ends, new HashSet<int>(), (y, e) => true).Count;
            int open = Lines();
            Assert.That(open, Is.GreaterThan(0));
            Assert.That(t.RollingRoadOpen, Is.True);
            Assert.That(FreightRouting.Choose(atEnd, good, default, 0, FreightDirection.Export, null), Is.Zero);

            t.NeedsConnection = true;
            Assert.That(Lines(), Is.Zero, "no train of any kind");
            Assert.That(t.RollingRoadOpen, Is.False);
            Assert.That(FreightRouting.Choose(atEnd, good, default, 0, FreightDirection.Export, null), Is.EqualTo(-1), "no goods are sent there");

            t.NeedsConnection = false;
            Assert.That(Lines(), Is.EqualTo(open), "and it opens once it is chosen");
        }

        [Test]
        public void TheMarkChangesWithTheTracksAndTheWayToTheLineOnly()
        {
            TerminalModel t = Yard(Place(LoadingPlaceKind.ContainerPad));
            var all = new List<TerminalModel> { t };
            var seen = new HashSet<ulong> { TerminalModel.TracksMark(new List<TerminalModel>()) };
            void Changes(string what) => Assert.That(seen.Add(TerminalModel.TracksMark(all)), Is.True, what);
            Changes("a terminal");
            t.Staffing = 0.5f;
            t.Wagons = 1;
            Assert.That(seen.Contains(TerminalModel.TracksMark(all)), Is.True, "not its staff or its trains");
            t.Connected = !t.Connected;
            Changes("connected");
            t.NeedsConnection = !t.NeedsConnection;
            Changes("paid for");
            t.LegacyAccess = true;
            Changes("the old way in");
            t.GateLanes = t.GateLanes > 0 ? 0 : 1;
            Changes("missing something else");
            t.HasStop = true;
            t.StopX = 12.5f;
            Changes("where trains stop");
            t.Tracks.Add(new TerminalTrack { Segment = 9, Role = FreightTrackRole.Loading, Length = 100f });
            Changes("a track");
            t.Tracks[t.Tracks.Count - 1] = new TerminalTrack { Segment = 9, Role = FreightTrackRole.Siding, Length = 100f };
            Changes("its role");
            t.Tracks[t.Tracks.Count - 1] = new TerminalTrack { Segment = 9, Role = FreightTrackRole.Siding, Length = 99f };
            Changes("its length");
            t.Tracks[t.Tracks.Count - 1] = new TerminalTrack { Segment = 9, Role = FreightTrackRole.Siding, Length = 99f, HasPlace = true };
            Changes("a place beside it");
        }

        [Test]
        public void SortingNeedsBothSidesOfAYard()
        {
            TerminalModel t = Yard(Place(LoadingPlaceKind.ContainerPad));
            t.Tracks.Add(new TerminalTrack { Role = FreightTrackRole.Arrival, Length = 750f });
            Assert.That(t.Figures(null, Loco, Wagon).WagonsSortedPerDay, Is.Zero);
            t.Tracks.Add(new TerminalTrack { Role = FreightTrackRole.Departure, Length = 750f });
            Assert.That(t.Figures(null, Loco, Wagon).WagonsSortedPerDay, Is.EqualTo(100));
        }

        [Test]
        public void ParcelTrainsStandAtOnePlatform()
        {
            var t = new TerminalModel { Parcels = true, GateLanes = 1, Connected = true };
            t.Tracks.Add(new TerminalTrack { Length = 100f, HasPlace = true });
            t.Tracks.Add(new TerminalTrack { Length = 60f, HasPlace = true });
            TerminalFigures f = t.Figures(null, Loco, Wagon);
            Assert.That(f.UsableMetres, Is.EqualTo(100f));
            Assert.That((f.Wagons, f.Cuts, f.TrainsHeld), Is.EqualTo((4, 0, 2)));
        }

        [Test]
        public void ATerminalsTrainStandsAsLongAsItsPlacesNeed()
        {
            TerminalModel t = Yard(Place(LoadingPlaceKind.ContainerPad));
            var yard = new FreightYard { Work = t };
            Assert.That(RailFreight.CallSeconds(yard, StockClass.Box, 480_000, 240_000, 16), Is.EqualTo(300 + 3_600 + 1_800));
            yard.Cuts = 2;
            Assert.That(RailFreight.CallSeconds(yard, StockClass.Box, 480_000, 240_000, 16), Is.EqualTo(300 + 1_200 + 3_600 + 1_800));
            Assert.That(RailFreight.CallSeconds(yard, StockClass.Box, 0, 0, 16), Is.Zero);
            Assert.That(RailFreight.CallSeconds(new FreightYard { Work = t }, StockClass.General, RailFreight.HandKgPerHour, 0, 16), Is.EqualTo(300 + 3_600), "by hand");
        }

        [Test]
        public void AnOldYardKeepsItsTimes()
        {
            FreightYard yard = FreightYard.Of(Core.Transport.TransportCatalog.Type("rail.freight.sidings"), default);
            const long kg = 480_000;
            int perWagon = RailFreight.SecondsPerWagonOf(Core.Rail.RailRules.Current.HandlingOf("container"), RailFreight.KgPerWagon, yard.SecondsPerWagon);
            int once = RailFreight.HandlingSeconds(kg, perWagon, RailFreight.KgPerWagon, yard.Positions("container"));
            Assert.That(RailFreight.CallSeconds(yard, StockClass.Box, kg, 0, 16), Is.EqualTo((ulong)once));
            Assert.That(RailFreight.CallSeconds(yard, StockClass.Box, kg, kg, 16), Is.EqualTo(2ul * (ulong)once));
        }
    }

    /// <summary>What lies at terminals and how much more they may be promised (#1363).</summary>
    public class TerminalStockTests
    {
        [Test]
        public void StockIsKeptByTerminalClassAndGood()
        {
            var s = new TerminalStock();
            s.AddStock(1, StockClass.Bulk, "grain", 100);
            s.AddStock(1, StockClass.Bulk, "coal", 300);
            s.AddOnTheWay(1, StockClass.Bulk, "grain", 50);
            s.AddStock(2, StockClass.Bulk, "grain", 7);
            Assert.That(s.Kg(1, StockClass.Bulk), Is.EqualTo(400));
            Assert.That(s.Kg(1, StockClass.Bulk, "grain"), Is.EqualTo(100));
            Assert.That(s.OnTheWayKg(1, StockClass.Bulk), Is.EqualTo(50));
            Assert.That(s.Kg(1, StockClass.Box), Is.Zero);
            Assert.That(s.MostOf(1, StockClass.Bulk), Is.EqualTo("coal"));
            s.AddStock(1, StockClass.Bulk, "grain", 200);
            Assert.That(s.MostOf(1, StockClass.Bulk), Is.EqualTo("coal"), "the first by name among equals");
            Assert.That(s.MostOf(3, StockClass.Bulk), Is.Null);
            s.Clear();
            Assert.That(s.Kg(1, StockClass.Bulk), Is.Zero);
        }

        [Test]
        public void AFullTerminalIsPromisedOneMoreLoad()
        {
            Assert.That(TerminalStock.Room(100, 0, 0), Is.EqualTo(100));
            Assert.That(TerminalStock.Room(100, 0, 150), Is.EqualTo(50), "up to a cap on its way beside the stock");
            Assert.That(TerminalStock.Room(100, 80, 0), Is.EqualTo(20));
            Assert.That(TerminalStock.Room(100, 100, 0), Is.Zero);
            Assert.That(TerminalStock.Room(100, 130, 0), Is.Zero, "more than fits, from an old save");
            Assert.That(TerminalStock.Room(0, 0, 0), Is.Zero);
        }
    }

    /// <summary>What goods travel as, and which wagon carries what (#1363).</summary>
    public class StockClassTests
    {
        [Test]
        public void LiquidsNeverShare()
        {
            Assert.That(StockClasses.Of(Good("milk"), false), Is.EqualTo(StockClass.FoodLiquid));
            Assert.That(StockClasses.Of(Good("fuel"), false), Is.EqualTo(StockClass.Oil));
            Assert.That(StockClasses.Of(Good("crude_oil"), false), Is.EqualTo(StockClass.Oil));
            Assert.That(StockClasses.Of(Good("chemicals"), false), Is.EqualTo(StockClass.Chemicals));
            Assert.That(StockClasses.Of(Good("textiles"), true), Is.EqualTo(StockClass.Box));
            Assert.That(StockClasses.Of(CargoClass.Liquid), Is.EqualTo(StockClass.Oil), "an old save's");
            Assert.That(StockClasses.Of(null, true), Is.EqualTo(StockClass.None));
        }

        [Test]
        public void EveryClassHasAWagonKindAndAName()
        {
            for (StockClass s = StockClass.Box; StockClasses.IsValid(s); s++)
            {
                Assert.That(StockClasses.WagonKind(s), Is.Not.Empty, s.ToString());
                Assert.That(VehicleSpec.CargoKinds, Does.Contain(StockClasses.WagonKind(s)), s.ToString());
                Assert.That(StockClasses.Name(s), Is.Not.Empty, s.ToString());
                TankProduct p = StockClasses.ProductOf(s);
                if (p != TankProduct.None) Assert.That(StockClasses.OfProduct(p), Is.EqualTo(s));
            }
        }

        [Test]
        public void FoodTanksCarryFoodAndNothingElseDoes()
        {
            var tank = new VehicleSpec { CargoKind = "liquid" };
            var milk = new VehicleSpec { CargoKind = "liquid", FoodGrade = true };
            Assert.That(StockClasses.Fits(StockClass.Oil, tank) && StockClasses.Fits(StockClass.Chemicals, tank), Is.True);
            Assert.That(StockClasses.Fits(StockClass.FoodLiquid, tank), Is.False);
            Assert.That(StockClasses.Fits(StockClass.FoodLiquid, milk), Is.True);
            Assert.That(StockClasses.Fits(StockClass.Oil, milk), Is.False);
            Assert.That(StockClasses.Fits(StockClass.Trailer, new VehicleSpec { CargoKind = "trailer" }), Is.True);
            Assert.That(StockClasses.Fits(StockClass.Trailer, new VehicleSpec { CargoKind = "trailer", CarriesVehicles = new[] { "lorry" } }), Is.False, "a rolling road's");
            Assert.That(StockClasses.Fits(StockClass.None, tank), Is.False);
        }
    }
}
