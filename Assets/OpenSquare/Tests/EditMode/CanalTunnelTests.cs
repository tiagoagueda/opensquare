using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>Canal tunnels (#1679): level, between two waters, and boats that fit sail through.</summary>
    public class CanalTunnelTests
    {
        static readonly List<Vector2> Line = new List<Vector2> { new Vector2(0f, 0f), new Vector2(1000f, 0f) };

        // A hill 40 m high between two canals at height 2.
        static float Hill(float x, float z) => x > 60f && x < 940f ? 40f : 3f;

        static LineTunnelPlan Plan(int boat, bool twoWay, bool towpath) =>
            LineTunnelPlanner.Plan(CanalTunnels.Route(Line, 2f, 5f), TunnelUse.Canal, CanalTunnels.Speed * 3.6f, CanalTunnels.TunnelFrom(boat, twoWay, towpath),
                CanalTunnels.Bore(boat, twoWay, towpath), null, null, new StandInGround(), Hill, (x, z) => float.NaN);

        static WaterwayNetwork Canals(out int west, out int east)
        {
            var net = new WaterwayNetwork();
            west = net.AddNode(new Vector2(-2000f, 0f), 4f);
            int a = net.AddNode(new Vector2(-10f, 0f), 4f), b = net.AddNode(new Vector2(1010f, 0f), 4f);
            east = net.AddNode(new Vector2(3000f, 0f), 4f);
            net.AddLane(west, a, WaterwayKind.Canal, 30f, 4f, 2f);
            net.AddLane(b, east, WaterwayKind.Canal, 30f, 4f, 2f);
            return net;
        }

        [Test]
        public void ItIsLevelAndOpensAtBothEnds()
        {
            LineTunnelPlan plan = Plan(5, false, true);
            Assert.That(CanalTunnels.Refusal(plan, 1000f, false), Is.Null);
            Assert.That(plan.Pieces.Count, Is.EqualTo(1));
            Assert.That(plan.Entrances, Is.EqualTo(2));
            foreach (Vector3 p in plan.Pieces[0].Route) Assert.That(p.Y, Is.EqualTo(2f).Within(1e-3f));
            Assert.That(Plan(5, true, true).CostCents, Is.GreaterThan(plan.CostCents), "room for two boats costs more");
            Assert.That(Plan(1, false, false).CostCents, Is.LessThan(plan.CostCents), "small boats need less");
        }

        [Test]
        public void ItNeedsWaterAtOneHeightAtBothEnds()
        {
            Assert.That(CanalTunnels.Refusal(Line, 3, 2f, 2.1f), Is.Null);
            Assert.That(CanalTunnels.Refusal(Line, 3, 2f, 4f), Is.Not.Null);
            Assert.That(CanalTunnels.Refusal(Line, 3, 2f, float.NaN), Is.Not.Null);
            Assert.That(CanalTunnels.Refusal(Line, 0, 2f, 2f), Is.Not.Null);
            Assert.That(CanalTunnels.Refusal(new List<Vector2> { new Vector2(0f, 0f), new Vector2(500f, 0f), new Vector2(500f, 500f) }, 3, 2f, 2f), Is.Not.Null);
            Assert.That(CanalTunnels.Refusal(new LineTunnelPlan(), 1000f, false), Is.Not.Null, "no hill");
        }

        [Test]
        public void BoatsThatFitSailThroughAndOthersDoNot()
        {
            WaterwayNetwork net = Canals(out int west, out int east);
            BoatFit barge = BoatTypes.Get("river-barge")?.Fit ?? new BoatFit(2.8f, 9.5f, 6f, 4f);
            Assert.That(net.FindRoute(west, east, barge), Is.Null, "no way through before");
            Assert.That(CanalTunnels.Link(net, 1, Line, 5, false), Is.GreaterThanOrEqualTo(0));
            net.AddCrossing(CanalTunnels.Roof(1, Line, 5, false, net.Rules));
            Assert.That(CanalTunnels.Joined(net, 1), Is.True);
            WaterwayRoute route = net.FindRoute(west, east, barge);
            Assert.That(route, Is.Not.Null);
            Assert.That(route.Limits, Has.Some.EqualTo(CanalTunnels.Speed), "slow inside");
            Assert.That(net.FindRoute(west, east, new BoatFit(2.8f, 9.5f, 9f, 4f)), Is.Null, "too tall for the roof");
            Assert.That(net.FindRoute(west, east, new BoatFit(2.8f, 14f, 6f, 4f)), Is.Null, "too wide");
            Assert.That(net.FindRoute(west, east, new BoatFit(3.9f, 9.5f, 6f, 4f)), Is.Null, "too deep");
            net.RemoveAdded(CanalTunnels.ShippingKey(1));
            net.RemoveCrossings(CanalTunnels.ShippingKey(1));
            Assert.That(net.FindRoute(west, east, barge), Is.Null, "filled in");
        }

        [Test]
        public void ANarrowTunnelIsWorkedOneWayAndAWideOneBothWays()
        {
            var net = new WaterwayNetwork();
            var spacing = new BoatSpacingRules();
            float beam = TunnelLineProfiles.CanalBoats[5].Beam, passing = 2f * beam + 3f * spacing.SideMargin;
            Assert.That(CanalTunnels.LaneWidth(5, false, net.Rules), Is.LessThan(passing));
            Assert.That(CanalTunnels.LaneWidth(5, true, net.Rules), Is.GreaterThanOrEqualTo(passing));
        }

        [Test]
        public void ACanalDugAnewIsJoinedAgain()
        {
            WaterwayNetwork net = Canals(out int west, out int east);
            CanalTunnels.Link(net, 1, Line, 5, false);
            net.RemoveNode(1);
            Assert.That(CanalTunnels.Joined(net, 1), Is.False);
            int again = net.AddNode(new Vector2(-12f, 0f), 4f);
            net.AddLane(west, again, WaterwayKind.Canal, 30f, 4f, 2f);
            CanalTunnels.Link(net, 1, Line, 5, false);
            Assert.That(CanalTunnels.Joined(net, 1), Is.True);
            Assert.That(net.FindRoute(west, east, new BoatFit(2f, 9f, 5f, 4f)), Is.Not.Null);
        }
    }
}
