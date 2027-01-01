using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>The map modes of the economy: goods on their way (#723), residents working in other towns (#682), firms in need and their input shortages (#753). Plain C#.</summary>
    public class EconomyLensesTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        static NumberLayer Layer() =>
            new NumberLayerSet(-1000f, -1000f, 2000f, 2000f, 8f).GetOrCreateMetres("test", NumberLayerKind.Derived, 16f, baseline: 0f, min: 0f, max: 100_000f);

        static Shipment Load(long kg, int fromX, int toX, int fromFirm = 1, int toFirm = 2, TransportMode mode = TransportMode.Road) =>
            new Shipment { MassKg = kg, From = new MapPoint(fromX, 0), To = new MapPoint(toX, 0), FromFirm = fromFirm, ToFirm = toFirm, Mode = mode };

        [Test]
        public void SpotMapSumsWhatLiesWithinTheRadius()
        {
            var map = new SpotMap<float>(w => w);
            map.Add(0f, 0f, 2f);
            map.Add(100f, 0f, 3f);
            map.Add(800f, 0f, 10f);
            Assert.That(map.WeightNear(0f, 0f), Is.EqualTo(5f));
            Assert.That(map.WeightNear(800f, 0f), Is.EqualTo(10f));
            Assert.That(map.WeightNear(-500f, 500f), Is.Zero);
            Assert.That(map.Total, Is.EqualTo(15d));
            Assert.That(map.Near(0f, 0f), Is.EqualTo(new[] { 2f, 3f }), "in the order added");
        }

        [Test]
        public void TheCargoLensCountsBothEndsOfATripInTonnes()
        {
            var map = new CargoLensMap(new[] { Load(20_000, 0, 600), Load(10_000, 0, 600, mode: TransportMode.Rail) });
            Assert.That(map.Leaving.WeightNear(0f, 0f), Is.EqualTo(30f));
            Assert.That(map.Arriving.WeightNear(600f, 0f), Is.EqualTo(30f));
            Assert.That(map.TonnesNear(0f, 0f), Is.EqualTo(30f));
            Assert.That(map.KilosByMode[(int)TransportMode.Rail], Is.EqualTo(10_000));
            Assert.That(map.Flows[0].MassKg, Is.EqualTo(20_000), "the heaviest flow first");
            NumberLayer layer = Layer();
            Assert.That(map.Paint(layer), Is.GreaterThan(0));
            layer.CellOf(0f, 0f, out int i, out int j);
            Assert.That(layer.Get(i, j), Is.EqualTo(30f));
        }

        [Test]
        public void GoodsThatComeInFromBeyondTheMapArriveButDoNotLeaveAHere()
        {
            var map = new CargoLensMap(new[] { Load(5_000, 0, 600, fromFirm: -1), Load(7_000, 0, 600, toFirm: -1) });
            Assert.That(map.Leaving.WeightNear(0f, 0f), Is.EqualTo(7f), "only the one that starts at a firm");
            Assert.That(map.Arriving.WeightNear(600f, 0f), Is.EqualTo(5f), "only the one that ends at a firm");
        }

        [Test]
        public void NothingOnItsWayGivesAnEmptyMap()
        {
            var map = new CargoLensMap(null);
            Assert.That(map.Flows, Is.Empty);
            Assert.That(map.Paint(Layer()), Is.Zero);
        }

        // ---------- the economy ----------

        static GoodsCatalog Catalog()
        {
            var c = new GoodsCatalog();
            c.Add(new GoodDef { Id = "grain", Sector = GoodSector.Primary, Cargo = CargoClass.Bulk, WorldPriceCents = 230_00 });
            c.Add(new GoodDef { Id = "flour", Sector = GoodSector.Manufactured, Cargo = CargoClass.Bulk, WorldPriceCents = 400_00 });
            var farm = new IndustryDef { Id = "farm", LandUse = "agricultural", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 3 };
            farm.Outputs.Add(new GoodRate(0, 1000));
            c.Add(farm);
            var mill = new IndustryDef { Id = "mill", LandUse = "industrial", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 3, MinWorkers = 1, MaxWorkers = 10 };
            mill.Inputs.Add(new GoodRate(0, 1000));
            mill.Outputs.Add(new GoodRate(1, 1000));
            c.Add(mill);
            return c;
        }

        static EconomyWorld World(int households, out ExternalRegion town)
        {
            var connections = new FixedConnections();
            var services = new EconomyServices { Households = new SyntheticHouseholds(households, new MapPoint(0, 0), 1500, 7), Sites = new VirtualSites(), Connections = connections };
            var w = new EconomyWorld(Catalog(), new FixedFiscalRules(), services, 7, Start);
            town = w.AddRegion(new ExternalRegion { Name = "Town", Kind = RegionKind.Neighbour, Population = 100_000 });
            connections.Set(new[] { new ExternalLinkView { Id = 1, Mode = TransportMode.Road, Position = new MapPoint(-3000, 0), RegionId = town.Id } });
            return w;
        }

        static Firm Found(EconomyWorld w, string industry, string landUse, int x)
        {
            ((VirtualSites)w.Services.Sites).TryFindSite(landUse, 0, 100, null, new MapPoint(x, 0), out FirmSite site);
            return w.Found(w.Catalog.Industry(industry), site);
        }

        static void Staff(Firm f, int n)
        {
            for (int i = 0; i < n; i++) f.Employees.Add(new Employee { PersonId = -100 - i - f.Id * 100, HouseholdId = -1, Skill = SkillLevel.Basic, RegionId = -1 });
        }

        [Test]
        public void AWorksWithoutItsInputIsShortOfThatGood()
        {
            EconomyWorld w = World(0, out _);
            Firm mill = Found(w, "mill", "industrial", 300);
            Staff(mill, 3);
            mill.Stock[0] = 0;
            FirmNeed need = w.FirmsInNeed().Single();
            Assert.That(need.Kind, Is.EqualTo(FirmNeedKind.Inputs));
            Assert.That(need.Help, Is.EqualTo(FirmHelp.SupplierLinks));
            Assert.That(need.Good, Is.EqualTo(0));
            Assert.That(w.Catalog.Goods[need.Good].Id, Is.EqualTo("grain"));

            mill.Stock[0] = 10_000;
            Assert.That(w.FirmsInNeed(), Is.Empty, "with more than a day's worth it is not short");
        }

        [Test]
        public void AWorksWhoseGoodsAreDaysAwayNeedsQuickerDeliveriesNotASupplier()
        {
            EconomyWorld w = World(0, out _);
            Firm mill = Found(w, "mill", "industrial", 300);
            Staff(mill, 3);
            long daily = mill.Industry.Inputs.Single().MuKept(mill.Workers);
            mill.Stock[0] = 0;
            mill.DeliveryDays[0] = 5;
            mill.InTransit[0] = daily;
            FirmNeed need = w.FirmsInNeed().Single();
            Assert.That(need.Kind, Is.EqualTo(FirmNeedKind.Inputs));
            Assert.That(need.Help, Is.EqualTo(FirmHelp.SlowDeliveries));
            Assert.That(need.Good, Is.EqualTo(0));
            Assert.That(need.Days, Is.EqualTo(5));

            mill.InTransit[0] = daily - 1;
            need = w.FirmsInNeed().Single();
            Assert.That(need.Help, Is.EqualTo(FirmHelp.SupplierLinks), "with less than a day's use on the way it lacks a supplier");
            Assert.That(need.Days, Is.EqualTo(0));

            mill.InTransit[0] = daily * 5;
            mill.DeliveryDays[0] = EconomyWorld.SlowDeliveryDays - 1;
            Assert.That(w.FirmsInNeed().Single().Help, Is.EqualTo(FirmHelp.SupplierLinks), "a day on the way is not slow");

            mill.DeliveryDays[0] = 5;
            mill.Stock[0] = daily;
            Assert.That(w.FirmsInNeed(), Is.Empty, "with a day's worth it is not short, however long its orders take");
        }

        [Test]
        public void TheHelpsKeepTheirNumbers() => Assert.That((int)FirmHelp.SlowDeliveries, Is.EqualTo(System.Enum.GetValues(typeof(FirmHelp)).Length - 1), "added last");

        [Test]
        public void ADarkWorksIsNotShortOfInputsBecauseNobodyWorksThere()
        {
            EconomyWorld w = World(0, out _);
            Firm mill = Found(w, "mill", "industrial", 300);
            mill.Stock[0] = 0;
            Assert.That(w.FirmsInNeed().Select(n => n.Kind), Has.No.Member(FirmNeedKind.Inputs));
        }

        [Test]
        public void TheFirmNeedMapPutsEachNeedWhereTheFirmStands()
        {
            EconomyWorld w = World(0, out _);
            Firm farm = Found(w, "farm", "agricultural", 100);
            Firm mill = Found(w, "mill", "industrial", 900);
            Staff(mill, 3);
            mill.Stock[0] = 0;
            var map = new FirmNeedMap(w);
            Assert.That(map.Needs.Count, Is.EqualTo(2));
            Assert.That(map.CountsNear(farm.Position.X, farm.Position.Z)[(int)FirmNeedKind.Workers], Is.EqualTo(1));
            Assert.That(map.CountsNear(mill.Position.X, mill.Position.Z)[(int)FirmNeedKind.Inputs], Is.EqualTo(1));
            Assert.That(map.CountsNear(-900f, 900f).Sum(), Is.Zero);
            Assert.That(map.WorstNear(farm.Position.X, farm.Position.Z, 5).Single().Firm, Is.SameAs(farm));
            NumberLayer layer = Layer();
            Assert.That(map.Needs.Paint(layer), Is.GreaterThan(0));
        }

        [Test]
        public void TheOutCommuterMapShowsWhereTheyLiveAndWhereTheyWork()
        {
            EconomyWorld w = World(400, out ExternalRegion town);
            long now = w.NowMs;
            for (int h = 0; h < 24; h++) w.Step(now += EconomyMath.MsPerHour);
            var map = new OutCommuterMap(w);
            Assert.That(w.OutsideJobs.Count, Is.GreaterThan(0));
            Assert.That(map.Homes.Count, Is.EqualTo(w.OutsideJobs.Count));
            Assert.That(map.Homes.Total, Is.EqualTo((double)w.OutsideJobs.Count));
            OutsideJob first = w.OutsideJobs.Workers[0];
            List<(int regionId, int workers)> near = map.RegionsNear(first.Home.X, first.Home.Z);
            Assert.That(near[0].regionId, Is.EqualTo(town.Id));
            Assert.That(near[0].workers, Is.GreaterThan(0));
            Assert.That(map.Regions.Single().Workers, Is.EqualTo(w.OutsideJobs.Count));
            Assert.That(map.Homes.Paint(Layer()), Is.GreaterThan(0));
        }

        [Test]
        public void NobodyWorkingOutsideGivesAnEmptyOutCommuterMap()
        {
            var map = new OutCommuterMap(World(0, out _));
            Assert.That(map.Homes.Count, Is.Zero);
            Assert.That(map.Regions, Is.Empty);
            Assert.That(map.RegionsNear(0f, 0f), Is.Empty);
        }

        // ---- Wave 12: flow lines and the filter (#723), the full list (#753) ----

        static Shipment GoodLoad(int good, long kg, int fromX, int toX, TransportMode mode) =>
            new Shipment { Good = good, MassKg = kg, From = new MapPoint(fromX, 0), To = new MapPoint(toX, 0), FromFirm = 1, ToFirm = 2, Mode = mode };

        [Test]
        public void FlowLinesRunBetweenSquareCentresHeaviestFirstAndSkipLoops()
        {
            var map = new CargoLensMap(new[] { Load(1_000, 100, 1_100), Load(9_000, 100, 2_100), Load(50_000, 100, 200) });
            List<CargoLine> lines = map.LinesOf(_ => true);
            Assert.That(lines.Count, Is.EqualTo(2), "a trip inside one square is no line");
            Assert.That(lines[0].MassKg, Is.EqualTo(9_000));
            Assert.That(lines[0].FromX, Is.EqualTo(250f));
            Assert.That(lines[0].ToX, Is.EqualTo(2250f));
        }

        [Test]
        public void FlowLinesAreCappedAtThirty()
        {
            var shipments = new List<Shipment>();
            for (int i = 1; i <= 45; i++) shipments.Add(Load(1_000 * i, 0, 600 * i));
            Assert.That(new CargoLensMap(shipments).LinesOf(_ => true).Count, Is.EqualTo(CargoLensMap.MaxLines));
        }

        [Test]
        public void TheFilterKeepsOneGoodAndLeavesCarriersOut()
        {
            var all = new[]
            {
                GoodLoad(1, 10_000, 0, 1_000, TransportMode.Road),
                GoodLoad(2, 20_000, 0, 1_000, TransportMode.Rail),
                GoodLoad(2, 5_000, 0, 1_000, TransportMode.Road),
            };
            var map = new CargoLensMap(all, new CargoFilter(0, 0).WithGood(2));
            Assert.That(map.Flows.Sum(f => f.MassKg), Is.EqualTo(25_000));
            Assert.That(map.GoodsOnTheWay, Is.EqualTo(new[] { 1, 2 }), "the choice lists every good on its way, not only the shown one");
            map = new CargoLensMap(all, new CargoFilter(0, 0).WithMode(TransportMode.Rail, false));
            Assert.That(map.Flows.Sum(f => f.MassKg), Is.EqualTo(15_000));
            Assert.That(map.KilosByModeUnfiltered[(int)TransportMode.Rail], Is.EqualTo(20_000));
            Assert.That(map.Filter.Allows(1, TransportMode.Rail), Is.False);
            Assert.That(map.Filter.WithMode(TransportMode.Rail, true).Any, Is.False);
            Assert.That(default(CargoFilter).Allows(7, TransportMode.Pipeline), Is.True);
        }

        [Test]
        public void FirmNeedListsCountAndPickByKind()
        {
            var firm = new Firm();
            var needs = new[]
            {
                new FirmNeed(firm, FirmNeedKind.Workers, FirmHelp.NoOneLooking, SkillLevel.Basic, 3),
                new FirmNeed(firm, FirmNeedKind.Customers, FirmHelp.MoreCustomers, SkillLevel.Basic, 0),
                new FirmNeed(firm, FirmNeedKind.Workers, FirmHelp.OutOfReach, SkillLevel.Professional, 1),
            };
            int[] counts = FirmNeedLists.CountByKind(needs);
            Assert.That(counts[(int)FirmNeedKind.Workers], Is.EqualTo(2));
            Assert.That(counts[(int)FirmNeedKind.Customers], Is.EqualTo(1));
            Assert.That(FirmNeedLists.OfKind(needs, FirmNeedKind.Workers).Count, Is.EqualTo(2));
            Assert.That(FirmNeedLists.OfKind(needs, null).Count, Is.EqualTo(3));
        }
    }
}
