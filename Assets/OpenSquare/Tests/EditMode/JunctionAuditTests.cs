using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads.Audit;
using float3 = Unity.Mathematics.float3;
using LaneKind = OpenSquare.Core.Traffic.LaneKind;
using Polyline = OpenSquare.Core.Traffic.Polyline;
using TrafficNetwork = OpenSquare.Core.Traffic.TrafficNetwork;
using TrafficNetworkBuilder = OpenSquare.Core.Traffic.TrafficNetworkBuilder;
using TrafficTurnKind = OpenSquare.Core.Traffic.TurnKind;
using VehicleClasses = OpenSquare.Core.Traffic.VehicleClasses;

namespace OpenSquare.Tests
{
    /// <summary>The network audit's junction pass (#1188), without Unity: turn coverage, lane walks, route verdicts, the OSM graph, framing.</summary>
    public class JunctionAuditTests
    {
        static JunctionArm Arm(int lanesIn, int lanesOut, int roadClass = 4) => new JunctionArm(lanesIn, lanesOut, roadClass);

        static JunctionTurn Turn(int fromArm, int toArm, int fromLane = 0, int toLane = 0, params float[] path) =>
            new JunctionTurn(fromArm, toArm, fromLane, toLane, path.Length == 0 ? null : path);

        static List<string> Kinds(JunctionCoverage c) => c.Findings.Select(f => f.Kind).ToList();

        // ---------- which nodes are junctions ----------

        [Test]
        public void ThreeArmsAreAJunctionAndAPlainTwoArmNodeIsNot()
        {
            Assert.That(JunctionCoverage.IsJunction(new[] { Arm(2, 0), Arm(0, 2), Arm(0, 1) }), Is.True, "a diverge");
            Assert.That(JunctionCoverage.IsJunction(new[] { Arm(2, 2), Arm(2, 2) }), Is.False, "the road goes on as it was");
            Assert.That(JunctionCoverage.IsJunction(new[] { Arm(2, 2), Arm(3, 3) }), Is.True, "a lane more");
            Assert.That(JunctionCoverage.IsJunction(new[] { Arm(2, 2, 4), Arm(2, 2, 6) }), Is.True, "motorway becomes trunk road");
            // A footpath meeting a road at its end is no car junction.
            Assert.That(JunctionCoverage.IsJunction(new[] { Arm(1, 1), Arm(1, 1), Arm(0, 0) }), Is.False);
        }

        // ---------- coverage ----------

        [Test]
        public void AWorkingDivergeHasNoFindings()
        {
            // Arm 0 the motorway coming in, arm 1 it going on, arm 2 the exit.
            var arms = new[] { Arm(3, 0), Arm(0, 2), Arm(0, 1) };
            var turns = new[] { Turn(0, 1, 0, 10), Turn(0, 1, 1, 11), Turn(0, 2, 2, 20) };
            JunctionCoverage c = JunctionCoverage.Check(arms, turns);
            Assert.That(c.Findings, Is.Empty);
            Assert.That(c.Summary(), Is.EqualTo("0>1,2"));
            Assert.That(c.Pairs(16), Is.EqualTo(new List<(int, int)> { (0, 1), (0, 2) }));
        }

        [Test]
        public void AnArmCarsComeInByAndCannotLeaveIsFound()
        {
            var arms = new[] { Arm(2, 2), Arm(2, 2), Arm(1, 0) };
            var turns = new[] { Turn(0, 1), Turn(1, 0) };
            JunctionCoverage c = JunctionCoverage.Check(arms, turns);
            Assert.That(Kinds(c), Has.Member(JunctionCoverage.InNoWayOut));
            Assert.That(c.Summary(), Is.EqualTo("0>1 1>0 2>-"));
        }

        [Test]
        public void AnArmNoOtherArmReachesIsFoundEvenWithAUTurnIntoIt()
        {
            var arms = new[] { Arm(2, 0), Arm(0, 2), Arm(1, 1) };
            var turns = new[] { Turn(0, 1), Turn(2, 1), Turn(2, 2) };
            JunctionCoverage c = JunctionCoverage.Check(arms, turns);
            Assert.That(Kinds(c), Has.Member(JunctionCoverage.OutUnreached));
            Assert.That(Kinds(c), Has.No.Member(JunctionCoverage.InNoWayOut));
        }

