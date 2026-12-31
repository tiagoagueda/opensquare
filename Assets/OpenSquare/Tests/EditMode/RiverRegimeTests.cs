using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Sky;

namespace OpenSquare.Tests
{
    /// <summary>The seasons of rivers follow the climate (issue #1819). Pure: runs in .NET too.</summary>
    public class RiverRegimeTests
    {
        static int[] At(double lat, double lon, double height = double.NaN) => RiverRegime.Shares(WorldClimate.Shipped.ClimateAt(lat, lon, height)).ToArray();

        static int Highest(int[] shares) => System.Array.IndexOf(shares, shares.Max()) + 1;

        static int Lowest(int[] shares) => System.Array.IndexOf(shares, shares.Min()) + 1;

        [TestCase(28.61, 77.21, 7, 9, 3, 6, TestName = "A monsoon river floods in the rains and is lowest before them (Delhi)")]
        [TestCase(19.08, 72.88, 7, 8, 4, 6, TestName = "Mumbai")]
        [TestCase(55.76, 37.62, 4, 5, 1, 3, TestName = "A river of the snows floods at the thaw (Moscow)")]
        [TestCase(65.00, 25.50, 4, 5, 1, 3, TestName = "Oulu")]
        [TestCase(38.72, -9.14, 12, 2, 7, 10, TestName = "A Mediterranean river is highest in winter, lowest at the end of summer (Lisbon)")]
        [TestCase(37.98, 23.73, 12, 3, 7, 10, TestName = "Athens")]
        [TestCase(37.77, -122.42, 12, 2, 7, 10, TestName = "San Francisco")]
        [TestCase(-31.95, 115.86, 6, 9, 12, 5, TestName = "The southern winter is June to August (Perth)")]
        [TestCase(-33.93, 18.42, 6, 9, 12, 4, TestName = "Cape Town")]
        [TestCase(-26.20, 28.05, 12, 3, 7, 10, TestName = "Summer rain in the south (Johannesburg)")]
        [TestCase(52.52, 13.40, 1, 5, 8, 11, TestName = "Rain all year, and a warm summer that takes it (Berlin)")]
        public void RiversAreHighAndLowInTheirSeason(double lat, double lon, int highFrom, int highTo, int lowFrom, int lowTo)
        {
            int[] shares = At(lat, lon);
            string all = string.Join(" ", shares);
            Assert.That(Within(Highest(shares), highFrom, highTo), Is.True, "highest: " + all);
            Assert.That(Within(Lowest(shares), lowFrom, lowTo), Is.True, "lowest: " + all);
            Assert.That(shares.Average(), Is.EqualTo(1000).Within(1), all);
            Assert.That(shares.Min(), Is.GreaterThanOrEqualTo(150), all);
        }

        static bool Within(int month, int from, int to) => from <= to ? month >= from && month <= to : month >= from || month <= to;

        [Test]
        public void ARiverWithRainAllYearChangesLittle()
        {
            int[] singapore = At(1.35, 103.82);
            Assert.That(singapore.Max(), Is.LessThan(2 * singapore.Min() + 100));
        }

        /// <summary>A river that reaches a desert town comes from elsewhere: its flow never falls under half the mean, where intakes still take their fill.</summary>
        [TestCase(30.04, 31.24, TestName = "The Nile at Cairo")]
        [TestCase(32.72, -114.62, TestName = "The Colorado at Yuma")]
        [TestCase(-28.45, 21.25, TestName = "The Orange at Upington")]
        [TestCase(33.31, 44.37, TestName = "The Tigris at Baghdad")]
        public void ADesertsRiverHardlyFollowsItsRain(double lat, double lon)
        {
            int[] shares = At(lat, lon);
            Assert.That(shares.Min(), Is.GreaterThanOrEqualTo(500), string.Join(" ", shares));
            Assert.That(shares.Average(), Is.EqualTo(1000).Within(1));
            Assert.That(OpenSquare.Core.Utilities.UtilityCatalog.SeasonalPermille(OpenSquare.Core.Utilities.OutputProfile.RiverFlow, shares.Min()), Is.EqualTo(1000));
        }

        [Test]
        public void PortugalsRiversKeepTheSeasonTheyHad()
        {
            // The curve all the world's rivers had before #1819, for Iberia: high from December to March, a third of the mean in August. It was drawn by hand.
            int[] before = { 1700, 1750, 1450, 1200, 900, 600, 400, 350, 400, 700, 1100, 1450 };
            int[] now = RiverRegime.Shares(ClimateCatalog.Lisbon);
            for (int m = 0; m < 12; m++) Assert.That(now[m], Is.EqualTo(before[m]).Within(350), "month " + (m + 1) + ": " + string.Join(" ", now));
        }

        [Test]
        public void AskingGivesTheMonthsShareAndTheDriest()
        {
            Climate delhi = WorldClimate.Shipped.ClimateAt(28.61, 77.21);
            int[] shares = RiverRegime.Shares(delhi);
            Assert.That(RiverRegime.Permille(delhi, GameCalendar.ToMilliseconds(2026, 8, 15)), Is.EqualTo(shares[7]));
            Assert.That(RiverRegime.Permille(delhi, GameCalendar.ToMilliseconds(2026, 1, 1)), Is.EqualTo(shares[0]));
            Assert.That(RiverRegime.Driest(delhi), Is.EqualTo(shares.Min()));
            Assert.That(RiverRegime.Shares(null), Is.EqualTo(RiverRegime.Shares(ClimateCatalog.Lisbon)), "no map open");
        }

        [Test]
        public void ALandWithoutRainHasTheSameFlowAllYear()
        {
            Climate none = ClimateCatalog.Lisbon;
            for (int m = 0; m < 12; m++) none.Precipitation[m] = 0f;
            Assert.That(RiverRegime.Shares(none), Is.All.EqualTo(1000));
        }

        [TestCase(30.04, 31.24, true)]   // Cairo
        [TestCase(24.69, 46.72, true)]   // Riyadh
        [TestCase(33.45, -112.07, true)] // Phoenix
        [TestCase(-23.70, 133.88, true)] // Alice Springs
        [TestCase(-22.56, 17.08, true)]  // Windhoek
        [TestCase(38.72, -9.14, false)]
        [TestCase(51.51, -0.13, false)]
        [TestCase(19.08, 72.88, false)]
        [TestCase(-3.12, -60.02, false)]
        [TestCase(65.00, 25.50, false)]
        public void Deserts(double lat, double lon, bool dry) =>
            Assert.That(RiverRegime.IsDry(WorldClimate.Shipped.ClimateAt(lat, lon)), Is.EqualTo(dry), RiverRegime.Wetness(WorldClimate.Shipped.ClimateAt(lat, lon)).ToString());
    }
}
