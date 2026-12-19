using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Control at forks and joins of one-way motorway and trunk roads (issue #1243): a diverge flows freely, at a merge
    /// the joining road gives way, and crossings, two-way nodes and four-arm nodes keep the usual rule.
    /// </summary>
    public class MotorwayFreeFlowTests
    {
        const float Kmh = 1f / 3.6f;

        /// <summary>A one-way carriageway of the given class and lanes; Forward leads away from the junction at the segment's start.</summary>
        static CrossSection OneWay(RoadClass roadClass, int lanes, LaneDirection direction, float kmh = 100f)
        {
            var list = new System.Collections.Generic.List<LaneSpec> { new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 2.5f) };
            for (int i = 0; i < lanes; i++)
            {
                list.Add(new LaneSpec(LaneType.Driving, direction, 3.75f));
            }

            list.Add(new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 2.5f));
            return new CrossSection("test.one-way", "test", roadClass, kmh * Kmh, list);
        }

        /// <summary>Arms of 100 m from the origin, each along the given bearing (degrees from east); the segment starts at the node.</summary>
        static NetworkInput Node(params (float bearing, CrossSection section)[] arms)
        {
            var input = new NetworkInput { Side = TrafficSide.Right };
            input.Nodes.Add(new NetworkInput.Node { Position = float3.zero });
            for (int i = 0; i < arms.Length; i++)
            {
                float r = math.radians(arms[i].bearing);
                var end = new float3(math.cos(r) * 100f, 0f, math.sin(r) * 100f);
                input.Nodes.Add(new NetworkInput.Node { Position = end });
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1),
                    Start = 0,
                    End = i + 1,
                    Curve = Bezier3.Line(float3.zero, end),
                    Section = arms[i].section,
                });
            }

            input.ShapeJunctions();
            return input;
        }

        static CrossSection Out(RoadClass c = RoadClass.Motorway, int lanes = 3, float kmh = 100f) => OneWay(c, lanes, LaneDirection.Forward, kmh);

        static CrossSection In(RoadClass c = RoadClass.Motorway, int lanes = 3, float kmh = 100f) => OneWay(c, lanes, LaneDirection.Backward, kmh);

        static ApproachRule[] Rules(LaneNetwork network)
        {
            NetJunction j = network.Junctions[0];
            var rules = new ApproachRule[j.ArmCount];
            for (int a = 0; a < j.ArmCount; a++)
            {
                rules[a] = network.Arms[j.ArmStart + a].Rule;
            }

            return rules;
        }

        static int SegmentOfArm(LaneNetwork network, int arm) => network.Arms[network.Junctions[0].ArmStart + arm].Segment;

        [Test]
        public void ADivergeFlowsFreelyWithNoSignals()
        {
            // One carriageway in from the west, the main road on east-north-east and a slip road on east-south-east.
            LaneNetwork network = LaneNetworkBuilder.Build(Node((180f, In()), (10f, Out()), (-25f, Out(RoadClass.Motorway, 1, 60f))));
            NetJunction j = network.Junctions[0];
            Assert.That(j.Control, Is.EqualTo(IntersectionControl.Priority));
            Assert.That(Rules(network), Is.All.EqualTo(ApproachRule.Major), "nobody gives way, nobody stops");
        }

        [Test]
        public void ATrunkDivergeFlowsFreely()
        {
            LaneNetwork network = LaneNetworkBuilder.Build(Node((180f, In(RoadClass.Trunk, 2)), (10f, Out(RoadClass.Trunk, 2)), (-25f, Out(RoadClass.Trunk, 1))));
            Assert.That(network.Junctions[0].Control, Is.EqualTo(IntersectionControl.Priority));
            Assert.That(Rules(network), Is.All.EqualTo(ApproachRule.Major));
        }

        [Test]
        public void AtAMergeTheSlipRoadWithFewerLanesGivesWay()
        {
            // Main road in from the west-north-west, a one-lane slip road in from the west-south-west, one road out east.
            LaneNetwork network = LaneNetworkBuilder.Build(Node((170f, In()), (-155f, In(RoadClass.Motorway, 1, 60f)), (0f, Out())));
            NetJunction j = network.Junctions[0];
            Assert.That(j.Control, Is.EqualTo(IntersectionControl.Priority));
            ApproachRule[] rules = Rules(network);
            for (int a = 0; a < rules.Length; a++)
            {
                // Segment indices follow the input order: 0 main road, 1 slip road, 2 road out.
                int segment = SegmentOfArm(network, a);
                Assert.That(rules[a], Is.EqualTo(segment == 1 ? ApproachRule.Yield : ApproachRule.Major), "segment " + segment);
            }
        }

        [Test]
        public void AtAMergeOfEqualRoadsTheLowerSpeedGivesWayThenTheSharperAngle()
        {
            // Same lanes, lower limit on the second.
            LaneNetwork slower = LaneNetworkBuilder.Build(Node((170f, In(RoadClass.Motorway, 2, 100f)), (-155f, In(RoadClass.Motorway, 2, 60f)), (0f, Out(RoadClass.Motorway, 2))));
            for (int a = 0; a < 3; a++)
            {
                Assert.That(slower.Arms[slower.Junctions[0].ArmStart + a].Rule,
                    Is.EqualTo(SegmentOfArm(slower, a) == 1 ? ApproachRule.Yield : ApproachRule.Major));
            }

            // Same lanes and speed: the road that leaves its straight line more (the one at 220 degrees from east) gives way.
            LaneNetwork angle = LaneNetworkBuilder.Build(Node((175f, In(RoadClass.Motorway, 2)), (-140f, In(RoadClass.Motorway, 2)), (0f, Out(RoadClass.Motorway, 2))));
            int yields = 0;
            for (int a = 0; a < 3; a++)
            {
                if (angle.Arms[angle.Junctions[0].ArmStart + a].Rule == ApproachRule.Yield)
                {
                    yields++;
                    Assert.That(SegmentOfArm(angle, a), Is.EqualTo(1), "the road joining at the sharper angle");
                }
            }

            Assert.That(yields, Is.EqualTo(1));
        }

        [Test]
        public void ATrunkCrossroadsKeepsItsSignals()
        {
            CrossSection trunk = RoadPresets.Get(RoadPresets.TrunkRoad);
            LaneNetwork network = LaneNetworkBuilder.Build(Node((0f, trunk.Clone()), (90f, trunk.Clone()), (180f, trunk.Clone()), (270f, trunk.Clone())));
            Assert.That(network.Junctions[0].Control, Is.EqualTo(IntersectionControl.Signal));
        }

        [Test]
        public void ATwoWayTrunkTeeKeepsItsSignals()
        {
            CrossSection trunk = RoadPresets.Get(RoadPresets.TrunkRoad);
            LaneNetwork network = LaneNetworkBuilder.Build(Node((0f, trunk.Clone()), (90f, trunk.Clone()), (180f, trunk.Clone())));
            Assert.That(network.Junctions[0].Control, Is.EqualTo(IntersectionControl.Signal));
        }

        [Test]
        public void AFourArmOneWayNodeKeepsTheUsualRule()
        {
            // Two in and two out: a crossing of streams, not a fork or a join. It keeps today's rule (signals), since
            // its streams cross and the free-flow choice is for the three-arm fork and join only.
            LaneNetwork network = LaneNetworkBuilder.Build(Node((180f, In()), (-135f, In()), (0f, Out()), (45f, Out())));
            Assert.That(network.Junctions[0].Control, Is.EqualTo(IntersectionControl.Signal));
        }

        [Test]
        public void AOneWayMotorwayMeetingATwoWayRoadKeepsTheUsualRule()
        {
            CrossSection two = RoadPresets.Get(RoadPresets.TrunkRoad);
            LaneNetwork network = LaneNetworkBuilder.Build(Node((180f, In()), (10f, Out()), (-90f, two)));
            Assert.That(network.Junctions[0].Control, Is.EqualTo(IntersectionControl.Signal));
        }

        [Test]
        public void ADivergeOntoAnArterialKeepsTheUsualRule()
        {
            LaneNetwork network = LaneNetworkBuilder.Build(Node((180f, In()), (10f, Out()), (-25f, Out(RoadClass.Arterial, 1, 50f))));
            Assert.That(network.Junctions[0].Control, Is.EqualTo(IntersectionControl.Signal));
        }
    }
}
