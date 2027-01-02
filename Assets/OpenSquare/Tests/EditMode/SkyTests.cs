using System;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Sky;

namespace OpenSquare.Tests
{
    public class SkyTests
    {
        // #2136: fog thins as the camera rises.
        static float FogAt(float visibility, float height) => FogHeight.Density(3.912f / visibility, height);

        [TestCase(50f)]
        [TestCase(180f)]
        [TestCase(900f)]
        public void FogIsFullAtStreetLevel(float visibility)
        {
            float full = 3.912f / visibility;
            Assert.AreEqual(full, FogAt(visibility, -3f), "under the ground");
            Assert.AreEqual(full, FogAt(visibility, 0f));
            Assert.That(FogAt(visibility, 1.7f), Is.InRange(full * 0.97f, full));
            if (visibility >= 180f) Assert.That(FogAt(visibility, 5f), Is.InRange(full * 0.98f, full));
        }

        [TestCase(50f)]
        [TestCase(180f)]
        [TestCase(30000f)]
        public void FogOnlyThinsWithHeightAndNeverJumps(float visibility)
        {
            float last = FogAt(visibility, 0f);
            for (float h = 0.5f; h <= 5000f; h += 0.5f)
            {
                float now = FogAt(visibility, h);
                Assert.LessOrEqual(now, last, $"at {h} m");
                Assert.Less(last - now, last * 0.05f, $"a jump at {h} m");
                last = now;
            }
        }

        [TestCase(50f)]
        [TestCase(180f)]
        public void ATownShowsThroughFogFrom1400MetresUp(float visibility)
        {
            // Straight down: more than half of the town's colour comes through.
            Assert.Greater(Math.Exp(-FogAt(visibility, 1400f) * 1400), 0.5);
            // Looking down at 45 degrees.
            Assert.Greater(Math.Exp(-FogAt(visibility, 1400f) * 1400 * Math.Sqrt(2)), 0.35);
            // And the fog is still there.
            Assert.Less(Math.Exp(-FogAt(visibility, 1400f) * 1400), 0.6);
        }

        [Test]
        public void ClearAirHardlyChangesWithHeight()
        {
            Assert.Greater(FogAt(30000f, 1400f), 0.95f * 3.912f / 30000f);
        }

        [Test]
        public void TheGroundPassTheBuildCheckCountsHasFog()
        {
            // Editor/FogShaderCheck looks at this pass by name; renamed, it would check nothing.
            string shader = FirstLaunchPrivacyTests.ProjectFile("Assets", "OpenSquare", "Resources", "Shaders", "Terrain.shader");
            string[] passes = shader.Split(new[] { "Name \"" }, StringSplitOptions.None);
            string lit = passes.Single(p => p.StartsWith("ForwardLit\"", StringComparison.Ordinal));
            StringAssert.Contains("#pragma multi_compile_fog", lit);
        }

        [Test]
        public void ThePlayerBuildKeepsTheFogTheSkyUses()
        {
            // No scene has fog on (SkyPresenter turns it on from code), so automatic stripping leaves it out of a build (#2136).
            string settings = FirstLaunchPrivacyTests.ProjectFile("ProjectSettings", "GraphicsSettings.asset").Replace("\r", "");
            StringAssert.Contains("\n  m_FogStripping: 1\n", settings, "fog stripping must be Custom");
            StringAssert.Contains("\n  m_FogKeepExp: 1\n", settings, "exponential fog must be kept");
        }

        const double LisbonLat = 38.7223, LisbonLon = -9.1393;

        static long Utc(int y, int mo, int d, int h = 0, int mi = 0) => GameCalendar.ToMilliseconds(y, mo, d, h, mi);

        static MapTimeZone Lisbon => TimeZones.ForPlace(LisbonLat, LisbonLon);

        [Test]
        public void SunIsHighestAtTheSolsticeNoonOverLisbon()
        {
            double best = -90;
            for (int minute = 0; minute < 24 * 60; minute++)
            {
                best = Math.Max(best, Astronomy.Sun(Utc(2026, 6, 21) + minute * 60_000L, LisbonLat, LisbonLon).ElevationDegrees);
            }

            // 90 - latitude + 23.44 (the tilt of the earth's axis).
            Assert.That(best, Is.EqualTo(90 - LisbonLat + 23.44).Within(0.1));
        }

