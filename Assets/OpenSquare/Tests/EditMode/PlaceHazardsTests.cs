using System;
using NUnit.Framework;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Sky;

namespace OpenSquare.Tests
{
    /// <summary>The natural hazards of real places and invented maps (issue #1819). Pure: runs in .NET too.</summary>
    public class PlaceHazardsTests
    {
        [TearDown]
        public void TearDown()
        {
            PlaceHazards.Current = null;
            EarthquakeRules.Current = null;
        }

        /// <summary>
        /// The 475-year shaking on rock, g, against published figures: the
        /// United States from the USGS's 2018 National Seismic Hazard Model
        /// (its hazard service, 760 m/s ground, read on 31 December 2026), New
        /// Zealand's hazard factors Z from table 1 of Hare (2019), "A different
        /// way of thinking about seismic risk", Bulletin of the NZSEE 52(3),
        /// 141-149, Sydney's from Wilson, Lam and Pham (2008), "Development of the
        /// new Australian earthquake loading standard", 14th World Conference on
        /// Earthquake Engineering, paper 08-01-0016.
        /// The table counts the quakes of 53 years, so it is held to their
        /// size, not their decimals: within a factor of 2.2 or 0.06 g. Faults
        /// that have been still for a century or more come out weaker than the
        /// codes, which know them from their traces: Salt Lake City has 0.08 g
        /// here and 0.23 g with the USGS.
        /// </summary>
        [TestCase("Los Angeles", 34.05, -118.24, 0.438)]
        [TestCase("San Francisco", 37.77, -122.42, 0.423)]
        [TestCase("Denver", 39.74, -104.99, 0.034)]
        [TestCase("Oklahoma City", 35.47, -97.52, 0.060)]
        [TestCase("New York", 40.71, -74.01, 0.044)]
        [TestCase("Wellington", -41.29, 174.78, 0.40)]
        [TestCase("Christchurch", -43.53, 172.64, 0.30)]
        [TestCase("Auckland", -36.85, 174.76, 0.13)]
        [TestCase("Sydney", -33.87, 151.21, 0.08)]
        public void EarthquakesAreAsStrongAsTheCodesHaveThem(string city, double lat, double lon, double published)
        {
            double g = PlaceHazards.Of(lat, lon).ShakingG;
            Assert.That(Math.Abs(g - published) <= 0.06 || (g <= published * 2.2 && g >= published / 2.2), Is.True, $"{city}: {g} g, published {published} g");
        }

        [Test]
        public void QuakesAreOftenInTokyoAndNextToNeverInWinnipeg()
        {
            double Yearly(double lat, double lon)
            {
                PlaceHazards.Current = PlaceHazards.Of(lat, lon);
                return SeismicHazard.YearlyRate(EarthquakeRules.InForce);
            }

            double usual = SeismicHazard.YearlyRate(EarthquakeRules.Default());
            Assert.That(Yearly(35.68, 139.75), Is.GreaterThan(usual * 5), "Tokyo");
            Assert.That(Yearly(-33.45, -70.67), Is.GreaterThan(usual * 5), "Santiago");
            Assert.That(Yearly(49.90, -97.14), Is.LessThan(usual / 10), "Winnipeg");
            Assert.That(Yearly(-3.12, -60.02), Is.LessThan(usual / 10), "Manaus");
            Assert.That(PlaceHazards.Of(-33.45, -70.67).MaxMagnitude, Is.GreaterThan(8.7), "Chile, 1960 and 2010");
        }

        /// <summary>
        /// Tornadoes a year on a million square kilometres. States: the records
        /// the Storm Prediction Center's file has under each, 1996-2025, a year
        /// (the table takes them by place), over their land; Japan: Niino et al.
        /// (1997, J. Climate 10, 1730-1752), 20.5 a year; Europe: Dotzek (2003,
        /// Atmos. Res. 67-68, 153-161), 329 a year.
        /// </summary>
        [TestCase("Kansas", 37.5, 39.5, -101.5, -95.5, 80.6 / 0.2118)]
        [TestCase("Oklahoma", 34.5, 36.5, -99.5, -95.5, 70.6 / 0.1777)]
        [TestCase("Texas", 29.5, 33.5, -101.5, -95.5, 129.8 / 0.6766)]
        [TestCase("Japan", 35.0, 37.0, 136.5, 139.5, 20.5 / 0.378)]
        [TestCase("Germany", 49.5, 52.5, 8.5, 12.5, 329 / 10.0)]
        public void TornadoesComeAsOftenAsTheyAreCounted(string land, double south, double north, double west, double east, double published)
        {
            double sum = 0;
            int count = 0;
            for (double lat = south; lat <= north; lat++)
            {
                for (double lon = west; lon <= east; lon++, count++) sum += WorldClimate.Shipped.TornadoesPerKm2(lat, lon) * 1e6;
            }

            Assert.That(sum / count, Is.EqualTo(published).Within(published * 0.4), land);
        }

