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