        [Test]
        public void SunIsInTheSouthAtNoonAndRisesInTheEast()
        {
            SkyPosition noon = Astronomy.Sun(Utc(2026, 3, 20, 12, 40), LisbonLat, LisbonLon);
            Assert.That(noon.AzimuthDegrees, Is.EqualTo(180).Within(5));
            Assert.That(noon.DirZ, Is.LessThan(0), "south is -Z");

            SkyPosition morning = Astronomy.Sun(Utc(2026, 3, 20, 7, 0), LisbonLat, LisbonLon);
            Assert.That(morning.AzimuthDegrees, Is.EqualTo(90).Within(15));
            Assert.That(morning.DirX, Is.GreaterThan(0), "east is +X");
        }

        [Test]
        public void EquinoxDeclinationIsZero()
        {
            // March equinox 2026: 20 March, 14:46 UTC.
            Assert.That(Astronomy.SunDeclination(Utc(2026, 3, 20, 14, 46)), Is.EqualTo(0).Within(0.05));
            Assert.That(Astronomy.SunDeclination(Utc(2026, 6, 21, 8, 24)), Is.EqualTo(23.44).Within(0.05));
        }

        [TestCase(2026, 6, 21, 6, 12, 21, 5)]
        [TestCase(2026, 12, 21, 7, 51, 17, 18)]
        [TestCase(2026, 3, 20, 6, 40, 18, 49)]
        public void SunriseAndSunsetMatchLisbonClocks(int y, int mo, int d, int riseH, int riseM, int setH, int setM)
        {
            MapTimeZone zone = Lisbon;
            long localMidnight = GameCalendar.ToMilliseconds(y, mo, d);
            long fromUtc = TimeZones.ToUtc(zone, localMidnight);
            long rise = TimeZones.ToLocal(zone, Astronomy.NextSunCrossing(fromUtc, LisbonLat, LisbonLon, rising: true).Value);
            long set = TimeZones.ToLocal(zone, Astronomy.NextSunCrossing(fromUtc, LisbonLat, LisbonLon, rising: false).Value);

            Assert.That((rise - GameCalendar.ToMilliseconds(y, mo, d, riseH, riseM)) / 60_000.0, Is.EqualTo(0).Within(3), "sunrise minutes off");
            Assert.That((set - GameCalendar.ToMilliseconds(y, mo, d, setH, setM)) / 60_000.0, Is.EqualTo(0).Within(3), "sunset minutes off");
        }

        [Test]
        public void MoonPhasesMatchTheEclipsesOf2026()
        {
            // Total lunar eclipse at full moon, 3 March 2026 11:38 UTC.
            MoonState full = Astronomy.Moon(Utc(2026, 3, 3, 11, 38), LisbonLat, LisbonLon);
            Assert.That(full.Illumination, Is.GreaterThan(0.995));

            // Annular solar eclipse at new moon, 17 February 2026 12:01 UTC.
            MoonState fresh = Astronomy.Moon(Utc(2026, 2, 17, 12, 1), LisbonLat, LisbonLon);
            Assert.That(fresh.Illumination, Is.LessThan(0.005));

            MoonState waxing = Astronomy.Moon(Utc(2026, 2, 24), LisbonLat, LisbonLon);
            Assert.That(waxing.Waxing, Is.True);
            Assert.That(waxing.Illumination, Is.InRange(0.3, 0.7));
            Assert.That(waxing.AgeDays, Is.InRange(6.0, 8.0));
        }

        [Test]
        public void MoonRisesAndSetsLikeTheSun()
        {
            // Over a day the full moon is up at midnight and down at noon.
            MoonState midnight = Astronomy.Moon(Utc(2026, 3, 3, 23, 30), LisbonLat, LisbonLon);
            MoonState noon = Astronomy.Moon(Utc(2026, 3, 3, 12, 30), LisbonLat, LisbonLon);
            Assert.That(midnight.Position.ElevationDegrees, Is.GreaterThan(30));
            Assert.That(noon.Position.ElevationDegrees, Is.LessThan(-30));
        }

