using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Regions;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;

namespace OpenSquare.Tests
{
    /// <summary>The road marking rules (issues #1139, #1133, #1118), without Unity: which lines a road gets, and the paint at junctions.</summary>
    public class RoadMarkingTests
    {
        // The running game's region kits (core.kit-us, #771) put their own styles ahead of the built-in ones;
        // these tests are about the built-in ones, so they run without kits and put the game's back after.
        RegionKitCatalog m_Kits;

        [SetUp]
        public void WithoutRegionKits()
        {
            m_Kits = RegionKitCatalog.Current;
            RegionKitCatalog.Use(null);
        }

        [TearDown]
        public void PutRegionKitsBack() => RegionKitCatalog.Use(m_Kits);

        static LaneFacts Lane(LaneType type, LaneDirection direction, Surface surface = Surface.Asphalt, LaneChangeBan change = LaneChangeBan.None) =>
            new LaneFacts(type, direction, surface, change);

        static List<MarkingStroke> Between(RoadMarkingStyle style, RoadClass roadClass, float speed, float carriageway, int k, params LaneFacts[] lanes)
        {
            var strokes = new List<MarkingStroke>();
            RoadLineRules.Between(style, roadClass, speed, carriageway, lanes, k, strokes);
            return strokes;
        }

        static readonly LaneFacts Fwd = Lane(LaneType.Driving, LaneDirection.Forward), Back = Lane(LaneType.Driving, LaneDirection.Backward);

        [Test]
        public void TwoLaneStreetHasADashedCentreLine()
        {
            List<MarkingStroke> strokes = Between(RoadMarkingStyles.Vienna, RoadClass.Local, 13.9f, 7f, 1, Back, Fwd);
            Assert.That(strokes.Count, Is.EqualTo(1));
            Assert.That(strokes[0].Dashed, Is.True);
            Assert.That(strokes[0].Colour, Is.EqualTo(MarkingColour.White));
        }

        [Test]
        public void TwoLanesEachWayHaveADoubleSolidCentreLineAndDashedLaneLines()
        {
            // Left to right: two backward lanes, two forward lanes.
            LaneFacts[] wide = { Back, Back, Fwd, Fwd };
            List<MarkingStroke> centre = Between(RoadMarkingStyles.Vienna, RoadClass.Arterial, 13.9f, 14f, 2, wide);
            Assert.That(centre.Count, Is.EqualTo(2));
            Assert.That(centre[0].Dashed, Is.False);
            Assert.That(centre[1].Dashed, Is.False);
            Assert.That(centre[0].Offset, Is.LessThan(0f));
            Assert.That(centre[1].Offset, Is.GreaterThan(0f));

            foreach (int k in new[] { 1, 3 })
            {
                List<MarkingStroke> lane = Between(RoadMarkingStyles.Vienna, RoadClass.Arterial, 13.9f, 14f, k, wide);
                Assert.That(lane.Count, Is.EqualTo(1), $"line {k}");
                Assert.That(lane[0].Dashed, Is.True, $"line {k}");
            }
        }

        [Test]
        public void TheCentreLineIsYellowWhereTheRegionPaintsItSo()
        {
            List<MarkingStroke> strokes = Between(RoadMarkingStyles.UnitedStates, RoadClass.Local, 11f, 7f, 1, Back, Fwd);
            Assert.That(strokes[0].Colour, Is.EqualTo(MarkingColour.Yellow));
            LaneFacts[] same = { Fwd, Fwd };
            Assert.That(Between(RoadMarkingStyles.UnitedStates, RoadClass.Local, 11f, 7f, 1, same)[0].Colour, Is.EqualTo(MarkingColour.White));
        }

        [Test]
        public void AFastTwoLaneRoadHasASolidCentreLine()
        {
            List<MarkingStroke> strokes = Between(RoadMarkingStyles.Vienna, RoadClass.Rural, 25f, 7f, 1, Back, Fwd);
            Assert.That(strokes.Count, Is.EqualTo(1));
            Assert.That(strokes[0].Dashed, Is.False);
        }

