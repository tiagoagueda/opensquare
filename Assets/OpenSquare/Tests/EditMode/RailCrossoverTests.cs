using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Crossovers as two switches and a diagonal (#1116, #1147): the lane network lays a lane rule from one
    /// track to the one beside it as an S through a facing switch and a trailing one, each drawn and
    /// taken at its diverging speed, and the junction gives it room.
    /// </summary>
    public class RailCrossoverTests
    {
        static string ThreeTrack => RailPresets.DefaultId(RailKind.Commuter, 3, Electrification.Overhead, RailRules.Current);

        /// <summary>A straight line west to east through node 0: segment 0 from the node west, segment 1 from it east, each cut back <paramref name="trim"/> metres at the node.</summary>
        static NetworkInput Line(string preset, float trim, List<LaneRule> rules = null)
        {
            var input = new NetworkInput();
            input.Nodes.Add(new NetworkInput.Node { Position = float3.zero, Junction = rules == null ? null : new JunctionInput { LaneRules = rules } });
            input.Nodes.Add(new NetworkInput.Node { Position = new float3(-600f, 0f, 0f) });
            input.Nodes.Add(new NetworkInput.Node { Position = new float3(600f, 0f, 0f) });
            for (int i = 0; i < 2; i++)
            {
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = 0, End = i + 1, Curve = Bezier3.Line(float3.zero, input.Nodes[i + 1].Position), Section = RoadPresets.Get(preset),
                });
            }

            input.ShapeJunctions();
            foreach (NetworkInput.Segment s in input.Segments) s.StartTrim = math.max(s.StartTrim, trim);
            return input;
        }

        /// <summary>The nearest pair of tracks, arriving from the west (segment 0, read End to Start) and leaving east (segment 1), a train may step across: a lane rule for it and its step.</summary>
        static (LaneRule rule, float step) Diagonal(CrossSection section)
        {
            (LaneRule rule, float step) best = (default, float.MaxValue);
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                // Arriving from the west on segment 0, which starts at the node: its lanes running End to Start.
                if (section.Lanes[i].Type != LaneType.Rail || section.Lanes[i].Direction == LaneDirection.Forward) continue;
                for (int j = 0; j < section.Lanes.Count; j++)
                {
                    if (section.Lanes[j].Type != LaneType.Rail || section.Lanes[j].Direction == LaneDirection.Backward) continue;
                    float step = LaneNetworkBuilder.TrackStep(section, i, false, section, j, true);
                    if (step > 0.5f && step < best.step) best = (LaneRule.Connect(0, i, 1, j), step);
                }
            }

            return best;
        }

        [Test]
        public void ACrossoverIsLaidAsTwoSwitchesAndADiagonal()
        {
            CrossSection section = RoadPresets.Get(ThreeTrack);
            Assume.That(section, Is.Not.Null);
            (LaneRule rule, float step) = Diagonal(section);
            Assume.That(step, Is.LessThan(10f), "a reversible middle track a train may step onto");

            byte size = RailSwitches.ForLine(RailKind.Commuter, section.SpeedLimit);
            float room = RailSwitches.CrossoverLength(step, RailSwitches.Of(size).Value.Radius) * 0.5f;
            LaneNetwork n = LaneNetworkBuilder.Build(Line(ThreeTrack, room, new List<LaneRule> { rule }));
            int diagonal = -1;
            for (int t = 0; t < n.Turns.Length; t++)
            {
                NetLane from = n.Lanes[n.Turns[t].From], to = n.Lanes[n.Turns[t].To];
                if (from.Segment == 0 && from.Index == rule.FromLane && to.Segment == 1 && to.Index == rule.ToLane) diagonal = t;
            }

            Assert.That(diagonal, Is.GreaterThanOrEqualTo(0), "the diagonal is laid");
            NetTurn d = n.Turns[diagonal];
            Assert.That(d.Diverging, Is.True, "an S off one track onto the other takes the diverging road, though it ends heading as it began");
            Assert.That(d.SwitchSize, Is.EqualTo(size), "with room for it, the line's own switch");
            Assert.That(d.SpeedLimit, Is.LessThanOrEqualTo(RailSwitches.DivergingSpeed(size, RailKind.Commuter) + 0.01f));

            List<TrackSwitch> switches = TrackSwitches.Find(n).Where(s => s.Diverging == diagonal).ToList();
            Assert.That(switches.Count(s => s.Facing), Is.EqualTo(1), "a facing switch where it leaves the first track");
            Assert.That(switches.Count(s => !s.Facing), Is.EqualTo(1), "a trailing switch where it joins the second");
            foreach (TrackSwitch s in switches)
            {
                Assert.That(n.Turns[s.Straight].Diverging, Is.False, "beside the straight road of its track");
                List<System.Numerics.Vector3> straight = TrackSwitches.Road(n, s.Straight, s.Facing), diverging = TrackSwitches.Road(n, s.Diverging, s.Facing);
                Assert.That(SwitchParts.Of(s.Size, n.Lanes[d.From].GaugeMm, straight, diverging), Is.Not.Empty, "drawn: blades, frog, check rails");
            }

            // The trains running straight on keep the line's speed.
            Assert.That(n.Turns.Where(t => t.Junction == 0 && !t.Diverging && n.Lanes[t.From].Type == LaneType.Rail).All(t => t.SpeedLimit >= section.SpeedLimit - 0.01f), Is.True);
        }

        [Test]
        public void ACrossoverSqueezedIntoAShortJunctionGetsAShorterSwitch()
        {
            CrossSection section = RoadPresets.Get(ThreeTrack);
            Assume.That(section, Is.Not.Null);
            (LaneRule rule, float step) = Diagonal(section);
            Assume.That(step, Is.LessThan(10f));
            LaneNetwork n = LaneNetworkBuilder.Build(Line(ThreeTrack, 6f, new List<LaneRule> { rule }));
            NetTurn d = n.Turns.First(t => n.Lanes[t.From].Segment == 0 && n.Lanes[t.From].Index == rule.FromLane && n.Lanes[t.To].Segment == 1 && n.Lanes[t.To].Index == rule.ToLane);
            Assert.That(d.Diverging, Is.True);
            Assert.That(d.SwitchSize, Is.LessThan(RailSwitches.ForLine(RailKind.Commuter, section.SpeedLimit)), "no room for the line's own");
        }

        [Test]
        public void ACrossoverNeedsRoomAlongTheLine()
        {
            Assert.That(RailSwitches.CrossoverLength(4.5f, 190f), Is.EqualTo(71.6f).Within(0.5f), "a 1:9 between tracks 4.5 m apart");
            Assert.That(RailSwitches.CrossoverLength(4.5f, 500f), Is.EqualTo(116.2f).Within(0.5f), "a 1:12");
            Assert.That(RailSwitches.CrossoverLength(0f, 500f), Is.Zero);

            // A step across tracks, told the same whichever way each segment runs.
            CrossSection section = RoadPresets.Get(ThreeTrack);
            Assume.That(section, Is.Not.Null);
            int[] rails = Enumerable.Range(0, section.Lanes.Count).Where(i => section.Lanes[i].Type == LaneType.Rail).ToArray();
            Assert.That(LaneNetworkBuilder.TrackStep(section, rails[0], true, section, rails[0], true), Is.EqualTo(0f).Within(0.01f), "straight on");
            Assert.That(LaneNetworkBuilder.TrackStep(section, rails[0], false, section, rails[rails.Length - 1], true), Is.EqualTo(0f).Within(0.01f), "straight on, the first segment read the other way");
            Assert.That(LaneNetworkBuilder.TrackStep(section, rails[0], true, section, rails[1], true), Is.GreaterThan(3f), "to the next track");

            // The junction's arms are cut back for it, up to their share.
            static IntersectionGeometry.Arm Arm(float degrees, float length, float room) => new IntersectionGeometry.Arm
            {
                Centre = Enumerable.Range(0, (int)(length / 2f) + 1)
                    .Select(i => new float2(math.cos(math.radians(degrees)), math.sin(math.radians(degrees))) * (i * 2f)).ToArray(),
                LeftHalfWidth = 7f,
                RightHalfWidth = 7f,
                TrackRadius = 400f,
                CrossoverRoom = room,
            };

            var trims = new float[2];
            TrackJunctionRoom.Raise(new List<IntersectionGeometry.Arm> { Arm(180f, 400f, 58f), Arm(0f, 400f, 58f) }, trims);
            Assert.That(trims, Is.All.EqualTo(58f).Within(0.01f));
            trims = new float[2];
            TrackJunctionRoom.Raise(new List<IntersectionGeometry.Arm> { Arm(180f, 400f, 58f), Arm(0f, 60f, 58f) }, trims);
            Assert.That(trims[1], Is.LessThanOrEqualTo(60f * IntersectionGeometry.MaxTrimShare + 0.01f), "no more than an arm's share");
        }
    }
}
