using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>Tunnel rules by what runs inside, entrances, the pressure wave and upkeep (#1679).</summary>
    public class TunnelUsesTests
    {
        static float Inner(RailKind kind) =>
            TunnelProfiles.Rail(kind, 2, Electrification.None, RailRules.StandardGaugeMm, TunnelShape.Circular, TunnelLayout.TwinBore, 3000f, DigClass.SoftRock).InnerWidth;

        [Test]
        public void EveryUseHasRules()
        {
            TunnelUseRules[] rules = TunnelUses.Defaults();
            foreach (TunnelUse use in System.Enum.GetValues(typeof(TunnelUse)))
            {
                Assert.That(rules[(int)use], Is.Not.Null, use.ToString());
                Assert.That(rules[(int)use].UpkeepPerMetreYearCents, Is.GreaterThan(0), use.ToString());
                Assert.That(TunnelPortals.Allows(use, TunnelPortals.Suggested(new PortalSite { Use = use, Length = 5000f, SpeedKmh = 300f, FreeArea = 55f })), use.ToString());
            }
        }

        [Test]
        public void AVacuumTubesBoreIsSmallAndAMaglevsIsTheLargest()
        {
            Assert.That(Inner(RailKind.VacuumTube), Is.LessThan(8f));
            Assert.That(Inner(RailKind.Maglev), Is.GreaterThan(Inner(RailKind.HighSpeed) + 2f));
        }

        [TestCase(160f, 0f, 0f)]
        [TestCase(300f, 30f, 36f)]
        [TestCase(320f, 38f, 46f)]
        [TestCase(500f, 120f, 250f)]
        public void HoodsGrowWithSpeed(float kmh, float least, float most) =>
            Assert.That(PressureWave.HoodLength(TunnelUse.HighSpeed, kmh, PressureWave.ReferenceArea, 5000f), Is.InRange(least, most));

        [Test]
        public void TrainsSlowDownOnlyWithoutTheHoodTheyNeed()
        {
            float hood = PressureWave.HoodLength(TunnelUse.HighSpeed, 300f, 55f, 5000f);
            Assert.That(PressureWave.SafeSpeedKmh(TunnelUse.HighSpeed, hood, 55f, 5000f), Is.GreaterThanOrEqualTo(300f));
            Assert.That(PressureWave.SafeSpeedKmh(TunnelUse.HighSpeed, 0f, 55f, 5000f), Is.InRange(170f, 230f));
            Assert.That(PressureWave.SafeSpeedKmh(TunnelUse.VacuumTube, 0f, 10f, 5000f), Is.EqualTo(float.PositiveInfinity));
        }

        [Test]
        public void NoSpeedIsHeldBackWhereNoHoodWasAsked()
        {
            for (float area = 28f; area <= 132f; area += 4f)
            for (float length = 200f; length <= 3000f; length += 400f)
            for (float kmh = 100f; kmh <= 600f; kmh += 5f)
            {
                float hood = PressureWave.HoodLength(TunnelUse.Maglev, kmh, area, length);
                if (hood >= PressureWave.MaxHood) continue;
                Assert.That(PressureWave.SafeSpeedKmh(TunnelUse.Maglev, hood, area, length), Is.GreaterThanOrEqualTo(kmh), $"{kmh} km/h, {area} m², {length} m, hood {hood} m");
            }
        }

        [Test]
        public void EntrancesFollowTheLineAndTheGround()
        {
            TunnelPortalKind Of(TunnelUse use, float kmh, float slope = 0.1f, DigClass ground = DigClass.Soil, bool box = false, bool street = false) =>
                TunnelPortals.Suggested(new PortalSite { Use = use, SpeedKmh = kmh, Length = 5000f, FreeArea = 55f, GroundSlope = slope, Ground = ground, Box = box, InStreet = street });

            Assert.That(Of(TunnelUse.HighSpeed, 300f), Is.EqualTo(TunnelPortalKind.Hood));
            Assert.That(Of(TunnelUse.Maglev, 500f), Is.EqualTo(TunnelPortalKind.VentedHood));
            Assert.That(Of(TunnelUse.VacuumTube, 1000f), Is.EqualTo(TunnelPortalKind.TubeCollar));
            Assert.That(Of(TunnelUse.Tram, 50f, street: true), Is.EqualTo(TunnelPortalKind.StreetRamp));
            Assert.That(Of(TunnelUse.Metro, 90f, box: true), Is.EqualTo(TunnelPortalKind.OpenBox));
            Assert.That(Of(TunnelUse.Road, 100f), Is.EqualTo(TunnelPortalKind.DaylightScreens));
            Assert.That(Of(TunnelUse.Funicular, 36f, slope: 1.5f, ground: DigClass.HardRock), Is.EqualTo(TunnelPortalKind.CliffFace));
            Assert.That(Of(TunnelUse.MainLine, 120f, slope: 0.5f), Is.EqualTo(TunnelPortalKind.Sloped));
        }

        [Test]
        public void UpkeepOfRealTunnelsIsNearWhatTheyPay()
        {
            TunnelUseRules[] rules = TunnelUses.Defaults();

            // Gotthard base tunnel: 114 km of bore, some 130 trains a day in each; about CHF 35 million a year.
            var gotthard = new TunnelUpkeepBrief { Use = TunnelUse.MainLine, BoreLength = 114_000f, PerDay = 130, EquipmentCents = 114_000L * 400_000 };
            Assert.That(TunnelUpkeep.PerYearCents(gotthard, rules[(int)TunnelUse.MainLine]) / 1e8, Is.InRange(25.0, 50.0));

            // COST 345: €260 to €400 a metre of two-lane road tunnel a year.
            var road = new TunnelUpkeepBrief { Use = TunnelUse.Road, BoreLength = 1000f, PerDay = 15_000, EquipmentCents = 1000L * 600_000 };
            Assert.That(TunnelUpkeep.PerYearCents(road, rules[(int)TunnelUse.Road]) / 1000 / 100.0, Is.InRange(260.0, 400.0));
        }

        [Test]
        public void WaterTrafficAndAgeAllAdd()
        {
            TunnelUseRules rules = TunnelUses.Defaults()[(int)TunnelUse.Road];
            var t = new TunnelUpkeepBrief { Use = TunnelUse.Road, BoreLength = 2000f, PerDay = 5000, EquipmentCents = 800_000_000 };
            long plain = TunnelUpkeep.PerYearCents(t, rules);
            TunnelUpkeepBrief wet = t, busy = t, old = t;
            wet.UnderWaterShare = 0.5f;
            busy.PerDay = 20_000;
            old.EquipmentAge = 30;
            Assert.That(TunnelUpkeep.PerYearCents(wet, rules), Is.GreaterThan(plain));
            Assert.That(TunnelUpkeep.PerYearCents(busy, rules), Is.GreaterThan(plain));
            Assert.That(TunnelUpkeep.PerYearCents(old, rules), Is.GreaterThan(plain));
            Assert.That(TunnelUpkeep.RenewalDue(19.9, rules), Is.False);
            Assert.That(TunnelUpkeep.RenewalDue(20, rules), Is.True);
        }
    }
}
