using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>How long trains stand at a drawn terminal, and their wagons as drawn meanwhile (#1363, <see cref="TerminalCalls"/>).</summary>
    public class TerminalHandlingTests
    {
        [SetUp]
        public void SetUp() => FreightPlaceRules.Set(AllKinds());

        [TearDown]
        public void TearDown() => ResetRules();

        static TerminalModel Two(int positions = 2)
        {
            TerminalModel t = Terminal(1, new MapPoint(0, 0), 210f, Place(LoadingPlaceKind.ContainerPad, positions));
            t.Tracks.Add(new TerminalTrack { Role = FreightTrackRole.Loading, Length = 110f, HasPlace = true });
            return t;
        }

        [Test]
        public void ACutAddsTenMinutes()
        {
            TerminalModel t = Two();
            long one = TerminalCalls.OffSeconds(t, StockClass.Box, 100_000, 14, 0);
            Assert.That(TerminalCalls.OffSeconds(t, StockClass.Box, 100_000, 14, 1) - one, Is.EqualTo(600));
            Assert.That(TerminalCalls.OffSeconds(t, StockClass.Box, 0, 14, 1), Is.Zero);
        }

        [TestCase(120_000, 60_000)]
        [TestCase(120_000, 0)]
        [TestCase(0, 60_000)]
        [TestCase(0, 0)]
        public void OneTrainStandsAsTheContractSays(long offKg, long onKg)
        {
            TerminalModel t = Two();
            TransitVehicleType train = RailFreight.TrainOf(14);
            var yard = new FreightYard { Work = t, Cuts = t.CutsOf(null, train.LengthMetres) };
            TerminalCalls.Call(t, 5, train, StockClass.Box, offKg, offKg, train, StockClass.Box, onKg, out int seconds);
            Assert.That((ulong)seconds, Is.EqualTo(RailFreight.CallSeconds(yard, StockClass.Box, offKg, onKg, 14)));
        }

        [Test]
        public void BulkLoadsFasterThanItUnloads()
        {
            TerminalModel t = Terminal(1, new MapPoint(0, 0), 310f, Place(LoadingPlaceKind.BulkGrab), Place(LoadingPlaceKind.BulkLoader));
            long off = TerminalCalls.OffSeconds(t, StockClass.Bulk, 600_000, 14, 0), on = TerminalCalls.OnSeconds(t, StockClass.Bulk, 600_000, 14, 0, false, 0);
            Assert.That(on, Is.LessThan(off));
        }

        [Test]
        public void TheWagonsDrawnMatchTheTime()
        {
            TerminalModel t = Two(3);
            TransitVehicleType train = RailFreight.TrainOf(14);
            const long aboard = 7 * RailFreight.KgPerWagon, on = 4 * RailFreight.KgPerWagon + 10_000;
            FreightCall call = TerminalCalls.Call(t, 0, train, StockClass.Box, aboard, aboard, train, StockClass.Box, on, out int seconds);
            Assert.That(WagonLoads.AtCall(call, 6, 899), Is.EqualTo(1f), "shunted and cut first: five minutes and ten");
            Assert.That(WagonLoads.AtCall(call, 6, 1_000), Is.LessThan(1f));
            Assert.That(WagonLoads.AtCall(call, 0, call.OffSeconds - 1), Is.GreaterThan(0f), "the last wagon is done as the unloading ends");
            Assert.That(WagonLoads.AtCall(call, 0, call.OffSeconds), Is.Zero.Within(1e-3f));
            Assert.That(WagonLoads.AtCall(call, 4, seconds - 1), Is.LessThan(10_000f / RailFreight.KgPerWagon));
            Assert.That(WagonLoads.AtCall(call, 4, seconds), Is.EqualTo(10_000f / RailFreight.KgPerWagon).Within(1e-4f));
        }

        [Test]
        public void ATrainMadeUpAfreshIsDrawnEmpty()
        {
            TransitVehicleType came = RailFreight.TrainOf(14), leaves = RailFreight.TrainOf(6);
            FreightCall call = TerminalCalls.Call(Two(), 0, came, StockClass.Box, 120_000, 120_000, leaves, StockClass.Box, 60_000, out int seconds);
            Assert.That(call.BeforeKg, Is.Zero);
            Assert.That(call.OffSeconds, Is.EqualTo(TerminalCalls.OffSeconds(Two(), StockClass.Box, came, 120_000)));
            Assert.That(WagonLoads.AtCall(call, 0, call.OffSeconds), Is.Zero);
            Assert.That(WagonLoads.AtCall(call, 0, seconds), Is.EqualTo(1f));
        }

        [Test]
        public void GoodsNoPlaceWorksComeOffByHand()
        {
            Assert.That(TerminalCalls.OffSeconds(Two(), StockClass.Bulk, RailFreight.HandKgPerHour, 14, 0), Is.EqualTo(300 + 3_600));
            Assert.That(Two().PositionsOf(StockClass.Bulk, false, 14), Is.EqualTo(1));
        }
    }
}
