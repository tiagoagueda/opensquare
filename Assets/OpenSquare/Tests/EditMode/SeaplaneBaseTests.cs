using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>Seaplane bases and seaplane lines (issue #1424): the parts, the checks on depth and ship channels, the presets as data, the lines and their saves.</summary>
    public class SeaplaneBaseTests
    {
        /// <summary>The floatplane asset's numbers (core.europe-vehicles/floatplane: tod50_water_m, min_depth_m, width_m).</summary>
        static readonly SeaplaneNeeds Floatplane = new SeaplaneNeeds(490.0, 1.2, 14.6, false);

        [TearDown]
        public void ResetRules() => SeaplaneRules.Set(null, null);

        static float Deep(float x, float z) => 6f;

        static AirportPart Part(AirportPartKind kind, float w = 0f, int value = 0, params (float x, float z)[] points)
        {
            var p = new AirportPart { Kind = kind, WidthM = w, Value = value };
            p.Points.AddRange(points);
            return p;
        }

        /// <summary>A base with one lane along +X from the origin, a taxi channel beside it and a berth.</summary>
        static SeaplaneBase Simple(float laneLength = 800f, float laneWidth = 75f)
        {
            var b = new SeaplaneBase { DesignAircraft = "core.europe-vehicles/floatplane" };
            b.Plan.Add(Part(AirportPartKind.Waterlane, laneWidth, 0, (0f, 0f), (laneLength, 0f)));
            b.Plan.Add(Part(AirportPartKind.TaxiChannel, 45f, 0, (0f, 90f), (laneLength, 90f)));
            b.Plan.Add(Part(AirportPartKind.FloatingBerth, 0f, 20, (laneLength / 2f, 140f)));
            return b;
        }

        static List<AirportFinding> Check(SeaplaneBase b, Func<float, float, float> depth = null, IReadOnlyList<ShipChannel> channels = null, SeaplaneNeeds? design = null) =>
            SeaplaneReview.Check(b, depth ?? Deep, channels, design ?? Floatplane);

        static IEnumerable<string> Words(IEnumerable<AirportFinding> f, FindingLevel level) => f.Where(x => x.Level == level).Select(x => x.English);

        // ---------------------------------------------------------------- rules

        [Test]
        public void TheRulesDefaultToTheFaaAndIcaoValuesAndARegionOverridesFields()
        {
            SeaplaneRules d = SeaplaneRules.Default;
            Assert.AreEqual((1.8f, 1.2f), (d.DepthPreferredM, d.DepthLimitM));
            Assert.AreEqual((1.3, 1.0), (d.LengthFactorPreferred, d.LengthFactorLimit), "the research's table C2: one pair of factors");
            Assert.AreEqual(150f, d.ShippingBufferM);
            Assert.IsFalse(d.NightOps, "day only by default");

            var us = new AerodromeRegion("us", new[] { "us" }).Set("width_limit_m", "61").Set("night_ops", "true");
            SeaplaneRules rules = SeaplaneRules.Read(new[] { new KeyValuePair<string, string>("shipping_buffer_m", "200") }, new[] { us });
            SeaplaneRules.Set(rules, "");
            Assert.AreEqual((60f, 200f, false), (SeaplaneRules.Current.WidthLimitM, SeaplaneRules.Current.ShippingBufferM, SeaplaneRules.Current.NightOps));
            SeaplaneRules.Set(rules, "US");
            Assert.AreEqual((61f, 200f, true), (SeaplaneRules.Current.WidthLimitM, SeaplaneRules.Current.ShippingBufferM, SeaplaneRules.Current.NightOps));
            SeaplaneRules.Set(null, "US");
            Assert.AreSame(SeaplaneRules.Default, SeaplaneRules.Current);
        }

        [Test]
        public void WrongRulesAreRefusedWhenTheyLoad()
        {
            Assert.Throws<FormatException>(() => SeaplaneRules.Read(new[] { new KeyValuePair<string, string>("depth_limit_mm", "1") }, null));
            Assert.Throws<FormatException>(() => SeaplaneRules.Read(new[] { new KeyValuePair<string, string>("depth_limit_m", "-1") }, null));
            Assert.Throws<FormatException>(() => SeaplaneRules.Read(new[] { new KeyValuePair<string, string>("night_ops", "maybe") }, null));
            Assert.Throws<FormatException>(() => SeaplaneRules.Read(new[] { new KeyValuePair<string, string>("depth_limit_m", "2.5") }, null), "preferred 1.8 under the limit");
            var a = new AerodromeRegion("a", new[] { "NO" });
            var b = new AerodromeRegion("b", new[] { "no" });
            Assert.Throws<FormatException>(() => SeaplaneRules.Read(null, new[] { a, b }), "a country in two regions");
            AerodromeRegion bad = new AerodromeRegion("c", new[] { "SE" }).Set("depth_limit_m", "9");
            Assert.Throws<FormatException>(() => SeaplaneRules.Read(null, new[] { bad }), "a region's values are checked as they would apply");
        }

        // ---------------------------------------------------------------- depth, length and width

        [Test]
        public void AGoodLaneOnDeepWaterHasNothingWrong()
        {
            Assert.That(Check(Simple()), Is.Empty);
        }

        [Test]
        public void ShallowWaterWarnsBelowThePreferredDepthAndRefusesBelowTheLimit()
        {
            Assert.That(Words(Check(Simple(), (x, z) => 1.5f), FindingLevel.Warn).Count(), Is.GreaterThan(0));
            Assert.That(Words(Check(Simple(), (x, z) => 1.5f), FindingLevel.Refuse), Is.Empty, "1.5 m is over the 1.2 m limit");
            Assert.That(SeaplaneReview.Refuses(Check(Simple(), (x, z) => 1.0f)), Is.True);
            Assert.That(SeaplaneReview.Refuses(Check(Simple(), (x, z) => 0f)), Is.True, "dry land");
            // One shoal on the lane's edge is enough.
            Assert.That(SeaplaneReview.Refuses(Check(Simple(), (x, z) => x > 300f && x < 350f && z > 30f && z < 40f ? 0.5f : 5f)), Is.True, "the lane's whole width is looked at");
            // An aircraft's own minimum depth raises the limit.
            var deep = new SeaplaneNeeds(490, 2.5, 14.6, false);
            Assert.That(SeaplaneReview.Refuses(Check(Simple(), (x, z) => 2f, null, deep)), Is.True);
        }

        [Test]
        public void TheLaneLengthComesFromTheDesignAircraftsTakeOffRun()
        {
            // 490 m: refused under 490, warned under 637 (1.3 times), good from there.
            Assert.That(SeaplaneReview.Refuses(Check(Simple(480f))), Is.True);
            Assert.That(Words(Check(Simple(600f)), FindingLevel.Warn).Count(), Is.EqualTo(1));
            Assert.That(Check(Simple(640f)), Is.Empty);
            Assert.That(Check(Simple(300f), null, null, new SeaplaneNeeds()), Is.Empty, "no design aircraft: the length is left alone");
        }

        [Test]
        public void TheLaneWidthWarnsBelowPreferredAndRefusesBelowTheLimit()
        {
            Assert.That(Check(Simple(800f, 75f)), Is.Empty);
            Assert.That(Words(Check(Simple(800f, 65f)), FindingLevel.Warn).Count(), Is.EqualTo(1));
            Assert.That(SeaplaneReview.Refuses(Check(Simple(800f, 50f))), Is.True);
            SeaplaneRules.Set(SeaplaneRules.Read(new[] { new KeyValuePair<string, string>("width_limit_m", "70") }, null), "");
            Assert.That(SeaplaneReview.Refuses(Check(Simple(800f, 65f))), Is.True, "a region may ask for more");
        }

        // ---------------------------------------------------------------- shipping channels (AW3)

        static ShipChannel Channel(float z, float width = 60f) => new ShipChannel(new[] { (-500f, z), (1500f, z) }, width);

        [Test]
        public void ALaneMayNotCrossAShippingChannelAndWarnsWithin150Metres()
        {
            // The lane's edge is at z = -37.5; the channel's near edge 30 m from its middle.
            Assert.That(SeaplaneReview.Refuses(Check(Simple(), null, new[] { Channel(0f) })), Is.True, "along the lane");
            var across = new ShipChannel(new[] { (400f, -800f), (400f, 800f) }, 40f);
            Assert.That(SeaplaneReview.Refuses(Check(Simple(), null, new[] { across })), Is.True, "across it");
            Assert.That(Words(Check(Simple(), null, new[] { Channel(-200f) }), FindingLevel.Warn).Count(), Is.EqualTo(1), "gap 132.5 m");
            Assert.That(Check(Simple(), null, new[] { Channel(-300f) }), Is.Empty, "gap 232.5 m");
            Assert.That(Check(Simple(), null, new[] { Channel(-300f), Channel(900f) }), Is.Empty);
            // The buffer is the region's.
            SeaplaneRules.Set(SeaplaneRules.Read(new[] { new KeyValuePair<string, string>("shipping_buffer_m", "300") }, null), "");
            Assert.That(Words(Check(Simple(), null, new[] { Channel(-300f) }), FindingLevel.Warn).Count(), Is.EqualTo(1));
        }

        [Test]
        public void SegmentDistancesAreExact()
        {
            Assert.AreEqual(0f, SeaplaneReview.SegmentDistance(0, 0, 10, 10, 0, 10, 10, 0));
            Assert.AreEqual(5f, SeaplaneReview.SegmentDistance(0, 0, 10, 0, 0, 5, 10, 5), 1e-4f);
            Assert.AreEqual(5f, SeaplaneReview.SegmentDistance(0, 0, 10, 0, 15, 0, 20, 0), 1e-4f);
            Assert.AreEqual(3f, SeaplaneReview.DistanceToSegment(5, 3, 0, 0, 10, 0), 1e-4f);
        }

        // ---------------------------------------------------------------- the other parts

        [Test]
        public void ATaxiChannelWarnsBelow45MetresAndRefusesBelow38()
        {
            SeaplaneBase b = Simple();
            b.Plan.Parts[1].WidthM = 40f;
            Assert.That(Words(Check(b), FindingLevel.Warn).Count(), Is.EqualTo(1));
            b.Plan.Parts[1].WidthM = 30f;
            Assert.That(SeaplaneReview.Refuses(Check(b)), Is.True);
        }

        [Test]
        public void ATurningBasinNeedsItsDiameterAndAReachingBerthIsChecked()
        {
            SeaplaneBase b = Simple();
            b.Plan.Add(Part(AirportPartKind.TurningBasin, 0f, 50, (-120f, 90f)));
            Assert.That(SeaplaneReview.Refuses(Check(b)), Is.True, "under 60 m");
            b.Plan.Parts[b.Plan.Parts.Count - 1].Value = 100;
            Assert.That(Words(Check(b), FindingLevel.Warn).Count(), Is.EqualTo(1), "under twice the lane's 75 m");
            b.Plan.Parts[b.Plan.Parts.Count - 1].Value = 150;
            Assert.That(Check(b), Is.Empty);

            // A berth far from every channel and lane is cut off.
            b.Plan.Add(Part(AirportPartKind.FloatingBerth, 0f, 20, (400f, 900f)));
            Assert.That(Words(Check(b), FindingLevel.Warn).Single(), Does.Contain("reaches"));
        }

        [Test]
        public void ARampsToeMustStandInTheWaterAndABaseNeedsALaneAndABerth()
        {
            SeaplaneBase b = Simple();
            b.Plan.Add(Part(AirportPartKind.Ramp, 12f, 0, (-60f, 150f), (-60f, 120f)));
            Assert.That(Check(b), Is.Empty);
            Assert.That(SeaplaneReview.Refuses(Check(b, (x, z) => z > 100f && z < 130f ? 0.4f : 6f)), Is.True, "a dry toe");

            var empty = new SeaplaneBase();
            Assert.That(Words(Check(empty), FindingLevel.Warn).Single(), Does.Contain("waterlane"));
            var noBerth = new SeaplaneBase();
            noBerth.Plan.Add(Part(AirportPartKind.Waterlane, 75f, 0, (0f, 0f), (800f, 0f)));
            Assert.That(Words(Check(noBerth), FindingLevel.Warn).Single(), Does.Contain("berth"));
        }

        // ---------------------------------------------------------------- who may use a base

        [Test]
        public void TheWaterLimitsWhichTypesMayFlyABase()
        {
            SeaplaneBase b = Simple(700f);
            Assert.IsNull(SeaplaneReview.Refusal(b, Floatplane, long.MinValue, Deep));
            Assert.That(SeaplaneReview.Refusal(b, new SeaplaneNeeds(0, 0, 10, false), long.MinValue, Deep), Does.Contain("water"));
            Assert.That(SeaplaneReview.Refusal(b, new SeaplaneNeeds(900, 1.2, 25, false), long.MinValue, Deep), Does.Contain("long enough"), "a bigger flying boat");
            Assert.That(SeaplaneReview.Refusal(b, new SeaplaneNeeds(490, 3.0, 14.6, false), long.MinValue, (x, z) => 2f), Does.Contain("shallow"));
            Assert.That(SeaplaneReview.Refusal(b, new SeaplaneNeeds(490, 1.2, 25.0, false), long.MinValue, Deep), Does.Contain("berth"), "the berth takes 20 m of span");
            Assert.That(SeaplaneReview.Refusal(Simple(700f, 50f), Floatplane, long.MinValue, Deep), Does.Contain("wide"));
            // An amphibian may use a ramp instead.
            SeaplaneBase ramp = Simple(700f);
            ramp.Plan.Remove(3);
            ramp.Plan.Add(Part(AirportPartKind.Ramp, 12f, 0, (-60f, 150f), (-60f, 120f)));
            Assert.That(SeaplaneReview.Refusal(ramp, Floatplane, long.MinValue, Deep), Does.Contain("berth"));
            Assert.IsNull(SeaplaneReview.Refusal(ramp, new SeaplaneNeeds(490, 1.2, 14.6, true), long.MinValue, Deep));
            // Parts not open yet do not count.
            SeaplaneBase building = Simple(700f);
            foreach (AirportPart p in building.Plan.Parts) p.OpensDay = 100;
            Assert.That(SeaplaneReview.Refusal(building, Floatplane, 50, Deep), Does.Contain("no open"));
            Assert.IsNull(SeaplaneReview.Refusal(building, Floatplane, 100, Deep));
        }

        // ---------------------------------------------------------------- the presets as data

        static TransportContent Base()
        {
            var errors = new List<string>();
            TransportContent content = TransportContent.LoadBase(errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            return content;
        }

        [Test]
        public void TheShippedPresetsAreACatalogueOfCoreTransportAndEachBuildsAGoodBase()
        {
            TransportContent content = Base();
            CollectionAssert.AreEqual(new[] { "city-dock", "lake-base", "harbour-flight-centre", "lagoon-hub" }, content.AirportPresets.All.Where(x => x.Kind == AirportPresetKind.SeaplaneBase).Select(p => p.Id).ToArray(), "smallest first");
            Assert.AreEqual("core.transport", content.PackageOf("lagoon-hub"));
            foreach (AirportPreset p in content.AirportPresets.All.Where(x => x.Kind == AirportPresetKind.SeaplaneBase))
            {
                // The design aircraft is the floatplane: its run over water and the preset's default lane agree.
                Assert.That(p.DefaultRunwayM, Is.GreaterThanOrEqualTo(Floatplane.Tod50WaterM * 1.3), p.Id + " default lane is at least the preferred length");
                foreach (int side in new[] { 1, -1 })
                {
                    var lane = new AirportRunway(1000f, -2000f, 37f, SeaplanePresets.ClampLane(p, 0), 75f, 0f, 0f);
                    SeaplaneBase b = SeaplanePresets.Build(p, lane, side);
                    Assert.AreEqual(p.Id, b.PresetId);
                    Assert.AreEqual(p.Lanes, b.Plan.Count(AirportPartKind.Waterlane), p.Id);
                    Assert.AreEqual(p.Berths, b.Plan.Count(AirportPartKind.FloatingBerth), p.Id);
                    Assert.AreEqual(p.Ramp ? 1 : 0, b.Plan.Count(AirportPartKind.Ramp), p.Id);
                    Assert.AreEqual(p.FuelDockPlaces > 0 ? 1 : 0, b.Plan.Count(AirportPartKind.FuelDock), p.Id);
                    Assert.That(SeaplanePartCatalog.PlanPriceCents(b), Is.GreaterThan(0), p.Id);
                    Assert.AreEqual(b.Plan.Parts.Count, b.Plan.Parts.Select(x => x.Id).Distinct().Count(), "ids are unique");
                    // On deep, empty water the preset is good: no refusal and no warning.
                    List<AirportFinding> f = Check(b);
                    Assert.That(f.Select(x => x.ToString()), Is.Empty, $"{p.Id} side {side}");
                    Assert.IsNull(SeaplaneReview.Refusal(b, Floatplane, long.MinValue, Deep), p.Id);
                }
            }
        }

        [Test]
        public void APresetsShoreSideIsTheSideAskedFor()
        {
            AirportPreset p = Base().AirportPresets.Find("harbour-flight-centre");
            var lane = new AirportRunway(0f, 0f, 90f, 1500f, 75f, 0f, 0f);   // heading east: right is south (negative Z)
            SeaplaneBase right = SeaplanePresets.Build(p, lane, 1), left = SeaplanePresets.Build(p, lane, -1);
            Assert.That(right.Plan.First(AirportPartKind.FloatingBerth).At.z, Is.LessThan(-100f));
            Assert.That(left.Plan.First(AirportPartKind.FloatingBerth).At.z, Is.GreaterThan(100f));
            // Berths face the water: from the shore towards the lane.
            Assert.AreEqual(0f, AngleBetween(right.Plan.First(AirportPartKind.FloatingBerth).HeadingDeg, 0f), 0.01f, "nose north, towards the lane");
            Assert.AreEqual(0f, AngleBetween(left.Plan.First(AirportPartKind.FloatingBerth).HeadingDeg, 180f), 0.01f);
        }

        static float AngleBetween(float a, float b)
        {
            float d = (a - b) % 360f;
            if (d > 180f) d -= 360f;
            if (d < -180f) d += 360f;
            return d;
        }

        [Test]
        public void APresetOpensItsPartsOneByOneAfterTheirBuildDays()
        {
            AirportPreset p = Base().AirportPresets.Find("lake-base");
            var lane = new AirportRunway(0f, 0f, 0f, p.DefaultRunwayM, 75f, 0f, 0f);
            SeaplaneBase b = SeaplanePresets.Build(p, lane, 1, today: 1_000);
            Assert.That(b.OpensDay, Is.GreaterThan(1_000));
            Assert.That(b.IsOpenOn(1_000), Is.False);
            Assert.That(b.IsOpenOn(b.OpensDay), Is.True);
            Assert.That(SeaplaneReview.Refusal(b, Floatplane, 1_000, Deep), Is.Not.Null);
            Assert.IsNull(SeaplaneReview.Refusal(b, Floatplane, b.OpensDay, Deep));
        }

        [Test]
        public void AModAddsAPresetAndABadOneIsRefusedWithWhy()
        {
            TransportContent content = Base();
            var errors = new List<string>();
            content.AddFile("mod.toml", "catalog = \"airport-presets\"\n[\"mod.dock\"]\nkind = \"seaplane-base\"\nname = \"Dock\"\ndesign_aircraft = \"p/a\"\nmin_runway_m = 600\nmax_runway_m = 900\ndefault_runway_m = 700\nberths = 3\n", errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            Assert.NotNull(content.AirportPresets.Find("mod.dock"));

            content.AddFile("bad.toml", "catalog = \"airport-presets\"\n[\"bad.dock\"]\nkind = \"seaplane-base\"\nname = \"Bad\"\ndesign_aircraft = \"nothing\"\nmin_runway_m = 900\nmax_runway_m = 600\ndefault_runway_m = 700\n", errors);
            Assert.That(errors, Has.Count.EqualTo(1));
            Assert.That(errors[0], Does.Contain("design_aircraft").And.Contain("lane lengths").And.Contain("berths or a ramp"));
            Assert.IsNull(content.AirportPresets.Find("bad.dock"));
        }

        [Test]
        public void TheShippedServicesAreTheTwinOfTheHelicopterOnes()
        {
            TransportContent content = Base();
            SeaplaneServiceType shuttle = content.SeaplaneServices.Find("sea.shuttle");
            Assert.NotNull(shuttle);
            Assert.AreEqual("core.europe-vehicles/floatplane", shuttle.VehicleAsset);
            Assert.IsTrue(content.SeaplaneServices.Find("sea.charter").Charter);
            // Day only: the shuttle's hours are cut to the ruleset's daylight unless both bases are lit.
            HelicopterServiceType day = shuttle.ToShuttle(false, 8 * 60, 17 * 60), night = shuttle.ToShuttle(true, 8 * 60, 17 * 60);
            Assert.AreEqual((8 * 60, 17 * 60), (day.OpenMinute, day.CloseMinute));
            Assert.AreEqual((shuttle.OpenMinute, shuttle.CloseMinute), (night.OpenMinute, night.CloseMinute));
            Assert.That(day.DeparturesPerDay, Is.LessThan(night.DeparturesPerDay));
        }

        // ---------------------------------------------------------------- lines

        static SeaplaneStop Stop(int id, float x, float z, bool night = false)
        {
            SeaplaneBase b = Simple(700f);
            b.Id = id;
            b.NightOps = night;
            foreach (AirportPart p in b.Plan.Parts)
            {
                for (int i = 0; i < p.Points.Count; i++) p.Points[i] = (p.Points[i].x + x, p.Points[i].z + z);
            }

            return new SeaplaneStop(b);
        }

        static readonly SeaplaneServiceType Type = new SeaplaneServiceType
        {
            Id = "t.sea", Name = "Seaplane", Seats = 6, CruiseSpeedMs = 65f, FlagFallCents = 5_000, PerKmCents = 220, HeadwayMinutes = 60,
            OpenMinute = 360, CloseMinute = 1_260, CostPerFlightHourCents = 90_000, CostPerYearCents = 25_000_000, AvailableYear = 1950, RangeKm = 700f,
        };

        static readonly long Y2035 = GameCalendar.ToMilliseconds(2035, 5, 1);

        static void Fly(SeaplaneLineSet set, long ms, Func<int, SeaplaneStop?> stops, Func<float, float, float> depth = null) =>
            set.Update(ms, stops, (x, y) => 120f, 600_000, s => Type, s => Floatplane, depth ?? Deep);

        [Test]
        public void ALineJoinsTwoBasesAndTheWaterLimitsItsType()
        {
            var set = new SeaplaneLineSet();
            SeaplaneStop a = Stop(1, 0f, 0f), far = Stop(2, 30_000f, 0f), near = Stop(3, 1_000f, 0f);
            Assert.That(set.Add("t.sea", a, far, Type, Floatplane, 0, Deep, out string why), Is.EqualTo(1), why);
            Assert.That(set.Add("t.sea", far, a, Type, Floatplane, 0, Deep, out why), Is.EqualTo(0));
            Assert.That(why, Does.Contain("already"));
            Assert.That(set.Add("t.sea", a, near, Type, Floatplane, 0, Deep, out why), Is.EqualTo(0));
            Assert.That(why, Does.Contain("too close"));
            Assert.That(set.Add("t.sea", a, Stop(4, 50_000f, 0f), Type, new SeaplaneNeeds(1_500, 1.2, 25, false), 0, Deep, out why), Is.EqualTo(0));
            Assert.That(why, Does.Contain("long enough"), "the waterlane limits which types fly");
            Assert.That(set.Add("t.sea", a, Stop(5, 50_000f, 0f), Type, Floatplane, 0, (x, z) => 0.8f, out why), Is.EqualTo(0));
            Assert.That(why, Does.Contain("shallow"));
            Assert.That(set.Add("t.sea", a, Stop(6, 800_000f, 0f), Type, Floatplane, 0, Deep, out why), Is.EqualTo(0));
            Assert.That(why, Does.Contain("range"));
        }

        [Test]
        public void ALineFliesItsDayEveryCalendarDayAndEarnsAndCostsLikeAHelicopterLine()
        {
            var set = new SeaplaneLineSet();
            SeaplaneStop a = Stop(1, 0f, 0f), b = Stop(2, 30_000f, 0f);
            set.Add("t.sea", a, b, Type, Floatplane, 0, Deep, out _);
            long day = GameCalendar.MsPerDay;
            Func<int, SeaplaneStop?> stops = id => id == 1 ? a : id == 2 ? b : (SeaplaneStop?)null;
            Fly(set, Y2035, stops);
            Assert.That(set.Line(1).Stats.Days, Is.EqualTo(0), "the first update only notes the day");
            Fly(set, Y2035 + 2 * day, stops);
            SeaplaneLine l = set.Line(1);
            Assert.That(l.Flying, Is.True);
            Assert.That(l.Stats.Days, Is.EqualTo(2));
            Assert.That(l.Stats.LastDay.Departures, Is.GreaterThan(0));
            Assert.That(l.Stats.LastDay.Passengers, Is.GreaterThan(0));
            set.TakeMoney(out long income, out long cost);
            Assert.That(income, Is.EqualTo(l.Stats.FareCents));
            Assert.That(cost, Is.GreaterThan(0));
            Assert.That(set.MovementsAt(1), Is.GreaterThan(0));
            Assert.That(l.Stats.LastDay.FlightHours, Is.GreaterThan(l.Stats.LastDay.Departures * (float)(30.0 * 1000 / 65.0 / 3600.0)), "the water-taxi legs add to the time");
        }

        [Test]
        public void DayOnlyBasesFlyFewerDeparturesThanLitOnes()
        {
            int Departures(bool nightA, bool nightB)
            {
                var set = new SeaplaneLineSet();
                SeaplaneStop a = Stop(1, 0f, 0f, nightA), b = Stop(2, 30_000f, 0f, nightB);
                set.Add("t.sea", a, b, Type, Floatplane, 0, Deep, out _);
                Func<int, SeaplaneStop?> stops = id => id == 1 ? a : b;
                Fly(set, Y2035, stops);
                Fly(set, Y2035 + GameCalendar.MsPerDay, stops);
                return set.Line(1).Stats.LastDay.Departures;
            }

            Assert.That(Departures(false, false), Is.LessThan(Departures(true, true)), "7:00 to 19:00 against 6:00 to 21:00");
            Assert.That(Departures(true, false), Is.EqualTo(Departures(false, false)), "one lit base is not enough for a night flight");
        }

        [Test]
        public void ALineStopsFlyingWhenItsBaseOrItsWaterGoes()
        {
            var set = new SeaplaneLineSet();
            SeaplaneStop a = Stop(1, 0f, 0f), b = Stop(2, 30_000f, 0f);
            set.Add("t.sea", a, b, Type, Floatplane, 0, Deep, out _);
            long day = GameCalendar.MsPerDay;
            Func<int, SeaplaneStop?> both = id => id == 1 ? a : b;
            Fly(set, Y2035, both);
            Fly(set, Y2035 + day, id => id == 1 ? a : (SeaplaneStop?)null);
            Assert.That(set.Line(1).Flying, Is.False, "a base is gone");
            Fly(set, Y2035 + 2 * day, both, (x, z) => 0.5f);
            Assert.That(set.Line(1).Flying, Is.False, "the water is too shallow now");
            Fly(set, Y2035 + 3 * day, both);
            Assert.That(set.Line(1).Flying, Is.True, "and back");
            Assert.That(set.RemoveBase(2), Is.EqualTo(1));
            Assert.That(set.Count, Is.EqualTo(0));
        }

        // ---------------------------------------------------------------- saves

        [Test]
        public void TheBookAndItsPlansKeepTheirPartsInTheSave()
        {
            TransportContent content = Base();
            var book = new SeaplaneBook();
            AirportPreset p = content.AirportPresets.Find("lagoon-hub");
            SeaplaneBase b = SeaplanePresets.Build(p, new AirportRunway(0f, 0f, 20f, 1200f, 75f, 0f, 0f), 1, 500);
            b.Name = "Maldives";
            b.NightOps = true;
            Assert.NotNull(book.Add(b, out _));
            Assert.NotNull(book.Add(SeaplanePresets.Build(content.AirportPresets.Find("city-dock"), new AirportRunway(5000f, 0f, 90f, 640f, 75f, 0f, 0f), -1), out _));
            Assert.That(book.Remove(2), Is.True);
            SeaplaneBase third = book.Add(Simple(), out _);
            Assert.AreEqual(3, third.Id, "numbers are never reused");

            var ms = new MemoryStream();
            book.Write(new BinaryWriter(ms));
            var back = new SeaplaneBook();
            back.Read(new BinaryReader(new MemoryStream(ms.ToArray())));
            Assert.AreEqual(book.Count, back.Count);
            SeaplaneBase r = back.Find(1);
            Assert.AreEqual(("Maldives", "lagoon-hub", true, "core.europe-vehicles/floatplane"), (r.Name, r.PresetId, r.NightOps, r.DesignAircraft));
            Assert.AreEqual(b.Plan.Parts.Count, r.Plan.Parts.Count);
            for (int i = 0; i < b.Plan.Parts.Count; i++)
            {
                AirportPart x = b.Plan.Parts[i], y = r.Plan.Parts[i];
                Assert.AreEqual((x.Id, x.Kind, x.WidthM, x.Value, x.Count, x.CostCents, x.OpensDay), (y.Id, y.Kind, y.WidthM, y.Value, y.Count, y.CostCents, y.OpensDay));
                CollectionAssert.AreEqual(x.Points, y.Points);
            }

            Assert.AreEqual(b.OpensDay, r.OpensDay);
            Assert.AreEqual(4, back.Add(Simple(), out _).Id);
            Assert.That(back.Nearest(r.Middle.x, r.Middle.z, 10f), Is.SameAs(r));
            Assert.IsNull(back.Nearest(1e6f, 1e6f, 100f));
            Assert.Throws<InvalidDataException>(() => back.Read(new BinaryReader(new MemoryStream(ms.ToArray())), SeaplaneBook.SaveVersion + 1));
        }

        [Test]
        public void TheLinesKeepTheirStatsNamesAndColoursInTheSave()
        {
            var set = new SeaplaneLineSet();
            SeaplaneStop a = Stop(1, 0f, 0f), b = Stop(2, 30_000f, 0f);
            set.Add("t.sea", a, b, Type, Floatplane, 0, Deep, out _);
            Assert.That(set.SetName(1, "  Lagoon\nrun "), Is.True);
            Assert.That(set.SetColour(1, 0xABCDEF), Is.True);
            Assert.That(set.SetName(9, "x"), Is.False);
            Func<int, SeaplaneStop?> both = id => id == 1 ? a : b;
            Fly(set, Y2035, both);
            Fly(set, Y2035 + 3 * GameCalendar.MsPerDay, both);
            var ms = new MemoryStream();
            set.Write(new BinaryWriter(ms));
            var back = new SeaplaneLineSet();
            back.Read(new BinaryReader(new MemoryStream(ms.ToArray())));
            SeaplaneLine x = set.Line(1), y = back.Line(1);
            Assert.AreEqual(("Lagoon run", 0xABCDEF, x.FromBase, x.ToBase), (y.Name, y.Colour, y.FromBase, y.ToBase));
            Assert.AreEqual((x.Stats.Days, x.Stats.Flights, x.Stats.Passengers, x.Stats.FareCents), (y.Stats.Days, y.Stats.Flights, y.Stats.Passengers, y.Stats.FareCents));
            Assert.AreEqual(x.Stats.LastDay.Departures, y.Stats.LastDay.Departures);
            // Money not yet taken is kept, and numbers go on where they were.
            back.TakeMoney(out long inc, out long cost);
            set.TakeMoney(out long inc0, out long cost0);
            Assert.AreEqual((inc0, cost0), (inc, cost));
            Assert.That(back.Add("t.sea", a, Stop(3, 20_000f, 0f), Type, Floatplane, 0, Deep, out _), Is.EqualTo(2));
        }

        [Test]
        public void TheNewPartKindsFitTheUnchangedPlanFormat()
        {
            var plan = new AirportPlan();
            plan.Add(Part(AirportPartKind.Waterlane, 75f, 0, (0f, 0f), (800f, 0f)));
            plan.Add(Part(AirportPartKind.Windsock, 0f, 0, (3f, 3f)));
            var ms = new MemoryStream();
            plan.Write(new BinaryWriter(ms));
            AirportPlan back = AirportPlan.Read(new BinaryReader(new MemoryStream(ms.ToArray())));
            Assert.AreEqual(AirportPartKind.Waterlane, back.Parts[0].Kind);
            Assert.AreEqual((byte)100, (byte)AirportPartKind.Waterlane, "saved by value: these numbers are final");
            Assert.AreEqual((byte)105, (byte)AirportPartKind.FuelDock);
            Assert.AreEqual(4, AirportPlan.FormatVersion, "format 2 is the fuel state (#1420), 3 ground handling (#1417), 4 air cargo (#1421); seaplane bases add no format of their own");
        }

        [Test]
        public void PricesBuildDaysAndUpkeepFollowTheCatalogue()
        {
            AirportPart lane = Part(AirportPartKind.Waterlane, 75f, 0, (0f, 0f), (1000f, 0f));
            Assert.AreEqual(1000L * 400 * 100, SeaplanePartCatalog.PriceCents(lane));
            Assert.AreEqual(30, SeaplanePartCatalog.BuildDays(lane));
            Assert.AreEqual(SeaplanePartCatalog.PriceCents(lane) * 300 / 10_000, SeaplanePartCatalog.UpkeepCentsPerYear(lane));
            AirportPart dock = Part(AirportPartKind.FuelDock);
            dock.Count = 2;
            Assert.AreEqual((1_200_000L + 600_000L) * 100, SeaplanePartCatalog.PriceCents(dock));
            Assert.AreEqual(SeaplanePartCatalog.PriceCents(dock) * 500 / 10_000, SeaplanePartCatalog.UpkeepCentsPerYear(dock), "the fuel dock is mechanical: 5 %");
            AirportPart hangar = Part(AirportPartKind.Hangar);
            Assert.AreEqual(AirportPartCatalog.PriceCents(hangar), SeaplanePartCatalog.PriceCents(hangar), "land parts cost what an airport's do");
            Assert.That(SeaplanePartCatalog.BerthLengthM(14.6), Is.EqualTo(16.22f).Within(0.01f));
        }
    }
}