        [Test]
        public void ANarrowLocalStreetAndAFootwayHaveNoCentreLine()
        {
            Assert.That(Between(RoadMarkingStyles.Vienna, RoadClass.Local, 8f, 4.5f, 1, Back, Fwd), Is.Empty);
            Assert.That(Between(RoadMarkingStyles.Vienna, RoadClass.Footway, 2f, 6f, 1, Back, Fwd), Is.Empty);
        }

        [Test]
        public void NoPaintOnGravelOrEarth()
        {
            foreach (Surface surface in new[] { Surface.Gravel, Surface.Dirt })
            {
                LaneFacts a = Lane(LaneType.Driving, LaneDirection.Backward, surface), b = Lane(LaneType.Driving, LaneDirection.Forward, surface);
                Assert.That(Between(RoadMarkingStyles.Vienna, RoadClass.Rural, 15f, 7f, 1, a, b), Is.Empty, surface.ToString());
                LaneFacts[] same = { b, b };
                Assert.That(Between(RoadMarkingStyles.Vienna, RoadClass.Rural, 15f, 7f, 1, same), Is.Empty, surface.ToString());
                var edge = new List<MarkingStroke>();
                RoadLineRules.OuterEdge(RoadMarkingStyles.Vienna, RoadClass.Rural, 15f, a, right: false, edge);
                Assert.That(edge, Is.Empty, surface.ToString());
            }
        }

        [Test]
        public void ASharedTurnLaneHasASolidLineOnTheRoadLaneAndADashedOneOnItsOwnSide()
        {
            LaneFacts turn = Lane(LaneType.SharedLeftTurn, LaneDirection.Both);
            // Road lane on the left of the turn lane: the solid stroke lies left of the boundary.
            List<MarkingStroke> left = Between(RoadMarkingStyles.Vienna, RoadClass.Collector, 13.9f, 10f, 1, Back, turn);
            Assert.That(left.Count, Is.EqualTo(2));
            MarkingStroke solid = left.Find(s => !s.Dashed), dashed = left.Find(s => s.Dashed);
            Assert.That(solid.Offset, Is.LessThan(0f));
            Assert.That(dashed.Offset, Is.GreaterThan(0f));
            // And on the other side the strokes swap.
            List<MarkingStroke> right = Between(RoadMarkingStyles.Vienna, RoadClass.Collector, 13.9f, 10f, 1, turn, Fwd);
            Assert.That(right.Find(s => !s.Dashed).Offset, Is.GreaterThan(0f));
            Assert.That(right.Find(s => s.Dashed).Offset, Is.LessThan(0f));
        }

        [Test]
        public void EdgeLinesLieInsideTheTrafficLaneBesideShouldersAndParking()
        {
            LaneFacts shoulder = Lane(LaneType.Shoulder, LaneDirection.Both), parking = Lane(LaneType.Parking, LaneDirection.Both);
            List<MarkingStroke> right = Between(RoadMarkingStyles.Vienna, RoadClass.Rural, 20f, 7f, 1, Fwd, shoulder);
            Assert.That(right.Count, Is.EqualTo(1));
            Assert.That(right[0].Offset, Is.LessThan(0f));
            List<MarkingStroke> left = Between(RoadMarkingStyles.Vienna, RoadClass.Collector, 13.9f, 7f, 1, parking, Back);
            Assert.That(left.Count, Is.EqualTo(1));
            Assert.That(left[0].Offset, Is.GreaterThan(0f));
            // A region that draws no line along parking.
            Assert.That(Between(RoadMarkingStyles.UnitedStates, RoadClass.Collector, 13.9f, 7f, 1, parking, Back), Is.Empty);
            // Never against a kerb: a sidewalk.
            Assert.That(Between(RoadMarkingStyles.Vienna, RoadClass.Local, 13.9f, 7f, 1, Fwd, Lane(LaneType.Sidewalk, LaneDirection.Both)), Is.Empty);
        }

