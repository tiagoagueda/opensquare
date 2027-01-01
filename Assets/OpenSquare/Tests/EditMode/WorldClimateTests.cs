using System;
using NUnit.Framework;
using OpenSquare.Core.Sky;

namespace OpenSquare.Tests
{
    /// <summary>The shipped world climate (issue #1819) against published normals. Pure: runs in .NET too.</summary>
    public class WorldClimateTests
    {
        /// <summary>
        /// Published normals: the World Weather Information Service of the
        /// WMO, https://worldweather.wmo.int (what the national weather services
        /// give it, of 1955-1997 to 1991-2020; read on 31 December 2026). The
        /// temperatures of January and July, the year's rain and its wettest
        /// month (0 where no month stands out, or hardly any rain falls); the
        /// height is the station's. Rain is a half-degree cell's, so where hills
        /// or a shore change it within some kilometres a station differs more:
        /// Reykjavik (798 mm, here 1093), Dakar (379, here 580) and Honolulu's
        /// lee side (434, here 1747).
        /// </summary>
        [TestCase("Berlin", 52.57, 13.31, 37, 0.5, 19.0, 571, 0)]
        [TestCase("Madrid", 40.41, -3.68, 667, 6.2, 25.6, 421, 10)]
        [TestCase("Athens", 37.97, 23.72, 107, 8.8, 27.1, 414, 12)]
        [TestCase("Moscow", 55.83, 37.62, 156, -9.3, 18.2, 691, 7)]
        [TestCase("Oslo", 59.95, 10.72, 94, -4.3, 16.9, 763, 0)]
        [TestCase("Zurich", 47.38, 8.57, 556, -0.4, 17.9, 1086, 0)]
        [TestCase("Cairo", 30.08, 31.28, 64, 14.3, 28.8, 25, 0)]
        [TestCase("Nairobi", -1.30, 36.75, 1798, 18.0, 15.4, 1024, 4)]
        [TestCase("Lagos", 6.58, 3.33, 41, 27.2, 25.1, 1538, 6)]
        [TestCase("Cape Town", -33.97, 18.60, 46, 20.9, 12.2, 515, 6)]
        [TestCase("Johannesburg", -26.13, 28.23, 1694, 20.1, 10.4, 713, 1)]
        [TestCase("Addis Ababa", 9.02, 38.73, 2354, 16.0, 15.5, 1165, 8)]
        [TestCase("Tokyo", 35.68, 139.77, 25, 5.5, 26.1, 1598, 10)]
        [TestCase("Mumbai", 18.90, 72.82, 11, 23.7, 27.6, 2431, 7)]
        [TestCase("Beijing", 39.93, 116.28, 55, -3.9, 26.2, 578, 8)]
        [TestCase("Singapore", 1.37, 103.92, 16, 27.5, 28.4, 2113, 0)]
        [TestCase("Riyadh", 24.72, 46.73, 635, 13.5, 35.0, 111, 0)]
        [TestCase("Lhasa", 29.67, 91.13, 3650, -1.6, 16.1, 420, 8)]
        [TestCase("Ulaanbaatar", 47.92, 106.87, 1306, -20.8, 18.6, 270, 8)]
        [TestCase("Tashkent", 41.27, 69.27, 460, 1.3, 27.6, 419, 3)]
        [TestCase("New York", 40.65, -73.78, 3, 0.4, 24.6, 1268, 0)]
        [TestCase("Los Angeles", 33.93, -118.38, 30, 14.5, 23.0, 379, 2)]
        [TestCase("Denver", 39.77, -104.87, 1611, -0.7, 23.4, 363, 7)]
        [TestCase("Anchorage", 61.17, -150.02, 40, -9.0, 15.9, 455, 9)]
        [TestCase("São Paulo", -23.52, -46.63, 792, 23.0, 16.8, 1455, 1)]
        [TestCase("Lima", -12.00, -77.12, 13, 22.5, 16.9, 13, 0)]
        [TestCase("Buenos Aires", -34.58, -58.48, 25, 25.1, 11.4, 1237, 0)]
        [TestCase("Manaus", -3.12, -60.02, 67, 26.8, 27.0, 2286, 3)]
        [TestCase("Santiago", -33.45, -70.68, 520, 21.7, 9.6, 342, 6)]
        [TestCase("Sydney", -33.86, 151.21, 39, 23.1, 13.0, 1223, 0)]
        [TestCase("Perth", -31.93, 115.98, 15, 24.3, 13.0, 758, 7)]
        [TestCase("Christchurch", -43.47, 172.52, 37, 17.2, 5.8, 594, 0)]
        public void CitiesHaveTheirPublishedClimate(string city, double lat, double lon, double height, double january, double july, double rain, int wettest)
        {
            Climate c = WorldClimate.Shipped.ClimateAt(lat, lon, height);
            Assert.That(c, Is.Not.Null, city);
            Assert.That(c.MeanTemperature[0], Is.EqualTo(january).Within(3), city + " in January");
            Assert.That(c.MeanTemperature[6], Is.EqualTo(july).Within(3), city + " in July");
            Assert.That(c.AnnualPrecipitation, Is.EqualTo(rain).Within(Math.Max(80, rain * 0.35)), city + ", the year's rain");
            if (wettest == 0) return;
            // The grid's wettest month rains nearly as much there as its own.
            int most = 0;
            for (int m = 1; m < 12; m++) most = c.Precipitation[m] > c.Precipitation[most] ? m : most;
            Assert.That(c.Precipitation[wettest - 1], Is.GreaterThanOrEqualTo(c.Precipitation[most] * 0.6 - 5), city + ", its wettest month");
            Assert.That(c.StationHeight, Is.EqualTo((float)height));
        }

