using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Politics.Policies;
using OpenSquare.Core.Sky;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What an airport really flies (issue #1436): the movements logged by hour
    /// and aircraft type, the daily traffic profile, the runway ends by the
    /// climate's wind, the region's movement cap, and the noise contours'
    /// sources made of them.
    /// </summary>
    public class AirportMovementsTests
    {
        static readonly FlightBounds Bounds = new FlightBounds(-2000, -2000, 2000, 2000);

        [TearDown]
        public void ResetRules() => AerodromeRules.Set(null, null);

        static AircraftType Jet(uint key = 1) => new AircraftType { Key = key, FullId = "test/jet" + key };

        static Airfield Field(int runways = 1)
        {
            var f = new Airfield(7);
            for (int i = 0; i < runways; i++) f.Runways.Add(new Runway(-1500, -2000 * i, 1500, -2000 * i, 10));
            foreach (double x in new[] { -150.0, -50.0, 50.0, 150.0 }) f.Stands.Add(new Stand(x, 10, 300, 0));
            f.Taxiway.Add(new FlightPoint(-1400, 10, 150));
            f.Taxiway.Add(new FlightPoint(1400, 10, 150));
            f.MovementsPerHour = 12;
            return f;
        }

        static void Run(AirTraffic t, Airfield f, AircraftType[] types, double seconds)
        {
            var fields = new[] { f };
            for (double s = 0; s < seconds; s += 1) t.Step(1, fields, types, Bounds);
        }

        static double SumAt(List<AirportNoiseSource> sources, int hour) =>
            sources.Sum(s => s.Movements.Sum(m => m.TakeOffs[hour] + m.Landings[hour]));

        static byte[] Bytes(MovementLog log)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream)) log.Write(w);
            return stream.ToArray();
        }

        // ---------------------------------------------------------------- the profile

        [Test]
        public void TheDayHasItsPeaksAndSumsToTheBusyHours()
        {
            double[] day = DailyTraffic.Profile();
            Assert.That(day.Length, Is.EqualTo(24));
            Assert.That(day.Sum(), Is.EqualTo(FlightPlans.FlyingHoursPerDay).Within(0.03));
            Assert.That(day.Max(), Is.EqualTo(1));
            Assert.That(day.Min(), Is.GreaterThan(0));
            Assert.That(day[3], Is.LessThan(day[8] / 5), "a quiet night");
            Assert.That(DailyTraffic.Profile(0), Is.All.EqualTo(1.0), "switched off by the ruleset");
            Assert.That(DailyTraffic.Profile(5000)[3], Is.EqualTo((1 + day[3]) / 2).Within(1e-12));

            var rules = new NoiseRules();
            Assert.That(rules.DailyProfileBp, Is.EqualTo(10_000));
            rules.Apply("daily_profile_bp", "2500");
            Assert.That(rules.DailyProfileBp, Is.EqualTo(2500));
            Assert.Throws<FormatException>(() => rules.Apply("daily_profile_bp", "10001"));

            double[] hours = AirportNoise.HourlyMovements(Field(), null, day);
            Assert.That(hours[8], Is.EqualTo(12));
            Assert.That(hours[3], Is.EqualTo(12 * day[3]));
            Assert.That(AirportNoise.HourlyMovements(Field(), new AirportCurfew(CurfewScheme.None, 6, NoiseRules.Default), day)[8], Is.EqualTo(6));
        }

        [Test]
        public void AQuietHourBringsFewerPlanes()
        {
            long Landings(double share)
            {
                var t = new AirTraffic { Seed = 5, ArrivalShare = id => share };
                Run(t, Field(), new[] { Jet() }, 12 * 3600);
                return t.Landings;
            }

            long busy = Landings(1), half = Landings(0.5), none = Landings(0);
            Assert.That(busy, Is.GreaterThan(40));
            Assert.That(none, Is.EqualTo(0));
            Assert.That((double)half / busy, Is.InRange(0.3, 0.7));
        }

        [Test]
        public void AQuotaUnderOneMovementStillLetsOneFly()
        {
            var gate = new CurfewGate { Curfew = new AirportCurfew(CurfewScheme.ShoulderQuota, 0, NoiseRules.Default), UsualPerHour = id => 1 };
            gate.SetTime(22, 5); // the shoulder: half the usual
            Assert.That(gate.Closed(7), Is.False);
            gate.Moved(7);
            Assert.That(gate.Closed(7), Is.True);
        }

        [Test]
        public void TheHoursCountSurvivesASave()
        {
            var cap = new AirportCurfew(CurfewScheme.None, 2, NoiseRules.Default);
            var gate = new CurfewGate { Curfew = cap, UsualPerHour = id => 12 };
            gate.SetTime(12, 111);
            gate.Moved(9);
            gate.Moved(7);
            gate.Moved(7);
            Assert.That(gate.Closed(7), Is.True);

            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) gate.Write(w);
            stream.Position = 0;
            var loaded = new CurfewGate { Curfew = cap, UsualPerHour = id => 12 };
            loaded.Moved(3);
            using (var r = new BinaryReader(stream, System.Text.Encoding.UTF8, true)) loaded.Read(r);
            Assert.That(stream.Position, Is.EqualTo(stream.Length));
            loaded.SetTime(12, 111);
            Assert.That(loaded.Closed(7), Is.True, "still used up in the same hour");
            Assert.That(loaded.CountOf(9), Is.EqualTo(1));
            Assert.That(loaded.CountOf(3), Is.EqualTo(0));
            loaded.SetTime(13, 112);
            Assert.That(loaded.Closed(7), Is.False);
            gate.Clear();
            Assert.That(gate.CountOf(7), Is.EqualTo(0));
        }

        // ---------------------------------------------------------------- the log

        [Test]
        public void MovementsAreLoggedByHourAndTypeAndSurviveASave()
        {
            var types = new[] { Jet(1), Jet(2) };
            Airfield f = Field();
            var t = new AirTraffic { Seed = 5 };
            Run(t, f, types, 3600);
            long before = t.TakeOffs + t.Landings;
            Assert.That(t.StateOf(7).Runways[0].Log.Total, Is.EqualTo(0), "no hour given, nothing logged");

            t.HourOfDay = 7;
            Run(t, f, types, 2 * 3600);
            long at7 = t.TakeOffs + t.Landings - before;
            t.HourOfDay = 15;
            Run(t, f, types, 2 * 3600);
            long at15 = t.TakeOffs + t.Landings - before - at7;
            MovementLog log = t.StateOf(7).Runways[0].Log;
            double Hour(int h) => types.Sum(x => log.Count(x.Key, h, true) + log.Count(x.Key, h, false));
            Assert.That(at7, Is.GreaterThan(0));
            Assert.That(Hour(7), Is.EqualTo(at7));
            Assert.That(Hour(15), Is.EqualTo(at15));
            Assert.That(log.Total, Is.EqualTo(at7 + at15));
            Assert.That(log.Seconds[7], Is.EqualTo(7200));
            Assert.That(log.Counts.Count, Is.EqualTo(2), "both types");

            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) t.Write(w);
            stream.Position = 0;
            var loaded = new AirTraffic();
            using (var r = new BinaryReader(stream)) loaded.Read(r, AirTraffic.FormatVersion);
            Assert.That(loaded.LogSeconds, Is.EqualTo(t.LogSeconds).And.EqualTo(4 * 3600));
            Assert.That(Bytes(loaded.StateOf(7).Runways[0].Log), Is.EqualTo(Bytes(log)));

            // After six hours the log goes to the contours.
            Assert.That(t.LogsPublished, Is.EqualTo(0));
            Run(t, f, types, 2 * 3600);
            Assert.That(t.LogsPublished, Is.EqualTo(1));
            Assert.That(t.StateOf(7).Runways[0].Log.Total, Is.EqualTo(0));
            Assert.That(t.StateOf(7).Runways[0].Logged.Total, Is.GreaterThan(0));
        }

        [Test]
        public void AnOlderPeriodCountsHalf()
        {
            var sum = new MovementLog();
            var period = new MovementLog();
            period.Add(4, 8, true);
            period.Add(4, 8, true);
            period.Seconds[8] = 100;
            sum.Fold(period);
            Assert.That(period.Total, Is.EqualTo(0));
            Assert.That(period.Seconds[8], Is.EqualTo(0));
            period.Add(4, 8, true);
            period.Add(9, 0, false);
            period.Seconds[8] = 60;
            sum.Fold(period);
            Assert.That(sum.Count(4, 8, true), Is.EqualTo(2));
            Assert.That(sum.Count(9, 0, false), Is.EqualTo(1));
            Assert.That(sum.Seconds[8], Is.EqualTo(110));
            for (int i = 0; i < 20; i++) sum.Fold(new MovementLog());
            Assert.That(sum.Counts, Is.Empty, "and is forgotten in the end");
        }

        // ---------------------------------------------------------------- the contours' sources

        [Test]
        public void TheEstimateFollowsTheProfileOverEveryRunway()
        {
            double[] day = DailyTraffic.Profile();
            Airfield f = Field(2);
            var types = new[] { Jet(1), Jet(2) };
            List<AirportNoiseSource> sources = AirportMovements.Sources(f, types, null, day);
            Assert.That(sources.Select(s => s.Runway), Is.EqualTo(new[] { 0, 1 }));
            Assert.That(sources[0].Movements.Count, Is.EqualTo(2));
            for (int h = 0; h < 24; h++) Assert.That(SumAt(sources, h), Is.EqualTo(12 * day[h]).Within(1e-9), "hour " + h);

            var ban = new AirportCurfew(CurfewScheme.NightBan, 5, NoiseRules.Default);
            sources = AirportMovements.Sources(f, types, ban, day);
            Assert.That(SumAt(sources, 2), Is.EqualTo(0));
            Assert.That(SumAt(sources, 12), Is.EqualTo(5).Within(1e-9), "the cap");
        }

        [Test]
        public void WhatWasLoggedOutweighsTheEstimate()
        {
            Airfield f = Field();
            var state = new AirTraffic.AirfieldState { Id = 7 };
            state.Runways.Add(new AirTraffic.RunwayState { Id = f.RunwayId(0) });
            MovementLog logged = state.Runways[0].Logged;
            logged.Seconds[8] = 2 * AirportMovements.EstimateSeconds; // 1 800 s
            // Only the second type flew: ten take-offs and ten landings, 20 an hour of each.
            for (int i = 0; i < 20; i++) logged.Add(2, 8, i % 2 == 0);
            var types = new[] { Jet(1), Jet(2) };
            List<AirportNoiseSource> sources = AirportMovements.Sources(f, types, null, null, state);
            TypeMovements one = sources[0].Movements.Single(m => m.Type.Key == 1), two = sources[0].Movements.Single(m => m.Type.Key == 2);
            Assert.That(one.TakeOffs[8], Is.EqualTo(3 / 3.0).Within(1e-9), "a third of the estimate is left");
            Assert.That(two.TakeOffs[8], Is.EqualTo((2 * 20 + 3) / 3.0).Within(1e-9));
            Assert.That(one.TakeOffs[9], Is.EqualTo(3).Within(1e-9), "an hour not watched is estimated");

            // The rule holds whatever was logged before it.
            sources = AirportMovements.Sources(f, types, new AirportCurfew(CurfewScheme.None, 10, NoiseRules.Default), null, state);
            Assert.That(SumAt(sources, 8), Is.EqualTo(10).Within(1e-9));

            // A type no longer offered was heard all the same.
            Assert.That(AirportMovements.Sources(f, new[] { Jet(1) }, null, null, state)[0].Movements.Count, Is.EqualTo(2));
        }

        // ---------------------------------------------------------------- the wind

        static Climate Windy(float from, float speed = 6f)
        {
            var c = new Climate();
            for (int m = 0; m < 12; m++)
            {
                c.WindFrom[m] = from;
                c.WindSpeed[m] = speed;
            }

            return c;
        }

        [Test]
        public void TheRunwayEndsAreSharedByTheClimatesWind()
        {
            Assert.That(RunwayPerformance.FromAShare(null, 90), Is.EqualTo(0.5));
            double into = RunwayPerformance.FromAShare(Windy(90), 90);
            Assert.That(into, Is.InRange(0.7, 0.99), "planes take off into the usual wind");
            Assert.That(RunwayPerformance.FromAShare(Windy(270), 90), Is.EqualTo(1 - into).Within(1e-9));
            Assert.That(RunwayPerformance.FromAShare(Windy(0), 90), Is.EqualTo(0.5).Within(1e-9), "across: either way");

            Airfield f = Field(2);
            f.Runways[1] = new Runway(1500, -2000, -1500, -2000, 10); // drawn the other way round
            List<AirportNoiseSource> sources = AirportMovements.Sources(f, new[] { Jet() }, null, null, null, r =>
            {
                r.Direction(true, out double ux, out double uz);
                return RunwayPerformance.FromAShare(Windy(90), FlightPlans.BearingOf(ux, uz));
            });
            Assert.That(sources[0].FromAShare, Is.EqualTo(into).Within(1e-6));
            Assert.That(sources[1].FromAShare, Is.EqualTo(1 - into).Within(1e-6), "parallel runways are used the same way");
        }

        // ---------------------------------------------------------------- the region's cap

        [Test]
        public void TheRegionsCapHoldsUntilTheCitySetsItsOwn()
        {
            var au = new AerodromeRegion("au", new[] { "AU" }).Set("cap_default_per_hour", "80");
            NoiseRules rules = NoiseRules.Read(null, new[] { au }).ForCountry("AU");
            PolicyCatalog catalog = PolicyCatalog.WithDefaults();
            Assert.That(PolicyEffects.AirportCurfewOf(null, catalog, rules).CapPerHour, Is.EqualTo(80));
            var book = new PolicyBook();
            Assert.That(PolicyEffects.AirportCurfewOf(book, catalog, rules).CapPerHour, Is.EqualTo(80));
            Assert.That(PolicyEffects.AirportCurfewOf(book, catalog, NoiseRules.Default).IsAny, Is.False);
            book.Enact(PolicyDefaults.AirportCurfew, 0, 2, 5);
            AirportCurfew both = PolicyEffects.AirportCurfewOf(book, catalog, rules);
            Assert.That(both.CapPerHour, Is.EqualTo(80));
            Assert.That(both.Scheme, Is.EqualTo(CurfewScheme.ShoulderQuota));
            book.Enact(PolicyDefaults.AirportMovementCap, 0, 120, 5);
            Assert.That(PolicyEffects.AirportCurfewOf(book, catalog, rules).CapPerHour, Is.EqualTo(120), "the city's own, even a higher one");
        }
    }
}
