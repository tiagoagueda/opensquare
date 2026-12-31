using NUnit.Framework;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Tests
{
    /// <summary>What relaying the roads and poles that go along with moved ground costs (issue #1808, <see cref="GroundRelay"/>).</summary>
    public class GroundRelayTests
    {
        static CrossSection Street()
        {
            var s = new CrossSection();
            s.Lanes.Add(new LaneSpec { Type = LaneType.Driving, Width = 3.5f, Direction = LaneDirection.Forward });
            s.Lanes.Add(new LaneSpec { Type = LaneType.Driving, Width = 3.5f, Direction = LaneDirection.Backward });
            return s;
        }

        [Test]
        public void ARoadCostsAShareOfBuildingItAndNotItsPipes()
        {
            CrossSection street = Street();
            double plain = GroundRelay.CentsPerMetre(street);
            Assert.That(plain, Is.EqualTo(RoadCosts.Build(street, 1000.0).Total / 1000.0 * GroundRelay.RoadShare).Within(0.01));
            Assert.That(plain, Is.GreaterThan(0.0));
            street.Modules.Add(new UndergroundModule { Kind = UtilityKind.Water, Rating = 150 });
            Assert.That(RoadCosts.Build(street, 1000.0).Total / 1000.0 * GroundRelay.RoadShare, Is.GreaterThan(plain + 1.0));
            Assert.That(GroundRelay.CentsPerMetre(street), Is.EqualTo(plain).Within(0.01), "they stay in the ground, and go along for nothing");
        }

        [Test]
        public void APoleCostsOneSpanOfItsLine()
        {
            Assert.That(GroundRelay.SupportCents(UtilityCatalog.Line("power.lv_overhead")), Is.EqualTo(1_000_00.0));
            Assert.That(GroundRelay.SupportCents(UtilityCatalog.Line("power.mv_overhead")), Is.EqualTo(3_600_00.0));
            Assert.That(GroundRelay.SupportCents(UtilityCatalog.Line("power.vhv_400_overhead")), Is.EqualTo(360_000_00.0));
            Assert.That(GroundRelay.SupportCents(UtilityCatalog.Line("power.mv_cable")), Is.Zero, "a cable goes along for nothing");
            Assert.That(GroundRelay.SupportsBetween(UtilityCatalog.Line("power.mv_overhead"), 240f), Is.EqualTo(2));
            Assert.That(GroundRelay.SupportsBetween(UtilityCatalog.Line("power.mv_overhead"), 50f), Is.Zero);
        }

        [Test]
        public void ItIsRelaidOnceInOnePieceOfWork()
        {
            var work = new RelayWork();
            double paid = 0.0;
            for (int k = 0; k < 40; k++) paid += work.Move(1, 0, 3, k % 2 == 0 ? 0.05f : -0.05f, 1000.0);
            Assert.That(paid, Is.EqualTo(1000.0).Within(0.01), "two metres up and down in all: once");
            Assert.That(work.Move(1, 1, 3, -0.1f, 1000.0), Is.EqualTo(200.0).Within(0.01), "the next stretch, a fifth of the way");
            Assert.That(work.Move(1, 2, 3, 6f, 1000.0), Is.EqualTo(1000.0).Within(0.01), "however far at once");
            Assert.That(work.Move(2, 0, 1, 0f, 1000.0), Is.Zero);
            Assert.That(work.PartsOf(1, 9), Is.EqualTo(3), "counted as at first");
        }
    }
}
