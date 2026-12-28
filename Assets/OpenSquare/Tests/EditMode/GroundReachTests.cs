using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Disasters;

namespace OpenSquare.Tests
{
    /// <summary>What a change of the surface reaches (#1818): tunnels, pipes, bridges, and long roads hit at one end.</summary>
    public class GroundReachTests
    {
        static List<GroundPoint> Tunnel(float cover, float change) => new List<GroundPoint>
        {
            GroundPoint.InTunnel(change, cover), GroundPoint.InTunnel(change, cover), GroundPoint.InTunnel(change, cover),
        };

        static GroundOutcome Of(List<GroundPoint> points) => GroundMoveRules.Decide(GroundThing.Road, GroundReach.Move(points));

        [Test]
        public void LavaOverADeepTunnelLeavesItInPlace()
        {
            GroundMove move = GroundReach.Move(Tunnel(20f, 15f));
            Assert.That(move.Mean, Is.Zero, "not lifted by the lava's depth");
            Assert.That(Of(Tunnel(20f, 15f)), Is.EqualTo(GroundOutcome.Stays));
        }

        [Test]
        public void ACraterBreaksOnlyTheTunnelItComesDownTo()
        {
            Assert.That(Of(Tunnel(20f, -10f)), Is.EqualTo(GroundOutcome.Stays), "ten metres of ground are left over the roof");
            Assert.That(Of(Tunnel(20f, -17f)), Is.EqualTo(GroundOutcome.Wrecked), "three are not enough");
            Assert.That(Of(Tunnel(20f, -30f)), Is.EqualTo(GroundOutcome.Wrecked), "the floor is below it");
        }

        [Test]
        public void ASlideAtATunnelMouthWrecksIt()
        {
            var mouth = new List<GroundPoint> { GroundPoint.OnGround(3f), GroundPoint.InTunnel(3f, 1f), GroundPoint.InTunnel(3f, 12f) };
            Assert.That(Of(mouth), Is.EqualTo(GroundOutcome.Wrecked));
            Assert.That(GroundReach.Held(mouth[2]), Is.True, "the far end keeps its height");
            Assert.That(GroundReach.Held(mouth[1]), Is.False);
            Assert.That(Of(Tunnel(2f, 3f)), Is.EqualTo(GroundOutcome.Wrecked), "a tunnel just under the street goes as the street does");
        }

        [Test]
        public void ABridgeIsJudgedByItsSupports()
        {
            List<GroundPoint> Bridge(float atSupport, float under) => new List<GroundPoint>
            {
                GroundPoint.OnDeck(atSupport, 12f, true), GroundPoint.OnDeck(under, 12f, false), GroundPoint.OnDeck(0f, 12f, true),
            };
            Assert.That(Of(Bridge(0f, -8f)), Is.EqualTo(GroundOutcome.Stays), "the valley under the span washed out");
            Assert.That(Of(Bridge(0f, 6f)), Is.EqualTo(GroundOutcome.Stays), "debris under the deck");
            Assert.That(Of(Bridge(0f, 13f)), Is.EqualTo(GroundOutcome.Wrecked), "debris up to the deck");
            Assert.That(Of(Bridge(-1f, 0f)), Is.EqualTo(GroundOutcome.Wrecked), "a support sank");
            Assert.That(GroundReach.Move(Bridge(-0.3f, 6f)).Mean, Is.Zero, "the deck keeps its height");
        }

        [Test]
        public void OnTheGroundARoadMovesAsBefore()
        {
            var road = new List<GroundPoint> { GroundPoint.OnGround(0.4f), GroundPoint.OnGround(0.4f), GroundPoint.OnGround(0.4f) };
            Assert.That(GroundReach.Move(road).Mean, Is.EqualTo(0.4f).Within(1e-6f));
            Assert.That(Of(road), Is.EqualTo(GroundOutcome.Reseated));
        }

        [Test]
        public void APipeBreaksOnlyWhenDugUp()
        {
            Assert.That(GroundReach.CutsTrench(5f, 1.5f), Is.False, "five metres of debris lie over it");
            Assert.That(GroundReach.CutsTrench(-1f, 1.5f), Is.False);
            Assert.That(GroundReach.CutsTrench(-2f, 1.5f), Is.True);
            Assert.That(GroundReach.CutsTrench(-2f, 0f), Is.False, "an overhead line has no trench: its poles tell");
        }

        [Test]
        public void ALongRoadIsHitAtItsEnd()
        {
            LengthHit hit = LengthHit.Along(1000f, t => t >= 0.9f ? 800 : 0);
            Assert.That(hit.Strongest, Is.EqualTo(800), "though nothing reaches its middle");
            Assert.That(hit.At, Is.GreaterThanOrEqualTo(0.9f));
            Assert.That(hit.Share, Is.EqualTo(0.1f).Within(0.021f), "and only that end is charged");
            Assert.That(LengthHit.Along(1000f, t => 0).None, Is.True);
        }

        [Test]
        public void AWholeHitIsChargedWholeAndAtItsMiddle()
        {
            foreach (float length in new[] { 5f, 90f, 1000f })
            {
                LengthHit hit = LengthHit.Along(length, t => 500);
                Assert.That(hit.Share, Is.EqualTo(1f));
                Assert.That(hit.At, Is.EqualTo(0.5f).Within(1e-6f));
            }
        }

        [Test]
        public void OnlyTheLengthDamagedCounts()
        {
            LengthHit hit = LengthHit.Along(200f, t => t < 0.45f ? 10 : 600, 50);
            Assert.That(hit.Share, Is.EqualTo(0.6f).Within(1e-6f), "a touch too weak to damage is not charged");
            Assert.That(LengthHit.Along(200f, t => t > 0.99f ? 10 : 0, 50).Share, Is.EqualTo(0.1f).Within(1e-6f), "at least one step");
        }

        [Test]
        public void TheOtherEndHitLaterIsChargedToo()
        {
            var city = new CityDamage();
            DamageHit Hit(float size, int severity) => new DamageHit
            {
                Target = DamageTarget.Road, Id = 7, SeverityPermille = severity, Cause = DisasterHazard.Impact, Size = size, ValueCents = (long)size * 1_000_00, CityPays = true,
            };
            city.Damage(Hit(100f, 500), 1);
            long first = city.Record(DamageTarget.Road, 7).CostLeftCents;
            city.Damage(Hit(400f, 500), 1);
            DamageRecord r = city.Record(DamageTarget.Road, 7);
            Assert.That(r.Size, Is.EqualTo(400f));
            Assert.That(r.CostLeftCents, Is.GreaterThan(first * 4));
        }
    }
}
