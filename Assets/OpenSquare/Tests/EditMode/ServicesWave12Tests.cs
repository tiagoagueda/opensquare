using NUnit.Framework;
using OpenSquare.Core.Services;
using OpenSquare.Core.Zoning;
using OpenSquare.Presentation.Tools;
using Unity.Mathematics;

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

        [Test]
        public void ExtensionsClearTheBuildingAndEachOtherAtEveryHeading()
        {
            float3 size = new float3(20f, 10f, 14f);
            var at = new float2(100f, 50f);
            foreach (float yaw in new[] { 0f, 30f, 90f, 135f, 270f })
            {
                double a = yaw * System.Math.PI / 180.0;
                var body = new Rect2(at, new float2((float)System.Math.Sin(a), (float)System.Math.Cos(a)), new float2(size.x, size.z) * 0.5f);
                Rect2 w1 = ServiceGrowth.WingFootprint(size, at, yaw, 1), w2 = ServiceGrowth.WingFootprint(size, at, yaw, 2), w3 = ServiceGrowth.WingFootprint(size, at, yaw, 3);
                Assert.That(Rect2.Overlap(w1, body), Is.False, "wing 1 clear of the body at " + yaw);
                Assert.That(Rect2.Overlap(w2, body), Is.False, "wing 2 clear of the body at " + yaw);
                Assert.That(Rect2.Overlap(w3, body), Is.False, "wing 3 clear of the body at " + yaw);
                Assert.That(Rect2.Overlap(w1, w3), Is.False, "wing 3 clear of wing 1 at " + yaw);
                Assert.That(Rect2.Overlap(w1, w2), Is.False, "the wings on two sides are clear at " + yaw);
            }
        }

        [Test]
        public void AnExtensionOverlapsWhatStandsWhereItWouldGo()
        {
            float3 size = new float3(20f, 10f, 14f);
            var at = new float2(0f, 0f);
            Rect2 wing = ServiceGrowth.WingFootprint(size, at, 0f, 1);
            Assert.That(wing.Centre.x, Is.GreaterThan(10f), "beside the building, at heading 0 on its right (east)");
            var neighbour = new Rect2(wing.Centre, new float2(0f, 1f), new float2(4f, 4f));
            Assert.That(Rect2.Overlap(wing, neighbour), Is.True, "a building on the spot is in the way");
            var far = new Rect2(wing.Centre + new float2(0f, 40f), new float2(0f, 1f), new float2(4f, 4f));
            Assert.That(Rect2.Overlap(wing, far), Is.False, "one further off is not");
            Assert.That(wing.HalfSize.x, Is.EqualTo(size.x * 0.5f * ServiceGrowth.WingScale).Within(0.001f));
        }

        [Test]
        public void ASizeLessModelStandsInAsTheToolDoes()
        {
            Assert.That(ServiceGrowth.StandInSize, Is.EqualTo(ServicePlacement.StandInSize));
            Assert.That(ServiceGrowth.SizeOf(0, 0, 0), Is.EqualTo(new float3(ServicePlacement.StandInSize, 8f, ServicePlacement.StandInSize)));
            Assert.That(ServiceGrowth.SizeOf(30, 1, 12), Is.EqualTo(new float3(30f, 3f, 12f)));
        }
    }
}