        [Test]
        public void OnlyAnOpenRoadHasAnEdgeLineAlongItsOuterLane()
        {
            var strokes = new List<MarkingStroke>();
            RoadLineRules.OuterEdge(RoadMarkingStyles.Vienna, RoadClass.Local, 13.9f, Fwd, right: true, strokes);
            Assert.That(strokes, Is.Empty);
            RoadLineRules.OuterEdge(RoadMarkingStyles.Vienna, RoadClass.Rural, 25f, Fwd, right: true, strokes);
            Assert.That(strokes.Count, Is.EqualTo(1));
            Assert.That(strokes[0].Offset, Is.LessThan(0f));
        }

        [Test]
        public void ABannedLaneChangeMakesTheLaneLineSolidOnTheRightSide()
        {
            LaneFacts banned = Lane(LaneType.Driving, LaneDirection.Forward, change: LaneChangeBan.Right);
            LaneFacts[] pair = { banned, Fwd };
            Assert.That(Between(RoadMarkingStyles.Vienna, RoadClass.Arterial, 13.9f, 7f, 1, pair)[0].Dashed, Is.False);
            // A ban to the left of the first lane does not touch the line on its right.
            LaneFacts[] other = { Lane(LaneType.Driving, LaneDirection.Forward, change: LaneChangeBan.Left), Fwd };
            Assert.That(Between(RoadMarkingStyles.Vienna, RoadClass.Arterial, 13.9f, 7f, 1, other)[0].Dashed, Is.True);
            // Backward lanes: a driver's right is towards the lower strip.
            LaneFacts back = Lane(LaneType.Driving, LaneDirection.Backward, change: LaneChangeBan.Left);
            LaneFacts[] backs = { back, Back };
            Assert.That(Between(RoadMarkingStyles.Vienna, RoadClass.Arterial, 13.9f, 7f, 1, backs)[0].Dashed, Is.False);
        }

        [Test]
        public void TrackAndKerbsGetNoLines()
        {
            LaneFacts rail = Lane(LaneType.LightRail, LaneDirection.Both);
            Assert.That(Between(RoadMarkingStyles.Vienna, RoadClass.Arterial, 13.9f, 7f, 1, Fwd, rail), Is.Empty);
            Assert.That(Between(RoadMarkingStyles.Vienna, RoadClass.Arterial, 13.9f, 7f, 1, rail, Fwd), Is.Empty);
        }

        [Test]
        public void DashesFitTheLengthWithHalfAGapAtEachEnd()
        {
            var spans = new List<(float from, float to)>();
            RoadLineRules.Dashes(36f, 3f, 6f, spans);
            Assert.That(spans.Count, Is.EqualTo(4));
            Assert.That(spans[0].from, Is.EqualTo(3f).Within(1e-3f));
            Assert.That(36f - spans[3].to, Is.EqualTo(3f).Within(1e-3f));
            spans.Clear();
            RoadLineRules.Dashes(2f, 3f, 6f, spans);
            Assert.That(spans, Is.Empty);
        }

        [Test]
        public void StyleDashesAreLongerOnFastRoads()
        {
            RoadMarkingStyles.Vienna.Dash(13.9f, out float slow, out _);
            RoadMarkingStyles.Vienna.Dash(30f, out float fast, out _);
            Assert.That(fast, Is.GreaterThan(slow));
        }

        [Test]
        public void StylesAreFoundByIdAndFallBackToVienna()
        {
            Assert.That(RoadMarkingStyles.For("us"), Is.SameAs(RoadMarkingStyles.UnitedStates));
            Assert.That(RoadMarkingStyles.For("nowhere"), Is.SameAs(RoadMarkingStyles.Vienna));
            var mine = new RoadMarkingStyle("test-region");
            RoadMarkingStyles.Register(mine);
            try
            {
                Assert.That(RoadMarkingStyles.For("test-region"), Is.SameAs(mine));
            }
            finally
            {
                RoadMarkingStyles.Unregister(mine);
            }
        }

