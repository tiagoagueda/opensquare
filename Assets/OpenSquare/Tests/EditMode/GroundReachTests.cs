using System.Collections.Generic;
using System.IO;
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
            city.Damage(OnRoad(0f, 0.25f, 500), 1);
            long first = city.Record(DamageTarget.Road, 7).CostLeftCents;
            city.Damage(OnRoad(0.25f, 1f, 500), 1);
            DamageRecord r = city.Record(DamageTarget.Road, 7);
            Assert.That(r.Size, Is.EqualTo(400f));
            Assert.That(r.CostLeftCents, Is.GreaterThan(first * 4));
        }

        /// <summary>A blow on part of a road of 400 m worth 400,000 euros.</summary>
        static DamageHit OnRoad(float from, float to, int severity)
        {
            var reached = new LengthSpans();
            reached.Add(from, to);
            return new DamageHit
            {
                Target = DamageTarget.Road, Id = 7, SeverityPermille = severity, Cause = DisasterHazard.Ground, Size = 400f, ValueCents = 400_000_00, CityPays = true, Reached = reached,
            };
        }

        [Test]
        public void TheSpansOfABridgeTakeTheirShareOfTheDaysOfAllOfIt()
        {
            DamageHit hit = OnRoad(0f, 0.25f, 1000);
            hit.RebuildDays = 2000;
            var city = new CityDamage();
            city.RaiseTo(hit, 1);
            Assert.That(city.Record(DamageTarget.Road, 7).WorkDays, Is.EqualTo(500));
            hit = OnRoad(0.5f, 1f, 1000);
            hit.RebuildDays = 2000;
            city.RaiseTo(hit, 2);
            Assert.That(city.Record(DamageTarget.Road, 7).WorkDays, Is.EqualTo(1500));
        }

        [Test]
        public void ARoadBuriedBitByBitIsChargedForEveryBitOnce()
        {
            var city = new CityDamage();
            Assert.That(city.RaiseTo(OnRoad(0f, 0.25f, 1000), 1).Worse, Is.True);
            DamageRecord r = city.Record(DamageTarget.Road, 7);
            Assert.That(r.ValueCents, Is.EqualTo(100_000_00));
            long quarter = r.CostLeftCents;

            // Lava comes on the next day: ruined already, but not there.
            DamageOutcome on = city.RaiseTo(OnRoad(0.25f, 0.5f, 1000), 2);
            Assert.That(on.Worse, Is.True);
            Assert.That(on.AddedCostCents, Is.EqualTo(quarter).Within(1));
            Assert.That(r.Size, Is.EqualTo(200f));
            Assert.That(city.RaiseTo(OnRoad(0.75f, 1f, 1000), 3).Worse, Is.True, "nor at the far end");
            Assert.That(r.Reached.Count, Is.EqualTo(2));
            Assert.That(r.ValueCents, Is.EqualTo(300_000_00));

            // What was hit is not charged again, and a touch too weak to damage reaches nothing.
            long cost = r.CostLeftCents;
            Assert.That(city.RaiseTo(OnRoad(0.1f, 0.4f, 1000), 4).Worse, Is.False);
            Assert.That(city.RaiseTo(OnRoad(0.5f, 0.75f, DamageRules.DamagedFrom - 1), 4).Worse, Is.False);
            Assert.That(r.CostLeftCents, Is.EqualTo(cost));
            Assert.That(city.EventOfDisaster(0)?.PublicLossCents ?? city.LossTotalCents, Is.EqualTo(cost));

            // A loaded city knows where it was hit.
            byte[] Bytes(CityDamage c)
            {
                using var s = new MemoryStream();
                using (var w = new BinaryWriter(s)) c.Write(w);
                return s.ToArray();
            }

            byte[] saved = Bytes(city);
            var loaded = new CityDamage();
            using (var i = new BinaryReader(new MemoryStream(saved))) loaded.Read(i, CityDamage.SaveVersion);
            Assert.That(Bytes(loaded), Is.EqualTo(saved));
            Assert.That(loaded.RaiseTo(OnRoad(0f, 0.25f, 1000), 5).Worse, Is.False);
            Assert.That(loaded.RaiseTo(OnRoad(0.5f, 0.75f, 1000), 5).Worse, Is.True);
            Assert.That(loaded.Record(DamageTarget.Road, 7).Size, Is.EqualTo(400f));
        }

        [Test]
        public void StretchesThatMeetAreOne()
        {
            var spans = new LengthSpans();
            spans.Add(0.5f, 0.75f);
            spans.Add(0f, 0.25f);
            Assert.That((spans.Count, spans.Covered), Is.EqualTo((2, 0.5f)));
            spans.Add(0.25f, 0.5f);
            Assert.That((spans.Count, spans.Covered), Is.EqualTo((1, 0.75f)));
            spans.Add(-1f, 2f);
            Assert.That((spans.Count, spans.Covered), Is.EqualTo((1, 1f)));
            Assert.That(spans.Covers(LengthSpans.Whole()), Is.True);
            Assert.That(new LengthSpans().Covers(spans), Is.False);
        }

        [Test]
        public void OnlyWhereTheGroundMovedIsARoadRebuilt()
        {
            var points = new List<GroundPoint>();
            for (int k = 0; k <= 20; k++) points.Add(GroundPoint.OnGround(k >= 18 ? -4f : 0f));
            LengthSpans broken = GroundReach.Broken(points);
            Assert.That(broken.Count, Is.EqualTo(1));
            Assert.That(broken.Covered, Is.EqualTo(0.15f).Within(1e-5f), "the last two steps and the one that joins them");
            for (int k = 0; k <= 20; k++) points[k] = GroundPoint.OnGround(-4f);
            Assert.That(GroundReach.Broken(points).Covered, Is.EqualTo(1f));
            for (int k = 0; k <= 20; k++) points[k] = GroundPoint.OnGround(0f);
            Assert.That(GroundReach.Broken(points), Is.Null);
        }

        [Test]
        public void OfABridgeTheSpansAtTheLostSupportAreRebuilt()
        {
            // A support at each fourth point; the second one, at 4, sinks.
            var points = new List<GroundPoint>();
            for (int k = 0; k <= 16; k++) points.Add(GroundPoint.OnDeck(k == 4 ? -2f : 0f, 12f, k % 4 == 0));
            LengthSpans broken = GroundReach.Broken(points);
            Assert.That(broken.Count, Is.EqualTo(1));
            Assert.That(broken.Covered, Is.EqualTo(0.5f).Within(1e-5f), "both spans it carried");
        }
    }
}
