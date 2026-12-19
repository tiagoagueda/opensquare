using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The forms of a tram stop and their layout across the street (#1262,
    /// <see cref="TramStops.Layout"/>): kerbside stops, boarding capes, side
    /// islands that narrow or take a lane, central platforms. Unity-free.
    /// </summary>
    public class TramStopLayoutTests
    {
        const LaneType W = LaneType.Sidewalk, D = LaneType.Driving, R = LaneType.LightRail, B = LaneType.Buffer, M = LaneType.Median, P = LaneType.Planting;

        // core.tram-street: pavement 3, lane 3.25, two 3.2 m tracks, lane 3.25, pavement 3 (18.9 m).
        static readonly LaneType[] Street = { W, D, R, R, D, W };
        static readonly float[] StreetWidths = { 3f, 3.25f, 3.2f, 3.2f, 3.25f, 3f };

        // core.tram-avenue: two lanes each way, 0.6 m buffers, the two tracks side by side in the middle (26.6 m).
        static readonly LaneType[] Avenue = { W, D, D, B, R, R, B, D, D, W };
        static readonly float[] AvenueWidths = { 3f, 3.25f, 3.25f, 0.6f, 3.2f, 3.2f, 0.6f, 3.25f, 3.25f, 3f };

        static TramStopLayout At(LaneType[] types, float[] widths, float offset)
        {
            Assert.That(TramStops.Layout(types, widths, offset, out TramStopLayout layout), Is.True);
            return layout;
        }

        /// <summary>Every form's own place reads back as that form, so a placed stop keeps it without anything saved.</summary>
        static void ReadsBack(LaneType[] types, float[] widths, TramStopLayout layout)
        {
            TramStopLayout again = At(types, widths, layout.Offset);
            Assert.That(again.Form, Is.EqualTo(layout.Form), $"read back at {layout.Offset}");
            Assert.That(again.Offset, Is.EqualTo(layout.Offset).Within(1e-4f));
        }

        [Test]
        public void OnThePavementOfATramStreetTheStopIsKerbsideAndItsLaneWaits()
        {
            TramStopLayout kerb = At(Street, StreetWidths, 10f);
            Assert.That(kerb.Form, Is.EqualTo(TramStopForm.Kerbside));
            Assert.That(kerb.Held, Is.EqualTo(new[] { 4 }), "the lane people cross to the tram");
            Assert.That(kerb.Facing, Is.EqualTo(-1f));
            Assert.That(TramStops.BusesCall(kerb.Form), Is.True, "buses call at the kerb too");
            Assert.That(TramStops.TrafficWaits(kerb.Form), Is.True);

            TramStopLayout left = At(Street, StreetWidths, -9.6f);
            Assert.That(left.Form, Is.EqualTo(TramStopForm.Kerbside));
            Assert.That(left.Held, Is.EqualTo(new[] { 1 }));
            Assert.That(left.Facing, Is.EqualTo(1f));
        }

        [Test]
        public void ANarrowTramStreetHasNoRoomForAnIslandOrSpreadTracks()
        {
            // An island beside the track would leave 0.75 m of lane: the pavement comes out to the track instead.
            TramStopLayout cape = At(Street, StreetWidths, 4f);
            Assert.That(cape.Form, Is.EqualTo(TramStopForm.Cape));
            Assert.That(cape.Offset, Is.EqualTo((3.2f + 6.45f) * 0.5f).Within(1e-4f), "the middle of the cape");
            Assert.That(cape.Near, Is.EqualTo(3.2f).Within(1e-4f));
            Assert.That(cape.Far, Is.EqualTo(6.45f).Within(1e-4f));
            Assert.That(cape.Held, Is.EqualTo(new[] { 4 }), "the lane the cape takes waits behind the tram");
            Assert.That(TramStops.BusesCall(cape.Form), Is.False);
            ReadsBack(Street, StreetWidths, cape);

            // Between the tracks: spreading them 1.5 m each would close the lanes, so a cape on the cursor's side.
            TramStopLayout between = At(Street, StreetWidths, -0.5f);
            Assert.That(between.Form, Is.EqualTo(TramStopForm.Cape));
            Assert.That(between.Offset, Is.LessThan(0f));
        }

        [Test]
        public void TheTramAvenueTakesACentralPlatformWithItsTracksSpread()
        {
            TramStopLayout central = At(Avenue, AvenueWidths, 0.5f);
            Assert.That(central.Form, Is.EqualTo(TramStopForm.CentralPlatform));
            Assert.That(central.Offset, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(central.TrackShift, Is.EqualTo(1.5f).Within(1e-4f));
            Assert.That(central.Far - central.Near, Is.EqualTo(TramStops.CentralPlatformMetres).Within(1e-4f));
            Assert.That(central.Facing, Is.EqualTo(1f), "towards the cursor's track");
            // Each side: the buffer taken, then 0.9 m from the two lanes, neither below 2.75 m.
            var right = central.Narrowed.Where(n => n.strip > 5).OrderBy(n => n.strip).ToArray();
            Assert.That(right.Select(n => n.strip), Is.EqualTo(new[] { 6, 7, 8 }));
            Assert.That(right[0].width, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(right[1].width, Is.EqualTo(2.75f).Within(1e-4f));
            Assert.That(right[2].width, Is.EqualTo(2.85f).Within(1e-4f));
            Assert.That(central.Narrowed.Count(n => n.strip < 4), Is.EqualTo(3), "the same on the other side");
            Assert.That(central.Held, Is.Empty, "nobody crosses traffic to a central platform");
            Assert.That(TramStops.BusesCall(central.Form), Is.False);
            ReadsBack(Avenue, AvenueWidths, central);
        }

        [Test]
        public void OnTheAvenueASideIslandTakesTheInnerLaneAndACapeTakesBoth()
        {
            TramStopLayout island = At(Avenue, AvenueWidths, 4.5f);
            Assert.That(island.Form, Is.EqualTo(TramStopForm.SideIsland));
            Assert.That(island.Offset, Is.EqualTo(3.2f + TramStops.IslandWidthMetres * 0.5f).Within(1e-4f));
            Assert.That(island.Facing, Is.EqualTo(-1f), "facing its track");
            Assert.That(island.Narrowed, Is.EqualTo(new[] { (6, 0f), (7, 0f) }), "the buffer and the inner lane taken; the outer lane stays");
            Assert.That(island.Held, Is.Empty);
            ReadsBack(Avenue, AvenueWidths, island);

            TramStopLayout cape = At(Avenue, AvenueWidths, -8f);
            Assert.That(cape.Form, Is.EqualTo(TramStopForm.Cape));
            Assert.That(cape.Offset, Is.EqualTo(-(3.2f + 10.3f) * 0.5f).Within(1e-4f));
            Assert.That(cape.Facing, Is.EqualTo(1f));
            Assert.That(cape.Held, Is.EqualTo(new[] { 1, 2 }));
            ReadsBack(Avenue, AvenueWidths, cape);

            TramStopLayout kerb = At(Avenue, AvenueWidths, 14f);
            Assert.That(kerb.Form, Is.EqualTo(TramStopForm.Kerbside));
            Assert.That(kerb.Held, Is.EqualTo(new[] { 7, 8 }), "both lanes between the pavement and the track wait");
        }

        [Test]
        public void AWideMedianIsTheCentralPlatformAsItIs()
        {
            var types = new[] { W, D, R, M, R, D, W };
            var widths = new[] { 3f, 3.25f, 3f, 3f, 3f, 3.25f, 3f };
            TramStopLayout central = At(types, widths, -1f);
            Assert.That(central.Form, Is.EqualTo(TramStopForm.CentralPlatform));
            Assert.That(central.Offset, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(central.TrackShift, Is.EqualTo(0f));
            Assert.That(central.Narrowed, Is.Empty);
            Assert.That(central.Facing, Is.EqualTo(-1f));
        }

        [Test]
        public void TrackOfItsOwnStopsAtThePavementAndAStreetWithoutTrackHasNoForm()
        {
            var grass = new[] { P, R, R, P };
            var grassWidths = new[] { 0.8f, 3.2f, 3.2f, 0.8f };
            TramStopLayout beside = At(grass, grassWidths, 4.5f);
            Assert.That(beside.Form, Is.EqualTo(TramStopForm.Pavement), "nothing drives between the platform and the track");
            Assert.That(beside.Held, Is.Empty);

            Assert.That(TramStops.Layout(new[] { W, D, D, W }, new[] { 3f, 3.5f, 3.5f, 3f }, 7f, out TramStopLayout none), Is.False);
            Assert.That(none.Form, Is.EqualTo(TramStopForm.Pavement));
            Assert.That(TramStops.BusesCall(TramStopForm.Pavement), Is.True);
            Assert.That(TramStops.TrafficWaits(TramStopForm.SideIsland), Is.False);
        }
    }
}
