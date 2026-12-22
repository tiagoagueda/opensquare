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
    /// Planes on the ground keep clear of each other (issue #955): the
    /// taxiway, the stands' lead-ins, the runway exit, the holding point and
    /// runway crossings as blocks; a plane waits to push back while one taxies
    /// behind its stand; two planes facing each other on one taxiway never
    /// meet and never wait on each other for good; the runway as shared
    /// ground with when it is clear; a busy airport for hours with no plane
    /// taxiing through another; the same after a load; and the cost.
    /// </summary>
    public class TaxiBlocksTests
    {
        static readonly FlightBounds Bounds = new FlightBounds(-2000, -2000, 2000, 2000);

        static AircraftType Jet(uint key = 1) => new AircraftType { Key = key, FullId = "test/jet" };

        static AircraftType Turboprop(uint key = 2) => new AircraftType
        {
            Key = key, FullId = "test/turboprop", Wingspan = 27, Length = 27, TopSpeed = 510 / 3.6, Acceleration = 2.2, NoiseDb = 115, TurnaroundSeconds = 1200,
        };

        /// <summary>A 3 km runway along X at 10 m, stands north of it facing north 100 m apart, a taxiway between (as FlightsTests' field).</summary>
        static Airfield Field(long id = 7, int stands = 4, double movements = 12)
        {
            var f = new Airfield(id);
            f.Runways.Add(new Runway(-1500, 0, 1500, 0, 10));
            for (int k = 0; k < stands; k++) f.Stands.Add(new Stand(-50 * (stands - 1) + 100 * k, 10, 300, 0));
            f.Taxiway.Add(new FlightPoint(-1400, 10, 150));
            f.Taxiway.Add(new FlightPoint(1400, 10, 150));
            f.MovementsPerHour = movements;
            return f;
        }

        static Aircraft Plane(int id, AircraftType type, Airfield f, int stand, FlightPhase phase, double distance = 0, bool fromA = true, int runway = 0) =>
            new Aircraft
            {
                Id = id, TypeKey = type.Key, Type = type, AirfieldId = f.Id, Runway = runway, FromA = fromA, Stand = f.StandId(stand), Phase = phase,
                Agent = new FlyingAgent(distance, 0),
            };

        /// <summary>The distance along <paramref name="path"/> nearest the point (x, z) on the ground.</summary>
        static double Nearest(FlightPath path, double x, double z)
        {
            double best = 0, bestD = double.PositiveInfinity;
            for (double d = 0; d <= path.Length; d += 1)
            {
                FlightPoint p = path.PointAt(d);
                double e = Math.Sqrt((p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z));
                if (e < bestD)
                {
                    bestD = e;
                    best = d;
                }
            }

            return best;
        }

        [Test]
        public void TheTaxiwayIsCutIntoBlocksAndARouteClaimsThemInOrder()
        {
            Airfield f = Field();
            var blocks = new TaxiBlocks(f);
            Assert.That(blocks.TaxiwayBlocks, Is.EqualTo(28), "2.8 km of taxiway in 100 m blocks");
            Assert.That(blocks.Count, Is.EqualTo(28 + 4 + 3));

            AircraftType jet = Jet();
            Aircraft arrival = Plane(1, jet, f, 2, FlightPhase.TaxiIn);
            TaxiRoute inRoute = blocks.RouteOf(arrival);
            FlightPath taxi = FlightPlans.TaxiIn(f, f.Runways[0], true, jet, 2);
            FlightPoint stop = taxi.PointAt(inRoute.ExitStop);
            Assert.That(stop.Z, Is.GreaterThan(22.5 + jet.Wingspan / 2), "it waits with its wings clear of the runway");
            Assert.That(stop.Z, Is.LessThan(150 - jet.Wingspan / 2), "and short of the taxiway");
            List<int> claimed = inRoute.Claims.Select(c => c.Block).ToList();
            Assert.That(claimed, Has.Member(blocks.StandBlock(2)), "its stand's lead-in");
            Assert.That(claimed, Has.No.Member(blocks.RunwayBlockIndex(0)), "the runway it turns off is not crossed");
            Assert.That(claimed, Has.No.Member(blocks.ExitBlock(0)));
            Assert.That(inRoute.Claims.Select(c => c.From), Is.Ordered, "in the order reached");
            Assert.That(inRoute.Claims.All(c => c.From >= inRoute.ExitStop - 1e-9), Is.True, "nothing is claimed before the exit stop");

            Aircraft leaving = Plane(2, jet, f, 2, FlightPhase.AtStand);
            TaxiRoute outRoute = blocks.RouteOf(leaving);
            Assert.That(outRoute.PushBlocks, Has.Member(blocks.StandBlock(2)), "the pushback sweeps its lead-in");
            List<int> outBlocks = outRoute.Claims.Select(c => c.Block).ToList();
            Assert.That(outBlocks, Has.Member(0), "along the taxiway to its west end");
            Assert.That(outBlocks, Has.No.Member(blocks.StandBlock(3)), "not past the stands it does not go by");
            Assert.That(blocks.RouteOf(leaving), Is.SameAs(outRoute), "cached");
            leaving.FromA = false;
            Assert.That(blocks.RouteOf(leaving), Is.Not.SameAs(outRoute), "built again for the other end");
        }

        [Test]
        public void APlaneWaitsToPushBackWhileAnotherTaxiesBehindItsStand()
        {
            Airfield f = Field();
            var blocks = new TaxiBlocks(f);
            AircraftType jet = Jet();
            // Landed from the west, taxiing back west to stand 0, now behind stand 1.
            FlightPath taxi = FlightPlans.TaxiIn(f, f.Runways[0], true, jet, 0);
            double behind = Nearest(taxi, f.Stands[1].X, 150);
            Aircraft arrival = Plane(1, jet, f, 0, FlightPhase.TaxiIn, behind);
            Aircraft parked = Plane(2, jet, f, 1, FlightPhase.AtStand);
            Assert.That(behind, Is.GreaterThan(blocks.RouteOf(arrival).ExitStop), "past its exit stop: it holds its way");
            var planes = new List<Aircraft> { arrival, parked };

            blocks.Begin(planes, false);
            Assert.That(blocks.TryPushback(parked), Is.False, "a plane taxies behind its stand");

            arrival.Phase = FlightPhase.AtStand; // parked at stand 0, turning round
            arrival.Wait = 1800;
            blocks.Begin(planes, false);
            Assert.That(blocks.TryPushback(parked), Is.True);
            Assert.That(blocks.HolderOf(blocks.HoldBlock(0)), Is.EqualTo(2), "its way includes the holding point");
            Assert.That(blocks.HolderOf(blocks.StandBlock(1)), Is.EqualTo(2));

            blocks.Begin(planes, true);
            Assert.That(blocks.HolderOf(blocks.StandBlock(1)), Is.EqualTo(0), "a plane still parked holds nothing");
        }

        [Test]
        public void WithoutABayOneDepartureAtATimeHoldsTheHoldingPoint()
        {
            Airfield f = Field();
            var blocks = new TaxiBlocks(f);
            Assert.That(blocks.BayPlaces(0), Is.EqualTo(0), "no plane types: no bay");
            AircraftType jet = Jet();
            Aircraft first = Plane(1, jet, f, 0, FlightPhase.Holding);
            Aircraft second = Plane(2, jet, f, 3, FlightPhase.AtStand);
            var planes = new List<Aircraft> { first, second };
            blocks.Begin(planes, false);
            Assert.That(blocks.TryPushback(second), Is.False, "the holding point is taken: it waits at its stand, not on the taxiway");
            first.Phase = FlightPhase.LineUp;
            blocks.Begin(planes, false);
            Assert.That(blocks.TryPushback(second), Is.True);
        }

        [Test]
        public void TheHoldingBayIsSizedFromTheLayoutAndThePlanes()
        {
            AircraftType jet = Jet(), turboprop = Turboprop();
            var blocks = new TaxiBlocks(Field(), new[] { jet, turboprop });
            Assert.That(blocks.BayPlaces(0), Is.EqualTo(TaxiBlocks.MaxBayPlaces), "room for four behind the holding point");
            Assert.That(blocks.BaySpacing(0), Is.EqualTo(jet.Length + TaxiBlocks.ClearanceM), "a place is the longest plane and the clearance");
            var turbopropsOnly = new TaxiBlocks(Field(), new[] { turboprop });
            Assert.That(turbopropsOnly.BaySpacing(0), Is.EqualTo(turboprop.Length + TaxiBlocks.ClearanceM));

            // A taxiway too near the runway leaves no room for a bay beside it.
            Airfield tight = Field();
            tight.Taxiway.Clear();
            tight.Taxiway.Add(new FlightPoint(-1400, 10, 100));
            tight.Taxiway.Add(new FlightPoint(1400, 10, 100));
            Assert.That(new TaxiBlocks(tight, new[] { jet }).BayPlaces(0), Is.EqualTo(0));

            // The taxi-out path ends along the bay, beside the runway, at the holding point.
            Airfield f = Field();
            var b = new TaxiBlocks(f, new[] { jet });
            FlightPath path = FlightPlans.TaxiOut(f, f.Runways[0], true, jet, 2, b.BayLength(0));
            Assert.That(path.End, Is.EqualTo(FlightPlans.HoldingPoint(f, f.Runways[0], true)));
            Aircraft leaving = Plane(1, jet, f, 2, FlightPhase.TaxiOut);
            TaxiRoute route = b.RouteOf(leaving);
            Assert.That(route.BayPlaces, Is.EqualTo(4));
            for (int place = 0; place <= route.BayPlaces; place++)
            {
                FlightPoint p = path.PointAt(route.PlaceAt(place));
                Assert.That(p.Z, Is.EqualTo(22.5 + FlightPlans.HoldingOffsetM).Within(1e-6), $"place {place} in the line beside the runway");
                Assert.That(route.PlaceAt(place), Is.GreaterThanOrEqualTo(route.Claims.Max(c => c.To) + route.Release), $"place {place}: clear of every taxiway block");
            }
        }

        [Test]
        public void DeparturesQueueInTheBayFirstComeAndNeverBlockAnArrival()
        {
            Airfield f = Field(7, 8);
            AircraftType jet = Jet();
            var blocks = new TaxiBlocks(f, new[] { jet });
            var planes = new List<Aircraft>();
            Aircraft atHold = Plane(1, jet, f, 0, FlightPhase.Holding);
            planes.Add(atHold);
            TaxiRoute route = blocks.RouteOf(Plane(99, jet, f, 1, FlightPhase.TaxiOut));
            // The bay's places 1 to 4 taken, waiting behind the one at the holding point.
            for (int place = 1; place <= 4; place++)
            {
                Aircraft q = Plane(1 + place, jet, f, place, FlightPhase.TaxiOut);
                q.Agent.Distance = blocks.RouteOf(q).PlaceAt(place);
                planes.Add(q);
            }

            Aircraft ready = Plane(10, jet, f, 6, FlightPhase.AtStand);
            planes.Add(ready);
            blocks.Begin(planes, false);
            Assert.That(blocks.TryPushback(ready), Is.False, "the bay is full: it waits at its stand");
            for (int place = 1; place <= 4; place++)
            {
                Assert.That(blocks.TaxiOutLimit(planes[place]), Is.EqualTo(blocks.RouteOf(planes[place]).PlaceAt(place)).Within(1e-9), "everyone waits in line");
            }

            // An arrival turning off waits only for planes moving on the taxiway, never for the queue.
            Aircraft arrival = Plane(20, jet, f, 7, FlightPhase.TaxiIn);
            arrival.Agent.Distance = blocks.RouteOf(arrival).ExitStop;
            planes.Add(arrival);
            blocks.Begin(planes, false);
            Assert.That(blocks.TaxiInLimit(arrival), Is.EqualTo(double.PositiveInfinity));
            Assert.That(blocks.Runway(0).IsFree, Is.True, "nor does the queue hold the runway");
            planes.Remove(arrival);

            // The first in line lines up: everyone moves up a place, and a place comes free at the back.
            atHold.Phase = FlightPhase.LineUp;
            blocks.Begin(planes, false);
            Assert.That(blocks.TaxiOutLimit(planes[1]), Is.EqualTo(double.PositiveInfinity), "on to the holding point");
            Assert.That(blocks.TaxiOutLimit(planes[2]), Is.EqualTo(blocks.RouteOf(planes[2]).PlaceAt(2)), "the next waits until the place ahead is clear");
            planes[1].Agent.Distance = blocks.RouteOf(planes[1]).OutLength;
            planes[1].Phase = FlightPhase.Holding;
            planes.Remove(atHold);
            blocks.Begin(planes, false);
            Assert.That(blocks.TaxiOutLimit(planes[1]), Is.EqualTo(blocks.RouteOf(planes[1]).PlaceAt(1)).Within(1e-9), "up one place");
            Assert.That(blocks.TryPushback(ready), Is.False, "the last place is still taken");
            Assert.That(route.BayPlaces, Is.EqualTo(4));
        }

        /// <summary>Runway used from A (landing eastwards): the arrival turns off near the middle and taxis east to stand 3; the departure leaves stand 2 westwards.</summary>
        static (Airfield f, TaxiBlocks blocks, Aircraft arrival, Aircraft departure) HeadOn()
        {
            Airfield f = Field();
            var blocks = new TaxiBlocks(f);
            AircraftType jet = Jet();
            Aircraft arrival = Plane(5, jet, f, 3, FlightPhase.TaxiIn);
            Aircraft departure = Plane(1, jet, f, 2, FlightPhase.AtStand);
            TaxiRoute inRoute = blocks.RouteOf(arrival);
            TaxiRoute outRoute = blocks.RouteOf(departure);
            Assert.That(inRoute.Claims.Select(c => c.Block).Intersect(outRoute.Claims.Select(c => c.Block).Concat(outRoute.PushBlocks)), Is.Not.Empty,
                "their ways overlap, facing each other");
            return (f, blocks, arrival, departure);
        }

        [Test]
        public void FacingEachOtherTheLandedPlaneGoesFirstAndTheOtherWaitsAtItsStand()
        {
            (Airfield _, TaxiBlocks blocks, Aircraft arrival, Aircraft departure) = HeadOn();
            arrival.Agent.Distance = blocks.RouteOf(arrival).ExitStop; // waiting at the exit
            var planes = new List<Aircraft> { departure, arrival };
            blocks.Begin(planes, false);
            Assert.That(blocks.TryPushback(departure), Is.False, "the landed plane at the exit goes first, though the other has the lower number");
            Assert.That(blocks.TaxiInLimit(arrival), Is.EqualTo(double.PositiveInfinity), "on to its stand");

            // Once it has passed, the departure pushes back.
            TaxiRoute inRoute = blocks.RouteOf(arrival);
            arrival.Agent.Distance = inRoute.Claims.Max(c => c.To) + inRoute.Release + 1;
            blocks.Begin(planes, false);
            Assert.That(blocks.TryPushback(departure), Is.True);
        }

        [Test]
        public void FacingEachOtherTheLandedPlaneWaitsClearOfTheRunwayWhileTheOtherPasses()
        {
            (Airfield _, TaxiBlocks blocks, Aircraft arrival, Aircraft departure) = HeadOn();
            departure.Phase = FlightPhase.TaxiOut;
            departure.Agent.Distance = 1;
            var planes = new List<Aircraft> { departure, arrival };
            blocks.Begin(planes, false);
            double stop = blocks.RouteOf(arrival).ExitStop;
            Assert.That(blocks.TaxiInLimit(arrival), Is.EqualTo(stop), "it turns off the runway and waits at its exit");
            Assert.That(blocks.HolderOf(blocks.ExitBlock(0)), Is.EqualTo(arrival.Id));
            Assert.That(blocks.Runway(0).IsFree, Is.False, "still turning off");

            arrival.Agent.Distance = stop;
            blocks.Begin(planes, false);
            Assert.That(blocks.Runway(0).IsFree, Is.True, "waiting clear of the runway");
            Assert.That(blocks.TaxiInLimit(arrival), Is.EqualTo(stop), "the departure still holds the taxiway");

            departure.Phase = FlightPhase.Holding;
            blocks.Begin(planes, false);
            Assert.That(blocks.TaxiInLimit(arrival), Is.EqualTo(double.PositiveInfinity), "the departure waits at the holding point, holding no taxiway");
        }

        [Test]
        public void TheRunwaySaysWhenItIsClear()
        {
            Airfield f = Field();
            var blocks = new TaxiBlocks(f);
            AircraftType jet = Jet();
            var planes = new List<Aircraft>();
            blocks.Begin(planes, false);
            RunwayBlock runway = blocks.Runway(0);
            Assert.That(runway.IsFree, Is.True);
            Assert.That(runway.FreeAt(100), Is.EqualTo(100));
            Assert.That(blocks.Runway(1), Is.Null);

            Aircraft rolling = Plane(1, jet, f, 0, FlightPhase.TakeOffRoll);
            rolling.Agent.Speed = 20;
            planes.Add(rolling);
            blocks.Begin(planes, false);
            Assert.That(runway.IsFree, Is.False);
            double expected = (jet.RotationSpeed - 20) / jet.Acceleration;
            Assert.That(runway.FreeAt(100), Is.EqualTo(100 + expected).Within(0.01), "lifting off at its rotation speed");
            Assert.That(runway.IsFreeAt(100, 100 + expected + 1), Is.True);
            Assert.That(runway.IsFreeFor(rolling), Is.True);

            // Two landed planes: the first waits at the exit, the second cannot turn off and holds the runway with no end in sight.
            planes.Clear();
            Aircraft first = Plane(1, jet, f, 0, FlightPhase.TaxiIn);
            first.Agent.Distance = blocks.RouteOf(first).ExitStop * 0.5;
            Aircraft second = Plane(2, Turboprop(), f, 1, FlightPhase.TaxiIn);
            planes.Add(first);
            planes.Add(second);
            blocks.Begin(planes, false);
            Assert.That(blocks.TaxiInLimit(second), Is.EqualTo(0), "the exit is taken: it stays where it is");
            Assert.That(runway.FreeAt(100), Is.EqualTo(double.PositiveInfinity), "a go-around for whoever comes next");
        }

        [Test]
        public void ATaxiRouteAcrossAnotherRunwayWaitsForItToBeClear()
        {
            Airfield f = Field();
            // A short runway across the taxiway west of the stands (the long one is flown).
            f.Runways.Add(new Runway(-400, 60, -400, 260, 10, 30));
            var blocks = new TaxiBlocks(f);
            AircraftType jet = Jet();
            Aircraft departure = Plane(1, jet, f, 0, FlightPhase.AtStand);
            Assert.That(blocks.RouteOf(departure).Claims.Select(c => c.Block), Has.Member(blocks.RunwayBlockIndex(1)), "it crosses the short runway");

            Aircraft other = Plane(2, Turboprop(), f, 3, FlightPhase.LineUp, 0, true, 1);
            var planes = new List<Aircraft> { departure, other };
            blocks.Begin(planes, false);
            Assert.That(blocks.TryPushback(departure), Is.False, "a plane is lining up on the runway it must cross");

            planes.Remove(other);
            blocks.Begin(planes, false);
            Assert.That(blocks.TryPushback(departure), Is.True);
            Assert.That(blocks.Runway(1).IsFree, Is.False, "the crossing plane holds it");
            Assert.That(blocks.Runway(1).FreeAt(0), Is.GreaterThan(0).And.LessThan(double.PositiveInfinity));
        }

        [Test]
        public void TheStepStopsAtTheLimitAndGoesOnWhenItIsLifted()
        {
            var path = new FlightPath(new[] { new FlightPoint(0, 0, 0), new FlightPoint(0, 0, 500) });
            var agent = new FlyingAgent(0, 10);
            for (int i = 0; i < 400; i++) Assert.That(TaxiBlocks.Step(ref agent, path, 100, 0.5, 10, 0.5, 1), Is.False);
            Assert.That(agent.Distance, Is.EqualTo(100), "stopped at the limit");
            Assert.That(agent.Speed, Is.EqualTo(0));
            bool end = false;
            for (int i = 0; i < 400 && !end; i++) end = TaxiBlocks.Step(ref agent, path, double.PositiveInfinity, 0.5, 10, 0.5, 1);
            Assert.That(end, Is.True);
            Assert.That(agent.Distance, Is.EqualTo(500));
        }

        static void Run(AirTraffic traffic, IReadOnlyList<Airfield> fields, IReadOnlyList<AircraftType> types, double seconds, double dt = 0.5, Action<AirTraffic> check = null)
        {
            for (double t = 0; t < seconds; t += dt)
            {
                traffic.Step(dt, fields, types, Bounds);
                check?.Invoke(traffic);
            }
        }

        static bool OnGround(Aircraft a) => !a.Airborne && a.Phase != FlightPhase.Landing && a.Phase != FlightPhase.Climb;

        [Test]
        [Category(TestCategories.Slow)]
        public void ABusyAirportForHoursWithNoPlaneTaxiingThroughAnother()
        {
            var fields = new[] { Field(7, 12, 40) };
            Airfield f = fields[0];
            var types = new[] { Jet(), Turboprop() };
            var traffic = new AirTraffic { Seed = 5 };
            double closest = double.PositiveInfinity;
            string worst = "";
            var takeOffsByHour = new List<long>();
            long lastTakeOffs = 0;
            double nextHour = 3600;
            Run(traffic, fields, types, 24 * 3600, 0.5, t =>
            {
                var ground = t.Aircraft.Where(OnGround).ToList();
                Assert.That(ground.Count(a => a.Phase == FlightPhase.Holding), Is.LessThanOrEqualTo(1), $"at {t.Clock} s: one plane at the holding point");
                for (int i = 0; i < ground.Count; i++)
                {
                    FlightPose p = ground[i].PoseOn(f);
                    for (int j = i + 1; j < ground.Count; j++)
                    {
                        FlightPose q = ground[j].PoseOn(f);
                        double gap = Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Z - q.Z) * (p.Z - q.Z)) - (ground[i].Type.Length + ground[j].Type.Length) * 0.5;
                        if (gap < closest)
                        {
                            closest = gap;
                            worst = $"{t.Clock} s: {ground[i]} and {ground[j]}";
                        }
                    }
                }

                if (t.Clock >= nextHour)
                {
                    takeOffsByHour.Add(t.TakeOffs - lastTakeOffs);
                    lastTakeOffs = t.TakeOffs;
                    nextHour += 3600;
                }
            });

            Assert.That(closest, Is.GreaterThanOrEqualTo(0), "no two planes on the ground ever overlap: " + worst);
            TestContext.WriteLine($"Closest on the ground: {closest:0.#} m beyond touching ({worst}); take-offs by hour: {string.Join(", ", takeOffsByHour)}; {traffic.Landings} landings");
            Assert.That(takeOffsByHour.Skip(1).All(n => n >= 3), Is.True, "departures keep going every hour for a day: no deadlock (" + string.Join(", ", takeOffsByHour) + ")");
            // Without the holding bay (one departure at a time on its way to the holding point) this field sent out about 12.6 an hour.
            Assert.That(takeOffsByHour.Skip(1).Average(), Is.GreaterThanOrEqualTo(15), "the holding bay keeps departures near one per take-off slot");
            Assert.That(traffic.Landings, Is.GreaterThan(24 * 12));
        }

        [Test]
        public void TheGamesAirportsTaxiWithNoPlaneThroughAnother()
        {
            foreach (string id in new[] { "airport.regional", "airport.international" })
            {
                AirportType type = Airports.Type(id);
                Assert.That(type, Is.Not.Null, id);
                var airport = new Airport
                {
                    Number = 3, TypeId = id, Side = 1,
                    Runway = new AirportRunway(0, 0, 63, type.DefaultRunwayM, type.RunwayWidthM, 20, 20),
                };
                Airfield f = airport.ToAirfield();
                var fields = new[] { f };
                var types = new[] { Jet(), Turboprop() };
                var traffic = new AirTraffic { Seed = 8 };
                double closest = double.PositiveInfinity;
                string worst = "";
                Run(traffic, fields, types, 6 * 3600, 0.5, t =>
                {
                    var ground = t.Aircraft.Where(OnGround).ToList();
                    for (int i = 0; i < ground.Count; i++)
                    {
                        FlightPose p = ground[i].PoseOn(f);
                        for (int j = i + 1; j < ground.Count; j++)
                        {
                            FlightPose q = ground[j].PoseOn(f);
                            double gap = Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Z - q.Z) * (p.Z - q.Z)) - (ground[i].Type.Length + ground[j].Type.Length) * 0.5;
                            if (gap < closest)
                            {
                                closest = gap;
                                worst = $"{t.Clock} s: {ground[i]} and {ground[j]}";
                            }
                        }
                    }
                });

                TestContext.WriteLine($"{id}: closest on the ground {closest:0.#} m beyond touching ({worst}); {traffic.TakeOffs} take-offs, {traffic.Landings} landings in 6 h");
                Assert.That(closest, Is.GreaterThanOrEqualTo(0), id + ": " + worst);
                Assert.That(traffic.Landings, Is.GreaterThan(6 * 3), id);
                Assert.That(traffic.TakeOffs, Is.GreaterThanOrEqualTo(traffic.Landings - f.Stands.Count / 2), id + ": departures keep up with the arrivals");
            }
        }

        static byte[] Bytes(AirTraffic t)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream)) t.Write(w);
            return stream.ToArray();
        }

        [Test]
        public void ALoadedBusyAirportTaxiesOnExactlyAsTheSavedOne()
        {
            var fields = new[] { Field(7, 8, 30) };
            var types = new[] { Jet(), Turboprop() };
            var a = new AirTraffic { Seed = 11 };
            bool waiting = false;
            // Save at a moment when someone is waiting for a block: to push back or at the exit.
            Run(a, fields, types, 3 * 3600, 0.5, t =>
            {
                if (waiting) return;
                waiting = t.Clock > 3600 && t.Aircraft.Any(p =>
                    (p.Phase == FlightPhase.AtStand && p.Wait < -5) ||
                    (p.Phase == FlightPhase.TaxiIn && p.Taxi != null && Math.Abs(p.Agent.Distance - p.Taxi.ExitStop) < 1e-6));
            });
            Assert.That(waiting, Is.True, "some plane waited for a block");
            byte[] saved = Bytes(a);
            var b = new AirTraffic();
            using (var r = new BinaryReader(new MemoryStream(saved))) b.Read(r, AirTraffic.FormatVersion);
            Run(a, fields, types, 3600);
            Run(b, fields, types, 3600);
            Assert.That(Bytes(b), Is.EqualTo(Bytes(a)));
        }

        [Test]
        public void TheCostOfSeveralBusyAirports()
        {
            // Four international airports, each 20 stands and 36 movements an hour, half an hour at the game's 30 steps a second.
            var fields = Enumerable.Range(0, 4).Select(i =>
            {
                Airfield f = Field(10 + i, 20, 36);
                return f;
            }).ToArray();
            var types = new[] { Jet(), Turboprop() };
            var traffic = new AirTraffic { Seed = 1 };
            const double dt = 1.0 / 30;
            Run(traffic, fields, types, 1800, 0.5); // fill the stands first
            int steps = 1800 * 30;
            var watch = Stopwatch.StartNew();
            int most = 0;
            for (int i = 0; i < steps; i++)
            {
                traffic.Step(dt, fields, types, Bounds);
                most = Math.Max(most, traffic.Aircraft.Count);
            }

            watch.Stop();
            double perStep = watch.Elapsed.TotalMilliseconds / steps;
            TestContext.WriteLine($"{most} planes at most at 4 airports: {perStep * 1000:0.#} µs a step ({steps} steps, {watch.Elapsed.TotalSeconds:0.#} s)");
            Assert.That(perStep, Is.LessThan(2.0), "well under a frame's share");
        }
    }
}
