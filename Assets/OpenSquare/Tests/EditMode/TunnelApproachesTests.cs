using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Ordinary junctions inside road tunnels (#1679): crossings, turn pockets, the solid line between lanes, and the speed on the way in.</summary>
    public class TunnelApproachesTests
    {
        /// <summary>Roads of one kind from the origin out along the axes, each 400 m, or 100 m and then 400 m more with a node between.</summary>
        static NetworkInput Junction(string preset, bool tunnel, int roads = 3, bool cut = false, float kmh = 0f)
        {
            var input = new NetworkInput();
            input.Nodes.Add(new NetworkInput.Node { Position = float3.zero });
            var ways = new[] { new float3(-1f, 0f, 0f), new float3(1f, 0f, 0f), new float3(0f, 0f, -1f), new float3(0f, 0f, 1f) };
            ulong key = 1;
            for (int i = 0; i < roads; i++)
            {
                int from = 0;
                foreach (float at in cut ? new[] { 100f, 500f } : new[] { 400f })
                {
                    input.Nodes.Add(new NetworkInput.Node { Position = ways[i] * at });
                    CrossSection section = RoadPresets.Get(preset).Clone();
                    if (kmh > 0f) section.SpeedLimit = kmh / 3.6f;
                    int to = input.Nodes.Count - 1;
                    input.Segments.Add(new NetworkInput.Segment
                    {
                        Key = key++, Start = from, End = to, Curve = Bezier3.Line(input.Nodes[from].Position, input.Nodes[to].Position), Section = section, Tunnel = tunnel,
                    });
                    from = to;
                }
            }

            input.ShapeJunctions();
            return input;
        }

        static List<NetTurn> Crossings(LaneNetwork n) => n.Turns.Where(t => t.Junction == 0 && t.Type.IsCrossing()).ToList();

        [Test]
        public void ARoadTunnelWithoutPavementsHasNoCrossings()
        {
            NetworkInput input = Junction(RoadPresets.LocalStreet, tunnel: true);
            foreach (NetworkInput.Segment s in input.Segments) s.Section.Lanes.RemoveAll(l => l.Type.IsWalkable());
            LaneNetwork n = LaneNetworkBuilder.Build(input);
            Assert.That(n.Turns.Any(t => t.Type.IsCrossing()), Is.False);
        }

        [Test]
        public void WithPavementsButNoLightsPeopleCrossWithoutAZebra()
        {
            LaneNetwork open = LaneNetworkBuilder.Build(Junction(RoadPresets.LocalStreet, tunnel: false));
            LaneNetwork below = LaneNetworkBuilder.Build(Junction(RoadPresets.LocalStreet, tunnel: true));
            Assume.That(Crossings(open).Any(t => t.Type == TurnType.Crosswalk), Is.True);
            Assert.That(Crossings(below).Count, Is.EqualTo(Crossings(open).Count), "still a way over");
            Assert.That(Crossings(below).All(t => t.Type == TurnType.UnmarkedCrossing), Is.True);
        }

        [Test]
        public void ACrossingThePlayerMarksOrThatHasLightsStaysPainted()
        {
            NetworkInput input = Junction(RoadPresets.LocalStreet, tunnel: true);
            input.Nodes[0].Junction = new JunctionInput { Settings = new JunctionSettings { Override = true, Control = Core.Roads.Lanes.IntersectionControl.Signal } };
            LaneNetwork n = LaneNetworkBuilder.Build(input);
            Assert.That(n.Junctions[0].Control, Is.EqualTo(Core.Roads.Lanes.IntersectionControl.Signal), "lights work below ground");
            Assert.That(n.Junctions[0].StageCount, Is.GreaterThan(1), "with their stages");
            Assert.That(Crossings(n), Is.Not.Empty);
            Assert.That(Crossings(n).All(t => t.Type == TurnType.Crosswalk), Is.True);
        }

        [Test]
        public void NoTurnPocketIsCutIntoTheGroundBetweenTheBores()
        {
            LaneNetwork open = LaneNetworkBuilder.Build(Junction(RoadPresets.Avenue, tunnel: false, roads: 4));
            LaneNetwork below = LaneNetworkBuilder.Build(Junction(RoadPresets.Avenue, tunnel: true, roads: 4));
            Assume.That(open.Lanes.Any(l => l.Pocket), Is.True, "an avenue's median has room for one");
            Assert.That(below.Lanes.Any(l => l.Pocket), Is.False);
        }

        [Test]
        public void TheSolidLineBreaksBeforeAJunctionAndNowhereElse()
        {
            LaneNetwork n = LaneNetworkBuilder.Build(Junction(RoadPresets.Avenue, tunnel: true, cut: true));
            TrafficNetworkAdapter.Result r = TrafficNetworkAdapter.Build(n);
            int towards = 0, away = 0;
            for (int i = 0; i < n.Lanes.Length; i++)
            {
                if (n.Lanes[i].Type != LaneType.Driving || r.TrafficLane[i] < 0) continue;
                Lane lane = r.Network.Lanes[r.TrafficLane[i]];
                if (n.Lanes[i].ToJunction == 0)
                {
                    towards++;
                    Assert.That(lane.NoLaneChange, Is.False, "drivers reach the lane of their turn");
                }
                else
                {
                    away++;
                    Assert.That(lane.NoLaneChange, Is.True, "a solid line everywhere else");
                }
            }

            Assert.That(towards, Is.GreaterThanOrEqualTo(6));
            Assert.That(away, Is.GreaterThan(towards));

            // On a long lane it is broken only near the end.
            n = LaneNetworkBuilder.Build(Junction(RoadPresets.Avenue, tunnel: true));
            r = TrafficNetworkAdapter.Build(n);
            Lane last = r.Network.Lanes[r.TrafficLane[System.Array.FindIndex(n.Lanes, l => l.Type == LaneType.Driving && l.ToJunction == 0)]];
            int beside = last.LeftLane >= 0 ? last.LeftLane : last.RightLane;
            Assert.That(beside, Is.GreaterThanOrEqualTo(0));
            Assert.That(r.Network.MayChange(last.Id, beside, TravelMode.Car), Is.True);
            Assert.That(r.Network.ChangeOpenAt(last.Id, beside, 10f), Is.False, "solid far from the junction");
            Assert.That(r.Network.ChangeOpenAt(last.Id, beside, last.Length - 50f), Is.True);
        }

        [Test]
        public void TrafficSlowsWhereItMayHaveToStop()
        {
            NetworkInput input = Junction(RoadPresets.Avenue, tunnel: true, cut: true, kmh: 80f);
            input.Nodes[0].Junction = new JunctionInput { Settings = new JunctionSettings { Override = true, Control = Core.Roads.Lanes.IntersectionControl.Signal } };
            LaneNetwork n = LaneNetworkBuilder.Build(input);
            TrafficNetworkAdapter.Result r = TrafficNetworkAdapter.Build(n);
            int near = System.Array.FindIndex(n.Lanes, l => l.Type == LaneType.Driving && l.ToJunction == 0);
            Lane last = r.Network.Lanes[r.TrafficLane[near]];
            Assert.That(last.Curves, Is.Not.Null);
            Assert.That(last.Curves.Any(c => c.From <= 0.01f && math.abs(c.Speed - TunnelApproaches.SlowSpeed) < 0.01f), Is.True, "the whole short piece before the lights");

            // The 150 m reach back into the piece before it.
            Dictionary<int, float> slow = TunnelApproaches.SlowLanes(n);
            Assert.That(slow.Any(s => n.Lanes[s.Key].ToJunction != 0 && s.Value > 10f && s.Value < TunnelApproaches.SlowMetres), Is.True);
            Assert.That(slow.Keys.All(k => n.Lanes[k].Type == LaneType.Driving || n.Lanes[k].Type == LaneType.Bus), Is.True);

            Assert.That(TunnelApproaches.SlowLanes(LaneNetworkBuilder.Build(Junction(RoadPresets.Avenue, tunnel: false))), Is.Empty, "only below ground");
            Assert.That(TunnelApproaches.SlowLanes(LaneNetworkBuilder.Build(Junction(RoadPresets.Avenue, tunnel: true, roads: 2))), Is.Empty, "not where the road only goes on");
        }
    }
}