        [Test]
        public void AUTurnAsTheOnlyWayOnIsFound()
        {
            var arms = new[] { Arm(1, 1), Arm(1, 1), Arm(1, 1) };
            var turns = new[] { Turn(0, 1), Turn(0, 2), Turn(1, 0), Turn(1, 2), Turn(2, 2) };
            JunctionCoverage c = JunctionCoverage.Check(arms, turns);
            Assert.That(Kinds(c), Has.Member(JunctionCoverage.UTurnOnly));
            Assert.That(c.Findings.Count(f => f.Kind == JunctionCoverage.UTurnOnly), Is.EqualTo(1));
            // The U-turn is asked about last.
            Assert.That(c.Pairs(16).Last(), Is.EqualTo((2, 2)));
            Assert.That(c.Pairs(2).Count, Is.EqualTo(2));
        }

        [Test]
        public void AOneWayJunctionAllInOrAllOutIsFound()
        {
            JunctionCoverage allIn = JunctionCoverage.Check(new[] { Arm(1, 0), Arm(2, 0), Arm(1, 0) }, new JunctionTurn[0]);
            Assert.That(Kinds(allIn), Has.Member(JunctionCoverage.AllIn));
            Assert.That(Kinds(allIn), Has.No.Member(JunctionCoverage.AllOut));
            JunctionCoverage allOut = JunctionCoverage.Check(new[] { Arm(0, 1), Arm(0, 2), Arm(0, 1) }, new JunctionTurn[0]);
            Assert.That(Kinds(allOut), Has.Member(JunctionCoverage.AllOut));
        }

        [Test]
        public void LanesOfOneApproachWhoseTurnsCrossAreFound()
        {
            // Two lanes side by side going north, x = 0 and x = 4; the left one turns to the right lane out and the right one to the left.
            JunctionTurn a = Turn(0, 1, 0, 10, 0f, 0f, 4f, 20f);
            JunctionTurn b = Turn(0, 1, 1, 11, 4f, 0f, 0f, 20f);
            JunctionCoverage c = JunctionCoverage.Check(new[] { Arm(2, 0), Arm(0, 2) }, new[] { a, b });
            Assert.That(Kinds(c), Has.Member(JunctionCoverage.TurnsCross));

            // Side by side through: no crossing.
            JunctionTurn straightA = Turn(0, 1, 0, 10, 0f, 0f, 0f, 20f);
            JunctionTurn straightB = Turn(0, 1, 1, 11, 4f, 0f, 4f, 20f);
            Assert.That(JunctionCoverage.CrossWithinApproach(straightA, straightB), Is.False);

            // Two lanes merging into one meet at its start, as they must.
            JunctionTurn merge = Turn(0, 1, 1, 10, 4f, 0f, 0f, 20f);
            Assert.That(JunctionCoverage.CrossWithinApproach(a, merge), Is.False);

            // Turns from different arms cross where the junction controls them.
            JunctionTurn other = Turn(2, 1, 5, 11, 4f, 0f, 0f, 20f);
            Assert.That(JunctionCoverage.CrossWithinApproach(a, other), Is.False);
        }

        // ---------- lane walks ----------