        // ---------- junctions ----------

        [Test]
        public void SignalsAndStopsGetAStopLineAndYieldsAGiveWayLine()
        {
            Assert.That(JunctionMarkingRules.LineFor(MarkingControl.Signal, MarkingApproach.Major), Is.EqualTo(ApproachLine.Stop));
            Assert.That(JunctionMarkingRules.LineFor(MarkingControl.AllWayStop, MarkingApproach.Major), Is.EqualTo(ApproachLine.Stop));
            Assert.That(JunctionMarkingRules.LineFor(MarkingControl.Priority, MarkingApproach.Stop), Is.EqualTo(ApproachLine.Stop));
            Assert.That(JunctionMarkingRules.LineFor(MarkingControl.Priority, MarkingApproach.Yield), Is.EqualTo(ApproachLine.GiveWay));
            Assert.That(JunctionMarkingRules.LineFor(MarkingControl.Priority, MarkingApproach.Major), Is.EqualTo(ApproachLine.None));
            Assert.That(JunctionMarkingRules.LineFor(MarkingControl.None, MarkingApproach.Yield), Is.EqualTo(ApproachLine.None));
            Assert.That(JunctionMarkingRules.LineFor(MarkingControl.Roundabout, MarkingApproach.Yield), Is.EqualTo(ApproachLine.GiveWay));
        }

        [Test]
        public void OnlyTrafficLanesOnPavingArePainted()
        {
            Assert.That(JunctionMarkingRules.IsPaintedLane(LaneType.Driving, Surface.Asphalt), Is.True);
            Assert.That(JunctionMarkingRules.IsPaintedLane(LaneType.Driving, Surface.Gravel), Is.False);
            Assert.That(JunctionMarkingRules.IsPaintedLane(LaneType.Sidewalk, Surface.Asphalt), Is.False);
            Assert.That(JunctionMarkingRules.IsPaintedLane(LaneType.LightRail, Surface.Asphalt), Is.False);
        }

        [Test]
        public void ArrowsFollowTheLanesTurns()
        {
            var shapes = new List<ShapePoint[]>();
            JunctionMarkingRules.Arrow(TurnMask.None, shapes);
            Assert.That(shapes, Is.Empty);

            JunctionMarkingRules.Arrow(TurnMask.Straight, shapes);
            Assert.That(shapes.Count, Is.EqualTo(2), "stem and head");
            Assert.That(MaxX(shapes), Is.LessThan(0.5f));
            Assert.That(MinX(shapes), Is.GreaterThan(-0.5f));

            shapes.Clear();
            JunctionMarkingRules.Arrow(TurnMask.Left, shapes);
            Assert.That(MinX(shapes), Is.LessThan(-0.5f), "leans left");
            Assert.That(MaxX(shapes), Is.LessThan(0.5f));

            shapes.Clear();
            JunctionMarkingRules.Arrow(TurnMask.Right, shapes);
            Assert.That(MaxX(shapes), Is.GreaterThan(0.5f), "leans right");

            shapes.Clear();
            JunctionMarkingRules.Arrow(TurnMask.Straight | TurnMask.Left | TurnMask.Right, shapes);
            Assert.That(MinX(shapes), Is.LessThan(-0.5f));
            Assert.That(MaxX(shapes), Is.GreaterThan(0.5f));
            Assert.That(shapes.Count, Is.EqualTo(6), "stem, head, two branches with a head each");
        }

        [Test]
        public void ArrowPartsAreQuadsAndTriangles()
        {
            var shapes = new List<ShapePoint[]>();
            JunctionMarkingRules.Arrow(TurnMask.Straight | TurnMask.SlightLeft | TurnMask.SlightRight | TurnMask.Left, shapes);
            Assert.That(shapes.Count, Is.GreaterThan(0));
            foreach (ShapePoint[] part in shapes) Assert.That(part.Length, Is.EqualTo(3).Or.EqualTo(4));
        }

