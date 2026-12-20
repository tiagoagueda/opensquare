using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What a tram's body sweeps on a curve (#1291): no parking in it and a warning of a building in it; the
    /// junction card's turns at a plain street corner (#1292). Free of Unity.
    /// </summary>
    public class TramSweptPathTests
    {
        /// <summary>A narrow street with its parked cars right beside the tram track.</summary>
        static CrossSection Parked => new CrossSection("test.tram-parking", "Tram street with parking", RoadClass.Local, 30f / 3.6f, new[]
        {
            new LaneSpec(LaneType.Sidewalk, LaneDirection.Both, 2f), new LaneSpec(LaneType.Parking, LaneDirection.Backward, 2.2f),
            new LaneSpec(LaneType.LightRail, LaneDirection.Backward, 3f), new LaneSpec(LaneType.LightRail, LaneDirection.Forward, 3f),
            new LaneSpec(LaneType.Parking, LaneDirection.Forward, 2.2f), new LaneSpec(LaneType.Sidewalk, LaneDirection.Both, 2f),
        });

        /// <summary>Streets of a section from a node at the origin, at compass-free angles (degrees from +x to +z).</summary>
        static LaneNetwork Node(CrossSection section, params float[] degrees)
        {
            var input = new NetworkInput();
            input.Nodes.Add(new NetworkInput.Node { Position = float3.zero });
            foreach (float d in degrees)
            {
                float a = math.radians(d);
                input.Nodes.Add(new NetworkInput.Node { Position = new float3(math.cos(a), 0f, math.sin(a)) * 150f });
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)input.Nodes.Count, Start = 0, End = input.Nodes.Count - 1, Section = section,
                    Curve = Bezier3.Line(float3.zero, input.Nodes[input.Nodes.Count - 1].Position),
                });
            }

            input.ShapeJunctions();
            return LaneNetworkBuilder.Build(input);
        }

        // ---------------------------------------------------------------- the swept path

        [Test]
        public void ACarsEndsSwingOutAsFarAsTheCurveSays()
        {
            // A quarter circle of 12 m, with straight track before and after it.
            const float r = 12f, k = 0.5522848f;
            var before = Bezier3.Line(new float3(-30, 0, 0), float3.zero);
            var curve = new Bezier3(float3.zero, new float3(r * k, 0, 0), new float3(r, 0, r - r * k), new float3(r, 0, r));
            var after = Bezier3.Line(new float3(r, 0, r), new float3(r, 0, r + 30));
            List<Rect2> swept = TramSweep.Along(before, curve, after);
            Assert.That(swept, Is.Not.Empty);
            var centre = new float2(0, r);
            float most = 0f;
            foreach (Rect2 car in swept)
            {
                foreach (float x in new[] { -1f, 1f })
                {
                    foreach (float y in new[] { -1f, 1f })
                    {
                        most = math.max(most, math.distance(centre, car.Point(new float2(car.HalfSize.x * x, car.HalfSize.y * y))));
                    }
                }
            }

            float swing = TramCurves.OuterSwing(r, TramSweep.CarLength, TramSweep.Wheelbase, TramSweep.CarWidth);
            Assert.That(swept.Any(c => c.Centre.x < 0f), Is.True, "its front swings before the curve begins");
            Assert.That(most, Is.GreaterThanOrEqualTo(r + TramSweep.CarWidth * 0.5f + swing - 0.05f));
            Assert.That(TramSweep.Along(before), Is.Empty, "none on the straight");
        }

        // ---------------------------------------------------------------- parking

        [Test]
        public void NoCarParksWhereATramSweepsRoundACorner()
        {
            LaneNetwork n = Node(Parked, 180f, 90f);
            Dictionary<int, KerbStretch[]> closed = TramSweep.NoParking(n);
            Assert.That(closed, Is.Not.Null, "a tram's ends swing over the parked cars before and after the corner");
            foreach (KeyValuePair<int, KerbStretch[]> kerb in closed)
            {
                NetLane lane = n.Lanes[kerb.Key];
                Assert.That(lane.Type, Is.EqualTo(LaneType.Parking));
                Assert.That(kerb.Value.Length, Is.EqualTo(1));
                KerbStretch s = kerb.Value[0];
                Assert.That(s.To - s.From, Is.InRange(0.5f, 12f), "a few metres, not the whole kerb");
                Assert.That(lane.ToJunction == 0 ? lane.Length - s.To : s.From, Is.LessThan(0.01f), "at the corner's end of the street");
            }

            // The traffic's parking lanes carry them, and the bays go round them.
            TrafficNetwork traffic = TrafficNetworkAdapter.Build(n).Network;
            Assert.That(traffic.Lanes.Count(l => l.NoParking != null), Is.EqualTo(closed.Count));
            foreach (Lane lane in traffic.Lanes.Where(l => l.NoParking != null))
            {
                foreach (KerbBlock block in KerbBays.Plan(lane.Kerb, lane.Length, lane.NoParking))
                {
                    float end = block.Start + block.Bays * block.BayMetres;
                    Assert.That(lane.NoParking.All(c => end <= c.From + 0.01f || block.Start >= c.To - 0.01f), Is.True, "no bay in the swept path");
                }
            }
        }

        [Test]
        public void ParkingBesideStraightTrackStays()
        {
            Assert.That(TramSweep.NoParking(Node(Parked, 180f, 0f)), Is.Null, "a tram running straight on keeps to its lane");
            Assert.That(TramSweep.NoParking(Node(RoadPresets.Get(RoadPresets.LocalStreetParking), 180f, 90f)), Is.Null, "no tram");
        }

        [Test]
        public void BaysGoRoundAClosedStretch()
        {
            KerbParking kerb = KerbParking.Of(ParkingLayout.Parallel).With(BayUse.Disabled, 2);
            List<KerbBlock> open = KerbBays.Plan(kerb, 100f, null);
            int[] split = kerb.Split(100f);
            Assert.That(open.Select(b => (b.Use, b.Start, b.Bays)), Is.EqualTo(new[]
            {
                (BayUse.Disabled, 0f, split[(int)BayUse.Disabled]), (BayUse.General, kerb.ReservedMetres(split), split[(int)BayUse.General]),
            }), "with nothing closed, as ever");

            List<KerbBlock> closed = KerbBays.Plan(kerb, 100f, new[] { new KerbStretch(0f, 7f), new KerbStretch(40f, 52f) });
            Assert.That(closed.Select(b => b.Use), Is.EqualTo(new[] { BayUse.Disabled, BayUse.General, BayUse.General }));
            Assert.That(closed[0].Start, Is.EqualTo(7f));
            Assert.That(closed[1].Start + closed[1].Bays * closed[1].BayMetres, Is.LessThanOrEqualTo(40.01f));
            Assert.That(closed[2].Start, Is.EqualTo(52f));
            Assert.That(closed[2].Bays, Is.EqualTo(8), "48 m of 5.5 m bays");
            Assert.That(KerbBays.Plan(kerb, 20f, new[] { new KerbStretch(0f, 20f) }), Is.Empty);

            // Charging bays counted as they are laid (#1324), not over the whole kerb.
            KerbParking charging = KerbParking.Of(ParkingLayout.Parallel).With(BayUse.EvCharging, 10);
            int all = KerbBays.CountOf(charging, 60f, null, BayUse.EvCharging);
            Assert.That(all, Is.EqualTo(charging.Split(60f)[(int)BayUse.EvCharging]));
            Assert.That(KerbBays.CountOf(charging, 60f, new[] { new KerbStretch(0f, 20f) }, BayUse.EvCharging), Is.InRange(1, all - 1));
        }

        // ---------------------------------------------------------------- the junction card

        [Test]
        public void ABuildingInTheSweptPathIsWarnedOf()
        {
            LaneNetwork n = Node(RoadPresets.Get(RoadPresets.TramStreet), 180f, 90f);
            NetTurn turn = n.Turns.First(t => t.Junction == 0 && n.Lanes[t.From].Type == LaneType.LightRail && t.Type != TurnType.UTurn);
            float2 middle = turn.Curve.Position(0.5f).xz;
            float2 side = math.normalize(turn.Curve.Right(0.5f).xz);

            BuildingFronts House(float off)
            {
                var fronts = new BuildingFronts();
                // A house 10 m square, its front so far off the track's centre line.
                fronts.Add(new Rect2(middle + side * (off + 5f), -side, new float2(5f, 5f)), 12f);
                return fronts;
            }

            Assert.That(TramJunctionTurns.At(n, 0, House(1.2f)).Any(t => t.FrontInPath), Is.True, "nearer than half a tram");
            Assert.That(TramJunctionTurns.At(n, 0, House(6f)).Any(t => t.FrontInPath), Is.False, "clear of both tracks");
            Assert.That(TramJunctionTurns.At(n, 0).Any(t => t.FrontInPath), Is.False);
        }

        [Test]
        public void APlainStreetCornerListsItsTramTurns()
        {
            CrossSection street = RoadPresets.Get(RoadPresets.TramStreet);
            List<TramJunctionTurn> corner = TramJunctionTurns.At(Node(street, 180f, 90f), 0);
            Assert.That(corner.Count, Is.EqualTo(2), "each way round the corner (#1292)");
            foreach (TramJunctionTurn t in corner)
            {
                Assert.That(t.Joined, Is.True);
                Assert.That(t.Degrees, Is.EqualTo(90f).Within(0.5f));
                Assert.That(t.Radius, Is.InRange(10f, TramCurves.MaxCornerRadius * 1.05f), "the curve the card lists the trams by");
            }

            Assert.That(TramJunctionTurns.At(Node(street, 180f, 0f), 0), Is.Empty, "a joint in a straight street");
            Assert.That(TramJunctionTurns.At(Node(street, 180f, 10f), 0), Is.Empty, "or in one that bends a little");
            Assert.That(TramJunctionTurns.At(Node(RoadPresets.Get(RoadPresets.LocalStreet), 180f, 90f), 0), Is.Empty, "no tram");
            Assert.That(TramJunctionTurns.At(Node(street, 180f), 0), Is.Empty, "a track's end");
        }
    }
}
