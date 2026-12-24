using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What is drawn of a street stop (#1550 the bus stop box, #1561 the raised kerb, ramps, raised road, build-out,
    /// platforms and stop signal, #1569 the box on a tram track buses call at): its extents, heights and sides against
    /// the plan it was built from. Unity-free.
    /// </summary>
    public class StreetStopDrawingTests
    {
        static LaneSpec L(LaneType type, LaneDirection way, float width, Surface? surface = null) => new LaneSpec(type, way, width, surface);

        const LaneDirection F = LaneDirection.Forward, B = LaneDirection.Backward, Both = LaneDirection.Both;

        static CrossSection Section(params LaneSpec[] lanes) => new CrossSection("test.drawn", "Drawn", RoadClass.Collector, 50f / 3.6f, lanes);

        static CrossSection Street(Surface? surface = null) => Section(L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.25f, surface), L(LaneType.Driving, F, 3.25f, surface), L(LaneType.Sidewalk, Both, 3f));

        static CrossSection Parked() => Section(L(LaneType.Sidewalk, Both, 2.5f), L(LaneType.Parking, B, 2.2f), L(LaneType.Driving, B, 3.25f), L(LaneType.Driving, F, 3.25f),
            L(LaneType.Parking, F, 2.2f), L(LaneType.Sidewalk, Both, 2.5f));

        /// <summary>Kerbs at ±6.45, tracks 0 to ±3.2, a lane each way beside them.</summary>
        static CrossSection TramStreet(Surface track = Surface.Setts) => Section(L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.25f), L(LaneType.LightRail, B, 3.2f, track),
            L(LaneType.LightRail, F, 3.2f, track), L(LaneType.Driving, F, 3.25f), L(LaneType.Sidewalk, Both, 3f));

        const float Ramp = 2f, KerbWidth = 1.5f;

        static StreetStopLook Look(StreetStopLayout layout, StreetStopServes serves, int strip, int side, float height, float across = 0f, float width = 2.5f, int runs = 1) => new StreetStopLook
        {
            Layout = layout, Serves = serves, Strip = strip, Side = side, Runs = runs, From = 50f, To = 80f, Across = across, PlatformWidth = width,
            Height = height, RampMetres = height > 0f ? Ramp : 0f, KerbWidth = KerbWidth, ParkingStrip = -1,
        };

        static List<StopBlock> Blocks(CrossSection section, StreetStopLook stop)
        {
            var list = new List<StopBlock>();
            StreetStopDrawing.Blocks(section, stop, list);
            foreach (StopBlock b in list)
            {
                Assert.That(b.To, Is.GreaterThan(b.From));
                Assert.That(b.Right, Is.GreaterThan(b.Left));
                Assert.That(Math.Min(b.TopFrom, b.TopTo), Is.GreaterThanOrEqualTo(b.Bottom), "no block upside down");
            }

            // No two tops fight for the same place: where blocks overlap, one is clearly over the other.
            for (int i = 0; i < list.Count; i++)
            for (int j = 0; j < i; j++)
            {
                StopBlock a = list[i], b = list[j];
                float from = Math.Max(a.From, b.From), to = Math.Min(a.To, b.To);
                if (to - from < 1e-3f || Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left) < 1e-3f) continue;
                Assert.That(Math.Abs(a.TopAt((from + to) * 0.5f) - b.TopAt((from + to) * 0.5f)), Is.GreaterThan(0.005f), a.Paving + " in " + b.Paving);
            }

            return list;
        }

        static List<StopPaint> Paint(CrossSection section, StreetStopLook stop)
        {
            var list = new List<StopPaint>();
            StreetStopDrawing.Paint(section, stop, list);
            return list;
        }

        static float TopAt(List<StopBlock> blocks, float along, float across)
        {
            float top = 0f;
            foreach (StopBlock b in blocks)
            {
                if (along >= b.From && along <= b.To && across >= b.Left && across <= b.Right) top = Math.Max(top, b.TopAt(along));
            }

            return top;
        }

        // ---- #1550 -----------------------------------------------------------------------------------------------

        [Test]
        public void ABusStopsBoxIsPaintedOnItsLaneAsPriced([Values(1, -1)] int side)
        {
            CrossSection street = Street();
            int strip = side > 0 ? 2 : 1;
            List<StopPaint> paint = Paint(street, Look(StreetStopLayout.Kerbside, StreetStopServes.Buses, strip, side, 0f, runs: side));
            float2 lane = street.LaneEdges(strip);
            int bars = 0;
            float dashes = 0f;
            foreach (StopPaint p in paint)
            {
                Assert.That(p.Left, Is.GreaterThanOrEqualTo(lane.x - 1e-3f), "inside its lane");
                Assert.That(p.Right, Is.LessThanOrEqualTo(lane.y + 1e-3f));
                Assert.That(p.From, Is.GreaterThanOrEqualTo(50f - 1e-3f), "along the boarding only");
                Assert.That(p.To, Is.LessThanOrEqualTo(80f + 1e-3f));
                if (p.Right - p.Left > 2f)
                {
                    bars++;
                    Assert.That(p.To - p.From, Is.EqualTo(StreetStopDrawing.BarWidth).Within(1e-3f));
                }
                else
                {
                    dashes += p.To - p.From;
                    Assert.That((p.Left + p.Right) * 0.5f * side, Is.LessThan(0.3f), "along the traffic side, not the kerb");
                }
            }

            Assert.That(bars, Is.EqualTo(2), "a bar at each end");
            Assert.That(dashes, Is.InRange(12f, 18f), "half of 30 m dashed");
        }

        [Test]
        public void NoBoxWherePaintDoesNotHoldNorForTramsAlone()
        {
            Assert.That(Paint(Street(Surface.Gravel), Look(StreetStopLayout.Kerbside, StreetStopServes.Buses, 2, 1, 0f)), Is.Empty);
            Assert.That(Paint(TramStreet(), Look(StreetStopLayout.Cape, StreetStopServes.Trams, 3, 1, 0.3f, 4.8f)), Is.Empty);
        }

        // ---- #1569 -----------------------------------------------------------------------------------------------

        const StreetStopServes Shared = StreetStopServes.Trams | StreetStopServes.Buses;

        [Test]
        public void WhereBusesCallOnATramTrackItsBoxLiesBetweenTheRails([Values(1, -1)] int runs)
        {
            CrossSection street = TramStreet();
            int strip = runs > 0 ? 3 : 2;
            float2 track = street.LaneEdges(strip);
            float middle = (track.x + track.y) * 0.5f;
            List<StopPaint> paint = Paint(street, Look(StreetStopLayout.Cape, Shared, strip, runs, 0.3f, runs * 4.8f, runs: runs));
            Assert.That(paint, Is.Not.Empty);
            bool left = false, right = false;
            foreach (StopPaint p in paint)
            {
                Assert.That(p.Left, Is.GreaterThanOrEqualTo(track.x));
                Assert.That(p.Right, Is.LessThanOrEqualTo(track.y));
                foreach (float rail in new[] { middle - 0.7175f, middle + 0.7175f })
                {
                    Assert.That(p.Right < rail - 0.05f || p.Left > rail + 0.05f, Is.True, "never on a rail");
                }

                left |= p.Right < middle - 1f;
                right |= p.Left > middle + 1f;
            }

            Assert.That(left && right, Is.True, "dashed along both sides");
        }

        [Test]
        public void TheWordIsReadByTheDriverComingUpToIt([Values(1, -1)] int runs)
        {
            CrossSection street = TramStreet();
            int strip = runs > 0 ? 3 : 2;
            float2 track = street.LaneEdges(strip);
            float middle = (track.x + track.y) * 0.5f;
            // Into the driver's view: x to their right, y ahead of them.
            var word = new List<(float x0, float x1, float y0, float y1)>();
            foreach (StopPaint p in Paint(street, Look(StreetStopLayout.Cape, Shared, strip, runs, 0.3f, runs * 4.8f, runs: runs)))
            {
                if (Math.Abs((p.Left + p.Right) * 0.5f - middle) > 0.65f || p.From < 60f || p.To > 70f) continue;
                float xa = (p.Left - middle) * runs, xb = (p.Right - middle) * runs, ya = (p.From - 65f) * runs, yb = (p.To - 65f) * runs;
                word.Add((Math.Min(xa, xb), Math.Max(xa, xb), Math.Min(ya, yb), Math.Max(ya, yb)));
            }

            Assert.That(word.Count, Is.EqualTo(14), "the strokes of B, U and S");
            bool Painted(float x, float y)
            {
                foreach ((float x0, float x1, float y0, float y1) in word) if (x > x0 && x < x1 && y > y0 && y < y1) return true;
                return false;
            }

            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var w in word) { lo = Math.Min(lo, w.x0); hi = Math.Max(hi, w.x1); }
            float letter = (hi - lo) / 3.5f, len = StreetStopDrawing.WordLength;
            float X(int k, float x) => lo + (k * 1.25f + x) * letter;
            float Y(float y) => (y - 0.5f) * len;
            Assert.That(Painted(X(0, 0.1f), Y(0.3f)) && Painted(X(0, 0.1f), Y(0.7f)), Is.True, "the B's stem is on the left");
            Assert.That(Painted(X(1, 0.5f), Y(0.08f)), Is.True, "the U is closed at the bottom");
            Assert.That(Painted(X(1, 0.5f), Y(0.92f)), Is.False, "and open at the top");
            Assert.That(Painted(X(2, 0.1f), Y(0.7f)) && !Painted(X(2, 0.1f), Y(0.3f)), Is.True, "the S opens right above and left below");
            Assert.That(Painted(X(2, 0.88f), Y(0.3f)) && !Painted(X(2, 0.88f), Y(0.7f)), Is.True);
        }

        [Test]
        public void NothingIsPaintedOnGrassTrack()
        {
            Assert.That(Paint(TramStreet(Surface.Grass), Look(StreetStopLayout.Cape, Shared, 3, 1, 0.3f, 4.8f)), Is.Empty);
        }

        // ---- #1561 -----------------------------------------------------------------------------------------------

        [Test]
        public void ARaisedKerbStandsAtItsHeightWithARampBeyondEachEnd([Values(1, -1)] int side)
        {
            CrossSection street = Street();
            List<StopBlock> blocks = Blocks(street, Look(StreetStopLayout.Kerbside, StreetStopServes.Buses, side > 0 ? 2 : 1, side, 0.18f));
            float at = side * (3.25f + 0.4f);
            Assert.That(TopAt(blocks, 65f, at), Is.EqualTo(0.18f).Within(1e-3f));
            Assert.That(TopAt(blocks, 48.01f, at), Is.EqualTo(StreetStopDrawing.PavementRise).Within(0.02f), "the ramp comes down to the pavement");
            Assert.That(TopAt(blocks, 81.99f, at), Is.EqualTo(StreetStopDrawing.PavementRise).Within(0.02f));
            Assert.That(TopAt(blocks, 47f, at), Is.Zero);
            Assert.That(TopAt(blocks, 65f, side * 3.2f), Is.Zero, "nothing on the lane");
            Assert.That(TopAt(blocks, 65f, side * (3.25f + KerbWidth + 0.1f)), Is.Zero, "only the strip along the kerb");
        }

        [Test]
        public void APlainKerbIsDrawnAsTheStreetIs()
        {
            Assert.That(Blocks(Street(), Look(StreetStopLayout.Kerbside, StreetStopServes.Buses, 2, 1, 0f)), Is.Empty);
        }

        [Test]
        public void TheBuildOutFillsTheParkingLane([Values(1, -1)] int side)
        {
            StreetStopLook stop = Look(StreetStopLayout.Kerbside, StreetStopServes.Buses, side > 0 ? 3 : 2, side, 0.18f);
            stop.ParkingStrip = side > 0 ? 4 : 1;
            List<StopBlock> blocks = Blocks(Parked(), stop);
            Assert.That(TopAt(blocks, 65f, side * 3.6f), Is.EqualTo(0.18f).Within(1e-3f), "raised at the lane's edge");
            Assert.That(TopAt(blocks, 65f, side * 5.4f), Is.EqualTo(StreetStopDrawing.PavementRise).Within(1e-3f), "pavement out to the old kerb");
            Assert.That(TopAt(blocks, 65f, side * 5.5f), Is.Zero);
            Assert.That(TopAt(blocks, 65f, side * 3.2f), Is.Zero, "the lane is left free");
        }

        [Test]
        public void TheRoadIsRaisedFromTheKerbToTheTrackAndWhatDrivesOverItIsLifted([Values(1, -1)] int side)
        {
            CrossSection street = TramStreet();
            StreetStopLook stop = Look(StreetStopLayout.Kerbside, StreetStopServes.Trams, side > 0 ? 3 : 2, side, 0.25f, runs: side);
            stop.RaisedRoadWidth = 3.25f;
            List<StopBlock> blocks = Blocks(street, stop);
            foreach (float along in new[] { 48.5f, 49.5f, 50.5f, 65f, 80.5f, 81.5f })
            {
                float expected = along < 50f ? 0.25f * (along - 48f) / 2f : along > 80f ? 0.25f * (82f - along) / 2f : 0.25f;
                Assert.That(TopAt(blocks, along, side * 4.8f), Is.EqualTo(expected).Within(StreetStopDrawing.Lip + 1e-3f), "at " + along);
                Assert.That(StreetStopDrawing.RoadRiseAt(street, stop, along, side * 4.8f), Is.EqualTo(expected).Within(1e-3f), "driven on at " + along);
            }

            Assert.That(TopAt(blocks, 65f, side * 1.6f), Is.Zero, "the track is not raised");
            Assert.That(StreetStopDrawing.RoadRiseAt(street, stop, 65f, side * 1.6f), Is.Zero);
            Assert.That(StreetStopDrawing.RoadRiseAt(street, stop, 65f, -side * 4.8f), Is.Zero, "nor the other side");

            // The same on the map, with a street running north: right of it is east.
            var raised = new RaisedRoads();
            raised.Add(Bezier3.Line(float3.zero, new float3(0f, 0f, 150f)), street, stop, false);
            Assert.That(raised.Count, Is.EqualTo(1));
            Assert.That(raised.RiseAt(new float3(side * 4.8f, 0f, 65f), false), Is.EqualTo(0.25f).Within(1e-3f));
            Assert.That(raised.RiseAt(new float3(side * 4.8f, 0f, 49f), false), Is.EqualTo(0.125f).Within(5e-3f));
            Assert.That(raised.RiseAt(new float3(-side * 4.8f, 0f, 65f), false), Is.Zero);
            Assert.That(raised.RiseAt(new float3(side * 4.8f, 0f, 30f), false), Is.Zero);
            Assert.That(raised.RiseAt(new float3(side * 4.8f, 0f, 65f), true), Is.Zero, "not for a deck over it");
        }

        [Test]
        public void ACapesRampsEndAtThePavementAndAnIslandsAtTheRoad([Values(1, -1)] int side)
        {
            List<StopBlock> cape = Blocks(TramStreet(), Look(StreetStopLayout.Cape, StreetStopServes.Trams, side > 0 ? 3 : 2, side, 0.3f, side * 4.8f, 3.2f));
            Assert.That(TopAt(cape, 65f, side * 4.8f), Is.EqualTo(0.3f).Within(1e-3f));
            Assert.That(TopAt(cape, 48.001f, side * 4.8f), Is.EqualTo(StreetStopDrawing.PavementRise).Within(0.02f));
            Assert.That(TopAt(cape, 65f, side * 3.1f), Is.Zero, "clear of the track");
            List<StopBlock> island = Blocks(TramStreet(), Look(StreetStopLayout.Island, StreetStopServes.Trams, side > 0 ? 3 : 2, side, 0.3f, side * 4.8f, 3f));
            Assert.That(TopAt(island, 65f, side * 4.8f), Is.EqualTo(0.3f).Within(1e-3f));
            Assert.That(TopAt(island, 48.001f, side * 4.8f), Is.EqualTo(StreetStopDrawing.Lip).Within(2e-3f));
            Assert.That(TopAt(island, 65f, side * 3.2f), Is.Zero);
            Assert.That(TopAt(island, 65f, side * 6.4f), Is.Zero);
        }

        [Test]
        public void TheModelStandsWithItsTopJustUnderTheDrawnPlatform()
        {
            StreetStopLook stop = Look(StreetStopLayout.Island, StreetStopServes.Trams, 3, 1, 0.35f, 4.8f, 3f);
            float top = StreetStopDrawing.ModelLift(stop, 0.3f) + 0.3f;
            Assert.That(top, Is.LessThan(StreetStopDrawing.RoadRise + 0.35f));
            Assert.That(top, Is.EqualTo(StreetStopDrawing.RoadRise + 0.35f).Within(0.01f));
            stop.Height = 0f;
            Assert.That(StreetStopDrawing.ModelLift(stop, 0.3f), Is.Zero, "as before without a height");
        }

        [Test]
        public void TheStopSignalHangsOverTheHeldLaneBeforeTheRaisedStretch([Values(1, -1)] int side)
        {
            CrossSection street = TramStreet();
            StreetStopLook stop = Look(StreetStopLayout.Kerbside, StreetStopServes.Trams, side > 0 ? 3 : 2, side, 0.25f, runs: side);
            Assert.That(StreetStopDrawing.Signals(street, stop, TrafficSide.Right, TrafficSide.Right), Is.Empty, "none without the signal");
            stop.HoldSignal = true;
            List<StopSignal> signals = StreetStopDrawing.Signals(street, stop, TrafficSide.Right, TrafficSide.Right);
            Assert.That(signals.Count, Is.EqualTo(1));
            Assert.That(signals[0].Runs, Is.EqualTo(side), "driving on the right, the right-hand lane runs with the street");
            Assert.That(signals[0].Along, side > 0 ? Is.LessThan(48f) : Is.GreaterThan(82f), "where that traffic comes up to it");
            Assert.That(signals[0].Heads, Is.EqualTo(new[] { street.LaneOffset(side > 0 ? 4 : 1) }));
            Assert.That(signals[0].Mast * side, Is.GreaterThan(6.45f), "on the pavement");
        }
    }
}
