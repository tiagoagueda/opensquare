using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Goods stay with their terminal when the player edits another, makes one from an old yard or changes the railways
    /// (#1363): waiting, aboard and on lorries. Only a terminal that goes itself has its goods handed on.
    /// </summary>
    public class TerminalLineChangeTests
    {
        const long West = 11, East = 12;
        static readonly (long id, MapPoint at)[] OneEnd = { (West, new MapPoint(0, 0)) };
        static readonly (long id, MapPoint at)[] TwoEnds = { (West, new MapPoint(0, 0)), (East, new MapPoint(10_000, 0)) };

        [SetUp]
        public void SetUp() => FreightPlaceRules.Set(AllKinds());

        [TearDown]
        public void TearDown() => ResetRules();

        static FreightPlace Pad(long key, int x)
        {
            TerminalModel t = Terminal(key, new MapPoint(x, 0), 400f, Place(LoadingPlaceKind.ContainerPad));
            return new FreightPlace { Key = key, At = t.Gate, Work = t };
        }

        static FreightPlace Old(long key, int x) => new FreightPlace { Key = key, At = new MapPoint(x, 0) };

        /// <summary>The lines the city has with these yards, as the trains publish them.</summary>
        static List<FreightRoute> Lines((long id, MapPoint at)[] ends, params FreightPlace[] yards) =>
            FreightServicePlan.Lines(yards, new FreightPlace[0], ends, new HashSet<int>(), (y, e) => true).ConvertAll(l =>
            {
                FreightPlace yard = yards.Single(y => y.Key == l.Yard);
                return new FreightRoute
                {
                    Line = l.Number, YardKey = yard.Key, Yard = yard.At, EdgeKey = CoachLinks.EdgeKey(l.Number), Edge = ends.Single(e => e.id == l.End).at, Trains = l.Trains, Work = yard.Work,
                };
            });

        static FreightRoute To(RailFreightBook book, long yard, MapPoint edge) => book.Routes.Single(r => r.YardKey == yard && r.Edge.Equals(edge));

        static Consignment Goods(long id, in FreightRoute r, bool import) => new Consignment
        {
            Shipment = id, MassKg = id * 1_000, Cargo = CargoClass.General, Good = "textiles", Stock = StockClass.Box, Yard = r.Yard, Line = r.Line,
            ToFirm = import ? 3 : -1, BoardKey = import ? r.EdgeKey : r.YardKey, AlightKey = import ? r.YardKey : r.EdgeKey,
        };

        /// <summary>
        /// Goods of a line everywhere: an import and an export aboard the second train (1, 2), one of each waiting (3, 4) and
        /// an export on lorry 5.
        /// </summary>
        static void Load(RailFreightBook book, in FreightRoute r)
        {
            book.Consign(Goods(1, r, true));
            book.Consign(Goods(2, r, false));
            book.Load(r.Line, 1, r.EdgeKey, 0, 1_000_000);
            book.Load(r.Line, 1, r.YardKey, 0, 1_000_000);
            book.Consign(Goods(3, r, true));
            book.Consign(Goods(4, r, false));
            book.AddLorry(5, Goods(5, r, false));
        }

        static List<FreightUnloaded> Off(RailFreightBook book)
        {
            var off = new List<FreightUnloaded>();
            book.TakeUnloaded(off, null);
            return off;
        }

        static void AllBy(RailFreightBook book, in FreightRoute r, long aboardKg)
        {
            Assert.That(Off(book), Is.Empty, "nothing handed on");
            Assert.That(book.AboardKg(r.Line, 1), Is.EqualTo(aboardKg));
            Assert.That(book.TryLorry(5, out Consignment lorry), Is.True);
            foreach (Consignment c in book.Waiting.Append(lorry))
            {
                Assert.That((c.Line, c.IsImport ? c.AlightKey : c.BoardKey, c.IsImport ? c.BoardKey : c.AlightKey, c.Yard), Is.EqualTo((r.Line, r.YardKey, r.EdgeKey, r.Yard)), $"goods {c.Shipment}");
            }

            // And the trains of that line take every one of them.
            Assert.That(book.TakeLorry(5, out lorry), Is.True);
            book.Consign(lorry);
            book.Unload(r.Line, 1, r.YardKey, 9);
            book.Unload(r.Line, 1, r.EdgeKey, 9);
            foreach (long stop in new[] { r.YardKey, r.EdgeKey }) book.Load(r.Line, 0, stop, 9, 1_000_000);
            foreach (long stop in new[] { r.YardKey, r.EdgeKey }) book.Unload(r.Line, 0, stop, 9);
            List<FreightUnloaded> off = Off(book);
            Assert.That(off.Select(o => o.Goods.Shipment), Is.EquivalentTo(new[] { 1L, 2L, 3L, 4L, 5L }));
            Assert.That(off.Any(o => o.Released), Is.False);
            Assert.That(book.Waiting, Is.Empty);
        }

        [Test]
        public void RemovingTheTerminalNearestTheRailwayMovesNoGoodsOfAnother()
        {
            var book = new RailFreightBook();
            book.SetRoutes(Lines(OneEnd, Pad(1, 100), Pad(2, 200)));
            FreightRoute two = To(book, 2, OneEnd[0].at);
            Load(book, two);
            book.SetRoutes(Lines(OneEnd, Pad(2, 200)));
            Assert.That(To(book, 2, OneEnd[0].at).Line, Is.EqualTo(two.Line));
            AllBy(book, two, 3_000);
        }

        [Test]
        public void DrawingATerminalNearerTheRailwayMovesNoGoodsOfAnother()
        {
            var book = new RailFreightBook();
            book.SetRoutes(Lines(OneEnd, Pad(2, 200)));
            FreightRoute two = To(book, 2, OneEnd[0].at);
            Load(book, two);
            book.SetRoutes(Lines(OneEnd, Pad(3, 100), Pad(2, 200)));
            AllBy(book, two, 3_000);
        }

        [Test]
        public void AnOldYardMadeIntoATerminalAndBackKeepsItsGoodsAndTrains()
        {
            var book = new RailFreightBook();
            book.SetRoutes(Lines(OneEnd, Old(2, 200)));
            FreightRoute old = book.Routes.Single();
            Load(book, old);
            book.SetRoutes(Lines(OneEnd, Pad(2, 200)));
            FreightRoute made = book.Routes.Single();
            Assert.That(made.Line, Is.Not.EqualTo(old.Line));
            Assert.That(book.AboardKg(made.Line, 1), Is.EqualTo(3_000), "still aboard the same train");
            book.SetRoutes(Lines(OneEnd, Old(2, 200)));
            AllBy(book, old, 3_000);
        }

        [Test]
        public void GoodsForARailwayThatNoLongerComesGoByTheTerminalsOther()
        {
            var book = new RailFreightBook();
            book.SetRoutes(Lines(TwoEnds, Pad(2, 200)));
            Load(book, To(book, 2, TwoEnds[1].at));
            // A terminal at the eastern end takes that railway's line.
            book.SetRoutes(Lines(TwoEnds, Pad(2, 200), Pad(3, 9_900)));
            FreightRoute own = book.Routes.Single(r => r.YardKey == 2);
            Assert.That(book.Waiting.Select(c => c.Shipment), Is.EqualTo(new[] { 1L, 2L, 3L, 4L }), "those aboard wait again, first come first");
            AllBy(book, own, 0);
        }

        [Test]
        public void ATrainATerminalNoLongerRunsLeavesItsGoodsToTheOthers()
        {
            var book = new RailFreightBook();
            FreightRoute r = Lines(OneEnd, Pad(2, 200)).Single();
            book.SetRoutes(new[] { r });
            Load(book, r);
            r.Trains = 1;
            book.SetRoutes(new[] { r });
            Assert.That(book.Waiting.Select(c => c.Shipment), Is.EqualTo(new[] { 1L, 2L, 3L, 4L }));
            AllBy(book, r, 0);
        }

        [Test]
        public void ATerminalsOwnGoodsAreHandedOnWhenItGoesAndItsLorriesAsTheyArrive()
        {
            var book = new RailFreightBook();
            book.SetRoutes(Lines(OneEnd, Pad(1, 100), Pad(2, 200)));
            Load(book, To(book, 1, OneEnd[0].at));
            book.SetRoutes(Lines(OneEnd, Pad(2, 200)));
            Assert.That(Off(book).Select(o => (o.Goods.Shipment, o.Released)), Is.EquivalentTo(new[] { (1L, true), (2L, true), (3L, true), (4L, true) }));
            Assert.That(book.TakeLorry(5, out Consignment lorry), Is.True);
            lorry.ReadyTick = 700;
            book.Consign(lorry);
            Assert.That(book.Waiting, Is.Empty, "no train would ever take it");
            Assert.That(Off(book).Select(o => (o.Goods.Shipment, o.Released)), Is.EqualTo(new[] { (5L, true) }));
            var stock = new TerminalStock();
            book.AddTo(stock, 700);
            Assert.That(stock.Kg(1, StockClass.Box) + stock.OnTheWayKg(1, StockClass.Box), Is.Zero);
        }

        [Test]
        public void ALorrySavedOnItsWayFindsTheTerminalsLineOfTheLoadedGame()
        {
            var book = new RailFreightBook();
            book.SetRoutes(Lines(OneEnd, Old(2, 200)));
            book.AddLorry(5, Goods(5, book.Routes.Single(), false));
            var stream = new MemoryStream();
            book.Write(new BinaryWriter(stream), RailFreightBook.BookLayout);
            stream.Position = 0;
            var loaded = new RailFreightBook();
            loaded.SetRoutes(Lines(OneEnd, Pad(2, 200)));
            loaded.Read(new BinaryReader(stream), RailFreightBook.BookLayout);
            Assert.That(loaded.TakeLorry(5, out Consignment lorry), Is.True);
            loaded.Consign(lorry);
            Assert.That(loaded.Waiting.Single().Line, Is.EqualTo(loaded.Routes.Single().Line));
        }

        [Test]
        public void BetweenOldYardsGoodsAreReleasedAsBefore()
        {
            var book = new RailFreightBook();
            book.SetRoutes(Lines(OneEnd, Old(2, 200)));
            Load(book, book.Routes.Single());
            book.SetRoutes(Lines(OneEnd, Old(1, 100), Old(2, 200)));
            // The one for the map's edge aboard stays: the train still goes there.
            Assert.That(Off(book).Select(o => o.Goods.Shipment), Is.EquivalentTo(new[] { 1L, 3L, 4L }));
        }
    }
}
