using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Air traffic control and navigation aids (issue #1418): the control tiers
    /// and their rates, the approach category of each runway end from its kit,
    /// the weather minima and the arrival gaps, the siting checks and the survey
    /// against the city, the airspace and restricted areas, and the flights held,
    /// diverted and kept on the ground by the gate.
    /// </summary>
    public class AtcTests
    {
        [TearDown]
        public void ResetRules() => AerodromeRules.Set(null, null);

        static AirportRunway Runway(int length, float heading = 90f, float x = 0f, float z = 0f) => new AirportRunway(x, z, heading, length, 45f, 20f, 20f);

        static Airport Preset(string id, int length = 0, int side = 1)
        {
            AirportPreset p = AirportPresets.Find(id);
            Assert.NotNull(p, id);
            AirportRunway rw = Runway(AirportPresets.ClampRunway(p, length));
            return new Airport { TypeId = p.TypeId, Runway = rw, Side = side, Plan = AirportPresets.Build(p, rw, side) };
        }

        /// <summary>A plan of one 2 km runway along X and whatever parts are given (each at a point north of it).</summary>
        static AirportPlan Plain(ApproachKind approach, params AirportPart[] parts)
        {
            var plan = new AirportPlan();
            var r = new AirportPart { Kind = AirportPartKind.Runway, WidthM = 45f };
            r.Points.Add((-1000f, 0f));
            r.Points.Add((1000f, 0f));
            r.SetApproach(0, approach);
            r.SetApproach(1, approach);
            plan.Add(r);
            foreach (AirportPart p in parts)
            {
                if (p.Points.Count == 0) p.Points.Add((0f, 300f));
                plan.Add(p);
            }

            return plan;
        }

        static AirportPart Part(AirportPartKind kind, int value = 0, bool endB = false)
        {
            var p = new AirportPart { Kind = kind, Value = value };
            if (endB) p.Set(AtcParts.EndB, true);
            return p;
        }

        // ---------------------------------------------------------------- tiers (AC8)

        [Test]
        public void EachTierUnlocksRateInstrumentAndNight()
        {
            AtcRules r = AerodromeRules.Current.Atc;
            AtcStatus windsock = AtcStatus.Of(Plain(ApproachKind.Visual, Part(AirportPartKind.Windsock)), long.MinValue);
            Assert.AreEqual(AtcTier.Windsock, windsock.Tier);
            Assert.IsFalse(windsock.Instrument);
            Assert.IsFalse(windsock.Night);
            Assert.AreEqual(r.WindsockMovements, windsock.RateOf(30));

            AtcStatus afis = AtcStatus.Of(Plain(ApproachKind.Visual, Part(AirportPartKind.Windsock, 1), Part(AirportPartKind.AfisUnit)), long.MinValue);
            Assert.AreEqual(AtcTier.Afis, afis.Tier);
            Assert.IsTrue(afis.Instrument);
            Assert.IsTrue(afis.Night, "a lit windsock and an AFIS unit work at night");
            Assert.AreEqual(r.AfisMovements, afis.RateOf(30));
            Assert.AreEqual(r.WindsockMovements, afis.RateOf(30, 0), "an AFIS unit nobody staffs is a windsock");

            AtcStatus tower = AtcStatus.Of(Plain(ApproachKind.Visual, Part(AirportPartKind.Windsock), Part(AirportPartKind.Tower, 30)), long.MinValue);
            Assert.AreEqual(AtcTier.Tower, tower.Tier);
            Assert.IsFalse(tower.Night, "no lit windsock: no flights at night");
            Assert.AreEqual(31, tower.RateOf(31));
            Assert.AreEqual(r.AfisMovements, tower.RateOf(31, 0), "an empty tower falls to the AFIS rate");
            Assert.AreEqual(23, tower.RateOf(31, 0.5), "linearly between");

            AtcStatus remote = AtcStatus.Of(Plain(ApproachKind.Visual, Part(AirportPartKind.RemoteTowerMast)), long.MinValue);
            Assert.AreEqual(AtcTier.RemoteTower, remote.Tier);
            Assert.AreEqual(40, remote.RateOf(40));
        }

        [Test]
        public void TheRulesetTunesTheTiersUnderAtc()
        {
            AerodromeRules rules = AerodromeRules.Default.Clone();
            rules.Apply("atc.afis_movements", "20");
            rules.Apply("atc.cat1_dh_m", "75");
            Assert.AreEqual(20, rules.Atc.AfisMovements);
            Assert.AreEqual(75, rules.Atc.CatIDhM, 1e-9);
            Assert.AreEqual(15, AerodromeRules.Default.Atc.AfisMovements, "the default is untouched");
            Assert.That(() => rules.Apply("atc.no_such_key", "1"), Throws.Exception);
            Assert.That(() => rules.Apply("atc.afis_movements", "-3"), Throws.Exception);
            AerodromeRules.Set(rules, null);
            AtcStatus afis = AtcStatus.Of(Plain(ApproachKind.Visual, Part(AirportPartKind.AfisUnit)), long.MinValue);
            Assert.AreEqual(20, afis.RateOf(40));
        }

        // ---------------------------------------------------------------- categories (AC10) and minima (AX1)

        [Test]
        public void AnEndFliesTheApproachItsKitAllows()
        {
            AtcStatus declaredOnly = AtcStatus.Of(Plain(ApproachKind.Precision, Part(AirportPartKind.Tower, 30)), long.MinValue);
            Assert.AreEqual(ApproachCategory.Visual, declaredOnly.End(0, 0).Category, "declared, but nothing installed yet");
            Assert.IsNotEmpty(declaredOnly.End(0, 0).Missing);

            AtcStatus uncontrolled = AtcStatus.Of(Plain(ApproachKind.NonPrecision, Part(AirportPartKind.MetStation), Part(AirportPartKind.RnavProcedure)), long.MinValue);
            Assert.AreEqual(ApproachCategory.Visual, uncontrolled.End(0, 0).Category, "no air traffic service for it");

            AtcStatus rnav = AtcStatus.Of(Plain(ApproachKind.Precision, Part(AirportPartKind.Tower, 30), Part(AirportPartKind.MetStation), Part(AirportPartKind.RnavProcedure)),
                long.MinValue);
            Assert.AreEqual(ApproachCategory.NonPrecision, rnav.End(0, 0).Category, "an RNAV procedure only: non-precision");
            Assert.AreEqual(ApproachCategory.Visual, rnav.End(0, 1).Category, "the procedure serves end A only");
            StringAssert.Contains("ILS", rnav.End(0, 0).Missing);

            AtcStatus gbas = AtcStatus.Of(Plain(ApproachKind.Precision, Part(AirportPartKind.Tower, 30), Part(AirportPartKind.MetStation), Part(AirportPartKind.Gbas)),
                long.MinValue);
            Assert.AreEqual(ApproachCategory.CatI, gbas.End(0, 0).Category, "one GBAS station serves every end");
            Assert.AreEqual(ApproachCategory.CatI, gbas.End(0, 1).Category);

            AtcStatus nonPrecisionDeclared = AtcStatus.Of(Plain(ApproachKind.NonPrecision, Part(AirportPartKind.Tower, 30), Part(AirportPartKind.MetStation),
                Part(AirportPartKind.Ils)), long.MinValue);
            Assert.AreEqual(ApproachCategory.NonPrecision, nonPrecisionDeclared.End(0, 0).Category, "the declared kind caps what the kit gives");
        }

        [Test]
        public void ThePresetsKitsGiveCatIToCatIII()
        {
            Assert.AreEqual(ApproachCategory.Visual, Preset("ga-airfield").Atc.End(0, 0).Category);
            AtcStatus regional = Preset("regional").Atc;
            Assert.AreEqual(ApproachCategory.NonPrecision, regional.End(0, 0).Category);
            Assert.AreEqual(ApproachCategory.NonPrecision, regional.End(0, 1).Category);
            Assert.AreEqual(1, regional.End(0, 0).LightsGrade);

            AtcStatus lowCost = Preset("low-cost").Atc;
            Assert.AreEqual(ApproachCategory.CatI, lowCost.End(0, 0).Category);
            Assert.AreEqual(ApproachCategory.NonPrecision, lowCost.End(0, 1).Category, "the RNAV end of a one-ILS airport");
            Assert.AreEqual(AerodromeRules.Current.Atc.CatIRvrM, lowCost.End(0, 0).VisibilityM, 1e-9, "full CAT I lights");

            AtcStatus international = Preset("international").Atc;
            Assert.AreEqual(ApproachCategory.CatII, international.End(0, 0).Category);
            Assert.AreEqual(ApproachCategory.CatII, international.End(0, 1).Category);
            Assert.IsFalse(international.GroundRadar);

            AtcStatus hub = Preset("hub-starter").Atc;
            Assert.AreEqual(ApproachCategory.CatIII, hub.End(0, 0).Category);
            Assert.AreEqual(ApproachCategory.CatIII, hub.End(0, 1).Category);
            Assert.IsTrue(hub.Radar && hub.Adsb && hub.GroundRadar && hub.Night);
            Assert.AreEqual(AerodromeRules.Current.Atc.CloseGapS, hub.BaseGapS, 1e-9);
        }

        [Test]
        public void TheKitsPartsAreBoughtAndBuiltLikeAnyOther()
        {
            Airport hub = Preset("hub-starter");
            foreach (AirportPart p in hub.Plan.Parts.Where(p => AtcParts.Is(p.Kind)))
            {
                Assert.Greater(AirportPartCatalog.PriceCents(p), 0, p.Kind.ToString());
                Assert.Greater(AirportPartCatalog.BuildDays(p), 0, p.Kind.ToString());
                Assert.IsNotEmpty(AirportPartCatalog.DefaultAsset(p.Kind, p), p.Kind.ToString());
            }

            Assert.AreEqual(2, hub.Plan.Count(AirportPartKind.Ils));
            Assert.AreEqual(1, hub.Plan.Count(AirportPartKind.GroundRadar));
            Assert.AreEqual(1, hub.Plan.Count(AirportPartKind.SurveillanceRadar));
            Assert.Greater(hub.Layout.Pieces.Count(p => p.Kind == AirportPieceKind.Navaid), 2, "localisers, glide paths and lights drawn");
            // A converted old airport gets the kit it flew by.
            var rw = new AirportRunway(0f, 0f, 90f, 2500, 45f, 0f, 0f);
            var old = new Airport { TypeId = "airport.international", Runway = rw, Side = 1 };
            AirportPlan plan = AirportPresets.FromLegacy(old.Layout);
            Assert.AreEqual(1, plan.Count(AirportPartKind.Ils));
            Assert.IsTrue(plan.Parts.Where(p => AtcParts.Is(p.Kind)).All(p => p.CostCents == 0), "converted parts are free");
            var converted = new Airport { TypeId = old.TypeId, Runway = rw, Side = 1, Plan = plan };
            Assert.AreEqual(ApproachCategory.CatI, converted.Atc.End(0, 0).Category);
        }

        [Test]
        public void BelowTheMinimaArrivalsHoldAndBelowTakeOffDeparturesWait()
        {
            AtcStatus cat2 = Preset("international").Atc;
            AtcRules r = AerodromeRules.Current.Atc;
            Assert.AreEqual(RunwayWeather.Open, cat2.Weather(0, 0, new AtcWeather(400, 100), false));
            Assert.AreEqual(RunwayWeather.BelowLanding, cat2.Weather(0, 0, new AtcWeather(250, 100), false), "CAT II needs 300 m");
            Assert.AreEqual(RunwayWeather.BelowLanding, cat2.Weather(0, 0, new AtcWeather(5000, 20), false), "under the decision height");
            Assert.AreEqual(RunwayWeather.BelowTakeOff, cat2.Weather(0, 0, new AtcWeather(r.TakeOffLvpRvrM - 1, 100), false));

            AtcStatus regional = Preset("regional").Atc;
            Assert.AreEqual(RunwayWeather.Open, regional.Weather(0, 0, new AtcWeather(1200, 300), false), "non-precision with simple lights needs 1 000 m");
            Assert.AreEqual(RunwayWeather.BelowLanding, regional.Weather(0, 1, new AtcWeather(1200, 300), false), "and 1 500 m at the unlit end");
            Assert.AreEqual(RunwayWeather.BelowLanding, regional.Weather(0, 0, new AtcWeather(5000, 100), false), "under its 120 m");
            Assert.AreEqual(RunwayWeather.BelowTakeOff, regional.Weather(0, 0, new AtcWeather(300, 300), false));

            AtcStatus dark = AtcStatus.Of(Plain(ApproachKind.Visual, Part(AirportPartKind.Windsock), Part(AirportPartKind.Tower, 30)), long.MinValue);
            Assert.AreEqual(RunwayWeather.Night, dark.Weather(0, 0, AtcWeather.Fine, true));
            Assert.AreEqual(RunwayWeather.Open, dark.Weather(0, 0, AtcWeather.Fine, false));
            AtcStatus lit = AtcStatus.Of(Plain(ApproachKind.Visual, Part(AirportPartKind.Windsock, 1), Part(AirportPartKind.Tower, 30)), long.MinValue);
            Assert.AreEqual(RunwayWeather.BelowLanding, lit.Weather(0, 0, AtcWeather.Fine, true), "a visual end needs PAPI at night");
            AtcStatus papi = AtcStatus.Of(Plain(ApproachKind.Visual, Part(AirportPartKind.Windsock, 1), Part(AirportPartKind.Tower, 30), Part(AirportPartKind.Papi)),
                long.MinValue);
            Assert.AreEqual(RunwayWeather.Open, papi.Weather(0, 0, AtcWeather.Fine, true));
        }

        [Test]
        public void TheGapBetweenArrivalsFollowsTheSurveillanceAndTheWeather()
        {
            AtcRules r = AerodromeRules.Current.Atc;
            AtcStatus none = AtcStatus.Of(Plain(ApproachKind.Visual, Part(AirportPartKind.Tower, 30)), long.MinValue);
            Assert.AreEqual(r.ProceduralGapS, none.GapS(0, 0, AtcWeather.Fine), 1e-9);
            AtcStatus adsb = AtcStatus.Of(Plain(ApproachKind.Visual, Part(AirportPartKind.Tower, 30), Part(AirportPartKind.AdsbMlat)), long.MinValue);
            Assert.AreEqual(r.SurveillanceGapS, adsb.GapS(0, 0, AtcWeather.Fine), 1e-9);

            AtcStatus hub = Preset("hub-starter").Atc;
            Assert.AreEqual(r.CloseGapS, hub.GapS(0, 0, AtcWeather.Fine), 1e-9);
            Assert.AreEqual(r.CloseGapS * (1 + r.InstrumentGapShare), hub.GapS(0, 0, new AtcWeather(3000, 2000)), 1e-9, "a share more in cloud");
            Assert.AreEqual(r.LowVisibilityIlsGapS, hub.GapS(0, 0, new AtcWeather(300, 100)), 1e-9, "the ILS's critical areas kept clear below CAT I");

            AtcStatus international = Preset("international").Atc;
            Assert.AreEqual(r.LowVisibilityIlsGapS + r.NoGroundRadarFogGapS, international.GapS(0, 0, new AtcWeather(300, 100)), 1e-9, "and more without a ground radar");
        }

        [Test]
        public void TheMapsWeatherGivesVisibilityAndCeiling()
        {
            var clear = new WeatherState { Visibility = 30_000, CloudCover = 0.2f, Temperature = 15, Humidity = 0.6f };
            Assert.IsTrue(double.IsPositiveInfinity(AtcWeather.From(clear).CeilingM));
            var overcast = new WeatherState { Visibility = 8_000, CloudCover = 0.9f, Temperature = 10, Humidity = 0.9f };
            AtcWeather low = AtcWeather.From(overcast);
            Assert.That(low.CeilingM, Is.InRange(150.0, 250.0), "about 1.5 °C spread: a ceiling near 190 m");
            var fog = new WeatherState { Visibility = 200, CloudCover = 1f, Temperature = 5, Humidity = 1f };
            Assert.AreEqual(200, AtcWeather.From(fog).VisibilityM, 1e-6);
            Assert.AreEqual(20, AtcWeather.From(fog).CeilingM, 1e-6);
            Assert.AreEqual(10, AtcWeather.DewPoint(10, 1), 1e-6);
        }

        [Test]
        public void CapacityIsCappedByTheTierAndItsStaff()
        {
            Airport regional = Preset("regional");
            AirportCapacity full = AirportReview.Capacity(regional.Layout, long.MinValue, null, null, atcStaffing: 1);
            AirportCapacity empty = AirportReview.Capacity(regional.Layout, long.MinValue, null, null, atcStaffing: 0);
            Assert.Greater(full.RunwayMovementsPerHour, empty.RunwayMovementsPerHour);
            Assert.AreEqual(AerodromeRules.Current.Atc.AfisMovements, empty.RunwayMovementsPerHour, "an unstaffed tower: the AFIS rate");
        }

        // ---------------------------------------------------------------- siting (AC9, AX5, AX8, AC5)

        [Test]
        public void TheChecksWarnOfPoorSitingButNeverRefuse()
        {
            AirportPlan plan = Plain(ApproachKind.Precision, Part(AirportPartKind.Windsock));
            var a = new Airport { TypeId = "airport.regional", Runway = Runway(2000), Side = 1, Plan = plan };
            var found = new List<AirportFinding>();
            AtcSiting.Check(a.Layout, AerodromeRules.Current, found);
            Assert.That(found.Select(f => f.Message), Has.Member("No control tower: few flights an hour."));
            Assert.That(found.Any(f => f.Level == FindingLevel.Refuse), Is.False);

            var tooLow = new AirportPart { Kind = AirportPartKind.Tower, Value = 6 };
            tooLow.Points.Add((0f, 3000f));
            plan.Add(tooLow);
            found.Clear();
            AtcSiting.Check(a.Layout, AerodromeRules.Current, found);
            Assert.That(found.Select(f => f.Message), Has.Member("The tower is too low to see the far end of the runway."));
            Assert.That(found.Any(f => f.Level == FindingLevel.Refuse), Is.False);
        }

        [Test]
        public void ABuildingInTheTowersViewHidesStandsAndSlowsTheirTurns()
        {
            Airport regional = Preset("regional");
            AirportPart eye = AtcSiting.ViewPoint(regional.Plan);
            Assert.NotNull(eye);
            AtcSurvey clear = AtcSiting.Survey(regional.Layout, new AtcObstacleList());
            Assert.IsEmpty(clear.HiddenStands);
            AirportPart stand = regional.Plan.Stands().First();
            var city = new AtcObstacleList();
            city.All.Add(new AtcObstacle((eye.At.x + stand.At.x) * 0.5f, (eye.At.z + stand.At.z) * 0.5f, 300f, 4f));
            AtcSurvey blocked = AtcSiting.Survey(regional.Layout, city);
            Assert.That(blocked.HiddenStands, Has.Member(stand.Id));
            Assert.IsFalse(blocked.SameEffect(clear));
            Assert.That(blocked.Findings.Select(f => f.Message), Has.Member("The tower cannot see this stand: its turns are slower."));
        }

        [Test]
        public void ABuildingUnderTheApproachRaisesTheMinima()
        {
            Airport regional = Preset("regional");
            AirportRunway rw = regional.Runway;
            rw.ToWorld(-rw.LengthM * 0.5f - 2000f, 0f, out float x, out float z);
            var city = new AtcObstacleList();
            city.All.Add(new AtcObstacle(x, z, 120f, 15f));
            AtcSurvey clear = AtcSiting.Survey(regional.Layout, new AtcObstacleList());
            AtcSurvey raised = AtcSiting.Survey(regional.Layout, city);
            int runway = regional.Plan.First(AirportPartKind.Runway).Id;
            Assert.Greater(raised.RaiseOf(runway, 0), clear.RaiseOf(runway, 0) + 50);
            Assert.AreEqual(clear.RaiseOf(runway, 1), raised.RaiseOf(runway, 1), 1e-9, "the other end's approach is clear");
            double dhClear = AtcStatus.Of(regional.Plan, long.MinValue, clear).End(0, 0).DecisionHeightM;
            double dhRaised = AtcStatus.Of(regional.Plan, long.MinValue, raised).End(0, 0).DecisionHeightM;
            Assert.Greater(dhRaised, dhClear);
            Assert.LessOrEqual(dhRaised, AerodromeRules.Current.Atc.VisualCeilingM);
        }

        [Test]
        public void WindTurbinesClutterTheRadarUntilTheMitigationIsBought()
        {
            Airport international = Preset("international");
            AirportPart radar = international.Plan.First(AirportPartKind.SurveillanceRadar);
            var city = new AtcObstacleList();
            city.All.Add(new AtcObstacle(radar.At.x + 8000f, radar.At.z, 150f, 60f, AtcObstacleKind.WindTurbine));
            AtcSurvey survey = AtcSiting.Survey(international.Layout, city);
            Assert.IsTrue(survey.TurbinesNearRadar);
            Assert.That(survey.Findings.Select(f => f.Message), Has.Member("Wind turbines clutter the radar: buy the mitigation."));
            AtcRules r = AerodromeRules.Current.Atc;
            AtcStatus cluttered = AtcStatus.Of(international.Plan, long.MinValue, survey);
            Assert.IsTrue(cluttered.RadarCluttered);
            Assert.AreEqual(r.SurveillanceGapS, cluttered.BaseGapS, 1e-9, "ADS-B alone");

            long price = AirportPartCatalog.PriceCents(radar);
            radar.Set(AtcParts.Mitigated, true);
            Assert.AreEqual(price + r.RadarMitigationCents, AirportPartCatalog.PriceCents(radar));
            AtcStatus mitigated = AtcStatus.Of(international.Plan, long.MinValue, survey);
            Assert.IsFalse(mitigated.RadarCluttered);
            Assert.AreEqual(r.CloseGapS, mitigated.BaseGapS, 1e-9);
        }

        // ---------------------------------------------------------------- airspace (AX3) and corridors (AX4)

        [Test]
        public void RestrictedAreasAreDrawnSavedAndCheckedAgainst()
        {
            var set = new RestrictedAreaSet();
            Assert.AreEqual(0, set.Add(new RestrictedArea { RadiusM = 20f, CeilingM = 500f }, out string small));
            Assert.IsNotNull(small);
            Assert.AreEqual(0, set.Add(new RestrictedArea { RadiusM = 1000f, FloorM = 500f, CeilingM = 400f }, out string upside));
            Assert.IsNotNull(upside);
            int base1 = set.Add(new RestrictedArea { Kind = RestrictedAreaKind.Prohibited, X = -6000f, Z = 0f, RadiusM = 1500f, CeilingM = 2000f, Name = "Palace" }, out _);
            int danger = set.Add(new RestrictedArea { Kind = RestrictedAreaKind.Danger, X = 6000f, Z = 0f, RadiusM = 1500f, CeilingM = 2000f }, out _);
            Assert.AreEqual(1, base1);
            Assert.AreEqual(2, danger);
            Assert.AreEqual(base1, set.At(-6000f, 500f).Number);
            Assert.IsNull(set.At(0f, 0f));

            byte[] bytes;
            using (var stream = new MemoryStream())
            {
                using (var w = new BinaryWriter(stream)) set.Write(w);
                bytes = stream.ToArray();
            }

            var back = new RestrictedAreaSet();
            using (var r = new BinaryReader(new MemoryStream(bytes))) back.Read(r, RestrictedAreaSet.SaveVersion);
            Assert.AreEqual(2, back.Count);
            Assert.AreEqual("Palace", back.Find(base1).Name);
            Assert.AreEqual(RestrictedAreaKind.Danger, back.Find(danger).Kind);
            Assert.AreEqual(3, back.Add(new RestrictedArea { RadiusM = 500f, CeilingM = 300f }, out _), "numbers are never reused");
            Assert.IsTrue(back.Remove(3));

            var site = new AtcAirspace.Site(1, Runway(2000));
            var found = new List<AirportFinding>();
            AtcAirspace.Check(site, null, set, found);
            Assert.AreEqual(1, found.Count, "the prohibited area on the west approach warns; the danger area does not");
            Assert.AreEqual(FindingLevel.Warn, found[0].Level);
            StringAssert.Contains("Palace", found[0].English);

            List<AirspaceShape> overlay = AtcAirspace.Overlay(new[] { site }, null, set);
            Assert.AreEqual(1 + 2, overlay.Count(s => s.Kind == AirspaceShapeKind.ControlZone), "the zone and two finals' stubs");
            Assert.AreEqual(2, overlay.Count(s => s.Kind == AirspaceShapeKind.Restricted));
        }

        [Test]
        public void AirportsCloseTogetherWarnAndCrossingFinalsRefuse()
        {
            var a = new AtcAirspace.Site(1, Runway(2000));
            var near = new AtcAirspace.Site(2, Runway(2000, 90f, 0f, 6000f));
            var crossing = new AtcAirspace.Site(3, Runway(2000, 0f, -4000f, -3000f));
            var far = new AtcAirspace.Site(4, Runway(2000, 90f, 0f, 40_000f));
            var found = new List<AirportFinding>();
            AtcAirspace.Check(a, new[] { a, far }, null, found);
            Assert.IsEmpty(found);
            AtcAirspace.Check(a, new[] { near }, null, found);
            Assert.That(found.Select(f => f.Message), Has.Member("Another airport is close: their control zones overlap."));
            Assert.That(found.Any(f => f.Level == FindingLevel.Refuse), Is.False, "parallel runways 6 km apart: their finals never cross");
            found.Clear();
            AtcAirspace.Check(a, new[] { crossing }, null, found);
            Assert.That(found.Any(f => f.Level == FindingLevel.Refuse), Is.True, "its northern final crosses the other's western one low down");
        }

        [Test]
        public void HelicoptersGoRoundARestrictedAreaOrAreRefused()
        {
            var west = new HeliPad { Id = 1, X = 200, Z = 2_000, Passengers = true };
            var east = new HeliPad { Id = 2, X = 3_800, Z = 2_000, Passengers = true };
            var open = new HeliAirspace(0, 0, 4_000, 4_000);
            open.Finish(1.0f);
            Assert.IsTrue(HeliCorridors.Plan(open, west, east, new HelicopterRules()).Ok);

            var small = new HeliAirspace(0, 0, 4_000, 4_000);
            small.AddRestricted(2_000, 2_000, 300);
            small.Finish(1.0f);
            HeliRoute round = HeliCorridors.Plan(small, west, east, new HelicopterRules());
            Assert.IsTrue(round.Ok);
            Assert.Greater(round.Points.Count, 2, "it bends round the area");

            var wide = new HeliAirspace(0, 0, 4_000, 4_000);
            wide.AddRestricted(2_000, 2_000, 1_500);
            wide.Finish(1.0f);
            HeliRoute refused = HeliCorridors.Plan(wide, west, east, new HelicopterRules { MaxDetour = 1.05f });
            Assert.IsFalse(refused.Ok);
            StringAssert.Contains("restricted area", refused.Refusal);
            Assert.AreEqual(HeliOverflight.Refuse, new HelicopterRules().NoCorridor, "AX4: without a corridor they do not fly over the dense town");
        }

        // ---------------------------------------------------------------- the flights (AX1)

        sealed class FixedGate : IRunwayGate
        {
            public RunwayWeather Now = RunwayWeather.Open;
            public double Gap = FlightPlans.ArrivalSpacingS;
            public RunwayWeather Weather(long airfieldId, int runway, bool fromA) => Now;
            public double ArrivalGapS(long airfieldId, int runway, bool fromA) => Gap;
        }

        static readonly FlightBounds Bounds = new FlightBounds(-2000, -2000, 2000, 2000);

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

        static void Run(AirTraffic t, Airfield[] fields, AircraftType[] types, double seconds)
        {
            for (double s = 0; s < seconds; s += 1) t.Step(1, fields, types, Bounds);
        }

        [Test]
        public void BelowTheMinimaPlanesHoldThenDivert()
        {
            var fields = new[] { Field() };
            var types = new[] { new AircraftType { Key = 1, FullId = "test/jet" } };
            var gate = new FixedGate { Now = RunwayWeather.BelowLanding };
            var traffic = new AirTraffic { Seed = 3, RunwayGate = gate, DivertAfterS = 900 };
            Run(traffic, fields, types, 2 * 3600);
            Assert.AreEqual(0, traffic.Landings, "nobody lands below the minima");
            Assert.Greater(traffic.Diversions, 0, "the stacked planes went elsewhere");
            Assert.That(traffic.Aircraft.All(a => a.Phase == FlightPhase.Stack || a.Phase == FlightPhase.Diverting), Is.True);

            gate.Now = RunwayWeather.Open;
            Run(traffic, fields, types, 3600);
            Assert.Greater(traffic.Landings, 0, "the weather lifted");
        }

        [Test]
        public void BelowTheTakeOffMinimaAndAtNightDeparturesWait()
        {
            var fields = new[] { Field() };
            var types = new[] { new AircraftType { Key = 1, FullId = "test/jet" } };
            var gate = new FixedGate();
            var traffic = new AirTraffic { Seed = 3, RunwayGate = gate };
            Run(traffic, fields, types, 3 * 3600);
            Assert.Greater(traffic.Landings, 0);
            long takeOffs = traffic.TakeOffs;
            gate.Now = RunwayWeather.BelowTakeOff;
            Run(traffic, fields, types, 2 * 3600);
            Assert.AreEqual(takeOffs, traffic.TakeOffs, "no departures in thick fog");
            gate.Now = RunwayWeather.Night;
            long landings = traffic.Landings;
            Run(traffic, fields, types, 2 * 3600);
            Assert.AreEqual(takeOffs, traffic.TakeOffs);
            Assert.AreEqual(landings, traffic.Landings, "no flights at night");
            gate.Now = RunwayWeather.Open;
            Run(traffic, fields, types, 2 * 3600);
            Assert.Greater(traffic.TakeOffs, takeOffs);
        }

        [Test]
        public void TheGateSpacesArrivalsByItsGap()
        {
            var fields = new[] { Field() };
            var types = new[] { new AircraftType { Key = 1, FullId = "test/jet" } };
            var traffic = new AirTraffic { Seed = 5, RunwayGate = new FixedGate { Gap = 400 } };
            long landings = 0;
            double last = double.NegativeInfinity, closest = double.PositiveInfinity;
            for (double s = 0; s < 4 * 3600; s += 1)
            {
                traffic.Step(1, fields, types, Bounds);
                if (traffic.Landings != landings)
                {
                    landings = traffic.Landings;
                    closest = Math.Min(closest, traffic.Clock - last);
                    last = traffic.Clock;
                }
            }

            Assert.Greater(landings, 2);
            Assert.That(closest, Is.GreaterThan(390), "the gate's 400 s, not the old 120 s");
        }

        [Test]
        public void AnOldAirportFliesAsBefore()
        {
            var gate = new AtcGate();
            IRunwayGate g = gate;
            Assert.AreEqual(RunwayWeather.Open, g.Weather(9, 0, true));
            Assert.AreEqual(FlightPlans.ArrivalSpacingS, g.ArrivalGapS(9, 0, true), 1e-9);
            gate.Set(9, Preset("international").Atc);
            gate.Weather = new AtcWeather(250, 100);
            Assert.AreEqual(RunwayWeather.BelowLanding, g.Weather(9, 0, true));
            gate.Set(9, null);
            Assert.AreEqual(RunwayWeather.Open, g.Weather(9, 0, true));
        }

        // ---------------------------------------------------------------- payment (AC6)

        [Test]
        public void TheCityPaysTheStateServicePerLandingUnlessItRunsAContractTower()
        {
            Airport regional = Preset("regional");
            Assert.AreEqual(AerodromeRules.Current.Atc.AnspFeeCentsPerLanding, AirportCharges.BookAtc(regional, null, AirportCharges.OneFlight));
            regional.Plan.ContractTower = true;
            Assert.AreEqual(0, AirportCharges.BookAtc(regional, null, AirportCharges.OneFlight), "the city pays the tower's posts instead");
            regional.Plan.ContractTower = false;
            regional.Plan.Ownership = AirportOwnership.Concession;
            Assert.AreEqual(0, AirportCharges.BookAtc(regional, null, AirportCharges.OneFlight), "the operator pays");
            Assert.AreEqual(0, AirportCharges.BookAtc(Preset("ga-airfield"), null, AirportCharges.OneFlight), "a windsock field has no air traffic service");
        }
    }
}
