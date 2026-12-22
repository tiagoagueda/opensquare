using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Regions;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Which rail speed board stands for a speed (#1002): the plain board in km/h or mph, the speed's own where
    /// there is one, else the one below, never more than the track allows. Pure: runs in .NET too.
    /// </summary>
    public class RailBoardStylesTests
    {
        const float Mile = 1.609344f;

        // The running game's region kits (core.kit-us's mph boards) put their own styles ahead of the built-in ones;
        // these tests are about the built-in ones, so they run without kits and put the game's back after.
        RegionKitCatalog m_Kits;

        [SetUp]
        public void WithoutRegionKits()
        {
            m_Kits = RegionKitCatalog.Current;
            RegionKitCatalog.Use(null);
        }

        [TearDown]
        public void PutRegionKitsBack() => RegionKitCatalog.Use(m_Kits);

        [Test]
        public void TheBuiltInStylesCoverEveryRestrictionStep()
        {
            for (int kmh = RailSpeedLimits.MinKmh; kmh <= RailSpeedLimits.MaxRestrictionKmh; kmh += RailSpeedLimits.StepKmh)
            {
                Assert.That(RailBoardStyles.Metric.ModelFor(kmh), Is.EqualTo("core.europe-signs/rail-speed-" + kmh), kmh + " km/h");
            }

            for (int mph = RailSpeedLimits.StepMph; mph <= 125; mph += RailSpeedLimits.StepMph)
            {
                Assert.That(RailBoardStyles.Imperial.ModelFor(mph * Mile), Is.EqualTo("core.europe-signs/rail-speed-mph-" + mph), mph + " mph");
            }
        }

        [Test]
        public void ASpeedWithNoBoardOfItsOwnShowsTheOneBelow()
        {
            Assert.That(RailBoardStyles.Imperial.Figure(120f), Is.EqualTo(70), "120 km/h track is 74.6 mph: the 70 board");
            Assert.That(RailBoardStyles.Metric.Figure(95f), Is.EqualTo(90));
            Assert.That(RailBoardStyles.Metric.Figure(300f), Is.EqualTo(200), "faster lines show the highest board");
            Assert.That(RailBoardStyles.Metric.Figure(5f), Is.Zero, "none that low");
            Assert.That(RailBoardStyles.Metric.ModelFor(0f), Is.Null);
        }

        [Test]
        public void ASpeedSetInMilesAnHourKeptToTheNearestKmhStillShowsItsBoard()
        {
            // A top speed or restriction asked in mph is kept as km/h (RailSpeedLimits): it must come back as the same figure.
            for (int mph = 5; mph <= 125; mph += 5)
            {
                Assert.That(RailBoardStyles.Imperial.Figure((float)System.Math.Round(mph * Mile)), Is.EqualTo(mph), mph + " mph");
            }
        }

        [Test]
        public void TheStyleFollowsThePlayersUnitsAndARegisteredOneComesFirst()
        {
            Assert.That(RailBoardStyles.For(UnitSystem.Metric), Is.SameAs(RailBoardStyles.Metric));
            var own = new RailBoardStyle("test", UnitSystem.Metric, "p/b-", new[] { 40, 20, 20, 0 });
            Assert.That(own.Limits, Is.EqualTo(new[] { 20, 40 }), "sorted, once each, none at 0");
            RailBoardStyles.Register(own);
            try
            {
                Assert.That(RailBoardStyles.For(UnitSystem.Metric), Is.SameAs(own));
                Assert.That(RailBoardStyles.For(UnitSystem.Imperial), Is.SameAs(RailBoardStyles.Imperial));
            }
            finally
            {
                RailBoardStyles.Unregister(own);
            }

            Assert.That(RailBoardStyles.For(UnitSystem.Metric), Is.SameAs(RailBoardStyles.Metric));
        }
    }
}
