using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Terrain.Layers;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Light aircraft (issue #1430): training circuits, touch-and-goes, private
    /// flights off the map and visitors at small airfields; sharing the runway
    /// with the airliners; daylight, weather, crosswind and closures; saving;
    /// their fees, avgas and noise; the ruleset's fields.
    /// </summary>
    public class LightTrafficTests
    {
        static readonly FlightBounds Bounds = new FlightBounds(-4000, -4000, 4000, 4000);

        [SetUp, TearDown]
        public void ResetRules() => AerodromeRules.Set(null, null);

        static LightAircraftType Tourer(uint key = 11) => new LightAircraftType(new AircraftType
        {
            Key = key, FullId = "test/tourer", Wingspan = 11, Length = 8.3, TopSpeed = 230 / 3.6, Acceleration = 1.5, Braking = 1.5, NoiseDb = 100, Seats = 4,
            Spec = new AircraftSpec { CodeLetter = "A", ApproachKt = 65, FieldLengthM = 500, FuelLitresPerKm = 0.18, FuselageWidthM = 1.2, LengthM = 8.3 },
        }, true);

        static AircraftType Turboprop() => new AircraftType
        {
            Key = 2, FullId = "test/turboprop", Wingspan = 27, Length = 27, TopSpeed = 510 / 3.6, Acceleration = 2.2, NoiseDb = 115, TurnaroundSeconds = 300,
        };

        /// <summary>A runway along X at 10 m, light stands north of it, a taxiway between; with <paramref name="airliners"/> stands for airliners too.</summary>
        static Airfield Field(int stands = 6, double runway = 900, int airliners = 0, double perHour = 6)
        {
            var f = new Airfield(7);
            f.Runways.Add(new Runway(-runway / 2, 0, runway / 2, 0, 10, 30));
            for (int i = 0; i < stands; i++) f.Stands.Add(new Stand(-60 + 24 * i, 10, 150, 0, 24));
            for (int i = 0; i < airliners; i++) f.Stands.Add(new Stand(300 + 80 * i, 10, 200, 0, 36));
            f.Taxiway.Add(new FlightPoint(-runway / 2 + 20, 10, 90));
            f.Taxiway.Add(new FlightPoint(runway / 2 - 20, 10, 90));
            f.MovementsPerHour = perHour;
            return f;
        }

        sealed class Sky
        {
            public readonly AirTraffic Air = new AirTraffic { Seed = 3 };
            public readonly LightTraffic Light = new LightTraffic();
            public Airfield[] Fields;
            public LightAircraftType[] Types = { Tourer() };
            public AircraftType[] Airliners = Array.Empty<AircraftType>();
            public AerodromeRules Rules = new AerodromeRules();
            public bool Open = true;
            public double UpwindX, UpwindZ, Wind;

            public Sky(params Airfield[] fields)
            {
                Fields = fields;
                Light.Air = Air;
                Air.RunwayOccupancy = Light;
            }

            public void Run(double seconds, Action check = null, double dt = 0.5)
            {
                for (double t = 0; t < seconds; t += dt)
                {
                    Air.Step(dt, Fields, Airliners, Bounds, UpwindX, UpwindZ, Wind);
                    Light.Step(dt, Air, Fields, Types, Airliners, new LightConditions(Open, Bounds, 3), Rules);
                    check?.Invoke();
                }
            }

            public byte[] Bytes()
            {
                using var stream = new MemoryStream();
                using (var w = new BinaryWriter(stream))
                {
                    Air.Write(w);
                    Light.Write(w);
                }

                return stream.ToArray();
            }

            public void Load(byte[] bytes)
            {
                using var r = new BinaryReader(new MemoryStream(bytes));
                Air.Read(r, AirTraffic.FormatVersion);
                Light.Read(r, LightTraffic.FormatVersion);
            }
        }

        // ---------------------------------------------------------------- the aircraft and their paths

        [Test]
        public void ATourerFliesFromAShortRunwayAtLightAircraftSpeeds()
        {
            LightAircraftType t = Tourer();
            Assert.That(t.Avgas, Is.True);
            Assert.That(t.ApproachSpeed, Is.EqualTo(65 * 1852 / 3600.0).Within(1e-9));
            Assert.That(t.CircuitSpeed * 3600 / 1852, Is.InRange(80, 100), "knots round the circuit");
            Assert.That(t.RunwayNeeded, Is.InRange(350, 600));
            Assert.That(t.LitresPerHour, Is.InRange(25, 45), "avgas an hour");
        }

        [Test]
        public void TheCircuitIsLeftHandAtItsHeightAndEndsOnTheRunway()
        {
            var r = new Runway(-450, 0, 450, 0, 10, 30);
            foreach (bool fromA in new[] { true, false })
            {
                FlightPoint lift = LightPlans.TakeOff(r, fromA, Tourer()).End;
                FlightPath path = LightPlans.Circuit(r, fromA, lift, 305);
                Assert.That(path.Start, Is.EqualTo(lift));
                Assert.That(path.End, Is.EqualTo(LightPlans.Aim(r, fromA)));
                double top = 0, turned = 0, yaw = path.Sample(0).Yaw;
                for (double s = 0; s <= path.Length; s += 10)
                {
                    FlightPose p = path.Sample(s);
                    top = Math.Max(top, p.Y - 10);
                    turned += Math.IEEERemainder(p.Yaw - yaw, 2 * Math.PI);
                    yaw = p.Yaw;
                }

                Assert.That(top, Is.EqualTo(305).Within(1));
                Assert.That(turned, Is.EqualTo(-2 * Math.PI).Within(0.05), "one turn to the left");
                Assert.That(path.Length, Is.InRange(6_000, 11_000));
                Assert.That(path.Sample(path.Length).Pitch, Is.EqualTo(-LightPlans.FinalSlopeDegrees * Math.PI / 180).Within(0.01));
            }
        }

        [Test]
        public void TheyLeaveAndJoinFromEveryBearingAboveTheGround()
        {
            var r = new Runway(-450, 0, 450, 0, 10, 30);
            FlightPoint lift = LightPlans.TakeOff(r, true, Tourer()).End;
            for (int bearing = 0; bearing < 360; bearing += 15)
            {
                FlightPath leave = LightPlans.Leave(r, true, lift, bearing, Bounds, 305), join = LightPlans.Join(r, true, bearing, Bounds, 305);
                Assert.That(Math.Max(Math.Abs(leave.End.X), Math.Abs(leave.End.Z)), Is.GreaterThan(4_000), $"{bearing}°: off the map");
                Assert.That(Math.Max(Math.Abs(join.Start.X), Math.Abs(join.Start.Z)), Is.GreaterThan(4_000), $"{bearing}°: from off the map");
                Assert.That(leave.End.Y, Is.InRange(200, 516), $"{bearing}°");
                Assert.That(join.End, Is.EqualTo(LightPlans.Aim(r, true)));
                for (double s = 0; s < join.Length - 1_400; s += 50) Assert.That(join.PointAt(s).Y, Is.GreaterThan(80), $"{bearing}° at {s}");
            }
        }

        [Test]
        public void TheyHoldBetweenTheRunwayAndTheTaxiway()
        {
            Airfield f = Field();
            FlightPoint hold = LightPlans.HoldingPoint(f, f.Runways[0], true, 0);
            Assert.That(hold.Z, Is.InRange(15 + 8, 89), "clear of the runway, short of the taxiway");
            FlightPath taxi = LightPlans.TaxiOut(f, f.Runways[0], true, Tourer(), 0, 0);
            Assert.That(taxi.End, Is.EqualTo(hold));
        }

        // ---------------------------------------------------------------- the traffic

        [Test]
        public void ASmallFieldHasBasedAircraftCircuitsPrivateFlightsAndVisitors()
        {
            var sky = new Sky(Field());
            var seen = new HashSet<LightPhase>();
            bool visitor = false;
            int most = 0;
            sky.Run(4 * 3600, () =>
            {
                foreach (LightAircraft a in sky.Light.Aircraft)
                {
                    seen.Add(a.Phase);
                    visitor |= !a.Based;
                    if (a.OnMap) Assert.That(LightTraffic.TryPose(a, out _), Is.True, a.Phase.ToString());
                }

                Assert.That(sky.Light.Aircraft.Count(a => a.OnRunway), Is.LessThanOrEqualTo(1), "one at a time on the runway");
                Assert.That(sky.Light.Aircraft.Count(a => a.Phase == LightPhase.Pushback || a.Phase == LightPhase.TaxiOut || a.Phase == LightPhase.TaxiIn), Is.LessThanOrEqualTo(1), "one at a time on the taxiway");
                Assert.That(sky.Light.Aircraft.Select(a => a.StandId).Distinct().Count(), Is.EqualTo(sky.Light.Aircraft.Count), "a stand each");
                most = Math.Max(most, sky.Light.Aircraft.Count(a => a.Phase == LightPhase.Circuit || a.Phase == LightPhase.Join));
            }, 0.25);
            foreach (LightPhase p in Enum.GetValues(typeof(LightPhase)))
            {
                // Back from the holding point only when it gets dark, and a wait on the downwind leg only for airliners: see below.
                if (p != LightPhase.TaxiBack && p != LightPhase.Orbit && p != LightPhase.Final) Assert.That(seen, Does.Contain(p));
            }

            Assert.That(visitor, Is.True);
            Assert.That(most, Is.LessThanOrEqualTo(4));
            Assert.That(sky.Light.Aircraft.Count(a => a.Based), Is.EqualTo(4), "80% of six stands");
            double perHour = (sky.Light.TakeOffs + sky.Light.Landings) / 4.0;
            Assert.That(perHour, Is.InRange(6, 40), "movements an hour");
            Assert.That(sky.Light.Litres, Is.GreaterThan(50));
            double expected = LightTraffic.ExpectedPerHour(6, 900, sky.Rules);
            Assert.That(expected, Is.InRange(perHour * 0.5, perHour * 2), $"flown {perHour}");
        }

        [Test]
        public void TheyMoveSmoothlyFromLegToLeg()
        {
            var sky = new Sky(Field());
            var last = new Dictionary<int, (FlightPose pose, LightPhase phase)>();
            sky.Run(3 * 3600, () =>
            {
                foreach (LightAircraft a in sky.Light.Aircraft)
                {
                    if (!LightTraffic.TryPose(a, out FlightPose p))
                    {
                        last.Remove(a.Id);
                        continue;
                    }

                    if (last.TryGetValue(a.Id, out var was))
                    {
                        double d = Math.Sqrt(Math.Pow(p.X - was.pose.X, 2) + Math.Pow(p.Y - was.pose.Y, 2) + Math.Pow(p.Z - was.pose.Z, 2));
                        Assert.That(d, Is.LessThan(0.25 * 70 + 1), $"{was.phase} to {a.Phase}: jumped {d:0} m");
                    }

                    last[a.Id] = (p, a.Phase);
                }
            }, 0.25);
        }

        [Test]
        public void InTheDarkBadWeatherOrWhileShutNoneTakesOffAndThoseUpLand()
        {
            var sky = new Sky(Field());
            sky.Run(2 * 3600);
            long before = sky.Light.TakeOffs;
            Assert.That(before, Is.GreaterThan(0));
            sky.Open = false;
            sky.Run(3600);
            Assert.That(sky.Light.Aircraft.Any(a => a.Airborne || a.OnRunway), Is.False, "all down after an hour");
            long after = sky.Light.TakeOffs;
            sky.Run(3600);
            Assert.That(sky.Light.TakeOffs, Is.EqualTo(after));
            sky.Open = true;
            sky.Air.Shut = id => true;
            sky.Run(3600);
            Assert.That(sky.Light.TakeOffs, Is.EqualTo(after), "shut");
            sky.Air.Shut = null;
            sky.Run(3600);
            Assert.That(sky.Light.TakeOffs, Is.GreaterThan(after));
        }

        /// <summary>Flies on until <paramref name="ready"/> holds (at most six hours).</summary>
        static void Until(Sky sky, Func<bool> ready, string what)
        {
            for (int i = 0; i < 6 * 7200 && !ready(); i++) sky.Run(0.5);
            Assert.That(ready(), Is.True, what);
        }

        [Test]
        public void AtDuskTheNextLandingOfATrainingFlightIsItsLast()
        {
            var sky = new Sky(Field());
            Until(sky, () => sky.Light.Aircraft.Any(a => a.Phase == LightPhase.Circuit && a.LandingsLeft >= 3) && !sky.Light.Aircraft.Any(a => a.OnRunway), "one in training");
            sky.Open = false;
            long before = sky.Light.TakeOffs;
            sky.Run(1800);
            Assert.That(sky.Light.TakeOffs, Is.EqualTo(before), "no touch-and-go in the dark");
            Assert.That(sky.Light.Aircraft.Any(a => a.Airborne || a.OnRunway), Is.False);
        }

        [Test]
        public void OneAtTheHoldingPointWhenItGetsDarkTaxiesBackToItsStand()
        {
            var sky = new Sky(Field());
            Until(sky, () => sky.Light.Aircraft.Any(a => a.Phase == LightPhase.TaxiOut), "one taxiing out");
            LightAircraft held = sky.Light.Aircraft.First(a => a.Phase == LightPhase.TaxiOut);
            sky.Open = false;
            var seen = new List<LightPhase>();
            FlightPose was = default;
            sky.Run(1800, () =>
            {
                Assert.That(LightTraffic.TryPose(held, out FlightPose p), Is.True);
                if (seen.Count > 0) Assert.That(Math.Sqrt(Math.Pow(p.X - was.X, 2) + Math.Pow(p.Z - was.Z, 2)), Is.LessThan(5), "moves smoothly: " + held.Phase);
                was = p;
                if (seen.Count == 0 || seen[seen.Count - 1] != held.Phase) seen.Add(held.Phase);
            });
            CollectionAssert.AreEqual(new[] { LightPhase.TaxiOut, LightPhase.Holding, LightPhase.TaxiBack, LightPhase.Parked }, seen);
            sky.Open = true;
            Until(sky, () => held.Airborne, "it flies the next day");
        }

        [Test]
        public void WhereFewMayFlyEachGetsItsTurn()
        {
            var sky = new Sky(Field(15));
            sky.Rules.LightVisitorMin = 0;
            sky.Rules.LightMovementsPerHour = 12;
            var flown = new HashSet<int>();
            sky.Run(10 * 3600, () =>
            {
                foreach (LightAircraft a in sky.Light.Aircraft)
                {
                    if (a.Airborne) flown.Add(a.Id);
                }
            });
            Assert.That(sky.Light.Aircraft.Count, Is.EqualTo(12));
            Assert.That(flown.Count, Is.EqualTo(12), "not the lowest numbers again and again");
        }

        [Test]
        public void AfterANightAtTheStandTheyStillLetAnAirlinerTaxiFirst()
        {
            var sky = new Sky(Field(6, 2_000, 4, 14)) { Airliners = new[] { Turboprop() } };
            bool Taxies() => sky.Air.Aircraft.Any(a => a.Phase == FlightPhase.Pushback || a.Phase == FlightPhase.TaxiOut || a.Phase == FlightPhase.TaxiIn);
            int Out() => sky.Light.Aircraft.Count(a => a.Phase == LightPhase.Pushback);
            sky.Open = false;
            sky.Run(2 * 3600);
            Until(sky, () => !Taxies(), "a quiet moment");
            Until(sky, Taxies, "an airliner taxiing");
            sky.Open = true;
            int seconds = 0;
            for (; seconds < LightTraffic.TaxiPatienceS - 1 && Taxies(); seconds++)
            {
                sky.Run(1);
                if (Taxies()) Assert.That(Out(), Is.Zero, $"after {seconds} s");
            }

            Assert.That(seconds, Is.GreaterThan(5), "the airliner taxied for a while");
            Until(sky, () => Out() > 0, "then one goes");
        }

        [Test]
        public void ACrosswindOverTheLimitKeepsThemDown()
        {
            Airfield f = Field();
            f.CrosswindLimitKt = t => 12;
            var sky = new Sky(f) { UpwindZ = 1, Wind = 10 };
            sky.Run(3600);
            Assert.That(sky.Light.TakeOffs, Is.Zero);
            sky.Wind = 3;
            sky.Run(3600);
            Assert.That(sky.Light.TakeOffs, Is.GreaterThan(0));
        }

        [Test]
        public void TheyTurnRoundWithTheWindAndNeverMeetHeadOn()
        {
            var sky = new Sky(Field()) { UpwindX = 1, Wind = 6 };
            void OneWay() => Assert.That(sky.Light.Aircraft.Where(a => a.Phase >= LightPhase.Pushback && a.Phase <= LightPhase.Exit || a.Phase == LightPhase.Join).Select(a => a.FromA).Distinct().Count(), Is.LessThanOrEqualTo(1));
            sky.Run(2 * 3600, OneWay);
            Assert.That(sky.Light.Aircraft.Where(a => a.OnRunway || a.Airborne).All(a => a.FromA), Is.True);
            sky.UpwindX = -1;
            sky.Run(2 * 3600, OneWay);
            long flown = sky.Light.TakeOffs;
            sky.Run(2 * 3600, OneWay);
            Assert.That(sky.Light.TakeOffs, Is.GreaterThan(flown));
            Assert.That(sky.Light.Aircraft.Where(a => a.OnRunway || a.Airborne).All(a => !a.FromA), Is.True);
        }

        [Test]
        public void AirlinersComeFirstAndNeverShareTheRunwayWithThem()
        {
            var alone = new Sky(Field(6, 2_000, 4, 14)) { Airliners = new[] { Turboprop() } };
            alone.Rules.LightMovementsPerHour = 0;
            alone.Run(3 * 3600);
            var sky = new Sky(Field(6, 2_000, 4, 14)) { Airliners = new[] { Turboprop() } };
            sky.Run(3 * 3600, () =>
            {
                int on = sky.Light.Aircraft.Count(a => a.OnRunway) + sky.Air.Aircraft.Count(a => a.OnRunway);
                Assert.That(on, Is.LessThanOrEqualTo(1), $"at {sky.Air.Clock:0} s: " +
                    string.Join(", ", sky.Light.Aircraft.Where(a => a.OnRunway).Select(a => "light " + a.Phase)) + " " + string.Join(", ", sky.Air.Aircraft.Where(a => a.OnRunway).Select(a => a.Phase)));
            });
            Assert.That(sky.Light.Landings, Is.GreaterThan(5));
            Assert.That(sky.Air.Landings, Is.GreaterThanOrEqualTo(alone.Air.Landings - 3), "the airliners fly as if they were alone, or nearly");
            Assert.That(sky.Air.GoArounds, Is.LessThanOrEqualTo(alone.Air.GoArounds + 2));
        }

        // ---------------------------------------------------------------- beside the airliners (runways crossed, one final approach, one way round)

        /// <summary>A long runway for the airliners by the stands and a short one for the light aircraft beyond it, reached by a taxiway across the long one near each of its own ends.</summary>
        static Airfield Beyond()
        {
            Airfield f = Field(6, 2_000, 4, 14);
            f.Runways.Add(new Runway(-450, -400, 450, -400, 10, 30));
            f.AdmitsOn = (t, r) => r == 0 || t.Wingspan < 24;
            f.RunwayTaxiways.Add(null);
            f.RunwayTaxiways.Add(new List<FlightPoint> { new FlightPoint(-430, 10, -310), new FlightPoint(-430, 10, 90), new FlightPoint(430, 10, 90), new FlightPoint(430, 10, -310) });
            return f;
        }

        /// <summary>
        /// An airport of parts with the light aircraft's short runway between the stands and the airliners' long one:
        /// the airliners taxi across it on their way out and in.
        /// </summary>
        static Airfield Between()
        {
            var near = new AirportRunway(0f, 0f, 90f, 1_200f, 30f, 10f, 10f);
            var far = new AirportRunway(0f, -600f, 90f, 3_000f, 45f, 10f, 10f);
            (IReadOnlyList<(float x, float z)>, CodeLetter) Line(params (float x, float z)[] points) => (points.ToList(), CodeLetter.C);
            var lines = new List<(IReadOnlyList<(float x, float z)>, CodeLetter)>
            {
                Line((-580f, 190f), (580f, 190f)), Line((-580f, 0f), (-580f, 190f)), Line((580f, 0f), (580f, 190f)),
                Line((-300f, 190f), (-300f, -410f)), Line((300f, 190f), (300f, -410f)),
                Line((-1_480f, -410f), (1_480f, -410f)), Line((-1_480f, -410f), (-1_480f, -600f)), Line((1_480f, -410f), (1_480f, -600f)),
            };
            var f = new Airfield(7) { MovementsPerHour = 16, Network = new TaxiNetwork(near, lines, 75f, new List<(AirportRunway, float)> { (far, 90f) }) };
            int id = 11;
            foreach (AirportRunway runway in new[] { near, far })
            {
                Runway r = runway.ToFlightRunway();
                r.Id = id++;
                f.Runways.Add(r);
            }

            f.HoldingM.AddRange(new[] { 75.0, 90.0 });
            f.AdmitsOn = (t, r) => r == 1 || t.Wingspan < 24;
            for (int i = 0; i < 6; i++) f.Stands.Add(new Stand(-60 + 24 * i, 10, 280, 0, 24));
            for (int i = 0; i < 4; i++) f.Stands.Add(new Stand(200 + 80 * i, 10, 300, 0, 36));
            f.Taxiway.Add(new FlightPoint(-580, 10, 190));
            f.Taxiway.Add(new FlightPoint(580, 10, 190));
            return f;
        }

        static bool Rolls(Aircraft a) => a.Phase == FlightPhase.TakeOffRoll || a.Phase == FlightPhase.Landing || a.Phase == FlightPhase.LineUp;

        [Test]
        public void ARunwayOnTheWayIsFoundWithRoomToWaitShortOfIt()
        {
            Airfield f = Beyond();
            FlightPath path = LightPlans.TaxiOut(f, f.Runways[1], true, Tourer(), 0, 1);
            List<RunwayCrossing> ways = LightPlans.Crossings(f, path, 1, 8.3);
            Assert.That(ways.Count, Is.EqualTo(1));
            CollectionAssert.AreEqual(new[] { 0 }, ways[0].Runways);
            Assert.That(path.PointAt(ways[0].Stop).Z, Is.InRange(40, 90), "short of it, on the stands' side");
            Assert.That(path.PointAt(ways[0].Clear).Z, Is.InRange(-90, -40), "clear beyond it");
            Assert.That(LightPlans.Crossings(f, LightPlans.TaxiOut(f, f.Runways[0], true, Tourer(), 0, 0), 0, 8.3), Is.Empty, "a taxiway beside a runway does not cross it");
        }

        [Test]
        public void TheyTaxiAcrossTheAirlinersRunwayOnlyWhileItIsClear()
        {
            var sky = new Sky(Beyond()) { Airliners = new[] { Turboprop() } };
            int crossed = 0, waited = 0;
            var on = new HashSet<int>();
            sky.Run(4 * 3600, () =>
            {
                foreach (LightAircraft a in sky.Light.Aircraft)
                {
                    bool taxies = a.Phase == LightPhase.TaxiOut || a.Phase == LightPhase.TaxiIn || a.Phase == LightPhase.TaxiBack;
                    if (taxies && a.Agent.Speed <= 0 && a.Agent.Distance > 1) waited++;
                    if (!taxies || !LightTraffic.TryPose(a, out FlightPose p) || Math.Abs(p.Z) > 15 + 5)
                    {
                        on.Remove(a.Id);
                        continue;
                    }

                    if (on.Add(a.Id)) crossed++;
                    Assert.That(sky.Light.ClearAt(7, 0, sky.Air.Clock), Is.GreaterThan(sky.Air.Clock), "the airliners are told");
                    Assert.That(sky.Air.Aircraft.Any(Rolls), Is.False, $"at {sky.Air.Clock:0} s: " + string.Join(", ", sky.Air.Aircraft.Where(Rolls)));
                }
            });
            Assert.That(crossed, Is.GreaterThan(10));
            Assert.That(waited, Is.GreaterThan(0), "some had to wait");
            Assert.That(sky.Light.Landings, Is.GreaterThan(10));
            Assert.That(sky.Air.Landings, Is.GreaterThan(10));
        }

        [Test]
        public void AirlinersTaxiAcrossTheirRunwayOnlyWhileNoneIsOnIt()
        {
            Airfield f = Between();
            Assert.That(f.Router, Is.Not.Null);
            Assert.That(LightTraffic.RunwayFor(f, Tourer()), Is.EqualTo(0));
            var sky = new Sky(f) { Airliners = new[] { Turboprop() } };
            int crossed = 0;
            var on = new HashSet<int>();
            sky.Run(4 * 3600, () =>
            {
                foreach (Aircraft a in sky.Air.Aircraft)
                {
                    FlightPose p = a.Airborne ? default : a.PoseOn(f);
                    if (a.Airborne || Math.Abs(p.Z) > 15 + 13 || Math.Abs(p.X) > 600)
                    {
                        on.Remove(a.Id);
                        continue;
                    }

                    if (on.Add(a.Id)) crossed++;
                    Assert.That(sky.Light.Aircraft.Any(b => b.OnRunway && b.Phase != LightPhase.Vacate), Is.False,
                        $"at {sky.Air.Clock:0} s {a} with " + string.Join(", ", sky.Light.Aircraft.Where(b => b.OnRunway).Select(b => b.Phase)));
                }
            });
            Assert.That(crossed, Is.GreaterThan(20));
            Assert.That(sky.Light.Landings, Is.GreaterThan(20));
        }

        [Test]
        public void NoAirlinerComesUpBehindOneOnTheFinalApproach()
        {
            foreach (ApproachProcedure procedure in new[] { ApproachProcedure.Instrument, ApproachProcedure.Visual })
            {
                Airfield f = Field(6, 2_000, 4, 18);
                f.Procedures.Add(procedure);
                f.Procedures.Add(procedure);
                var sky = new Sky(f) { Airliners = new[] { Turboprop() } };
                double closest = double.PositiveInfinity;
                string where = "";
                bool round = false;
                sky.Run(6 * 3600, () =>
                {
                    foreach (LightAircraft a in sky.Light.Aircraft)
                    {
                        round |= a.Phase == LightPhase.Orbit;
                        if (a.Phase != LightPhase.Circuit && a.Phase != LightPhase.Orbit && a.Phase != LightPhase.Final && a.Phase != LightPhase.Join) continue;
                        FlightPose p = a.Agent.Pose(a.Path);
                        foreach (Aircraft b in sky.Air.Aircraft)
                        {
                            if (b.Phase != FlightPhase.Approach) continue;
                            FlightPose q = b.PoseOn(f);
                            // 100 m above or below is as good as 1 000 m beside.
                            double d = Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Z - q.Z) * (p.Z - q.Z) + 100 * (p.Y - q.Y) * (p.Y - q.Y));
                            if (d >= closest) continue;
                            closest = d;
                            where = $"{procedure} at {sky.Air.Clock:0} s: {a.Phase} {p}, {b} {q}";
                        }
                    }
                });
                TestContext.WriteLine($"{closest:0} m, {where}; {sky.Light.Landings} and {sky.Air.Landings} landings");
                Assert.That(closest, Is.GreaterThan(500), where);
                Assert.That(round, Is.True, "one waited on the downwind leg");
                Assert.That(sky.Light.Landings, Is.GreaterThan(10));
            }
        }

        [Test]
        public void TheWaitOnTheDownwindLegStartsAndEndsOnTheCircuit()
        {
            var r = new Runway(-450, 0, 450, 0, 10, 30);
            foreach (bool fromA in new[] { true, false })
            {
                FlightPath circuit = LightPlans.Circuit(r, fromA, LightPlans.TakeOff(r, fromA, Tourer()).End, 305);
                double at = 0;
                while (LightPlans.LeftOf(r, fromA, circuit.PointAt(at)) < 1_499 || LightPlans.AlongOf(r, fromA, circuit.PointAt(at)) > LightPlans.DecideAlongM) at += 1;
                FlightPoint from = circuit.PointAt(at);
                FlightPath orbit = LightPlans.Orbit(r, fromA, from), final = LightPlans.Arrive(r, fromA, from, 305);
                Assert.That(orbit.End, Is.EqualTo(from));
                foreach (double yaw in new[] { orbit.Sample(0).Yaw, orbit.Sample(orbit.Length).Yaw, final.Sample(0).Yaw })
                    Assert.That(Math.Abs(Math.IEEERemainder(yaw - circuit.Sample(at).Yaw, 2 * Math.PI)), Is.LessThan(0.1));
                Assert.That(final.Length, Is.EqualTo(circuit.Length - at).Within(0.1));
                Assert.That(final.Length, Is.EqualTo(LightPlans.DecideToLandM).Within(300));
                for (double d = 0; d < final.Length; d += 100) Assert.That(final.PointAt(d).DistanceTo(circuit.PointAt(at + d)), Is.LessThan(0.5));
                FlightPath away = LightPlans.Leave(r, fromA, from, 0, Bounds, 305);
                Assert.That(Math.Abs(Math.IEEERemainder(away.Sample(0).Yaw - circuit.Sample(at).Yaw, 2 * Math.PI)), Is.LessThan(0.1));
                for (double d = 0; d < away.Length; d += 100) Assert.That(LightPlans.LeftOf(r, fromA, away.PointAt(d)), Is.GreaterThan(1_400), "away from the runway");
            }
        }

        [Test]
        public void TheRunwayIsTurnedRoundOnceThoseInTheCircuitAreDown()
        {
            var sky = new Sky(Field()) { UpwindX = 1, Wind = 6 };
            bool Up(LightAircraft a) => a.OnRunway || a.Airborne && a.Phase != LightPhase.Leave || a.Phase == LightPhase.Holding;
            void SameWay() => Assert.That(sky.Light.Aircraft.Where(Up).All(a => a.FromA == sky.Air.StateOf(7).Runways[0].FromA), Is.True, $"at {sky.Air.Clock} s");
            sky.Run(3600, SameWay);
            Until(sky, () => sky.Light.Aircraft.Any(a => a.Phase == LightPhase.Circuit && a.LandingsLeft >= 4), "one with landings left");
            sky.UpwindX = -1;
            double from = sky.Air.Clock;
            sky.Run(1);
            Assert.That(sky.Air.StateOf(7).Runways[0].FromA, Is.True, "not while it is in the air");
            while (sky.Air.StateOf(7).Runways[0].FromA && sky.Air.Clock < from + 1800) sky.Run(0.5, SameWay);
            Assert.That(sky.Air.StateOf(7).Runways[0].FromA, Is.False);
            Assert.That(sky.Air.Clock - from, Is.LessThan(900), "after its next landing, not its last");
            long before = sky.Light.TakeOffs;
            sky.Run(3600, SameWay);
            Assert.That(sky.Light.TakeOffs, Is.GreaterThan(before));
        }

        [Test]
        public void ASavedFieldWithARunwayToCrossFliesOnTheSame()
        {
            foreach (bool beyond in new[] { true, false })
            {
                Sky Make() => new Sky(beyond ? Beyond() : Between()) { Airliners = new[] { Turboprop() } };
                Sky a = Make();
                bool crossing = false, coming = false;
                for (int k = 0; k < 24; k++)
                {
                    a.Run(191);
                    // Every other time in the middle of what the airliners ask about.
                    for (int i = 0; i < 1200 && k % 2 == 0 && !a.Light.Aircraft.Any(x => k % 4 == 0 && beyond ? x.Crossing.Count > 0 : x.ToLandS < 30); i++) a.Run(0.5);
                    crossing |= a.Light.Aircraft.Any(x => x.Crossing.Count > 0);
                    coming |= a.Light.Aircraft.Any(x => x.ToLandS < 30);
                    Sky b = Make();
                    byte[] saved = a.Bytes();
                    b.Load(saved);
                    CollectionAssert.AreEqual(saved, b.Bytes());
                    a.Run(120);
                    b.Run(120);
                    CollectionAssert.AreEqual(a.Bytes(), b.Bytes(), $"after {a.Air.Clock} s");
                }

                Assert.That(coming, Is.True);
                if (beyond) Assert.That(crossing, Is.True);
            }
        }

        [Test]
        public void ASaveOfTheFirstVersionOpens()
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true))
            {
                w.Write(2);
                w.Write(5L);
                w.Write(4L);
                w.Write(12.5);
                w.Write(0);
                w.Write(1);
                w.Write(1);
                w.Write(11u);
                w.Write(7L);
                w.Write(1);
                w.Write(0);
                w.Write(1);
                w.Write(true);
                w.Write(true);
                w.Write((byte)LightPhase.Circuit);
                foreach (double v in new[] { 100.0, 40, 0 }) w.Write(v);
                w.Write(3);
                foreach (double v in new[] { 90.0, -200, 30, 0 }) w.Write(v);
                w.Write(0);
                w.Write(2.5);
            }

            stream.Position = 0;
            var sky = new Sky(Field());
            using (var r = new BinaryReader(stream)) sky.Light.Read(r, 1);
            LightAircraft a = sky.Light.Aircraft.Single();
            Assert.That(a.Burnt, Is.EqualTo(2.5));
            Assert.That(a.Phase, Is.EqualTo(LightPhase.Circuit));
            sky.Run(1);
            Assert.That(a.ToLandS, Is.InRange(60, 400));
        }

        [Test]
        public void AStandAnAirlinerUsesIsNotForThem()
        {
            Airfield f = Field(3, 2_000, 2);
            var small = new AircraftType { Key = 5, FullId = "test/commuter", Wingspan = 20, Length = 19, TopSpeed = 500 / 3.6 };
            var stands = new List<int>();
            LightTraffic.LightStands(f, new[] { Tourer() }, new[] { Turboprop() }, stands);
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, stands);
            LightTraffic.LightStands(f, new[] { Tourer() }, new[] { small }, stands);
            Assert.That(stands, Is.Empty, "a commuter plane takes the small stands");
            Airfield old = Field(0, 2_000);
            old.Stands.Add(new Stand(0, 10, 200, 0));
            LightTraffic.LightStands(old, new[] { Tourer() }, null, stands);
            Assert.That(stands, Is.Empty, "a stand of any size is an old airport's, for airliners");
            LightTraffic.LightStands(Field(3, 300), new[] { Tourer() }, null, stands);
            Assert.That(stands, Is.Empty, "too short a runway");
        }

        [Test]
        public void ASavedAndLoadedFieldFliesOnTheSame()
        {
            for (int minutes = 7; minutes < 120; minutes += 16)
            {
                Sky Make() => new Sky(Field(6, 2_000, 3, 10)) { Airliners = new[] { Turboprop() } };
                Sky a = Make(), b = Make();
                a.Run(minutes * 60 + 13);
                b.Load(a.Bytes());
                CollectionAssert.AreEqual(a.Bytes(), b.Bytes(), "what is written comes back");
                a.Run(1200);
                b.Run(1200);
                CollectionAssert.AreEqual(a.Bytes(), b.Bytes(), $"loaded after {minutes} min");
            }
        }

        [Test]
        public void AFieldOrStandTakenAwayTakesItsAircraft()
        {
            var sky = new Sky(Field());
            sky.Run(1800);
            sky.Fields = new[] { Field(2) };
            sky.Run(1);
            Assert.That(sky.Light.Aircraft.All(a => a.StandId <= 2), Is.True);
            sky.Fields = Array.Empty<Airfield>();
            sky.Run(1);
            Assert.That(sky.Light.IsEmpty, Is.True);
            sky.Fields = new[] { Field() };
            sky.Types = Array.Empty<LightAircraftType>();
            sky.Run(60);
            Assert.That(sky.Light.IsEmpty, Is.True, "none on offer in that year");
        }

        // ---------------------------------------------------------------- the airfield preset, money, noise, rules

        static Airport Ga()
        {
            AirportPreset p = AirportPresets.Find("ga-airfield");
            var rw = new AirportRunway(0f, 0f, 90f, AirportPresets.ClampRunway(p, 0), 45f, 20f, 20f);
            return new Airport { TypeId = p.TypeId, Runway = rw, Side = 1, Plan = AirportPresets.Build(p, rw, 1) };
        }

        [Test]
        public void TheAirfieldPresetHasTraffic()
        {
            var book = new AirportBook();
            Airport ga = Ga();
            book.Add(ga);
            var fields = new List<Airfield>();
            book.GetAirfields(fields);
            Assert.AreEqual(1, fields.Count);
            var sky = new Sky(fields.ToArray()) { Airliners = new[] { Turboprop() } };
            long fees = 0, bought = 0, sold = 0;
            int touches = 0;
            sky.Light.Landed = (a, touch) =>
            {
                fees += LightCharges.BookLanding(book, null, a, touch, 1);
                if (touch) touches++;
            };
            sky.Light.Refuelled = (a, litres) =>
            {
                (long b, long s) = LightCharges.BookFuel(book, null, a, litres, 1);
                bought += b;
                sold += s;
            };
            sky.Run(4 * 3600);
            Assert.That(sky.Air.Landings, Is.Zero, "no airliner fits it");
            Assert.That(sky.Light.Landings, Is.GreaterThan(10));
            Assert.That(touches, Is.GreaterThan(3));
            Assert.That(fees, Is.EqualTo(touches * 500 + (sky.Light.Landings - touches) * 1_500));
            Assert.That(bought, Is.EqualTo(sky.Light.Litres * 250).Within(100), "avgas, at its price");
            Assert.That(sold, Is.GreaterThan(bought));

            ga.Plan.Ownership = AirportOwnership.Concession;
            Assert.That(LightCharges.BookLanding(book, null, sky.Light.Aircraft[0], false, 1), Is.EqualTo(1_500 * AerodromeRules.Current.ConcessionFeeBp / 10_000));
            Assert.AreEqual((0L, 0L), LightCharges.BookFuel(book, null, sky.Light.Aircraft[0], 100, 1));
        }

        [Test]
        public void ThoseLivingUnderTheCircuitHearThem()
        {
            Airfield f = Field();
            LightAircraftType[] types = { Tourer() };
            NumberLayer Layer(AirportCurfew curfew)
            {
                var layers = new NumberLayerSet(-10000f, -10000f, 20000f, 20000f, 8f);
                NumberLayer layer = AirportNoise.Layer(layers);
                var source = new AirportNoiseSource { Field = f, Types = Array.Empty<AircraftType>(), MovementsPerHour = new double[24], Light = LightNoiseSource.Of(f, types, null, curfew, new AerodromeRules()) };
                AirportNoise.Build(new[] { source }, layer, NoiseRules.Default);
                return layer;
            }

            NumberLayer heard = Layer(null);
            float side = heard.Sample(0, -200), under = heard.Sample(0, 1500), far = heard.Sample(0, 7000);
            Assert.That(side, Is.InRange(50f, 70f), "beside the runway, dB Lden");
            Assert.That(under, Is.GreaterThan(AirportNoise.FloorDb).And.LessThan(side), "under the downwind leg");
            Assert.That(far, Is.LessThan(under));
            Assert.That(LightNoiseSource.Of(Field(0), types, null, null, new AerodromeRules()), Is.Null, "no stands for them, nothing heard");
            double[] hours = LightNoiseSource.Of(f, types, null, null, new AerodromeRules()).MovementsPerHour;
            Assert.That(hours[3], Is.Zero, "not at night");
            Assert.That(hours[12], Is.GreaterThan(5));
        }

        [Test]
        public void TheirNoiseTakesTheWindShareOfTheRunwayTheyFlyFrom()
        {
            // The short runway is drawn from the other end than the long one beside it: used the same way, its share from its own end A is the rest.
            Airfield f = Field(6, 2_000);
            f.Runways.Add(new Runway(450, -400, -450, -400, 10, 30));
            LightNoiseSource light = LightNoiseSource.Of(f, new[] { Tourer() }, null, null, new AerodromeRules(), r => 0.9);
            Assert.That(light.FromAShares[0], Is.EqualTo(0.9).Within(1e-9));
            Assert.That(light.FromAShares[1], Is.EqualTo(0.1).Within(1e-9));
            var layers = new NumberLayerSet(-10000f, -10000f, 20000f, 20000f, 8f);
            NumberLayer layer = AirportNoise.Layer(layers);
            AirportNoise.Build(new[] { new AirportNoiseSource { Field = f, Movements = new List<TypeMovements>(), Light = light } }, layer, NoiseRules.Default);
            // Mostly towards the east, so the left-hand circuit is mostly north of it.
            Assert.That(layer.Sample(0, 1_100), Is.GreaterThan(layer.Sample(0, -1_900) + 5));
        }

        [Test]
        public void TheRulesetSetsThemAndRefusesWhatIsWrong()
        {
            AerodromeRules r = AerodromeRules.Read(new[]
            {
                new KeyValuePair<string, string>("light.training_pct", "10"), new KeyValuePair<string, string>("light.landing_fee_cents", "900"),
            }, new[] { new AerodromeRegion("x", new[] { "NZ" }).Set("light.from_hour", "6") });
            Assert.That(r.LightTrainingPct, Is.EqualTo(10));
            Assert.That(r.LightLandingFeeCents, Is.EqualTo(900));
            Assert.That(r.LightFromHour, Is.EqualTo(8));
            Assert.Throws<FormatException>(() => AerodromeRules.Read(new[] { new KeyValuePair<string, string>("light.training_pct", "101") }, null));
            Assert.Throws<FormatException>(() => AerodromeRules.Read(new[] { new KeyValuePair<string, string>("light.no_such", "1") }, null));
            foreach (string key in AerodromeRules.LightKeys)
            {
                Assert.That(key, Does.Match("^light\\.[a-z0-9_]+$"));
                Assert.DoesNotThrow(() => AerodromeRules.Read(new[] { new KeyValuePair<string, string>(key, key == "light.circuit_height_m" ? "300" : "12") }, null), key);
            }

            var d = new AerodromeRules();
            Assert.That(d.LightHour(7), Is.False);
            Assert.That(d.LightHour(8), Is.True);
            Assert.That(d.LightHour(20), Is.False);
            Assert.That(d.LightWeather(AtcWeather.Fine), Is.True);
            Assert.That(d.LightWeather(new AtcWeather(3_000, double.PositiveInfinity)), Is.False);
            Assert.That(d.LightWeather(new AtcWeather(20_000, 200)), Is.False);
        }
    }
}