        [Test]
        public void PortugalChangesItsClocksOnTheLastSundays()
        {
            MapTimeZone zone = Lisbon;
            Assert.That(zone.StandardOffsetMinutes, Is.EqualTo(0));
            Assert.That(TimeZones.OffsetMinutes(zone, Utc(2026, 1, 15, 12)), Is.EqualTo(0));
            Assert.That(TimeZones.OffsetMinutes(zone, Utc(2026, 7, 15, 12)), Is.EqualTo(60));
            Assert.That(TimeZones.IsSummerTime(zone, Utc(2026, 3, 29, 0, 59)), Is.False);
            Assert.That(TimeZones.IsSummerTime(zone, Utc(2026, 3, 29, 2, 0)), Is.True);
            Assert.That(TimeZones.IsSummerTime(zone, Utc(2026, 10, 25, 1, 59)), Is.True);
            Assert.That(TimeZones.IsSummerTime(zone, Utc(2026, 10, 25, 2, 0)), Is.False);

            Assert.That(TimeZones.ForPlace(37.74, -25.68).StandardOffsetMinutes, Is.EqualTo(-60), "Azores");
            Assert.That(TimeZones.ForPlace(40.42, -3.70).StandardOffsetMinutes, Is.EqualTo(60), "Madrid");
            Assert.That(TimeZones.ForPlace(35.68, 139.69).StandardOffsetMinutes, Is.EqualTo(540), "Tokyo");
        }

        [Test]
        public void MapsPickTheirNearestStation()
        {
            Assert.That(ClimateCatalog.ForPlace(LisbonLat, LisbonLon).Name, Is.EqualTo("Lisboa"));
            Assert.That(ClimateCatalog.ForPlace(38.80, -9.38).Name, Is.EqualTo("Lisboa"), "Sintra");
            Assert.That(ClimateCatalog.ForPlace(41.16, -8.62).Name, Is.EqualTo("Porto"));
            Assert.That(ClimateCatalog.ForPlace(double.NaN, double.NaN).Name, Is.EqualTo("Lisboa"), "invented maps");

            Climate london = ClimateCatalog.ForPlace(51.5, -0.1);
            Assert.That(london.Name, Is.EqualTo("51.5° N, 0.1° W"));
            Assert.That(london.MeanTemperature[6], Is.GreaterThan(london.MeanTemperature[0]));
            Climate sydney = ClimateCatalog.ForPlace(-33.9, 151.2);
            Assert.That(sydney.Southern, Is.True);
        }

        [Test]
        public void DailyNormalsBlendBetweenMonths()
        {
            Climate lisbon = ClimateCatalog.Lisbon;
            // Mid-January is January's normal; 1 February is halfway to February's.
            Assert.That(Climate.Daily(lisbon.MeanTemperature, 15), Is.EqualTo(11.6f).Within(0.05f));
            Assert.That(Climate.Daily(lisbon.MeanTemperature, 31), Is.EqualTo((11.6f + 12.6f) / 2f).Within(0.1f));
            Assert.That(Climate.Daily(lisbon.MeanTemperature, 364), Is.InRange(11.6f, 12.8f));
        }

        static WeatherState[] Run(Climate climate, uint seed, long startMs, int hours, ClimateSettings? settings = null)
        {
            ClimateSettings s = settings ?? ClimateSettings.Default;
            var result = new WeatherState[hours];
            WeatherState state = WeatherModel.Start(climate, seed, startMs, s);
            long first = WeatherModel.HourNumber(startMs);
            for (int i = 0; i < hours; i++)
            {
                WeatherModel.AdvanceTo(ref state, climate, seed, first + i, s);
                result[i] = state;
            }

            return result;
        }

        [Test]
        public void WeatherIsTheSameForTheSameSeed()
        {
            Climate lisbon = ClimateCatalog.Lisbon;
            WeatherState[] a = Run(lisbon, 42, Utc(2026, 1, 1), 24 * 60);
            WeatherState[] b = Run(lisbon, 42, Utc(2026, 1, 1), 24 * 60);
            WeatherState[] c = Run(lisbon, 43, Utc(2026, 1, 1), 24 * 60);
            bool differs = false;
            for (int i = 0; i < a.Length; i++)
            {
                Assert.That(a[i].Temperature, Is.EqualTo(b[i].Temperature));
                Assert.That(a[i].PrecipitationRate, Is.EqualTo(b[i].PrecipitationRate));
                Assert.That(a[i].Condition, Is.EqualTo(b[i].Condition));
                differs |= a[i].Temperature != c[i].Temperature;
            }

            Assert.That(differs, Is.True, "another seed gives other weather");
        }

