using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Terrain.Import;

namespace OpenSquare.Tests
{
    /// <summary>The road and rail network audit's checks (#1098), without Unity: geometry, crossings, lane islands, clusters, layers.</summary>
    public class NetworkAuditTests
    {
        static AuditVec V(float x, float z, float y = 0f) => new AuditVec(x, y, z);

        static AuditCurve Line(float x0, float z0, float x1, float z1, float y0 = 0f, float y1 = 0f) =>
            AuditCurve.Line(V(x0, z0, y0), V(x1, z1, y1));

        // ---------- geometry ----------

        [Test]
        public void AStraightLineHasNoRadiusAndDoesNotOverlapItself()
        {
            AuditCurve line = Line(0f, 0f, 100f, 0f);
            Assert.That(float.IsPositiveInfinity(AuditGeometry.MinRadius(line)), Is.True);
            Assert.That(AuditGeometry.SelfOverlaps(line), Is.False);
            Assert.That(line.Length(), Is.EqualTo(100f).Within(0.01f));
        }

        [Test]
        public void AQuarterCircleHasItsRadius()
        {
            // The usual cubic for a quarter circle of radius 50.
            const float r = 50f, k = 0.5523f * r;
            var arc = new AuditCurve(V(r, 0f), V(r, k), V(k, r), V(0f, r));
            Assert.That(AuditGeometry.MinRadius(arc, 64), Is.EqualTo(r).Within(1f));
            Assert.That(AuditGeometry.SelfOverlaps(arc), Is.False);
        }

        [Test]
        public void ALoopAndACuspOverlapThemselves()
        {
            // Control points crossed over: the curve makes a loop on the plan.
            var loop = new AuditCurve(V(0f, 0f), V(100f, 100f), V(0f, 100f), V(100f, 0f));
            Assert.That(AuditGeometry.SelfOverlaps(loop), Is.True);
            // Goes out and comes back along itself.
            var back = new AuditCurve(V(0f, 0f), V(100f, 0f), V(100f, 0f), V(10f, 0f));
            Assert.That(AuditGeometry.SelfOverlaps(back), Is.True);
        }

        [Test]
        public void NaNIsNotFinite()
        {
            var bad = new AuditCurve(V(0f, 0f), V(float.NaN, 0f), V(1f, 0f), V(2f, 0f));
            Assert.That(bad.IsFinite, Is.False);
            Assert.That(Line(0f, 0f, 1f, 1f).IsFinite, Is.True);
        }

        [Test]
        public void SteepestGradeIsOverTheWindow()
        {
            // 100 m rising 5 m evenly, with a 1 m step over 2 m in the middle: 5 % over 20 m windows, the step averaged out.
            var points = new List<AuditVec>();
            for (int i = 0; i <= 50; i++)
            {
                float x = i * 2f;
                points.Add(V(x, 0f, x * 0.05f + (i >= 25 ? 1f : 0f)));
            }

            float grade = AuditGeometry.SteepestGrade(points, 20f);
            Assert.That(grade, Is.GreaterThan(0.05f));
            Assert.That(grade, Is.LessThan(0.05f + 1f / 20f + 0.001f));
            Assert.That(AuditGeometry.SteepestGrade(new[] { V(0f, 0f, 0f), V(10f, 0f, 1f) }, 20f), Is.EqualTo(0.1f).Within(1e-4f), "shorter than the window: end to end");
            Assert.That(AuditGeometry.SteepestGrade(new[] { V(0f, 0f, 0f) }, 20f), Is.EqualTo(0f));
        }

        [Test]
        public void ArmAnglesAndDeflection()
        {
            // A cross: 90 degrees between neighbours.
            Assert.That(AuditGeometry.MinArmAngle(new[] { 1f, 0f, -1f, 0f }, new[] { 0f, 1f, 0f, -1f }), Is.EqualTo(90f).Within(0.01f));
            // Two arms 10 degrees apart, and a third opposite.
            float a = 10f * (float)System.Math.PI / 180f;
            Assert.That(AuditGeometry.MinArmAngle(new[] { 1f, (float)System.Math.Cos(a), -1f }, new[] { 0f, (float)System.Math.Sin(a), 0f }),
                Is.EqualTo(10f).Within(0.01f));
            // One arm, or arms with no direction: nothing to measure.
            Assert.That(AuditGeometry.MinArmAngle(new[] { 1f, 0f }, new[] { 0f, 0f }), Is.EqualTo(360f));
            // Straight through a node of two: no deflection; a right angle: 90.
            Assert.That(AuditGeometry.Deflection(1f, 0f, -1f, 0f), Is.EqualTo(0f).Within(0.01f));
            Assert.That(AuditGeometry.Deflection(1f, 0f, 0f, 1f), Is.EqualTo(90f).Within(0.01f));
        }

