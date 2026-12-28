using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Surfaces;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The heights a road's surfaces lie at over its line, and the traffic drawn on them (#1746): wheels on the
    /// carriageway, feet on the pavement, down the dropped kerb and over the road on a crossing, and on a stop's raised
    /// kerb. One rule for the road mesh and the traffic. Unity-free.
    /// </summary>
    public class RoadSurfaceLevelsTests
    {
        const float Road = RoadSurfaceLevels.Carriageway, Pavement = RoadSurfaceLevels.Pavement;

        [Test]
        public void ThePavementStandsAKerbOverTheCarriagewayAndEveryoneAgreesOnBoth()
        {
            Assert.That(Road, Is.GreaterThan(0f));
            Assert.That(Pavement, Is.EqualTo(Road + RoadSurfaceLevels.Kerb).Within(1e-6f));
            Assert.That(RoadSurfaceLevels.Kerb, Is.EqualTo(0.15f).Within(1e-6f));
            // What is laid on roads, what stands at stops and what runs in tubes measure from the same heights.
            Assert.That(SurfaceFrame.RoadLift, Is.EqualTo(Road));
            Assert.That(SurfaceFrame.KerbRise, Is.EqualTo(RoadSurfaceLevels.Kerb));
            Assert.That(StreetStopDrawing.RoadRise, Is.EqualTo(Road));
            Assert.That(StreetStopDrawing.PavementRise, Is.EqualTo(RoadSurfaceLevels.Kerb));
            Assert.That(TubeProfile.RunningLevelOverLine, Is.EqualTo(Road));
        }

        [Test]
        public void PavementsVergesAndMediansAreRaisedAndWhatIsDrivenOnIsNot()
        {
            foreach (LaneType raised in new[] { LaneType.Sidewalk, LaneType.Planting, LaneType.Median, LaneType.Buffer })
            {
                Assert.That(RoadSurfaceLevels.IsRaised(raised, Surface.Asphalt, false), Is.True, raised.ToString());
                Assert.That(RoadSurfaceLevels.IsRaised(raised, Surface.Ballast, false), Is.False, raised + " on ballast lies with the track");
                Assert.That(RoadSurfaceLevels.IsRaised(raised, Surface.Asphalt, true), Is.False, raised + " in a tram corridor lies with the track");
            }

            foreach (LaneType low in new[] { LaneType.Driving, LaneType.Bus, LaneType.Biking, LaneType.Parking, LaneType.Shoulder, LaneType.LightRail, LaneType.Rail })
            {
                Assert.That(RoadSurfaceLevels.IsRaised(low, Surface.Asphalt, false), Is.False, low.ToString());
            }

            Assert.That(RoadSurfaceLevels.Of(true), Is.EqualTo(Pavement));
            Assert.That(RoadSurfaceLevels.Of(false), Is.EqualTo(Road));
        }

        [Test]
        public void PeopleAreDrawnOnThePavementVehiclesOnTheCarriagewayAndOnlyRailVehiclesAtTheLine()
        {
            Assert.That(RoadSurfaceLevels.OfLane(LaneType.Sidewalk, Surface.Asphalt), Is.EqualTo(Pavement));
            Assert.That(RoadSurfaceLevels.OfLane(LaneType.Sidewalk, Surface.Gravel), Is.EqualTo(Pavement), "a gravel path is raised too");
            Assert.That(RoadSurfaceLevels.OfLane(LaneType.Sidewalk, Surface.Ballast), Is.EqualTo(Road));
            foreach (LaneType driven in new[] { LaneType.Driving, LaneType.Bus, LaneType.Biking, LaneType.Parking, LaneType.Shoulder })
            {
                Assert.That(RoadSurfaceLevels.OfLane(driven, Surface.Asphalt), Is.EqualTo(Road), driven.ToString());
            }

            Assert.That(RoadSurfaceLevels.OfLane(LaneType.LightRail, Surface.Setts), Is.EqualTo(Road), "a bus on the track stands on its paving");
            Assert.That(RoadSurfaceLevels.RunsAtTheLine(TravelMode.Tram), "wires and platforms are measured from the track's line");
            Assert.That(RoadSurfaceLevels.RunsAtTheLine(TravelMode.Train));
            foreach (TravelMode lifted in new[] { TravelMode.Car, TravelMode.Bus, TravelMode.Bike, TravelMode.Walk })
            {
                Assert.That(RoadSurfaceLevels.RunsAtTheLine(lifted), Is.False, lifted.ToString());
            }
        }

        [Test]
        public void ACrossingKeepsThePavementToTheKerbComesDownTheRampAndCrossesOnTheRoad()
        {
            // 12 m from the middle of one 3 m pavement to the middle of the other: kerbs at 1.5 m and 10.5 m.
            float At(float along) => RoadSurfaceLevels.OnCrossing(along, 12f, Pavement, 3f, Pavement, 3f);
            Assert.That(RoadSurfaceLevels.CrossingKerb(3f, 12f), Is.EqualTo(1.5f));
            Assert.That(At(0f), Is.EqualTo(Pavement));
            Assert.That(At(1.5f), Is.EqualTo(Pavement), "on the pavement as far as the kerb");
            Assert.That(At(1.5f + RoadSurfaceLevels.KerbRampMetres * 0.5f), Is.EqualTo((Pavement + Road) * 0.5f).Within(1e-4f), "half way down the ramp");
            Assert.That(At(1.5f + RoadSurfaceLevels.KerbRampMetres), Is.EqualTo(Road).Within(1e-5f));
            Assert.That(At(6f), Is.EqualTo(Road), "on the carriageway");
            Assert.That(At(10.5f - RoadSurfaceLevels.KerbRampMetres * 0.5f), Is.EqualTo((Pavement + Road) * 0.5f).Within(1e-4f));
            Assert.That(At(10.5f), Is.EqualTo(Pavement));
            Assert.That(At(12f), Is.EqualTo(Pavement));

            // A wide pavement's kerb is never further in than three tenths of the crossing.
            Assert.That(RoadSurfaceLevels.CrossingKerb(10f, 12f), Is.EqualTo(3.6f).Within(1e-5f));
        }

        [Test]
        public void NobodyStepsThroughTheSurfaceOnAnyCrossing(
            [Values(0.6f, 1.5f, 4f, 9f, 30f)] float length, [Values(0f, 2f, 5f)] float fromWidth, [Values(0f, 3f)] float toWidth)
        {
            // An end with no pavement is a shoulder, level with the road.
            float from = fromWidth > 0f ? Pavement : Road, to = toWidth > 0f ? Pavement : Road;
            float before = RoadSurfaceLevels.OnCrossing(0f, length, from, fromWidth, to, toWidth);
            Assert.That(before, Is.EqualTo(from));
            // The ramps are as long as the dropped kerb's, or half the road between the kerbs where that is less.
            float between = length - RoadSurfaceLevels.CrossingKerb(fromWidth, length) - RoadSurfaceLevels.CrossingKerb(toWidth, length);
            float ramp = math.min(RoadSurfaceLevels.KerbRampMetres, between * 0.5f);
            Assert.That(ramp, Is.GreaterThan(0f));
            const int steps = 400;
            for (int i = 1; i <= steps; i++)
            {
                float along = length * i / steps;
                float level = RoadSurfaceLevels.OnCrossing(along, length, from, fromWidth, to, toWidth);
                Assert.That(level, Is.InRange(Road - 1e-5f, Pavement + 1e-5f), "at " + along);
                // Never steeper than the ramp: no step up or down a kerb.
                Assert.That(math.abs(level - before), Is.LessThanOrEqualTo(length / steps * RoadSurfaceLevels.Kerb / ramp * 1.01f + 1e-4f), "a step at " + along);
                before = level;
            }

            Assert.That(before, Is.EqualTo(to));
        }

        // ---- on the network ---------------------------------------------------------------------------------------

        /// <summary>A cross of four 100 m arms around the origin, ends at the compass points.</summary>
        static NetworkInput Cross(string preset, bool modelDecks = false)
        {
            var input = new NetworkInput();
            input.Nodes.Add(new NetworkInput.Node { Position = float3.zero });
            float3[] ends = { new float3(100, 0, 0), new float3(0, 0, 100), new float3(-100, 0, 0), new float3(0, 0, -100) };
            for (int i = 0; i < 4; i++)
            {
                input.Nodes.Add(new NetworkInput.Node { Position = ends[i] });
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = 0, End = i + 1, Curve = Bezier3.Line(float3.zero, ends[i]),
                    Section = RoadPresets.Get(preset).Clone(), ModelDeck = modelDecks,
                });
            }

            input.ShapeJunctions();
            return input;
        }

        static TrafficNetwork Traffic(NetworkInput input) => TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;

        [Test]
        public void EveryLaneOfAStreetKnowsTheSurfaceItRunsOn()
        {
            TrafficNetwork traffic = Traffic(Cross(RoadPresets.LocalStreet));
            Assert.That(traffic.Lanes.Count(l => l.Kind == LaneKind.Sidewalk), Is.GreaterThan(0));
            Assert.That(traffic.Lanes.Count(l => l.Kind == LaneKind.Driving), Is.GreaterThan(0));
            foreach (Lane lane in traffic.Lanes)
            {
                float expected = lane.Kind == LaneKind.Sidewalk ? Pavement : Road;
                Assert.That(lane.SurfaceOverLine, Is.EqualTo(expected), lane.Kind.ToString());
                Assert.That(traffic.SurfaceOverLine(lane.Id, lane.Path.PointAt(lane.Length * 0.5f)), Is.EqualTo(expected));
            }
        }

        [Test]
        public void TurnsAreDrivenOnTheRoadCornersWalkedOnThePavementAndCrossingsComeDownToTheRoad()
        {
            TrafficNetwork traffic = Traffic(Cross(RoadPresets.LocalStreet));
            int crossings = 0, corners = 0, driven = 0;
            foreach (Turn turn in traffic.Turns)
            {
                int traversable = traffic.TurnTraversable(turn.Id);
                Polyline path = turn.Path;
                float At(float share) => traffic.SurfaceOverLine(traversable, path.PointAt(path.Length * share));
                switch (turn.Kind)
                {
                    case TurnKind.Crosswalk:
                        crossings++;
                        Assert.That(At(0f), Is.EqualTo(Pavement), "it starts on the pavement");
                        Assert.That(At(1f), Is.EqualTo(Pavement), "and ends on the other");
                        Assert.That(At(0.5f), Is.EqualTo(Road), "over the carriageway between");
                        for (int i = 0; i <= 50; i++) Assert.That(At(i / 50f), Is.InRange(Road, Pavement));
                        break;
                    case TurnKind.SidewalkCorner:
                        corners++;
                        for (int i = 0; i <= 10; i++) Assert.That(At(i / 10f), Is.EqualTo(Pavement));
                        break;
                    default:
                        driven++;
                        for (int i = 0; i <= 10; i++) Assert.That(At(i / 10f), Is.EqualTo(Road));
                        break;
                }
            }

            Assert.That(crossings, Is.EqualTo(4));
            Assert.That(corners, Is.GreaterThan(0));
            Assert.That(driven, Is.GreaterThan(0));
            Assert.That(traffic.SurfaceOverLine(-1, float3.zero), Is.Zero);
            Assert.That(traffic.SurfaceOverLine(traffic.TraversableCount, float3.zero), Is.Zero);
        }

        [Test]
        public void AStreetsTramTrackIsPavingLikeTheLanesBesideIt()
        {
            TrafficNetwork traffic = Traffic(Cross(RoadPresets.TramStreet));
            Assert.That(traffic.Lanes.Count(l => l.Kind == LaneKind.Tram), Is.GreaterThan(0));
            foreach (Lane lane in traffic.Lanes)
            {
                float expected = lane.Kind == LaneKind.Sidewalk ? Pavement : Road;
                Assert.That(lane.SurfaceOverLine, Is.EqualTo(expected), lane.Kind.ToString());
            }
        }

        [Test]
        public void ALandmarksDeckIsItsModelsSurfaceAndAPlazasWalkwayLiesOnTheGround()
        {
            foreach (Lane lane in Traffic(Cross(RoadPresets.LocalStreet, modelDecks: true)).Lanes)
            {
                Assert.That(lane.SurfaceOverLine, Is.Zero, "the game draws no road there: " + lane.Kind);
            }

            var input = new NetworkInput();
            foreach (float z in new[] { 0f, 60f })
            {
                int at = input.Nodes.Count;
                input.Nodes.Add(new NetworkInput.Node { Position = new float3(0, 0, z) });
                input.Nodes.Add(new NetworkInput.Node { Position = new float3(100, 0, z) });
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(input.Segments.Count + 1), Start = at, End = at + 1,
                    Curve = Bezier3.Line(new float3(0, 0, z), new float3(100, 0, z)), Section = RoadPresets.Get(RoadPresets.LocalStreet).Clone(),
                });
            }

            input.ShapeJunctions();
            float2[] corners = { new float2(-20, 8), new float2(10, 8), new float2(10, 52), new float2(-20, 52) };
            var plaza = new SurfaceItem { Id = 3, Kind = SurfaceKind.Plaza, Material = SurfaceMaterials.Setts, Points = corners, World = corners };
            TrafficNetwork traffic = TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input), plazas: new[] { plaza }).Network;
            List<Lane> across = traffic.Lanes.Where(PlazaLinks.IsPlaza).ToList();
            Assert.That(across, Is.Not.Empty);
            foreach (Lane lane in across) Assert.That(lane.SurfaceOverLine, Is.Zero);
        }

        // ---- raised stops -----------------------------------------------------------------------------------------

        static LaneSpec L(LaneType type, LaneDirection way, float width) => new LaneSpec(type, way, width, null);

        /// <summary>Kerbs at ±3.25, pavements 3 m wide beyond them.</summary>
        static CrossSection Street() => new CrossSection("test.levels", "Levels", RoadClass.Collector, 50f / 3.6f, new[]
        {
            L(LaneType.Sidewalk, LaneDirection.Both, 3f), L(LaneType.Driving, LaneDirection.Backward, 3.25f),
            L(LaneType.Driving, LaneDirection.Forward, 3.25f), L(LaneType.Sidewalk, LaneDirection.Both, 3f),
        });

        [Test]
        public void WhoWalksOverAStopsRaisedKerbStandsOnIt([Values(1, -1)] int side)
        {
            // A bus stop's kerb raised to 0.3 m over the road along 1.5 m of the pavement, from 50 m to 80 m, with 2 m ramps.
            var stop = new StreetStopLook
            {
                Layout = StreetStopLayout.Kerbside, Serves = StreetStopServes.Buses, Strip = side > 0 ? 2 : 1, Side = side, Runs = 1,
                From = 50f, To = 80f, PlatformWidth = 2.5f, Height = 0.3f, RampMetres = 2f, KerbWidth = 1.5f, ParkingStrip = -1,
            };
            var raised = new RaisedRoads();
            // The street runs north: right of it is east.
            raised.Add(Bezier3.Line(float3.zero, new float3(0f, 0f, 150f)), Street(), stop, false);
            Assert.That(raised.Count, Is.EqualTo(1), "a stop that raises only its kerb counts too");
            float kerbStrip = side * (3.25f + 0.8f);
            Assert.That(raised.PavingAt(new float3(kerbStrip, 0f, 65f), false), Is.EqualTo(0.3f).Within(0.011f), "on the raised strip");
            Assert.That(raised.PavingAt(new float3(kerbStrip, 0f, 49f), false), Is.InRange(RoadSurfaceLevels.Kerb, 0.3f), "on its ramp");
            Assert.That(raised.PavingAt(new float3(kerbStrip, 0f, 40f), false), Is.Zero, "before it");
            Assert.That(raised.PavingAt(new float3(side * (3.25f + 2.4f), 0f, 65f), false), Is.Zero, "behind it the pavement is as it was");
            Assert.That(raised.PavingAt(new float3(side * 1.6f, 0f, 65f), false), Is.Zero, "nothing on the lane");
            Assert.That(raised.PavingAt(new float3(-kerbStrip, 0f, 65f), false), Is.Zero, "nor across the street");
            Assert.That(raised.PavingAt(new float3(kerbStrip, 0f, 65f), true), Is.Zero, "not for a deck over it");
            Assert.That(raised.PavingAt(new float3(kerbStrip + 500f, 0f, 65f), false), Is.Zero, "nor far away");
            Assert.That(raised.RiseAt(new float3(kerbStrip, 0f, 65f), false), Is.Zero, "no road is raised here");
            Assert.That(raised.RiseAt(new float3(side * 1.6f, 0f, 65f), false), Is.Zero);

            raised.Clear();
            Assert.That(raised.Count, Is.Zero);
            Assert.That(raised.PavingAt(new float3(kerbStrip, 0f, 65f), false), Is.Zero);
        }
    }
}