        [Test]
        public void StartingMidYearPicksUpAtThatHour()
        {
            // A game loaded on 10 March is not required to match one that ran
            // from January, but the start must be a plausible continuation:
            // same climate, same day plan stream.
            Climate lisbon = ClimateCatalog.Lisbon;
            WeatherState started = WeatherModel.Start(lisbon, 7, Utc(2026, 3, 10, 12), ClimateSettings.Default);
            Assert.That(started.HourNumber, Is.EqualTo(WeatherModel.HourNumber(Utc(2026, 3, 10, 12))));
            Assert.That(started.Temperature, Is.InRange(0f, 30f));
        }

        [Test]
        public void TwentyYearsOfLisbonWeatherMatchTheNormals()
        {
            Climate lisbon = ClimateCatalog.Lisbon;
            const int years = 20;
            WeatherState[] hours = Run(lisbon, 2026, Utc(2026, 1, 1), years * 365 * 24);

            var monthTemp = new double[12];
            var monthCount = new int[12];
            var monthRain = new double[12];
            var monthWetDays = new int[12];
            double dayRain = 0;
            for (int i = 0; i < hours.Length; i++)
            {
                CalendarDate date = GameCalendar.ToDate(hours[i].HourNumber * GameCalendar.MsPerHour);
                int m = date.Month - 1;
                monthTemp[m] += hours[i].Temperature;
                monthCount[m]++;
                monthRain[m] += hours[i].PrecipitationRate;
                dayRain += hours[i].PrecipitationRate;
                if (date.Hour == 23)
                {
                    if (dayRain >= 1.0)
                    {
                        monthWetDays[m]++;
                    }

                    dayRain = 0;
                }
            }

            for (int m = 0; m < 12; m++)
            {
                double mean = monthTemp[m] / monthCount[m];
                Assert.That(mean, Is.EqualTo(lisbon.MeanTemperature[m]).Within(1.0), $"mean temperature, month {m + 1}");
            }

            double annual = 0;
            for (int m = 0; m < 12; m++)
            {
                annual += monthRain[m] / years;
            }

            Assert.That(annual, Is.EqualTo(lisbon.AnnualPrecipitation).Within(lisbon.AnnualPrecipitation * 0.15), "annual precipitation");
            Assert.That(monthRain[6] / years, Is.LessThan(15), "dry Julys");
            Assert.That(monthWetDays[11] / (double)years, Is.EqualTo(lisbon.WetDays[11]).Within(3.0), "wet days in December");
        }

        [Test]
        public void SnowFallsInBragancaWintersButNotInFunchal()
        {
            int snowHours = 0;
            foreach (WeatherState w in Run(ClimateCatalog.Named("Bragança"), 5, Utc(2026, 1, 1), 5 * 365 * 24))
            {
                snowHours += w.IsSnowing ? 1 : 0;
            }

            Assert.That(snowHours, Is.GreaterThan(10));

            foreach (WeatherState w in Run(ClimateCatalog.Named("Funchal"), 5, Utc(2026, 1, 1), 2 * 365 * 24))
            {
                Assert.That(w.PrecipitationKind, Is.Not.EqualTo(PrecipitationKind.Snow));
            }
        }

        [Test]
        public void EachClimateTypeHasPlausibleWeather()
        {
            // Issue #595: climate types for invented maps, named for anyone, not by Portuguese stations.
            Assert.That(ClimateCatalog.Type(ClimateCatalog.DefaultTypeId), Is.Not.Null);
            Assert.That(ClimateCatalog.Types.Select(t => t.Id).Distinct().Count(), Is.EqualTo(ClimateCatalog.Types.Count));
            foreach (ClimateCatalog.ClimateType t in ClimateCatalog.Types)
            {
                Climate c = ClimateCatalog.OfType(t.Id);
                Assert.That(c.Name, Is.EqualTo(t.Id), "map.json stores the id");
                Assert.That(string.IsNullOrEmpty(t.Name) || string.IsNullOrEmpty(t.Description), Is.False, t.Id);
                int snow = 0;
                foreach (WeatherState w in Run(c, 7, Utc(2026, 1, 1), 3 * 365 * 24))
                {
                    snow += w.PrecipitationKind == PrecipitationKind.Snow ? 1 : 0;
                }

                if (t.Id == "continental" || t.Id == "subarctic") Assert.That(snow, Is.GreaterThan(50), t.Id + ": snowy winters");
                if (t.Id == "tropical" || t.Id == "desert" || t.Id == "subtropical") Assert.That(snow, Is.EqualTo(0), t.Id + ": no snow");
            }

            Assert.That(ClimateCatalog.OfType("desert").AnnualPrecipitation, Is.LessThan(150), "a desert is almost dry");
            Assert.That(ClimateCatalog.OfType("tropical").AnnualPrecipitation, Is.GreaterThan(1000));
            Assert.That(ClimateCatalog.OfType("subarctic").MeanTemperature[0], Is.LessThan(ClimateCatalog.OfType("continental").MeanTemperature[0]));
        }