        /// <summary>
        /// A road east, A to B to C to D, 400 m each. At B a link leaves straight on in line with the road, which bends a
        /// little there; at C a link joins straight in line. With <paramref name="busOnly"/> both links are closed to cars
        /// (OSM's <c>motor_vehicle=no</c>, <c>psv=designated</c>), as their turns are not: the lane says who may use it.
        /// </summary>
        static (TrafficNetwork traffic, int first, int road, int last, int linkOff, int linkOn, int b) BusLinks(bool busOnly)
        {
            var net = new TrafficNetworkBuilder();
            int a = net.AddIntersection(new float3(0, 0, 0)), b = net.AddIntersection(new float3(400, 0, 0));
            int c = net.AddIntersection(new float3(800, 0, 0)), d = net.AddIntersection(new float3(1200, 0, 0));
            int off = net.AddIntersection(new float3(800, 0, 60)), on = net.AddIntersection(new float3(400, 0, -60));
            int first = net.AddLane(LaneKind.Driving, a, b, new Polyline(new float3(0, 0, 0), new float3(400, 0, 0)), 25f, 1);
            int road = net.AddLane(LaneKind.Driving, b, c, new Polyline(new float3(400, 0, 0), new float3(800, 0, 0)), 25f, 2);
            int last = net.AddLane(LaneKind.Driving, c, d, new Polyline(new float3(800, 0, 0), new float3(1200, 0, 0)), 25f, 3);
            int linkOff = net.AddLane(LaneKind.Driving, b, off, new Polyline(new float3(400, 0, 0), new float3(800, 0, 60)), 14f, 4);
            int linkOn = net.AddLane(LaneKind.Driving, on, c, new Polyline(new float3(400, 0, -60), new float3(800, 0, 0)), 14f, 5);
            net.AddTurn(first, linkOff, null, TrafficTurnKind.Straight);   // listed first, and straight on
            net.AddTurn(first, road, null, TrafficTurnKind.Right);
            net.AddTurn(linkOn, last, null, TrafficTurnKind.Straight);
            net.AddTurn(road, last, null, TrafficTurnKind.Left);
            if (busOnly)
            {
                net.SetLaneClosedTo(linkOff, VehicleClasses.Car | VehicleClasses.Lorry);
                net.SetLaneClosedTo(linkOn, VehicleClasses.Car | VehicleClasses.Lorry);
            }

            return (net.Build(), first, road, last, linkOff, linkOn, b);
        }

        [Test]
        public void ACarsWalkKeepsOffABusOnlyLink()
        {
            // Open to cars, the link straight on is the way on, and the way back: as before.
            (TrafficNetwork open, int first, int road, int last, int linkOff, int linkOn, int b) = BusLinks(busOnly: false);
            Assert.That(LaneWalk.NextCarLane(open, first, -1, upstream: false), Is.EqualTo(linkOff));
            Assert.That(LaneWalk.NextCarLane(open, last, -1, upstream: true), Is.EqualTo(linkOn));

            // Closed to cars, the road is: the walk ended 107 m into a bus link, where no car's route can end (Lisbon, #1238).
            (TrafficNetwork closed, _, _, _, _, _, _) = BusLinks(busOnly: true);
            Assert.That(LaneWalk.NextCarLane(closed, first, -1, upstream: false), Is.EqualTo(road));
            Assert.That(LaneWalk.NextCarLane(closed, last, -1, upstream: true), Is.EqualTo(road));
            var path = new List<int>();
            float walked = LaneWalk.Walk(first, 1000f, l => closed.Lanes[l].Length, l => LaneWalk.NextCarLane(closed, l, -1, false), 64, path);
            Assert.That(path, Is.EqualTo(new[] { first, road, last }));
            Assert.That(walked, Is.EqualTo(1200f).Within(0.5f));

            // On a bus link itself there is no way on for a car, and the junction walked away from is never walked through.
            Assert.That(LaneWalk.NextCarLane(closed, linkOff, -1, upstream: false), Is.EqualTo(-1));
            Assert.That(LaneWalk.NextCarLane(closed, first, b, upstream: false), Is.EqualTo(-1), "its turns are at the junction itself");
            Assert.That(LaneWalk.NextCarLane(closed, road, b, upstream: true), Is.EqualTo(-1));
        }

        [Test]
        public void AWalkStopsAtItsDistanceAtADeadEndAndAtALoop()
        {
            // 0 -> 1 -> 2 -> 3, each 400 m; 3 leads back to 1.
            var lengths = new[] { 400f, 400f, 400f, 400f };
            var path = new List<int>();
            float walked = LaneWalk.Walk(0, 1000f, l => lengths[l], l => l == 3 ? 1 : l + 1, 64, path);
            Assert.That(path, Is.EqualTo(new[] { 0, 1, 2 }));
            Assert.That(walked, Is.EqualTo(1200f));
            Assert.That(LaneWalk.StartAlong(walked, 400f, 1000f), Is.EqualTo(200f));
            Assert.That(LaneWalk.EndAlong(walked, 400f, 1000f), Is.EqualTo(200f));

            walked = LaneWalk.Walk(0, 5000f, l => lengths[l], l => l == 3 ? 1 : l + 1, 64, path);
            Assert.That(path, Is.EqualTo(new[] { 0, 1, 2, 3 }), "stops before going round again");
            Assert.That(walked, Is.EqualTo(1600f));
            Assert.That(LaneWalk.StartAlong(walked, 400f, 5000f), Is.EqualTo(0f), "short of the distance: from the far end");
            Assert.That(LaneWalk.EndAlong(walked, 400f, 5000f), Is.EqualTo(400f));

            walked = LaneWalk.Walk(2, 5000f, l => lengths[l], l => -1, 64, path);
            Assert.That(path, Is.EqualTo(new[] { 2 }));
            Assert.That(walked, Is.EqualTo(400f));
        }

