using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;
using OpenSquare.Core.Roads.Paint;
using OpenSquare.Core.Surfaces;
using OpenSquare.Core.Transport;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Road markings a player sets and paints (#1406): lane lines, edge lines, arrows from the real turns, and the paint kinds of the surface layer.</summary>
    public sealed class RoadPaintTests
    {
        static CrossSection Road(params LaneSpec[] lanes) => new CrossSection("test", "Test", RoadClass.Collector, 13.9f, lanes);

        static LaneSpec Car(LaneDirection direction, TurnMask turns = TurnMask.None) => new LaneSpec(LaneType.Driving, direction, 3.25f, Surface.Asphalt, turns);

        static CrossSection FourLanes() => Road(Car(LaneDirection.Backward), Car(LaneDirection.Backward), Car(LaneDirection.Forward), Car(LaneDirection.Forward));

        static List<MarkingStroke> Lines(CrossSection section, int k)
        {
            var facts = section.Lanes.Select(l => new LaneFacts(l.Type, l.Direction, l.Surface, l.Change)).ToList();
            var strokes = new List<MarkingStroke>();
            RoadLineRules.Between(RoadMarkingStyles.Vienna, section.Class, section.SpeedLimit, 13f, facts, k, strokes, section.CentreLine, section.EdgeLine);
            return strokes;
        }

        [Test]
        public void ALaneLineIsSetAndReadBackEitherWayTheLanesGo([Values(1, 3)] int k, [Values] LaneLineChoice line)
        {
            CrossSection road = FourLanes().WithLaneLine(k, line);
            Assert.That(RoadPaintEdits.LaneLine(road, k), Is.EqualTo(line));
            Assert.That(RoadPaintEdits.LaneLine(road, 4 - k), Is.EqualTo(LaneLineChoice.Dashed), "the other way's line stays");
            Assert.That(RoadPaintEdits.LaneLine(road.Reversed(), 4 - k), Is.EqualTo(line switch
            {
                LaneLineChoice.SolidLeft => LaneLineChoice.SolidRight, LaneLineChoice.SolidRight => LaneLineChoice.SolidLeft, _ => line,
            }), "seen from the other end the sides change");
        }

        [Test]
        public void ABanOneWayIsAContinuousStrokeOnTheSideThatMayNotCross()
        {
            List<MarkingStroke> strokes = Lines(FourLanes().WithLaneLine(3, LaneLineChoice.SolidLeft), 3);
            Assert.That(strokes, Has.Count.EqualTo(2));
            Assert.That(strokes.Single(s => !s.Dashed).Offset, Is.LessThan(0f), "on the left lane's side");
            Assert.That(strokes.Single(s => s.Dashed).Offset, Is.GreaterThan(0f));
            Assert.That(Lines(FourLanes().WithLaneLine(3, LaneLineChoice.Solid), 3).Single().Dashed, Is.False);
        }

        [Test]
        public void NoLaneLineBetweenOpposingLanes()
        {
            Assert.That(RoadPaintEdits.HasLaneLine(FourLanes(), 2), Is.False);
            Assert.That(LaneDraft.Same(FourLanes().WithLaneLine(2, LaneLineChoice.Solid), FourLanes()), Is.True);
        }

        [Test]
        public void EdgeLinesFollowThePlayersChoice()
        {
            var kerb = new LaneSpec(LaneType.Sidewalk, LaneDirection.Both, 2f, Surface.Concrete);
            CrossSection road = Road(kerb, Car(LaneDirection.Backward), Car(LaneDirection.Forward), kerb);
            Assert.That(Lines(road, 3), Is.Empty, "no edge line at a kerb by the rules");
            Assert.That(Lines(road.WithEdgeLine(EdgeLineChoice.Solid), 3).Single().Dashed, Is.False);
            Assert.That(Lines(road.WithEdgeLine(EdgeLineChoice.Dashed), 1).Single().Dashed, Is.True);

            var strokes = new List<MarkingStroke>();
            var lane = new LaneFacts(LaneType.Driving, LaneDirection.Forward, Surface.Asphalt);
            RoadLineRules.OuterEdge(RoadMarkingStyles.Vienna, RoadClass.Rural, 25f, lane, true, strokes, EdgeLineChoice.None);
            Assert.That(strokes, Is.Empty);
            RoadLineRules.OuterEdge(RoadMarkingStyles.Vienna, RoadClass.Rural, 25f, lane, true, strokes);
            Assert.That(strokes, Has.Count.EqualTo(1));
        }

        [Test]
        public void OnlyPaintDiffersForLinesAlone()
        {
            CrossSection road = FourLanes();
            Assert.That(RoadPaintEdits.OnlyPaintDiffers(road, road.WithEdgeLine(EdgeLineChoice.Solid)), Is.True);
            Assert.That(RoadPaintEdits.OnlyPaintDiffers(road, road.WithCentreLine(CentreLineChoice.Dashed)), Is.True);
            Assert.That(RoadPaintEdits.OnlyPaintDiffers(road, road.Clone()), Is.False, "nothing changed");
            Assert.That(RoadPaintEdits.OnlyPaintDiffers(road, road.WithLaneLine(3, LaneLineChoice.Solid)), Is.False, "traffic reads lane lines");
            CrossSection faster = road.WithCentreLine(CentreLineChoice.Dashed);
            faster.SpeedLimit += 5f;
            Assert.That(RoadPaintEdits.OnlyPaintDiffers(road, faster), Is.False);
        }

        [Test]
        public void AnUpgradeKeepsThePaintThatStillFits()
        {
            CrossSection old = FourLanes().WithCentreLine(CentreLineChoice.Solid).WithEdgeLine(EdgeLineChoice.Dashed).WithLaneLine(3, LaneLineChoice.Solid);
            CrossSection kept = RoadPaintEdits.Keeping(old, FourLanes());
            Assert.That(kept.CentreLine, Is.EqualTo(CentreLineChoice.Solid));
            Assert.That(kept.EdgeLine, Is.EqualTo(EdgeLineChoice.Dashed));
            Assert.That(RoadPaintEdits.LaneLine(kept, 3), Is.EqualTo(LaneLineChoice.Solid));

            CrossSection fewer = RoadPaintEdits.Keeping(old, Road(Car(LaneDirection.Backward), Car(LaneDirection.Forward)));
            Assert.That(fewer.CentreLine, Is.EqualTo(CentreLineChoice.Solid));
            Assert.That(fewer.Lanes.All(l => l.Change == LaneChangeBan.None), Is.True, "other lanes: their marks do not carry over");
            CrossSection own = RoadPaintEdits.Keeping(old, FourLanes().WithCentreLine(CentreLineChoice.DoubleSolid));
            Assert.That(own.CentreLine, Is.EqualTo(CentreLineChoice.DoubleSolid), "the new road's own choice wins");
        }

        [Test]
        public void ArrowsShowTheRealWaysOut()
        {
            const TurnMask S = TurnMask.Straight, L = TurnMask.Left, R = TurnMask.Right;
            Assert.That(LaneArrows.Arrow(TurnMask.None, S | L | R, S | L | R, false), Is.EqualTo(TurnMask.None), "an unmarked lane that goes everywhere");
            Assert.That(LaneArrows.Arrow(TurnMask.None, L, S | L | R, false), Is.EqualTo(L), "a pocket");
            Assert.That(LaneArrows.Arrow(S | L, S, S | R, false), Is.EqualTo(S), "the left turn was banned");
            Assert.That(LaneArrows.Arrow(S, S | R, S | R, false), Is.EqualTo(S | R), "the player connected a right turn");
            Assert.That(LaneArrows.Arrow(S | L, TurnMask.None, S, false), Is.EqualTo(TurnMask.None));
            Assert.That(LaneArrows.Arrow(TurnMask.SlightLeft, S, S, true), Is.EqualTo(TurnMask.SlightLeft), "one side of a fork");
            Assert.That(LaneArrows.Arrow(S, S | TurnMask.UTurn, S | L, false), Is.EqualTo(S), "no arrow for turning round");
        }

        [Test]
        public void EveryLetterAndPictureHasShapesInsideItsSize()
        {
            const string All = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-/!+.";
            foreach (char c in All)
            {
                Assert.That(RoadLettering.CanPaint(c.ToString()), Is.True, c.ToString());
                var shapes = new List<ShapePoint[]>();
                RoadLettering.Text(c.ToString(), 3.25f, 1f, shapes);
                Assert.That(shapes, Is.Not.Empty, c.ToString());
                Assert.That(shapes.SelectMany(s => s).All(p => math.abs(p.X) < 0.45f && math.abs(p.Y) < 1.5f), Is.True, c.ToString());
            }

            foreach (RoadSymbol symbol in RoadSymbols.All)
            {
                var shapes = new List<ShapePoint[]>();
                RoadSymbols.Shapes(symbol.Key, 1f, shapes);
                Assert.That(shapes, Is.Not.Empty, symbol.Key);
                Assert.That(shapes.SelectMany(s => s).Max(p => math.abs(p.X)), Is.LessThanOrEqualTo(symbol.Width * 0.5f + 0.15f), symbol.Key);
                Assert.That(shapes.SelectMany(s => s).Max(p => math.abs(p.Y)), Is.LessThanOrEqualTo(symbol.Length * 0.5f + 0.15f), symbol.Key);
            }
        }

        [Test]
        public void TextFitsItsLaneAndBreaksIntoWords()
        {
            Assert.That(RoadLettering.CanPaint("ção"), Is.False, "only the letters there are");
            Assert.That(RoadLettering.CanPaint("  "), Is.False);
            Assert.That(RoadLettering.CanPaint(new string('A', RoadLettering.MaxLength + 1)), Is.False);
            Assert.That(RoadLettering.Clean(" look  right "), Is.EqualTo("LOOK RIGHT"));
            Assert.That(RoadLettering.Lines("LOOK RIGHT", 3f, out float _), Is.EqualTo(new[] { "LOOK", "RIGHT" }));
            Assert.That(RoadLettering.Lines("BUS", 3f, out float letter), Has.Count.EqualTo(1));
            Assert.That(letter, Is.EqualTo(RoadLettering.LetterWidth).Within(1e-4f));
            RoadLettering.HalfSize("AMBULANCE", 3f, 1f, out float half, out float _);
            Assert.That(half * 2f, Is.LessThanOrEqualTo(3f));
        }

        /// <summary>A crossroads of four local streets, 100 m each, with these islands painted over it.</summary>
        static NetworkInput Crossroads(params float2[][] islands)
        {
            var input = new NetworkInput();
            input.Nodes.Add(new NetworkInput.Node { Position = float3.zero, Hatched = islands.Length == 0 ? null : islands.ToList() });
            var ends = new[] { new float3(100, 0, 0), new float3(0, 0, 100), new float3(-100, 0, 0), new float3(0, 0, -100) };
            for (int i = 0; i < 4; i++)
            {
                input.Nodes.Add(new NetworkInput.Node { Position = ends[i] });
                input.Segments.Add(new NetworkInput.Segment { Key = (ulong)(i + 1), Start = 0, End = i + 1, Curve = Bezier3.Line(float3.zero, ends[i]), Section = RoadPresets.Get(RoadPresets.LocalStreet) });
            }

            input.ShapeJunctions();
            return input;
        }

        static List<NetTurn> Turns(LaneNetwork net) => net.Turns.Where(t => t.Junction == 0 && !t.Type.IsPedestrian()).ToList();

        [Test]
        public void HatchingOverAJunctionClosesTheTurnsThatCrossIt()
        {
            List<NetTurn> all = Turns(LaneNetworkBuilder.Build(Crossroads()));
            Assert.That(all.Count(t => t.Type != TurnType.UTurn), Is.EqualTo(12));

            // An island in the middle: every way straight on and to the left goes over it or beside it; to the right none does.
            float2[] middle = { new float2(-2.6f, -2.6f), new float2(2.6f, -2.6f), new float2(2.6f, 2.6f), new float2(-2.6f, 2.6f) };
            var cache = new JunctionCache();
            LaneNetworkBuilder.Build(Crossroads(), cache);
            List<NetTurn> left = Turns(LaneNetworkBuilder.Build(Crossroads(middle), cache));
            Assert.That(left.Count, Is.LessThan(all.Count), "not taken from the junction kept without it");
            Assert.That(left.Count(t => t.Type == TurnType.Right), Is.EqualTo(4));
            Assert.That(left.Any(t => t.Type == TurnType.Straight), Is.False);
            Assert.That(Turns(LaneNetworkBuilder.Build(Crossroads(), cache)).Count, Is.EqualTo(all.Count), "and open again without it");

            // All over it: a lane with no way on would strand its vehicles, so every turn stays.
            float2[] whole = { new float2(-30, -30), new float2(30, -30), new float2(30, 30), new float2(-30, 30) };
            Assert.That(Turns(LaneNetworkBuilder.Build(Crossroads(whole))).Count, Is.EqualTo(all.Count));
        }

        [Test]
        public void TheHullOfAJunctionGoesRoundItsCorners()
        {
            float2[] hull = RoadPaint.Hull(new[] { new float2(0, 0), new float2(4, 0), new float2(4, 4), new float2(0, 4), new float2(2, 2), new float2(2, 0) });
            Assert.That(hull, Has.Length.EqualTo(4));
            Assert.That(SurfaceGeometry.Area(hull), Is.EqualTo(16).Within(1e-4));
        }

        static SurfaceItem Paint(SurfaceKind kind, string material, params float2[] points) =>
            new SurfaceItem { Kind = kind, Material = material, Points = points, Width = 3f };

        static float2[] Square(float x, float z, float side) =>
            new[] { new float2(x, z), new float2(x + side, z), new float2(x + side, z + side), new float2(x, z + side) };

        [Test]
        public void HatchingStaysInsideItsOutlineAlsoWhenDented()
        {
            // An L: its dent must stay bare.
            var ring = new[] { new float2(0, 0), new float2(20, 0), new float2(20, 6), new float2(6, 6), new float2(6, 20), new float2(0, 20) };
            foreach (SurfaceKind kind in new[] { SurfaceKind.Hatching, SurfaceKind.BoxJunction })
            {
                SurfaceItem item = SurfaceAnchoring.Place(new SurfaceFrame(), Paint(kind, RoadPaints.White, ring));
                Assert.That(SurfaceRules.Check(item), Is.EqualTo(SurfaceProblem.None));
                var drawn = new SurfacePrimitives();
                SurfaceKinds.Of(kind).Build(item, new SurfaceFrame(), drawn);
                Assert.That(drawn.Polygons, Has.Count.GreaterThan(8));
                double covered = 0;
                foreach (SurfacePolygon p in drawn.Polygons)
                {
                    covered += SurfaceGeometry.Area(p.Ring);
                    foreach (float2 c in p.Ring) Assert.That(SurfaceGeometry.DistanceToArea(ring, c), Is.LessThan(0.02f), kind + " " + c);
                }

                Assert.That(covered, Is.InRange(0.1 * SurfaceGeometry.Area(ring), 0.8 * SurfaceGeometry.Area(ring)));
            }
        }

        [Test]
        public void HatchingMayNotCoverALaneOfARoad()
        {
            var kerb = new LaneSpec(LaneType.Sidewalk, LaneDirection.Both, 2f, Surface.Concrete);
            CrossSection road = Road(kerb, Car(LaneDirection.Backward), new LaneSpec(LaneType.Buffer, LaneDirection.Both, 2f, Surface.Asphalt), Car(LaneDirection.Forward), kerb);
            float2 buffer = road.LaneEdges(2), lane = road.LaneEdges(3);
            float2[] Box(float left, float right) => new[] { new float2(10, left), new float2(30, left), new float2(30, right), new float2(10, right) };
            Assert.That(RoadPaint.CoversLane(Box(buffer.x, buffer.y), road), Is.False, "on the buffer");
            Assert.That(RoadPaint.CoversLane(Box(buffer.x, lane.x + 1f), road), Is.True, "a metre into the lane");
        }

        [Test]
        public void AColouredStretchIsCutAtEachRoadAndKnowsItsLane()
        {
            var frame = new SurfaceFrame();
            frame.AddSegment(1, Bezier3.Line(new float3(0, 0, 0), new float3(0, 0, 100)), 7f);
            frame.AddSegment(2, Bezier3.Line(new float3(0, 0, 100), new float3(0, 0, 200)), 7f);
            CrossSection road = FourLanes();
            List<SurfaceItem> laid = SurfaceAnchoring.Laid(frame, Paint(SurfaceKind.LaneTint, RoadPaints.Red, new float2(4.8f, 50), new float2(4.8f, 150)));
            Assert.That(laid, Has.Count.EqualTo(2));
            Assert.That(RoadPaint.Stretch(laid[0], road, out int strip, out float from, out float to), Is.True);
            Assert.That(strip, Is.EqualTo(3));
            Assert.That(from, Is.EqualTo(50f).Within(0.6f));
            Assert.That(to, Is.EqualTo(100f).Within(0.6f));
            Assert.That(RoadPaint.StripAt(road, 40f), Is.EqualTo(-1));
        }

        [Test]
        public void RoadPaintIsCheckedAndPriced()
        {
            SurfaceItem text = Paint(SurfaceKind.RoadText, RoadPaints.White, new float2(0, 0));
            Assert.That(SurfaceRules.Check(text), Is.EqualTo(SurfaceProblem.Unknown), "no text");
            text.Text = "STOP";
            Assert.That(SurfaceRules.Check(text), Is.EqualTo(SurfaceProblem.None));
            Assert.That(SurfaceRules.CostCents(text), Is.GreaterThan(0));
            text.Material = SurfaceMaterials.Gravel;
            Assert.That(SurfaceRules.Check(text), Is.EqualTo(SurfaceProblem.Unknown), "no word in gravel");
            Assert.That(SurfaceRules.Check(Paint(SurfaceKind.Area, RoadPaints.White, Square(0, 0, 5))), Is.EqualTo(SurfaceProblem.Unknown), "the area tool has no road paint");
            Assert.That(SurfaceRules.Check(Paint(SurfaceKind.LaneTint, RoadPaints.None, new float2(0, 0), new float2(0, 20))), Is.EqualTo(SurfaceProblem.None));
            Assert.That(SurfaceRules.Check(Paint(SurfaceKind.Hatching, RoadPaints.White, Square(0, 0, 100))), Is.EqualTo(SurfaceProblem.TooLarge));
            SurfaceItem symbol = Paint(SurfaceKind.RoadSymbol, RoadPaints.White, new float2(0, 0));
            symbol.Text = "dragon";
            Assert.That(SurfaceRules.Check(symbol), Is.EqualTo(SurfaceProblem.Unknown));
        }

        [Test]
        public void RoadPaintIsSavedWithTheLayer()
        {
            var frame = new SurfaceFrame();
            frame.AddSegment(7, Bezier3.Line(new float3(0, 0, 0), new float3(0, 0, 100)), 7f);
            frame.AddNode(9, new float3(0, 0, 200), 10f);
            var layer = new SurfaceLayer();
            SurfaceItem text = Paint(SurfaceKind.RoadText, RoadPaints.White, new float2(2, 50));
            text.Text = "LOOK RIGHT";
            text.Yaw = 180f;
            foreach (SurfaceItem i in SurfaceAnchoring.Laid(frame, text)) layer.Add(i);
            foreach (SurfaceItem i in SurfaceAnchoring.Laid(frame, Paint(SurfaceKind.BoxJunction, RoadPaints.Yellow, Square(-4, 196, 8)))) layer.Add(i);
            var bytes = new MemoryStream();
            layer.Write(new BinaryWriter(bytes));
            bytes.Position = 0;
            var read = new SurfaceLayer();
            read.Read(new BinaryReader(bytes));
            Assert.That(read.OnSegment(7).Single().Text, Is.EqualTo("LOOK RIGHT"));
            Assert.That(read.AtNode(9).Single().Kind, Is.EqualTo(SurfaceKind.BoxJunction));
            Assert.That(read.Pick(new float2(2, 50)).Kind, Is.EqualTo(SurfaceKind.RoadText));
        }

        [Test]
        public void KeepClearFollowsABend()
        {
            var frame = new SurfaceFrame();
            frame.AddSegment(7, new Bezier3(new float3(0, 0, 0), new float3(0, 0, 30), new float3(20, 0, 50), new float3(50, 0, 50)), 7f);
            SurfaceItem item = SurfaceAnchoring.Laid(frame, Paint(SurfaceKind.KeepClear, RoadPaints.Yellow, frame.ToWorld(SurfaceAnchor.Segment(7), new float2(10, 2)), frame.ToWorld(SurfaceAnchor.Segment(7), new float2(40, 2)))).Single();
            var drawn = new SurfacePrimitives();
            SurfaceKinds.Of(SurfaceKind.KeepClear).Build(item, frame, drawn);
            foreach (float2 p in drawn.Polygons.SelectMany(d => d.Ring))
            {
                float2 at = frame.FromWorld(SurfaceAnchor.Segment(7), p);
                Assert.That(at.y, Is.InRange(0.2f, 3.8f));
                Assert.That(at.x, Is.InRange(9.5f, 40.5f));
            }
        }

        [Test]
        public void BayLinesLieWhereTheBaysAre()
        {
            var kerb = new KerbParking { Layout = ParkingLayout.Parallel, Disabled = 2 };
            var lines = new List<BayLine>();
            var marks = new List<BayMark>();
            BayLines.Plan(kerb, 50f, 2.2f, null, lines, marks);
            int[] split = kerb.Split(50f);
            Assert.That(marks.Count(m => m.Use == BayUse.Disabled), Is.EqualTo(split[(int)BayUse.Disabled]));
            Assert.That(lines, Has.Count.EqualTo(split.Sum() + 2), "a line at each end of a block");
            Assert.That(lines.All(l => l.Along0 >= 0f && l.Along1 <= 50.02f), Is.True);

            lines.Clear();
            BayLines.Plan(KerbParking.Of(ParkingLayout.Angled), 50f, 4.8f, null, lines, marks);
            Assert.That(lines.All(l => math.abs(l.Along1 - l.Along0 - 4.8f) < 1e-3f), Is.True, "angled bays slant");
        }
    }
}