        [Test]
        public void AMapsTornadoesAreItsPlaces()
        {
            double usual = TornadoClimatology.YearlyRate(100, 1);
            PlaceHazards.Current = PlaceHazards.Of(35.47, -97.52);
            Assert.That(TornadoClimatology.YearlyRate(100, 1), Is.GreaterThan(usual * 8), "Oklahoma City");
            PlaceHazards.Current = PlaceHazards.Of(-3.12, -60.02);
            Assert.That(TornadoClimatology.YearlyRate(100, 1), Is.LessThan(usual / 10), "Manaus");
        }

        [Test]
        public void SurgesFollowTheCoast()
        {
            SurgeClimate cuxhaven = PlaceHazards.Of(53.87, 8.70).Surge.Value, lisbon = PlaceHazards.Of(38.72, -9.14).Surge.Value;
            SurgeClimate newYork = PlaceHazards.Of(40.65, -74.02).Surge.Value, athens = PlaceHazards.Of(37.94, 23.64).Surge.Value;
            // The German Bight: 3.5 m once a century (SurgeClimate.NorthSea). The Battery: 1.70 m above mean higher high water once
            // a century (NOAA CO-OPS, station 8518750, exceedance levels of the years 1856-2025, read on 31 December 2026).
            // Iberia: about 1 m (SurgeClimate.Atlantic).
            Assert.That(cuxhaven.ReturnLevelM(100), Is.EqualTo(3.5f).Within(0.6f), "Cuxhaven");
            Assert.That(newYork.ReturnLevelM(100), Is.EqualTo(1.70f).Within(0.5f), "New York");
            Assert.That(lisbon.ReturnLevelM(100), Is.EqualTo(1f).Within(0.3f), "Lisbon");
            Assert.That(athens.ReturnLevelM(100), Is.LessThan(0.8f), "Athens");
            Assert.That(cuxhaven.StormsPerYear, Is.EqualTo(1).Within(0.01), "about one storm a year is worth watching");
            foreach ((double lat, double lon) in new[] { (39.74, -104.99), (40.42, -3.70), (55.76, 37.62) })
                Assert.That(PlaceHazards.Of(lat, lon).Surge, Is.Null, "far from the sea");
            // At the head of long gulfs, where two models' tides part, no storm surge is as high as the tide.
            Assert.That(PlaceHazards.Of(61.17, -150.02).Surge.Value.LocationM, Is.LessThan(1.5f), "Anchorage");
        }

        /// <summary>A town up an estuary has the surges that come up it, not those of a nearer but quieter sea.</summary>
        [TestCase("Hamburg", 53.55, 9.99, 2.6, 4.0)]
        [TestCase("Bremen", 53.08, 8.80, 2.6, 4.0)]
        [TestCase("Kiel", 54.32, 10.13, 0.8, 1.8)]
        [TestCase("Lübeck", 53.87, 10.69, 0.8, 1.8)]
        [TestCase("Flensburg", 54.78, 9.43, 0.8, 1.8)]
        [TestCase("Kolding", 55.49, 9.47, 0.8, 1.8)]
        [TestCase("Emden", 53.37, 7.20, 2.6, 4.0)]
        [TestCase("London", 51.51, -0.13, 2.0, 4.0)]
        [TestCase("Antwerp", 51.22, 4.40, 1.8, 3.5)]
        [TestCase("Rotterdam", 51.92, 4.48, 1.6, 3.0)]
        [TestCase("Osaka", 34.69, 135.50, 1.4, 3.0)]
        [TestCase("New Orleans", 29.95, -90.07, 2.5, 5.0)]
        public void EstuariesHaveTheirOwnSeasSurges(string city, double lat, double lon, double least, double most) =>
            Assert.That(PlaceHazards.Of(lat, lon).Surge.Value.ReturnLevelM(100), Is.InRange((float)least, (float)most), city);

