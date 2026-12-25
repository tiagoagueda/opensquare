using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Kerbside stops and capes (#1403, T3; C1, C7, C9): raised boarding at a height from the region's street heights, ramps
    /// beyond the boarding length, the clear footway beside a kerbside ramp or the parking lane taken, the priced tram stop
    /// signal, the raised road a kerbside tram stop needs to be step-free, and the distance every stop keeps from a
    /// junction's stop line. Unity-free.
    /// </summary>
    public class StreetStopKerbsideTests
    {
        static LaneSpec L(LaneType type, LaneDirection way, float width, Surface? surface = null) => new LaneSpec(type, way, width, surface);

        const LaneDirection F = LaneDirection.Forward, B = LaneDirection.Backward, Both = LaneDirection.Both;

        /// <summary>A two-way street, one lane each way, pavements <paramref name="pavement"/> m.</summary>
        static CrossSection Street(float pavement = 3f) => new CrossSection("test.street", "Street", RoadClass.Local, 50f / 3.6f, new[]
        {
            L(LaneType.Sidewalk, Both, pavement), L(LaneType.Driving, B, 3.25f), L(LaneType.Driving, F, 3.25f), L(LaneType.Sidewalk, Both, pavement),
        });

        /// <summary>A street with a 2.2 m parking lane at each kerb and 2.5 m pavements.</summary>
        static CrossSection Parked() => new CrossSection("test.parked", "Parked", RoadClass.Local, 50f / 3.6f, new[]
        {
            L(LaneType.Sidewalk, Both, 2.5f), L(LaneType.Parking, B, 2.2f), L(LaneType.Driving, B, 3.25f), L(LaneType.Driving, F, 3.25f),
            L(LaneType.Parking, F, 2.2f), L(LaneType.Sidewalk, Both, 2.5f),
        });

        /// <summary>core.tram-street: pavement 3, lane 3.25, two 3.2 m tracks in paving, lane 3.25, pavement 3.</summary>
        static CrossSection TramStreet() => new CrossSection("test.tram", "Tram street", RoadClass.Collector, 50f / 3.6f, new[]
        {
            L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.25f), L(LaneType.LightRail, B, 3.2f, Surface.Setts),
            L(LaneType.LightRail, F, 3.2f, Surface.Setts), L(LaneType.Driving, F, 3.25f), L(LaneType.Sidewalk, Both, 3f),
        });

        /// <summary>Tram track at each kerb, the lanes between them.</summary>
        static CrossSection TrackAtTheKerb() => new CrossSection("test.kerbtrack", "Track at the kerb", RoadClass.Collector, 50f / 3.6f, new[]
        {
            L(LaneType.Sidewalk, Both, 3f), L(LaneType.LightRail, B, 3.2f, Surface.Setts), L(LaneType.Driving, B, 3.25f),
            L(LaneType.Driving, F, 3.25f), L(LaneType.LightRail, F, 3.2f, Surface.Setts), L(LaneType.Sidewalk, Both, 3f),
        });

        static StreetStopSite Site(CrossSection section, float length = 200f, float clear = 15f, bool startJunction = false, bool endJunction = false) =>
            new StreetStopSite { Section = section, Length = length, StartClear = clear, EndClear = clear, SpeedKmh = 50f, StartJunction = startJunction, EndJunction = endJunction };

        static StreetStopPlan Check(StreetStopSite site, StreetStopRequest request, PlatformRules rules = null) =>
            StreetStopPlan.Check(site, request, rules ?? PlatformRules.Default(), StreetStopCosts.Default(), new PriceFactors());

        static StreetStopRequest Bus(float across, bool stepFree = true, float from = 50f, float to = 90f) =>
            new StreetStopRequest { Serves = StreetStopServes.Buses, From = from, To = to, Across = across, StepFree = stepFree };

        static StreetStopRequest Tram(float across, bool stepFree = true, float from = 50f, float to = 90f) =>
            new StreetStopRequest { Serves = StreetStopServes.Trams, From = from, To = to, Across = across, StepFree = stepFree };

        static StreetStopRequest Height(StreetStopRequest r, int mm)
        {
            r.HeightMm = mm;
            return r;
        }

        static StreetStopRequest Floors(StreetStopRequest r, List<int> floors)
        {
            r.VehicleFloorsMm = floors;
            return r;
        }

        static long Cost(StreetStopPlan plan, string key)
        {
            long total = 0;
            foreach ((string k, long cents) in plan.Costs) if (k == key) total += cents;
            return total;
        }

        static long Price(string key, PartMeasure m) => StreetStopCosts.Default().Part(key).PriceCents(m, new PriceFactors());

        [Test]
        public void AStepFreeBusStopHasARaisedKerbWithARampBeyondEachEnd()
        {
            StreetStopPlan plan = Check(Site(Street()), Bus(7f));
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.StepFree, Is.True);
            Assert.That(plan.HeightMm, Is.EqualTo(180), "the region's first bus height");
            Assert.That(plan.Ramps, Is.EqualTo(2));
            Assert.That(plan.RampMetres, Is.EqualTo(PlatformRules.Default().Ramp.Length(0.18f)).Within(1e-4f));
            Assert.That(plan.RampMetres, Is.EqualTo(2.16f).Within(1e-3f), "1:12 over 180 mm");
            Assert.That(plan.From, Is.EqualTo(50f), "the ramps lie beyond the boarding (C9)");
            Assert.That(plan.To, Is.EqualTo(90f));
            Assert.That(plan.RaisedFrom, Is.EqualTo(50f - plan.RampMetres).Within(1e-4f));
            Assert.That(plan.RaisedTo, Is.EqualTo(90f + plan.RampMetres).Within(1e-4f));
            Assert.That(Cost(plan, StreetStopKeys.BoardingKerb), Is.EqualTo(Price(StreetStopKeys.BoardingKerb, new PartMeasure(40f))));
            Assert.That(Cost(plan, StreetStopKeys.Ramp), Is.EqualTo(2 * Price(StreetStopKeys.Ramp, PartMeasure.One)));
            Assert.That(Cost(plan, StreetStopKeys.TramStopSignal), Is.EqualTo(0L), "no signal for a bus");
            Assert.That(Cost(plan, StreetStopKeys.RaisedRoad), Is.EqualTo(0L));
            Assert.That(plan.HoldSignal, Is.False);
        }

        [Test]
        public void APlainKerbIsCheaperAndNotStepFree()
        {
            StreetStopPlan raised = Check(Site(Street()), Bus(7f));
            StreetStopPlan plain = Check(Site(Street()), Bus(7f, stepFree: false));
            Assert.That(plain.Allowed, Is.True, plain.Reason);
            Assert.That(plain.StepFree, Is.False);
            Assert.That(plain.HeightMm, Is.EqualTo(0));
            Assert.That(plain.Ramps, Is.EqualTo(0));
            Assert.That(plain.Costs.Exists(c => c.key == StreetStopKeys.BoardingKerb || c.key == StreetStopKeys.Ramp), Is.False);
            Assert.That(plain.CostCents, Is.LessThan(raised.CostCents));
        }

        [Test]
        public void TheKerbHeightComesFromTheRegionsStreetHeights()
        {
            Assert.That(Check(Site(Street()), Height(Bus(7f), 160)).HeightMm, Is.EqualTo(160), "one of the region's heights");
            Assert.That(Check(Site(Street()), Height(Bus(7f), 999)).HeightMm, Is.EqualTo(180), "not a height of the region: its first");
            Assert.That(Check(Site(Street()), Floors(Bus(7f), new List<int> { 230, 225, 240 })).HeightMm, Is.EqualTo(220),
                "the height nearest the floors of the buses that call");

            PlatformRules us = PlatformRules.Default();
            us.Kind(PlatformKind.Bus).HeightsMm = new[] { 152 };
            StreetStopPlan plan = Check(Site(Street()), Bus(7f), us);
            Assert.That(plan.HeightMm, Is.EqualTo(152));
            Assert.That(plan.RampMetres, Is.EqualTo(us.Ramp.Length(0.152f)).Within(1e-4f));

            StreetStopPlan tram = Check(Site(TramStreet()), Tram(8f));
            Assert.That(tram.HeightMm, Is.EqualTo(300), "a tram's kerb at the region's first tram height");
            Assert.That(tram.RampMetres, Is.EqualTo(3.6f).Within(1e-3f));
        }

        [Test]
        public void TheRampsTakeStreetBeyondTheBoardingNotTheJunction()
        {
            // Drawn up to the junction's trim: the boarding is drawn back so its ramp fits in the street.
            StreetStopPlan plan = Check(Site(Street()), Bus(7f, from: 0f, to: 40f));
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.From, Is.EqualTo(15f + plan.RampMetres).Within(1e-4f));
            Assert.That(plan.RaisedFrom, Is.EqualTo(15f).Within(1e-4f));

            StreetStopPlan plain = Check(Site(Street()), Bus(7f, stepFree: false, from: 0f, to: 40f));
            Assert.That(plain.From, Is.EqualTo(15f), "a plain kerb has no ramps");
        }

        [Test]
        public void TooNarrowAPavementForTheRampAndAClearFootwayIsRefused()
        {
            // 2.5 m is room to wait (the bus minimum is 2 m) but not for a 1.5 m ramp and the 1.5 m footway beside it.
            StreetStopPlan narrow = Check(Site(Street(2.5f)), Bus(7f));
            Assert.That(narrow.Allowed, Is.False);
            Assert.That(narrow.Reason, Is.EqualTo(StreetStopPlan.NoRoomForRamps));
            Assert.That(narrow.ParkingOffer, Is.False, "no parking lane to take");

            Assert.That(Check(Site(Street(2.5f)), Bus(7f, stepFree: false)).Allowed, Is.True, "a plain kerb fits");
            Assert.That(Check(Site(Street(3f)), Bus(7f)).Allowed, Is.True, "3 m holds both");

            PlatformRules wide = PlatformRules.Default();
            wide.StreetStops.ClearFootway = 2f;
            Assert.That(Check(Site(Street(3f)), Bus(7f), wide).Reason, Is.EqualTo(StreetStopPlan.NoRoomForRamps), "TfL's 2 m footway, from the ruleset");
        }

        [Test]
        public void WithAParkingLaneBesideItTheStopOffersToTakeIt()
        {
            int parking = 4;
            StreetStopPlan offer = Check(Site(Parked()), Bus(7.5f));
            Assert.That(offer.Allowed, Is.False);
            Assert.That(offer.ParkingOffer, Is.True);
            Assert.That(offer.Reason, Is.EqualTo(StreetStopPlan.TakeTheParkingLane));

            StreetStopRequest taking = Bus(7.5f);
            taking.TakeParking = true;
            StreetStopPlan plan = Check(Site(Parked()), taking);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.Strip, Is.EqualTo(3), "the bus still stops in the driving lane");
            Assert.That(plan.ParkingStrip, Is.EqualTo(parking));
            Assert.That(plan.ParkingWidth, Is.EqualTo(2.2f));
            Assert.That(plan.PlatformWidth, Is.EqualTo(4.7f).Within(1e-4f), "the pavement brought out over the parking lane");
            Assert.That(plan.Across, Is.EqualTo(Parked().LaneEdges(parking).x).Within(1e-4f), "boarding at the new kerb");
            float raised = 40f + 2f * plan.RampMetres;
            Assert.That(Cost(plan, StreetStopKeys.RaisedRoad), Is.EqualTo(Price(StreetStopKeys.RaisedRoad, new PartMeasure(area: raised * 2.2f))));
            Assert.That(plan.StepFree, Is.True);

            StreetStopPlan plain = Check(Site(Parked()), Bus(7.5f, stepFree: false));
            Assert.That(plain.Allowed, Is.True, "a plain kerb needs no ramp");
            Assert.That(plain.ParkingStrip, Is.EqualTo(-1));
        }

        [Test]
        public void AKerbsideTramStopHasItsPricedSignalAndIsStepFreeOnlyWithARaisedRoad()
        {
            StreetStopPlan plain = Check(Site(TramStreet()), Tram(8f, stepFree: false));
            Assert.That(plain.Allowed, Is.True, plain.Reason);
            Assert.That(plain.Tram.Form, Is.EqualTo(TramStopForm.Kerbside));
            Assert.That(plain.HoldSignal, Is.True, "C1: a signal holds the lanes between the kerb and the track");
            Assert.That(Cost(plain, StreetStopKeys.TramStopSignal), Is.EqualTo(Price(StreetStopKeys.TramStopSignal, PartMeasure.One)));
            Assert.That(plain.StepFree, Is.False, "people step down to the road to the tram");
            Assert.That(plain.RaisedRoadWidth, Is.EqualTo(0f));

            StreetStopPlan raised = Check(Site(TramStreet()), Tram(8f));
            Assert.That(raised.Allowed, Is.True, raised.Reason);
            Assert.That(raised.StepFree, Is.True);
            Assert.That(raised.HoldSignal, Is.True);
            Assert.That(raised.RaisedRoadWidth, Is.EqualTo(3.25f).Within(1e-4f), "the lane from the kerb to the track");
            float along = raised.Length + 2f * raised.RampMetres;
            Assert.That(Cost(raised, StreetStopKeys.RaisedRoad), Is.EqualTo(Price(StreetStopKeys.RaisedRoad, new PartMeasure(area: along * 3.25f))));
            Assert.That(Cost(raised, StreetStopKeys.TramStopSignal), Is.GreaterThan(0L));
        }

        [Test]
        public void ATramStopAtTheTrackNeedsNoSignalNorRaisedRoad()
        {
            StreetStopPlan plan = Check(Site(TrackAtTheKerb()), Tram(8f));
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.Layout, Is.EqualTo(StreetStopLayout.Kerbside));
            Assert.That(plan.Tram.Form, Is.EqualTo(TramStopForm.Pavement));
            Assert.That(plan.HoldSignal, Is.False);
            Assert.That(plan.RaisedRoadWidth, Is.EqualTo(0f));
            Assert.That(plan.StepFree, Is.True, "the raised kerb is enough");
            Assert.That(Cost(plan, StreetStopKeys.TramStopSignal), Is.EqualTo(0L));
        }

        [Test]
        public void AStepFreeCapeHasRampsButNoKerb()
        {
            StreetStopPlan cape = Check(Site(TramStreet()), Tram(5f));
            Assert.That(cape.Layout, Is.EqualTo(StreetStopLayout.Cape));
            Assert.That(cape.Allowed, Is.True, cape.Reason);
            Assert.That(cape.StepFree, Is.True);
            Assert.That(cape.HoldSignal, Is.False, "traffic waits behind the tram on the track itself");
            Assert.That(Cost(cape, StreetStopKeys.Ramp), Is.EqualTo(2 * Price(StreetStopKeys.Ramp, PartMeasure.One)));
            Assert.That(Cost(cape, StreetStopKeys.BoardingKerb), Is.EqualTo(0L), "its platform is its own part");
            Assert.That(Check(Site(TramStreet()), Tram(5f, stepFree: false)).StepFree, Is.False);
        }

        [Test]
        public void IslandsAndMediansAreLeftToTheirOwnLane()
        {
            var grass = new CrossSection("test.grass", "Grass", RoadClass.Arterial, 50f / 3.6f, new[]
            {
                L(LaneType.Sidewalk, Both, 3f), L(LaneType.Driving, B, 3.5f), L(LaneType.Driving, B, 3.5f), L(LaneType.LightRail, B, 3.2f, Surface.Grass),
                L(LaneType.LightRail, F, 3.2f, Surface.Grass), L(LaneType.Driving, F, 3.5f), L(LaneType.Driving, F, 3.5f), L(LaneType.Sidewalk, Both, 3f),
            });
            StreetStopPlan island = Check(Site(grass), Tram(4.2f));
            Assert.That(island.Layout, Is.EqualTo(StreetStopLayout.Island));
            Assert.That(island.StepFree, Is.False, "T2 (#1402) gives islands their crossing and ramps");
            Assert.That(island.Ramps, Is.EqualTo(0));
        }

        [Test]
        public void EveryStopKeepsOffAJunctionsStopLine()
        {
            float d = PlatformRules.Default().StreetStops.StopLineDistance;
            Assert.That(d, Is.EqualTo(15f), "Tiago, 23 Dec 2026");

            StreetStopPlan bus = Check(Site(Street(), startJunction: true, endJunction: true), Bus(7f, stepFree: false, from: 0f, to: 200f));
            Assert.That(bus.From, Is.EqualTo(15f + d));
            Assert.That(bus.To, Is.EqualTo(200f - 15f - d));

            StreetStopPlan atABend = Check(Site(Street()), Bus(7f, stepFree: false, from: 0f, to: 200f));
            Assert.That(atABend.From, Is.EqualTo(15f), "no junction at the end: only its trim");

            StreetStopPlan tram = Check(Site(TramStreet(), startJunction: true), Tram(5f, from: 0f, to: 60f));
            Assert.That(tram.From, Is.EqualTo(15f + d), "every layout; the ramps lie in the distance, not in the junction");

            PlatformRules near = PlatformRules.Default();
            near.StreetStops.StopLineDistance = 5f;
            Assert.That(Check(Site(Street(), startJunction: true), Bus(7f, stepFree: false, from: 0f, to: 60f), near).From, Is.EqualTo(20f), "a region's own distance");

            StreetStopPlan noRoom = Check(Site(Street(), 60f, 15f, true, true), Bus(7f, stepFree: false, from: 0f, to: 60f));
            Assert.That(noRoom.Reason, Is.EqualTo(StreetStopPlan.NoRoom), "60 m between junctions leaves no stop 15 m off both");
        }

        [Test]
        public void TheNewRulesAreRulesetKeys()
        {
            Assert.That(PlatformRules.SectionField("street_stops", "stop_line_distance"), Is.Not.Null);
            Assert.That(PlatformRules.SectionField("street_stops", "ramp_width"), Is.Not.Null);
            PlatformRules rules = PlatformRules.Default();
            rules.StreetStops.RampWidth = 2f;
            Assert.That(rules.Clone().StreetStops.RampWidth, Is.EqualTo(2f));
        }

        /// <summary>The tram street, 200 m long, with the road raised over strips beyond the forward track (+1) or the backward one (−1), and the traffic's lane for a strip.</summary>
        static Lane OverRaisedRoad(int side, int strip, float speedKmh, out float trim, bool raised = true)
        {
            var input = new NetworkInput();
            input.Nodes.Add(new NetworkInput.Node { Position = new float3(0f, 0f, 0f) });
            input.Nodes.Add(new NetworkInput.Node { Position = new float3(200f, 0f, 0f) });
            input.Segments.Add(new NetworkInput.Segment { Key = 1, Start = 0, End = 1, Curve = Bezier3.Line(input.Nodes[0].Position, input.Nodes[1].Position), Section = TramStreet() });
            input.ShapeJunctions();
            NetworkInput.Segment seg = input.Segments[0];
            trim = seg.StartTrim;
            float span = 200f - seg.StartTrim - seg.EndTrim;
            int track = side > 0 ? 3 : 2;
            if (raised) seg.RaisedRoads = new List<RaisedRoad> { new RaisedRoad(track, side, (60f - trim) / span, (100f - trim) / span, speedKmh / 3.6f) };
            LaneNetwork lanes = LaneNetworkBuilder.Build(input);
            TrafficNetworkAdapter.Result built = TrafficNetworkAdapter.Build(lanes);
            for (int i = 0; i < lanes.Lanes.Length; i++)
            {
                if (lanes.Lanes[i].Index == strip && !lanes.Lanes[i].Pocket) return built.Network.Lanes[built.TrafficLane[i]];
            }

            return null;
        }

        [Test]
        public void TrafficSlowsOverTheRoadRaisedToTheStop()
        {
            Assert.That(PlatformRules.SectionField("street_stops", "raised_road_speed"), Is.Not.Null);
            float slow = PlatformRules.Default().StreetStops.RaisedRoadSpeedKmh;
            Assert.That(slow, Is.EqualTo(30f));

            Lane with = OverRaisedRoad(1, 4, slow, out float trim);
            Assert.That(with.Kind, Is.EqualTo(LaneKind.Driving));
            Assert.That(with.Curves, Is.Not.Null.And.Length.EqualTo(1));
            Assert.That(with.Curves[0].From, Is.EqualTo(60f - trim).Within(0.1f));
            Assert.That(with.Curves[0].To, Is.EqualTo(100f - trim).Within(0.1f), "along the raised stretch only");
            Assert.That(with.Curves[0].Speed, Is.EqualTo(30f / 3.6f).Within(0.01f));

            Lane against = OverRaisedRoad(-1, 1, slow, out _);
            Assert.That(against.Curves, Is.Not.Null.And.Length.EqualTo(1));
            Assert.That(against.Curves[0].From, Is.EqualTo(against.Length - (100f - trim)).Within(0.1f), "a lane against the street starts at its end");
            Assert.That(against.Curves[0].To, Is.EqualTo(against.Length - (60f - trim)).Within(0.1f));

            Assert.That(OverRaisedRoad(1, 1, slow, out _).Curves, Is.Null, "the other side's lane is not raised");
            Assert.That(OverRaisedRoad(1, 3, slow, out _).Curves, Is.EqualTo(OverRaisedRoad(1, 3, slow, out _, raised: false).Curves), "nor is the track: trams keep their speed");
            Assert.That(OverRaisedRoad(1, 4, 60f, out _).Curves, Is.Null, "a slower street is slow enough");
        }

        [Test]
        public void AParkingLaneTakenIsClosedToParkedCarsAlongIt()
        {
            var network = new LaneNetwork
            {
                Lanes = new[]
                {
                    new NetLane { Segment = 0, Index = 1, Type = LaneType.Parking, Direction = B, Length = 100f },
                    new NetLane { Segment = 0, Index = 2, Type = LaneType.Driving, Direction = B, Length = 100f },
                    new NetLane { Segment = 0, Index = 4, Type = LaneType.Parking, Direction = F, Length = 100f },
                },
                SegmentLaneStart = new[] { 0, 3 },
                ParkingTaken = new[] { new[] { new ParkingTaken(4, 0.2f, 0.4f), new ParkingTaken(1, 0.2f, 0.4f) } },
            };
            Dictionary<int, KerbStretch[]> closed = StreetStopParking.With(network, new Dictionary<int, KerbStretch[]> { [2] = new[] { new KerbStretch(30f, 50f) } });
            KerbStretch forward = closed[2][0];
            Assert.That(closed[2].Length, Is.EqualTo(1), "joined with the tram's swept stretch it meets");
            Assert.That(forward.From, Is.EqualTo(20f).Within(1e-3f));
            Assert.That(forward.To, Is.EqualTo(50f).Within(1e-3f));
            KerbStretch back = closed[0][0];
            Assert.That(back.From, Is.EqualTo(60f).Within(1e-3f), "a lane running back starts at the street's end");
            Assert.That(back.To, Is.EqualTo(80f).Within(1e-3f));
            Assert.That(closed.ContainsKey(1), Is.False, "not the driving lane");
            Assert.That(StreetStopParking.With(new LaneNetwork { Lanes = network.Lanes, SegmentLaneStart = network.SegmentLaneStart }, null), Is.Null);
        }
    }
}
