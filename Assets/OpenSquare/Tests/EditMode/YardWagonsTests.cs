using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Freight;

namespace OpenSquare.Tests
{
    /// <summary>The wagons seen on the sorting tracks of a yard (#1364).</summary>
    public class YardWagonsTests
    {
        static WagonBlock Block(long next, StockClass stock, int wagons, long kg) => new WagonBlock { Next = next, Stock = stock, Wagons = wagons, Kg = kg };

        static List<StandingWagon> Stand(float[] metres, int pace, params WagonBlock[] blocks) => YardWagons.Stand(metres, blocks, s => 50000, s => 15000, pace);

        [Test]
        public void EachPlaceHasATrackWhileThereAreEnough()
        {
            List<StandingWagon> wagons = Stand(new[] { 300f, 300f, 300f }, 1, Block(3, StockClass.General, 2, 100000), Block(3, StockClass.Box, 1, 25000), Block(6, StockClass.General, 1, 50000));
            Assert.That(wagons.Count, Is.EqualTo(4));
            Assert.That(wagons.Take(3).Select(w => (w.Track, w.From)), Is.EqualTo(new[] { (0, 12f), (0, 27f), (0, 42f) }), "one place's wagons in a row, whatever their class");
            Assert.That(wagons[3].Track, Is.EqualTo(1), "the next track, as the first is taken");
            Assert.That(wagons.Select(w => w.Fill), Is.EqualTo(new[] { 1f, 1f, 0.5f, 1f }));
        }

        [Test]
        public void PlacesShareATrackWhereThereAreTooFew()
        {
            List<StandingWagon> wagons = Stand(new[] { 100f }, 1, Block(3, StockClass.General, 1, 50000), Block(4, StockClass.General, 9, 450000));
            Assert.That(wagons.Select(w => w.From), Is.EqualTo(new[] { 12f, 33f, 48f, 63f }), "a gap between them, and no more than there is room for");
            Assert.That(wagons.All(w => w.From + w.Metres <= 100f - YardWagons.EndClear), Is.True);
        }

        [Test]
        public void TheCardCountsWhatIsShownForEachPlace()
        {
            var blocks = new[] { Block(3, StockClass.General, 25, 1250000), Block(3, StockClass.Box, 1, 25000), Block(6, StockClass.General, 0, 0), Block(9, StockClass.General, 24, 1200000) };
            Assert.That(YardWagons.ByPlace(blocks, 1), Is.EqualTo(new[] { (3L, 26), (9L, 24) }));
            Assert.That(YardWagons.ByPlace(blocks, 24), Is.EqualTo(new[] { (3L, 3), (9L, 1) }));
            Assert.That(YardWagons.ByPlace(blocks, 24).Sum(p => p.wagons), Is.EqualTo(YardWagons.Stand(new[] { 900f, 900f }, blocks, s => 50000, s => 15000, 24).Count), "as many as stand there");
            Assert.That(YardWagons.ByPlace(null, 1), Is.Empty);
        }

        [Test]
        public void AWagonStandsForSeveralWhereTheCalendarRunsFaster()
        {
            Assert.That(Stand(new[] { 900f }, 24, Block(3, StockClass.General, 25, 1250000)).Count, Is.EqualTo(2));
            Assert.That(Stand(new float[0], 1, Block(3, StockClass.General, 25, 1250000)), Is.Empty, "a yard without sorting tracks");
            Assert.That(Stand(new[] { 20f }, 1, Block(3, StockClass.General, 1, 50000)), Is.Empty, "a track too short for one");
        }
    }
}