        [Test]
        public void MapsThatNameAStationStillLoadAndTheDefaultTypeIsLisbonsWeather()
        {
            // Maps and saves from before the types store a station's name.
            Climate funchal = ClimateCatalog.ForMap(null, "Funchal", double.NaN, double.NaN);
            Assert.That(funchal.Name, Is.EqualTo("Funchal"));
            Assert.That(ClimateCatalog.ForMap(null, "Ponta Delgada", double.NaN, double.NaN).Name, Is.EqualTo("Ponta Delgada"));

            // A new map stores its type's id and gets the same weather as before for the default.
            Climate mediterranean = ClimateCatalog.ForMap(null, ClimateCatalog.DefaultTypeId, double.NaN, double.NaN);
            Assert.That(mediterranean.Name, Is.EqualTo("mediterranean"));
            Assert.That(mediterranean.MeanTemperature, Is.EqualTo(ClimateCatalog.Lisbon.MeanTemperature));
            Assert.That(ClimateCatalog.Named("Desert"), Is.Not.Null, "ids match whatever their case");
            Assert.That(ClimateCatalog.Named("Atlantis"), Is.Null);
        }

        [Test]
        public void ForcedWeatherShowsAtOnceAndEnds()
        {
            Climate lisbon = ClimateCatalog.Lisbon;
            ClimateSettings settings = ClimateSettings.Default;
            WeatherState state = WeatherModel.Start(lisbon, 1, Utc(2026, 7, 1, 12), settings);
            long hour = state.HourNumber;

            WeatherModel.SetOverride(ref state, lisbon, 1, WeatherOverride.Storm, hour + 3, settings);
            Assert.That(state.Condition, Is.EqualTo(WeatherCondition.Thunderstorm));
            Assert.That(state.LightningStrikes, Is.GreaterThan(0));

            WeatherModel.AdvanceTo(ref state, lisbon, 1, hour + 2, settings);
            Assert.That(state.IsStorm, Is.True);
            WeatherModel.AdvanceTo(ref state, lisbon, 1, hour + 3, settings);
            Assert.That(state.Override, Is.EqualTo(WeatherOverride.None));

            WeatherModel.SetOverride(ref state, lisbon, 1, WeatherOverride.Snow, hour + 10, settings);
            Assert.That(state.Condition, Is.EqualTo(WeatherCondition.Snow));
            WeatherModel.SetOverride(ref state, lisbon, 1, WeatherOverride.Fog, hour + 10, settings);
            Assert.That(state.Condition, Is.EqualTo(WeatherCondition.Fog));
        }

        [Test]
        public void PhotoPreviewShowsTheWeatherWithoutChangingIt()
        {
            Climate lisbon = ClimateCatalog.Lisbon;
            WeatherState now = WeatherModel.Start(lisbon, 1, Utc(2026, 7, 1, 12), ClimateSettings.Default);
            WeatherState before = now;

            WeatherState rain = WeatherModel.Preview(now, WeatherOverride.Rain);
            Assert.That(rain.IsRaining, Is.True);
            Assert.That(rain.GroundWetness, Is.EqualTo(1f));

            WeatherState snow = WeatherModel.Preview(now, WeatherOverride.Snow);
            Assert.That(snow.IsSnowing, Is.True);
            Assert.That(snow.SnowWater, Is.GreaterThanOrEqualTo(3f), "enough to cover the ground");

            WeatherState fog = WeatherModel.Preview(now, WeatherOverride.Fog);
            Assert.That(fog.IsFoggy, Is.True);
            Assert.That(fog.PrecipitationRate, Is.EqualTo(0f));

            WeatherState clear = WeatherModel.Preview(fog, WeatherOverride.Clear);
            Assert.That(clear.Condition, Is.EqualTo(WeatherCondition.Clear));
            Assert.That(clear.GroundWetness, Is.EqualTo(0f));

            Assert.That(WeatherModel.Preview(now, WeatherOverride.Cloudy).Condition, Is.EqualTo(WeatherCondition.Overcast));
            Assert.That(WeatherModel.Preview(now, WeatherOverride.None), Is.EqualTo(now));
            Assert.That(now, Is.EqualTo(before), "the real weather is untouched");
            Assert.That(rain.Override, Is.EqualTo(now.Override));
        }

