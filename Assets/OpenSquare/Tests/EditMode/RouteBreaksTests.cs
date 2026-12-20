using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads.Audit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The network audit's truth about failed routes (#1240) and its fixed checks (#1216), without Unity: the edge-based
    /// OSM graph, the lane search, where a route breaks and why, the tables, turns that cross by lane order, gores,
    /// arm walks that stop short, curves read over 40 m.
    /// </summary>
    public class RouteBreaksTests
    {
        // ---------- the OSM graph ----------

        [Test]
        public void TheOsmGraphMakesNoUTurnButAtADeadEnd()
        {
            // A to B two-way; B on to C one way. Arriving at B from A, the way back to A is a U-turn: not taken.
            var g = new OsmRoadGraph();
            g.Add(0f, 0f, 100f, 0f, true, true, false);
            g.Add(100f, 0f, 200f, 0f, true, false, false);
            int a = g.Nearest(0f, 0f, 2f), b = g.Nearest(100f, 0f, 2f);
            int[] search = g.Search(a);
            int back = Enumerable.Range(0, g.EdgeCount).Single(e => g.EdgeFrom(e) == b && g.EdgeTo(e) == a);
            Assert.That(search[back], Is.EqualTo(-1), "no U-turn where the road goes on");

            // A to B two-way and B a dead end: turning round is the only way on.
            var dead = new OsmRoadGraph();
            dead.Add(0f, 0f, 100f, 0f, true, true, false);
            int da = dead.Nearest(0f, 0f, 2f), db = dead.Nearest(100f, 0f, 2f);
            int[] deadSearch = dead.Search(da);
            int deadBack = Enumerable.Range(0, dead.EdgeCount).Single(e => dead.EdgeFrom(e) == db && dead.EdgeTo(e) == da);
            Assert.That(deadSearch[deadBack], Is.GreaterThanOrEqualTo(0), "the dead end turns round");
        }

        [Test]
        public void ASecondReachLeavesOutRefusedPiecesAndAPathFollowsThePieces()
        {
            // A, B, C, D in a line, one way east; B to C refused. Around it, B to E to C, also one way.
            var g = new OsmRoadGraph();
            g.Add(0f, 0f, 100f, 0f, true, false, false, way: 1);
            g.Add(100f, 0f, 200f, 0f, true, false, false, refused: true, way: 2);
            g.Add(200f, 0f, 300f, 0f, true, false, false, way: 3);
            int a = g.Nearest(0f, 0f, 2f), c = g.Nearest(200f, 0f, 2f), d = g.Nearest(300f, 0f, 2f);
            Assert.That(g.Reach(a)[d], Is.True, "OSM joins them");
            Assert.That(g.Reach(a, skipRefused: true)[d], Is.False, "only through the refused piece");
            List<int> path = g.PathTo(g.Search(a), d);
            Assert.That(path.Select(g.EdgeWay), Is.EqualTo(new long[] { 1, 2, 3 }));
            Assert.That(g.PathTo(g.Search(a, skipRefused: true), d), Is.Null);

            g.Add(100f, 0f, 150f, 50f, true, false, false, way: 4);
            g.Add(150f, 50f, 200f, 0f, true, false, false, way: 5);
            List<int> around = g.PathTo(g.Search(a, skipRefused: true), d);
            Assert.That(around.Select(g.EdgeWay), Is.EqualTo(new long[] { 1, 4, 5, 3 }));
            Assert.That(g.EdgeFrom(around[0]), Is.EqualTo(a));
            Assert.That(g.EdgeTo(around[3]), Is.EqualTo(d));
            Assert.That(g.Reach(c)[a], Is.False, "against the one way");
        }

        [Test]
        public void AGoreIsThreeOneWayPiecesOneInTwoOutOrTwoInOneOut()
        {
            var g = new OsmRoadGraph();
            g.Add(0f, 0f, 100f, 0f, true, false, false); // the motorway in
            g.Add(100f, 0f, 200f, 0f, true, false, false); // on
            g.Add(100f, 0f, 200f, 30f, true, false, true); // the exit
            Assert.That(g.IsGore(g.Nearest(100f, 0f, 2f)), Is.True);
            g.Add(100f, 0f, 100f, -100f, true, true, false); // a two-way road too: no gore
            Assert.That(g.IsGore(g.Nearest(100f, 0f, 2f)), Is.False);
        }

        // ---------- the lane search ----------

        [Test]
        public void TheLaneSearchSaysWhichSourceReachedEachLane()
        {
            // 0 -> 1 -> 2, 3 -> 2, 4 alone.
            var graph = new DirectedGraph(5, new List<int> { 0, 1, 3 }, new List<int> { 1, 2, 2 });
            int[] root = graph.ReachFrom(new List<int> { 0, 3 });
            Assert.That(root, Is.EqualTo(new[] { 0, 0, 3, 3, -1 }), "2 is reached from 3 first: one step against two");
            Assert.That(graph.ReachFrom(new List<int>()), Is.All.EqualTo(-1));
        }

        // ---------- where a route breaks and why ----------

        [Test]
        public void TheCutIsJustPastTheLastPieceReached()
        {
            Assert.That(RouteBreaks.FirstCut(new[] { true, true, false, false }), Is.EqualTo(2));
            Assert.That(RouteBreaks.FirstCut(new[] { false, false }), Is.EqualTo(0), "cut at the start");
            Assert.That(RouteBreaks.FirstCut(new[] { true, false, true, false }), Is.EqualTo(3), "a piece missed by the lane match is passed over");
            Assert.That(RouteBreaks.FirstCut(new[] { true, true }), Is.EqualTo(-1), "the lanes follow OSM to the end");
        }

        [Test]
        public void NoRoutePassesAPieceTheImportBuiltNothingOf()
        {
            // #1248: a 14 m piece refused at a gore, its points by the lanes of the gore's other arms; the pieces after it
            // by a road beside them. Those lanes are not the route's: it is cut at the refused piece.
            var none = new[] { false, false, false, false };
            Assert.That(RouteBreaks.FirstCut(new[] { true, true, true, false }, new[] { false, true, false, false }), Is.EqualTo(1));
            Assert.That(RouteBreaks.FirstCut(new[] { true, false, true, true }, new[] { false, false, true, false }), Is.EqualTo(1), "cut before it when the lanes stop sooner");
            Assert.That(RouteBreaks.FirstCut(new[] { true, true, true, true }, new[] { true, false, false, false }), Is.EqualTo(0), "at the start");
            Assert.That(RouteBreaks.FirstCut(new[] { true, false, true, false }, none), Is.EqualTo(3), "with every piece built, as before");
            Assert.That(RouteBreaks.FirstCut(new[] { true, true, true, true }, none), Is.EqualTo(-1));

            // Lanes on all its points are another road's: refused, not a join lost.
            BreakEvidence e = Built();
            e.Joined = false;
            e.Refusal = "TooSteep";
            e.Unbuilt = true;
            Assert.That(RouteBreaks.Classify(e), Is.EqualTo(BreakCause.RefusedPiece));
            e.OsmGore = true;
            e.OsmArms = 3;
            e.GameArms = 2;
            Assert.That(RouteBreaks.Classify(e), Is.EqualTo(BreakCause.OneSidedGore), "at a gore the game has two arms of");
            e = Built();
            e.Joined = false;
            Assert.That(RouteBreaks.Classify(e), Is.EqualTo(BreakCause.LostJoin), "built, and still not joined");
        }

        static BreakEvidence Built() => new BreakEvidence { Carried = 3, Samples = 3, OsmArms = 2, GameArms = 2, Joined = true };

        [Test]
        public void EachCauseIsNamedFromWhatLiesThere()
        {
            BreakEvidence e = Built();
            Assert.That(RouteBreaks.Classify(e), Is.EqualTo(BreakCause.MissingTurn));

            e = Built();
            e.SiblingTurns = true;
            Assert.That(RouteBreaks.Classify(e), Is.EqualTo(BreakCause.MissingLaneChange));

            e = Built();
            e.Joined = false;
            Assert.That(RouteBreaks.Classify(e), Is.EqualTo(BreakCause.LostJoin));

            e = Built();
            e.Carried = 0;
            e.Refusal = "Pier";
            Assert.That(RouteBreaks.Classify(e), Is.EqualTo(BreakCause.RefusedPiece));

            e.Refusal = "Duplicate";
            Assert.That(RouteBreaks.Classify(e), Is.EqualTo(BreakCause.SkippedDuplicate));

            e.Refusal = null;
            e.OppositeLanes = true;
            Assert.That(RouteBreaks.Classify(e), Is.EqualTo(BreakCause.SkippedDuplicate), "not built, a road the other way on it");

            e.OppositeLanes = false;
            Assert.That(RouteBreaks.Classify(e), Is.EqualTo(BreakCause.Unknown));

            e.Carried = 1;
            Assert.That(RouteBreaks.Classify(e), Is.EqualTo(BreakCause.PartialBuild));

            // A diverge in OSM, and the game's node has two of its three arms: one-sided, whatever was refused there.
            e = Built();
            e.Carried = 0;
            e.Refusal = "TooSteep";
            e.OsmGore = true;
            e.OsmArms = 3;
            e.GameArms = 2;
            Assert.That(RouteBreaks.Classify(e), Is.EqualTo(BreakCause.OneSidedGore));
            Assert.That(RouteBreaks.Names.Length, Is.EqualTo(System.Enum.GetValues(typeof(BreakCause)).Length));
        }

        [Test]
        public void BreaksAreOneRowAPlaceAndCauseRankedByRoutesCut()
        {
            var table = new RouteBreakTable();
            for (int i = 0; i < 3; i++) table.Cut(7, BreakCause.LostJoin, () => new RouteBreak { X = 50f, Z = 5f, Node = 12, WayBefore = 100, WayAfter = 101 });
            table.Cut(9, BreakCause.RefusedPiece, () => new RouteBreak { X = 10f, Z = 5f, Detail = "refused\there" });
            table.Cut(7, BreakCause.MissingTurn, () => new RouteBreak { X = 50f, Z = 5f });
            List<RouteBreak> ranked = table.Ranked();
            Assert.That(ranked.Count, Is.EqualTo(3));
            Assert.That(ranked[0].Cause, Is.EqualTo(BreakCause.LostJoin));
            Assert.That(ranked[0].RoutesCut, Is.EqualTo(3));
            Assert.That(ranked[1].X, Is.EqualTo(10f), "ties west to east");
            string[] columns = RouteBreakTable.Line(1, ranked[1]).Split('\t');
            Assert.That(columns.Length, Is.EqualTo(RouteBreakTable.Header.Split('\t').Length));
            Assert.That(columns[3], Is.EqualTo("refused-piece"));
            Assert.That(columns[10], Is.EqualTo("-"), "the QA tool's column, empty until #1241");
            Assert.That(table.RoutesByCause()[(int)BreakCause.LostJoin], Is.EqualTo(3));
        }

        [Test]
        public void TheSummaryAttributesEveryFailedRoute()
        {
            var a = new RouteAttribution();
            a.Add(RouteOutcome.Found);
            a.Add(RouteOutcome.Pathfinder);
            a.Add(RouteOutcome.PathfinderHierarchy);
            a.Add(RouteOutcome.Network, BreakCause.LostJoin);
            a.Add(RouteOutcome.Network, BreakCause.LostJoin);
            a.Add(RouteOutcome.Refused, BreakCause.RefusedPiece);
            Assert.That(a.Joined, Is.EqualTo(6));
            Assert.That(a.NetworkCause(BreakCause.LostJoin), Is.EqualTo(2));
            string text = string.Join("\n", a.Lines());
            Assert.That(text, Does.Contain("routes OSM joins: 6; found 1"));
            Assert.That(text, Does.Contain("pathfinder at fault (the lanes join): 2"));
            Assert.That(text, Does.Contain("lost-join"));
            Assert.That(text, Does.Contain("refused (OSM joins them only through pieces the import refused): 1"));
            Assert.That(text, Does.Contain("#1241"));
        }

        [Test]
        public void ARouteFoundWhereOsmHasNoWayIsNotAmongTheRoutesOsmJoins()
        {
            // Round 2 of #1238 found 108 Pontinha routes, more than the 101 pairs OSM joins there: some ran through a trunk road joined to
            // the slip road it crosses on another level. When the import stopped making that join, the routes "OSM joins" fell with it.
            var a = new RouteAttribution();
            a.AddFound(true);
            a.AddFound(true);
            a.AddFound(false);
            a.Add(RouteOutcome.Network, BreakCause.LostJoin);
            Assert.That(a.Joined, Is.EqualTo(3), "two found and one cut; not the one OSM has no way for");
            Assert.That(a.Count(RouteOutcome.Found), Is.EqualTo(2));
            Assert.That(a.FoundOsmNone, Is.EqualTo(1));
            string text = string.Join("\n", a.Lines());
            Assert.That(text, Does.Contain("routes OSM joins: 3; found 2 (66.7 %)"));
            Assert.That(text, Does.Contain("found where OSM has no way (through joins OSM does not have, not counted above): 1"));
        }

        [Test]
        public void RoutesPerSegmentCountEachSegmentOnceARoute()
        {
            var routes = new SegmentRoutes(4);
            routes.AddRoute(new[] { 0, 1, 1, 2, -1, 9 });
            routes.AddRoute(new[] { 1 });
            routes.AddCut(3);
            Assert.That(routes.Routes(1), Is.EqualTo(2));
            Assert.That(routes.Routes(2), Is.EqualTo(1));
            Assert.That(routes.Cut(3), Is.EqualTo(1));
            (long mainline, long link, int mainlineSegments, int linkSegments) = routes.Totals(s => s == 1 ? true : s == 0 ? false : (bool?)null);
            Assert.That((mainline, link, mainlineSegments, linkSegments), Is.EqualTo((1L, 2L, 1, 1)));
            Assert.That(SegmentRoutes.Line(5, 1f, 2f, "Motorway", true, 2, 0).Split('\t')[4], Is.EqualTo("link"));
            Assert.That(SegmentRoutes.Kind(false), Is.EqualTo("mainline"));
            Assert.That(SegmentRoutes.Kind(null), Is.EqualTo("?"));
        }

        [Test]
        public void LaneIslandsAreOneLine()
        {
            var islands = new IslandTally();
            islands.Add("sink", 3, true);
            islands.Add("isolated", 1, true);
            islands.Add("sink", 7, false);
            string line = islands.Line("car");
            Assert.That(line, Does.StartWith("Lane islands, car: 3 parts off the largest, 11 lane ends in them, 2 by a dead end"));
            Assert.That(line, Does.Contain("1 isolated; 2 sink"));
            Assert.That(line, Does.Contain("the biggest 7, 3, 1 lane ends"));
            Assert.That(line, Does.Not.Contain("\n"));
        }

        [Test]
        public void ThePointGridFindsPointsByPlaceAndHeading()
        {
            var grid = new AuditPointGrid(20f);
            grid.Add(0f, 0f, 1f, 0f, 1); // east
            grid.Add(3f, 0f, -1f, 0f, 2); // west
            grid.Add(50f, 0f, 1f, 0f, 3);
            var ids = new List<int>();
            grid.Near(1f, 0f, 9f, ids);
            Assert.That(ids, Is.EquivalentTo(new[] { 1, 2 }));
            grid.Near(1f, 0f, 9f, ids, 1f, 0f, 0.7f);
            Assert.That(ids, Is.EqualTo(new[] { 1 }), "only the one running east");
            Assert.That(grid.Nearest(2.6f, 0f, 5f), Is.EqualTo(2));
            Assert.That(grid.Nearest(30f, 30f, 5f), Is.EqualTo(-1));
        }

        // ---------- the junction pass ----------

        static float[] Path(params float[] xz) => xz;

        [Test]
        public void AThreeLaneSplitIntoTwoAndTwoIsNotACrossing()
        {
            // Going north (+z), lanes at x -4, 0 and 4. Two arms: the left one north-west, the right one north-east, two lanes each.
            // The middle lane feeds both. The left lane's curve swings out right before it turns left, so the curves touch.
            var turns = new List<JunctionTurn>
            {
                new JunctionTurn(0, 1, 0, 10, Path(-4f, 0f, 2f, 10f, -10f, 40f)), // left lane to the left arm's left lane
                new JunctionTurn(0, 1, 1, 11, Path(0f, 0f, 0f, 20f, -6f, 40f)), // middle to the left arm's right lane
                new JunctionTurn(0, 2, 1, 20, Path(0f, 0f, 0f, 20f, 6f, 40f)), // middle to the right arm's left lane
                new JunctionTurn(0, 2, 2, 21, Path(4f, 0f, 4f, 20f, 10f, 40f)), // right lane to the right arm's right lane
            };
            Assert.That(JunctionCoverage.CrossWithinApproach(turns[0], turns[1]), Is.False, "the curves cross, the lanes keep their order");
            JunctionCoverage c = JunctionCoverage.Check(new[] { new JunctionArm(3, 0), new JunctionArm(0, 2), new JunctionArm(0, 2) }, turns);
            Assert.That(c.Findings.Select(f => f.Kind).ToList(), Has.No.Member(JunctionCoverage.TurnsCross));

            // Lanes that do swap sides still cross.
            var swap = new JunctionTurn(0, 1, 2, 10, Path(4f, 0f, -1f, 20f, -10f, 40f));
            Assert.That(JunctionCoverage.CrossWithinApproach(turns[1], swap), Is.True);
            Assert.That(JunctionCoverage.SwapSides(turns[1].Path, swap.Path), Is.True);
        }

        [Test]
        public void GoresAndPlainJoinsAreTold()
        {
            Assert.That(JunctionCoverage.IsGore(new[] { new JunctionArm(3, 0), new JunctionArm(0, 2), new JunctionArm(0, 1) }), Is.True, "a diverge");
            Assert.That(JunctionCoverage.IsGore(new[] { new JunctionArm(2, 0), new JunctionArm(1, 0), new JunctionArm(0, 3) }), Is.True, "a merge");
            Assert.That(JunctionCoverage.IsGore(new[] { new JunctionArm(2, 2), new JunctionArm(0, 2), new JunctionArm(1, 0) }), Is.False, "a two-way arm");
            Assert.That(JunctionCoverage.IsGore(new[] { new JunctionArm(1, 0), new JunctionArm(1, 0), new JunctionArm(1, 0) }), Is.False, "all in");
            Assert.That(JunctionCoverage.IsPlainJoin(new[] { new JunctionArm(2, 2, 4), new JunctionArm(2, 2, 4) }), Is.True);
            Assert.That(JunctionCoverage.IsPlainJoin(new[] { new JunctionArm(2, 2, 4), new JunctionArm(3, 3, 4) }), Is.False, "the pass's own junction");
            Assert.That(JunctionCoverage.IsPlainJoin(new[] { new JunctionArm(2, 2), new JunctionArm(2, 2), new JunctionArm(1, 1) }), Is.False);
        }

        [Test]
        public void AWalkSaysWhyItStoppedShort()
        {
            var lengths = new[] { 400f, 400f, 400f, 400f };
            var path = new List<int>();
            LaneWalk.Walk(0, 1000f, l => lengths[l], l => l + 1, 64, path, out WalkStop stop);
            Assert.That(stop, Is.EqualTo(WalkStop.Far));
            LaneWalk.Walk(2, 5000f, l => lengths[l], l => l == 3 ? -1 : l + 1, 64, path, out stop);
            Assert.That(stop, Is.EqualTo(WalkStop.DeadEnd));
            LaneWalk.Walk(0, 5000f, l => lengths[l], l => l == 3 ? 1 : l + 1, 64, path, out stop);
            Assert.That(stop, Is.EqualTo(WalkStop.Loop));
            LaneWalk.Walk(0, 5000f, l => lengths[l], l => l == 3 ? 1 : l + 1, 2, path, out stop);
            Assert.That(stop, Is.EqualTo(WalkStop.MaxLanes));
            Assert.That(LaneWalk.Why(WalkStop.DeadEnd), Does.Contain("dead end"));
        }

        // ---------- curves ----------

        [Test]
        public void ACurveIsReadOver40MetresAsTheImportReadsIt()
        {
            // A quarter circle of 100 m: about its own radius.
            const float k = 0.5523f * 100f;
            var arc = new AuditCurve(new AuditVec(0f, 0f, 0f), new AuditVec(k, 0f, 0f), new AuditVec(100f, 0f, 100f - k), new AuditVec(100f, 0f, 100f));
            Assert.That(AuditGeometry.ImportRadius(arc), Is.EqualTo(100f).Within(3f));

            // A curve with a tight spot near one end (its handle almost on its end): the tightest point is far tighter
            // than the 40 m of road around it.
            var hooked = new AuditCurve(new AuditVec(0f, 0f, 0f), new AuditVec(2f, 0f, 0.5f), new AuditVec(30f, 0f, 60f), new AuditVec(60f, 0f, 120f));
            Assert.That(AuditGeometry.ImportRadius(hooked), Is.GreaterThan(AuditGeometry.MinRadius(hooked)));
            Assert.That(AuditGeometry.ImportRadius(AuditCurve.Line(new AuditVec(0f, 0f, 0f), new AuditVec(100f, 0f, 0f))), Is.EqualTo(float.PositiveInfinity));
        }
    }
}