        [Test]
        public void ZebraBarsFillTheCrossingEvenly()
        {
            var bars = new List<(float from, float to)>();
            JunctionMarkingRules.ZebraBars(RoadMarkingStyles.Vienna, 1f, 8.5f, bars);
            Assert.That(bars.Count, Is.EqualTo(8));
            Assert.That(bars[0].from - 1f, Is.EqualTo(8.5f - bars[7].to).Within(1e-3f), "centred between the kerbs");
            for (int i = 1; i < bars.Count; i++)
            {
                Assert.That(bars[i].from - bars[i - 1].to, Is.EqualTo(RoadMarkingStyles.Vienna.ZebraGap).Within(1e-3f));
            }

            bars.Clear();
            JunctionMarkingRules.ZebraBars(RoadMarkingStyles.Vienna, 1f, 1.2f, bars);
            Assert.That(bars, Is.Empty, "no room for a bar");
        }

        /// <summary>Checks a crossing's line and bars (#1175): the bars' centres on one straight line square to the road, equal widths and gaps, all parallel to the road.</summary>
        static void AssertStraightBars(CrossingLine line, float dirX, float dirZ, List<(float from, float to)> bars)
        {
            float length = (float)System.Math.Sqrt(dirX * dirX + dirZ * dirZ);
            dirX /= length;
            dirZ /= length;
            Assert.That(line.AlongX, Is.EqualTo(dirX).Within(1e-4f), "bars parallel to the road");
            Assert.That(line.AlongZ, Is.EqualTo(dirZ).Within(1e-4f), "bars parallel to the road");
            Assert.That(line.AcrossX * dirX + line.AcrossZ * dirZ, Is.EqualTo(0f).Within(1e-4f), "the line square to the road");
            Assert.That(bars.Count, Is.GreaterThan(3));
            float width = bars[0].to - bars[0].from, gap = bars[1].from - bars[0].to;
            for (int i = 0; i < bars.Count; i++)
            {
                Assert.That(bars[i].to - bars[i].from, Is.EqualTo(width).Within(1e-4f), "every bar as wide");
                if (i > 0) Assert.That(bars[i].from - bars[i - 1].to, Is.EqualTo(gap).Within(1e-4f), "every gap as wide");
                line.At((bars[i].from + bars[i].to) * 0.5f, 0f, out float x, out float _, out float z);
                float setback = x * dirX + z * dirZ;
                Assert.That(setback, Is.EqualTo(line.Setback).Within(1e-3f), "bar " + i + " on the line, at the crossing's setback");
            }
        }

        [Test]
        public void ACrossingIsPaintedStraightAcrossItsRoad()
        {
            // A road going west from the junction; the pavement ends are staggered (north at x = -5, south at x = -7).
            Assert.That(CrossingPaint.Line(-5f, 0f, 5.25f, -7f, 0f, -5.25f, -1f, 0f, out CrossingLine line), Is.True);
            Assert.That(line.Setback, Is.EqualTo(7f).Within(1e-4f), "as far out as the further pavement end, so both kerbs are there");
            Assert.That(line.Width, Is.EqualTo(10.5f).Within(1e-4f), "kerb to kerb, straight across");
            Assert.That(line.AcrossZ, Is.EqualTo(-1f).Within(1e-4f), "from the first end towards the second");
            var bars = new List<(float from, float to)>();
            CrossingPaint.Bars(RoadMarkingStyles.Vienna, line, 1f, 1f, 0.7f, bars);
            AssertStraightBars(line, -1f, 0f, bars);
            Assert.That(bars[0].from, Is.GreaterThanOrEqualTo(1.7f - 1e-4f), "clear of the first kerb ramp");
            Assert.That(bars[bars.Count - 1].to, Is.LessThanOrEqualTo(10.5f - 1.7f + 1e-4f), "clear of the second kerb ramp");
        }

