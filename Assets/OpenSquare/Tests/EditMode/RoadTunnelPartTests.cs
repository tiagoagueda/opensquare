using NUnit.Framework;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Underground;

namespace OpenSquare.Tests
{
    /// <summary>A tunnelled segment that is cut keeps its figures and its entrances (#1679).</summary>
    public sealed class RoadTunnelPartTests
    {
        [Test]
        public void PartsAddUpAndKeepOnlyTheirOwnEntrance()
        {
            var whole = new RoadTunnel
            {
                UpkeepPerYearCents = 100_001, EquipmentCents = 777_777, PortalsCents = 33_333, LoadKw = 90f,
                PortalStart = TunnelPortalKind.Hood, HoodStart = 40f, PortalEnd = TunnelPortalKind.Sloped, HoodEnd = 0f,
            };
            RoadTunnel a = whole.Part(0.0, 1.0 / 3.0), b = whole.Part(1.0 / 3.0, 0.7), c = whole.Part(0.7, 1.0);
            Assert.That(a.UpkeepPerYearCents + b.UpkeepPerYearCents + c.UpkeepPerYearCents, Is.EqualTo(whole.UpkeepPerYearCents));
            Assert.That(a.EquipmentCents + b.EquipmentCents + c.EquipmentCents, Is.EqualTo(whole.EquipmentCents));
            Assert.That(a.PortalsCents + b.PortalsCents + c.PortalsCents, Is.EqualTo(whole.PortalsCents));
            Assert.That(a.LoadKw + b.LoadKw + c.LoadKw, Is.EqualTo(90f).Within(0.01f));
            Assert.That((a.PortalStart, a.HoodStart, a.PortalEnd), Is.EqualTo((TunnelPortalKind.Hood, 40f, TunnelPortalKind.Auto)));
            Assert.That((b.PortalStart, b.HoodStart, b.PortalEnd), Is.EqualTo((TunnelPortalKind.Auto, 0f, TunnelPortalKind.Auto)));
            Assert.That((c.PortalStart, c.PortalEnd), Is.EqualTo((TunnelPortalKind.Auto, TunnelPortalKind.Sloped)));
        }

        [Test]
        public void ACopyOfTheRulesHasItsOwnUses()
        {
            var rules = new TunnelRules();
            TunnelRules copy = rules.Clone();
            copy.For(TunnelUse.Metro).ExitSpacing = 123f;
            Assert.That(rules.For(TunnelUse.Metro).ExitSpacing, Is.EqualTo(600f));
        }
    }
}
