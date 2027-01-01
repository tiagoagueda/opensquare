using System;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Sky;
using OpenSquare.Presentation.Audio;

namespace OpenSquare.Tests
{
    public class AmbienceRulesTests
    {
        [TestCase(CalendarPace.MonthPerHour)]
        [TestCase(CalendarPace.QuarterPerHour)]
        public void TheBirdsFollowTheSunShown(CalendarPace pace)
        {
            var street = new StreetClockAnchor();
            long start = GameCalendar.ToMilliseconds(2026, 6, 15, 12, 0);
            int perTick = GameCalendar.MsPerTick(pace);
            bool sang = false, slept = false, calendarDisagreed = false;
            // A full turn of the shown sky.
            for (ulong tick = 0; tick < StreetClockAnchor.LeapTicks; tick += 50)
            {
                long calendar = start + (long)tick * perTick;
                SkyNow sky = SkyNow.At(street.Shown(calendar, pace, tick), 38.7, -9.1, MapTimeZone.Utc);
                float birds = AmbienceRules.Birds(1f, (float)sky.Daylight), insects = AmbienceRules.Insects(1f, (float)sky.Daylight);
                if (sky.Sun.ElevationDegrees > 6.0)
                {
                    Assert.That(birds, Is.EqualTo(1f).Within(0.001f));
                    Assert.That(insects, Is.EqualTo(0f).Within(0.001f), "no crickets in daylight");
                    sang = true;
                    calendarDisagreed |= SkyNow.At(calendar, 38.7, -9.1, MapTimeZone.Utc).IsNight;
                }
                else if (sky.IsNight)
                {
                    Assert.That(birds, Is.EqualTo(0f).Within(0.001f), "no birds under a dark sky");
                    slept = true;
                }
            }

            Assert.That(sang && slept, "a day and a night were shown");
            Assert.That(calendarDisagreed, "by the calendar's hour it would have been night");
        }

        [TestCase(9, new[] { 4, 5, 3, 6, 2, 7, 1, 8, 0 })]
        [TestCase(4, new[] { 1, 2, 0, 3 })]
        public void TheListeningSquareIsTakenFromTheMiddle(int n, int[] expected)
        {
            var order = new int[n];
            for (int k = 0; k < n; k++) order[k] = AmbienceRules.MiddleFirst(k, n);
            Assert.That(order, Is.EqualTo(expected));
        }

        [Test]
        public void LowDownTheEarIsNearTheCamera()
        {
            // Standing on a beach, looking at a hill 3 km off.
            Assert.That(AmbienceRules.ListenShare(2f, 3000f) * 3000f, Is.LessThan(5f));
            Assert.That(AmbienceRules.ListenShare(-1f, 3000f), Is.EqualTo(0f));
            // The usual views, and from high up: where it looks.
            Assert.That(AmbienceRules.ListenShare(40f, 60f), Is.EqualTo(1f));
            Assert.That(AmbienceRules.ListenShare(500f, 3000f), Is.EqualTo(1f));
            Assert.That(AmbienceRules.ListenShare(10f, 0f), Is.EqualTo(1f), "straight down");
        }

        [Test]
        public void TheSurfCarriesAndGrowsWithTheWind()
        {
            Assert.That(AmbienceRules.SurfFrom(0f), Is.EqualTo(1f));
            Assert.That(AmbienceRules.SurfFrom(120f), Is.GreaterThan(0.2f), "further than the 40 m of the listening square");
            Assert.That(AmbienceRules.SurfFrom(400f), Is.LessThan(AmbienceRules.SurfFrom(240f)));
            Assert.That(AmbienceRules.SurfFrom(5000f), Is.EqualTo(0f));

            Assert.That(AmbienceRules.SurfInWind(0f), Is.EqualTo(0.5f));
            Assert.That(AmbienceRules.SurfInWind(20f), Is.EqualTo(1f));
            Assert.That(AmbienceRules.SurfInWind(float.NaN), Is.EqualTo(AmbienceRules.SurfInWind(4f)));
        }

        [Test]
        public void AWorksIsAsLoudAsItsWorkAndQuieterWhenShut()
        {
            float heavy = AmbienceRules.Works(3, 5000f, true, 1f);
            Assert.That(heavy, Is.EqualTo(1f));
            Assert.That(AmbienceRules.Works(1, 5000f, true, 1f), Is.LessThan(heavy));
            Assert.That(AmbienceRules.Works(1, 100f, true, 1f), Is.LessThan(AmbienceRules.Works(1, 5000f, true, 1f)), "a workshop");
            Assert.That(AmbienceRules.Works(1, 5000f, false, 1f), Is.InRange(0.01f, AmbienceRules.Works(1, 5000f, true, 1f) * 0.5f));
            Assert.That(AmbienceRules.Works(3, 5000f, true, 0f), Is.EqualTo(0f), "an outage shuts it");
            Assert.That(AmbienceRules.WorksFrom(0f), Is.EqualTo(1f));
            Assert.That(AmbienceRules.WorksFrom(AmbienceRules.WorksReach), Is.EqualTo(0f));
        }

        [Test]
        public void HoursHoldTheShownHour()
        {
            Assert.That(AmbienceRules.Open(7 * 60, 19 * 60, 12f), Is.True);
            Assert.That(AmbienceRules.Open(7 * 60, 19 * 60, 3f), Is.False);
            Assert.That(AmbienceRules.Open(21 * 60, 4 * 60, 23f), Is.True, "past midnight");
            Assert.That(AmbienceRules.Open(21 * 60, 4 * 60, 2f), Is.True);
            Assert.That(AmbienceRules.Open(21 * 60, 4 * 60, 12f), Is.False);
        }

        [Test]
        public void TunnelTrafficIsNotInTheHum()
        {
            Assert.That(HeardUnderground.OutOfTheStreets(-20f, 0f, 3f), Is.True);
            Assert.That(HeardUnderground.OutOfTheStreets(-1f, 0f, 3f), Is.False);
            Assert.That(HeardUnderground.OutOfTheStreets(12f, 0f, 3f), Is.False, "a viaduct");
        }
    }
}
