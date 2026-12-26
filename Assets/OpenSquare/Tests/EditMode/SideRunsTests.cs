using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Where a road or track is cut for the sides of the areas it runs through, and how its cross-section is laid out in each (#1729).</summary>
    public class SideRunsTests
    {
        static readonly TrafficSides s_Map = TrafficSides.Default;

        static TrafficSides Left
        {
            get
            {
                TrafficSides s = TrafficSides.Default;
                s.Road = s.Tram = TrafficSide.Left;
                return s;
            }
        }

        static Bezier3 Line(float length) => Bezier3.Line(new float3(0f, 0f, 0f), new float3(length, 0f, 0f));

        static CrossSection Street(params LaneSpec[] lanes) => new CrossSection("test.street", "Street", RoadClass.Local, 13.9f, lanes.ToList());

        static LaneSpec Lane(LaneType type, LaneDirection way) => new LaneSpec(type, way, 3f);

        [Test]
        public void ARoadIsCutWhereTheAreaEnds()
        {
            List<SideRuns.Run> runs = SideRuns.Along(Line(200f), p => p.x < 80f ? s_Map : Left);
            Assert.That(runs.Count, Is.EqualTo(2));
            Assert.That(runs[0].From, Is.EqualTo(0f));
            Assert.That(runs[0].To * 200f, Is.EqualTo(80f).Within(0.1f));
            Assert.That(runs[1].From, Is.EqualTo(runs[0].To));
            Assert.That(runs[1].To, Is.EqualTo(1f));
            Assert.That(runs[0].Sides, Is.EqualTo(s_Map));
            Assert.That(runs[1].Sides, Is.EqualTo(Left));
        }

        [Test]
        public void AnEndTooShortForAPieceKeepsTheOtherPartsSide()
        {
            Assert.That(SideRuns.Along(Line(100f), p => p.x < 7f ? s_Map : Left).Single().Sides, Is.EqualTo(Left));
            Assert.That(SideRuns.Along(Line(100f), p => p.x > 94f ? s_Map : Left).Single().Sides, Is.EqualTo(Left));
            Assert.That(SideRuns.Along(Line(100f), p => p.x < 9f ? s_Map : Left).Count, Is.EqualTo(2));
        }

        [Test]
        public void ARoadAlongAJaggedBoundaryStaysWhole()
        {
            // In and out of the other area every 16 m, as the boundary's cells step beside the road.
            List<SideRuns.Run> runs = SideRuns.Along(Line(400f), p => p.x > 100f && p.x < 200f && ((int)p.x / 16) % 2 == 0 ? Left : s_Map);
            Assert.That(runs.Single().Sides, Is.EqualTo(s_Map));
            // Through a wide part of it, it is cut twice.
            Assert.That(SideRuns.Along(Line(400f), p => p.x > 100f && p.x < 200f ? Left : s_Map).Count, Is.EqualTo(3));
        }

        [Test]
        public void ThePiecesOfARoadShareItsCuts()
        {
            Bezier3 line = Line(200f);
            List<SideRuns.Run> runs = SideRuns.Along(line, p => p.x < 100f ? s_Map : Left);
            Assert.That(SideRuns.Within(runs, line, 0f, 0.4f).Single().Sides, Is.EqualTo(s_Map));
            Assert.That(SideRuns.Within(runs, line, 0.6f, 1f).Single().Sides, Is.EqualTo(Left));
            Assert.That(SideRuns.Within(runs, line, 0.4f, 0.6f).Count, Is.EqualTo(2));
            // Five metres of it in the first area: no piece that short.
            Assert.That(SideRuns.Within(runs, line, 0.475f, 0.7f).Single().Sides, Is.EqualTo(Left));
        }

        [Test]
        public void ARoadNotCutTakesTheSidesOfMostOfIt()
        {
            Bezier3 line = Line(300f);
            Assert.That(SideRuns.Most(SideRuns.Along(line, p => p.x < 100f ? s_Map : Left), line), Is.EqualTo(Left));
            Assert.That(SideRuns.Most(SideRuns.Along(line, p => p.x > 100f && p.x < 200f ? Left : s_Map), line), Is.EqualTo(s_Map));
        }

        [Test]
        public void OnlyTheSidesOfItsOwnKindCount()
        {
            TrafficSides there = DrivingSides.All(DrivingSide.Reverse).Over(s_Map);
            TrafficSides street = SideRuns.For(Street(Lane(LaneType.Driving, LaneDirection.Forward)), s_Map, there);
            Assert.That(street.Road, Is.EqualTo(TrafficSide.Left));
            Assert.That(street.Tram, Is.EqualTo(TrafficSide.Left));
            Assert.That(street.HeavyRail, Is.EqualTo(s_Map.HeavyRail));
            Assert.That(street.Metro, Is.EqualTo(s_Map.Metro));
        }

        [Test]
        public void RelaidThereAndBackIsTheSame()
        {
            CrossSection street = Street(
                Lane(LaneType.Sidewalk, LaneDirection.Both), Lane(LaneType.Driving, LaneDirection.Backward),
                Lane(LaneType.Bus, LaneDirection.Forward), Lane(LaneType.Driving, LaneDirection.Forward));
            street.NoiseWalls = NoiseWallSides.Left;
            CrossSection left = SideRuns.Relaid(street, s_Map, Left);
            Assert.That(left.Lanes.Select(l => (l.Type, l.Direction)), Is.EqualTo(street.Lanes.Select(l => (l.Type, l.Direction)).Reverse()));
            Assert.That(left.NoiseWalls, Is.EqualTo(NoiseWallSides.Left), "the wall stays by the houses");
            Assert.That(LaneDraft.Same(SideRuns.Relaid(left, Left, s_Map), street), Is.True);
            Assert.That(SideRuns.Relaid(street, s_Map, s_Map), Is.SameAs(street));
        }

        [Test]
        public void ASingleTramTrackKeepsItsWay()
        {
            // Only the road changes sides: the lane network then turns the tracks round, which a pair needs and one track does not.
            TrafficSides roadOnly = s_Map;
            roadOnly.Road = TrafficSide.Left;
            CrossSection one = Street(Lane(LaneType.LightRail, LaneDirection.Forward), Lane(LaneType.Driving, LaneDirection.Forward));
            Assert.That(SideRuns.Relaid(one, s_Map, roadOnly).Lanes.Single(l => l.Type == LaneType.LightRail).Direction, Is.EqualTo(LaneDirection.Backward));
            Assert.That(SideRuns.Relaid(one, s_Map, Left).Lanes.Single(l => l.Type == LaneType.LightRail).Direction, Is.EqualTo(LaneDirection.Forward));
            Assert.That(LaneDraft.Same(SideRuns.Relaid(SideRuns.Relaid(one, s_Map, roadOnly), roadOnly, s_Map), one), Is.True);

            CrossSection two = Street(Lane(LaneType.LightRail, LaneDirection.Backward), Lane(LaneType.LightRail, LaneDirection.Forward));
            Assert.That(SideRuns.Relaid(two, s_Map, roadOnly).Lanes.Select(l => l.Direction), Is.EqualTo(new[] { LaneDirection.Forward, LaneDirection.Backward }));
        }

        [Test]
        public void AnAreasSidesAreWrittenAndReadAsWords()
        {
            var sides = new DrivingSides { Road = DrivingSide.Left, Metro = DrivingSide.Reverse };
            Assert.That(DrivingSidesText.Write(sides), Is.EqualTo("road:left, metro:reverse"));
            Assert.That(DrivingSidesText.Read(DrivingSidesText.Write(sides)), Is.EqualTo(sides));
            Assert.That(DrivingSidesText.Write(default), Is.Empty);
            Assert.That(DrivingSidesText.Read(null).IsDefault, Is.True);
            Assert.That(DrivingSidesText.Read(" Tram : Right,hover:left,road:up,heavy_rail"), Is.EqualTo(new DrivingSides { Tram = DrivingSide.Right }));
        }
    }
}