        // ---------- route verdicts ----------

        [Test]
        public void RoutesAreJudgedForNoneLoopsAndDetours()
        {
            Assert.That(JunctionRoutes.Judge(false, 0, 2000, 0), Is.EqualTo(JunctionRoutes.None));
            Assert.That(JunctionRoutes.Judge(true, 2100, 2000, 1), Is.Null);
            Assert.That(JunctionRoutes.Judge(true, 2100, 2000, 2), Is.EqualTo(JunctionRoutes.Loops));
            Assert.That(JunctionRoutes.Judge(true, 6001, 2000, 1), Is.EqualTo(JunctionRoutes.Detour));
            Assert.That(JunctionRoutes.Judge(true, 5999, 2000, 1), Is.Null);
        }

        [Test]
        public void SampleRoutesAreFlaggedOnlyWhereOsmJoinsThem()
        {
            Assert.That(JunctionRoutes.JudgeSample(false, 0, 5000, true), Is.EqualTo(JunctionRoutes.SampleNone));
            Assert.That(JunctionRoutes.JudgeSample(false, 0, 5000, false), Is.Null, "OSM has no way either");
            Assert.That(JunctionRoutes.JudgeSample(true, 16000, 5000, true), Is.EqualTo(JunctionRoutes.SampleDetour));
            Assert.That(JunctionRoutes.JudgeSample(true, 4000, 300, true), Is.Null, "too near to judge");
        }

        [Test]
        public void PairOrderVisitsEveryOrderedPairOnceAndSpreadsEarly()
        {
            for (int n = 2; n <= 12; n++)
            {
                List<(int from, int to)> pairs = JunctionRoutes.PairOrder(n).ToList();
                Assert.That(pairs.Count, Is.EqualTo(n * (n - 1)));
                Assert.That(pairs.Distinct().Count(), Is.EqualTo(pairs.Count));
                Assert.That(pairs.All(p => p.from != p.to && p.from >= 0 && p.to >= 0 && p.from < n && p.to < n), Is.True);
            }

            // The first tenth of 200 points' pairs comes from far more than one or two sources.
            List<(int from, int to)> first = JunctionRoutes.PairOrder(200).Take(3980).ToList();
            Assert.That(first.Select(p => p.from).Distinct().Count(), Is.GreaterThan(150));
            Assert.That(JunctionRoutes.PairOrder(1), Is.Empty);
        }

        [Test]
        public void SpreadPicksEvenlyAndAllWhenThereAreFew()
        {
            Assert.That(JunctionRoutes.Spread(10, 20), Is.EqualTo(Enumerable.Range(0, 10)));
            Assert.That(JunctionRoutes.Spread(100, 4), Is.EqualTo(new[] { 0, 25, 50, 75 }));
            Assert.That(JunctionRoutes.Spread(0, 4), Is.Empty);
        }

        // ---------- the OSM graph ----------

        [Test]
        public void OsmReachFollowsOneWaysAndJoinsNearEnds()
        {
            var g = new OsmRoadGraph(1.5f);
            g.Add(0f, 0f, 100f, 0f, true, false, false); // one way east
            g.Add(100.5f, 0.4f, 200f, 0f, true, true, false); // two way, its end a hair off
            g.Add(300f, 0f, 400f, 0f, true, true, false); // apart
            Assert.That(g.NodeCount, Is.EqualTo(5));
            int a = g.Nearest(0f, 0f, 2f), c = g.Nearest(200f, 0f, 2f), far = g.Nearest(400f, 0f, 2f);
            Assert.That(g.Reach(a)[c], Is.True);
            Assert.That(g.Reach(c)[a], Is.False, "against the one way");
            Assert.That(g.Reach(a)[far], Is.False);
            Assert.That(g.Nearest(50f, 50f, 5f), Is.EqualTo(-1));
        }

