using NUnit.Framework;
using OpenSquare.Core.Services;

namespace OpenSquare.Tests
{
    /// <summary>Taking extensions away and the types that grow (#740).</summary>
    public class ServicesWave12Tests
    {
        static ServiceType Of(string key, ServiceDemand demand, int capacity) => new ServiceType
        {
            Id = key, CategoryId = "x", Capacity = capacity, Staff = 10, BuildCostCents = 1_000_000, Demand = demand,
        };

        static ServiceRegistry RegistryWith(ServiceType t)
        {
            var r = new ServiceRegistry();
            r.Register(new ServiceCategory("x", "X"));
            r.Register(t);
            return r;
        }

        [Test]
        public void CourtsCemeteriesCollegesCrematoriaAndPrisonsCanGrow()
        {
            foreach (ServiceDemand d in new[] { ServiceDemand.Cases, ServiceDemand.Graves, ServiceDemand.Students, ServiceDemand.Cremations, ServiceDemand.Inmates })
            {
                Assert.That(ServiceGrowth.CanGrow(Of("t", d, 100)), Is.True, d.ToString());
            }

            Assert.That(ServiceGrowth.CanGrow(Of("t", ServiceDemand.Waste, 100)), Is.False);
        }

        [Test]
        public void TakingAnExtensionAwayGivesHalfTheCostBack()
        {
            ServiceType t = Of("t", ServiceDemand.Cases, 100);
            Assert.That(ServiceGrowth.CostCents(t), Is.EqualTo(400_000));
            Assert.That(ServiceGrowth.RefundCents(t), Is.EqualTo(200_000));
            Assert.That(ServiceGrowth.RemovalRefusal(t, 0), Does.Contain("no extension"));
            Assert.That(ServiceGrowth.RemovalRefusal(t, 1), Is.Null);
            Assert.That(ServiceGrowth.RemovalRefusal(null, 1), Is.Not.Null);
        }

        [Test]
        public void ExtensionsStandBesideTheBuildingOnAlternateSidesWithoutOverlap()
        {
            const float w = 20f;
            float a = ServiceGrowth.WingOffsetX(w, 1), b = ServiceGrowth.WingOffsetX(w, 2), c = ServiceGrowth.WingOffsetX(w, 3);
            Assert.That(a, Is.GreaterThan(w * 0.5f), "clear of the main body");
            Assert.That(b, Is.EqualTo(-a).Within(0.001f), "the second on the other side");
            Assert.That(c, Is.GreaterThan(a + w * ServiceGrowth.WingScale - 0.01f), "the third beyond the first, not on it");
        }

        [Test]
        public void AnExtendedCourtHearsMoreCases()
        {
            ServiceType court = Of("court", ServiceDemand.Cases, 100);
            ServiceRegistry r = RegistryWith(court);
            var plain = new[] { new ServicePoint { Id = 1, TypeKey = court.Key, StaffingBp = 10_000, Open = true } };
            var grown = new[] { new ServicePoint { Id = 1, TypeKey = court.Key, StaffingBp = 10_000, Open = true, Wings = 2 } };
            Assert.That(JusticeCapacity.Of(r, plain, 1000).CourtCases, Is.EqualTo(100));
            Assert.That(JusticeCapacity.Of(r, grown, 1000).CourtCases, Is.EqualTo(200));
        }

        [Test]
        public void AnExtendedCemeteryHasMoreGraves()
        {
            ServiceType yard = Of("cemetery", ServiceDemand.Graves, 100);
            ServiceRegistry r = RegistryWith(yard);
            var ledger = new DeathcareLedger();
            ledger.SetBuildings(new[] { new ServicePoint { Id = 1, TypeKey = yard.Key, StaffingBp = 10_000, Open = true } }, r);
            Assert.That(ledger.GravesLeft(), Is.EqualTo(100));
            ledger.SetBuildings(new[] { new ServicePoint { Id = 1, TypeKey = yard.Key, StaffingBp = 10_000, Open = true, Wings = 3 } }, r);
            Assert.That(ledger.GravesLeft(), Is.EqualTo(250));
        }
    }
}