        [Test]
        public void ThePageDescribesThePlaceByTheRulesInForce()
        {
            var portugal = new EarthquakeRules { SetsHazard = true, Country = "PT", ReferencePgaG = 0.15, MaxMagnitude = 8.7 };
            PlaceHazards lisbon = PlaceHazards.Of(38.72, -9.14, "PT");
            Assert.That(lisbon.Describe(), Does.Not.Contain("earthquakes"), "the place alone: its great quakes are rarer than the count's years");
            Assert.That(lisbon.Describe(portugal), Does.Contain("earthquakes now and then"));
            Assert.That(PlaceHazards.Of(49.90, -97.14, "CA").Describe(portugal), Does.Not.Contain("earthquakes now"), "Winnipeg by Portugal's rules has its own");
        }

        [Test]
        public void StormSurgesNeedASea()
        {
            Assert.That(PlaceHazards.DescribeType("surges", withoutSea: true), Does.Contain("no sea"));
            Assert.That(PlaceHazards.DescribeType("surges", withoutSea: false), Does.Contain("North Sea"));
            Assert.That(PlaceHazards.DescribeType("earthquakes", withoutSea: true), Does.Contain("Tokyo"));
            Assert.That(PlaceHazards.DescribeType("unknown", withoutSea: true), Is.Empty);
        }

        [Test]
        public void RulesOfAMapsOwnCountryKeepTheirQuakes()
        {
            var rules = new EarthquakeRules { SetsHazard = true, Country = "PT", ReferencePgaG = 0.15, MaxMagnitude = 8.7 };
            EarthquakeRules.Current = rules;
            PlaceHazards.Current = PlaceHazards.Of(38.72, -9.14, "pt");
            Assert.That(EarthquakeRules.InForce, Is.SameAs(rules), "Portugal with Portugal's rules");
            PlaceHazards.Current = PlaceHazards.Of(35.68, 139.75, "JP");
            Assert.That(EarthquakeRules.InForce.ReferencePgaG, Is.GreaterThan(0.4), "Tokyo with Portugal's rules");
            Assert.That(EarthquakeRules.InForce.SetsHazard, Is.True);
            rules.SetsHazard = false;
            PlaceHazards.Current = PlaceHazards.Of(38.72, -9.14, "PT");
            Assert.That(EarthquakeRules.InForce.ReferencePgaG, Is.EqualTo(PlaceHazards.Current.ShakingG), "rules that leave it to the place");
            PlaceHazards.Current = null;
            Assert.That(EarthquakeRules.InForce, Is.SameAs(rules));
        }

        [Test]
        public void AnInventedMapHasTheHazardsItsPlayerChose()
        {
            Assert.That(PlaceHazards.OfType(PlaceHazards.UsualId), Is.Null);
            Assert.That(PlaceHazards.OfType(null), Is.Null, "maps made before the choice");
            Assert.That(PlaceHazards.OfType("from a later version"), Is.Null);
            foreach (PlaceHazards.HazardType type in PlaceHazards.Types)
            {
                Assert.That(type.Name, Is.Not.Empty);
                Assert.That(type.Description, Is.Not.Empty);
                if (type.Id != PlaceHazards.UsualId) Assert.That(PlaceHazards.OfType(type.Id), Is.Not.Null, type.Id);
            }

            PlaceHazards.Current = PlaceHazards.OfType("earthquakes");
            EarthquakeRules.Current = new EarthquakeRules { SetsHazard = true, Country = "PT", ReferencePgaG = 0.15 };
            Assert.That(EarthquakeRules.InForce.ReferencePgaG, Is.GreaterThan(0.4), "the player's choice before any rules");
            PlaceHazards.Current = PlaceHazards.OfType("tornadoes");
            Assert.That(EarthquakeRules.InForce.ReferencePgaG, Is.EqualTo(0.15), "a choice of tornadoes leaves the quakes");
            Assert.That(TornadoClimatology.PerKm2YearHere, Is.GreaterThan(TornadoClimatology.PerKm2Year * 8));
            Assert.That(PlaceHazards.OfType("surges").Surge.Value.LocationM, Is.EqualTo(SurgeClimate.NorthSea.LocationM));
        }

        [Test]
        public void ThePageSaysWhatAPlaceHasToFear()
        {
            Assert.That(PlaceHazards.Of(35.68, 139.75).Describe(), Does.Contain("strong earthquakes"));
            Assert.That(PlaceHazards.Of(35.47, -97.52).Describe(), Does.Contain("tornadoes").And.Not.Contain("rare").And.Not.Contain("surges"));
            Assert.That(PlaceHazards.Of(53.87, 8.70).Describe(), Does.Contain("high storm surges"));
            Assert.That(PlaceHazards.Of(-3.12, -60.02).Describe(), Does.Contain("hardly any"));
        }
    }
}
