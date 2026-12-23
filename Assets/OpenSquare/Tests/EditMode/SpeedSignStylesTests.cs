using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>Which speed sign is chosen for a limit and a style (issue #829).</summary>
    public class SpeedSignStylesTests
    {
        /// <summary>The United States' signs, as the game ships them (core.europe-signs/signs/us.toml, #962).</summary>
        static readonly SpeedSignStyle UnitedStates = SignConventionsTests.Shipped().Get("us").Imperial;

        static float Kmh(double kmh) => RoadSpeedSteps.FromDisplay(kmh, UnitSystem.Metric);

        static float Mph(double mph) => RoadSpeedSteps.FromDisplay(mph, UnitSystem.Imperial);

        [TestCase(10)]
        [TestCase(50)]
        [TestCase(110)]
        [TestCase(130)]
        public void ViennaHasARingSignForEveryStepFromTenToOneThirty(int kmh)
        {
            Assert.That(SpeedSignStyles.Vienna.ModelFor(Kmh(kmh)), Is.EqualTo("core.europe-signs/speed-limit-" + kmh));
        }

        [Test]
        public void AnOffGridLimitHasNoSign()
        {
            Assert.That(SpeedSignStyles.Vienna.ModelFor(Kmh(45)), Is.Null);
            Assert.That(SpeedSignStyles.Vienna.ModelFor(Kmh(140)), Is.Null);
            Assert.That(UnitedStates.ModelFor(Kmh(50)), Is.Null, "31 mph");
        }

        [TestCase(5)]
        [TestCase(25)]
        [TestCase(55)]
        [TestCase(80)]
        public void TheAmericanStyleSignsMilesAnHour(int mph)
        {
            Assert.That(UnitedStates.ModelFor(Mph(mph)), Is.EqualTo("core.europe-signs/speed-limit-mph-" + mph));
        }

        [Test]
        public void EnteringALowerZoneGetsAPlateWhereTheStyleHasOne()
        {
            var others = new[] { Kmh(50f), Kmh(50f) };
            Assert.That(SpeedSignStyles.Vienna.ZoneModelFor(Kmh(30), others), Is.EqualTo("core.europe-signs/zone-30"));
            Assert.That(UnitedStates.ZoneModelFor(Mph(20), new[] { Mph(30) }), Is.Null, "the US style has no zone plates");
        }

        [Test]
        public void NoPlateWhereTheRoadIsNotTheLowestOrNotAZoneLimit()
        {
            Assert.That(SpeedSignStyles.Vienna.ZoneModelFor(Kmh(30), new[] { Kmh(20f), Kmh(50f) }), Is.Null, "leaving a slower zone");
            Assert.That(SpeedSignStyles.Vienna.ZoneModelFor(Kmh(30), new[] { Kmh(30f) }), Is.Null, "same limit");
            Assert.That(SpeedSignStyles.Vienna.ZoneModelFor(Kmh(80), new[] { Kmh(120f) }), Is.Null, "80 is not a zone limit");
            Assert.That(SpeedSignStyles.Vienna.ZoneModelFor(Kmh(30), new float[0]), Is.Null);
        }
    }
}
