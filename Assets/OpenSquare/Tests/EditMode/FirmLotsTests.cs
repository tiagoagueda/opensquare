using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using OpenSquare.UI;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Whose siding a loading place is (#1363, <see cref="FirmLots"/>), and what the cards and the console say of it. Plain .NET.</summary>
    public class FirmLotsTests
    {
        static Rect2 Box(float x, float z, float width, float depth, float degrees = 0f)
        {
            float a = math.radians(degrees);
            return new Rect2(new float2(x, z), new float2(math.sin(a), math.cos(a)), new float2(width, depth) * 0.5f);
        }

        [SetUp]
        public void SetUp() => FreightFixtures.ResetRules();

        [Test]
        public void TheSharedGroundIsMeasuredWhateverWayTheRectanglesLie()
        {
            Assert.That(FirmLots.Shared(Box(0, 0, 10, 10), Box(0, 0, 10, 10)), Is.EqualTo(100).Within(0.01), "the same");
            Assert.That(FirmLots.Shared(Box(0, 0, 10, 10), Box(5, 0, 10, 10)), Is.EqualTo(50).Within(0.01), "half beside it");
            Assert.That(FirmLots.Shared(Box(0, 0, 10, 10), Box(20, 0, 10, 10)), Is.Zero, "apart");
            Assert.That(FirmLots.Shared(Box(0, 0, 10, 10), Box(10, 0, 10, 10)), Is.EqualTo(0).Within(0.01), "edge to edge");
            Assert.That(FirmLots.Shared(Box(3, 2, 2, 2, 30), Box(0, 0, 50, 50, 70)), Is.EqualTo(4).Within(0.01), "inside, turned");
            // A square turned 45 degrees about the same middle leaves an octagon.
            double octagon = 100.0 * 2.0 * (System.Math.Sqrt(2.0) - 1.0);
            Assert.That(FirmLots.Shared(Box(0, 0, 10, 10), Box(0, 0, 10, 10, 45)), Is.EqualTo(octagon).Within(0.01));
            Assert.That(FirmLots.Shared(Box(0, 0, 10, 10, 45), Box(0, 0, 10, 10)), Is.EqualTo(octagon).Within(0.01), "either way round");
            Assert.That(FirmLots.Shared(Box(9000, -9000, 10, 10), Box(9005, -9000, 10, 10)), Is.EqualTo(50).Within(0.1), "far from the middle of the map");
        }

        [Test]
        public void HalfOfAllThePiecesIsEnoughAndLessIsNot()
        {
            Rect2 lot = Box(0, 0, 100, 40);
            var strip = new List<Rect2> { Box(30, 0, 20, 10), Box(50, 0, 20, 10), Box(70, 0, 20, 10) };
            Assert.That(FirmLots.Share(strip, lot), Is.EqualTo(0.5).Within(1e-4));
            Assert.That(FirmLots.Enough(FirmLots.Share(strip, lot)), Is.True, "right on the half");
            strip.Add(Box(90, 0, 20, 10));
            Assert.That(FirmLots.Enough(FirmLots.Share(strip, lot)), Is.False);
            Assert.That(FirmLots.Share(new List<Rect2>(), lot), Is.Zero);
        }

        [Test]
        public void FactoriesFarmsAndShopsCountAndHomesAndOfficesDoNot()
        {
            Assert.That(FirmLots.ForGoods(0, 0, 0, 5_000, 0), Is.True, "a factory");
            Assert.That(FirmLots.ForGoods(120, 0, 0, 0, 400), Is.True, "a farm with a house");
            Assert.That(FirmLots.ForGoods(0, 900, 300, 0, 0), Is.True, "shops");
            Assert.That(FirmLots.ForGoods(0, 0, 5_000, 0, 0), Is.False, "offices");
            Assert.That(FirmLots.ForGoods(200, 0, 0, 0, 0), Is.False, "a house");
            Assert.That(FirmLots.ForGoods(2_000, 300, 0, 0, 0), Is.False, "homes over a shop");
            Assert.That(FirmLots.ForGoods(0, 0, 0, 19, 0), Is.False, "too small for premises");
        }

        [Test]
        public void OnlyABuildingThatFirmsCanMoveIntoCounts()
        {
            Assert.That(FirmLots.TakesFirms(true, 0), Is.True);
            Assert.That(FirmLots.TakesFirms(false, 3), Is.True, "burnt out or left empty: its premises come back");
            Assert.That(FirmLots.TakesFirms(false, 0), Is.False, "a real place's building outside any zone never gets a firm");
        }

        static GoodsCatalog Catalog()
        {
            var c = new GoodsCatalog();
            c.Add(new GoodDef { Id = "coal", Name = "Coal", Sector = GoodSector.Primary, Cargo = CargoClass.Bulk, WorldPriceCents = 10_00 });
            c.Add(new GoodDef { Id = "parts", Name = "Machine parts", Sector = GoodSector.Manufactured, Cargo = CargoClass.General, Containerised = true, WorldPriceCents = 100_00 });
            c.Add(new GoodDef { Id = "haircut", Name = "Haircuts", Sector = GoodSector.Service, WorldPriceCents = 10_00 });
            return c;
        }

        static IndustryDef Works()
        {
            var works = new IndustryDef { Id = "works", Name = "Machine works" };
            works.Inputs.Add(new GoodRate(0, 10));
            works.Outputs.Add(new GoodRate(1, 10));
            return works;
        }

        static IndustryDef Hairdresser()
        {
            var i = new IndustryDef { Id = "hair", Name = "Hairdresser", Kind = IndustryKind.Service };
            i.Outputs.Add(new GoodRate(2, 10));
            return i;
        }

        [Test]
        public void OnlyAFirmThatSendsReceivesOrSellsGoodsHasUseForASiding()
        {
            IReadOnlyList<GoodDef> goods = Catalog().Goods;
            var shop = new IndustryDef { Id = "shop", Kind = IndustryKind.Retail };
            shop.Sells.Add(1);
            Assert.That(FirmLots.HasGoods(Works(), goods), Is.True);
            Assert.That(FirmLots.HasGoods(shop, goods), Is.True);
            Assert.That(FirmLots.HasGoods(Hairdresser(), goods), Is.False);
            Assert.That(FirmLots.HasGoods(null, goods), Is.False);
        }

        [Test]
        public void ASidingIsOpenOnlyWithAFirmWithGoodsAtWork()
        {
            IReadOnlyList<GoodDef> goods = Catalog().Goods;
            Assert.That(FirmLots.FirmAt(7, new Firm { Industry = Works() }, goods).Gone, Is.False);
            Assert.That(FirmLots.FirmAt(7, new Firm { Industry = Works() }, goods).Site, Is.EqualTo(7));
            Assert.That(FirmLots.FirmAt(7, new Firm { Industry = Works(), State = FirmState.Closed }, goods).Gone, Is.True);
            Assert.That(FirmLots.FirmAt(7, new Firm { Industry = Hairdresser() }, goods).Gone, Is.True);
            Assert.That(FirmLots.FirmAt(7, null, goods).Gone, Is.True);
        }

        [Test]
        public void TheMarkChangesWithTheFirmThePremisesAndTheBuildingAndWithNothingElse()
        {
            var one = new List<(long, long, LotFirm)> { (5, 11, new LotFirm { Site = 3 }) };
            var seen = new HashSet<ulong> { FirmLots.Mark(new List<(long, long, LotFirm)>()) };
            Assert.That(seen.Contains(0), Is.True, "none");
            void Is_(bool other, string what) => Assert.That(seen.Add(FirmLots.Mark(one)), Is.EqualTo(other), what);
            Is_(true, "a siding");
            Is_(false, "nothing happened");
            one[0] = (5, 11, new LotFirm { Site = 3, Gone = true });
            Is_(true, "its firm leaves");
            one[0] = (5, 11, new LotFirm { Site = 3 });
            Is_(false, "the next one opens it again");
            one[0] = (5, 11, new LotFirm { Site = 9 });
            Is_(true, "a repair gave its premises another id");
            one[0] = (5, 12, new LotFirm { Site = 9 });
            Is_(true, "another building has it");
            one.Add((6, 13, LotFirm.None));
            Is_(true, "a second siding");
        }

        static TerminalModel Siding(LoadingPlaceKind kind, bool gone = false)
        {
            var m = new TerminalModel { Key = 1, Number = 4, Firm = 11, FirmSite = 3, FirmGone = gone, Connection = YardConnection.GroundFrame, Connected = true };
            m.Places.Add(new TerminalPlace { Id = 2, Kind = kind, Flags = PlaceFlags.FirmOwned, Positions = 2 });
            m.Tracks.Add(new TerminalTrack { Segment = 9, Role = FreightTrackRole.Siding, Length = 200f, HasPlace = true });
            return m;
        }

        [Test]
        public void ASidingNeedsNeitherGateNorStoreAndClosesWithItsFirm()
        {
            Assert.That(new TerminalModel().FirmSite, Is.EqualTo(-1), "0 could be a firm's");
            Assert.That(Siding(LoadingPlaceKind.BulkPit).Missing, Is.Null);
            Assert.That(Siding(LoadingPlaceKind.BulkPit, gone: true).Missing, Is.EqualTo("No firm with goods is in its building"));
        }

        [Test]
        public void TheCardListsTheFirmsGoodsThatItTakesAndThoseItDoesNot()
        {
            IReadOnlyList<GoodDef> goods = Catalog().Goods;
            List<string> taken = new List<string>(), not = new List<string>();
            FirmLots.GoodsOf(Siding(LoadingPlaceKind.BulkPit), Works(), goods, taken, not);
            Assert.That(taken, Is.EqualTo(new[] { "Coal" }));
            Assert.That(not, Is.EqualTo(new[] { "Machine parts" }));
            FirmLots.GoodsOf(Siding(LoadingPlaceKind.ContainerPad), Works(), goods, taken, not);
            Assert.That(taken, Is.EqualTo(new[] { "Machine parts" }));
            Assert.That(not, Is.EqualTo(new[] { "Coal" }));
            FirmLots.GoodsOf(Siding(LoadingPlaceKind.ContainerPad), Hairdresser(), goods, taken, not);
            Assert.That(taken.Concat(not), Is.Empty, "a service is not a good");
            TerminalModel noWagon = Siding(LoadingPlaceKind.BulkPit);
            noWagon.Wagons &= ~(1u << (int)StockClass.Bulk);
            FirmLots.GoodsOf(noWagon, Works(), goods, taken, not);
            Assert.That(taken, Is.Empty, "no wagon carries it");
        }

        [Test]
        public void TheWordsSayWhoseItIsWhyItIsClosedAndWhoPays()
        {
            Assert.That(FirmSidingFacts.Whose("Machine works", true, true), Does.Contain("Machine works"));
            var said = new HashSet<string>
            {
                FirmSidingFacts.Whose("Machine works", true, true), FirmSidingFacts.Whose("Hairdresser", true, false), FirmSidingFacts.Whose(null, true, false), FirmSidingFacts.Whose(null, false, false),
            };
            Assert.That(said.Count, Is.EqualTo(4), "each case in its own words");
            Assert.That(FirmSidingFacts.Upkeep(true), Is.Not.EqualTo(FirmSidingFacts.Upkeep(false)));
            Assert.That(FirmSidingFacts.Handling(250, 500), Does.Contain("\n"), "with what a terminal asks");
            Assert.That(FirmSidingFacts.Handling(500, 500), Does.Not.Contain("\n"), "nothing saved, nothing to compare");
            Assert.That(FirmSidingFacts.Handling(900, 500), Is.EqualTo(FirmSidingFacts.Handling(500, 500)), "never dearer than a terminal");
            Assert.That(FirmSidingFacts.Goods(new[] { "Coal" }, new[] { "Machine parts" }), Does.Contain("Coal").And.Contain("Machine parts"));
            Assert.That(FirmSidingFacts.HasTip("Its loading track does not reach a railway line"), Does.StartWith("Its loading track"));
            string line = FirmSidingFacts.Line(4, "Machine works", true, true, "Its loading track does not reach a railway line");
            Assert.That(line, Does.StartWith("4: ").And.Contain("Machine works").And.Contain("does not reach"));
            Assert.That(FirmSidingFacts.Line(4, null, true, false, "No firm with goods is in its building"), Does.Not.Contain("No firm with goods"), "said once");
        }
    }
}
