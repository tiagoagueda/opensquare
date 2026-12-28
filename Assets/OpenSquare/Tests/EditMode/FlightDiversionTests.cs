using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Approach paths by category and diverted flights (issue #1449): the
    /// satellite procedure and the visual circuit, a plane keeping the approach
    /// it was given, planes that fly to another airport or off the map when the
    /// weather stays below the minima, and the saves of each version.
    /// </summary>
    public class FlightDiversionTests
    {
        static readonly FlightBounds Wide = new FlightBounds(-10_000, -10_000, 10_000, 10_000);

        static readonly ApproachProcedure[] Procedures = { ApproachProcedure.Instrument, ApproachProcedure.Rnav, ApproachProcedure.Visual };

        [TearDown]
        public void ResetRules() => AerodromeRules.Set(null, null);

        static AircraftType Jet() => new AircraftType { Key = 1, FullId = "test/jet" };

        static Airfield Field(long id = 7, double x0 = 0, double z0 = 0, int stands = 4)
        {
            var f = new Airfield(id);
            f.Runways.Add(new Runway(x0 - 1500, z0, x0 + 1500, z0, 10));
            for (int i = 0; i < stands; i++) f.Stands.Add(new Stand(x0 - 150 + 100 * i, 10, z0 + 300, 0));
            f.Taxiway.Add(new FlightPoint(x0 - 1400, 10, z0 + 150));
            f.Taxiway.Add(new FlightPoint(x0 + 1400, 10, z0 + 150));
            f.MovementsPerHour = 12;
            return f;
        }

        static Airfield Field(ApproachProcedure procedure)
        {
            Airfield f = Field();
            f.Procedures.Add(procedure);
            f.Procedures.Add(procedure);
            return f;
        }

        sealed class FogGate : IRunwayGate
        {
            public readonly HashSet<long> Fog = new HashSet<long>();
            public RunwayWeather Weather(long airfieldId, int runway, bool fromA) => Fog.Contains(airfieldId) ? RunwayWeather.BelowLanding : RunwayWeather.Open;
            public double ArrivalGapS(long airfieldId, int runway, bool fromA) => FlightPlans.ArrivalSpacingS;
        }

        static void Run(AirTraffic t, Airfield[] fields, double seconds)
        {
            var types = new[] { Jet() };
            for (double s = 0; s < seconds; s += 1) t.Step(1, fields, types, Wide);
        }

        static bool RunUntil(AirTraffic t, Airfield[] fields, Func<bool> done, double seconds = 4 * 3600)
        {
            var types = new[] { Jet() };
            for (double s = 0; s < seconds; s += 1)
            {
                if (done()) return true;
                t.Step(1, fields, types, Wide);
            }

            return done();
        }

        static byte[] Bytes(AirTraffic t)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream)) t.Write(w);
            return stream.ToArray();
        }

        static AirTraffic Load(byte[] bytes, int version = AirTraffic.FormatVersion)
        {
            var t = new AirTraffic();
            using var stream = new MemoryStream(bytes);
            using var r = new BinaryReader(stream);
            t.Read(r, version);
            Assert.That(stream.Position, Is.EqualTo(stream.Length), "the whole save is read");
            return t;
        }

        // ---------------------------------------------------------------- the paths

        [Test]
        public void EveryApproachStartsAtTheStackAndEndsDownTheGlideSlope()
        {
            foreach (FlightBounds bounds in new[] { Wide, new FlightBounds(-2000, -2000, 2000, 2000) })
            foreach (ApproachProcedure procedure in Procedures)
            foreach (bool fromA in new[] { true, false })
            for (double bearing = 0; bearing < 360; bearing += 45)
            {
                string what = $"{procedure} {fromA} {bearing} {bounds.MaxX}";
                Airfield f = Field(procedure);
                Runway r = f.Runways[0];
                FlightPath path = ApproachPaths.Path(f, r, fromA, bearing, bounds, procedure);
                FlightPoint fix = Holding.Fix(r, bearing, bounds);
                Assert.That(path.Start.GroundDistanceTo(fix), Is.LessThan(0.01), what + ": from the holding fix");
                Assert.That(path.Start.Y, Is.EqualTo(fix.Y).Within(0.01), what);
                Assert.That(path.End.Y, Is.EqualTo(r.Elevation).Within(0.01), what + ": down on the runway");

                // The last kilometre is lined up, on three degrees.
                FlightPoint kilometre = path.PointAt(path.Length - 1000);
                Assert.That(kilometre.Z, Is.EqualTo(0).Within(0.01), what + ": lined up");
                Assert.That(kilometre.Y - r.Elevation, Is.EqualTo(1000 * Math.Tan(3 * Math.PI / 180)).Within(0.5), what + ": on the slope");
                r.Direction(fromA, out double ux, out _);
                Assert.That((path.End.X - kilometre.X) * ux, Is.GreaterThan(990), what + ": the right way");

                double last = double.PositiveInfinity;
                for (double d = 0; d <= path.Length; d += 50)
                {
                    double y = path.PointAt(d).Y;
                    Assert.That(y, Is.LessThanOrEqualTo(last + 1e-6), what + $": never climbs, at {d}");
                    last = y;
                }
            }
        }

        [Test]
        public void AVisualCircuitIsLowBesideTheRunwayAndASatelliteFinalIsLong()
        {
            Airfield f = Field();
            Runway r = f.Runways[0];

            // Landing eastwards (from A), coming from the east: downwind beside the runway.
            var room = new FlightBounds(-20_000, -20_000, 20_000, 20_000);
            FlightPath visual = ApproachPaths.Path(f, r, true, 80, room, ApproachProcedure.Visual);
            bool downwind = false;
            for (double d = 0; d < visual.Length; d += 20)
            {
                FlightPoint p = visual.PointAt(d);
                if (Math.Abs(p.X) < 1000 && Math.Abs(p.Z) > 2000)
                {
                    downwind = true;
                    Assert.That(p.Y - r.Elevation, Is.LessThanOrEqualTo(ApproachPaths.CircuitHeightM + 1), "at circuit height");
                }

                Assert.That(p.X, Is.GreaterThan(-1500 - ApproachPaths.VisualFinalM - 1), "a short final");
            }

            Assert.That(downwind, Is.True, "it flies past the runway");

            // On a smaller map it is still coming down beside the runway, never too steeply.
            FlightPath near = ApproachPaths.Path(f, r, true, 80, Wide, ApproachProcedure.Visual);
            for (double d = 200; d < near.Length; d += 200)
            {
                Assert.That((near.PointAt(d - 200).Y - near.PointAt(d).Y) / 200, Is.LessThan(ApproachPaths.SteepestDescent + 0.03), $"at {d}");
            }

            Assert.That(ApproachPaths.FinalM(ApproachProcedure.Rnav), Is.GreaterThan(ApproachPaths.FinalM(ApproachProcedure.Instrument)));
            FlightPath rnav = ApproachPaths.Path(f, r, true, 0, Wide, ApproachProcedure.Rnav);
            Assert.That(rnav.PointAt(rnav.Length - 7000).Z, Is.EqualTo(0).Within(0.01), "lined up 7 km out");
            Assert.That(ApproachPaths.Path(f, r, true, 0, Wide, ApproachProcedure.Instrument).Length,
                Is.EqualTo(FlightPlans.Approach(f, r, true, 0, Wide).Length), "the instrument approach is the one there was");
        }

        [Test]
        public void ARunwayEndIsFlownByItsApproachCategory()
        {
            Assert.That(ApproachPaths.Of(ApproachCategory.Visual), Is.EqualTo(ApproachProcedure.Visual));
            Assert.That(ApproachPaths.Of(ApproachCategory.NonPrecision), Is.EqualTo(ApproachProcedure.Rnav));
            foreach (ApproachCategory c in Enum.GetValues(typeof(ApproachCategory)))
            {
                if (c > ApproachCategory.NonPrecision) Assert.That(ApproachPaths.Of(c), Is.EqualTo(ApproachProcedure.Instrument), c.ToString());
            }

            var seen = new HashSet<ApproachProcedure>();
            foreach (AirportPreset p in AirportPresets.All)
            {
                var rw = new AirportRunway(0f, 0f, 90f, AirportPresets.ClampRunway(p, 0), 45f, 20f, 20f);
                var a = new Airport { TypeId = p.TypeId, Runway = rw, Side = 1, Plan = AirportPresets.Build(p, rw, 1) };
                Airfield f = a.ToAirfield();
                Assert.That(f.Procedures.Count, Is.EqualTo(2 * f.Runways.Count), p.Id);
                for (int r = 0; r < f.Runways.Count; r++)
                {
                    Assert.That(f.ProcedureOf(r, true), Is.EqualTo(ApproachPaths.Of(a.Atc.End(f.RunwayId(r), 0).Category)), p.Id);
                    Assert.That(f.ProcedureOf(r, false), Is.EqualTo(ApproachPaths.Of(a.Atc.End(f.RunwayId(r), 1).Category)), p.Id);
                    seen.Add(f.ProcedureOf(r, true));
                }
            }

            Assert.That(seen.Count, Is.GreaterThan(1), "the presets fly more than one kind");
            Assert.That(Field().ProcedureOf(0, true), Is.EqualTo(ApproachProcedure.Instrument), "an airfield that says nothing");
        }

        [Test]
        public void PlanesFlyTheirProcedureAndKeepItWhenTheKitChanges()
        {
            foreach (ApproachProcedure procedure in new[] { ApproachProcedure.Rnav, ApproachProcedure.Visual })
            {
                var fields = new[] { Field(procedure) };
                var t = new AirTraffic { Seed = 3 };
                Assert.That(RunUntil(t, fields, () => t.Aircraft.Any(a => a.Phase == FlightPhase.Approach && a.Agent.Distance > 500)), Is.True);
                Aircraft plane = t.Aircraft.First(a => a.Phase == FlightPhase.Approach);
                Assert.That(plane.Procedure, Is.EqualTo(procedure));
                FlightPose before = plane.PoseOn(fields[0]);

                fields[0].Procedures.Clear();
                AirTraffic loaded = Load(Bytes(t));
                Run(t, fields, 5);
                FlightPose after = plane.PoseOn(fields[0]);
                Assert.That(Math.Sqrt(Math.Pow(after.X - before.X, 2) + Math.Pow(after.Z - before.Z, 2)), Is.LessThan(1200), "no jump to another path");
                Assert.That(plane.Procedure, Is.EqualTo(procedure));
                Run(loaded, fields, 5);
                Run(t, fields, 1800);
                Run(loaded, fields, 1800);
                Assert.That(Bytes(loaded), Is.EqualTo(Bytes(t)), "a loaded game flies on the same");
                Assert.That(t.Landings, Is.GreaterThan(0));
            }
        }

        // ---------------------------------------------------------------- diversions

        [Test]
        public void AHeldPlaneDivertsToTheOtherAirportAndLandsThere()
        {
            var weather = new FogGate();
            weather.Fog.Add(7);
            Airfield home = Field(), other = Field(8, 2000, 6000, 12);
            other.MovementsPerHour = 0.01;
            var fields = new[] { home, other };
            var t = new AirTraffic { Seed = 3, RunwayGate = weather, DivertAfterS = 600 };
            Assert.That(RunUntil(t, fields, () => t.Aircraft.Any(a => a.Phase == FlightPhase.Diverting && a.Stand > 0)), Is.True);
            Aircraft plane = t.Aircraft.First(a => a.Phase == FlightPhase.Diverting && a.Stand > 0);
            Assert.That(plane.AirfieldId, Is.EqualTo(8));
            Assert.That(plane.Diverted, Is.True);
            Assert.That(plane.HoldsStand, Is.True, "its stand is kept");
            Assert.That(t.Diversions, Is.GreaterThan(0));

            // It flies on without a jump, into the stack and down.
            var types = new[] { Jet() };
            FlightPose last = plane.PoseOn(other);
            bool stacked = false;
            for (int s = 0; s < 3 * 3600 && plane.Phase != FlightPhase.AtStand; s++)
            {
                t.Step(1, fields, types, Wide);
                Assert.That(t.Aircraft.Count(a => a.HoldsStand && a.AirfieldId == 8 && a.Stand == plane.Stand), Is.EqualTo(1), "one plane to a stand");
                FlightPose now = plane.PoseOn(other);
                if (plane.Airborne)
                {
                    double moved = Math.Sqrt(Math.Pow(now.X - last.X, 2) + Math.Pow(now.Z - last.Z, 2));
                    Assert.That(moved, Is.LessThan(400), $"no jump in {plane.Phase}");
                }

                stacked |= plane.Phase == FlightPhase.Stack;
                last = now;
            }

            Assert.That(stacked, Is.True, "through the other airport's stack");
            Assert.That(plane.Phase, Is.EqualTo(FlightPhase.AtStand), "it landed there");
            Assert.That(plane.AirfieldId, Is.EqualTo(8));
        }

        [Test]
        public void WithNoOtherAirportItLeavesTheMap()
        {
            var weather = new FogGate();
            weather.Fog.Add(7);
            var fields = new[] { Field() };
            var t = new AirTraffic { Seed = 3, RunwayGate = weather, DivertAfterS = 600 };
            Assert.That(RunUntil(t, fields, () => t.Aircraft.Any(a => a.Phase == FlightPhase.Diverting)), Is.True);
            Aircraft plane = t.Aircraft.First(a => a.Phase == FlightPhase.Diverting);
            Assert.That(plane.Stand, Is.EqualTo(0));
            Assert.That(plane.HoldsStand, Is.False);
            Assert.That(t.DivertedAway, Is.EqualTo(t.Diversions));
            int id = plane.Id;
            Assert.That(RunUntil(t, fields, () => t.Aircraft.All(a => a.Id != id), 900), Is.True, "gone off the map");
            FlightPose end = plane.PoseOn(fields[0]);
            Assert.That(Math.Max(Math.Abs(end.X), Math.Abs(end.Z)), Is.GreaterThan(10_000), "beyond its edge");
        }

        [Test]
        public void APlaneDivertsOnceAndLeavesTheNextTime()
        {
            var weather = new FogGate();
            weather.Fog.Add(7);
            Airfield other = Field(8, 2000, 6000, 12);
            other.MovementsPerHour = 0.01;
            var fields = new[] { Field(), other };
            var t = new AirTraffic { Seed = 3, RunwayGate = weather, DivertAfterS = 600 };
            Assert.That(RunUntil(t, fields, () => t.Aircraft.Any(a => a.Phase == FlightPhase.Diverting && a.AirfieldId == 8)), Is.True);
            Aircraft plane = t.Aircraft.First(a => a.Phase == FlightPhase.Diverting && a.AirfieldId == 8);
            weather.Fog.Remove(7);
            weather.Fog.Add(8);
            Assert.That(RunUntil(t, fields, () => plane.Phase == FlightPhase.Diverting && plane.Stand == 0), Is.True,
                "off the map the second time, though the first airport is open again");
            Assert.That(t.DivertedAway, Is.GreaterThan(0));
        }

        [Test]
        public void ASaveMidDiversionFliesOnAlike()
        {
            foreach (bool two in new[] { true, false })
            {
                var weather = new FogGate();
                weather.Fog.Add(7);
                Airfield[] fields = two ? new[] { Field(), Field(8, 2000, 6000, 12) } : new[] { Field() };
                var a = new AirTraffic { Seed = 3, RunwayGate = weather, DivertAfterS = 600, HourOfDay = 9 };
                Assert.That(RunUntil(a, fields, () => a.Aircraft.Any(p => p.Phase == FlightPhase.Diverting && p.Agent.Distance > 2000)), Is.True);
                byte[] saved = Bytes(a);
                AirTraffic b = Load(saved);
                b.RunwayGate = weather;
                b.DivertAfterS = 600;
                b.HourOfDay = 9;
                Assert.That(Bytes(b), Is.EqualTo(saved));
                Assert.That(b.Diversions, Is.EqualTo(a.Diversions).And.GreaterThan(0));
                Assert.That(b.DivertedAway, Is.EqualTo(a.DivertedAway));
                Run(a, fields, 3600);
                Run(b, fields, 3600);
                Assert.That(Bytes(b), Is.EqualTo(Bytes(a)), two ? "to another airport" : "off the map");
            }
        }

        // ---------------------------------------------------------------- older saves

        /// <summary>The length of an older version's save: the layout has only ever been appended to.</summary>
        static int LengthOf(AirTraffic t, Airfield[] fields, int version)
        {
            int runways = fields.Sum(f => t.StateOf(f.Id).Runways.Count), planes = t.Aircraft.Count;
            int length = 8 + 4 + 4 + 8 + 8 + 4 + fields.Length * (8 + 8 + 8 + 1 + 4) + runways * (1 + 8 + 8 + 64) +
                         4 + planes * (4 + 4 + 8 + 4 + 1 + 4 + 8 + 1 + 8 + 8 + 8);
            if (version >= 2) length += 8 + planes * (4 + 8 + 8);
            if (version >= 4) length += runways * (4 + 4 + 4);
            return length;
        }

        [Test]
        public void EveryOlderSaveStillLoadsAndFliesOn()
        {
            Assert.That(AirTraffic.FormatVersion, Is.EqualTo(6));   // 5 is in FreighterFlightsTests
            var fields = new[] { Field(), Field(8, 2000, 6000) };
            var t = new AirTraffic { Seed = 3, HourOfDay = 9 };
            Run(t, fields, 2 * 3600);
            Assert.That(t.Aircraft.Count, Is.GreaterThan(0));
            byte[] now = Bytes(t);
            for (int version = 1; version <= 4; version++)
            {
                AirTraffic old = Load(now.Take(LengthOf(t, fields, version)).ToArray(), version);
                Assert.That(old.Aircraft.Count, Is.EqualTo(t.Aircraft.Count), "version " + version);
                Assert.That(old.Landings, Is.EqualTo(t.Landings));
                Assert.That(old.GoArounds, Is.EqualTo(version >= 2 ? t.GoArounds : 0));
                Assert.That(old.Diversions + old.DivertedAway, Is.EqualTo(0));
                Assert.That(old.LogSeconds, Is.EqualTo(0));
                Assert.That(old.Aircraft.All(a => a.Procedure == ApproachProcedure.Instrument && !a.Diverted), Is.True);
                for (int i = 0; i < old.Aircraft.Count; i++)
                {
                    // Before version 3 a stand was saved by its place, now by its id; planes without one had -1.
                    int was = t.Aircraft[i].Stand;
                    Assert.That(old.Aircraft[i].Stand, Is.EqualTo(version < 3 ? was + 1 : was));
                }

                long landed = old.Landings;
                Run(old, fields, 2 * 3600);
                Assert.That(old.Landings, Is.GreaterThan(landed), "version " + version + " flies on");
            }
        }
    }
}
