using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Politics.Policies;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Traffic;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Airport noise contours, zoning, insulation and curfews (issue #1422, decisions AX6 and AX7):
    /// the rules table and its regions, Lden and DNL weights, the contours along a runway's tracks,
    /// what a curfew does to them, zoning verdicts, the insulation programme, the policies and the
    /// gate that holds the flights to a curfew and a cap.
    /// </summary>
    public class AirportNoiseTests
    {
        static readonly FlightBounds Bounds = new FlightBounds(-2000, -2000, 2000, 2000);

        [SetUp]
        public void Reset()
        {
            AerodromeRules.Set(null, null);
            AirportNoise.InsulatedShare = 0;
        }

        [TearDown]
        public void Restore()
        {
            AerodromeRules.Set(null, null);
            AirportNoise.InsulatedShare = 0;
        }

        static AerodromeRegion UsRegion() => new AerodromeRegion("us", new[] { "US" })
            .Set("metric_dnl", "true").Set("evening_penalty_db", "0").Set("evening_from_h", "22").Set("night_from_h", "22").Set("zone_warn_db", "0");

        static AircraftType Jet() => new AircraftType { Key = 1, FullId = "test/jet" };

        /// <summary>A 3 km runway along X (from A at the west end), four stands, 12 movements an hour.</summary>
        static Airfield Field()
        {
            var f = new Airfield(7);
            f.Runways.Add(new Runway(-1500, 0, 1500, 0, 10));
            foreach (double x in new[] { -150.0, -50.0, 50.0, 150.0 }) f.Stands.Add(new Stand(x, 10, 300, 0));
            f.Taxiway.Add(new FlightPoint(-1400, 10, 150));
            f.Taxiway.Add(new FlightPoint(1400, 10, 150));
            f.MovementsPerHour = 12;
            return f;
        }

        static NumberLayer Build(double[] hours, NoiseRules rules = null, double fromA = 0.5)
        {
            var layers = new NumberLayerSet(-30000f, -30000f, 60000f, 60000f, 8f);
            NumberLayer layer = AirportNoise.Layer(layers);
            var source = new AirportNoiseSource { Field = Field(), Types = new[] { Jet() }, MovementsPerHour = hours, FromAShare = fromA };
            AirportNoise.Build(new[] { source }, layer, rules ?? NoiseRules.Default);
            return layer;
        }

        static double[] AllDay(double perHour = 12) => Enumerable.Repeat(perHour, 24).ToArray();

        static double[] OnlyHour(int hour, double perHour = 12)
        {
            var h = new double[24];
            h[hour] = perHour;
            return h;
        }

        // ---------------------------------------------------------------- the rules

        [Test]
        public void TheDefaultsAreLdenWithTheEuWarningAndARegionMayHaveDnl()
        {
            NoiseRules d = NoiseRules.Default;
            Assert.That(d.MetricName, Is.EqualTo("Lden"));
            Assert.That(d.ZoneRefuseDb, Is.EqualTo(65));
            Assert.That(d.ZoneWarnDb, Is.EqualTo(55));
            Assert.That(d.PenaltyDb(12), Is.EqualTo(0));
            Assert.That(d.PenaltyDb(20), Is.EqualTo(5), "evening 19:00 to 23:00");
            Assert.That(d.PenaltyDb(23), Is.EqualTo(10));
            Assert.That(d.PenaltyDb(3), Is.EqualTo(10));
            Assert.That(d.PenaltyDb(7), Is.EqualTo(0));
            Assert.That(d.Weight(3), Is.EqualTo(10).Within(1e-9));

            // As the shipped rulesets' US region (AerodromeRegionTests reads theirs).
            NoiseRules table = NoiseRules.Read(null, new[] { UsRegion() });
            NoiseRules us = table.ForCountry("us");
            Assert.That(us.MetricName, Is.EqualTo("DNL"));
            Assert.That(us.PenaltyDb(20), Is.EqualTo(0), "no evening weight in DNL");
            Assert.That(us.PenaltyDb(22), Is.EqualTo(10), "DNL's night starts at 22:00");
            Assert.That(us.ZoneWarnDb, Is.EqualTo(0), "the US refuses and does not warn");
            Assert.That(d.ForCountry("PT").MetricName, Is.EqualTo("Lden"));
            Assert.That(table.MetricDnl, Is.False, "the table itself is untouched");

            var rules = new AerodromeRules { Noise = table };
            AerodromeRules.Set(rules, "US");
            Assert.That(AerodromeRules.NoiseNow.MetricName, Is.EqualTo("DNL"));
            AerodromeRules.Set(rules, "FR");
            Assert.That(AerodromeRules.NoiseNow.MetricName, Is.EqualTo("Lden"));
        }

        [Test]
        public void ARulesetTableIsReadWithItsRegionsAndWrongFieldsAreRefused()
        {
            var fields = new[] { new KeyValuePair<string, string>("zone_refuse_db", "67"), new KeyValuePair<string, string>("night_waves_exempt", "true") };
            var au = new AerodromeRegion("au", new[] { "AU" }).Set("ban_from_h", "23").Set("ban_to_h", "6").Set("cap_default_per_hour", "80");
            NoiseRules rules = NoiseRules.Read(fields, new[] { au });
            Assert.That(rules.ZoneRefuseDb, Is.EqualTo(67));
            Assert.That(rules.NightWavesExempt, Is.True);
            Assert.That(rules.ForCountry("AU").CapDefaultPerHour, Is.EqualTo(80));
            Assert.That(rules.ForCountry("DE").CapDefaultPerHour, Is.EqualTo(0));
            Assert.That(rules.ForCountry("US").MetricDnl, Is.False, "nothing is built in (issue #1445)");

            Assert.Throws<FormatException>(() => new NoiseRules().Apply("no_such_field", "1"));
            Assert.Throws<FormatException>(() => new NoiseRules().Apply("zone_refuse_db", "500"));
            Assert.Throws<FormatException>(() => new NoiseRules().Apply("metric_dnl", "maybe"));
            Assert.Throws<FormatException>(() => NoiseRules.Read(new[] { new KeyValuePair<string, string>("map_to_db", "50") }, null), "the map must not end below where it starts");
            Assert.Throws<FormatException>(() => NoiseRules.Read(new[] { new KeyValuePair<string, string>("zone_warn_db", "70") }, null), "warn above refuse");
            var twice = new[] { new AerodromeRegion("a", new[] { "AU" }), new AerodromeRegion("b", new[] { "AU" }) };
            Assert.Throws<FormatException>(() => NoiseRules.Read(null, twice));
            foreach (string key in NoiseRules.Keys) Assert.That(key, Does.Match("^[a-z0-9_]+$"));
        }

        [Test]
        public void TheNoiseTableRidesOnTheAerodromeRulesAndTakesTheCountryRegion()
        {
            NoiseRules noise = NoiseRules.Read(new[] { new KeyValuePair<string, string>("zone_refuse_db", "68") },
                new[] { new AerodromeRegion("us", new[] { "US" }).Set("metric_dnl", "true").Set("zone_refuse_db", "65") });
            AerodromeRules rules = AerodromeRules.Read(null, null);
            rules.Noise = noise;
            AerodromeRules.Set(rules, "US");
            Assert.That(AerodromeRules.NoiseNow.ZoneRefuseDb, Is.EqualTo(65));
            Assert.That(AerodromeRules.NoiseNow.MetricDnl, Is.True);
            AerodromeRules.Set(rules, "PT");
            Assert.That(AerodromeRules.NoiseNow.ZoneRefuseDb, Is.EqualTo(68));
        }

        // ---------------------------------------------------------------- the contours

        [Test]
        public void ContoursFollowTheRunwaysTracksAndFallWithDistance()
        {
            NumberLayer layer = Build(AllDay());
            float under = layer.Sample(3000, 0), further = layer.Sample(8000, 0), far = layer.Sample(14000, 0);
            Assert.That(under, Is.GreaterThan(further));
            Assert.That(further, Is.GreaterThan(far));
            Assert.That(under, Is.GreaterThan(65), "an airport of twelve movements an hour is loud under the climb-out");

            float beside = layer.Sample(3000, 3000);
            Assert.That(beside, Is.LessThan(under - 5), "a few km to the side is much quieter");
            Assert.That(layer.Sample(3000, 3000), Is.EqualTo(layer.Sample(3000, -3000)).Within(0.2), "symmetric about the runway");
            // Both ends are used by half the movements each.
            Assert.That(layer.Sample(-3000, 0), Is.EqualTo(under).Within(0.5));
            Assert.That(layer.Sample(0, 20000), Is.EqualTo(0f), "nothing is heard that far abeam");
        }

        [Test]
        public void TheContoursNestAndTheirAreasShrinkWithTheLevel()
        {
            NumberLayer layer = Build(AllDay());
            double a55 = AirportNoise.AreaOver(layer, 55), a60 = AirportNoise.AreaOver(layer, 60), a65 = AirportNoise.AreaOver(layer, 65), a70 = AirportNoise.AreaOver(layer, 70);
            Assert.That(a55, Is.GreaterThan(a60));
            Assert.That(a60, Is.GreaterThan(a65));
            Assert.That(a65, Is.GreaterThan(a70));
            Assert.That(a70, Is.GreaterThan(0));
            Assert.That(AirportNoise.ContourLevels(NoiseRules.Default), Is.EqualTo(new[] { 55.0, 60.0, 65.0, 70.0 }));
        }

        [Test]
        public void ANightMovementCountsTenDecibelsMoreThanADayOne()
        {
            NumberLayer day = Build(OnlyHour(12, 150)), night = Build(OnlyHour(3, 150)), evening = Build(OnlyHour(20, 150));
            foreach (float x in new[] { 2500f, 4000f, 7000f })
            {
                Assert.That(night.Sample(x, 0) - day.Sample(x, 0), Is.EqualTo(10).Within(0.05), "night at " + x);
                Assert.That(evening.Sample(x, 0) - day.Sample(x, 0), Is.EqualTo(5).Within(0.05), "evening at " + x);
            }
        }

        [Test]
        public void DnlCountsTheEveningAsDayAndStartsTheNightAtTen()
        {
            NoiseRules us = NoiseRules.Read(null, new[] { UsRegion() }).ForCountry("US");
            NumberLayer eveningDnl = Build(OnlyHour(20, 150), us), day = Build(OnlyHour(12, 150), us), late = Build(OnlyHour(22, 150), us);
            Assert.That(eveningDnl.Sample(3000, 0), Is.EqualTo(day.Sample(3000, 0)).Within(0.05));
            Assert.That(late.Sample(3000, 0) - day.Sample(3000, 0), Is.EqualTo(10).Within(0.05));
        }

        [Test]
        public void ACurfewCutsTheContoursAndTheNightBanIsWorthMoreThanItsHours()
        {
            var rules = NoiseRules.Default;
            double[] free = AirportNoise.HourlyMovements(Field(), null);
            double[] banned = AirportNoise.HourlyMovements(Field(), new AirportCurfew(CurfewScheme.NightBan, 0, rules));
            Assert.That(free.Sum(), Is.EqualTo(24 * 12).Within(1e-9));
            Assert.That(banned.Sum(), Is.EqualTo(17 * 12).Within(1e-9), "seven hours of 23:00 to 06:00 lose their movements");

            NumberLayer open = Build(free), closed = Build(banned);
            double drop = open.Sample(5000, 0) - closed.Sample(5000, 0);
            // Seven hours of 10 dB heavy night make up 7*10 of (7*10 + 4*3.16 + 13): the ban takes more than 4 dB off.
            Assert.That(drop, Is.GreaterThan(4));
            Assert.That(AirportNoise.AreaOver(closed, 55), Is.LessThan(AirportNoise.AreaOver(open, 55)));
            Assert.That(AirportNoise.AreaOver(closed, 65), Is.LessThan(AirportNoise.AreaOver(open, 65)));
        }

        [Test]
        public void ACapLowersTheContoursAndAnEmptyAirportMakesNone()
        {
            double[] capped = AirportNoise.HourlyMovements(Field(), new AirportCurfew(CurfewScheme.None, 6, NoiseRules.Default));
            Assert.That(capped.All(v => Math.Abs(v - 6) < 1e-9), Is.True);
            Assert.That(Build(capped).Sample(5000, 0), Is.LessThan(Build(AllDay()).Sample(5000, 0)));
            Assert.That(Build(new double[24]).IsEmpty, Is.True);
            var types = new AirportNoiseSource { Field = Field(), Types = new AircraftType[0], MovementsPerHour = AllDay() };
            var layers = new NumberLayerSet(-30000f, -30000f, 60000f, 60000f, 8f);
            AirportNoise.Build(new[] { types }, AirportNoise.Layer(layers), NoiseRules.Default);
            Assert.That(layers.Get(AirportNoise.LayerName).IsEmpty, Is.True, "no plane takes the airport: no noise");
        }

        [Test]
        public void AWindThatFavoursOneEndMovesTheNoiseToThatSide()
        {
            NumberLayer east = Build(AllDay(), null, 0.0), west = Build(AllDay(), null, 1.0);
            // From A the planes roll east and climb out east; from B they go the other way.
            Assert.That(west.Sample(5000, 0), Is.GreaterThan(west.Sample(-5000, 0) + 1), "climbing out east");
            Assert.That(east.Sample(-5000, 0), Is.GreaterThan(east.Sample(5000, 0) + 1));
        }

        [Test]
        public void ContoursAreTheSameOnEveryBuildAndTheAirportNoiseAddsToTheStreetsInTheCityLayer()
        {
            NumberLayer a = Build(AllDay()), b = Build(AllDay());
            for (int i = 0; i < 20; i++) Assert.That(a.Sample(1000 + i * 700, 40 * i), Is.EqualTo(b.Sample(1000 + i * 700, 40 * i)));

            var layers = new NumberLayerSet(-30000f, -30000f, 60000f, 60000f, 8f);
            var source = new AirportNoiseSource { Field = Field(), Types = new[] { Jet() }, MovementsPerHour = AllDay() };
            AirportNoise.Build(new[] { source }, AirportNoise.Layer(layers), NoiseRules.Default);
            float airport = AirportNoise.LevelAt(layers, 3000, 0);
            Assert.That(airport, Is.GreaterThan(0));
            Assert.That(TrafficNoise.LevelAt(layers, 3000, 0), Is.EqualTo(airport), "no road noise there: the airport's alone");
            TrafficNoise.Field(layers).Set(TrafficNoise.Field(layers).CellsX / 2 + 60, TrafficNoise.Field(layers).CellsZ / 2, 70f);
            float x = TrafficNoise.Field(layers).CellX(TrafficNoise.Field(layers).CellsX / 2 + 60), z = TrafficNoise.Field(layers).CellZ(TrafficNoise.Field(layers).CellsZ / 2);
            Assert.That(TrafficNoise.LevelAt(layers, x, z), Is.GreaterThanOrEqualTo(70f - 0.01f));
        }

        // ---------------------------------------------------------------- zoning and insulation

        [Test]
        public void NewHomesAreRefusedFromSixtyFiveAndTheEuWarnsFromFiftyFive()
        {
            NoiseRules eu = NoiseRules.Default, us = NoiseRules.Read(null, new[] { UsRegion() }).ForCountry("US");
            Assert.That(AirportNoiseZoning.Verdict(50, eu), Is.EqualTo(NoiseVerdict.Allowed));
            Assert.That(AirportNoiseZoning.Verdict(55, eu), Is.EqualTo(NoiseVerdict.Warned));
            Assert.That(AirportNoiseZoning.Verdict(64.9, eu), Is.EqualTo(NoiseVerdict.Warned));
            Assert.That(AirportNoiseZoning.Verdict(65, eu), Is.EqualTo(NoiseVerdict.Refused));
            Assert.That(AirportNoiseZoning.Verdict(60, us), Is.EqualTo(NoiseVerdict.Allowed), "the US only refuses");
            Assert.That(AirportNoiseZoning.Verdict(65, us), Is.EqualTo(NoiseVerdict.Refused));
            Assert.That(AirportNoiseZoning.Message(NoiseVerdict.Allowed, eu), Is.Empty);
            Assert.That(AirportNoiseZoning.Message(NoiseVerdict.Refused, eu), Is.Not.Empty);

            var layers = new NumberLayerSet(-30000f, -30000f, 60000f, 60000f, 8f);
            Assert.That(AirportNoiseZoning.RefusesHomes(layers, 3000, 0, eu), Is.False, "no contours built yet");
            AirportNoise.Build(new[] { new AirportNoiseSource { Field = Field(), Types = new[] { Jet() }, MovementsPerHour = AllDay() } }, AirportNoise.Layer(layers), eu);
            Assert.That(AirportNoiseZoning.RefusesHomes(layers, 3000, 0, eu), Is.True, "under the climb-out");
            Assert.That(AirportNoiseZoning.RefusesHomes(layers, 3000, 15000, eu), Is.False);
            Assert.That(AirportNoiseZoning.VerdictAt(layers, 3000, 15000, eu), Is.EqualTo(NoiseVerdict.Allowed));
        }

        [Test]
        public void InsulationHalvesTheLossInsideTheRefusalLevelAndCostsByTheHome()
        {
            Assert.That(AirportNoise.Relieved(70), Is.EqualTo(70f), "no programme: no relief");
            AirportNoise.InsulatedShare = 1;
            Assert.That(AirportNoise.Relieved(70), Is.EqualTo(60f).Within(1e-4), "halves the 20 dB over the quiet level");
            Assert.That(AirportNoise.Relieved(60), Is.EqualTo(60f), "under the refusal level nothing is done");
            AirportNoise.InsulatedShare = 0.5;
            Assert.That(AirportNoise.Relieved(70), Is.EqualTo(65f).Within(1e-4));
            Assert.That(AirportNoiseZoning.QualityPenalty(70, 1), Is.EqualTo(TrafficNoise.QualityPenalty(60f)));
            Assert.That(AirportNoise.InsulatedShare, Is.EqualTo(0.5), "the helper puts the share back");

            // 1 000 homes at €15 000, half of them, over ten years.
            long month = AirportNoiseZoning.MonthlyCents(1000, 50, NoiseRules.Default);
            Assert.That(month, Is.EqualTo(1_500_000L * 1000 * 50 / 100 / 120));
            Assert.That(AirportNoiseZoning.MonthlyCents(0, 50, NoiseRules.Default), Is.EqualTo(0));
            Assert.That(AirportNoiseZoning.MonthlyCents(1000, 0, NoiseRules.Default), Is.EqualTo(0));
        }

        [Test]
        public void TheCityLayerReadsTheRelievedLevelNearHomes()
        {
            var layers = new NumberLayerSet(-30000f, -30000f, 60000f, 60000f, 8f);
            AirportNoise.Build(new[] { new AirportNoiseSource { Field = Field(), Types = new[] { Jet() }, MovementsPerHour = AllDay() } }, AirportNoise.Layer(layers), NoiseRules.Default);
            float raw = TrafficNoise.LevelAt(layers, 3000, 0);
            AirportNoise.InsulatedShare = 1;
            float insulated = TrafficNoise.LevelAt(layers, 3000, 0);
            Assert.That(insulated, Is.LessThan(raw));
            Assert.That(TrafficNoise.LandValuePermille(insulated), Is.GreaterThan(TrafficNoise.LandValuePermille(raw)));
        }

        // ---------------------------------------------------------------- curfews

        [Test]
        public void TheCurfewSchemesBanTheirHoursAndTheShoulderHasAQuota()
        {
            NoiseRules r = NoiseRules.Default;
            var sydney = new AirportCurfew(CurfewScheme.NightBan, 0, r);
            foreach (int h in new[] { 23, 0, 3, 5 }) Assert.That(sydney.IsBanned(h), Is.True, "hour " + h);
            foreach (int h in new[] { 6, 12, 22 }) Assert.That(sydney.IsBanned(h), Is.False, "hour " + h);

            var frankfurt = new AirportCurfew(CurfewScheme.ShoulderQuota, 0, r);
            Assert.That(frankfurt.IsBanned(4), Is.True);
            Assert.That(frankfurt.IsBanned(5), Is.False);
            Assert.That(frankfurt.IsShoulder(5), Is.True, "05:00 to 06:00");
            Assert.That(frankfurt.IsShoulder(22), Is.True, "22:00 to 23:00");
            Assert.That(frankfurt.IsShoulder(12), Is.False);
            Assert.That(frankfurt.ShareAt(22), Is.EqualTo(0.5));
            Assert.That(frankfurt.ShareAt(2), Is.EqualTo(0));
            Assert.That(frankfurt.ShareAt(14), Is.EqualTo(1));
            Assert.That(frankfurt.AllowedPerHour(22, 12), Is.EqualTo(6));

            var longBan = new AirportCurfew(CurfewScheme.LongBan, 0, r);
            Assert.That(longBan.IsBanned(22), Is.True);
            Assert.That(longBan.IsBanned(6), Is.True);
            Assert.That(longBan.IsBanned(7), Is.False);
            Assert.That(AirportCurfew.None.IsAny, Is.False);
            Assert.That(AirportCurfew.None.IsBanned(3), Is.False);

            Assert.That(sydney.DayShare(12), Is.EqualTo(17 / 24.0).Within(1e-9));
            var capped = new AirportCurfew(CurfewScheme.None, 80, r);
            Assert.That(capped.AllowedPerHour(10, 120), Is.EqualTo(80));
            Assert.That(capped.AllowedPerHour(10, 40), Is.EqualTo(40), "a cap never raises the movements");
        }

        [Test]
        public void ANightWaveIsStoppedByACurfewUnlessTheRulesetExemptsIt()
        {
            var curfew = new AirportCurfew(CurfewScheme.NightBan, 0, NoiseRules.Default);
            Assert.That(curfew.Allows(2, MovementClass.Scheduled), Is.False);
            Assert.That(curfew.Allows(2, MovementClass.NightWave), Is.False, "the hook for integrators (#1421): a curfew stops them");
            Assert.That(curfew.Allows(12, MovementClass.NightWave), Is.True);
            NoiseRules exempt = NoiseRules.Default.ForCountry("");
            exempt.Apply("night_waves_exempt", "true");
            var hub = new AirportCurfew(CurfewScheme.NightBan, 0, exempt);
            Assert.That(hub.Allows(2, MovementClass.NightWave), Is.True);
            Assert.That(hub.Allows(2, MovementClass.Scheduled), Is.False);
        }

        [Test]
        public void TheGateClosesAnAirportInBannedHoursAndOnceTheHoursQuotaIsUsed()
        {
            var gate = new CurfewGate { Curfew = new AirportCurfew(CurfewScheme.NightBan, 0, NoiseRules.Default), UsualPerHour = id => 12 };
            gate.SetTime(2, 100);
            Assert.That(gate.Closed(7), Is.True);
            gate.SetTime(12, 110);
            Assert.That(gate.Closed(7), Is.False);

            gate.Curfew = new AirportCurfew(CurfewScheme.None, 3, NoiseRules.Default);
            gate.SetTime(12, 111);
            for (int i = 0; i < 3; i++)
            {
                Assert.That(gate.Closed(7), Is.False, "movement " + i);
                gate.Moved(7);
            }

            Assert.That(gate.Closed(7), Is.True, "the cap of three an hour is used");
            Assert.That(gate.Closed(8), Is.False, "another airport counts its own");
            gate.SetTime(13, 112);
            Assert.That(gate.CountOf(7), Is.EqualTo(0), "a new hour counts afresh");
            Assert.That(gate.Closed(7), Is.False);

            gate.Curfew = AirportCurfew.None;
            Assert.That(gate.Closed(7), Is.False);
            gate.Curfew = null;
            Assert.That(gate.Closed(7), Is.False);
        }

        [Test]
        public void FlightsKeepToTheCurfewAndTheCap()
        {
            // Hour 0 of the movement clock is midnight: planes sit at their stands and none lands until six.
            int[] movements = Fly(new AirportCurfew(CurfewScheme.NightBan, 0, NoiseRules.Default), 9, 12);
            for (int h = 0; h < 6; h++) Assert.That(movements[h], Is.EqualTo(0), "no movement at hour " + h);
            Assert.That(movements.Skip(6).Sum(), Is.GreaterThan(0), "they fly again after six");

            int[] free = Fly(null, 9, 12);
            Assert.That(free.Take(6).Sum(), Is.GreaterThan(0), "without the curfew they fly at night");
            Assert.That(Fly(new AirportCurfew(CurfewScheme.None, 2, NoiseRules.Default), 9, 12).Sum(), Is.LessThan(free.Sum()));
        }

        /// <summary>Flies a day's start and returns the take-offs and landings in each hour of the movement clock.</summary>
        static int[] Fly(AirportCurfew curfew, int hours, double perHour)
        {
            Airfield f = Field();
            f.MovementsPerHour = perHour;
            var fields = new[] { f };
            var types = new[] { Jet() };
            var traffic = new AirTraffic { Seed = 5 };
            var gate = new CurfewGate { Curfew = curfew, UsualPerHour = id => perHour };
            traffic.Gate = curfew == null ? null : gate;
            var counts = new int[hours];
            long last = 0;
            for (double t = 0; t < hours * 3600; t += 1)
            {
                int hour = (int)(traffic.Clock / 3600);
                gate.SetTime(hour % 24, hour);
                traffic.Step(1, fields, types, Bounds);
                long now = traffic.TakeOffs + traffic.Landings;
                int at = Math.Min(hours - 1, (int)(traffic.Clock / 3600));
                counts[at] += (int)(now - last);
                last = now;
            }

            return counts;
        }

        // ---------------------------------------------------------------- the policies

        [Test]
        public void TheCurfewCapAndInsulationPoliciesDriveTheirMechanisms()
        {
            PolicyCatalog catalog = PolicyCatalog.WithDefaults();
            foreach (string id in new[] { PolicyDefaults.AirportCurfew, PolicyDefaults.AirportMovementCap, PolicyDefaults.AirportInsulation })
            {
                PolicyDefinition d = catalog.Find(id);
                Assert.That(d, Is.Not.Null, id);
                Assert.That(d.Scopes, Is.EqualTo(PolicyScopes.City), id + " is a city ordinance");
            }

            var book = new PolicyBook();
            Assert.That(PolicyEffects.AirportCurfewOf(book, catalog, NoiseRules.Default).IsAny, Is.False);
            Assert.That(PolicyEffects.AirportInsulationPercent(book, catalog), Is.EqualTo(0));

            book.Enact(PolicyDefaults.AirportCurfew, 0, 2, 5);
            book.Enact(PolicyDefaults.AirportMovementCap, 0, 80, 5);
            book.Enact(PolicyDefaults.AirportInsulation, 0, 50, 5);
            AirportCurfew curfew = PolicyEffects.AirportCurfewOf(book, catalog, NoiseRules.Default);
            Assert.That(curfew.Scheme, Is.EqualTo(CurfewScheme.ShoulderQuota));
            Assert.That(curfew.CapPerHour, Is.EqualTo(80));
            Assert.That(PolicyEffects.AirportInsulationPercent(book, catalog), Is.EqualTo(50));

            var capOnly = new PolicyBook();
            capOnly.Enact(PolicyDefaults.AirportMovementCap, 0, 40, 1);
            AirportCurfew cap = PolicyEffects.AirportCurfewOf(capOnly, catalog, NoiseRules.Default);
            Assert.That(cap.Scheme, Is.EqualTo(CurfewScheme.None));
            Assert.That(cap.IsAny, Is.True);
            Assert.That(PolicyEffects.AirportCurfewOf(null, catalog, NoiseRules.Default).IsAny, Is.False);
        }
    }
}
