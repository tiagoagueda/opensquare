using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;
using RoadControl = OpenSquare.Core.Roads.Lanes.IntersectionControl;

namespace OpenSquare.Tests
{
    /// <summary>Where the stop and give-way lines lie, for the paint and the traffic alike (issue #1625).</summary>
    public class ApproachLinesTests
    {
        /// <summary>Four streets of <paramref name="preset"/> from the origin, <paramref name="length"/> metres long: east, north, west, south.</summary>
        static NetworkInput Crossroads(RoadControl control, ArmSettings arm = default, string preset = RoadPresets.LocalStreet, float length = 100f)
        {
            var input = new NetworkInput();
            input.Nodes.Add(new NetworkInput.Node { Position = float3.zero, Junction = new JunctionInput { Settings = JunctionSettings.Of(control) } });
            float3[] ends = { new float3(length, 0, 0), new float3(0, 0, length), new float3(-length, 0, 0), new float3(0, 0, -length) };
            for (int i = 0; i < ends.Length; i++)
            {
                input.Nodes.Add(new NetworkInput.Node { Position = ends[i] });
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = 0, End = i + 1, Curve = Bezier3.Line(float3.zero, ends[i]), Section = RoadPresets.Get(preset),
                });
                input.Nodes[0].Junction.Arms[i] = arm;
            }

            input.ShapeJunctions();
            return input;
        }

        static readonly ArmSettings NoCrossing = new ArmSettings { Crossing = CrossingRule.None };

        static ApproachLaneLine[] LinesOf(LaneNetwork net, RoadMarkingStyle style = null)
        {
            var lines = new ApproachLines();
            lines.Read(net, 0, style ?? RoadMarkingStyles.Vienna);
            return lines.Lanes.ToArray();
        }

        static float[] StopBacks(LaneNetwork net, RoadMarkingStyle style = null)
        {
            TrafficNetworkAdapter.Result built = TrafficNetworkAdapter.Build(net, style: style ?? RoadMarkingStyles.Vienna);
            return LinesOf(net, style).Select(l => built.Network.Lanes[built.TrafficLane[l.Lane]].StopBack).ToArray();
        }

        [Test]
        public void TrafficStopsAtTheNearEdgeOfThePaint()
        {
            // The line's middle 0.6 m from the lane's end without a crossing, the paint 0.5 m wide.
            LaneNetwork net = LaneNetworkBuilder.Build(Crossroads(RoadControl.Signal, NoCrossing));
            ApproachLaneLine[] lines = LinesOf(net);
            Assert.That(lines, Has.Length.EqualTo(4));
            Assert.That(lines.All(l => l.Line == ApproachLine.Stop), Is.True);
            foreach (ApproachLaneLine l in lines)
            {
                Assert.That(l.Back, Is.EqualTo(0.6f).Within(1e-4f));
                Assert.That(l.StopBack, Is.EqualTo(0.85f).Within(1e-4f));
            }

            foreach (float back in StopBacks(net)) Assert.That(back, Is.EqualTo(0.85f).Within(1e-4f));
        }

        [Test]
        public void ALineLiesBehindTheCrossingAndAsFarBackAsThePlayerSets()
        {
            LaneNetwork plain = LaneNetworkBuilder.Build(Crossroads(RoadControl.Signal));
            float before = LinesOf(plain).Min(l => l.Back);
            Assert.That(before, Is.GreaterThanOrEqualTo(3.6f - 1e-4f), "clear of the crossing at the mouth");
            var arm = new ArmSettings { StopBack = ArmSettings.MaxStopBack };
            LaneNetwork further = LaneNetworkBuilder.Build(Crossroads(RoadControl.Signal, arm));
            Assert.That(LinesOf(further).Min(l => l.Back), Is.EqualTo(before + 8f).Within(1e-3f));
            Assert.That(StopBacks(further).Min(), Is.EqualTo(before + 8.25f).Within(1e-3f));
        }

        [Test]
        public void AGiveWayLineWithTeethIsStoppedAtBeforeTheTeeth()
        {
            var yields = new ArmSettings { OverrideRule = true, Rule = ApproachRule.Yield, Crossing = CrossingRule.None };
            NetworkInput input = Crossroads(RoadControl.Priority, NoCrossing);
            input.Nodes[0].Junction.Arms[1] = yields;
            input.Nodes[0].Junction.Arms[3] = yields;
            input.Nodes[0].Junction.Arms[0] = input.Nodes[0].Junction.Arms[2] = new ArmSettings { OverrideRule = true, Rule = ApproachRule.Major, Crossing = CrossingRule.None };
            LaneNetwork net = LaneNetworkBuilder.Build(input);
            Assert.That(LinesOf(net).Count(l => l.Line == ApproachLine.GiveWay), Is.EqualTo(2));
            Assert.That(StopBacks(net).OrderBy(b => b), Is.EqualTo(new[] { 0f, 0f, 0.85f, 0.85f }).Within(1e-4f), "none on the main road");
            Assert.That(StopBacks(net, RoadMarkingStyles.UnitedStates).Max(), Is.EqualTo(0.6f + JunctionMarkingRules.TeethDepth).Within(1e-4f));
        }

        [Test]
        public void WhereNothingIsPaintedTrafficStopsAtTheEndOfTheLane()
        {
            foreach (RoadControl control in new[] { RoadControl.Uncontrolled })
            {
                Assert.That(StopBacks(LaneNetworkBuilder.Build(Crossroads(control))), Is.All.EqualTo(0f));
            }

            Assert.That(StopBacks(LaneNetworkBuilder.Build(Crossroads(RoadControl.Signal, preset: RoadPresets.GravelRoad))), Is.All.EqualTo(0f), "no paint on gravel");
        }

        [Test]
        public void ALaneTooShortForItsLineHasNone()
        {
            var arm = new ArmSettings { StopBack = ArmSettings.MaxStopBack };
            for (float length = 14f; length <= 40f; length += 2f)
            {
                LaneNetwork net = LaneNetworkBuilder.Build(Crossroads(RoadControl.Signal, arm, length: length));
                TrafficNetworkAdapter.Result built = TrafficNetworkAdapter.Build(net, style: RoadMarkingStyles.Vienna);
                foreach (ApproachLaneLine l in LinesOf(net))
                {
                    Lane lane = built.Network.Lanes[built.TrafficLane[l.Lane]];
                    Assert.That(lane.StopBack > 0f, Is.EqualTo(net.Lanes[l.Lane].Length > l.Back + 1f), $"{lane.Length} m");
                    Assert.That(lane.StopBack, Is.InRange(0f, lane.Length * 0.9f + 1e-4f));
                }
            }
        }

        [Test]
        public void CycleLanesHaveTheLineTooAndTracksAndPavementsNone()
        {
            Assert.That(JunctionMarkingRules.HasApproachLine(LaneType.Biking, Surface.Asphalt), Is.True);
            Assert.That(JunctionMarkingRules.IsPaintedLane(LaneType.Biking, Surface.Asphalt), Is.False, "but no arrow");
            Assert.That(JunctionMarkingRules.HasApproachLine(LaneType.LightRail, Surface.Asphalt), Is.False);
            Assert.That(JunctionMarkingRules.HasApproachLine(LaneType.Sidewalk, Surface.Asphalt), Is.False);
            Assert.That(JunctionMarkingRules.HasApproachLine(LaneType.Biking, Surface.Gravel), Is.False);
        }
    }
}
