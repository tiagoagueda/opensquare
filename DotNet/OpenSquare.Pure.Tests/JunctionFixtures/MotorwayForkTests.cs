using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using Unity.Mathematics;

namespace OpenSquare.Tests.JunctionFixtures
{
    /// <summary>
    /// Motorway diverges and merges (#1250, #1214, #1216): <see cref="MotorwayForks"/> tells them and their slip road, and
    /// the lanes run through them one by one: every lane in has a way on, every lane out a way in, the slip road takes the
    /// lanes on its side, and no two turns from one approach cross. Left-hand traffic is the mirror.
    /// </summary>
    [TestFixture]
    public class MotorwayForkTests
    {
        const float Kmh = 1f / 3.6f;

        // ---------------------------------------------------------------- made-up nodes

        /// <summary>A one-way carriageway: Forward leads away from the node at the segment's start. Marks per car lane, drivers' order.</summary>
        static CrossSection OneWay(int lanes, LaneDirection direction, bool link = false, float kmh = 100f, TurnMask[] marks = null)
        {
            var list = new List<LaneSpec> { new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 2.5f) };
            for (int i = 0; i < lanes; i++)
            {
                list.Add(new LaneSpec(LaneType.Driving, direction, 3.75f));
            }

            list.Add(new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 2.5f));
            if (marks != null)
            {
                // Drivers' order is the list's for lanes leading away, reversed for lanes coming in.
                for (int k = 0; k < lanes; k++)
                {
                    int index = direction == LaneDirection.Forward ? 1 + k : lanes - k;
                    LaneSpec spec = list[index];
                    spec.Turns = marks[k];
                    list[index] = spec;
                }
            }

