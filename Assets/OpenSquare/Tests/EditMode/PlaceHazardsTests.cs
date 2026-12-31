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
        /// Zealand's Z of NZS 1170.5:2004, Sydney's of AS 1170.4, Lima's from
        /// the 16th World Conference on Earthquake Engineering (paper 2760).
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
        [TestCase("Lima", -12.05, -77.04, 0.45)]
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
        /// Tornadoes a year on a million square kilometres. States: the
        /// average year of NOAA's Storm Events 1989-2019 (Fox Weather, "Where
        /// are tornadoes most common?": Texas 151, Kansas 91, Oklahoma 68)
        /// over their land; Japan: Niino et al. (1997), 20.5 a year; Europe:
        /// ESSL, some 300 a year.
        /// </summary>
        [TestCase("Kansas", 37.5, 39.5, -101.5, -95.5, 91 / 0.2118)]
        [TestCase("Oklahoma", 34.5, 36.5, -99.5, -95.5, 68 / 0.1777)]
        [TestCase("Texas", 29.5, 33.5, -101.5, -95.5, 151 / 0.6766)]
        [TestCase("Japan", 35.0, 37.0, 136.5, 139.5, 20.5 / 0.378)]
        [TestCase("Germany", 49.5, 52.5, 8.5, 12.5, 300 / 10.0)]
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
            // The German Bight: 3.5 m once a century (SurgeClimate.NorthSea). The Battery: 1.68 m above mean higher high water once
            // a century (NOAA CO-OPS, extreme water levels, 2024). Iberia: about 1 m (SurgeClimate.Atlantic).
            Assert.That(cuxhaven.ReturnLevelM(100), Is.EqualTo(3.5f).Within(0.6f), "Cuxhaven");
            Assert.That(newYork.ReturnLevelM(100), Is.EqualTo(1.68f).Within(0.5f), "New York");
            Assert.That(lisbon.ReturnLevelM(100), Is.EqualTo(1f).Within(0.3f), "Lisbon");
            Assert.That(athens.ReturnLevelM(100), Is.LessThan(0.8f), "Athens");
            Assert.That(cuxhaven.StormsPerYear, Is.EqualTo(1).Within(0.01), "about one storm a year is worth watching");
            foreach ((double lat, double lon) in new[] { (39.74, -104.99), (40.42, -3.70), (55.76, 37.62) })
                Assert.That(PlaceHazards.Of(lat, lon).Surge, Is.Null, "far from the sea");
            // At the head of long gulfs, where two models' tides part, no storm surge is as high as the tide.
            Assert.That(PlaceHazards.Of(61.17, -150.02).Surge.Value.LocationM, Is.LessThan(1.5f), "Anchorage");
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