        [Test]
        public void EndDirectionsPointIntoTheSegment()
        {
            AuditCurve line = Line(0f, 0f, 0f, 50f);
            line.StartDirectionXZ(out float sx, out float sz);
            line.EndDirectionXZ(out float ex, out float ez);
            Assert.That(sz, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(ez, Is.EqualTo(-1f).Within(1e-4f));
            Assert.That(sx, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(ex, Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void SamplesKeepToTheirStep()
        {
            var into = new List<AuditVec>();
            Assert.That(AuditGeometry.Sample(Line(0f, 0f, 100f, 0f), 100f, 10f, 2, 64, into), Is.EqualTo(11));
            Assert.That(into.Last().X, Is.EqualTo(100f).Within(1e-3f));
            into.Clear();
            Assert.That(AuditGeometry.Sample(Line(0f, 0f, 1f, 0f), 1f, 10f, 2, 64, into), Is.EqualTo(2), "a short segment still has both ends");
            into.Clear();
            Assert.That(AuditGeometry.Sample(Line(0f, 0f, 10000f, 0f), 10000f, 10f, 2, 24, into), Is.EqualTo(24), "at most max");
        }

        // ---------- crossings ----------

        static AuditPolylines Lines(params (AuditCurve curve, int start, int end, bool carried)[] segments)
        {
            var lines = new AuditPolylines();
            foreach ((AuditCurve curve, int start, int end, bool carried) in segments)
            {
                var points = new List<AuditVec>();
                AuditGeometry.Sample(curve, curve.Length(), 10f, 2, 32, points);
                lines.Add(points, points.Select(_ => carried).ToList(), start, end);
            }

            return lines;
        }

        [Test]
        public void TwoRoadsCrossingWithNoNodeAreFoundOnce()
        {
            // A long east-west road over several cells and a north-south one crossing it at (250, 0), both on the ground.
            AuditPolylines lines = Lines((Line(0f, 0f, 500f, 0f), 0, 1, false), (Line(250f, -200f, 250f, 200f), 2, 3, false));
            List<AuditCrossing> found = new CrossingFinder(lines, 50f).All();
            Assert.That(found.Count, Is.EqualTo(1));
            Assert.That(found[0].X, Is.EqualTo(250f).Within(0.01f));
            Assert.That(found[0].Z, Is.EqualTo(0f).Within(0.01f));
            Assert.That(CrossingFinder.Judge(found[0], 1f, 5f), Is.EqualTo(CrossingVerdict.Level));
        }

        [Test]
        public void RoadsMeetingAtANodeAreNotACrossing()
        {
            AuditPolylines lines = Lines((Line(0f, 0f, 100f, 0f), 0, 1, false), (Line(100f, 0f, 100f, 100f), 1, 2, false), (Line(0f, 0f, 100f, 100f), 0, 2, false));
            Assert.That(new CrossingFinder(lines, 30f).All(), Is.Empty);
        }

        [Test]
        public void ABridgeOverARoadIsFineAndALowOneIsTight()
        {
            AuditPolylines high = Lines((Line(0f, 0f, 200f, 0f), 0, 1, false), (Line(100f, -100f, 100f, 100f, 8f, 8f), 2, 3, true));
            List<AuditCrossing> over = new CrossingFinder(high, 100f).All();
            Assert.That(over.Count, Is.EqualTo(1));
            Assert.That(over[0].CarriedB, Is.True);
            Assert.That(over[0].Gap, Is.EqualTo(8f).Within(0.01f));
            Assert.That(CrossingFinder.Judge(over[0], 1f, 6f), Is.EqualTo(CrossingVerdict.Fine));

            AuditPolylines low = Lines((Line(0f, 0f, 200f, 0f), 0, 1, false), (Line(100f, -100f, 100f, 100f, 3f, 3f), 2, 3, true));
            Assert.That(CrossingFinder.Judge(new CrossingFinder(low, 100f).All()[0], 1f, 6f), Is.EqualTo(CrossingVerdict.Tight));

            // On the level, but one on a structure: not a junction-less crossing, but nothing passes either.
            AuditPolylines level = Lines((Line(0f, 0f, 200f, 0f), 0, 1, false), (Line(100f, -100f, 100f, 100f), 2, 3, true));
            Assert.That(CrossingFinder.Judge(new CrossingFinder(level, 100f).All()[0], 1f, 6f), Is.EqualTo(CrossingVerdict.Tight));
        }

        [Test]
        public void ParallelRoadsDoNotCross()
        {
            // Slanted, so their boxes overlap and the lines themselves are compared.
            AuditPolylines lines = Lines((Line(0f, 0f, 300f, 10f), 0, 1, false), (Line(0f, 5f, 300f, 15f), 2, 3, false));
            CrossingFinder finder = new CrossingFinder(lines, 50f);
            Assert.That(finder.All(), Is.Empty);
            Assert.That(finder.PairsTested, Is.GreaterThan(0));
        }

        [Test]
        public void ManyCrossingsAreEachFoundOnceWhateverTheCells()
        {
            // A 6 by 6 grid of lines with no nodes: 36 crossings.
            var segments = new List<(AuditCurve, int, int, bool)>();
            int node = 0;
            for (int i = 0; i < 6; i++)
            {
                segments.Add((Line(-10f, i * 37f, 200f, i * 37f), node++, node++, false));
                segments.Add((Line(i * 37f, -10f, i * 37f, 200f), node++, node++, false));
            }

            foreach (float cell in new[] { 7f, 37f, 100f, 1000f })
            {
                List<AuditCrossing> found = new CrossingFinder(Lines(segments.ToArray()), cell).All();
                Assert.That(found.Count, Is.EqualTo(36), $"cells of {cell} m");
            }
        }

        [Test]
        public void DuplicatesJoinTheSameNodesEitherWay()
        {
            int[] start = { 0, 1, 0, 3 };
            int[] end = { 1, 0, 1, 4 };
            float[] midX = { 50f, 50.5f, 80f, 50f };
            float[] midZ = { 0f, 0f, 30f, 0f };
            List<(int a, int b)> pairs = DuplicateSegments.Find(start, end, midX, midZ, 2f);
            Assert.That(pairs, Is.EquivalentTo(new[] { (0, 1) }), "the third joins the same nodes but runs elsewhere; the fourth other nodes");
        }

        // ---------- lane graph ----------

        [Test]
        public void StronglyConnectedComponentsOfASmallGraph()
        {
            // 0 <-> 1 <-> 2 is one; 3 -> 0 (a source); 2 -> 4 (a sink); 5 alone.
            var from = new List<int> { 0, 1, 1, 2, 3, 2 };
            var to = new List<int> { 1, 0, 2, 1, 0, 4 };
            var graph = new DirectedGraph(6, from, to);
            int[] component = graph.StronglyConnected(out int count);
            Assert.That(count, Is.EqualTo(4));
            Assert.That(component[0], Is.EqualTo(component[1]));
            Assert.That(component[1], Is.EqualTo(component[2]));
            Assert.That(component[3], Is.Not.EqualTo(component[0]));
            LaneComponent[] parts = graph.Describe(component, count);
            int largest = DirectedGraph.Largest(parts);
            Assert.That(parts[largest].Size, Is.EqualTo(3));
            Assert.That(parts[largest].Shape, Is.EqualTo("through"));
            Assert.That(parts[component[3]].Shape, Is.EqualTo("source"));
            Assert.That(parts[component[4]].Shape, Is.EqualTo("sink"));
            Assert.That(parts[component[5]].Shape, Is.EqualTo("isolated"));
            Assert.That(parts[component[4]].First, Is.EqualTo(4));
        }

        [Test]
        public void ALongChainDoesNotOverflowTheStack()
        {
            // A ring of 300 000: recursion would overflow; the iterative search finds one component.
            const int n = 300_000;
            var from = new List<int>(n);
            var to = new List<int>(n);
            for (int i = 0; i < n; i++)
            {
                from.Add(i);
                to.Add((i + 1) % n);
            }

            int[] component = new DirectedGraph(n, from, to).StronglyConnected(out int count);
            Assert.That(count, Is.EqualTo(1));
            Assert.That(component.Distinct().Count(), Is.EqualTo(1));
        }

        [Test]
        public void EdgesOutsideTheGraphAreDropped()
        {
            var graph = new DirectedGraph(2, new List<int> { 0, 0, -1 }, new List<int> { 1, 5, 0 });
            Assert.That(graph.EdgeCount, Is.EqualTo(1));
            Assert.That(graph.OutDegree(0), Is.EqualTo(1));
        }

        // ---------- clusters, tally, lines ----------

        [Test]
        public void ClustersRankBySeverityTimesCount()
        {
            var tally = new AuditTally();
            var points = new List<AuditPoint>();
            void Add(string kind, AuditSeverity severity, float x, float z) => points.Add(new AuditPoint(tally.Add(kind, severity), severity, x, z));

            // Ten notes in one square, one error in another, two warnings in a third.
            for (int i = 0; i < 10; i++) Add("dead-end", AuditSeverity.Info, 10f + i, 10f);
            Add("crossing-no-node", AuditSeverity.Error, 510f, 510f);
            Add("lane-no-exit", AuditSeverity.Warning, 1010f, 10f);
            Add("lane-no-exit", AuditSeverity.Warning, 1020f, 20f);
            Add("crossing-no-node", AuditSeverity.Error, float.NaN, 0f);

            List<AuditCluster> top = IssueClusters.Rank(points, 150f, 2);
            Assert.That(top.Count, Is.EqualTo(2));
            Assert.That(top[0].Score, Is.EqualTo(16));
            Assert.That(tally.KindName(top[0].Dominant), Is.EqualTo("crossing-no-node"));
            Assert.That(top[0].Worst, Is.EqualTo(AuditSeverity.Error));
            Assert.That(top[1].Count, Is.EqualTo(10));
            Assert.That(top[1].X, Is.EqualTo(14.5f).Within(1e-3f));
            Assert.That(top[1].Describe(tally), Is.EqualTo("10 dead-end"));

            Assert.That(tally.Total, Is.EqualTo(14));
            Assert.That(tally.Count("lane-no-exit"), Is.EqualTo(2));
            Assert.That(tally.Count("crossing-no-node", AuditSeverity.Error), Is.EqualTo(2));
            Assert.That(tally.Rows()[0].kind, Is.EqualTo("dead-end"));
        }

        [Test]
        public void TheOverviewCoversTheMapInSquares()
        {
            List<(float x, float z)> points = IssueClusters.Overview(-400f, -400f, 400f, 400f, 4);
            Assert.That(points.Count, Is.EqualTo(16));
            Assert.That(points[0], Is.EqualTo((-300f, -300f)));
            Assert.That(points[15], Is.EqualTo((300f, 300f)));
        }

        [Test]
        public void ALineIsSevenColumnsWhateverTheDetail()
        {
            string line = AuditTsv.Line(new AuditIssue("short-segment", AuditSeverity.Error, 42, 1.25f, -3f, 1000.04f, "1.2 m\tlong\nreally"));
            string[] columns = line.Split('\t');
            Assert.That(columns.Length, Is.EqualTo(7));
            Assert.That(columns[1], Is.EqualTo("error"));
            Assert.That(columns[3], Is.EqualTo("1.3").Or.EqualTo("1.2"));
            Assert.That(columns[5], Is.EqualTo("1000.0"));
            Assert.That(columns[6], Is.EqualTo("1.2 m long really"));
            Assert.That(AuditTsv.Header.Split('\t').Length, Is.EqualTo(7));
        }

        // ---------- -osrealmaplayers ----------

        [Test]
        public void LayersAreReadFromTheirNames()
        {
            Assert.That(RealMapLayers.TryParse("water, Streets", out RealMapLayers layers, out string error), Is.True, error);
            Assert.That(layers.Water && layers.Streets, Is.True);
            Assert.That(layers.Buildings || layers.LandUse || layers.Boundary || layers.Plots || layers.Geology, Is.False);
            Assert.That(layers.ToString(), Is.EqualTo("water,streets"));

            Assert.That(RealMapLayers.TryParse("railways", out layers, out _), Is.True);
            Assert.That(layers.Streets, Is.True, "railways come with the streets");
            Assert.That(RealMapLayers.TryParse("none", out layers, out _), Is.True);
            Assert.That(layers.ToString(), Is.EqualTo("none"));
            Assert.That(RealMapLayers.TryParse("all", out layers, out _), Is.True);
            Assert.That(layers.ToString(), Is.EqualTo(RealMapLayers.All.ToString()));
        }

        [Test]
        public void UnknownOrEmptyLayersAreRefused()
        {
            Assert.That(RealMapLayers.TryParse("water,people", out _, out string error), Is.False);
            Assert.That(error, Does.Contain("people"));
            Assert.That(RealMapLayers.TryParse(" ", out _, out error), Is.False);
            Assert.That(error, Is.Not.Empty);
        }
    }
}
