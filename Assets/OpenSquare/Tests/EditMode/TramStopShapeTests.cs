using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The lanes of a street round its tram stops (#1286, <see cref="TramStopShape"/>): over the track past a
    /// cape, narrowed round an island, the tracks spread round a central platform; and everything at the
    /// street's ends as if there were no stop. Unity-free.
    /// </summary>
    public class TramStopShapeTests
    {
        const float Stop = 150f;

        /// <summary>A street of this preset 300 m long from a junction at 0 to one at 300, between stubs, with stops on it.</summary>
        static (LaneNetwork lanes, TrafficNetworkAdapter.Result traffic, CrossSection section) Street(string preset, TrafficSide side, TrafficSide tram,
            float length, bool curved, params (float at, float across)[] stops) =>
            StreetOf(RoadPresets.Get(preset, side), side, tram, length, curved, stops);

        static (LaneNetwork lanes, TrafficNetworkAdapter.Result traffic, CrossSection section) StreetOf(CrossSection section, TrafficSide side, TrafficSide tram,
            float length, bool curved, params (float at, float across)[] stops)
        {
            var input = new NetworkInput { Side = side, TramSide = tram };
            foreach (float x in new[] { -80f, 0f, length, length + 80f }) input.Nodes.Add(new NetworkInput.Node { Position = new float3(x, 0f, 0f) });
            for (int s = 0; s < 3; s++)
            {
                float3 a = input.Nodes[s].Position, b = input.Nodes[s + 1].Position;
                Bezier3 curve = Bezier3.Line(a, b);
                if (s == 1 && curved) curve = new Bezier3(a, a + new float3(length / 3f, 0f, 0f), b - new float3(length / 3f, 0f, 25f), b);
                input.Segments.Add(new NetworkInput.Segment { Key = (ulong)(s + 1), Start = s, End = s + 1, Curve = curve, Section = section });
            }

            input.ShapeJunctions();
            input.Segments[1].Stops = new List<StopOnStreet>();
            for (int i = 0; i < stops.Length; i++)
            {
                input.Segments[1].Stops.Add(new StopOnStreet { Id = (ulong)(10 + i), T = stops[i].at / length, Across = stops[i].across });
            }

            LaneNetwork lanes = LaneNetworkBuilder.Build(input);
            return (lanes, TrafficNetworkAdapter.Build(lanes), section);
        }

        static Lane LaneOf((LaneNetwork lanes, TrafficNetworkAdapter.Result traffic, CrossSection section) street, int strip)
        {
            int id = street.traffic.TrafficLane[street.lanes.SegmentLaneStart[1] + strip];
            return id < 0 ? null : street.traffic.Network.Lanes[id];
        }

        /// <summary>Where a lane lies across the street (positive right of +X) at x metres along it.</summary>
        static float AcrossAt(Lane lane, float x)
        {
            Polyline path = lane.Path;
            for (int i = 1; i < path.PointCount; i++)
            {
                float3 a = path[i - 1], b = path[i];
                if ((a.x - x) * (b.x - x) <= 0f && a.x != b.x) return -math.lerp(a.z, b.z, (x - a.x) / (b.x - a.x));
            }

            Assert.Fail("the lane does not reach " + x);
            return 0f;
        }

        static int[] Strips(CrossSection section, LaneType type) => Enumerable.Range(0, section.Lanes.Count).Where(i => section.Lanes[i].Type == type).ToArray();

        [Test]
        public void PastACapeTheLanesItTakesRunOverTheTrackAndBackAgain([Values(RoadPresets.TramAvenue, RoadPresets.TramStreet)] string preset,
            [Values(TrafficSide.Right, TrafficSide.Left)] TrafficSide side, [Values(false, true)] bool right)
        {
            float across = preset == RoadPresets.TramAvenue ? 8f : 4f;
            var street = Street(preset, side, side, 300f, false, (Stop, right ? across : -across));
            var plain = Street(preset, side, side, 300f, false);
            int[] tracks = Strips(street.section, LaneType.LightRail);
            int track = right ? tracks[1] : tracks[0];
            int[] taken = Strips(street.section, LaneType.Driving).Where(i => i > track == right).Where(i => right ? i > track : i < track).ToArray();
            Assert.That(taken, Is.Not.Empty);

            Lane rails = LaneOf(street, track);
            foreach (int strip in taken)
            {
                Lane lane = LaneOf(street, strip), usual = LaneOf(plain, strip);
                for (float x = Stop - 17f; x <= Stop + 17f; x += 2f)
                {
                    Assert.That(AcrossAt(lane, x), Is.EqualTo(AcrossAt(rails, x)).Within(0.02f), $"strip {strip} at {x}: over the track");
                }

                foreach (float x in new[] { 20f, 80f, 220f, 280f })
                {
                    Assert.That(AcrossAt(lane, x), Is.EqualTo(AcrossAt(usual, x)).Within(0.02f), $"strip {strip} at {x}: in its own lane");
                }

                Assert.That(math.dot(rails.Path.DirectionAt(100f), lane.Path.DirectionAt(lane.Length * 0.5f)), Is.GreaterThan(0.99f), "the way the tram goes");
            }

            // The other side, and the trams, keep their lines.
            foreach (int strip in Strips(street.section, LaneType.Driving).Except(taken).Concat(tracks))
            {
                Assert.That(AcrossAt(LaneOf(street, strip), Stop), Is.EqualTo(AcrossAt(LaneOf(plain, strip), Stop)).Within(1e-3f));
            }

            // One stretch shared by the track and the lanes, the platform inside it.
            Assert.That(street.traffic.Network.SharedStretches.Count, Is.EqualTo(1));
            SharedStretch shared = street.traffic.Network.SharedStretches[0];
            Assert.That(shared.Lanes, Is.EquivalentTo(taken.Append(track).Select(s => LaneOf(street, s).Id)));
            for (int i = 0; i < shared.Lanes.Length; i++)
            {
                Lane lane = street.traffic.Network.Lanes[shared.Lanes[i]];
                float a = lane.Path.PointAt(shared.From[i]).x, b = lane.Path.PointAt(shared.To[i]).x;
                Assert.That(math.min(a, b), Is.InRange(Stop - 17f - 45f, Stop - 17f));
                Assert.That(math.max(a, b), Is.InRange(Stop + 17f, Stop + 17f + 45f));
                Assert.That(math.abs(math.min(a, b) - (Stop - (math.max(a, b) - Stop))), Is.LessThan(0.5f), "alike on both sides");
            }
        }

        [Test]
        public void AStopChangesNothingAtTheStreetsEndsNorAnyNumber([Values(RoadPresets.TramAvenue, RoadPresets.TramStreet)] string preset,
            [Values(TrafficSide.Right, TrafficSide.Left)] TrafficSide side, [Values(4f, 8f, 0.5f)] float across)
        {
            var street = Street(preset, side, side, 300f, true, (Stop, across), (90f, -across));
            var plain = Street(preset, side, side, 300f, true);
            TrafficNetwork a = street.traffic.Network, b = plain.traffic.Network;
            Assert.That(a.Lanes.Count, Is.EqualTo(b.Lanes.Count));
            Assert.That(a.Turns.Count, Is.EqualTo(b.Turns.Count));
            for (int i = 0; i < a.Lanes.Count; i++)
            {
                Lane p = a.Lanes[i], q = b.Lanes[i];
                Assert.That((p.RoadId, p.From, p.To, p.Kind, p.LeftLane, p.RightLane), Is.EqualTo((q.RoadId, q.From, q.To, q.Kind, q.LeftLane, q.RightLane)));
                Assert.That(math.distance(p.Path.Start, q.Path.Start), Is.LessThan(1e-3f), $"lane {i} starts where it did");
                Assert.That(math.distance(p.Path.End, q.Path.End), Is.LessThan(1e-3f), $"lane {i} ends where it did");
                Assert.That(math.dot(p.Path.EndHeading, q.Path.EndHeading), Is.GreaterThan(0.9999f));
            }

            for (int t = 0; t < a.Turns.Count; t++)
            {
                Assert.That((a.Turns[t].FromLane, a.Turns[t].ToLane), Is.EqualTo((b.Turns[t].FromLane, b.Turns[t].ToLane)));
            }
        }

        [Test]
        public void TheTracksSpreadRoundACentralPlatformAndTheLanesNarrow([Values(TrafficSide.Right, TrafficSide.Left)] TrafficSide side)
        {
            var street = Street(RoadPresets.TramAvenue, side, side, 300f, false, (Stop, 0.5f));
            TramStopShape shape = street.lanes.StopShapes[1];
            Assert.That(AcrossAt(LaneOf(street, 4), Stop), Is.EqualTo(-3.1f).Within(0.01f));
            Assert.That(AcrossAt(LaneOf(street, 5), Stop), Is.EqualTo(3.1f).Within(0.01f));
            float metres = shape.MetresAt(Stop / 300f);
            Assert.That(shape.Edges(5, metres).x - shape.Edges(4, metres).y, Is.EqualTo(TramStops.CentralPlatformMetres).Within(0.01f), "room for the platform");
            AssertSideBySide(street, metres);
            Assert.That(street.traffic.Network.SharedStretches, Is.Empty, "every lane stays its own");
        }

        [Test]
        public void ASideIslandTakesTheInnerLaneWhoseTrafficMergesOntoTheOuter([Values(TrafficSide.Right, TrafficSide.Left)] TrafficSide side)
        {
            var street = Street(RoadPresets.TramAvenue, side, side, 300f, false, (Stop, 4.5f));
            TramStopShape shape = street.lanes.StopShapes[1];
            float metres = shape.MetresAt(Stop / 300f);
            float outer = AcrossAt(LaneOf(street, 8), Stop);
            Assert.That(outer, Is.EqualTo(8.675f).Within(0.01f), "the outer lane as it was");
            Assert.That(AcrossAt(LaneOf(street, 7), Stop), Is.EqualTo(outer).Within(0.01f));
            Assert.That(shape.Edges(8, metres).x, Is.GreaterThanOrEqualTo(3.2f + TramStops.IslandWidthMetres));
            AssertSideBySide(street, metres);
            Assert.That(street.traffic.Network.SharedStretches.Single().Lanes, Is.EquivalentTo(new[] { LaneOf(street, 7).Id, LaneOf(street, 8).Id }), "and no tram");
        }

        /// <summary>The strips lie side by side in their order, none of those left narrower than its least.</summary>
        static void AssertSideBySide((LaneNetwork lanes, TrafficNetworkAdapter.Result traffic, CrossSection section) street, float metres)
        {
            TramStopShape shape = street.lanes.StopShapes[1];
            for (float at = metres - 60f; at <= metres + 60f; at += 5f)
            {
                float x = -street.section.HalfWidth;
                for (int i = 0; i < street.section.Lanes.Count; i++)
                {
                    float2 edges = shape.Edges(i, at);
                    Assert.That(edges.x, Is.GreaterThanOrEqualTo(x - 1e-3f), $"strip {i} at {at}");
                    Assert.That(edges.y, Is.GreaterThanOrEqualTo(edges.x - 1e-3f));
                    x = edges.y;
                }

                Assert.That(x, Is.EqualTo(street.section.HalfWidth).Within(1e-3f), "the kerbs stay");
            }

            for (int i = 0; i < street.section.Lanes.Count; i++)
            {
                LaneSpec lane = street.section.Lanes[i];
                float width = shape.Edges(i, metres).y - shape.Edges(i, metres).x;
                if (lane.Type.IsForMovingVehicles() && width > 0.01f) Assert.That(width, Is.GreaterThanOrEqualTo(lane.Type.MinWidth() - 1e-3f), $"strip {i}");
            }
        }

        [Test]
        public void ThereIsNoCapeWhereTheTrackDoesNotCarryCars()
        {
            foreach (Surface surface in new[] { Surface.Grass, Surface.Ballast, Surface.Gravel })
            {
                CrossSection avenue = RoadPresets.Get(RoadPresets.TramAvenue).WithTramSurface(surface), narrow = RoadPresets.Get(RoadPresets.TramStreet).WithTramSurface(surface);
                Assert.That(TramStops.Layout(avenue, TrafficSide.Right, TrafficSide.Right, 8f, out TramStopLayout wide), Is.True);
                Assert.That(wide.Form, Is.EqualTo(TramStopForm.SideIsland), surface + ": an island where it fits");
                TramStops.Layout(avenue, TrafficSide.Right, TrafficSide.Right, wide.Offset, out TramStopLayout again);
                Assert.That((again.Form, again.Offset), Is.EqualTo((wide.Form, wide.Offset)), "reads back");
                TramStops.Layout(narrow, TrafficSide.Right, TrafficSide.Right, 4f, out TramStopLayout kerb);
                Assert.That(kerb.Form, Is.EqualTo(TramStopForm.Kerbside), surface + ": else at the kerb");
                TramStops.Layout(narrow, TrafficSide.Right, TrafficSide.Right, kerb.Offset, out again);
                Assert.That(again.Form, Is.EqualTo(TramStopForm.Kerbside), "reads back");
            }

            foreach (Surface surface in new[] { Surface.Asphalt, Surface.Concrete, Surface.Setts, Surface.Pavers })
            {
                TramStops.Layout(RoadPresets.Get(RoadPresets.TramStreet).WithTramSurface(surface), TrafficSide.Right, TrafficSide.Right, 4f, out TramStopLayout cape);
                Assert.That(cape.Form, Is.EqualTo(TramStopForm.Cape), surface.ToString());
            }
        }

        [Test]
        public void WhereTramsKeepToTheOtherSideNobodyIsSentAgainstThem()
        {
            // Trams on the left in right-hand traffic: the track beside the lanes runs against them.
            var street = Street(RoadPresets.TramStreet, TrafficSide.Right, TrafficSide.Left, 300f, false, (Stop, 4f));
            TramStops.Layout(street.section, TrafficSide.Right, TrafficSide.Left, 4f, out TramStopLayout layout);
            Assert.That(layout.Form, Is.EqualTo(TramStopForm.Kerbside));
            Assert.That(street.lanes.StopShapes[1], Is.Null);
            Assert.That(street.traffic.Network.SharedStretches, Is.Empty);
        }

        [Test]
        public void CapesFacingEachOtherAndOneAfterTheOtherEachMoveTheirOwnLanes()
        {
            var facing = Street(RoadPresets.TramStreet, TrafficSide.Right, TrafficSide.Right, 300f, false, (Stop, 4f), (Stop, -4f));
            Assert.That(facing.traffic.Network.SharedStretches.Count, Is.EqualTo(2));
            var apart = Street(RoadPresets.TramStreet, TrafficSide.Right, TrafficSide.Right, 400f, false, (100f, 4f), (300f, 4f));
            Assert.That(apart.traffic.Network.SharedStretches.Count, Is.EqualTo(2));
            var near = Street(RoadPresets.TramStreet, TrafficSide.Right, TrafficSide.Right, 300f, false, (130f, 4f), (170f, 4f));
            Assert.That(near.traffic.Network.SharedStretches.Count, Is.EqualTo(1), "one long cape");
            Lane lane = LaneOf(near, 4), rails = LaneOf(near, 3);
            for (float x = 113f; x <= 187f; x += 4f) Assert.That(AcrossAt(lane, x), Is.EqualTo(AcrossAt(rails, x)).Within(0.02f));
        }

        [Test]
        public void OnAShortStreetTheLanesMoveOnlyAsFarAsThereIsRoom()
        {
            var cramped = Street(RoadPresets.TramStreet, TrafficSide.Right, TrafficSide.Right, 60f, false, (25f, 4f));
            Assert.That(cramped.lanes.StopShapes[1], Is.Not.Null);
            Lane lane = LaneOf(cramped, 4);
            Assert.That(AcrossAt(lane, 25f), Is.EqualTo(AcrossAt(LaneOf(cramped, 3), 25f)).Within(0.02f), "over the track beside the stop");
            Assert.That(-lane.Path.Start.z, Is.EqualTo(4.825f).Within(0.01f), "in place at the junction");
            var tiny = Street(RoadPresets.TramStreet, TrafficSide.Right, TrafficSide.Right, 24f, false, (12f, 4f));
            Assert.That(tiny.lanes.StopShapes[1], Is.Null, "no room at all: the lanes stay");
        }

        // ------------------------------------------------------- slower, longer, and no parking (#1322)

        [Test]
        public void TramsAndCarsSlowInTheTapersAndNowhereElse([Values(TrafficSide.Right, TrafficSide.Left)] TrafficSide side)
        {
            var central = Street(RoadPresets.TramAvenue, side, side, 300f, false, (Stop, 0.5f));
            foreach (int track in Strips(central.section, LaneType.LightRail))
            {
                Lane rails = LaneOf(central, track);
                Assert.That(rails.Curves.Count, Is.EqualTo(2), "off its line and back");
                foreach (OpenSquare.Core.Rail.SpeedStretch c in rails.Curves)
                {
                    Assert.That(c.Speed * 3.6f, Is.InRange(18f, 30f), "km/h round 60 m");
                    Assert.That(c.To - c.From, Is.InRange(10f, 45f));
                    Assert.That(c.To < rails.Length * 0.5f || c.From > rails.Length * 0.5f, Is.True, "line speed beside the platform");
                }
            }

            var cape = Street(RoadPresets.TramStreet, side, side, 300f, false, (Stop, 4f));
            Lane over = LaneOf(cape, 4), other = LaneOf(cape, 1);
            Assert.That(over.Curves.Select(c => c.Speed * 3.6f), Has.All.InRange(28f, 36f), "km/h round 40 m");
            Assert.That(over.Curves.Count, Is.EqualTo(2));
            Assert.That(over.Curves[0].From, Is.GreaterThan(60f));
            Assert.That(other.Curves == null || other.Curves.Count == 0, Is.True, "the lane the cape leaves alone");
            Assert.That(LaneOf(cape, 3).Curves == null || LaneOf(cape, 3).Curves.Count == 0, Is.True, "the tram keeps its line");
        }

        [Test]
        public void AShortStreetsTapersAreSlowerButNeverACrawl()
        {
            var cramped = Street(RoadPresets.TramStreet, TrafficSide.Right, TrafficSide.Right, 60f, false, (25f, 4f));
            float[] speeds = LaneOf(cramped, 4).Curves.Select(c => c.Speed * 3.6f).ToArray();
            Assert.That(speeds, Has.All.InRange(14.9f, 25f));
        }

        /// <summary>A street with a tram, a driving lane and parking each way.</summary>
        static CrossSection Parked(TrafficSide side)
        {
            LaneDirection first = side == TrafficSide.Right ? LaneDirection.Backward : LaneDirection.Forward;
            LaneDirection last = side == TrafficSide.Right ? LaneDirection.Forward : LaneDirection.Backward;
            return new CrossSection("test.parked", "Parked", RoadClass.Collector, 50f / 3.6f, new[]
            {
                new LaneSpec(LaneType.Sidewalk, LaneDirection.Both, 2f), new LaneSpec(LaneType.Parking, first, 2.2f), new LaneSpec(LaneType.Driving, first, 3.2f),
                new LaneSpec(LaneType.LightRail, first, 3.2f, Surface.Asphalt), new LaneSpec(LaneType.LightRail, last, 3.2f, Surface.Asphalt),
                new LaneSpec(LaneType.Driving, last, 3.2f), new LaneSpec(LaneType.Parking, last, 2.2f), new LaneSpec(LaneType.Sidewalk, LaneDirection.Both, 2f),
            });
        }

        [Test]
        public void NobodyParksAlongACapeNorWhereTheTrafficHasLeftTheKerb([Values(TrafficSide.Right, TrafficSide.Left)] TrafficSide side, [Values(false, true)] bool right)
        {
            CrossSection section = Parked(side);
            Assert.That(TramStops.Layout(section, side, side, right ? 7f : -7f, out TramStopLayout layout), Is.True);
            Assert.That(layout.Form, Is.EqualTo(TramStopForm.Cape));
            // Off the middle of the street, so that a lane taken the wrong way round shows.
            var street = StreetOf(section, side, side, 300f, false, (110f, right ? 7f : -7f));
            Lane kerb = LaneOf(street, right ? 6 : 1), far = LaneOf(street, right ? 1 : 6);
            Assert.That(far.NoParking == null || far.NoParking.Count == 0, Is.True, "the other side parks on");
            OpenSquare.Core.Transport.KerbStretch closed = kerb.NoParking.Single();
            float a = kerb.Path.PointAt(closed.From).x, b = kerb.Path.PointAt(closed.To).x;
            Assert.That(math.min(a, b), Is.InRange(110f - 17f - 45f, 110f - 17f), "from the taper");
            Assert.That(math.max(a, b), Is.InRange(110f + 17f, 110f + 17f + 45f));
            Assert.That(OpenSquare.Core.Transport.KerbBays.Plan(kerb.Kerb, kerb.Length, kerb.NoParking), Is.Not.Empty, "and parks on elsewhere");
        }

        [Test]
        public void APlatformIsAsLongAsTheLongestTramWithinReason()
        {
            Assert.That(TramStops.PlatformLength(0f, 200f), Is.EqualTo(30f), "no line yet: as long as the model");
            Assert.That(TramStops.PlatformLength(8.4f, 200f), Is.EqualTo(30f));
            Assert.That(TramStops.PlatformLength(30f, 200f), Is.EqualTo(30f));
            Assert.That(TramStops.PlatformLength(43.5f, 200f), Is.EqualTo(45f));
            Assert.That(TramStops.PlatformLength(120f, 200f), Is.EqualTo(80f));
            Assert.That(TramStops.PlatformLength(60f, 40f), Is.EqualTo(50f), "what its street leaves");
            Assert.That(TramStops.PlatformLength(60f, 10f), Is.EqualTo(30f));

            CrossSection section = RoadPresets.Get(RoadPresets.TramAvenue);
            Bezier3 line = Bezier3.Line(float3.zero, new float3(300f, 0f, 0f));
            TramStopShape Of(float platform) => TramStopShape.Of(section, line, 0f, 1f,
                new List<StopOnStreet> { new StopOnStreet { Id = 1, T = 0.5f, Across = 0.5f, Length = platform } }, TrafficSide.Right, TrafficSide.Right);
            TramStopShape model = Of(0f), longer = Of(60f);
            Assert.That(model.Stamp, Is.EqualTo(Of(30f).Stamp));
            Assert.That(longer.Stamp, Is.Not.EqualTo(model.Stamp), "drawn again");
            int track = Strips(section, LaneType.LightRail)[1];
            Assert.That(longer.PathShift(track, 150f + 31f), Is.EqualTo(longer.PathShift(track, 150f)).Within(1e-3f), "clear of the platform to its end");
            Assert.That(model.PathShift(track, 150f + 31f), Is.LessThan(model.PathShift(track, 150f) - 0.01f));
        }
    }
}
