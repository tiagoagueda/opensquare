using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.People;
using OpenSquare.Core.Services;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Tests
{
    /// <summary>Weekly rest days per region (issue #773).</summary>
    public class RestDaysTests
    {
        const int Mon = 0, Tue = 1, Wed = 2, Thu = 3, Fri = 4, Sat = 5, Sun = 6;

        [TearDown]
        public void SaturdayAndSundayAgain() => RestDays.Reset();

        static int Day(int year, int month, int day) => (int)GameCalendar.DaysFromCivil(year, month, day);

        static WeekShape Week(int main, params int[] rest)
        {
            int mask = 0;
            foreach (int d in rest) mask |= 1 << d;
            return new WeekShape(mask, main);
        }

        static int[] Parts(WeekShape w)
        {
            var parts = new int[7];
            for (int d = 0; d < 7; d++) parts[d] = w.Part(d);
            return parts;
        }

        static int[] Nights(WeekShape w)
        {
            var parts = new int[7];
            for (int d = 0; d < 7; d++) parts[d] = w.NightPart(d);
            return parts;
        }

        [Test]
        public void WithSaturdayAndSundayEveryDayPlaysItself()
        {
            Assert.That(Parts(WeekShape.SaturdaySunday), Is.EqualTo(new[] { 0, 1, 2, 3, 4, 5, 6 }));
            Assert.That(Nights(WeekShape.SaturdaySunday), Is.EqualTo(new[] { 0, 1, 2, 3, 4, 5, 6 }));
        }

        [Test]
        public void OtherWeeksPlayTheSameParts()
        {
            // Monday to Sunday.
            Assert.That(Parts(Week(Fri, Fri, Sat)), Is.EqualTo(new[] { 1, 2, 3, 4, 6, 5, 0 }), "Sunday starts the week");
            Assert.That(Parts(Week(Sat, Fri, Sat)), Is.EqualTo(new[] { 1, 2, 3, 4, 5, 6, 0 }));
            Assert.That(Parts(Week(Fri, Fri)), Is.EqualTo(new[] { 2, 2, 3, 4, 6, 0, 1 }), "six working days");
            Assert.That(Parts(Week(Sun, Fri, Sat, Sun)), Is.EqualTo(new[] { 0, 1, 3, 4, 5, 5, 6 }), "a week of four days");
            Assert.That(Parts(Week(Fri, Fri, Sun)), Is.EqualTo(new[] { 0, 1, 3, 4, 6, 4, 5 }), "rest days apart");
            Assert.That(Nights(Week(Fri, Fri, Sat)), Is.EqualTo(new[] { 1, 2, 3, 4, 5, 6, 0 }), "out on Thursday and Friday nights");
        }

        [Test]
        public void RestDaysAreReadByName()
        {
            WeekShape w = WeekShape.Read(new[] { "friday", "Sat" }, null, out string bad);
            Assert.That(bad, Is.Null);
            Assert.That(w.Main, Is.EqualTo(Fri));
            Assert.That(WeekShape.Read(new[] { "saturday", "sunday" }, null, out _).Main, Is.EqualTo(Sun));
            Assert.That(WeekShape.Read(new[] { "friday", "saturday" }, "saturday", out _).Main, Is.EqualTo(Sat));
            Assert.That(WeekShape.Read(new[] { "freeday" }, null, out bad), Is.Null);
            Assert.That(bad, Does.Contain("freeday"));
            Assert.That(WeekShape.Read(new string[0], null, out bad), Is.Null);
            Assert.That(WeekShape.Read(new[] { "mon", "tue", "wed", "thu" }, null, out bad), Is.Null);
            Assert.That(WeekShape.Read(new[] { "friday" }, "sunday", out bad), Is.Null);
        }

        [Test]
        public void TheRulesetsCountryComesBeforeTheMaps()
        {
            var by = new System.Collections.Generic.Dictionary<string, WeekShape> { ["SA"] = Week(Fri, Fri, Sat), ["NP"] = Week(Sat, Sat) };
            RestDays.Set(null, by, null);
            Assert.That(RestDays.Current, Is.SameAs(WeekShape.SaturdaySunday));
            RestDays.SetMapCountry("sa");
            Assert.That(RestDays.Current.Main, Is.EqualTo(Fri));
            RestDays.Set(null, by, "NP");
            Assert.That(RestDays.Current.Main, Is.EqualTo(Sat));
            RestDays.Set(Week(Fri, Fri), by, "PT");
            Assert.That(RestDays.Current.RestMask, Is.EqualTo(1 << Fri), "the ruleset's default");
        }

        [Test]
        public void TheSimulationFollowsTheRegionsWeek()
        {
            int thursday = Day(2026, 6, 11), friday = Day(2026, 6, 12), saturday = Day(2026, 6, 13), sunday = Day(2026, 6, 14);
            Assert.That(Timetable.DayOf(friday), Is.EqualTo(ServiceDay.Weekday));
            RestDays.Set(Week(Fri, Fri, Sat), null, null);

            Assert.That(Timetable.DayOf(friday), Is.EqualTo(ServiceDay.Sunday));
            Assert.That(Timetable.DayOf(saturday), Is.EqualTo(ServiceDay.Saturday));
            Assert.That(Timetable.DayOf(sunday), Is.EqualTo(ServiceDay.Weekday));

            OpeningHours shop = OpeningHours.For(IndustryKind.Retail);
            Assert.That(shop.IsOpenAt((long)friday * GameCalendar.MsPerDay + 12 * GameCalendar.MsPerHour), Is.False);
            Assert.That(shop.IsOpenAt((long)sunday * GameCalendar.MsPerDay + 12 * GameCalendar.MsPerHour), Is.True);
            Assert.That(RestDays.Current.RealDays(OpeningHours.MondayToSaturday), Is.EqualTo(0x7F & ~(1 << Fri)));

            Assert.That(DemandModel.IsRestDay((long)friday * GameCalendar.MsPerDay), Is.True);
            Assert.That(DemandModel.IsRestDay((long)sunday * GameCalendar.MsPerDay), Is.False);

            HolidayDay day = PublicHolidayCalendar.Default.At(thursday);
            Assert.That(day.PartOf(Thu), Is.EqualTo(4));
            Assert.That(day.NightDayOfWeek(Thu), Is.EqualTo(4), "a night out before the rest days");
            Assert.That(PublicHolidayCalendar.Default.At(friday).NightDayOfWeek(Fri), Is.EqualTo(5));
            Assert.That(default(HolidayDay).PartOf(Thu), Is.EqualTo(Thu), "without a calendar a day is its own weekday");
        }

        [Test]
        public void AMatchOnSaturdaysIsHeldOnTheOnlyRestDay()
        {
            var match = new SportsEventSpec { DaysMask = 1 << Sat, Seats = 100 };
            int friday = Day(2026, 6, 12), saturday = Day(2026, 6, 13);
            Assert.That(SportsEvents.IsHeld(match, 1, 0, saturday), Is.True);
            RestDays.Set(Week(Fri, Fri), null, null);
            Assert.That(SportsEvents.IsHeld(match, 1, 0, friday), Is.True);
            Assert.That(SportsEvents.IsHeld(match, 1, 0, saturday), Is.False);
        }

        [Test]
        public void SubstituteDaysMoveOffTheRegionsRestDays()
        {
            // 12 June 2026 is a Friday, 13 June a Saturday.
            PublicHoliday friday = PublicHoliday.OnDate("F", 6, 12), saturday = PublicHoliday.OnDate("S", 6, 13);
            RestDays.Set(Week(Fri, Fri, Sat), null, null);
            Assert.That(friday.WithSubstitute(SubstituteRule.NextMonday).FallsOn(Day(2026, 6, 14)), Is.True, "the Sunday after");
            Assert.That(saturday.WithSubstitute(SubstituteRule.NextMonday).FallsOn(Day(2026, 6, 14)), Is.True);
            Assert.That(saturday.WithSubstitute(SubstituteRule.NextMonday).FallsOn(Day(2026, 6, 15)), Is.False);
            Assert.That(friday.WithSubstitute(SubstituteRule.NearestWeekday).FallsOn(Day(2026, 6, 11)), Is.True, "the Thursday before");
            Assert.That(friday.WithSubstitute(SubstituteRule.NearestWeekday).FallsOn(Day(2026, 6, 14)), Is.False);
            Assert.That(saturday.WithSubstitute(SubstituteRule.NearestWeekday).FallsOn(Day(2026, 6, 14)), Is.True);
            Assert.That(saturday.WithSubstitute(SubstituteRule.NearestWeekday).FallsOn(Day(2026, 6, 11)), Is.False);
        }

        [Test]
        public void HolidaysFollowTheCountry()
        {
            var c = new PublicHolidayCalendar(new[]
            {
                PublicHoliday.OnDate("New Year's Day", 1, 1).InCountries(null, new[] { "SA" }),
                PublicHoliday.OnDate("National Day", 9, 23, festival: true).InCountries(new[] { "SA" }),
            });
            int newYear = Day(2026, 1, 1), national = Day(2026, 9, 23);
            Assert.That(c.IsHoliday(newYear), Is.True, "no known country");
            Assert.That(c.On(national), Is.Null);
            int days = c.ServiceDaysPerYear()[0];
            RestDays.SetMapCountry("sa");
            Assert.That(c.IsHoliday(newYear), Is.False, "the answer kept is forgotten with the country");
            Assert.That(c.On(national).Festival, Is.True);
            RestDays.SetMapCountry("PT");
            Assert.That(c.On(national), Is.Null);
            Assert.That(c.ServiceDaysPerYear()[0], Is.EqualTo(days));
        }

        [Test]
        public void TheYearsTimetablesAreCountedForTheWeekInForce()
        {
            var none = new PublicHolidayCalendar(new PublicHoliday[0]);
            int[] usual = none.ServiceDaysPerYear();
            Assert.That(usual, Is.EqualTo(new[] { 261, 52, 52 }));
            RestDays.Set(Week(Fri, Fri), null, null);
            int[] sixDays = none.ServiceDaysPerYear();
            Assert.That(sixDays, Is.EqualTo(new[] { 313, 0, 52 }), "the same calendar, asked again");
        }
    }
}