        [Test]
        public void HigherGroundIsColder()
        {
            Climate valley = WorldClimate.Shipped.ClimateAt(47.27, 11.40, 574), ridge = WorldClimate.Shipped.ClimateAt(47.27, 11.40, 2574);
            Assert.That(valley.AnnualMeanTemperature - ridge.AnnualMeanTemperature, Is.EqualTo(2000 * Climate.LapseRatePerMetre).Within(0.1), "Innsbruck");
        }

        [Test]
        public void EveryLandCellIsAnUsableClimate()
        {
            int land = 0;
            for (double lat = -59.75; lat < 84; lat += 2.5)
            {
                for (double lon = -179.75; lon < 180; lon += 2.5)
                {
                    Climate c = WorldClimate.Shipped.ClimateAt(lat, lon);
                    if (c == null) continue;
                    land++;
                    // The climate file refuses what no weather can be.
                    Climate read = ClimateFile.Read(ClimateFile.Write(c, WorldClimate.ClimateSource), out string error);
                    Assert.That(read, Is.Not.Null, $"{lat} {lon}: {error}");
                    Assert.That(c.AnnualMeanTemperature, Is.InRange(-35f, 33f), $"{lat} {lon}");
                    for (int m = 0; m < 12; m++)
                    {
                        Assert.That(c.DailyRange[m], Is.InRange(0f, 30f), $"{lat} {lon}");
                        Assert.That(c.WindSpeed[m], Is.InRange(0f, 25f), $"{lat} {lon}");
                        Assert.That(c.WindFrom[m], Is.InRange(0f, 360f), $"{lat} {lon}");
                        Assert.That(c.ThunderDays[m] <= c.WetDays[m] && c.WetDays[m] <= 31f, Is.True, $"{lat} {lon}");
                    }
                }
            }

            Assert.That(land, Is.GreaterThan(2_500));
        }

        [Test]
        public void TheWindIsThatOfThePlace()
        {
            // Trade winds from the east at Honolulu, westerlies at Reykjavik's latitude in the south, storms stronger in the northern winter.
            Climate honolulu = WorldClimate.Shipped.ClimateAt(21.31, -157.86), punta = WorldClimate.Shipped.ClimateAt(-53.16, -70.91);
            Assert.That(honolulu.WindFrom[6], Is.InRange(40f, 110f));
            Assert.That(punta.WindFrom[0], Is.InRange(230f, 310f));
            Climate reykjavik = WorldClimate.Shipped.ClimateAt(64.13, -21.90);
            Assert.That(reykjavik.WindSpeed[0], Is.GreaterThan(reykjavik.WindSpeed[6] + 2f));
        }

        [Test]
        public void StationsWinWhereTheyAreNearAndTheOpenOceanHasTheGenericClimate()
        {
            ClimateCatalog.ForPlace(38.75, -9.10, out string source);
            Assert.That(source, Does.StartWith("Weather station Lisboa"));
            Climate coimbra = ClimateCatalog.ForPlace(40.20, -8.42, out source); // 105 km from Porto
            Assert.That(source, Is.EqualTo(WorldClimate.ClimateSource));
            Assert.That(coimbra.Name, Is.EqualTo("40.2° N, 8.4° W"));
            ClimateCatalog.ForPlace(-40, -120, out source);
            Assert.That(source, Is.EqualTo(ClimateCatalog.GenericSource));
        }

        [Test]
        public void MapsAcrossTheDateLineAndAtThePolesDoNotFail()
        {
            foreach ((double lat, double lon) in new[] { (90.0, 0.0), (-90.0, 180.0), (-16.8, 179.99), (-16.8, -179.99), (66.0, 180.0), (66.0, -180.0) })
            {
                Assert.That(ClimateCatalog.ForPlace(lat, lon), Is.Not.Null);
                WorldClimate.Shipped.Earthquakes(lat, lon, out double g, out _, out _);
                Assert.That(g, Is.InRange(0.0, 0.64));
                WorldClimate.Shipped.TrySurge(lat, lon, out _, out _);
                Assert.That(TimeZones.IdForPlace(lat, lon), Is.Not.Empty);
            }

            Assert.That(ClimateCatalog.ForPlace(-16.8, 179.99).AnnualPrecipitation, Is.EqualTo(ClimateCatalog.ForPlace(-16.8, -179.99).AnnualPrecipitation).Within(60f));
        }
    }
}
