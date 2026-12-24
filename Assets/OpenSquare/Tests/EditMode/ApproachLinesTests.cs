using System.Collections.Generic;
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

        /// <summary>The streets' lanes of up to 60 m, each with its line and how far before its end the traffic stops.</summary>
        static (LaneType type, float length, ApproachLine line, float stopBack)[] Links(NetworkInput input)
        {
            LaneNetwork net = LaneNetworkBuilder.Build(input);
            TrafficNetworkAdapter.Result built = TrafficNetworkAdapter.Build(net, style: RoadMarkingStyles.Vienna, roundaboutEntriesGiveWay: true);
            var lines = new ApproachLines();
            var links = new List<(LaneType, float, ApproachLine, float)>();
            for (int j = 0; j < net.Junctions.Length; j++)
            {
                lines.Read(net, j, RoadMarkingStyles.Vienna);
                foreach (ApproachLaneLine l in lines.Lanes)
                {
                    NetLane lane = net.Lanes[l.Lane];
                    if (lane.Length > 60f || OnRing(j, lane.Segment)) continue;
                    Lane traffic = built.Network.Lanes[built.TrafficLane[l.Lane]];
                    Assert.That(traffic.StopBack, Is.EqualTo(l.StopBack).Within(1e-4f), "paint and traffic agree");
                    links.Add((lane.Type, traffic.Length, l.Line, traffic.StopBack));
                }
            }

            return links.ToArray();

            // The rings themselves go first at their nodes.
            bool OnRing(int junction, int segment)
            {
                NetJunction node = net.Junctions[junction];
                return node.Control == RoadControl.Roundabout &&
                    net.Arms.Skip(node.ArmStart).Take(node.ArmCount).Any(a => a.Segment == segment && a.Rule == ApproachRule.Major);
            }
        }

        [TestCase(23f, true, TestName = "AShortLinkIntoARoundabout_OneCarFitsEitherWay_KeepsItsLine")]
        [TestCase(25f, false, TestName = "AShortLinkIntoARoundabout_TwoCarsFitButNotBeforeTheLine_HasNone")]
        [TestCase(28f, false, TestName = "AShortLinkIntoARoundabout_TwoCarsNearlyFitBeforeTheLine_HasNone")]
        [TestCase(30f, true, TestName = "AShortLinkIntoARoundabout_TwoCarsFitBeforeTheLine_KeepsIt")]
        [TestCase(52f, true, TestName = "ALongerLinkIntoARoundabout_KeepsItsLine")]
        public void AShortLinkIntoARoundabout(float gap, bool line)
        {
            var links = Links(RingGrid.Build(2, 1, gap));
            Assert.That(links, Has.Length.EqualTo(2), "one lane each way");
            foreach (var link in links)
            {
                Assert.That(link.length, Is.EqualTo(gap - 12f).Within(0.05f));
                Assert.That(link.line, Is.EqualTo(line ? ApproachLine.GiveWay : ApproachLine.None));
                Assert.That(link.stopBack, line ? Is.InRange(3.6f, 4.5f) : Is.EqualTo(0f));
            }
        }

        [Test]
        public void AShortLinkFromASignalIntoARoundaboutKeepsItsLines()
        {
            // The end of one of a roundabout's arms brought to 15 to 16 m of it, with lights and three more arms there: the link
            // back has its line, and a ring that took cars in faster than it lets them out locked sooner than with both lines.
            NetworkInput input = RingGrid.Build(1, 1, 25f);
            float radius = RoundaboutDesign.Spec(RoundaboutSize.SingleLane).CentreRadius;
            int lights = input.Nodes.FindIndex(n => n.Position.x > radius + 1f);
            float3 at = new float3(radius + 28f, 0, 0);
            input.Nodes[lights].Position = at;
            NetworkInput.Segment link = input.Segments.Find(s => s.Start == lights || s.End == lights);
            link.Curve = Bezier3.Line(input.Nodes[link.Start].Position, input.Nodes[link.End].Position);
            foreach (float3 way in new[] { new float3(100, 0, 0), new float3(0, 0, 100), new float3(0, 0, -100) })
            {
                input.Nodes.Add(new NetworkInput.Node { Position = at + way });
                input.Segments.Add(new NetworkInput.Segment { Key = (ulong)input.Segments.Count + 1, Start = lights, End = input.Nodes.Count - 1, Curve = Bezier3.Line(at, at + way), Section = RoadPresets.Get(RoadPresets.LocalStreet) });
            }

            input.Nodes[lights].Junction = new JunctionInput { Settings = JunctionSettings.Of(RoadControl.Signal) };
            input.ShapeJunctions();
            var links = Links(input);
            Assert.That(links.Select(l => l.line), Is.EquivalentTo(new[] { ApproachLine.GiveWay, ApproachLine.Stop }));
            foreach (var l in links)
            {
                Assert.That(l.length, Is.InRange(13f, 16.8f), "a length that has no line between two roundabouts");
                Assert.That(l.stopBack, Is.GreaterThan(3.6f));
            }
        }

        [Test]
        public void ALineThePlayerMovedBackStaysOnAShortLinkIntoARoundabout()
        {
            var links = Links(RingGrid.Build(2, 1, 25f, new ArmSettings { StopBack = 2 }));
            Assert.That(links, Has.Length.EqualTo(2));
            foreach (var link in links) Assert.That(link.stopBack, Is.InRange(4.6f, 5.5f));
        }

        [Test]
        public void AShortStreetToARoundaboutWithNoJunctionBehindItKeepsItsLine()
        {
            // The outer arms cut to the link's length: only their dead ends lie behind them.
            NetworkInput input = RingGrid.Build(1, 1, 25f);
            float radius = RoundaboutDesign.Spec(RoundaboutSize.SingleLane).CentreRadius;
            for (int n = 0; n < input.Nodes.Count; n++)
            {
                float far = math.length(input.Nodes[n].Position);
                if (far > radius + 1f) input.Nodes[n].Position *= (radius + 22f) / far;
            }

            foreach (NetworkInput.Segment s in input.Segments)
            {
                if (s.Section.Id == RoadPresets.LocalStreet) s.Curve = Bezier3.Line(input.Nodes[s.Start].Position, input.Nodes[s.End].Position);
            }

            input.ShapeJunctions();
            var entries = Links(input).Where(l => l.line != ApproachLine.None).ToArray();
            Assert.That(entries, Has.Length.EqualTo(4));
            foreach (var entry in entries) Assert.That(entry.length, Is.InRange(13f, 16.8f));
        }

        [Test]
        public void AShortLinkIntoAnotherJunctionKeepsItsLine([Values(RoadControl.Signal, RoadControl.AllWayStop)] RoadControl control)
        {
            int tried = 0;
            for (float apart = 24f; apart <= 44f; apart += 1f)
            {
                var input = new NetworkInput();
                float3[] at = { default, new float3(apart, 0, 0), new float3(-100, 0, 0), new float3(0, 0, 100), new float3(0, 0, -100), new float3(apart + 100, 0, 0), new float3(apart, 0, 100), new float3(apart, 0, -100) };
                foreach (float3 p in at) input.Nodes.Add(new NetworkInput.Node { Position = p });
                foreach ((int a, int b) in new[] { (0, 1), (0, 2), (0, 3), (0, 4), (1, 5), (1, 6), (1, 7) })
                {
                    input.Segments.Add(new NetworkInput.Segment { Key = (ulong)input.Segments.Count + 1, Start = a, End = b, Curve = Bezier3.Line(at[a], at[b]), Section = RoadPresets.Get(RoadPresets.LocalStreet) });
                }

                input.Nodes[0].Junction = new JunctionInput { Settings = JunctionSettings.Of(control) };
                input.Nodes[1].Junction = new JunctionInput { Settings = JunctionSettings.Of(control) };
                input.ShapeJunctions();
                foreach (var link in Links(input))
                {
                    if (link.length < 13f || link.length > 16.8f) continue;
                    tried++;
                    Assert.That(link.line, Is.EqualTo(ApproachLine.Stop), $"{link.length} m");
                    Assert.That(link.stopBack, Is.GreaterThan(3.6f));
                }
            }

            Assert.That(tried, Is.GreaterThan(3), "links of the lengths that have no line into a roundabout");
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