            return new CrossSection("test.one-way", "test", RoadClass.Motorway, kmh * Kmh, list) { Link = link };
        }

        static CrossSection Out(int lanes, bool link = false) => OneWay(lanes, LaneDirection.Forward, link, link ? 60f : 100f);

        static CrossSection In(int lanes, bool link = false, TurnMask[] marks = null) => OneWay(lanes, LaneDirection.Backward, link, link ? 60f : 100f, marks);

        /// <summary>Arms of 200 m from the origin, each along a bearing (degrees counter-clockwise from east); every segment starts at the node.</summary>
        static NetworkInput Node(TrafficSide side, params (float bearing, CrossSection section)[] arms)
        {
            var input = new NetworkInput { Side = side };
            input.Nodes.Add(new NetworkInput.Node { Position = float3.zero });
            for (int i = 0; i < arms.Length; i++)
            {
                float r = math.radians(arms[i].bearing);
                var end = new float3(math.cos(r) * 200f, 0f, math.sin(r) * 200f);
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

        static List<MotorwayForks.Arm> ForkArms(params (float bearing, CrossSection section)[] arms) =>
            arms.Select(a => new MotorwayForks.Arm
            {
                Direction = new float2(math.cos(math.radians(a.bearing)), math.sin(math.radians(a.bearing))),
                Section = a.section,
            }).ToList();

        /// <summary>A diverge going east: the stem in from the west, the main carriageway on east, the slip road off at <paramref name="linkBearing"/>.</summary>
        static (float, CrossSection)[] Diverge(int stem, int main, int link, float linkBearing = -20f, TurnMask[] marks = null) =>
            new[] { (180f, In(stem, marks: marks)), (0f, Out(main)), (linkBearing, Out(link, link: true)) };

        [Test]
        public void ADivergeAndItsSlipRoadOnTheRight()
        {
            MotorwayForks.Fork fork = MotorwayForks.Classify(ForkArms(Diverge(3, 3, 1)), TrafficSide.Right);
            Assert.That(fork.Kind, Is.EqualTo(MotorwayForks.ForkKind.Diverge));
            Assert.That((fork.Stem, fork.Main, fork.Link), Is.EqualTo((0, 1, 2)));
            Assert.That(fork.LinkOnRight, Is.True);
            Assert.That(fork.LinkTagged, Is.True);
            Assert.That((fork.StemLanes, fork.MainLanes, fork.LinkLanes), Is.EqualTo((3, 3, 1)));
            Assert.That((fork.LinkShare, fork.Shared), Is.EqualTo((1, true)), "three lanes on and a lane off: the kerb lane may go either way");
        }

        [Test]
        public void ALaneDropAtTheExitIsTheSlipRoadsOwn()
        {
            MotorwayForks.Fork fork = MotorwayForks.Classify(ForkArms(Diverge(4, 3, 1)), TrafficSide.Right);
            Assert.That((fork.LinkShare, fork.Shared), Is.EqualTo((1, false)));
            fork = MotorwayForks.Classify(ForkArms(Diverge(3, 2, 2)), TrafficSide.Right);
            Assert.That((fork.LinkShare, fork.Shared), Is.EqualTo((1, false)), "three lanes into two and two");
        }

        [Test]
        public void LeftHandTrafficMirrors()
        {
            // The mirror of the right-hand diverge: the slip road leaves on the left.
            MotorwayForks.Fork fork = MotorwayForks.Classify(ForkArms(Diverge(3, 3, 1, linkBearing: 20f)), TrafficSide.Left);
            Assert.That(fork.Kind, Is.EqualTo(MotorwayForks.ForkKind.Diverge));
            Assert.That(fork.Link, Is.EqualTo(2));
            Assert.That(fork.LinkOnRight, Is.False);
        }

        [Test]
        public void InLineTheKerbSideDecides()
        {
            var arms = ForkArms(Diverge(3, 3, 1, linkBearing: 0f));
            Assert.That(MotorwayForks.Classify(arms, TrafficSide.Right).LinkOnRight, Is.True);
            Assert.That(MotorwayForks.Classify(arms, TrafficSide.Left).LinkOnRight, Is.False);
        }

        [Test]
        public void TurnLanesMarksSayWhichLanesLeave()
        {
            // through | through;slight_right | slight_right: two lanes off, the middle one either way.
            var marks = new[] { TurnMask.Straight, TurnMask.Straight | TurnMask.SlightRight, TurnMask.SlightRight };
            MotorwayForks.Fork fork = MotorwayForks.Classify(ForkArms(Diverge(3, 2, 2, marks: marks)), TrafficSide.Right);
            Assert.That(fork.ByMarks, Is.True);
            Assert.That((fork.LinkShare, fork.Shared), Is.EqualTo((2, true)));

            // Marks out of order are not believed: the counts decide.
            var crossed = new[] { TurnMask.SlightRight, TurnMask.Straight, TurnMask.Straight };
            fork = MotorwayForks.Classify(ForkArms(Diverge(3, 2, 1, marks: crossed)), TrafficSide.Right);
            Assert.That(fork.ByMarks, Is.False);
            Assert.That((fork.LinkShare, fork.Shared), Is.EqualTo((1, false)));
        }

        [Test]
        public void AMergeAndItsSlipRoad()
        {
            // Main road in from the west, slip road in from the west-south-west, one road out east.
            var arms = ForkArms((180f, In(3)), (-160f, In(1, link: true)), (0f, Out(4)));
            MotorwayForks.Fork fork = MotorwayForks.Classify(arms, TrafficSide.Right);
            Assert.That(fork.Kind, Is.EqualTo(MotorwayForks.ForkKind.Merge));
            Assert.That((fork.Stem, fork.Main, fork.Link), Is.EqualTo((2, 0, 1)));
            Assert.That(fork.LinkOnRight, Is.True);
            Assert.That((fork.LinkShare, fork.Shared), Is.EqualTo((1, false)));
        }

        [Test]
        public void WithoutALinkFlagFewerLanesThenTheSharperAngle()
        {
            MotorwayForks.Fork fork = MotorwayForks.Classify(ForkArms((180f, In(4)), (5f, Out(2)), (-15f, Out(2))), TrafficSide.Right);
            Assert.That(fork.LinkTagged, Is.False);
            Assert.That(fork.Link, Is.EqualTo(2), "the arm turning further from straight on");
            fork = MotorwayForks.Classify(ForkArms((180f, In(4)), (5f, Out(1)), (-15f, Out(3))), TrafficSide.Right);
            Assert.That(fork.Link, Is.EqualTo(1), "the arm with fewer lanes");
            Assert.That(fork.LinkOnRight, Is.False);
        }

        [Test]
        public void NotForks()
        {
            CrossSection twoWay = RoadPresets.Get(RoadPresets.TrunkRoad);
            Assert.That(MotorwayForks.Classify(ForkArms((180f, twoWay.Clone()), (0f, Out(2)), (-20f, Out(1))), TrafficSide.Right).IsFork, Is.False, "a two-way arm");
            Assert.That(MotorwayForks.Classify(ForkArms((180f, In(2)), (0f, In(2)), (-20f, In(1))), TrafficSide.Right).IsFork, Is.False, "all in");
            CrossSection street = Out(2);
            street.Class = RoadClass.Local;
            Assert.That(MotorwayForks.Classify(ForkArms((180f, In(2)), (0f, street), (-20f, Out(1))), TrafficSide.Right).IsFork, Is.False, "a street");
            Assert.That(MotorwayForks.Classify(ForkArms((180f, In(2)), (0f, Out(2)), (-20f, Out(1)), (-40f, Out(1))), TrafficSide.Right).IsFork, Is.False, "four arms");
        }

        [Test]
        public void FourArmsSplitIntoForksAFewMetresApart()
        {
            // One carriageway in, the main road on and two slip roads off on the right: the outer one leaves first.
            List<MotorwayForks.Event> split = MotorwayForks.Events(ForkArms((180f, In(5)), (0f, Out(3)), (-15f, Out(1, link: true)), (-35f, Out(1, link: true))));
            Assert.That(split.Select(e => (e.Kind, e.Arm)), Is.EqualTo(new[] { (MotorwayForks.ForkKind.Diverge, 3), (MotorwayForks.ForkKind.Diverge, 2) }));

            // A slip road joins, then another leaves.
            split = MotorwayForks.Events(ForkArms((180f, In(3)), (-160f, In(1, link: true)), (0f, Out(3)), (-20f, Out(1, link: true))));
            Assert.That(split.Select(e => (e.Kind, e.Arm)), Is.EqualTo(new[] { (MotorwayForks.ForkKind.Merge, 1), (MotorwayForks.ForkKind.Diverge, 3) }));

            Assert.That(MotorwayForks.Events(ForkArms(Diverge(3, 3, 1))), Is.Empty, "three arms are a fork, not a split");
        }

        // ---------------------------------------------------------------- lanes through made-up nodes

        /// <summary>The car turns of junction 0, with the lanes' places in drivers' order on their arms.</summary>
        static List<(int fromSegment, int fromRank, int toSegment, int toRank)> Mapping(LaneNetwork network)
        {
            NetJunction j = network.Junctions[0];
            var result = new List<(int, int, int, int)>();
            for (int t = j.TurnStart; t < j.TurnStart + j.TurnCount; t++)
            {
                NetTurn turn = network.Turns[t];
                if (network.Lanes[turn.From].Type != LaneType.Driving || network.Lanes[turn.To].Type != LaneType.Driving) continue;
                result.Add((network.Lanes[turn.From].Segment, Rank(network, turn.From), network.Lanes[turn.To].Segment, Rank(network, turn.To)));
            }

            return result;
        }

        /// <summary>A driving lane's place among its segment's driving lanes the same way, left to right as its drivers see it.</summary>
        static int Rank(LaneNetwork network, int lane)
        {
            NetLane l = network.Lanes[lane];
            var same = new List<int>();
            for (int i = 0; i < network.Lanes.Length; i++)
            {
                NetLane o = network.Lanes[i];
                if (o.Segment == l.Segment && o.Type == LaneType.Driving && o.Direction == l.Direction) same.Add(o.Index);
            }

            same.Sort();
            int k = same.IndexOf(l.Index);
            // Listed left to right looking from the segment's start: a forward lane's drivers see that order.
            return l.Direction == LaneDirection.Forward ? k : same.Count - 1 - k;
        }

        static int CrossingPairs(LaneNetwork network, int junction)
        {
            NetJunction j = network.Junctions[junction];
            var turns = new List<JunctionTurn>();
            for (int t = j.TurnStart; t < j.TurnStart + j.TurnCount; t++)
            {
                NetTurn turn = network.Turns[t];
                NetLane from = network.Lanes[turn.From], to = network.Lanes[turn.To];
                if (from.Type != LaneType.Driving && from.Type != LaneType.Bus || to.Type != LaneType.Driving && to.Type != LaneType.Bus) continue;
                var path = new float[2 * 17];
                for (int k = 0; k <= 16; k++)
                {
                    float3 p = turn.Curve.Position(k / 16f);
                    path[2 * k] = p.x;
                    path[2 * k + 1] = p.z;
                }

                turns.Add(new JunctionTurn(from.Segment, to.Segment, turn.From, turn.To, path));
            }

            int crossings = 0;
            for (int a = 0; a < turns.Count; a++)
            {
                for (int b = a + 1; b < turns.Count; b++)
                {
                    if (JunctionCoverage.CrossWithinApproach(turns[a], turns[b])) crossings++;
                }
            }

            return crossings;
        }

        [Test]
        public void DivergeLanesRunOnAndTheKerbLaneGoesEitherWay()
        {
            LaneNetwork network = LaneNetworkBuilder.Build(Node(TrafficSide.Right, Diverge(3, 3, 1)));
            var map = Mapping(network);
            Assert.That(map.OrderBy(m => m).ToList(), Is.EqualTo(new[] { (0, 0, 1, 0), (0, 1, 1, 1), (0, 2, 1, 2), (0, 2, 2, 0) }));
            Assert.That(CrossingPairs(network, 0), Is.Zero);
        }

        [Test]
        public void ThreeLanesIntoTwoAndTwo()
        {
            LaneNetwork network = LaneNetworkBuilder.Build(Node(TrafficSide.Right, Diverge(3, 2, 2)));
            var map = Mapping(network);
            Assert.That(map.OrderBy(m => m).ToList(), Is.EqualTo(new[] { (0, 0, 1, 0), (0, 1, 1, 1), (0, 2, 2, 0), (0, 2, 2, 1) }));
            Assert.That(CrossingPairs(network, 0), Is.Zero);
        }

        [Test]
        public void LeftHandDivergeTakesTheLeftLanes()
        {
            // The mirror: the slip road leaves on the left, and takes the stem's leftmost lane.
            LaneNetwork network = LaneNetworkBuilder.Build(Node(TrafficSide.Left, (180f, In(4)), (0f, Out(3)), (20f, Out(1, link: true))));
            var map = Mapping(network);
            Assert.That(map.Where(m => m.toSegment == 2).Select(m => (m.fromRank, m.toRank)), Is.EqualTo(new[] { (0, 0) }));
            Assert.That(map.Where(m => m.toSegment == 1).Select(m => (m.fromRank, m.toRank)).OrderBy(p => p), Is.EqualTo(new[] { (1, 0), (2, 1), (3, 2) }));
            Assert.That(CrossingPairs(network, 0), Is.Zero);
        }

        [Test]
        public void MarkedLanesLeaveByTheirMarks()
        {
            var marks = new[] { TurnMask.Straight, TurnMask.Straight | TurnMask.SlightRight, TurnMask.SlightRight };
            LaneNetwork network = LaneNetworkBuilder.Build(Node(TrafficSide.Right, Diverge(3, 2, 2, marks: marks)));
            var map = Mapping(network);
            Assert.That(map.Where(m => m.toSegment == 2).Select(m => (m.fromRank, m.toRank)).OrderBy(p => p), Is.EqualTo(new[] { (1, 0), (2, 1) }));
            Assert.That(map.Where(m => m.toSegment == 1).Select(m => (m.fromRank, m.toRank)).OrderBy(p => p), Is.EqualTo(new[] { (0, 0), (1, 1) }));
            Assert.That(CrossingPairs(network, 0), Is.Zero);
        }

        [Test]
        public void MergeLanesRunOnSideBySide()
        {
            LaneNetwork network = LaneNetworkBuilder.Build(Node(TrafficSide.Right, (180f, In(3)), (-160f, In(1, link: true)), (0f, Out(4))));
            var map = Mapping(network);
            Assert.That(map.OrderBy(m => m).ToList(), Is.EqualTo(new[] { (0, 0, 2, 0), (0, 1, 2, 1), (0, 2, 2, 2), (1, 0, 2, 3) }));
            Assert.That(CrossingPairs(network, 0), Is.Zero);

            // Three and one into three: the slip road merges into the kerb lane, which the main road's kerb lane feeds too.
            network = LaneNetworkBuilder.Build(Node(TrafficSide.Right, (180f, In(3)), (-160f, In(1, link: true)), (0f, Out(3))));
            map = Mapping(network);
            Assert.That(map.OrderBy(m => m).ToList(), Is.EqualTo(new[] { (0, 0, 2, 0), (0, 1, 2, 1), (0, 2, 2, 2), (1, 0, 2, 2) }));
            Assert.That(network.Arms.Select(a => a.Rule).Count(r => r == ApproachRule.Yield), Is.EqualTo(1), "the slip road still gives way (#1243)");
        }

        [Test]
        public void ADivergeStillFlowsFreely()
        {
            LaneNetwork network = LaneNetworkBuilder.Build(Node(TrafficSide.Right, Diverge(3, 2, 2)));
            Assert.That(network.Junctions[0].Control, Is.EqualTo(IntersectionControl.Priority));
            Assert.That(network.Arms.Select(a => a.Rule), Is.All.EqualTo(ApproachRule.Major));
        }

        // ---------------------------------------------------------------- the junction fixtures

        static IEnumerable<TestCaseData> Fixtures() => ImportedJunction.Names().Select(n => new TestCaseData(n).SetName("MotorwayForks(" + n + ")"));

        /// <summary>
        /// The motorway forks of a fixture's built network (three one-way motorway or trunk arms, one in and two out or two in
        /// and one out), by junction. Forks whose stem has lanes drivers may not change out of (solid lines, a tunnel) are left
        /// out: there a lane keeps a way to both branches, and its turns may cross (<see cref="BannedStems"/>).
        /// </summary>
        static List<(int junction, MotorwayForks.Fork fork, int[] segments)> Forks(ImportedJunction j) =>
            AllForks(j).Where(f => !StemBansChanges(j, f.junction, f.fork, f.segments) && !BranchBarsCars(j, f.fork, f.segments)).ToList();

        /// <summary>Whether a branch of a fork has no lane cars may use (a slip road for buses only): the lanes there keep the full mesh.</summary>
        static bool BranchBarsCars(ImportedJunction j, MotorwayForks.Fork fork, int[] segments)
        {
            foreach (int arm in new[] { fork.Main, fork.Link })
            {
                if (!j.Lanes.Lanes.Any(l => l.Segment == segments[arm] && (l.Type == LaneType.Driving || l.Type == LaneType.Bus) && (l.Allowed & VehicleMask.Car) != 0)) return true;
            }

            return false;
        }

        /// <summary>Whether a fork's stem has a car lane at the node with a solid line on a side (change:lanes) or in a tunnel.</summary>
        static bool StemBansChanges(ImportedJunction j, int junction, MotorwayForks.Fork fork, int[] segments)
        {
            bool diverge = fork.Kind == MotorwayForks.ForkKind.Diverge;
            foreach (NetLane lane in j.Lanes.Lanes)
            {
                if (lane.Segment != segments[fork.Stem] || lane.Type != LaneType.Driving && lane.Type != LaneType.Bus) continue;
                if ((diverge ? lane.ToJunction : lane.FromJunction) != junction) continue;
                if (lane.Change != LaneChangeBan.None || lane.Tunnel) return true;
            }

            return false;
        }

        static List<(int junction, MotorwayForks.Fork fork, int[] segments)> AllForks(ImportedJunction j)
        {
            var forks = new List<(int, MotorwayForks.Fork, int[])>();
            for (int k = 0; k < j.Lanes.Junctions.Length; k++)
            {
                NetJunction junction = j.Lanes.Junctions[k];
                if (junction.ArmCount != 3) continue;
                var arms = new List<MotorwayForks.Arm>();
                var segments = new int[3];
                for (int a = 0; a < 3; a++)
                {
                    NetArm arm = j.Lanes.Arms[junction.ArmStart + a];
                    CrossSection section = j.Input.Segments[arm.Segment].Section;
                    segments[a] = arm.Segment;
                    var armLanes = Enumerable.Range(0, j.Lanes.Lanes.Length).Where(l => j.Lanes.Lanes[l].Segment == arm.Segment);
                    arms.Add(new MotorwayForks.Arm
                    {
                        Direction = arm.Direction,
                        Centre = junction.Position.xz,
                        Section = arm.AtStart ? section : section.Reversed(),
                        Ahead = LaneNetworkBuilder.AheadOnLanes(j.Lanes.Lanes, armLanes, junction.Node),
                    });
                }

                MotorwayForks.Fork fork = MotorwayForks.Classify(arms, j.Input.Side);
                if (fork.IsFork) forks.Add((k, fork, segments));
            }

            return forks;
        }

        /// <summary>
        /// At every motorway fork of every fixture no two turns from one approach cross (the audit's junction-turns-cross,
        /// #1216), where the branches' lanes meet the node side by side: the slip road's lanes all beyond the main
        /// carriageway's, across the way. Where a slip road's lanes start on top of the carriageway's (the two pieces leave
        /// the node together and are trimmed short), lanes in order may still cross on the plan; that is the drawing's and
        /// the lane placement's to fix (#1250 piece, #1252), and those forks are only counted.
        /// </summary>
        [TestCaseSource(nameof(Fixtures))]
        public void NoTurnsCrossAtForks(string fixture)
        {
            ImportedJunction j = ImportedJunction.Of(fixture);
            var crossing = new List<string>();
            int forks = 0, overlapping = 0;
            foreach (var (junction, fork, segments) in Forks(j))
            {
                forks++;
                if (!BranchesSideBySide(j, junction, fork, segments))
                {
                    overlapping++;
                    continue;
                }

                int pairs = CrossingPairs(j.Lanes, junction);
                float3 p = j.Lanes.Junctions[junction].Position;
                if (pairs > 0) crossing.Add(string.Format(CultureInfo.InvariantCulture, "{0} at {1:0},{2:0}: {3} pairs", fork.Kind, p.x, p.z, pairs));
            }

            TestContext.Out.WriteLine(forks + " forks, " + overlapping + " with the slip road's lanes starting on the carriageway's");
            Assert.That(crossing, Is.Empty, crossing.Count + " of " + forks + " forks: " + string.Join("; ", crossing.Take(8)));
        }

        /// <summary>
        /// Whether a fork's branches meet the node side by side: across the way of travel, every lane end of the slip road at
        /// the node lies beyond every lane end of the main carriageway, on the slip road's side, by more than the audit's
        /// side-by-side tolerance.
        /// </summary>
        static bool BranchesSideBySide(ImportedJunction j, int junction, MotorwayForks.Fork fork, int[] segments)
        {
            NetJunction jn = j.Lanes.Junctions[junction];
            bool diverge = fork.Kind == MotorwayForks.ForkKind.Diverge;
            float2 stemDirection = j.Lanes.Arms[jn.ArmStart + fork.Stem].Direction;
            float2 travel = diverge ? -stemDirection : stemDirection;
            float2 toLink = fork.LinkOnRight ? new float2(travel.y, -travel.x) : new float2(-travel.y, travel.x);
            float mainFar = float.MinValue, linkNear = float.MaxValue;
            for (int l = 0; l < j.Lanes.Lanes.Length; l++)
            {
                NetLane lane = j.Lanes.Lanes[l];
                if (lane.Type != LaneType.Driving && lane.Type != LaneType.Bus) continue;
                bool atNode = diverge ? lane.FromJunction == junction : lane.ToJunction == junction;
                if (!atNode) continue;
                float across = math.dot((diverge ? lane.Curve.A : lane.Curve.D).xz, toLink);
                if (lane.Segment == segments[fork.Main]) mainFar = math.max(mainFar, across);
                if (lane.Segment == segments[fork.Link]) linkNear = math.min(linkNear, across);
            }

            return linkNear > mainFar + 0.3f;
        }

        /// <summary>
        /// At every motorway fork of every fixture the slip road's lanes are fed, at a diverge, only by the stem's lanes on its
        /// side (and fed into those at a merge), and every lane in has a way on and every lane out a way in.
        /// </summary>
        [TestCaseSource(nameof(Fixtures))]
        public void SlipRoadsTakeTheLanesOnTheirSide(string fixture)
        {
            ImportedJunction j = ImportedJunction.Of(fixture);
            var wrong = new List<string>();
            foreach (var (junction, fork, segments) in Forks(j))
            {
                var map = Mapping(j.Lanes, junction);
                bool diverge = fork.Kind == MotorwayForks.ForkKind.Diverge;
                int link = segments[fork.Link];
                float3 p = j.Lanes.Junctions[junction].Position;
                string at = string.Format(CultureInfo.InvariantCulture, "{0} at {1:0},{2:0}", fork.Kind, p.x, p.z);
                // The stem's lanes, ranked from the slip road's side.
                int n = fork.StemLanes;
                int FromLinkSide(int rank) => fork.LinkOnRight ? n - 1 - rank : rank;
                foreach (var m in map)
                {
                    bool toLink = diverge ? m.toSegment == link : m.fromSegment == link;
                    int stemRank = diverge ? m.fromRank : m.toRank;
                    int side = FromLinkSide(stemRank);
                    if (toLink && side >= fork.LinkShare) wrong.Add(at + ": stem lane " + stemRank + " to the slip road");
                    if (!toLink && side < fork.LinkShare - (fork.Shared ? 1 : 0)) wrong.Add(at + ": stem lane " + stemRank + " to the main road");
                }

                Unconnected(j, junction, fork, segments, wrong);
            }

            Assert.That(wrong, Is.Empty, string.Join("; ", wrong.Take(8)));
        }

        /// <summary>Adds to <paramref name="wrong"/> each car lane of a fork with no way on (lanes in) or no way in (lanes out).</summary>
        static void Unconnected(ImportedJunction j, int junction, MotorwayForks.Fork fork, int[] segments, List<string> wrong)
        {
            var map = Mapping(j.Lanes, junction);
            bool diverge = fork.Kind == MotorwayForks.ForkKind.Diverge;
            float3 p = j.Lanes.Junctions[junction].Position;
            string at = string.Format(CultureInfo.InvariantCulture, "{0} at {1:0},{2:0}", fork.Kind, p.x, p.z);
            foreach ((int segment, int lanes, bool incoming) in new[]
                     {
                         (segments[fork.Stem], fork.StemLanes, diverge), (segments[fork.Main], fork.MainLanes, !diverge), (segments[fork.Link], fork.LinkLanes, !diverge),
                     })
            {
                for (int r = 0; r < lanes; r++)
                {
                    bool found = incoming ? map.Any(m => m.fromSegment == segment && m.fromRank == r) : map.Any(m => m.toSegment == segment && m.toRank == r);
                    if (!found) wrong.Add(at + ": lane " + r + " of segment " + segment + (incoming ? " has no way on" : " has no way in"));
                }
            }
        }

        /// <summary>
        /// Forks whose stem bans lane changes (solid lines, a tunnel) still connect every lane: the fixtures have some. The
        /// routes through them are the route checks' (<see cref="JunctionFixtureTests"/>).
        /// </summary>
        [Test]
        public void ForksWithBannedChangesConnectEveryLane()
        {
            int banned = 0;
            var wrong = new List<string>();
            foreach (string name in ImportedJunction.Names())
            {
                ImportedJunction j = ImportedJunction.Of(name);
                foreach (var (junction, fork, segments) in AllForks(j))
                {
                    if (!StemBansChanges(j, junction, fork, segments)) continue;
                    banned++;
                    Unconnected(j, junction, fork, segments, wrong);
                }
            }

            Assert.That(banned, Is.GreaterThan(0), "the fixtures have forks in tunnels or behind solid lines");
            Assert.That(wrong, Is.Empty, string.Join("; ", wrong.Take(8)));
        }

        [Test]
        public void TheWeaveExitTakesTheKerbLane()
        {
            // The A5 at Oeiras: four lanes split into three and a one-lane off-ramp on the right. A solid line (change:lanes)
            // parts the two left lanes from the two right ones, so the left two keep a way to the off-ramp too.
            ImportedJunction j = ImportedJunction.Of("weave-a5-oeiras");
            var join = j.OsmJoins().Single(o => o.node == 258179009);
            int node = j.NodeNear(join.at, ImportedJunction.PlacedSnap); // junctions move with the roads (#1252)
            int junction = System.Array.FindIndex(j.Lanes.Junctions, x => x.Node == node);
            var (_, fork, segments) = AllForks(j).Single(f => f.junction == junction);
            Assert.That(fork.Kind, Is.EqualTo(MotorwayForks.ForkKind.Diverge));
            Assert.That(fork.LinkOnRight, Is.True);
            Assert.That((fork.StemLanes, fork.MainLanes, fork.LinkLanes, fork.LinkShare, fork.Shared), Is.EqualTo((4, 3, 1, 1, false)));
            var map = Mapping(j.Lanes, junction);
            Assert.That(map.Where(m => m.toSegment == segments[fork.Link]).Select(m => m.fromRank).OrderBy(r => r), Is.EqualTo(new[] { 0, 1, 3 }));
            Assert.That(map.Where(m => m.toSegment == segments[fork.Main]).Select(m => (m.fromRank, m.toRank)).OrderBy(x => x), Is.EqualTo(new[] { (0, 0), (1, 1), (2, 2) }));
        }

        static List<(int fromSegment, int fromRank, int toSegment, int toRank)> Mapping(LaneNetwork network, int junction)
        {
            NetJunction j = network.Junctions[junction];
            var result = new List<(int, int, int, int)>();
            for (int t = j.TurnStart; t < j.TurnStart + j.TurnCount; t++)
            {
                NetTurn turn = network.Turns[t];
                LaneType a = network.Lanes[turn.From].Type, b = network.Lanes[turn.To].Type;
                if (a != LaneType.Driving && a != LaneType.Bus || b != LaneType.Driving && b != LaneType.Bus) continue;
                result.Add((network.Lanes[turn.From].Segment, CarRank(network, turn.From), network.Lanes[turn.To].Segment, CarRank(network, turn.To)));
            }

            return result;
        }

        /// <summary>As <see cref="Rank"/>, over driving and bus lanes.</summary>
        static int CarRank(LaneNetwork network, int lane)
        {
            NetLane l = network.Lanes[lane];
            var same = new List<int>();
            for (int i = 0; i < network.Lanes.Length; i++)
            {
                NetLane o = network.Lanes[i];
                if (o.Segment == l.Segment && (o.Type == LaneType.Driving || o.Type == LaneType.Bus) && o.Direction == l.Direction && o.PocketParent < 0) same.Add(o.Index);
            }

            same.Sort();
            int k = same.IndexOf(l.Index);
            return l.Direction == LaneDirection.Forward ? k : same.Count - 1 - k;
        }

        // ---------------------------------------------------------------- roads side by side, and a split into one-way roads

        /// <summary>The car turns at a junction: from lane and to lane.</summary>
        static List<(int from, int to)> CarTurns(LaneNetwork network, int junction)
        {
            NetJunction j = network.Junctions[junction];
            var result = new List<(int, int)>();
            for (int t = j.TurnStart; t < j.TurnStart + j.TurnCount; t++)
            {
                NetTurn turn = network.Turns[t];
                if ((turn.Allowed & VehicleMask.Car) == 0) continue;
                LaneType a = network.Lanes[turn.From].Type, b = network.Lanes[turn.To].Type;
                if (a != LaneType.Driving && a != LaneType.Bus || b != LaneType.Driving && b != LaneType.Bus) continue;
                result.Add((turn.From, turn.To));
            }

            return result;
        }

        /// <summary>
        /// Lille, A1 and A25 (#1238): two, two and one lanes come up side by side into five at one node. Each lane runs on into
        /// the lane beside it, one to one, and no two turns cross.
        /// </summary>
        [Test]
        public void OneWayRoadsSideBySideRunOnLaneForLane()
        {
            ImportedJunction j = ImportedJunction.Of("slip-a1-a25-lille");
            int found = 0;
            for (int k = 0; k < j.Lanes.Junctions.Length; k++)
            {
                NetJunction junction = j.Lanes.Junctions[k];
                if (junction.ArmCount < 4) continue;
                // All arms one-way motorway or trunk, and all but one the same way, with as many lanes as that one.
                bool oneWay = true;
                int leavingCount = 0, leavingLanes = 0, comingLanes = 0;
                for (int a = 0; a < junction.ArmCount; a++)
                {
                    NetArm arm = j.Lanes.Arms[junction.ArmStart + a];
                    CrossSection section = j.Input.Segments[arm.Segment].Section;
                    oneWay &= MotorwayForks.OneWayCarriageway(arm.AtStart ? section : section.Reversed(), out int lanes, out bool leaving)
                        && (section.Class == RoadClass.Motorway || section.Class == RoadClass.Trunk);
                    if (leaving) leavingCount++;
                    if (leaving) leavingLanes += lanes;
                    else comingLanes += lanes;
                }

                if (!oneWay || leavingCount != 1 && leavingCount != junction.ArmCount - 1 || leavingLanes != comingLanes) continue;
                found++;
                var turns = CarTurns(j.Lanes, k);
                Assert.That(turns, Is.Not.Empty);
                foreach (var group in turns.GroupBy(t => t.from)) Assert.That(group.Count(), Is.EqualTo(1), "one way on from each lane");
                foreach (var group in turns.GroupBy(t => t.to)) Assert.That(group.Count(), Is.EqualTo(1), "one way in to each lane");
                Assert.That(CrossingPairs(j.Lanes, k), Is.Zero, "no two turns cross");
            }

            Assert.That(found, Is.GreaterThan(0), "the node where the roads come up side by side");
        }

        /// <summary>
        /// Strood, A2 (#1238, left-hand traffic): a two-way road splits into a road in and a road out onto a roundabout. A car
        /// coming in does not turn round the gore into the road out: it would turn back on itself through the split.
        /// </summary>
        [TestCase(TrafficSide.Left)]
        [TestCase(TrafficSide.Right)]
        public void NoCarTurnsRoundTheGoreWhereATwoWayRoadSplits(TrafficSide side)
        {
            ImportedJunction j = ImportedJunction.Of("split-a2-roundabout-strood", side);
            int splits = 0;
            for (int k = 0; k < j.Lanes.Junctions.Length; k++)
            {
                NetJunction junction = j.Lanes.Junctions[k];
                if (junction.ArmCount != 3) continue;
                int twoWay = -1;
                var oneWay = new List<int>();
                for (int a = 0; a < 3; a++)
                {
                    int segment = j.Lanes.Arms[junction.ArmStart + a].Segment;
                    CrossSection section = j.Input.Segments[segment].Section;
                    if (MotorwayRibbons.IsTwoWay(section)) twoWay = segment;
                    else if (MotorwayForks.OneWayCarriageway(section, out _, out _)) oneWay.Add(segment);
                }

                if (twoWay < 0 || oneWay.Count != 2) continue;
                splits++;
                foreach (var (from, to) in CarTurns(j.Lanes, k))
                {
                    Assert.That(j.Lanes.Lanes[from].Segment == j.Lanes.Lanes[to].Segment || oneWay.Contains(j.Lanes.Lanes[from].Segment) && oneWay.Contains(j.Lanes.Lanes[to].Segment), Is.False,
                        "from one one-way road round the gore into the other");
                }
            }

            Assert.That(splits, Is.GreaterThan(0), "the split");
        }
    }
}
