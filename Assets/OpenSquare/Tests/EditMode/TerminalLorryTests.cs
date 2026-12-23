using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>The road side of a drawn terminal (#1363): which service goods go by, lorries with trailers, and milk lorries.</summary>
    public class TerminalLorryTests
    {
        static readonly MapPoint Link = new MapPoint(9_000, 0);

        [SetUp]
        public void SetUp() => FreightPlaceRules.Set(AllKinds());

        [TearDown]
        public void TearDown() => ResetRules();

        static FreightRoute Route(int line, long key, int x, TerminalModel work) =>
            new FreightRoute { Line = line, YardKey = key, Yard = new MapPoint(x, 0), EdgeKey = 100 + line, Edge = Link, Trains = 2, Work = work };

        static TerminalModel With(long key, int x, LoadingPlaceKind kind) => Terminal(key, new MapPoint(x, 0), 300f, Place(kind));

        [Test]
        public void GoodsBookedNowhereGoToATerminalThatTakesThem()
        {
            var book = new RailFreightBook();
            book.SetRoutes(new[] { Route(10, 1, 100, With(1, 100, LoadingPlaceKind.ContainerPad)), Route(11, 2, 200, With(2, 200, LoadingPlaceKind.BulkPit)) });
            var firm = new MapPoint(0, 0);
            Assert.That(book.TryRoute(Link, Good("grain"), firm, FreightDirection.Export, out FreightRoute r) && r.YardKey == 1, Is.True, "a pit loads nothing: any terminal, for the goods are sold");
            Assert.That(book.TryRoute(Link, Good("grain"), firm, FreightDirection.Import, out r) && r.YardKey == 2, Is.True);
            Assert.That(book.TryRoute(Link, Good("textiles"), firm, FreightDirection.Export, out r) && r.YardKey == 1, Is.True);
            Assert.That(book.TryRoute(new MapPoint(0, 0), Good("textiles"), firm, FreightDirection.Export, out _), Is.False);
        }

        [Test]
        public void AnOldYardIsChosenAsBefore()
        {
            var book = new RailFreightBook();
            book.SetRoutes(new[] { Route(10, 1, 100, null) });
            Assert.That(book.TryRoute(Link, null, default, FreightDirection.Export, out FreightRoute r) && r.Line == 10, Is.True);
        }

        [Test]
        public void ALorryLeavesItsTrailerInTheTimeTheRulesSay()
        {
            var lorry = new DeliveryLoad { Vehicle = DeliveryVehicle.ArticulatedLorry, MassKg = 24_000 };
            var van = new DeliveryLoad { Vehicle = DeliveryVehicle.Van, MassKg = 500 };
            float ordinary = Deliveries.HandlingSeconds(lorry, CargoClass.General, BayKind.Dock);
            Assert.That(TrailerLorries.HandlingSeconds(lorry, CargoClass.General, BayKind.Dock, true, StockClass.Trailer), Is.EqualTo(FreightPlaceRules.Current.TrailerDropSeconds));
            Assert.That(TrailerLorries.HandlingSeconds(lorry, CargoClass.General, BayKind.Dock, false, StockClass.Trailer), Is.EqualTo(ordinary), "at the firm it is loaded as ever");
            Assert.That(TrailerLorries.HandlingSeconds(lorry, CargoClass.General, BayKind.Dock, true, StockClass.Box), Is.EqualTo(ordinary));
            Assert.That(TrailerLorries.HandlingSeconds(van, CargoClass.General, BayKind.Dock, true, StockClass.Trailer), Is.EqualTo(Deliveries.HandlingSeconds(van, CargoClass.General, BayKind.Dock)));
        }

        [Test]
        public void ALorryStillKnowsWhatItsGoodsRideAs()
        {
            var book = new RailFreightBook();
            book.AddLorry(7, new Consignment { Stock = StockClass.Trailer, MassKg = 1 });
            Assert.That(book.TryLorry(7, out Consignment c) && c.Stock == StockClass.Trailer, Is.True);
            Assert.That(book.TakeLorry(7, out _), Is.True, "asking takes nothing");
            Assert.That(book.TryLorry(7, out _), Is.False);
        }

        [Test]
        public void WithoutAMilkLorryThereIsNoTank() => Assert.That(LorryLoads.FoodTankAsset(new AssetCatalog()), Is.Null);
    }
}