        [Test]
        public void ExitsAndEntriesAreSlipRoadEndsOnAnotherRoadOrAtTheEdge()
        {
            var g = new OsmRoadGraph();
            g.Add(0f, 0f, 500f, 0f, true, false, false); // the motorway, split where the exit leaves it
            g.Add(500f, 0f, 1000f, 0f, true, false, false);
            g.Add(500f, 0f, 600f, 100f, true, false, true); // exit ramp off it at 500,0
            g.Add(600f, 100f, 700f, 200f, true, false, true); // ramp goes on (link to link: not an exit)
            g.Add(700f, 200f, 800f, 200f, true, true, false); // meets a local road at 700,200
            g.Add(950f, 500f, 999f, 500f, true, false, true); // a ramp cut by the map's edge at x 1000
            List<int> ends = g.ExitsAndEntries(0f, -1000f, 1000f, 1000f, 50f);
            var at = ends.Select(n => (g.X(n), g.Z(n))).ToList();
            Assert.That(at, Has.Member((500f, 0f)));
            Assert.That(at, Has.Member((700f, 200f)));
            Assert.That(at, Has.Member((999f, 500f)));
            Assert.That(at, Has.No.Member((600f, 100f)));
            Assert.That(at.Count, Is.EqualTo(3));
        }

        // ---------- pictures and the table ----------

        [Test]
        public void FramingFitsTheJunctionAndLooksBackDownTheArm()
        {
            // At 60 degrees, half is 30: tan 30 = 0.577.
            Assert.That(JunctionFraming.DistanceFor(100f, 60f), Is.EqualTo(173.2f).Within(0.1f));
            Assert.That(JunctionFraming.YawLookingBack(0f, 1f), Is.EqualTo(180f).Within(0.01f).Or.EqualTo(-180f).Within(0.01f), "an arm north: look south");
            Assert.That(JunctionFraming.YawLookingBack(1f, 0f), Is.EqualTo(-90f).Within(0.01f), "an arm east: look west");
            Assert.That(JunctionFraming.Name(7, 1234.4f, -56.6f), Is.EqualTo("0007-1234_-57"));
        }

        [Test]
        public void PictureSizeIsReadOrRefused()
        {
            Assert.That(JunctionFraming.TryParseSize("1280x720", out int w, out int h), Is.True);
            Assert.That((w, h), Is.EqualTo((1280, 720)));
            Assert.That(JunctionFraming.TryParseSize("0", out w, out h), Is.True);
            Assert.That(w, Is.EqualTo(0));
            Assert.That(JunctionFraming.TryParseSize("12x720", out _, out _), Is.False);
            Assert.That(JunctionFraming.TryParseSize("big", out _, out _), Is.False);
            Assert.That(JunctionFraming.TryParseSize(null, out _, out _), Is.False);
        }

        [Test]
        public void ATableLineHasElevenColumnsAndSortedFindings()
        {
            string line = JunctionTsv.Line(3, 1201, 10f, 2f, -5f, new[] { JunctionTsv.Arm("core.motorway", "Motorway", 3, 0), JunctionTsv.Arm("core.ramp", "Motorway", 0, 1) },
                "bridge", "0>1", JunctionTsv.Routes(1, 0, 1, 0, 0), new[] { JunctionRoutes.None, JunctionCoverage.OutUnreached });
            string[] columns = line.Split('\t');
            Assert.That(columns.Length, Is.EqualTo(JunctionTsv.Header.Split('\t').Length));
            Assert.That(columns[6], Is.EqualTo("core.motorway/Motorway/3+0/oneway | core.ramp/Motorway/0+1/oneway"));
            Assert.That(columns[10], Is.EqualTo("junction-out-unreached;junction-route-none"));
            Assert.That(JunctionTsv.Routes(0, 0, 0, 0, 0), Is.EqualTo("-"));
        }
    }
}