        [Test]
        public void ACrossingOnASkewedRoadIsSquareToThatRoad()
        {
            // A road leaving the junction at 30 degrees, its pavement ends cut along a skewed junction edge (not square to it).
            float dx = (float)System.Math.Cos(System.Math.PI / 6), dz = (float)System.Math.Sin(System.Math.PI / 6);
            float rx = dz, rz = -dx; // right of the road
            float ax = 6f * dx - 5.5f * rx, az = 6f * dz - 5.5f * rz; // left pavement, 6 m out
            float bx = 9f * dx + 5.5f * rx, bz = 9f * dz + 5.5f * rz; // right pavement, 9 m out
            Assert.That(CrossingPaint.Line(ax, 0.2f, az, bx, 1.2f, bz, dx * 2f, dz * 2f, out CrossingLine line), Is.True);
            Assert.That(line.Setback, Is.EqualTo(9f).Within(1e-3f));
            Assert.That(line.Width, Is.EqualTo(11f).Within(1e-3f), "square across, not along the skewed edge");
            line.At(line.Width, 0f, out float ex, out float ey, out float ez);
            Assert.That(ex, Is.EqualTo(bx).Within(1e-3f), "the line meets the further pavement's end");
            Assert.That(ez, Is.EqualTo(bz).Within(1e-3f));
            Assert.That(ey, Is.EqualTo(1.2f).Within(1e-4f), "rising with a sloping deck");
            var bars = new List<(float from, float to)>();
            CrossingPaint.Bars(RoadMarkingStyles.Vienna, line, 1f, 1f, 0.7f, bars);
            AssertStraightBars(line, dx, dz, bars);
        }

        [Test]
        public void ACrossingWithNoRoadDirectionRunsStraightBetweenItsEnds()
        {
            Assert.That(CrossingPaint.Line(0f, 0f, 0f, 0f, 0f, 8f, 0f, 0f, out CrossingLine line), Is.True);
            Assert.That(line.Width, Is.EqualTo(8f).Within(1e-4f));
            Assert.That(line.AcrossZ, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(line.AlongX * line.AcrossX + line.AlongZ * line.AcrossZ, Is.EqualTo(0f).Within(1e-4f), "bars square to the path");
            Assert.That(CrossingPaint.Line(0f, 0f, 0f, 0.1f, 0f, 0.1f, 1f, 0f, out _), Is.False, "too short to paint");
        }

        [Test]
        public void TheStopLineStaysBehindTheCrossing()
        {
            RoadMarkingStyle style = RoadMarkingStyles.Vienna;
            CrossingPaint.Line(-5f, 0f, 5.25f, -7f, 0f, -5.25f, -1f, 0f, out CrossingLine line);
            // A lane ending at the junction's edge, x = -4: the crossing is 3 m further out.
            float back = CrossingPaint.LineBack(style, JunctionMarkingRules.LineBack(true, false), line, 4f);
            float lineNear = 4f + back - style.StopLineWidth * 0.5f, crossingFar = line.Setback + style.ZebraLength * 0.5f;
            Assert.That(lineNear, Is.GreaterThanOrEqualTo(crossingFar + CrossingPaint.StopLineGap - 1e-4f), "behind the crossing's paint");
            // A crossing right at the lane's end keeps the rules' own distance.
            CrossingPaint.Line(-4f, 0f, 5.25f, -4f, 0f, -5.25f, -1f, 0f, out CrossingLine atEdge);
            Assert.That(CrossingPaint.LineBack(style, 3.6f, atEdge, 4f), Is.EqualTo(3.6f));
        }

        static float MinX(List<ShapePoint[]> shapes)
        {
            float min = float.MaxValue;
            foreach (ShapePoint[] part in shapes) foreach (ShapePoint p in part) if (p.X < min) min = p.X;
            return min;
        }

        static float MaxX(List<ShapePoint[]> shapes)
        {
            float max = float.MinValue;
            foreach (ShapePoint[] part in shapes) foreach (ShapePoint p in part) if (p.X > max) max = p.X;
            return max;
        }
    }
}
