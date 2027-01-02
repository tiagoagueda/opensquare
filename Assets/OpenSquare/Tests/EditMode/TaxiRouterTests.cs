using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Planes over the drawn taxiways of an airport of parts (issue #1427):
    /// the entry at the runway end in use, the exit that suits each plane's
    /// speed, two taxiways side by side, the lines at the holding positions;
    /// runways crossed one at a time (issue #1446) and the wake of take-offs
    /// across runways; busy airports for hours with no plane through another
    /// and none waiting for good; the same after a load; and the cost.
    /// </summary>
    public class TaxiRouterTests
    {
        static readonly FlightBounds Bounds = new FlightBounds(-4000, -4000, 4000, 4000);

        static AircraftType Jet() => new AircraftType { Key = 1, FullId = "test/jet", TurnaroundSeconds = 1800 };

        static AircraftType Turboprop() => new AircraftType
        {
            Key = 2, FullId = "test/turboprop", Wingspan = 27, Length = 27, TopSpeed = 510 / 3.6, Acceleration = 2.2, NoiseDb = 115, TurnaroundSeconds = 1200,
        };

        static AircraftType Heavy() => new AircraftType
        {
            Key = 3, FullId = "test/heavy", Wingspan = 64, Length = 70, TopSpeed = 250, Acceleration = 1.8, Braking = 1.8, TurnaroundSeconds = 3600, Seats = 350,
        };

        static (IReadOnlyList<(float x, float z)>, CodeLetter) Taxiway(params (float x, float z)[] points) => (points.ToList(), CodeLetter.E);

        static AirportRunway East(float z, float length = 3_600f) => new AirportRunway(0f, z, 90f, length, 45f, 10f, 10f);

        /// <summary>
        /// A 3.6 km runway along X (end A in the west), two taxiways along it at
        /// 190 m and 280 m, links at both ends and in the middle, a rapid exit
        /// for planes landing from the west leaving it 2 000 m in, and stands
        /// north of it. With <paramref name="second"/> a second runway 1 200 m
        /// south, reached by a taxiway across the first near each end, or only by one.
        /// </summary>
        static Airfield Field(int stands = 8, bool rapid = true, bool second = false, double movements = 24, long id = 7, bool oneCrossing = false)
        {
            AirportRunway first = East(0f);
            var lines = new List<(IReadOnlyList<(float x, float z)>, CodeLetter)>
            {
                Taxiway((-1_770f, 190f), (1_770f, 190f)),
                Taxiway((-1_770f, 280f), (1_770f, 280f)),
                Taxiway((-1_770f, 0f), (-1_770f, 280f)),
                Taxiway((1_770f, 0f), (1_770f, 280f)),
                Taxiway((0f, 190f), (0f, 280f)),
                Taxiway((900f, 190f), (900f, 280f)),
                Taxiway((-900f, 190f), (-900f, 280f)),
            };
            if (rapid) lines.Add((TaxiNetwork.RapidExit(first, (200f, 0f), (900f, 190f)), CodeLetter.E));
            var others = new List<(AirportRunway, float)>();
            if (second)
            {
                others.Add((East(-1_200f), 90f));
                // Round to both ends of the second runway, over the first at 600 m from its west end.
                lines.Add(Taxiway((-1_200f, 190f), (-1_200f, -1_000f)));
                if (!oneCrossing) lines.Add(Taxiway((1_200f, 190f), (1_200f, -1_000f)));
                lines.Add(Taxiway((-1_770f, -1_000f), (1_770f, -1_000f)));
                lines.Add(Taxiway((-1_770f, -1_000f), (-1_770f, -1_200f)));
                lines.Add(Taxiway((1_770f, -1_000f), (1_770f, -1_200f)));
            }

            var f = new Airfield(id) { MovementsPerHour = movements, Network = new TaxiNetwork(first, lines, 90f, others) };
            Runway a = first.ToFlightRunway();
            a.Id = 11;
            f.Runways.Add(a);
            f.HoldingM.Add(90);
            if (second)
            {
                Runway b = East(-1_200f).ToFlightRunway();
                b.Id = 12;
                f.Runways.Add(b);
                f.HoldingM.Add(90);
            }

            for (int k = 0; k < stands; k++) f.Stands.Add(new Stand(-45 * (stands - 1) + 90 * k, 10, 440, 0));
            f.Taxiway.Add(new FlightPoint(-1_770, 10, 190));
            f.Taxiway.Add(new FlightPoint(1_770, 10, 190));
            return f;
        }

        static double Along(FlightPath path, Func<FlightPoint, bool> on)
        {
            double metres = 0;
            for (double d = 0; d < path.Length; d += 1)
            {
                if (on(path.PointAt(d))) metres += 1;
            }

            return metres;
        }

        // ---------------------------------------------------------------- ways

        [Test]
        public void ADepartureGoesToTheEndInUseAndHoldsAtTheHoldingPosition()
        {
            Airfield f = Field();
            AircraftType jet = Jet();
            Assert.That(f.Router, Is.Not.Null);
            foreach (bool fromA in new[] { true, false })
            {
                DepartureTaxi way = f.Router.Departure(0, fromA, jet, 3);
                FlightPoint hold = way.TaxiOut.End;
                Assert.That(hold.X, Is.EqualTo(fromA ? -1_770 : 1_770).Within(1), "on the link at the end in use");
                Assert.That(hold.Z, Is.EqualTo(90 + jet.Length / 2).Within(1), "its nose at the holding position");
                Assert.That(way.TaxiOut.Start.GroundDistanceTo(way.Pushback.End), Is.LessThan(1e-6), "from where the tug leaves it");
                Assert.That(way.LineUp.Start.GroundDistanceTo(hold), Is.LessThan(1e-6));
                Assert.That(way.LineUp.End.Z, Is.EqualTo(0).Within(1e-3), "lined up on the centre line");
                Assert.That(way.TakeOffRoll.Start.GroundDistanceTo(way.LineUp.End), Is.LessThan(1e-6));
                FlightPath climb = FlightPlans.Climb(f.Runways[0], fromA, jet, 90, Bounds);
                Assert.That(way.TakeOffRoll.End.GroundDistanceTo(climb.Start), Is.LessThan(1e-3), "it lifts off where its climb starts");
            }
        }

        [Test]
        public void OfTwoTaxiwaysSideBySideDeparturesUseTheOneNearerTheRunway()
        {
            Airfield f = Field();
            AircraftType jet = Jet();
            FlightPath leaving = f.Router.Departure(0, true, jet, 1).TaxiOut;
            FlightPath landed = f.Router.Arrival(0, true, jet, 1).TaxiIn;
            bool Near(FlightPoint p) => Math.Abs(p.Z - 190) < 3;
            bool Far(FlightPoint p) => Math.Abs(p.Z - 280) < 3;
            Assert.That(Along(leaving, Near), Is.GreaterThan(1_000), "out along the taxiway nearer the runway");
            Assert.That(Along(landed, Far), Is.GreaterThan(Along(landed, Near)), "in along the one nearer the stands");
        }

        [Test]
        public void ALandedPlaneTakesTheExitThatSuitsItsSpeed()
        {
            Airfield f = Field();
            ArrivalTaxi jet = f.Router.Arrival(0, true, Jet(), 5);
            Assert.That(jet.Rapid, Is.True);
            Assert.That(jet.ExitAlong, Is.EqualTo(2_000).Within(2));
            Assert.That(jet.ExitSpeed, Is.EqualTo(93 / 3.6).Within(0.01), "at the speed the exit is built for");
            Assert.That(jet.Backtracks, Is.False);

            // From the east the rapid exit points the wrong way: on to the end.
            ArrivalTaxi other = f.Router.Arrival(0, false, Jet(), 5);
            Assert.That(other.Rapid, Is.False);
            Assert.That(other.ExitAlong, Is.EqualTo(3_570).Within(2));
            Assert.That(other.ExitSpeed, Is.EqualTo(FlightPlans.TaxiSpeed));

            // One that brakes too weakly for it rolls on past it.
            AircraftType weak = Jet();
            weak.Braking = 1;
            ArrivalTaxi late = f.Router.Arrival(0, true, weak, 5);
            Assert.That(late.Rapid, Is.False);
            Assert.That(late.ExitAlong, Is.GreaterThan(3_000));
            // Without the rapid exit the jet goes to the end too.
            Assert.That(Field(8, false).Router.Arrival(0, true, Jet(), 5).ExitAlong, Is.EqualTo(3_570).Within(2));
        }

        [Test]
        public void ItSlowsToTheExitsSpeedByTheTurnOff()
        {
            Airfield f = Field();
            foreach (AircraftType type in new[] { Jet(), Turboprop(), Heavy() })
            {
                var blocks = new TaxiBlocks(f, new[] { type });
                var a = new Aircraft { Id = 1, Type = type, TypeKey = type.Key, AirfieldId = 7, Stand = 6, Phase = FlightPhase.Landing, Agent = new FlyingAgent(0, type.ApproachSpeed) };
                TaxiRoute route = blocks.RouteOf(a);
                FlightPath landing = f.Router.Arrival(0, true, type, 5).Landing;
                double t = 0;
                while (!a.Agent.Step(landing, 0.1, Math.Min(TaxiRouter.RollOutSpeed, type.ApproachSpeed), route.ExitSpeed, 0, type.Braking) && t < 300) t += 0.1;
                Assert.That(a.Agent.Speed, Is.LessThanOrEqualTo(route.ExitSpeed + 0.5), type.FullId);
                double planned = TaxiRouter.LandingSeconds(landing.Length, type.ApproachSpeed, route.ExitSpeed, type.Braking);
                Assert.That(t, Is.EqualTo(planned).Within(3), type.FullId + ": as long as the runway is said to be taken");
                Assert.That(route.ExitStop, Is.GreaterThanOrEqualTo(route.ClearAt), "it waits clear of the runway");
            }
        }

        [Test]
        public void WithOneLinkInTheMiddlePlanesTaxiBackAlongTheRunway()
        {
            AirportRunway rw = East(0f, 2_400f);
            var net = new TaxiNetwork(rw, new List<(IReadOnlyList<(float x, float z)>, CodeLetter)> { Taxiway((0f, 0f), (0f, 250f)) }, 90f);
            var f = new Airfield(3) { Network = net };
            f.Runways.Add(rw.ToFlightRunway());
            f.HoldingM.Add(90);
            f.Stands.Add(new Stand(0, 10, 330, 0));
            DepartureTaxi leaving = f.Router.Departure(0, true, Jet(), 0);
            Assert.That(leaving.LineUp.Length, Is.GreaterThan(1_100), "back to the end it takes off from");
            Assert.That(leaving.LineUp.End.X, Is.EqualTo(-1_140).Within(1));
            ArrivalTaxi landed = f.Router.Arrival(0, true, Jet(), 0);
            Assert.That(landed.Backtracks, Is.True);
            Assert.That(landed.TaxiIn.End.GroundDistanceTo(f.Stands[0].ParkedAt(Jet())), Is.LessThan(1e-6));
        }

        [Test]
        public void AnAirportOfTheOldLayoutKeepsItsOneTaxiway()
        {
            AirportType type = Airports.Type("airport.regional");
            var old = new Airport { Number = 3, TypeId = type.Id, Side = 1, Runway = new AirportRunway(0, 0, 63, type.DefaultRunwayM, type.RunwayWidthM, 20, 20) };
            Airfield f = old.ToAirfield();
            Assert.That(f.Network, Is.Null);
            Assert.That(f.Router, Is.Null);
            Assert.That(new TaxiBlocks(f).IsNetwork, Is.False);

            (Airport a, Airfield parts) = Preset("international");
            Assert.That(parts.Router, Is.Not.Null, "an airport of parts has its network");
            Assert.That(parts.HoldingM[0], Is.EqualTo(a.Layout.HoldingM));
        }

        // ---------------------------------------------------------------- blocks

        [Test]
        public void DeparturesWaitInLineOnTheirWayClearOfTheLandedPlanes()
        {
            Airfield f = Field();
            var blocks = new TaxiBlocks(f, new[] { Jet(), Turboprop() });
            Assert.That(blocks.BayPlaces(0), Is.GreaterThanOrEqualTo(2));
            AircraftType jet = blocks.Types[0];
            Aircraft first = Plane(1, jet, f, 0, FlightPhase.TaxiOut), second = Plane(2, jet, f, 3, FlightPhase.AtStand);
            TaxiRoute way = blocks.RouteOf(first);
            first.Agent.Distance = way.OutLength;
            first.Phase = FlightPhase.Holding;
            var planes = new List<Aircraft> { first, second };
            blocks.Begin(planes, false);
            Assert.That(blocks.TryPushback(second), Is.True, "it joins the line behind the one at the holding position");

            Aircraft landed = Plane(3, jet, f, 6, FlightPhase.TaxiIn);
            landed.Agent.Distance = blocks.RouteOf(landed).ExitStop;
            blocks.Begin(new List<Aircraft> { first, landed }, false);
            Assert.That(blocks.TaxiInLimit(landed), Is.EqualTo(double.PositiveInfinity), "the line is not in a landed plane's way");
        }

        [Test]
        public void APlaneCrossesARunwayOnlyWhenItIsClearAndKeepsItOnlyMeanwhile()
        {
            Airfield f = Field(8, true, true);
            AircraftType jet = Jet();
            var blocks = new TaxiBlocks(f, new[] { jet });
            Aircraft a = Plane(1, jet, f, 2, FlightPhase.AtStand, 1);
            TaxiRoute way = blocks.RouteOf(a);
            Assert.That(way.Crossings.Count, Is.EqualTo(1), "over the first runway");
            RunwayCrossing x = way.Crossings[0];
            CollectionAssert.AreEqual(new[] { 0 }, x.Runways);
            FlightPath path = f.Router.Departure(1, true, jet, 2).TaxiOut;
            Assert.That(path.PointAt(x.Stop).Z, Is.EqualTo(90 + jet.Length / 2).Within(1), "it stops short with its nose at the holding position");
            Assert.That(path.PointAt(x.Clear).Z, Is.LessThan(-22.5 - jet.Length / 2), "its tail clear on the other side");

            // Pushing back does not take the runway.
            Aircraft rolling = Plane(9, jet, f, 7, FlightPhase.TakeOffRoll);
            var planes = new List<Aircraft> { a, rolling };
            blocks.Begin(planes, false);
            Assert.That(blocks.TryPushback(a), Is.True);
            a.Phase = FlightPhase.TaxiOut;
            a.Agent = new FlyingAgent(x.Stop, 0);
            blocks.Begin(planes, false);
            Assert.That(blocks.TaxiOutLimit(a), Is.EqualTo(x.Stop), "a plane is taking off there");
            Assert.That(blocks.HolderOf(blocks.RunwayBlockIndex(0)), Is.EqualTo(0));

            planes.Remove(rolling);
            blocks.Begin(planes, false);
            Assert.That(blocks.TaxiOutLimit(a), Is.GreaterThan(x.Clear));
            Assert.That(blocks.Runway(0).IsFree, Is.False, "crossing it");
            a.Agent = new FlyingAgent(x.Stop + 60, 8);
            blocks.Begin(planes, false);
            Assert.That(blocks.Runway(0).IsFree, Is.False, "read again from its place");
            Assert.That(blocks.Runway(0).FreeAt(0), Is.LessThan(120));
            a.Agent = new FlyingAgent(x.Clear + 1, 8);
            blocks.Begin(planes, false);
            Assert.That(blocks.Runway(0).IsFree, Is.True);

            // Nor in front of a plane about to land.
            Aircraft landing = Plane(5, jet, f, 7, FlightPhase.Approach);
            landing.Path = FlightPlans.Approach(f, f.Runways[0], true, 270, Bounds);
            landing.Agent = new FlyingAgent(landing.Path.Length - 40 * jet.ApproachSpeed, jet.ApproachSpeed);
            planes.Add(landing);
            a.Agent = new FlyingAgent(x.Stop, 0);
            blocks.Begin(planes, false);
            Assert.That(blocks.TaxiOutLimit(a), Is.EqualTo(x.Stop));
        }

        [Test]
        public void APlaneAboutToLandHasItsExitKept()
        {
            Airfield f = Field();
            AircraftType jet = Jet();
            var blocks = new TaxiBlocks(f, new[] { jet });
            Aircraft landing = Plane(5, jet, f, 7, FlightPhase.Approach);
            landing.Path = FlightPlans.Approach(f, f.Runways[0], true, 270, Bounds);
            landing.Agent = new FlyingAgent(landing.Path.Length - 15 * jet.ApproachSpeed, jet.ApproachSpeed);
            blocks.Begin(new List<Aircraft> { landing }, false);
            Assert.That(blocks.ExitReady(landing), Is.True);

            Aircraft before = Plane(4, jet, f, 6, FlightPhase.TaxiIn);
            before.Agent.Distance = blocks.RouteOf(before).ExitStop;
            blocks.Begin(new List<Aircraft> { before, landing }, false);
            Assert.That(blocks.ExitReady(landing), Is.False, "another still waits there: it goes around");
        }

        static Aircraft Plane(int id, AircraftType type, Airfield f, int stand, FlightPhase phase, int runway = 0) =>
            new Aircraft { Id = id, TypeKey = type.Key, Type = type, AirfieldId = f.Id, Runway = runway, FromA = true, Stand = f.StandId(stand), Phase = phase };

        // ---------------------------------------------------------------- wake

        [Test]
        public void TakeOffsKeepTheWakeGapAcrossRunwaysWhosePathsMeet()
        {
            var a = new Runway(-1_500, 0, 1_500, 0, 10);
            var close = new Runway(-1_500, -400, 1_500, -400, 10);
            var apart = new Runway(-1_500, -800, 1_500, -800, 10);
            var crossing = new Runway(0, -1_200, 0, 1_200, 10);
            // An open V: they do not touch, but taking off to the east and the south the two cross ahead.
            var open = new Runway(2_200, 2_000, 2_200, 300, 10);
            bool Meet(Runway b, bool bFromA) => WakeSeparation.DeparturesMeet(RunwayLayout.Pair(a, b).Link, a, true, b, bFromA);
            Assert.That(Meet(close, true), Is.True, "parallels under 760 m");
            Assert.That(Meet(apart, true), Is.False, "independent departures");
            Assert.That(Meet(crossing, true), Is.True);
            Assert.That(Meet(open, true), Is.True, "their climbs cross");
            Assert.That(Meet(open, false), Is.False, "not taking off the other way");
        }

        [Test]
        public void ALightPlaneWaitsBehindAHeavyOnesTakeOffFromTheRunwayBeside()
        {
            // Two runways 400 m apart: no take-off begins within the wake's gap of one on the other.
            var f = new Airfield(7) { MovementsPerHour = 40 };
            f.Runways.Add(new Runway(-1_800, 0, 1_800, 0, 10) { Id = 11 });
            f.Runways.Add(new Runway(-1_800, -400, 1_800, -400, 10) { Id = 12 });
            for (int k = 0; k < 10; k++) f.Stands.Add(new Stand(-450 + 100 * k, 10, 300, 0));
            f.Taxiway.Add(new FlightPoint(-1_700, 10, 150));
            f.Taxiway.Add(new FlightPoint(1_700, 10, 150));
            var types = new[] { Jet(), Turboprop(), Heavy() };
            var traffic = new AirTraffic { Seed = 4 };
            var rolling = new HashSet<int>();
            var starts = new List<(double at, int runway, AircraftType type)>();
            for (double t = 0; t < 5 * 3600; t += 0.5)
            {
                traffic.Step(0.5, new[] { f }, types, Bounds);
                foreach (Aircraft p in traffic.Aircraft)
                {
                    if (p.Phase == FlightPhase.TakeOffRoll && rolling.Add(p.Id)) starts.Add((traffic.Clock, p.Runway, p.Type));
                }
            }

            Assert.That(starts.Select(s => s.runway).Distinct().Count(), Is.EqualTo(2), "both runways are used");
            for (int i = 1; i < starts.Count; i++)
            {
                double gap = WakeSeparation.DepartureGapS(starts[i - 1].type, starts[i].type, FlightPlans.DepartureSpacingS);
                Assert.That(starts[i].at - starts[i - 1].at, Is.GreaterThanOrEqualTo(gap - 1), $"{starts[i].type} behind {starts[i - 1].type}");
            }
        }

        // ---------------------------------------------------------------- busy airports

        static (Airport, Airfield) Preset(string id)
        {
            AirportPreset p = AirportPresets.Find(id);
            Assert.That(p, Is.Not.Null, id);
            var rw = new AirportRunway(0, 0, 63, AirportPresets.ClampRunway(p, 0), 45, 20, 20);
            var a = new Airport { Number = 4, TypeId = p.TypeId, Runway = rw, Side = 1, Plan = AirportPresets.Build(p, rw, 1) };
            return (a, a.ToAirfield());
        }

        static bool OnGround(Aircraft a) => !a.Airborne && a.Phase != FlightPhase.Landing;

        /// <summary>Flies an airport for hours and checks that no plane goes through another on the ground, that no one waits for good and that no plane is on a runway another crosses.</summary>
        static AirTraffic Busy(Airfield f, IReadOnlyList<AircraftType> types, double hours, string name, uint seed = 5, double windX = 0, double longestWait = 1_800)
        {
            var fields = new[] { f };
            var traffic = new AirTraffic { Seed = seed };
            double closest = double.PositiveInfinity;
            string worst = "";
            var still = new Dictionary<int, (double x, double z, double since)>();
            double longest = 0;
            string stuck = "";
            for (double t = 0; t < hours * 3600; t += 0.5)
            {
                traffic.Step(0.5, fields, types, Bounds, windX, 0, windX != 0 ? 6 : 0);
                List<Aircraft> ground = traffic.Aircraft.Where(OnGround).ToList();
                for (int i = 0; i < ground.Count; i++)
                {
                    FlightPose p = ground[i].PoseOn(f);
                    if (ground[i].Phase == FlightPhase.AtStand && ground[i].Wait > 0) still.Remove(ground[i].Id);
                    else
                    {
                        if (!still.TryGetValue(ground[i].Id, out var s) || Math.Abs(s.x - p.X) + Math.Abs(s.z - p.Z) > 1) still[ground[i].Id] = (p.X, p.Z, t);
                        else if (t - s.since > longest)
                        {
                            longest = t - s.since;
                            stuck = $"{t} s: {ground[i]}";
                        }
                    }

                    for (int j = i + 1; j < ground.Count; j++)
                    {
                        FlightPose q = ground[j].PoseOn(f);
                        double gap = Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Z - q.Z) * (p.Z - q.Z)) - (ground[i].Type.Length + ground[j].Type.Length) * 0.5;
                        // Parked side by side the stands keep them apart, not the taxiways.
                        if (ground[i].Phase == FlightPhase.AtStand && ground[j].Phase == FlightPhase.AtStand) continue;
                        if (gap >= closest) continue;
                        closest = gap;
                        worst = $"{t} s: {ground[i]} and {ground[j]}";
                    }

                    // No plane rolls or lands on a runway while another stands or taxies on its pavement.
                    for (int r = 0; r < f.Runways.Count; r++)
                    {
                        if (ground[i].OnRunway || f.Router == null || f.Router.FromRunway(r, new FlightPoint(p.X, 0, p.Z)) > f.Runways[r].Width * 0.5) continue;
                        foreach (Aircraft b in traffic.Aircraft)
                        {
                            if (b.Id != ground[i].Id && b.Runway == r && (b.Phase == FlightPhase.TakeOffRoll || b.Phase == FlightPhase.Landing))
                                Assert.Fail($"{name} at {t} s: {ground[i]} is on runway {r} with {b}");
                        }
                    }
                }
            }

            TestContext.WriteLine($"{name}: {traffic.Landings} landings, {traffic.TakeOffs} take-offs, {traffic.GoArounds} go-arounds in {hours} h; closest {closest:0.#} m ({worst}); longest still {longest:0} s ({stuck})");
            Assert.That(closest, Is.GreaterThanOrEqualTo(-1), name + ": " + worst);
            Assert.That(longest, Is.LessThan(longestWait), name + ": no plane waits for good: " + stuck);
            Assert.That(traffic.TakeOffs, Is.GreaterThanOrEqualTo(traffic.Landings - f.Stands.Count), name + ": departures keep up");
            return traffic;
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void TwoTaxiwaysAndARapidExitForHours()
        {
            var types = new[] { Jet(), Turboprop(), Heavy() };
            AirTraffic traffic = Busy(Field(12, true, false, 36), types, 8, "two taxiways");
            Assert.That(traffic.Landings, Is.GreaterThan(8 * 8));
            Assert.That(traffic.GoArounds, Is.LessThan(traffic.Landings / 10), "go-arounds stay rare");
            Busy(Field(12, true, false, 36), types, 4, "two taxiways, from the east", 6, 1);
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void ARunwayBehindAnotherForHours()
        {
            var types = new[] { Jet(), Turboprop() };
            AirTraffic traffic = Busy(Field(14, true, true, 24), types, 8, "two runways");
            Assert.That(traffic.Landings, Is.GreaterThan(8 * 9));
            Assert.That(traffic.GoArounds, Is.LessThan(traffic.Landings / 3));
            // More than its taxiways carry: fewer land than are due, and still nobody waits for good.
            Busy(Field(14, true, true, 44), types, 8, "two runways, too busy", 5, 0, 3_600);
            // With one taxiway across for both ways it is slower, and still nobody waits for good.
            Busy(Field(14, true, true, 44, 7, true), types, 8, "two runways, one crossing", 5, 0, 3_600);
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void ThePresetsTaxiWithNoPlaneThroughAnother()
        {
            foreach (string id in new[] { "low-cost", "international", "hub-starter" })
            {
                (Airport _, Airfield f) = Preset(id);
                AirTraffic traffic = Busy(f, new[] { Jet(), Turboprop(), Heavy() }, 6, id);
                Assert.That(traffic.Landings, Is.GreaterThan(6 * 3), id);
            }
        }

        static byte[] Bytes(AirTraffic t)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream)) t.Write(w);
            return stream.ToArray();
        }

        [Test]
        public void ALoadedAirportTaxiesOnExactlyAsTheSavedOne()
        {
            var types = new[] { Jet(), Turboprop() };
            var a = new AirTraffic { Seed = 11 };
            var fields = new[] { Field(10, true, true, 40) };
            int saves = 0;
            for (double t = 0; t < 3 * 3600; t += 0.5)
            {
                a.Step(0.5, fields, types, Bounds);
                // While one crosses a runway, waits to, or waits at its exit.
                if (saves >= 3 || t < 1_800 + saves * 1_200) continue;
                if (!a.Aircraft.Any(p => p.Taxi != null && p.Taxi.Crossings.Any(x => Math.Abs(p.Agent.Distance - x.Stop) < 80))) continue;
                saves++;
                var b = new AirTraffic();
                using (var r = new BinaryReader(new MemoryStream(Bytes(a)))) b.Read(r, AirTraffic.FormatVersion);
                var again = new AirTraffic();
                using (var r = new BinaryReader(new MemoryStream(Bytes(a)))) again.Read(r, AirTraffic.FormatVersion);
                // The loaded one has its airport made anew, as another computer has.
                var anew = new[] { Field(10, true, true, 40) };
                for (int i = 0; i < 1_800; i++)
                {
                    b.Step(0.5, anew, types, Bounds);
                    a.Step(0.5, fields, types, Bounds);
                }

                Assert.That(Bytes(b), Is.EqualTo(Bytes(a)));
            }

            Assert.That(saves, Is.GreaterThan(0));
        }

        [Test]
        public void ATaxiwayTakenAwayReroutesThePlanesOnIt()
        {
            var types = new[] { Jet(), Turboprop() };
            var traffic = new AirTraffic { Seed = 2 };
            var with = new[] { Field(10, true, false, 36) };
            for (double t = 0; t < 3_600; t += 0.5) traffic.Step(0.5, with, types, Bounds);
            long before = traffic.Landings;
            var without = new[] { Field(10, false, false, 36) };
            for (double t = 0; t < 2 * 3_600; t += 0.5) traffic.Step(0.5, without, types, Bounds);
            Assert.That(traffic.Landings, Is.GreaterThan(before + 10), "it goes on over the taxiways left");
        }

        // ---------------------------------------------------------------- one way in, large airports, edits, loads

        /// <summary>A runway with one link in its middle: every plane goes on and off by it.</summary>
        static Airfield OneLink(double movements)
        {
            var rw = new AirportRunway(0, 0, 90, 2_800, 45, 10, 10);
            var lines = new List<(IReadOnlyList<(float x, float z)>, CodeLetter)>
            {
                (new List<(float, float)> { (0f, 0f), (0f, 250f) }, CodeLetter.E),
                (new List<(float, float)> { (-400f, 250f), (400f, 250f) }, CodeLetter.E),
            };
            var f = new Airfield(3) { Network = new TaxiNetwork(rw, lines, 90f), MovementsPerHour = movements };
            f.Runways.Add(rw.ToFlightRunway());
            f.HoldingM.Add(90);
            for (int k = 0; k < 5; k++) f.Stands.Add(new Stand(-300 + 150 * k, 10, 400, 0));
            return f;
        }

        /// <summary>Up to three parallel runways, one above the other, and a row of stands: the most ways a drawn airport asks for.</summary>
        static Airfield Large(int stands, int runways)
        {
            var first = new AirportRunway(0, 0, 90, 3_600, 45, 10, 10);
            (IReadOnlyList<(float x, float z)>, CodeLetter) T(params (float x, float z)[] p) => (p.ToList(), CodeLetter.F);
            var lines = new List<(IReadOnlyList<(float x, float z)>, CodeLetter)>
            {
                T((-1_770f, 190f), (1_770f, 190f)), T((-1_770f, 290f), (1_770f, 290f)), T((-1_770f, 0f), (-1_770f, 290f)), T((1_770f, 0f), (1_770f, 290f)),
                T((0f, 190f), (0f, 290f)), T((900f, 190f), (900f, 290f)), T((-900f, 190f), (-900f, 290f)),
                (TaxiNetwork.RapidExit(first, (200f, 0f), (900f, 190f)), CodeLetter.F), (TaxiNetwork.RapidExit(first, (-200f, 0f), (-900f, 190f)), CodeLetter.F),
            };
            var others = new List<(AirportRunway, float)>();
            var all = new List<AirportRunway> { first };
            for (int r = 1; r < runways; r++)
            {
                float z = -1_200f * r;
                var rw = new AirportRunway(0, z, 90, 3_600, 45, 10, 10);
                all.Add(rw);
                others.Add((rw, 90f));
                lines.Add(T((-1_200f, z + 1_390f), (-1_200f, z + 200f)));
                lines.Add(T((1_200f, z + 1_390f), (1_200f, z + 200f)));
                lines.Add(T((-1_770f, z + 200f), (1_770f, z + 200f)));
                lines.Add(T((-1_770f, z + 200f), (-1_770f, z)));
                lines.Add(T((1_770f, z + 200f), (1_770f, z)));
            }

            var f = new Airfield(9) { MovementsPerHour = 28 * runways, Network = new TaxiNetwork(first, lines, 90f, others) };
            int id = 11;
            foreach (AirportRunway rw in all)
            {
                Runway a = rw.ToFlightRunway();
                a.Id = id++;
                f.Runways.Add(a);
                f.HoldingM.Add(90);
            }

            for (int k = 0; k < stands; k++) f.Stands.Add(new Stand(-1_700 + 3_400.0 * k / stands, 10, 460, 0) { Id = 100 + k });
            return f;
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void WithOneWayOntoTheRunwayPlanesTakeTurns()
        {
            foreach (uint seed in new uint[] { 1, 2, 3 })
            {
                AirTraffic traffic = Busy(OneLink(10), new[] { Jet(), Turboprop(), Heavy() }, 8, "one link", seed);
                Assert.That(traffic.Landings, Is.GreaterThan(8 * 2));
                Assert.That(traffic.GoArounds, Is.LessThanOrEqualTo(traffic.Landings / 5), "landings and departures do not send each other round");
            }
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void ALargeAirportNeverStopsTheGameForSeconds()
        {
            Airfield f = Large(100, 3);
            var types = new[] { Jet(), Turboprop(), Heavy() };
            var traffic = new AirTraffic { Seed = 3 };
            var watch = Stopwatch.StartNew();
            double worst = 0;
            for (double t = 0; t < 3_600; t += 0.5)
            {
                double at = watch.Elapsed.TotalMilliseconds;
                traffic.Step(0.5, new[] { f }, types, Bounds);
                worst = Math.Max(worst, watch.Elapsed.TotalMilliseconds - at);
            }

            TestContext.WriteLine($"100 stands, 3 runways: worst step {worst:0} ms, {traffic.Landings} landings");
            Assert.That(worst, Is.LessThan(1_500));
            Assert.That(traffic.Landings, Is.GreaterThan(0));
        }

        [Test]
        public void AnEditElsewhereKeepsAnAirportsWays()
        {
            var types = new[] { Jet(), Turboprop() };
            Airfield before = Field(10, true, false, 30);
            // Read anew after an edit to another airport: another object over the same network.
            Airfield Again(int stands)
            {
                Airfield g = Field(stands, true, false, 30);
                g.Network = before.Network;
                return g;
            }

            var a = new AirTraffic { Seed = 6 };
            var b = new AirTraffic { Seed = 6 };
            for (int i = 0; i < 3_600; i++)
            {
                a.Step(0.5, new[] { before }, types, Bounds);
                b.Step(0.5, new[] { before }, types, Bounds);
            }

            TaxiRouter ways = before.Router;
            Airfield same = Again(10);
            for (int i = 0; i < 3_600; i++)
            {
                a.Step(0.5, new[] { before }, types, Bounds);
                b.Step(0.5, new[] { same }, types, Bounds);
            }

            Assert.That(same.Router, Is.SameAs(ways));
            Assert.That(Bytes(b), Is.EqualTo(Bytes(a)), "and nothing in the traffic changes for it");
            Airfield other = Again(9);
            b.Step(0.5, new[] { other }, types, Bounds);
            Assert.That(other.Router, Is.Not.SameAs(ways), "a stand taken away makes the ways anew");
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void ATrafficLoadedAtAnyMomentStepsAsTheRunningOne()
        {
            var types = new[] { Jet(), Turboprop(), Heavy() };
            foreach (Func<Airfield> make in new Func<Airfield>[] { () => Field(14, true, true, 44, 7, true), () => OneLink(10), () => Preset("hub-starter").Item2 })
            {
                var a = new AirTraffic { Seed = 21 };
                Airfield here = make(), there = make();
                for (int i = 0; i < 4_800; i++)
                {
                    AirTraffic b = null;
                    // Every so often, and whenever a landed plane is held up at an exit: no arrival may start then, on the loaded one either.
                    if (i % 41 == 40 || Enumerable.Range(0, here.Runways.Count).Any(k => a.TaxiBlocksOf(here.Id)?.ExitHeldUp(k) == true))
                    {
                        b = new AirTraffic();
                        using var r = new BinaryReader(new MemoryStream(Bytes(a)));
                        b.Read(r, AirTraffic.FormatVersion);
                    }

                    a.Step(0.5, new[] { here }, types, Bounds);
                    if (b == null) continue;
                    b.Step(0.5, new[] { there }, types, Bounds);
                    Assert.That(Bytes(b), Is.EqualTo(Bytes(a)), $"step {i}");
                }

                Assert.That(a.Landings, Is.GreaterThan(0));
            }
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void TheCostOfSeveralBusyAirportsOverNetworks()
        {
            Airfield[] fields = Enumerable.Range(0, 4).Select(i => Field(24, true, true, 50, 10 + i)).ToArray();
            var types = new[] { Jet(), Turboprop() };
            var traffic = new AirTraffic { Seed = 1 };
            var first = Stopwatch.StartNew();
            traffic.Step(0.5, fields, types, Bounds);
            first.Stop();
            double worst = 0;
            for (double t = 0; t < 1_800; t += 0.5) traffic.Step(0.5, fields, types, Bounds);
            const int steps = 20_000;
            int most = 0;
            var watch = Stopwatch.StartNew();
            for (int i = 0; i < steps; i++)
            {
                double at = watch.Elapsed.TotalMilliseconds;
                traffic.Step(1.0 / 30, fields, types, Bounds);
                worst = Math.Max(worst, watch.Elapsed.TotalMilliseconds - at);
                most = Math.Max(most, traffic.Aircraft.Count);
            }

            double perStep = watch.Elapsed.TotalMilliseconds / steps;
            TestContext.WriteLine($"{most} planes at 4 airports: {perStep * 1000:0.#} µs a step, worst {worst:0.#} ms, the first step {first.Elapsed.TotalMilliseconds:0.#} ms");
            Assert.That(perStep, Is.LessThan(2.0), "well under a frame's share");
        }
    }
}
