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
    /// Holding stacks and go-arounds (issue #955): arrivals that cannot be
    /// sequenced wait in racetracks beyond the map's edge along their route,
    /// 300 m apart, the lowest leaving first; a landing plane whose runway is
    /// not clear in time goes around and joins the sequence again. Saving,
    /// determinism and the cost with several busy airports.
    /// </summary>
    public class ArrivalHoldingTests
    {
        static readonly FlightBounds Bounds = new FlightBounds(-2000, -2000, 2000, 2000);

        static AircraftType Jet(uint key = 1) => new AircraftType { Key = key, FullId = "test/jet" };

        static AircraftType Turboprop(uint key = 2) => new AircraftType
        {
            Key = key, FullId = "test/turboprop", Wingspan = 27, Length = 27, TopSpeed = 510 / 3.6, Acceleration = 2.2, NoiseDb = 115, TurnaroundSeconds = 1200,
        };

        /// <summary>A 3 km runway along X at 10 m, stands north of it, a taxiway between, routes every way.</summary>
        static Airfield Field(long id = 7, double movementsPerHour = 12, int stands = 4, double x0 = 0, double z0 = 0)
        {
            var f = new Airfield(id);
            f.Runways.Add(new Runway(x0 - 1500, z0, x0 + 1500, z0, 10));
            for (int i = 0; i < stands; i++) f.Stands.Add(new Stand(x0 - 50 * (stands - 1) + 100 * i, 10, z0 + 300, 0));
            f.Taxiway.Add(new FlightPoint(x0 - 1400, 10, z0 + 150));
            f.Taxiway.Add(new FlightPoint(x0 + 1400, 10, z0 + 150));
            f.RouteBearings.AddRange(new[] { 0.0, 90.0, 180.0, 270.0 });
            f.MovementsPerHour = movementsPerHour;
            return f;
        }

        /// <summary>Twice as many arrivals as the runway lands, and stands enough for them.</summary>
        static Airfield Busy(long id = 7) => Field(id, 120, 16);

        sealed class Blocked : IRunwayOccupancy
        {
            public double Until;

            public double ClearAt(long airfieldId, int runway, double clock) => clock < Until ? Until : clock;

            public bool MayCross(long airfieldId, int runway, double clock) => clock >= Until;

            public bool InUse(long airfieldId, int runway) => false;
        }

        static void Run(AirTraffic traffic, IReadOnlyList<Airfield> fields, IReadOnlyList<AircraftType> types, double seconds, double dt = 0.5,
            Action<AirTraffic> check = null, FlightBounds? bounds = null)
        {
            for (double t = 0; t < seconds; t += dt)
            {
                traffic.Step(dt, fields, types, bounds ?? Bounds);
                check?.Invoke(traffic);
            }
        }

        static byte[] Bytes(AirTraffic t)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream)) t.Write(w);
            return stream.ToArray();
        }

        static bool OutsideTheMap(double x, double z) => Math.Max(Math.Abs(x), Math.Abs(z)) > 2000;

        [Test]
        public void TheRacetrackIsBeyondTheEdgeAndStartsWhereTheApproachDoes()
        {
            Airfield f = Field();
            Runway r = f.Runways[0];
            for (double bearing = 0; bearing < 360; bearing += 45)
            {
                FlightPath track = Holding.Racetrack(r, bearing, Bounds);
                for (double s = 0; s <= track.Length; s += 50)
                {
                    FlightPoint p = track.PointAt(s);
                    Assert.That(OutsideTheMap(p.X, p.Z), Is.True, $"from {bearing}° at {s} m: {p}");
                    Assert.That(p.Y, Is.EqualTo(10 + FlightPlans.RouteHeightM).Within(1e-6));
                }

                Assert.That(track.End, Is.EqualTo(track.Start), "a closed loop");
                Assert.That(track.Length, Is.EqualTo(2 * Holding.LegM + 2 * Math.PI * FlightPlans.AirTurnRadiusM).Within(0.01 * track.Length));
                FlightPath approach = FlightPlans.Approach(f, r, true, bearing, Bounds);
                Assert.That(approach.Start, Is.EqualTo(track.Start), $"from {bearing}°: planes leave the stack onto the approach at its fix");
                // At the fix it heads in, towards the airport, and turns right.
                double inbound = (bearing + 180) * Math.PI / 180;
                double yaw = track.Sample(1).Yaw;
                Assert.That(Math.Abs(Math.IEEERemainder(yaw - inbound, 2 * Math.PI)), Is.LessThan(0.15), $"from {bearing}°");
                double later = track.Sample(FlightPlans.AirTurnRadiusM).Yaw;
                Assert.That(Math.IEEERemainder(later - yaw, 2 * Math.PI), Is.GreaterThan(0.3), "a right turn, clockwise");
            }

            Assert.That(Holding.LevelHeight(r, 2) - Holding.LevelHeight(r, 1), Is.EqualTo(300).Within(1e-9));
            Assert.That(Holding.LevelHeight(r, 0), Is.EqualTo(Holding.BaseHeight(r)));
        }

        [Test]
        public void ABusyAirportHoldsArrivalsInStacksAndTheLowestLeavesFirst()
        {
            var fields = new[] { Busy() };
            var types = new[] { Jet(), Turboprop() };
            var traffic = new AirTraffic { Seed = 4 };
            var before = new Dictionary<int, (FlightPhase phase, int level, bool lowest)>();
            long landings = 0;
            double lastTouchdown = double.NegativeInfinity, closest = double.PositiveInfinity;
            int mostWaiting = 0, released = 0;
            bool settledAtLevels = false;
            Runway r = fields[0].Runways[0];
            Run(traffic, fields, types, 3 * 3600, 0.5, t =>
            {
                if (t.Landings != landings)
                {
                    landings = t.Landings;
                    closest = Math.Min(closest, t.Clock - lastTouchdown);
                    lastTouchdown = t.Clock;
                }

                List<Aircraft> waiting = t.Aircraft.Where(a => a.Phase == FlightPhase.Stack).ToList();
                mostWaiting = Math.Max(mostWaiting, waiting.Count);
                foreach (IGrouping<double, Aircraft> stack in waiting.GroupBy(a => a.RouteBearing))
                {
                    List<int> levels = stack.Select(a => a.HoldLevel).ToList();
                    Assert.That(levels.Distinct().Count(), Is.EqualTo(levels.Count), $"at {t.Clock} s: one plane to a level");
                    Assert.That(levels.Count, Is.LessThanOrEqualTo(Holding.MaxLevels));
                    List<Aircraft> level = stack.Where(a => Math.Abs(a.HoldHeight - Holding.LevelHeight(r, a.HoldLevel)) < 1e-6).ToList();
                    if (level.Count >= 2)
                    {
                        settledAtLevels = true;
                        foreach (Aircraft a in level)
                        {
                            foreach (Aircraft b in level)
                            {
                                double apart = Math.Abs(a.PoseOn(fields[0]).Y - b.PoseOn(fields[0]).Y);
                                Assert.That(apart, Is.EqualTo(300 * Math.Abs(a.HoldLevel - b.HoldLevel)).Within(1e-6));
                            }
                        }
                    }
                }

                foreach (Aircraft a in waiting)
                {
                    FlightPose p = a.PoseOn(fields[0]);
                    Assert.That(OutsideTheMap(p.X, p.Z), Is.True, $"at {t.Clock} s: {a} holds beyond the edge");
                }

                foreach (Aircraft a in t.Aircraft)
                {
                    if (before.TryGetValue(a.Id, out var was) && was.phase == FlightPhase.Stack && a.Phase == FlightPhase.Approach)
                    {
                        released++;
                        Assert.That(was.level, Is.EqualTo(0), $"at {t.Clock} s: {a} left from the lowest level");
                        Assert.That(was.lowest, Is.True, $"at {t.Clock} s: {a} was the lowest of its stack");
                    }
                }

                before.Clear();
                foreach (Aircraft a in waiting)
                {
                    bool lowest = waiting.All(b => b == a || b.RouteBearing != a.RouteBearing || b.HoldLevel > a.HoldLevel);
                    before[a.Id] = (a.Phase, a.HoldLevel, lowest);
                }

                foreach (Aircraft a in t.Aircraft.Where(a => a.Phase != FlightPhase.Stack)) before[a.Id] = (a.Phase, 0, false);
            });

            Assert.That(mostWaiting, Is.GreaterThanOrEqualTo(2), "arrivals came faster than the runway lands them");
            Assert.That(released, Is.GreaterThan(5), "and left their stacks in turn");
            Assert.That(settledAtLevels, Is.True);
            Assert.That(closest, Is.GreaterThan(90), "landings still well apart");
            Assert.That(traffic.Landings, Is.GreaterThan(30), "the runway keeps landing about 30 an hour");
            Assert.That(traffic.GoArounds, Is.EqualTo(0), "a clear runway sends nobody round");
        }

        [Test]
        public void ARunwayNotClearInTimeSendsTheLandingPlaneAroundAndItLandsLater()
        {
            var fields = new[] { Field() };
            var types = new[] { Jet() };
            var block = new Blocked { Until = 3600 };
            var traffic = new AirTraffic { Seed = 2, RunwayOccupancy = block };
            int first = -1;
            bool checkedPath = false;
            Run(traffic, fields, types, 3600, 0.5, t =>
            {
                Assert.That(t.Landings, Is.EqualTo(0), $"at {t.Clock} s: nobody lands on a blocked runway");
                foreach (Aircraft a in t.Aircraft)
                {
                    if (a.Phase != FlightPhase.GoAround) continue;
                    if (first < 0) first = a.Id;
                    if (checkedPath) continue;
                    checkedPath = true;
                    FlightPath p = a.Path;
                    for (double s = 100; s < p.Length; s += 100)
                    {
                        Assert.That(p.PointAt(s).Y, Is.GreaterThanOrEqualTo(p.PointAt(s - 100).Y - 1e-6), "it climbs away");
                    }

                    FlightPoint join = Holding.JoinPoint(fields[0].Runways[0], a.RouteBearing, Bounds);
                    Assert.That(p.End.GroundDistanceTo(join), Is.LessThan(1e-6), "back to its stack");
                    Assert.That(p.End.Y, Is.EqualTo(Holding.BaseHeight(fields[0].Runways[0])).Within(1e-6));
                    Assert.That(p.Start.Y, Is.LessThan(10 + 200), "from low on the final approach");
                }
            });

            Assert.That(traffic.GoArounds, Is.GreaterThan(0));
            Assert.That(first, Is.GreaterThan(0));
            bool firstLanded = false;
            Run(traffic, fields, types, 2 * 3600, 0.5, t =>
            {
                foreach (Aircraft a in t.Aircraft)
                {
                    if (a.Id == first && a.Phase == FlightPhase.Landing) firstLanded = true;
                }
            });

            Assert.That(traffic.Landings, Is.GreaterThan(0), "once clear, planes land again");
            Assert.That(firstLanded, Is.True, "the plane that went around came back and landed");
        }

        [Test]
        public void APlaneOnTheRunwayKeepsItUntilItIsOff()
        {
            Airfield f = Field();
            Runway r = f.Runways[0];
            AircraftType jet = Jet();
            var landing = new Aircraft { Type = jet, Phase = FlightPhase.Landing, Path = FlightPlans.Landing(r, true, jet), Agent = new FlyingAgent(0, jet.ApproachSpeed) };
            Assert.That(GoAround.SecondsToClear(landing), Is.GreaterThan(GoAround.VacateS + 10), "a landing run of over a kilometre still to go");
            var rolling = new Aircraft { Type = jet, Phase = FlightPhase.TakeOffRoll, Path = FlightPlans.TakeOffRoll(r, true, jet), Agent = new FlyingAgent(0, 0) };
            Assert.That(GoAround.SecondsToClear(rolling), Is.InRange(30, 60));
            var parked = new Aircraft { Type = jet, Phase = FlightPhase.AtStand };
            Assert.That(GoAround.SecondsToClear(parked), Is.EqualTo(0));

            FlightPath approach = FlightPlans.Approach(f, r, true, 270, Bounds);
            var arriving = new Aircraft { Type = jet, Phase = FlightPhase.Approach, Path = approach, Agent = new FlyingAgent(approach.Length - 500, 70) };
            Assert.That(GoAround.Decide(arriving, 100, 100), Is.False, "clear now");
            Assert.That(GoAround.Decide(arriving, 100, 105), Is.False, "clear before touchdown, 7 s away");
            Assert.That(GoAround.Decide(arriving, 100, 110), Is.True, "clear only after touchdown");
            arriving.Agent = new FlyingAgent(approach.Length - 5000, 70);
            Assert.That(GoAround.Decide(arriving, 100, double.PositiveInfinity), Is.False, "too far out to decide yet");
        }

        [Test]
        public void ASaveMidHoldAndGoAroundFliesOnAlike()
        {
            var fields = new[] { Busy() };
            var types = new[] { Jet(), Turboprop() };
            var a = new AirTraffic { Seed = 6, RunwayOccupancy = new Blocked { Until = 2400 } };
            Run(a, fields, types, 2700);
            Assert.That(a.GoArounds, Is.GreaterThan(0));
            Assert.That(a.Aircraft.Any(p => p.Phase == FlightPhase.Stack), Is.True);
            byte[] saved = Bytes(a);
            var b = new AirTraffic { RunwayOccupancy = new Blocked { Until = 2400 } };
            using (var r = new BinaryReader(new MemoryStream(saved))) b.Read(r, AirTraffic.FormatVersion);
            Assert.That(Bytes(b), Is.EqualTo(saved));
            Run(a, fields, types, 1800);
            Run(b, fields, types, 1800);
            Assert.That(Bytes(b), Is.EqualTo(Bytes(a)));

            var c = new AirTraffic { Seed = 6, RunwayOccupancy = new Blocked { Until = 2400 } };
            Run(c, fields, types, 4500);
            Assert.That(Bytes(c), Is.EqualTo(Bytes(a)), "the same city flies the same");
        }

        [Test]
        public void ASaveOfTheFirstLayoutStillLoads()
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true))
            {
                w.Write(12.5); // clock
                w.Write(3); // next id
                w.Write(9u); // seed
                w.Write(1L); // take-offs
                w.Write(2L); // landings
                w.Write(0); // airports
                w.Write(1); // planes
                w.Write(2); // id
                w.Write(1u); // type
                w.Write(7L); // airport
                w.Write(0); // runway
                w.Write(true); // from A
                w.Write(1); // stand
                w.Write(90.0); // route
                w.Write((byte)FlightPhase.Approach);
                w.Write(100.0); // distance
                w.Write(80.0); // speed
                w.Write(0.0); // wait
            }

            stream.Position = 0;
            var t = new AirTraffic();
            using (var r = new BinaryReader(stream)) t.Read(r, 1);
            Assert.That(t.Aircraft.Count, Is.EqualTo(1));
            Assert.That(t.Aircraft[0].HoldLevel, Is.EqualTo(0));
            Assert.That(t.Aircraft[0].Missed, Is.EqualTo(0));
            Assert.That(t.GoArounds, Is.EqualTo(0));
            Assert.That(t.Landings, Is.EqualTo(2));
        }

        [Test]
        public void SeveralBusyAirportsCostLittleAStep()
        {
            // Six airports, each with twice the arrivals its runway lands, on a 40 km map.
            var bounds = new FlightBounds(-20000, -20000, 20000, 20000);
            var fields = new List<Airfield>();
            for (int i = 0; i < 6; i++) fields.Add(Field(100 + i, 120, 24, -15000 + 6000 * i, 4000 * (i % 3 - 1)));
            var types = new[] { Jet(), Turboprop() };
            var traffic = new AirTraffic { Seed = 1, RunwayOccupancy = new Blocked { Until = 1800 } };
            Run(traffic, fields, types, 1800, 0.5, null, bounds); // warm up: stacks and go-arounds
            const int steps = 7200;
            var watch = Stopwatch.StartNew();
            Run(traffic, fields, types, steps * 0.5, 0.5, null, bounds);
            watch.Stop();
            double perStepMs = watch.Elapsed.TotalMilliseconds / steps;
            int waiting = traffic.Aircraft.Count(a => a.Phase == FlightPhase.Stack);
            TestContext.WriteLine($"{traffic.Aircraft.Count} planes, {waiting} holding, {traffic.GoArounds} go-arounds, {traffic.Landings} landings: {perStepMs:0.000} ms a step");
            Assert.That(traffic.Landings, Is.GreaterThan(100));
            Assert.That(perStepMs, Is.LessThan(5), "well under a frame");
        }
    }
}
