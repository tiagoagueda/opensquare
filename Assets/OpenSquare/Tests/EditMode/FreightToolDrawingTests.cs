using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What the freight tools work out while the player draws (#1363): stretches in whole positions, a yard that runs on
    /// from other track, rectangles against their neighbours, handles.
    /// </summary>
    public class FreightToolDrawingTests
    {
        static readonly float2 Room = new float2(0f, 600f);
        static readonly float2 North = new float2(0f, 1f), East = new float2(1f, 0f);

        [SetUp]
        public void SetUp() => FreightFixtures.ResetRules();

        [TearDown]
        public void TearDown() => FreightFixtures.ResetRules();

        static PlaceRule Rule(LoadingPlaceKind kind) => FreightPlaceRules.Current.Of(kind);

        static void At(float2 actual, float x, float y, string why = null)
        {
            Assert.That(actual.x, Is.EqualTo(x).Within(1e-3f), why);
            Assert.That(actual.y, Is.EqualTo(y).Within(1e-3f), why);
        }

        [Test]
        public void ADragGivesWholePositionsWhenItNearlyDoes()
        {
            PlaceRule pad = Rule(LoadingPlaceKind.ContainerPad);
            At(FreightDrawing.Stretch(100f, 298.4f, pad, Room, null), 100f, 300f, "two positions of 100 m");
            At(FreightDrawing.Stretch(100f, 250.2f, pad, Room, null), 100f, 250f, "whole metres between");
            At(FreightDrawing.Stretch(400f, 201f, pad, Room, null), 200f, 400f, "dragged back");
            At(FreightDrawing.Stretch(100f, 120f, pad, Room, null), 100f, 200f, "never shorter than the kind may be");
        }

        [Test]
        public void DockDoorsAreAlwaysWhole()
        {
            PlaceRule dock = Rule(LoadingPlaceKind.GoodsDockRoad);
            foreach (float to in new[] { 11f, 13.2f, 37.7f, 90f })
            {
                float2 s = FreightDrawing.Stretch(0f, to, dock, new float2(-1000f, 1000f), null);
                Assert.That((s.y - s.x) % 4f, Is.EqualTo(0f).Within(1e-3f), to + " m");
            }
        }

        [Test]
        public void AStretchLiesAgainstItsNeighbourAndStaysOnItsTrack()
        {
            PlaceRule pad = Rule(LoadingPlaceKind.ContainerPad);
            var marks = new List<float> { 250.5f };
            At(FreightDrawing.Stretch(252f, 421.2f, pad, Room, marks), 250.5f, 421.5f, "from the neighbour's end");
            At(FreightDrawing.Stretch(560f, 590f, pad, Room, marks), 500f, 600f, "moved back whole at the end of the track");
            At(FreightDrawing.Stretch(10f, 30f, pad, new float2(0f, 60f), null), 0f, 60f, "cut to a track that is too short, which the check says");
            At(FreightDrawing.Ghost(300f, pad, Room, marks), 250.5f, 350.5f, "before the drag too");
            At(FreightDrawing.Ghost(3f, pad, Room, null), 0f, 100f);
        }

        [Test]
        public void EveryKindStartsAsLongAndAsWideAsItMayBe()
        {
            foreach (LoadingPlaceKind kind in LoadingPlaceKinds.Drawn)
            {
                PlaceRule rule = Rule(kind);
                float2 ghost = FreightDrawing.Ghost(1000f, rule, new float2(0f, 2000f), null);
                Assert.That(ghost.y - ghost.x, Is.GreaterThanOrEqualTo(rule.MinLength - 1e-3f), kind.ToString());
                float width = FreightDrawing.SnapWidth(FreightDrawing.StartWidth(rule), rule);
                Assert.That(width, Is.GreaterThanOrEqualTo(rule.Width.Hard).And.LessThanOrEqualTo(rule.WidestWidth), kind.ToString());
            }
        }

        [Test]
        public void OneEndOfABuiltPlaceMovesAndTheOtherStays()
        {
            PlaceRule pad = Rule(LoadingPlaceKind.ContainerPad);
            At(FreightDrawing.Resize(200f, 400f, PlatformHandle.End, 501f, pad, Room, null), 200f, 500f);
            At(FreightDrawing.Resize(200f, 400f, PlatformHandle.Start, 370f, pad, Room, null), 300f, 400f, "no shorter than it may be");
            At(FreightDrawing.Resize(200f, 400f, PlatformHandle.Start, -50f, pad, new float2(30f, 600f), null), 30f, 400f, "not over the points");
            At(FreightDrawing.Resize(200f, 400f, PlatformHandle.Back, 501f, pad, Room, null), 200f, 400f);
        }

        [Test]
        public void HandlesAreAtTheEndsAndTheBack()
        {
            Assert.That(FreightDrawing.HandleAt(200.5f, 8f, 200f, 300f, 1, 1.7f, 20f), Is.EqualTo(PlatformHandle.Start));
            Assert.That(FreightDrawing.HandleAt(250f, 21f, 200f, 300f, 1, 1.7f, 20f), Is.EqualTo(PlatformHandle.Back));
            Assert.That(FreightDrawing.HandleAt(250f, 10f, 200f, 300f, 1, 1.7f, 20f), Is.EqualTo(PlatformHandle.None));
            Assert.That(FreightDrawing.HandleAt(250f, -8f, 200f, 300f, 0, float.NaN, 16f), Is.EqualTo(PlatformHandle.Back), "over both sides of its track, on either");
            Assert.That(FreightDrawing.HandleAt(250f, 8f, 200f, 300f, 0, float.NaN, 16f), Is.EqualTo(PlatformHandle.Back));

            // Its front looks north: its left end, as seen from the terminal, is in the west.
            var ground = new Rect2(new float2(100f, 50f), North, new float2(20f, 10f));
            At(FreightDrawing.FromFrontLeft(ground, new float2(80f, 60f)), 0f, 0f);
            At(FreightDrawing.FromFrontLeft(ground, new float2(110f, 45f)), 30f, 15f);
            Assert.That(FreightDrawing.HandleAt(ground, new float2(100f, 40.5f)), Is.EqualTo(PlatformHandle.Back));
            Assert.That(FreightDrawing.HandleAt(ground, new float2(120.5f, 50f)), Is.EqualTo(PlatformHandle.End));
            Assert.That(FreightDrawing.HandleAt(ground, new float2(100f, 60f)), Is.EqualTo(PlatformHandle.None), "the front stays");
        }

        [Test]
        public void AYardRunsOnFromTheTrackItStartsAt()
        {
            At(FreightDrawing.FarEnd(float2.zero, new float2(200.3f, 2f), East), 200f, 0f, "in line, in whole metres");
            float2 off = FreightDrawing.FarEnd(float2.zero, new float2(200f, 60f), East);
            Assert.That(off.y, Is.GreaterThan(50f), "a bend asked for stays one");
            At(FreightDrawing.Control(float2.zero, new float2(200f, 0f), float2.zero, float2.zero), 100f, 0f, "straight");
            At(FreightDrawing.Control(float2.zero, new float2(200f, 0f), East, float2.zero), 100f, 0f);

            // It leaves the way the track points, and bends as much at each end.
            float2 d = new float2(200f, 60f), c = FreightDrawing.Control(float2.zero, d, East, float2.zero);
            Assert.That(c.y, Is.EqualTo(0f).Within(1e-3f));
            Assert.That(math.length(d - c), Is.EqualTo(c.x).Within(0.05f));
            At(FreightDrawing.Control(float2.zero, new float2(200f, 100f), East, new float2(0f, -1f)), 200f, 0f, "joining two tracks: where their lines meet");
        }

        [Test]
        public void RectanglesLieAgainstTheirNeighbours()
        {
            var near = new List<Rect2> { new Rect2(new float2(0f, 0f), North, new float2(20f, 10f)) };
            At(FreightDrawing.SnapCorner(new float2(21.5f, -8.2f), North, near), 20f, -10f, "both edges are near");
            At(FreightDrawing.SnapCorner(new float2(33.3f, 0.4f), North, null, float2.zero), 33f, 0f, "whole metres from the first corner");
            Rect2 beside = FreightDrawing.SnapRect(new Rect2(new float2(31f, 0.5f), North, new float2(10f, 10f)), near);
            At(beside.Centre, 30f, 0f);
            Assert.That(Rect2.Overlap(beside, near[0]), Is.False);
            Rect2 askew = FreightDrawing.SnapRect(new Rect2(new float2(31f, 0.5f), math.normalize(new float2(1f, 2f)), new float2(10f, 10f)), near);
            At(askew.Centre, 31f, 0.5f, "not what lies another way");
            Rect2 drawn = FreightDrawing.Between(new float2(10f, 40f), new float2(-20f, 60f), North);
            At(drawn.Centre, -5f, 50f);
            At(drawn.HalfSize, 15f, 10f);
        }

        [Test]
        public void ATurnGoesTheWayAYawGrows()
        {
            for (int yaw = -170; yaw <= 180; yaw += 35)
            {
                float2 forward = FreightDrawing.Turned(North, yaw);
                // 180 and -180 are one way.
                Assert.That(math.cos(math.radians(FreightDrawing.YawOf(forward) - yaw)), Is.EqualTo(1f).Within(1e-5f), yaw.ToString());
                Assert.That(FreightDrawing.YawOf(FreightDrawing.Turned(forward, -yaw)), Is.EqualTo(0f).Within(0.01f));
            }
        }

        [Test]
        public void EveryRoleHasAColourOfItsOwn()
        {
            foreach (ColourPalette palette in Enum.GetValues(typeof(ColourPalette)))
            {
                List<Rgb> colours = FreightTrackRoles.All.Select(r => FreightDrawing.ColourOf(palette, r)).ToList();
                Assert.That(colours.Distinct().Count(), Is.EqualTo(colours.Count), palette.ToString());
            }
        }
    }
}
