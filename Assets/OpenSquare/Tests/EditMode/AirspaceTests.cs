using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The airspace between airports (issue #955): two airports' approach and
    /// climb paths that cross are kept apart by height levels or by time
    /// slots, departures wait at the holding point and arrivals off the map
    /// until a slot is free; balloons and helicopters keep out of the paths or
    /// cross at another height, or wait; the same result in any order; and
    /// what it costs with several airports.
    /// </summary>
    public class AirspaceTests
    {
        static readonly FlightBounds Bounds = new FlightBounds(-4000, -4000, 4000, 4000);

        static AircraftType Jet(uint key = 1) => new AircraftType { Key = key, FullId = "test/jet" };

        /// <summary>A 3 km runway along X at z -2 500, 10 m up, stands north of it, air routes every way.</summary>
        static Airfield West(long id = 1)
        {
            var f = new Airfield(id);
            f.Runways.Add(new Runway(-3500, -2500, -500, -2500, 10));
            for (int i = 0; i < 10; i++) f.Stands.Add(new Stand(-2500 + i * 100, 10, -2200, 0));
            f.Taxiway.Add(new FlightPoint(-3400, 10, -2350));
            f.Taxiway.Add(new FlightPoint(-600, 10, -2350));
            f.RouteBearings.AddRange(new[] { 0.0, 90.0, 180.0, 270.0 });
            f.MovementsPerHour = 40;
            return f;
        }

        /// <summary>A 3 km runway along Z at x 2 500, 30 m up, stands east of it, air routes every way.</summary>
        static Airfield East(long id = 2)
        {
            var f = new Airfield(id);
            f.Runways.Add(new Runway(2500, -1500, 2500, 1500, 30));
            for (int i = 0; i < 10; i++) f.Stands.Add(new Stand(2800, 30, -450 + i * 100, Math.PI / 2));
            f.Taxiway.Add(new FlightPoint(2650, 30, -1400));
            f.Taxiway.Add(new FlightPoint(2650, 30, 1400));
            f.RouteBearings.AddRange(new[] { 0.0, 90.0, 180.0, 270.0 });
            f.MovementsPerHour = 40;
            return f;
        }

        static AirspaceBook Book(params Airfield[] fields)
        {
            var book = new AirspaceBook();
            book.Update(fields, Bounds);
            return book;
        }

        /// <summary>The height of a path's levelled line at the point nearest (x, z) on the ground.</summary>
        static double HeightOver(FlightPath path, double x, double z)
        {
            var line = new List<FlightPoint>();
            for (int i = 0; i < path.Count; i++) line.Add(path[i]);
            FlightPlans.Nearest(line, new FlightPoint(x, 0, z), out int piece, out double t);
            return FlightPoint.Lerp(path[piece], path[piece + 1], t).Y;
        }

        [Test]
        public void CrossingPathsAreKeptApartByHeightOrTimed()
        {
            AirspaceBook book = Book(West(), East());
            Assert.That(book.Paths.Count, Is.EqualTo(2 * (1 * 2 * 4 * 2)), "each runway, each way, each route, approach and climb");
            Assert.That(book.Crossings, Is.Not.Empty, "the two airports' paths cross");
            Assert.That(book.Crossings.Count(c => c.Separation == AirspaceSeparation.Height), Is.GreaterThan(0));
            Assert.That(book.Crossings.Count(c => c.Separation == AirspaceSeparation.Timed), Is.GreaterThan(0));
            Assert.That(book.Paths.Any(p => p.LevelCount > 0), Is.True, "some paths are given height levels");
            foreach (AirspaceCrossing c in book.Crossings)
            {
                AirspacePath p = book.Paths[c.P], q = book.Paths[c.Q];
                Assert.That(p.Key.AirfieldId, Is.Not.EqualTo(q.Key.AirfieldId), "an airport's own paths are its runway's to sequence");
                if (c.Separation != AirspaceSeparation.Height) continue;
                Assert.That(Math.Abs(c.HeightP - c.HeightQ), Is.GreaterThanOrEqualTo(AirspaceBook.LevelStepM - 1e-6), c.ToString());
                // As flown: the levelled lines themselves, where they cross.
                double hp = HeightOver(p.Path, c.X, c.Z), hq = HeightOver(q.Path, c.X, c.Z);
                Assert.That(Math.Abs(hp - hq), Is.GreaterThanOrEqualTo(AirspaceBook.LevelStepM - 5), c.ToString());
            }

            foreach (AirspacePath p in book.Paths)
            {
                // The final approach and the start of a climb are never moved.
                for (int i = 0; i < p.Raw.Count; i++)
                {
                    FlightPoint raw = p.Raw[i];
                    double r = p.RAt(p.Raw.DistanceAt(i), p.Raw.Length, p.RLift);
                    bool fixedPart = p.Departure ? raw.Y < p.Elevation + AirspaceBook.MinLevelM : r <= p.RFix;
                    Assert.That(p.Level(r, raw.Y, out double y), Is.True, $"{p} at r {r:0}: flyable");
                    if (fixedPart) Assert.That(y, Is.EqualTo(raw.Y).Within(1e-6), $"{p} at r {r:0}");
                }

                // Levels stay between the least height and two steps over the air route.
                for (int i = 0; i < p.Path.Count; i++)
                {
                    Assert.That(p.Path[i].Y, Is.LessThanOrEqualTo(p.Elevation + FlightPlans.RouteHeightM + AirspaceBook.MaxRaiseM + 1e-6), p.ToString());
                }
            }

            // One airport alone has nothing to cross: its paths fly as they are.
            AirspaceBook alone = Book(West());
            Assert.That(alone.Crossings, Is.Empty);
            Assert.That(alone.Paths.All(p => ReferenceEquals(p.Path, p.Raw)), Is.True);
        }

        [Test]
        public void TwoAirportsNeverPutTwoPlanesAtOneCrossingTogether()
        {
            var fields = new[] { West(), East() };
            var types = new[] { Jet() };
            var traffic = new AirTraffic { Seed = 5 };
            int closeCalls = 0, mostSlots = 0;
            long departuresHeld = 0;
            var holdingSince = new Dictionary<int, double>();
            for (double t = 0; t < 6 * 3600; t += 1)
            {
                traffic.Step(1, fields, types, Bounds);
                mostSlots = Math.Max(mostSlots, traffic.Airspace.SlotCount);
                var up = traffic.Aircraft.Where(a => a.Airborne && a.Path != null).ToList();
                for (int i = 0; i < up.Count; i++)
                {
                    FlightPose pi = up[i].PoseOn(fields.First(f => f.Id == up[i].AirfieldId));
                    for (int j = i + 1; j < up.Count; j++)
                    {
                        if (up[i].AirfieldId == up[j].AirfieldId) continue;
                        FlightPose pj = up[j].PoseOn(fields.First(f => f.Id == up[j].AirfieldId));
                        double dx = pi.X - pj.X, dz = pi.Z - pj.Z;
                        if (dx * dx + dz * dz > 300 * 300) continue;
                        closeCalls++;
                        Assert.That(Math.Abs(pi.Y - pj.Y), Is.GreaterThanOrEqualTo(AirspaceBook.LevelStepM - 10),
                            $"at {traffic.Clock} s: {up[i]} and {up[j]} pass {Math.Sqrt(dx * dx + dz * dz):0} m apart on the ground");
                    }
                }

                foreach (Aircraft a in traffic.Aircraft)
                {
                    if (a.Phase == FlightPhase.Holding)
                    {
                        if (!holdingSince.ContainsKey(a.Id)) holdingSince[a.Id] = traffic.Clock;
                        else if (traffic.Clock - holdingSince[a.Id] > FlightPlans.DepartureSpacingS + FlightPlans.ArrivalGapS + 30) departuresHeld++;
                    }
                    else holdingSince.Remove(a.Id);
                }
            }

            TestContext.Out.WriteLine($"take-offs {traffic.TakeOffs}, landings {traffic.Landings}, passes over or under {closeCalls}, most slots {mostSlots}, seconds held {departuresHeld}");
            Assert.That(traffic.TakeOffs, Is.GreaterThan(20));
            Assert.That(traffic.Landings, Is.GreaterThan(20));
            Assert.That(mostSlots, Is.GreaterThan(0), "planes book slots at the timed crossings");
            Assert.That(closeCalls, Is.GreaterThan(0), "planes did pass over and under each other, a level apart");
        }

        [Test]
        public void ADepartureWaitsAtTheHoldingPointForABookedSlot()
        {
            AirspaceBook book = Book(West(), East());
            AircraftType jet = Jet();
            AirspaceCrossing timed = book.Crossings.First(c => c.Separation == AirspaceSeparation.Timed && (book.Paths[c.P].Departure || book.Paths[c.Q].Departure));
            AirspacePath climb = book.Paths[timed.P].Departure ? book.Paths[timed.P] : book.Paths[timed.Q];
            AirspacePath other = ReferenceEquals(climb, book.Paths[timed.P]) ? book.Paths[timed.Q] : book.Paths[timed.P];
            double rClimb = book.RAtCrossing(climb, book.Crossings.ToList().IndexOf(timed));
            double rOther = book.RAtCrossing(other, book.Crossings.ToList().IndexOf(timed));

            // The other airport's plane is at the crossing 100 s from now.
            double now = 1000, liftOff = now + 60;
            double climbAt = AirspaceBook.ClimbSeconds(rClimb - AirspaceBook.LiftOffR(jet), jet.RotationSpeed, jet.ClimbSpeed, FlightPlans.AirAccel);
            Assert.That(book.DepartureClear(climb.Key, liftOff, jet), Is.True, "nothing booked yet");
            double otherAt = liftOff + climbAt;
            book.Clear(other.Key, otherAt, rOther, jet.ClimbSpeed, jet, owner: 99);
            Assert.That(book.SlotCount, Is.GreaterThan(0));
            Assert.That(book.DepartureClear(climb.Key, liftOff, jet), Is.False, "it would be at the crossing with the other airport's plane");
            Assert.That(book.DepartureClear(climb.Key, liftOff + 2 * AirspaceBook.SlotHalfS + 1, jet), Is.True, "a little later it is clear");

            // Its own airport's planes are its runway's to space, not the airspace's.
            var own = new AirspacePathKey(climb.Key.AirfieldId, climb.Key.Runway, climb.Key.FromA, false, climb.Key.Bearing / 1000.0);
            book.ClearSlots();
            AirspacePath ownApproach = book.Find(own);
            if (ownApproach != null) book.Clear(own, liftOff, 5000, jet.ClimbSpeed, jet, owner: 7);
            Assert.That(book.DepartureClear(climb.Key, liftOff, jet), Is.True);
        }

        /// <summary>A balloon that goes up straight from its field in calm air.</summary>
        static AirTourType Balloon(float cruise) => new AirTourType
        {
            Id = "test.balloon", Name = "Balloon", Kind = AirTourKind.Balloon, Craft = 1, Seats = 8, FlightMinutes = 60,
            LaunchMinutes = new[] { 7 * 60 }, CruiseAltitude = cruise,
        };

        static AirTourFlight Calm => new AirTourFlight { LaunchMs = 7 * 3_600_000L, LaunchSeconds = 100, Craft = 0, Passengers = 4, WindFrom = 270, WindSpeed = 0 };

        /// <summary>The lowest protected path near (x, z), metres above sea level; +inf for none.</summary>
        static double LowestNear(AirspaceBook book, double x, double z)
        {
            var heights = new List<double>();
            book.HeightsNear(x, z, AirspaceBook.LateralM, heights);
            return heights.Count == 0 ? double.PositiveInfinity : heights.Min();
        }

        [Test]
        public void ABalloonUnderAnApproachIsGivenAHeightOrWaits()
        {
            AirspaceBook book = Book(West());
            // A field under a path flying 500 to 900 m up: the balloon would cruise at the planes' height.
            FlightPoint high = default, low = default;
            bool foundHigh = false, foundLow = false;
            foreach (AirspacePath p in book.Paths)
            {
                for (int i = 0; i < p.Path.Count; i++)
                {
                    FlightPoint pt = p.Path[i];
                    double lowest = LowestNear(book, pt.X, pt.Z);
                    if (!foundHigh && lowest >= 500 && lowest <= 900)
                    {
                        high = pt;
                        foundHigh = true;
                    }

                    if (!foundLow && lowest >= 60 && lowest <= 300)
                    {
                        low = pt;
                        foundLow = true;
                    }
                }
            }

            Assert.That(foundHigh && foundLow, Is.True);
            double under = LowestNear(book, high.X, high.Z);
            AirTourType balloon = Balloon((float)under);
            Assert.That(AirTourAirspace.Clear(book, balloon, Calm, (float)high.X, 0f, (float)high.Z, 600, out float cruise), Is.True);
            Assert.That(cruise, Is.GreaterThan(0f), "given another height");
            Assert.That(cruise, Is.LessThanOrEqualTo(under - AirspaceBook.LevelStepM + 0.01), "under the planes by a level all the way up");
            Assert.That(cruise, Is.GreaterThanOrEqualTo(AirTourAirspace.MinCruiseM));

            // Flown with that height, every point of the flight keeps a level from the paths near it.
            AirTourFlight f = Calm;
            f.Cruise = cruise;
            var heights = new List<double>();
            for (int k = 0; k <= 200; k++)
            {
                long at = f.LaunchMs + k * balloon.FlightMs / 200;
                AirTourPath.At(balloon, f, (float)high.X, (float)high.Z, at, f.LaunchSeconds + k * 3.0, out float x, out float h, out float z, out _);
                heights.Clear();
                book.HeightsNear(x, z, AirspaceBook.LateralM, heights);
                foreach (double planes in heights) Assert.That(Math.Abs(h - planes), Is.GreaterThanOrEqualTo(AirspaceBook.LevelStepM - 0.5), $"at {k / 2.0} %");
            }

            // Its own height when that is clear: far from every path.
            Assert.That(AirTourAirspace.Clear(book, balloon, Calm, 3900f, 0f, 3900f, 600, out float free), Is.True);
            Assert.That(free, Is.EqualTo(0f));

            // Under the final approach no height is clear of it on the way up: the round waits.
            Assert.That(AirTourAirspace.Clear(book, Balloon(450), Calm, (float)low.X, 0f, (float)low.Z, 600, out _), Is.False);
            Assert.That(AirTourSlot.Plan(Balloon(450), 0, 10, 0, FlightVerdict.Airspace).Passengers, Is.EqualTo(0));
            Assert.That(AirTourWeather.Describe(FlightVerdict.Airspace), Is.Not.EqualTo(AirTourWeather.Describe(FlightVerdict.NoPassengers)));
        }

        [Test]
        public void ABalloonDriftingAcrossAnApproachIsKeptALevelAway()
        {
            AirspaceBook book = Book(West(), East());
            AirTourType balloon = Balloon(450);
            int given = 0, waits = 0;
            for (int wind = 0; wind < 360; wind += 30)
            {
                var f = new AirTourFlight { LaunchMs = 7 * 3_600_000L, LaunchSeconds = 100, Craft = 0, Passengers = 4, WindFrom = wind, WindSpeed = 6 };
                if (!AirTourAirspace.Clear(book, balloon, f, 0f, 0f, -1000f, 900, out float cruise))
                {
                    waits++;
                    continue;
                }

                if (cruise > 0f) given++;
                f.Cruise = cruise;
                var heights = new List<double>();
                for (int k = 1; k < 100; k++)
                {
                    long at = f.LaunchMs + k * balloon.FlightMs / 100;
                    AirTourPath.At(balloon, f, 0f, -1000f, at, f.LaunchSeconds + k * 9.0, out float x, out float h, out float z, out _);
                    heights.Clear();
                    book.HeightsNear(x, z, AirspaceBook.LateralM * 0.9, heights);
                    foreach (double planes in heights) Assert.That(Math.Abs(h - planes), Is.GreaterThanOrEqualTo(AirspaceBook.LevelStepM - 20), $"wind from {wind}°, at {k} %");
                }
            }

            TestContext.Out.WriteLine($"given a height {given}, waited {waits} of 12 winds");
        }

        /// <summary>Walks a route's legs every 25 m, giving each cell crossed (pad cells left out).</summary>
        static IEnumerable<(int cx, int cz)> Cells(HeliAirspace space, HeliRoute route, HeliPad a, HeliPad b)
        {
            space.Cell(a.X, a.Z, out int ax, out int az);
            space.Cell(b.X, b.Z, out int bx, out int bz);
            for (int i = 1; i < route.Points.Count; i++)
            {
                (float x0, float z0) = route.Points[i - 1];
                (float x1, float z1) = route.Points[i];
                double length = Math.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0));
                int steps = Math.Max(1, (int)Math.Ceiling(length / 25));
                for (int s = 0; s <= steps; s++)
                {
                    space.Cell(x0 + (x1 - x0) * s / steps, z0 + (z1 - z0) * s / steps, out int cx, out int cz);
                    if (Math.Max(Math.Abs(cx - ax), Math.Abs(cz - az)) <= HeliCorridors.PadCells) continue;
                    if (Math.Max(Math.Abs(cx - bx), Math.Abs(cz - bz)) <= HeliCorridors.PadCells) continue;
                    yield return (cx, cz);
                }
            }
        }

        [Test]
        public void AHelicopterLineKeepsOutOfThePathsOrCrossesThemAtAnotherHeight()
        {
            AirspaceBook book = Book(West(), East());
            var space = new HeliAirspace(-4000, -4000, 4000, 4000);
            book.MarkPlanePaths(space, (x, z) => 0f);
            space.Finish(1f);
            int detours = 0, high = 0;
            for (float z = -3800; z <= 3800; z += 400)
            {
                var a = new HeliPad { Id = 1, X = -3800, Z = z, Passengers = true };
                var b = new HeliPad { Id = 2, X = 3800, Z = -z, Passengers = true };
                HeliRoute route = HeliCorridors.Plan(space, a, b, new HelicopterRules { NoCorridor = HeliOverflight.Refuse });
                Assert.That(route.Ok, Is.True, "plane paths alone never refuse a line: it can cross them higher");
                if (route.Points.Count > 2) detours++;
                if (route.High) high++;
                foreach ((int cx, int cz) in Cells(space, route, a, b))
                {
                    if (!space.PlanePath(cx, cz, out float lowest, out float highest)) continue;
                    bool apart = lowest >= route.CruiseM + AirspaceBook.LevelStepM - 1e-3 || highest <= route.CruiseM - AirspaceBook.LevelStepM + 1e-3;
                    Assert.That(apart, Is.True, $"pads at z {z}: cell ({cx}, {cz}) has planes {lowest:0} to {highest:0} m, the line cruises at {route.CruiseM:0} m");
                }
            }

            TestContext.Out.WriteLine($"detours {detours}, higher {high}");
            Assert.That(detours + high, Is.GreaterThan(0), "some lines had to keep out of the planes' way");

            // No airports: the plan is as it was.
            var empty = new HeliAirspace(-4000, -4000, 4000, 4000);
            empty.Finish(1f);
            HeliRoute straight = HeliCorridors.Plan(empty, new HeliPad { X = -3800, Z = 0 }, new HeliPad { X = 3800, Z = 0 }, null);
            Assert.That(straight.Points.Count, Is.EqualTo(2));
            Assert.That(straight.High, Is.False);
            Assert.That(straight.CruiseM, Is.EqualTo(HeliFlights.CruiseHeightM));
        }

        static string Describe(AirspaceBook book)
        {
            using var w = new StringWriter();
            foreach (AirspacePath p in book.Paths)
            {
                w.Write(p.Key + ":");
                for (int i = 0; i < p.Path.Count; i++) w.Write($" {p.Path[i].X:R},{p.Path[i].Y:R},{p.Path[i].Z:R}");
                w.WriteLine();
            }

            foreach (AirspaceCrossing c in book.Crossings) w.WriteLine($"{c.P} {c.Q} {c.X:R} {c.Z:R} {c.RP:R} {c.RQ:R} {c.Separation} {c.HeightP:R} {c.HeightQ:R}");
            return w.ToString();
        }

        static byte[] Bytes(AirTraffic t)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream)) t.Write(w);
            return stream.ToArray();
        }

        [Test]
        public void TheSameAirportsGiveTheSameAirspaceInAnyOrder()
        {
            string one = Describe(Book(West(), East())), other = Describe(Book(East(), West()));
            Assert.That(other, Is.EqualTo(one));

            // Routes listed in another order fly the same paths.
            Airfield shuffled = West();
            shuffled.RouteBearings.Reverse();
            Assert.That(Describe(Book(East(), shuffled)), Is.EqualTo(one));

            // The planes too: airports handed over in either order fly alike.
            var types = new[] { Jet() };
            var a = new AirTraffic { Seed = 11 };
            var b = new AirTraffic { Seed = 11 };
            Airfield[] ab = { West(), East() }, ba = { East(), West() };
            for (int t = 0; t < 5400; t++)
            {
                a.Step(1, ab, types, Bounds);
                b.Step(1, ba, types, Bounds);
            }

            Assert.That(Bytes(b), Is.EqualTo(Bytes(a)));
            Assert.That(a.Airspace.Builds, Is.EqualTo(1), "built once: the airports did not change");

            // A loaded game flies on as the saved one, slots and levels rebuilt from the airports.
            var c = new AirTraffic();
            using (var r = new BinaryReader(new MemoryStream(Bytes(a)))) c.Read(r, AirTraffic.FormatVersion);
            for (int t = 0; t < 1800; t++)
            {
                a.Step(1, ab, types, Bounds);
                c.Step(1, ab, types, Bounds);
            }

            Assert.That(Bytes(c), Is.EqualTo(Bytes(a)));
        }

        [Test]
        public void SeveralAirportsCostLittleToBuildAndToFly()
        {
            // Six airports on a 20 km map, two runways and eight air routes each.
            var bounds = new FlightBounds(-10000, -10000, 10000, 10000);
            var fields = new List<Airfield>();
            for (int i = 0; i < 6; i++)
            {
                double cx = -7000 + (i % 3) * 7000, cz = i < 3 ? -5000 : 5000, angle = i * 0.7;
                double ux = Math.Cos(angle), uz = Math.Sin(angle);
                var f = new Airfield(100 + i);
                f.Runways.Add(new Runway(cx - ux * 1500, cz - uz * 1500, cx + ux * 1500, cz + uz * 1500, 10 * i));
                f.Runways.Add(new Runway(cx - uz * 1200 + ux * 300, cz + ux * 1200 + uz * 300, cx + uz * 1200 + ux * 300, cz - ux * 1200 + uz * 300, 10 * i));
                for (int s = 0; s < 12; s++) f.Stands.Add(new Stand(cx - ux * 600 + ux * s * 100 - uz * 400, 10 * i, cz - uz * 600 + uz * s * 100 + ux * 400, Math.Atan2(-uz, ux)));
                for (int b = 0; b < 8; b++) f.RouteBearings.Add(b * 45.0 + i * 5);
                f.MovementsPerHour = 40;
                fields.Add(f);
            }

            // The best of three builds: the first pays for the compiling, and another process may be in the way of one.
            var watch = new Stopwatch();
            AirspaceBook book = null;
            double buildMs = double.PositiveInfinity;
            for (int i = 0; i < 3; i++)
            {
                watch.Restart();
                book = new AirspaceBook();
                book.Update(fields, bounds);
                buildMs = Math.Min(buildMs, watch.Elapsed.TotalMilliseconds);
            }

            Assert.That(book.Paths.Count, Is.EqualTo(6 * 2 * 2 * 8 * 2), "both runways flown (issue #1419), either way, each route, approach and climb");

            var traffic = new AirTraffic { Seed = 1 };
            var types = new[] { Jet() };
            for (int t = 0; t < 1800; t++) traffic.Step(1, fields, types, bounds); // warm up: planes in the air
            int steps = 3600, most = 0;
            watch.Restart();
            for (int t = 0; t < steps; t++)
            {
                traffic.Step(1, fields, types, bounds);
                most = Math.Max(most, traffic.Aircraft.Count);
            }

            double stepMs = watch.Elapsed.TotalMilliseconds / steps;
            TestContext.Out.WriteLine($"6 airports: {book.Paths.Count} paths, {book.Crossings.Count} crossings " +
                                      $"({book.Crossings.Count(c => c.Separation == AirspaceSeparation.Timed)} timed), built in {buildMs:0.0} ms; " +
                                      $"up to {most} planes, {stepMs:0.000} ms a step with the slots booked");
            // 0.17 to 0.3 s on a desktop machine since #1529 (0.9 to 1.2 s before). The Unity-free CI runs this suite twice
            // at once (en and pt-PT) beside other checks and has been 5 to 6 times slower: up to 1.9 s, and 5.5 s before.
            Assert.That(buildMs, Is.LessThan(3000), "built once when an airport changes");

            // Six airports as the city builds them: one runway, no air routes (out along the runway).
            foreach (Airfield f in fields)
            {
                f.Runways.RemoveAt(1);
                f.RouteBearings.Clear();
            }

            watch.Restart();
            var city = new AirspaceBook();
            city.Update(fields, bounds);
            TestContext.Out.WriteLine($"6 city airports: {city.Paths.Count} paths, {city.Crossings.Count} crossings, built in {watch.Elapsed.TotalMilliseconds:0.0} ms");
            Assert.That(city.Paths.Count, Is.EqualTo(6 * 2 * 2 * 2));
            Assert.That(stepMs, Is.LessThan(20), "a step with every airport's planes");
        }
    }
}
