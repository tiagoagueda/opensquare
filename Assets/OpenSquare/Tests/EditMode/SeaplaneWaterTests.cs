using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>Seaplane bases on real water (issue #1439: waves, currents, low water, a flying boat), inside airports, the airspace and the noise (#1438), and their parts drawn by hand (#1437).</summary>
    public class SeaplaneWaterTests
    {
        static readonly SeaplaneNeeds Floatplane = new SeaplaneNeeds(490.0, 1.2, 14.6, false, 0.3);

        /// <summary>A twin-engine amphibian (core.europe-vehicles/flying-boat).</summary>
        static readonly SeaplaneNeeds FlyingBoat = new SeaplaneNeeds(815.0, 1.8, 28.6, true, 1.2);

        [TearDown]
        public void ResetRules() => SeaplaneRules.Set(null, null);

        static float Deep(float x, float z) => 6f;

        static AirportPart Part(AirportPartKind kind, float w = 0f, int value = 0, params (float x, float z)[] points)
        {
            var p = new AirportPart { Kind = kind, WidthM = w, Value = value };
            p.Points.AddRange(points);
            return p;
        }

        static SeaplaneBase Base(int id = 1, float x = 0f, float lane = 800f)
        {
            var b = new SeaplaneBase { Id = id };
            b.Plan.Add(Part(AirportPartKind.Waterlane, 75f, 0, (x, 0f), (x + lane, 0f)));
            b.Plan.Add(Part(AirportPartKind.TaxiChannel, 45f, 0, (x, 90f), (x + lane, 90f)));
            b.Plan.Add(Part(AirportPartKind.FloatingBerth, 0f, 20, (x + lane / 2f, 140f)));
            return b;
        }

        static void Rule(string key, string value) => SeaplaneRules.Set(SeaplaneRules.Read(new[] { new KeyValuePair<string, string>(key, value) }, null), "");

        // ---------------------------------------------------------------- waves and currents

        [Test]
        public void WavesGrowWithTheWindTheFetchAndTheDepth()
        {
            // The Shore Protection Manual's worked range: 15 m/s over 10 km of 10 m deep water raises about 1 m.
            Assert.That(SeaplaneWater.WaveHeight(15, 10_000, 10), Is.InRange(0.7, 1.3));
            Assert.That(SeaplaneWater.WaveHeight(4, 1_000, 5), Is.LessThan(0.15), "a breeze on a lake");
            Assert.That(SeaplaneWater.WaveHeight(10, 5_000, 10), Is.GreaterThan(SeaplaneWater.WaveHeight(10, 1_000, 10)));
            Assert.That(SeaplaneWater.WaveHeight(10, 5_000, 10), Is.GreaterThan(SeaplaneWater.WaveHeight(10, 5_000, 1)));
            Assert.That(SeaplaneWater.WaveHeight(12, 5_000, 10), Is.GreaterThan(SeaplaneWater.WaveHeight(8, 5_000, 10)));
            Assert.AreEqual(0, SeaplaneWater.WaveHeight(0, 5_000, 10));
            Assert.AreEqual(0, SeaplaneWater.WaveHeight(10, 5_000, 0));
        }

        [Test]
        public void TheFetchRunsUpwindToTheShoreOrOutToSea()
        {
            // Water from x = -2000 to 3000; a map from -1000 on.
            float Lake(float x, float z) => x > -2_000f && x < 3_000f ? 4f : 0f;
            Assert.AreEqual(2_900, SeaplaneWater.Fetch(0f, 0f, 90, Lake, null, 20_000, out double depth), 1, "an east wind comes over the water to the east");
            Assert.AreEqual(4, depth, 1e-3);
            Assert.AreEqual(1_900, SeaplaneWater.Fetch(0f, 0f, 270, Lake, null, 20_000, out _), 1);
            Assert.AreEqual(20_000, SeaplaneWater.Fetch(0f, 0f, 270, Lake, (x, z) => x > -1_000f, 20_000, out _), 1, "off the map the sea goes on");
            Assert.AreEqual(0, SeaplaneWater.Fetch(5_000f, 0f, 90, Lake, null, 20_000, out _), "dry land");
        }

        [Test]
        public void CurrentsComeFromTheRiverAndTheTide()
        {
            Assert.AreEqual(1.94, SeaplaneWater.RiverCurrentKt(1_000, 200, 5), 0.01, "1 m/s");
            Assert.AreEqual(0, SeaplaneWater.RiverCurrentKt(0, 200, 5));
            double peak = SeaplaneWater.PeakTideCurrentKt(1.5, 5);
            Assert.That(peak, Is.InRange(1.0, 1.5), "a 3 m range in a harbour");
            Assert.That(SeaplaneWater.TideCurrentKt(0, 5), Is.EqualTo(0), "slack water");
            Assert.AreEqual(peak, SeaplaneWater.TideCurrentKt(-1.5 * SeaplaneWater.TideRadiansPerSecond * 3600, 5), 1e-9, "the ebb as the flood");
            Rule("tide_current_share", "0");
            Assert.AreEqual(0, SeaplaneWater.PeakTideCurrentKt(1.5, 5));
        }

        [Test]
        public void TheYearsWavesAndCurrentAreCheckedAgainstTheTypesLimits()
        {
            List<AirportFinding> Found(SeaplaneClimate sea, SeaplaneNeeds needs) => SeaplaneReview.CheckAll(Base(), Deep, Deep, null, sea, needs);
            Assert.That(Found(new SeaplaneClimate(0.2, 0.25, 1), Floatplane), Is.Empty);
            Assert.AreEqual(FindingLevel.Warn, Found(new SeaplaneClimate(0.2, 0.5, 1), Floatplane).Single().Level, "the windiest month");
            Assert.AreEqual(FindingLevel.Refuse, Found(new SeaplaneClimate(0.4, 0.5, 1), Floatplane).Single().Level);
            Assert.AreEqual(FindingLevel.Warn, Found(new SeaplaneClimate(0, 0, 4), Floatplane).Single().Level);
            Assert.AreEqual(FindingLevel.Refuse, Found(new SeaplaneClimate(0, 0, 6.5), Floatplane).Single().Level);
            // The flying boat takes what stops the floatplane; a craft that says nothing takes the rules' 0.6 m.
            var boat = new SeaplaneNeeds(490, 1.2, 14.6, true, 1.2, 8);
            Assert.That(Found(new SeaplaneClimate(0.9, 1.1, 2), boat), Is.Empty);
            Assert.AreEqual(8, SeaplaneWater.CurrentLimitKt(boat));
            Assert.AreEqual(0.6, SeaplaneWater.WaveLimitM(new SeaplaneNeeds(490, 1.2, 14.6, false)), 1e-6);
        }

        // ---------------------------------------------------------------- the water's level

        [Test]
        public void ABaseMustBeDeepEnoughAtLowWaterUnlessTheRulesLetItWorkTheTide()
        {
            float Low(float x, float z) => 0.7f;
            Assert.IsTrue(SeaplaneReview.Refuses(SeaplaneReview.CheckAll(Base(), Deep, Low, null, default, Floatplane)));
            Rule("tidal_ops", "true");
            List<AirportFinding> found = SeaplaneReview.CheckAll(Base(), Deep, Low, null, default, Floatplane);
            Assert.AreEqual(FindingLevel.Warn, found.Single().Level);
            Assert.That(found.Single().English, Does.Contain("low water"));
            Assert.That(SeaplaneReview.CheckAll(Base(), Deep, Deep, null, default, Floatplane), Is.Empty);
        }

        [Test]
        public void AnHourIsShutByWhatStopsTheCraft()
        {
            SeaplaneBase b = Base();
            SeaplaneShut Now(SeaplaneSea sea, float depth = 3f, bool sky = true) => SeaplaneWater.Now(b, Floatplane, long.MinValue, (x, z) => depth, sea, sky);
            Assert.AreEqual(SeaplaneShut.None, Now(SeaplaneSea.Calm));
            Assert.AreEqual(SeaplaneShut.Waves, Now(new SeaplaneSea(0.4, 0)));
            Assert.AreEqual(SeaplaneShut.Current, Now(new SeaplaneSea(0.1, 7)));
            Assert.AreEqual(SeaplaneShut.Weather, Now(SeaplaneSea.Calm, sky: false));
            Assert.AreEqual(SeaplaneShut.Shallow, Now(SeaplaneSea.Calm, 1.0f), "low tide");
            foreach (SeaplaneShut s in new[] { SeaplaneShut.Shallow, SeaplaneShut.Waves, SeaplaneShut.Current, SeaplaneShut.Weather }) Assert.That(SeaplaneWater.Describe(s), Is.Not.Empty);
            Assert.IsNull(SeaplaneWater.Describe(SeaplaneShut.None));
        }

        [Test]
        public void TheNewRulesAreReadAndChecked()
        {
            SeaplaneRules d = SeaplaneRules.Default;
            Assert.AreEqual((3f, 6f, 0.6f, false), (d.CurrentPreferredKt, d.CurrentLimitKt, d.WaveLimitM, d.TidalOps));
            Assert.Throws<FormatException>(() => Rule("current_preferred_kt", "7"), "above the limit");
            Assert.Throws<FormatException>(() => Rule("wave_limit_m", "-1"));
            foreach (string key in SeaplaneRules.Keys) Assert.DoesNotThrow(() => { try { new SeaplaneRules().Apply(key, "1"); } catch (FormatException e) when (!e.Message.Contains("no field")) { } }, key);
        }

        // ---------------------------------------------------------------- the lines

        static readonly SeaplaneServiceType Type = new SeaplaneServiceType
        {
            Id = "t.sea", Name = "Seaplane", Seats = 6, CruiseSpeedMs = 65f, FlagFallCents = 5_000, PerKmCents = 220, HeadwayMinutes = 60,
            OpenMinute = 420, CloseMinute = 1_140, CostPerFlightHourCents = 90_000, CostPerYearCents = 25_000_000, AvailableYear = 1950, RangeKm = 700f, NoiseDb = 92f,
        };

        static readonly long Start = GameCalendar.ToMilliseconds(2035, 5, 1);

        /// <summary>Two bases 30 km apart and a line between them, flown a day with each hour's state from <paramref name="now"/>.</summary>
        static SeaplaneLineSet Fly(Func<int, SeaplaneStop> stop, Func<int, SeaplaneShut> now = null, int residents = 600_000, int lines = 1, Func<HeliPad, HeliPad, HeliRoute> route = null)
        {
            var set = new SeaplaneLineSet();
            for (int i = 0; i < lines; i++) Assert.That(set.Add("t.sea" + i, stop(1), stop(2), Type, Floatplane, 0, Deep, out string why), Is.GreaterThan(0), why);
            for (int h = 0; h <= 24; h++)
            {
                long ms = Start + h * GameCalendar.MsPerHour;
                set.Update(ms, id => stop(id), (a, b) => 120f, residents, s => Type, s => Floatplane, Deep, null, route);
                set.SampleHour(ms, id => stop(id), s => Type, (b, t) => now?.Invoke(h) ?? SeaplaneShut.None);
                set.SampleHour(ms + 1, id => stop(id), s => Type, (b, t) => SeaplaneShut.Waves);   // the same hour again counts for nothing
            }

            return set;
        }

        static SeaplaneStop Stop(int id) => new SeaplaneStop(Base(id, id * 30_000f));

        [Test]
        public void HoursTheWaterStopsAreFlightsNotFlown()
        {
            HeliShuttleDay whole = Fly(Stop).Line(1).Stats.LastDay;
            Assert.AreEqual(1f, Fly(Stop).Line(1).OpenShare);
            // Low tide from 7 to 13: half the 12 h timetable.
            SeaplaneLine half = Fly(Stop, h => h < 13 ? SeaplaneShut.Shallow : SeaplaneShut.None).Line(1);
            Assert.AreEqual(0.5f, half.OpenShare, 1e-4f);
            Assert.AreEqual(SeaplaneShut.Shallow, half.Shut);
            Assert.That(half.Stats.LastDay.Departures, Is.InRange(whole.Departures / 2 - 1, whole.Departures / 2 + 2));
            Assert.That(half.Stats.LastDay.Departures, Is.GreaterThan(0));
            // A storm all day: nothing flies, the lease is paid.
            SeaplaneLine none = Fly(Stop, h => SeaplaneShut.Waves).Line(1);
            Assert.AreEqual((0, 0, SeaplaneShut.Waves), (none.Stats.LastDay.Departures, none.Stats.LastDay.Passengers, none.Shut));
            Assert.AreEqual(Type.CostPerYearCents / 365, none.Stats.LastDay.CostCents);
            // At night nobody asks.
            Assert.AreEqual(1f, Fly(Stop, h => h < 6 ? SeaplaneShut.Weather : SeaplaneShut.None).Line(1).OpenShare);
        }

        [Test]
        public void ABaseInAnAirportFeedsItsFlights()
        {
            HeliShuttleDay town = Fly(Stop, residents: 5_000).Line(1).Stats.LastDay;
            SeaplaneLine fed = Fly(id => new SeaplaneStop(Base(id, id * 30_000f), id == 1 ? 60_000 : 0), residents: 5_000).Line(1);
            Assert.AreEqual(0, town.AirportPassengers);
            Assert.That(fed.Stats.LastDay.AirportPassengers, Is.GreaterThan(0));
            Assert.That(fed.Stats.LastDay.Passengers, Is.GreaterThan(town.Passengers));
            Assert.That(fed.Stats.AirportPassengers, Is.EqualTo(fed.Stats.LastDay.AirportPassengers * fed.Stats.Days));
            Assert.IsTrue(new SeaplaneStop(Base(), 5_000).Pad.Airport);
            Assert.IsFalse(new SeaplaneStop(Base()).Pad.Airport);
        }

        [Test]
        public void TheTiersCapSpreadsTheDepartures()
        {
            // Six hourly lines ask 12 movements an hour of each base; a windsock takes 10, a tower any number.
            SeaplaneBase b = Base();
            int cap = SeaplaneAirspace.Control(b, long.MinValue).TierCap;
            Assert.That(cap, Is.GreaterThan(0).And.LessThan(12));
            b.Plan.Add(Part(AirportPartKind.Tower, 0f, 0, (0f, 200f)));
            Assert.AreEqual(0, SeaplaneAirspace.Control(b, long.MinValue).TierCap);
            int free = Fly(Stop, lines: 6).Line(1).Stats.LastDay.Departures;
            int capped = Fly(id => new SeaplaneStop(Base(id, id * 30_000f), 0, cap), lines: 6).Line(1).Stats.LastDay.Departures;
            Assert.That(capped, Is.LessThan(free));
            Assert.AreEqual(free, Fly(id => new SeaplaneStop(Base(id, id * 30_000f), 0, cap), lines: 2).Line(1).Stats.LastDay.Departures, "under the cap nothing changes");
        }

        [Test]
        public void ACappedCharterFliesTheSameEveryDay()
        {
            // Booked past the cap: what it asks is its bookings, not what the cap left it the day before.
            SeaplaneServiceType charter = new SeaplaneServiceType
            {
                Id = "t.charter", Name = "Charter", Seats = 6, CruiseSpeedMs = 65f, FlagFallCents = 5_000, PerKmCents = 220, HeadwayMinutes = 60,
                OpenMinute = 420, CloseMinute = 1_140, CostPerFlightHourCents = 90_000, CostPerYearCents = 25_000_000, AvailableYear = 1950, RangeKm = 700f, Charter = true,
            };
            int[] Days(int cap)
            {
                var set = new SeaplaneLineSet();
                SeaplaneStop At(int id) => new SeaplaneStop(Base(id, id * 30_000f), 0, cap);
                for (int i = 0; i < 6; i++) set.Add("t.sea" + i, At(1), At(2), charter, Floatplane, 0, Deep, out _);
                var flown = new List<int>();
                for (int day = 0; day <= 4; day++)
                {
                    set.Update(Start + day * GameCalendar.MsPerDay, id => At(id), (a, b) => 120f, 600_000, s => charter, s => Floatplane, Deep);
                    if (day > 0) flown.Add(set.Line(1).Stats.LastDay.Departures);
                }

                return flown.ToArray();
            }

            int[] free = Days(0), capped = Days(6);
            Assert.AreEqual(1, free.Distinct().Count());
            Assert.AreEqual(1, capped.Distinct().Count(), string.Join(", ", capped));
            Assert.That(capped[0], Is.GreaterThan(0).And.LessThan(free[0]));
            // Six lines, a take-off or landing each way a departure pair, over 12 hours.
            Assert.That(capped[0] * 6 / 12.0, Is.LessThanOrEqualTo(6), "within the cap");
        }

        [Test]
        public void SeaplanesFlyBySight()
        {
            AtcStatus windsock = SeaplaneAirspace.Control(Base(), long.MinValue);
            Assert.IsTrue(SeaplaneAirspace.Flyable(windsock, AtcWeather.Fine));
            Assert.IsFalse(SeaplaneAirspace.Flyable(windsock, new AtcWeather(300, 30)), "fog");
        }

        // ---------------------------------------------------------------- airspace

        [Test]
        public void ALineGoesRoundRestrictedAreas()
        {
            HeliPad a = Stop(1).Pad, b = Stop(2).Pad;
            var danger = new RestrictedArea { Number = 1, Kind = RestrictedAreaKind.Danger, X = 45_000f, Z = 140f, RadiusM = 3_000f, CeilingM = 1_000f };
            var palace = new RestrictedArea { Number = 2, Kind = RestrictedAreaKind.Prohibited, X = 45_000f, Z = 500f, RadiusM = 3_000f, CeilingM = 1_000f };
            Assert.AreEqual(2, SeaplaneAirspace.Route(a, b, new[] { danger }).Points.Count, "a danger area only announces a hazard");
            HeliRoute round = SeaplaneAirspace.Route(a, b, new[] { danger, palace });
            Assert.IsTrue(round.Ok);
            Assert.That(round.Points.Count, Is.GreaterThan(2));
            Assert.That(round.Km, Is.GreaterThan(HeliShuttles.Km(a, b)));
            for (int i = 1; i < round.Points.Count; i++)
            {
                Assert.That(SeaplaneReview.DistanceToSegment(palace.X, palace.Z, round.Points[i - 1].x, round.Points[i - 1].z, round.Points[i].x, round.Points[i].z), Is.GreaterThanOrEqualTo(palace.RadiusM));
            }

            var over = new RestrictedArea { Number = 3, Kind = RestrictedAreaKind.Restricted, X = a.X, Z = a.Z, RadiusM = 500f, CeilingM = 1_000f };
            Assert.IsFalse(SeaplaneAirspace.Route(a, b, new[] { over }).Ok);
            Assert.IsFalse(Fly(Stop, route: (p, q) => SeaplaneAirspace.Route(p, q, new[] { over })).Line(1).Flying);
        }

        [Test]
        public void ABaseIsAnAerodromeForTheAirspaceChecks()
        {
            Assert.IsTrue(SeaplaneAirspace.SiteOf(Base(7), out AtcAirspace.Site site));
            Assert.AreEqual(SeaplaneAirspace.SiteIdBase + 7, site.Id);
            Assert.AreEqual((400f, 0f, 90f, 800f), (site.Runway.CentreX, site.Runway.CentreZ, site.Runway.HeadingDeg, site.Runway.LengthM));
            Assert.IsFalse(SeaplaneAirspace.SiteOf(new SeaplaneBase(), out _));
            var found = new List<AirportFinding>();
            AtcAirspace.Check(new AtcAirspace.Site(1, new AirportRunway(400f, 1_000f, 90f, 2_000f, 45f, 0f, 0f)), new[] { site }, null, found);
            Assert.That(found, Is.Not.Empty, "an airport beside it is told their zones overlap");
        }

        // ---------------------------------------------------------------- noise

        [Test]
        public void ItsMovementsAreASourceOfTheNoiseContours()
        {
            SeaplaneLineSet set = Fly(Stop);
            SortedDictionary<string, double[]> hourly = set.HourlyAt(1, s => Type, id => false);
            double[] hours = hourly["t.sea0"];
            Assert.AreEqual(set.MovementsAt(1), hours.Sum(), 1e-6);
            Assert.AreEqual(0, hours[3]);
            Assert.That(hours[12], Is.GreaterThan(0));
            Assert.That(set.HourlyAt(3, s => Type, id => false), Is.Empty);

            foreach (float lane in new[] { 800f, 500f })
            {
                AirportNoiseSource source = SeaplaneAirspace.NoiseOf(Base(1, 0f, lane), Type, hours, 14.6, 12);
                Runway r = source.Field.Runways[0];
                Assert.IsTrue(source.Types[0].Suits(r), "a short lane is drawn out to the tracks");
                Assert.IsTrue(source.Field.Takes(source.Types[0]));
                Assert.AreEqual(lane / 2, r.Middle.X, 0.1);
                // 92 dB at 150 m, spread back to the source.
                Assert.AreEqual(92 + 10 * Math.Log10(4 * Math.PI * 150 * 150), source.Types[0].SoundPowerDb, 1e-6);
            }

            Assert.IsNull(SeaplaneAirspace.NoiseOf(new SeaplaneBase(), Type, hours, 14.6, 12));
            Assert.IsNull(SeaplaneAirspace.NoiseOf(Base(), Type, new double[24], 14.6, 12));
        }

        /// <summary>What the running game's contours heard when the stamp last changed is what a loaded game hears now.</summary>
        [Test]
        public void TheContoursHearTheSameRunningAndLoaded()
        {
            var bases = new[] { Base(1, 30_000f), Base(2, 60_000f) };
            string Heard(SeaplaneLineSet set) => string.Join(" ", bases.SelectMany(b => set.HourlyAt(b.Id, s => Type, id => bases[id - 1].NightOps, null, true)
                .Select(t => b.Id + t.Key + string.Join("/", t.Value.Select(v => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture))))));
            string Stamp(SeaplaneLineSet set) => set.NoiseStamp(bases, s => Type);
            SeaplaneLineSet Loaded(SeaplaneLineSet set)
            {
                using var stream = new MemoryStream();
                using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) set.Write(w);
                stream.Position = 0;
                var back = new SeaplaneLineSet();
                using var r = new BinaryReader(stream);
                back.Read(r);
                return back;
            }

            SeaplaneLineSet city = Fly(Stop, lines: 3);
            string stamp = "", heard = "";
            void Follow(string what, bool moves)
            {
                string now = Stamp(city);
                Assert.AreEqual(moves, now != stamp, what);
                if (now != stamp) heard = Heard(city);
                stamp = now;
                Assert.AreEqual(Heard(Loaded(city)), heard, what);
                Assert.AreEqual(stamp, Stamp(Loaded(city)), what);
            }

            Follow("three lines", true);
            // One type a step up and another a step down leave the base's sum as it was.
            HeliShuttleDay up = city.Line(1).Stats.LastDay, down = city.Line(2).Stats.LastDay;
            int all = city.MovementsAt(1), by = up.Movements / 4 * 2;
            up.Movements += by;
            down.Movements -= by;
            city.Line(1).Stats.LastDay = up;
            city.Line(2).Stats.LastDay = down;
            Assert.AreEqual(all, city.MovementsAt(1));
            Follow("more of one type, fewer of the other", true);
            // A flight more is no step.
            up.Movements = 200;
            city.Line(1).Stats.LastDay = up;
            Follow("a hundred", true);
            up.Movements = 202;
            city.Line(1).Stats.LastDay = up;
            Follow("one more", false);
            bases[0].NightOps = true;
            Follow("lit at one end", false);
            bases[1].NightOps = true;
            Follow("lit at both ends", true);
            city.Remove(1);
            Follow("a line removed", true);
            Assert.AreEqual("", city.NoiseStamp(new SeaplaneBase[0], s => Type));
        }

        // ---------------------------------------------------------------- parts by hand (#1437)

        [Test]
        public void APartDrawnByHandIsHeldToItsKind()
        {
            Assert.IsNull(SeaplaneParts.Problem(Part(AirportPartKind.Waterlane, 75f, 0, (0f, 0f), (700f, 0f))));
            Assert.IsNull(SeaplaneParts.Problem(Part(AirportPartKind.Windsock, 0f, 1, (0f, 0f))));
            Assert.IsNotNull(SeaplaneParts.Problem(Part(AirportPartKind.Waterlane, 75f, 0, (0f, 0f))), "one point");
            Assert.IsNotNull(SeaplaneParts.Problem(Part(AirportPartKind.Waterlane, 900f, 0, (0f, 0f), (700f, 0f))));
            Assert.IsNotNull(SeaplaneParts.Problem(Part(AirportPartKind.TurningBasin, 0f, 0, (0f, 0f))));
            Assert.IsNotNull(SeaplaneParts.Problem(Part(AirportPartKind.Runway, 45f, 0, (0f, 0f), (700f, 0f))), "no runway on the water");
            foreach (AirportPartKind kind in SeaplaneParts.Kinds) Assert.That(SeaplaneParts.Points(kind).least, Is.GreaterThan(0), kind.ToString());
        }

        [Test]
        public void APartJoinsTheNearestBaseAndOnlyItsOwnFaultsRefuseIt()
        {
            var book = new SeaplaneBook();
            SeaplaneBase first = book.Add(Base(), out _), second = book.Add(Base(0, 5_000f), out _);
            Assert.AreSame(second, SeaplaneParts.BaseFor(book, new[] { (5_100f, 300f) }));
            Assert.IsNull(SeaplaneParts.BaseFor(book, new[] { (0f, 9_000f) }));
            Assert.IsTrue(SeaplaneParts.PartAt(book, 400f, 140f, 20f, out SeaplaneBase owner, out AirportPart part));
            Assert.AreSame(first, owner);
            Assert.AreEqual(AirportPartKind.FloatingBerth, part.Kind);
            Assert.IsFalse(SeaplaneParts.PartAt(book, 400f, 900f, 20f, out _, out _));

            // The first base's water has silted up at its west end: a new berth in the deep part still goes in.
            float Silted(float x, float z) => x < 50f ? 0.3f : 6f;
            List<AirportFinding> Check(SeaplaneBase b) => SeaplaneReview.Check(b, Silted, null, Floatplane);
            Assert.IsNull(SeaplaneParts.Refusal(first, Part(AirportPartKind.FloatingBerth, 0f, 20, (440f, 140f)), Check, out _));
            Assert.IsNotNull(SeaplaneParts.Refusal(first, Part(AirportPartKind.FloatingBerth, 0f, 20, (10f, 140f)), Check, out AirportFinding why));
            Assert.AreEqual(FindingLevel.Refuse, why.Level);
            Assert.AreEqual(3, first.Plan.Parts.Count, "asking adds nothing");
        }

        [Test]
        public void ASecondPartOnTopOfTheFirstIsRefused()
        {
            var b = Base();
            List<AirportFinding> Nothing(SeaplaneBase with) => new List<AirportFinding>();
            Assert.That(SeaplaneParts.Refusal(b, Part(AirportPartKind.FloatingBerth, 0f, 20, (403f, 141f)), Nothing, out _), Is.EqualTo("Something else stands here."));
            Assert.IsNull(SeaplaneParts.Refusal(b, Part(AirportPartKind.FloatingBerth, 0f, 20, (435f, 140f)), Nothing, out _));
            Assert.IsNull(SeaplaneParts.Refusal(b, Part(AirportPartKind.TurningBasin, 0f, 150, (400f, 140f)), Nothing, out _), "open water, not a thing on it");
            Assert.IsNull(SeaplaneParts.Refusal(b, Part(AirportPartKind.Waterlane, 75f, 0, (400f, 0f), (400f, 700f)), Nothing, out _));
        }

        [Test]
        public void UndoTakesTheLastOneBuiltThereNotTheFirstOfThatMoment()
        {
            var book = new SeaplaneBook();
            var lines = new SeaplaneLineSet();
            SeaplaneBase first = book.Add(Base(0, 0f), out _), second = book.Add(Base(0, 30_000f), out _);
            // Two bases in one paused moment, then a berth and a line of two kinds at the same places.
            foreach (SeaplaneBase b in new[] { first, second }) book.Note(new SeaplaneBuild(SeaplaneBuildKind.Base, b.Id, 0, 1_000, 5, b.Middle.x, b.Middle.z));
            (float x, float z) at = second.Middle, from = first.Middle;
            Assert.IsTrue(book.FindBuild(SeaplaneBuildKind.Base, 1_000, new[] { at }, lines, out SeaplaneBuild built));
            Assert.AreEqual(second.Id, built.Number);
            Assert.IsFalse(book.FindBuild(SeaplaneBuildKind.Base, 1_001, new[] { at }, lines, out _), "another moment");
            Assert.IsFalse(book.HasLaterParts(second.Id));

            AirportPart berth = second.Plan.Add(Part(AirportPartKind.FloatingBerth, 0f, 20, (30_600f, 140f)));
            book.Note(new SeaplaneBuild(SeaplaneBuildKind.Part, second.Id, berth.Id, 1_000, 5, 30_600f, 140f));
            Assert.AreNotEqual(at, second.Middle);
            Assert.IsTrue(book.FindBuild(SeaplaneBuildKind.Base, 1_000, new[] { at }, lines, out built), "found where it stood when built, though its middle moved");
            Assert.AreEqual(second.Id, built.Number);
            Assert.IsTrue(book.HasLaterParts(second.Id));
            second.Plan.Remove(berth.Id);
            Assert.IsFalse(book.HasLaterParts(second.Id));
            Assert.IsFalse(book.FindBuild(SeaplaneBuildKind.Part, 1_000, new[] { (30_600f, 140f) }, lines, out _), "taken out since");

            for (int i = 0; i < 2; i++)
            {
                int number = lines.Add("t.sea" + i, new SeaplaneStop(first), new SeaplaneStop(second), Type, Floatplane, 0, Deep, out string why);
                Assert.That(number, Is.GreaterThan(0), why);
                book.Note(new SeaplaneBuild(SeaplaneBuildKind.Line, number, 0, 1_000, 0, from.x, from.z, at.x, at.z));
            }

            Assert.IsTrue(book.FindBuild(SeaplaneBuildKind.Line, 1_000, new[] { from, at }, lines, out built));
            Assert.AreEqual(2, built.Number);
            lines.Remove(2);
            Assert.IsTrue(book.FindBuild(SeaplaneBuildKind.Line, 1_000, new[] { from, at }, lines, out built));
            Assert.AreEqual(1, built.Number);

            book.Remove(second.Id);
            Assert.IsFalse(book.FindBuild(SeaplaneBuildKind.Base, 1_000, new[] { at }, lines, out _), "never the other one instead");
        }

        [Test]
        public void ALineAlreadyThereIsRefusedBeforeItIsAskedFor()
        {
            var set = new SeaplaneLineSet();
            Assert.IsNull(set.TakenRefusal("t.sea", 1, 2));
            set.Add("t.sea", Stop(1), Stop(2), Type, Floatplane, 0, Deep, out _);
            Assert.IsNotNull(set.TakenRefusal("t.sea", 2, 1));
            Assert.IsNull(set.TakenRefusal("t.other", 1, 2));
        }

        [Test]
        public void OnlyFinishedPartsCostUpkeep()
        {
            SeaplaneBase b = Base();
            long all = SeaplanePartCatalog.UpkeepCentsPerYear(b, 50);
            AirportPart dock = b.Plan.Add(new AirportPart { Kind = AirportPartKind.FuelDock, Count = 2, OpensDay = 100 });
            Assert.AreEqual(all, SeaplanePartCatalog.UpkeepCentsPerYear(b, 50));
            Assert.AreEqual(all + SeaplanePartCatalog.UpkeepCentsPerYear(dock), SeaplanePartCatalog.UpkeepCentsPerYear(b, 100));
            Assert.AreEqual(all + SeaplanePartCatalog.UpkeepCentsPerYear(dock), SeaplanePartCatalog.UpkeepCentsPerYear(b));
        }

        [Test]
        public void ALaterPartDoesNotCloseAnOpenBase()
        {
            SeaplaneBase b = Base();
            AirportPart berth = b.Plan.Add(Part(AirportPartKind.FloatingBerth, 0f, 20, (300f, 140f)));
            berth.OpensDay = 100;
            Assert.IsTrue(b.IsOpenOn(50));
            foreach (AirportPart p in b.Plan.Parts) p.OpensDay = 100;
            Assert.IsFalse(b.IsOpenOn(50));
            Assert.IsTrue(b.IsOpenOn(100));
        }

        // ---------------------------------------------------------------- saves

        [Test]
        public void TheLinesOfTheFirstFormatStillLoadAndTheSecondKeepsTheDaysHours()
        {
            // As version 1 wrote it: no hour, no airport passengers, no hours of the water.
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(2);
            w.Write(12_345L);
            w.Write(10L);
            w.Write(20L);
            w.Write(1);
            w.Write(1);
            w.Write("sea.shuttle");
            w.Write(1);
            w.Write(2);
            w.Write(true);
            w.Write("Lagoon");
            w.Write(0x123456);
            for (long i = 1; i <= 6; i++) w.Write(i);
            w.Write(26);
            w.Write(80);
            w.Write(1_000L);
            w.Write(2_000L);
            w.Write(7.5f);
            w.Write(52);
            var old = new SeaplaneLineSet();
            var reader = new BinaryReader(new MemoryStream(ms.ToArray()));
            old.Read(reader, 1);
            Assert.AreEqual(ms.Length, reader.BaseStream.Position);
            SeaplaneLine l = old.Line(1);
            Assert.AreEqual(("Lagoon", 26, 80, 52, 1f, SeaplaneShut.None), (l.Name, l.Stats.LastDay.Departures, l.Stats.LastDay.Passengers, l.Stats.LastDay.Movements, l.OpenShare, l.Shut));

            // The second, saved in the middle of a day the tide is stopping: the loaded game ends it the same.
            SeaplaneLineSet set = Fly(Stop);
            void Rest(SeaplaneLineSet s, int from, int to)
            {
                for (int h = from; h <= to; h++)
                {
                    long at = Start + (24 + h) * GameCalendar.MsPerHour;
                    s.Update(at, id => Stop(id), (a, b) => 120f, 600_000, x => Type, x => Floatplane, Deep);
                    s.SampleHour(at, id => Stop(id), x => Type, (b, t) => h < 12 ? SeaplaneShut.Shallow : SeaplaneShut.None);
                }
            }

            Rest(set, 1, 10);
            var saved = new MemoryStream();
            set.Write(new BinaryWriter(saved));
            var back = new SeaplaneLineSet();
            back.Read(new BinaryReader(new MemoryStream(saved.ToArray())));
            Rest(set, 10, 24);
            Rest(back, 10, 24);
            var one = new MemoryStream();
            var two = new MemoryStream();
            set.Write(new BinaryWriter(one));
            back.Write(new BinaryWriter(two));
            CollectionAssert.AreEqual(one.ToArray(), two.ToArray());
            Assert.That(back.Line(1).OpenShare, Is.InRange(0.5f, 0.7f));
            Assert.Throws<InvalidDataException>(() => back.Read(new BinaryReader(new MemoryStream(saved.ToArray())), SeaplaneLineSet.SaveVersion + 1));
        }

        [Test]
        public void TheBasesOfTheFirstFormatStillLoadAndTheSecondKeepsTheLastBuilds()
        {
            SeaplaneBase b = Base(3);
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(4);
            w.Write(1);
            w.Write(b.Id);
            w.Write("Old dock");
            w.Write("city-dock");
            w.Write(string.Empty);
            w.Write(true);
            w.Write(true);
            b.Plan.Write(w);
            var book = new SeaplaneBook();
            var reader = new BinaryReader(new MemoryStream(ms.ToArray()));
            book.Read(reader, 1);
            Assert.AreEqual(ms.Length, reader.BaseStream.Position);
            Assert.AreEqual(("Old dock", true, 3), (book.Find(3).Name, book.Find(3).NightOps, book.Find(3).Plan.Parts.Count));
            Assert.That(book.Builds, Is.Empty);

            for (int i = 0; i < SeaplaneBook.MaxBuilds + 3; i++) book.Note(new SeaplaneBuild(SeaplaneBuildKind.Part, 3, i, 1_000 + i, 50, i, -i, 2 * i, 7f));
            Assert.AreEqual((SeaplaneBook.MaxBuilds, 3), (book.Builds.Count, book.Builds[0].PartId), "the oldest are forgotten");
            book.Forget(book.Builds[0]);
            var saved = new MemoryStream();
            book.Write(new BinaryWriter(saved));
            var back = new SeaplaneBook();
            back.Read(new BinaryReader(new MemoryStream(saved.ToArray())));
            CollectionAssert.AreEqual(book.Builds, back.Builds);
        }

        [Test]
        public void BuoysMarkBothEdgesAndTheBasinsRound()
        {
            var buoys = new List<(float x, float z)>();
            SeaplaneMarks.Buoys(Part(AirportPartKind.Waterlane, 60f, 0, (0f, 0f), (0f, 250f)), buoys);
            Assert.AreEqual(8, buoys.Count, "every 100 m at most, both sides");
            foreach ((float x, float z) in buoys) Assert.AreEqual(30f, Math.Abs(x), 0.01f);
            buoys.Clear();
            SeaplaneMarks.Buoys(Part(AirportPartKind.TurningBasin, 0f, 120, (10f, 20f)), buoys);
            Assert.AreEqual(SeaplaneMarks.BasinBuoys, buoys.Count);
            foreach ((float x, float z) in buoys) Assert.AreEqual(60.0, Math.Sqrt((x - 10) * (x - 10) + (z - 20) * (z - 20)), 0.01);
            buoys.Clear();
            SeaplaneMarks.Buoys(Part(AirportPartKind.FloatingBerth, 0f, 20, (0f, 0f)), buoys);
            Assert.That(buoys, Is.Empty);
        }

        [Test]
        public void TheFlyingBoatNeedsALongerDeeperLaneAndUsesARamp()
        {
            SeaplaneBase b = Base(1, 0f, 700f);
            Assert.That(SeaplaneReview.Refusal(b, FlyingBoat, long.MinValue, Deep), Does.Contain("long enough"));
            b = Base(1, 0f, 1_100f);
            Assert.That(SeaplaneReview.Refusal(b, FlyingBoat, long.MinValue, Deep), Does.Contain("berth"), "wider than the berth's 20 m");
            b.Plan.Add(Part(AirportPartKind.Ramp, 12f, 0, (300f, 160f), (300f, 120f)));
            Assert.IsNull(SeaplaneReview.Refusal(b, FlyingBoat, long.MinValue, Deep), "an amphibian comes ashore");
            Assert.That(SeaplaneReview.Refusal(b, FlyingBoat, long.MinValue, (x, z) => 1.5f), Does.Contain("shallow"));
        }
    }
}