        [Test]
        public void ClimateChangeIsOffByDefaultAndWarmsWhenOn()
        {
            Assert.That(ClimateSettings.Default.ClimateChange, Is.False);

            Climate lisbon = ClimateCatalog.Lisbon;
            ClimateSettings on = ClimateSettings.Default;
            on.ClimateChange = true;
            WeatherState[] off = Run(lisbon, 3, Utc(2066, 7, 1), 24 * 30);
            WeatherState[] warm = Run(lisbon, 3, Utc(2066, 7, 1), 24 * 30, on);
            double offMean = 0, warmMean = 0;
            for (int i = 0; i < off.Length; i++)
            {
                offMean += off[i].Temperature / off.Length;
                warmMean += warm[i].Temperature / warm.Length;
            }

            Assert.That(off[0].Warming, Is.EqualTo(0f));
            Assert.That(warm[0].Warming, Is.EqualTo(1f).Within(0.01f), "40 years at 2.5 °C a century");
            Assert.That(warmMean - offMean, Is.GreaterThan(0.8));
        }

        [Test]
        public void EffectsReadTheWeatherSensibly()
        {
            var mild = new WeatherState { Temperature = 18f, Visibility = 30000f, CloudCover = 0.2f };
            var hot = mild;
            hot.Temperature = 38f;
            var cold = mild;
            cold.Temperature = -2f;
            var storm = mild;
            storm.PrecipitationRate = 20f;
            storm.PrecipitationKind = PrecipitationKind.Rain;
            storm.LightningStrikes = 3;
            storm.GroundWetness = 1f;
            storm.Condition = WeatherModel.Classify(storm);

            Assert.That(WeatherEffects.WaterDemandFactor(hot), Is.GreaterThan(WeatherEffects.WaterDemandFactor(mild)));
            Assert.That(WeatherEffects.ElectricityDemandFactor(hot), Is.GreaterThan(1.3f));
            Assert.That(WeatherEffects.HeatingDemandFactor(cold), Is.GreaterThan(2f));
            Assert.That(WeatherEffects.TrafficSpeedFactor(storm), Is.LessThan(0.9f));
            Assert.That(WeatherEffects.TrafficHeadwayFactor(mild), Is.EqualTo(1f), "dry roads: the usual gap");
            Assert.That(WeatherEffects.TrafficHeadwayFactor(storm), Is.GreaterThan(1.2f), "a longer gap in the wet");
            Assert.That(WeatherEffects.RunoffPerSquareMetre(storm), Is.GreaterThan(15f));
            Assert.That(WeatherEffects.SolarIrradiance(60, 0f), Is.InRange(800f, 1000f));
            Assert.That(WeatherEffects.SolarIrradiance(60, 1f), Is.LessThan(300f));
            Assert.That(WeatherEffects.SolarIrradiance(-5, 0f), Is.EqualTo(0f));
            Assert.That(WeatherEffects.WindAtHeight(new WeatherState { WindSpeed = 5f }, 100f), Is.GreaterThan(7f));
        }

        [Test]
        public void LightsComeOnAtDusk()
        {
            var clear = new WeatherState { CloudCover = 0f, Visibility = 30000f };
            var gloomy = new WeatherState { CloudCover = 1f, Visibility = 30000f };
            Assert.That(NightLights.StreetLights(30, clear), Is.EqualTo(0f));
            Assert.That(NightLights.StreetLights(-10, clear), Is.EqualTo(1f));
            Assert.That(NightLights.StreetLights(3, gloomy), Is.GreaterThan(NightLights.StreetLights(3, clear)));

            Assert.That(NightLights.WindowLitShare(NightLights.Use.Home, 20, 1f), Is.GreaterThan(0.5f));
            Assert.That(NightLights.WindowLitShare(NightLights.Use.Home, 4, 1f), Is.LessThan(0.1f));
            Assert.That(NightLights.WindowLitShare(NightLights.Use.Office, 20, 0f), Is.EqualTo(0f));
        }
    }
}
