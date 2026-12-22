using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Chronicle;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Sky;

namespace OpenSquare.Tests
{
    /// <summary>Day and night at their own speed (#711), the timelapse (#712), firms that need help (#753) and out-commuters shown (#682). Plain C#.</summary>
    public class SimLaneTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        // ---------- #711 ----------

        [TestCase(CalendarPace.DayPerHour)]
        [TestCase(CalendarPace.WeekPerHour)]
        public void SlowPacesKeepTheCalendarsOwnHour(CalendarPace pace)
        {
            Assert.That(StreetClock.IsDecoupled(pace), Is.False);
            long ms = Start + 5 * GameCalendar.MsPerHour;
            Assert.That(StreetClock.ShownMs(ms, pace, 12345, StreetClock.FirstHourMs), Is.EqualTo(ms));
        }

        [TestCase(CalendarPace.MonthPerHour)]
        [TestCase(CalendarPace.QuarterPerHour)]
        public void FastPacesTurnTheStreetDayAtItsOwnSpeed(CalendarPace pace)
        {
            Assert.That(StreetClock.IsDecoupled(pace), Is.True);
            int perDay = (int)(StreetClock.StreetDaySeconds * SimConstants.TicksPerSecond);
            long a = StreetClock.StreetMsOfDay(0, StreetClock.FirstHourMs);
            Assert.That(a, Is.EqualTo(StreetClock.FirstHourMs));
            Assert.That(StreetClock.StreetMsOfDay((ulong)perDay, StreetClock.FirstHourMs), Is.EqualTo(a), "one street day later it is the same hour");
            long half = StreetClock.StreetMsOfDay((ulong)(perDay / 2), StreetClock.FirstHourMs);
            Assert.That(half, Is.EqualTo((StreetClock.FirstHourMs + GameCalendar.MsPerDay / 2) % GameCalendar.MsPerDay));
        }

        [Test]
        public void TheStreetHourDoesNotJumpWhenTheCalendarDayChanges()
        {
            // Month pace: the calendar crosses midnight every two minutes; the street hour must carry on smoothly.
            long msPerTick = GameCalendar.MsPerTick(CalendarPace.MonthPerHour);
            long last = -1;
            long lastHour = -1;
            long cal = Start;
            for (ulong tick = 0; tick < 20_000; tick++, cal += msPerTick)
            {
                long shown = StreetClock.ShownMs(cal, CalendarPace.MonthPerHour, tick, StreetClock.FirstHourMs);
                long hour = shown % GameCalendar.MsPerDay;
                Assert.That(GameCalendar.DayNumber(shown), Is.EqualTo(GameCalendar.DayNumber(cal)), "the date is the calendar's");
                if (lastHour >= 0)
                {
                    long step = (hour - lastHour + GameCalendar.MsPerDay) % GameCalendar.MsPerDay;
                    Assert.That(step, Is.LessThan(GameCalendar.MsPerHour / 4), "the hour moves a little each tick, never jumps");
                }

                last = shown;
                lastHour = hour;
            }

            Assert.That(last, Is.GreaterThan(0));
        }

        [TestCase(0UL, 12L)]
        [TestCase(123_457UL, 12L)]
        [TestCase(9_876_543UL, 10L)]
        [TestCase(9_876_543UL, 0L)]
        [TestCase(77UL, 23L)]
        public void AnAskedTimeTurnsTheStreetClockToThatHour(ulong tick, long hour)
        {
            // -ostime at the fast paces: a loaded town's tick puts the street clock anywhere, so its start is turned to the hour asked for.
            long asked = hour * GameCalendar.MsPerHour;
            long start = StreetClock.StartFor(tick, asked);
            Assert.That(start, Is.InRange(0L, GameCalendar.MsPerDay - 1));
            Assert.That(StreetClock.StreetMsOfDay(tick, start), Is.EqualTo(asked));
            long cal = Start + 3 * GameCalendar.MsPerDay + 17 * GameCalendar.MsPerHour;
            long shown = StreetClock.ShownMs(cal, CalendarPace.QuarterPerHour, tick, start);
            Assert.That(shown % GameCalendar.MsPerDay, Is.EqualTo(asked), "the sky shows the asked hour");
            Assert.That(GameCalendar.DayNumber(shown), Is.EqualTo(GameCalendar.DayNumber(cal)), "on the calendar's day");
        }

        [Test]
        public void ALoadedSaveWithALargeTickStartsAtItsCalendarHour()
        {
            // #711, anchored: a scenario town saved after a long build carries a tick that alone would put the street clock at night.
            var anchor = new StreetClockAnchor();
            ulong tick = 987_654_321UL;
            long cal = Start + 40 * GameCalendar.MsPerDay + 16 * GameCalendar.MsPerHour + 10 * GameCalendar.MsPerMinute;
            long shown = anchor.Shown(cal, CalendarPace.QuarterPerHour, tick);
            Assert.That(shown, Is.EqualTo(cal), "it opens at the top bar's hour");
            Assert.That(StreetClock.ShownMs(cal, CalendarPace.QuarterPerHour, tick, StreetClock.FirstHourMs), Is.Not.EqualTo(cal), "the tick alone would not");

            // Then it runs its own day: half a street day later it is half a day on, whatever the calendar did.
            ulong half = (ulong)(StreetClock.StreetDaySeconds * SimConstants.TicksPerSecond / 2);
            long later = cal + 3 * GameCalendar.MsPerDay;
            long hour = anchor.Shown(later, CalendarPace.QuarterPerHour, tick + half) % GameCalendar.MsPerDay;
            Assert.That(hour, Is.EqualTo((cal % GameCalendar.MsPerDay + GameCalendar.MsPerDay / 2) % GameCalendar.MsPerDay));
        }

        [TestCase(CalendarPace.DayPerHour)]
        [TestCase(CalendarPace.MonthPerHour)]
        [TestCase(CalendarPace.QuarterPerHour)]
        public void ANewGamesCalendarAndStreetClockBothReadEight(CalendarPace pace)
        {
            // #711: a new game's calendar starts at 08:00 on 1 January, so the first view is in daylight and the sky agrees with the top bar.
            long start = new OpenSquare.Core.Setup.GameSetup().StartCalendarMs;
            Assert.That(GameCalendar.ToDate(start), Is.EqualTo(new CalendarDate(2026, 1, 1, 8, 0)));
            long shown = new StreetClockAnchor().Shown(start, pace, 0);
            Assert.That(shown % GameCalendar.MsPerDay, Is.EqualTo(8 * GameCalendar.MsPerHour), "the street clock opens at the calendar's hour");
        }

        [Test]
        public void TurningToAFastPaceStartsTheStreetClockAtTheCalendarsHour()
        {
            var anchor = new StreetClockAnchor();
            long cal = Start + 9 * GameCalendar.MsPerHour;
            Assert.That(anchor.Shown(cal, CalendarPace.DayPerHour, 1000), Is.EqualTo(cal), "a slow pace shows the calendar");
            long cal2 = cal + 5 * GameCalendar.MsPerHour + 20 * GameCalendar.MsPerMinute;
            Assert.That(anchor.Shown(cal2, CalendarPace.MonthPerHour, 2000), Is.EqualTo(cal2), "turned fast, it starts where the calendar is");
            Assert.That(anchor.Shown(cal2 + GameCalendar.MsPerDay, CalendarPace.QuarterPerHour, 2001) % GameCalendar.MsPerDay,
                Is.EqualTo(cal2 % GameCalendar.MsPerDay).Within(GameCalendar.MsPerMinute), "from one fast pace to another it carries on");

            // Another game opened in the same world (its tick runs backwards, or leaps): anchored again.
            long other = Start + 13 * GameCalendar.MsPerHour;
            Assert.That(anchor.Shown(other, CalendarPace.MonthPerHour, 5), Is.EqualTo(other));
            long leapt = other + 2 * GameCalendar.MsPerHour;
            Assert.That(anchor.Shown(leapt, CalendarPace.MonthPerHour, 5 + StreetClockAnchor.LeapTicks + 1), Is.EqualTo(leapt));

            // -ostime turns it to the hour asked for.
            anchor.Anchor(77, 12 * GameCalendar.MsPerHour);
            Assert.That(anchor.Shown(leapt, CalendarPace.MonthPerHour, 77) % GameCalendar.MsPerDay, Is.EqualTo(12 * GameCalendar.MsPerHour));
        }

        [Test]
        public void ADayAtMonthPaceIsLongerThanTheCalendarDay()
        {
            Assert.That(StreetClock.CalendarDaySeconds(CalendarPace.MonthPerHour), Is.EqualTo(120.0).Within(1e-9));
            Assert.That(StreetClock.StreetDaySeconds, Is.GreaterThan(StreetClock.CalendarDaySeconds(CalendarPace.MonthPerHour)));
        }

        // ---------- #712 ----------

        static void Observe(CityGrowth g, int month, params (float x, float z)[] buildings)
        {
            g.Observe(month, buildings.Select(b => b.x).ToArray(), buildings.Select(b => b.z).ToArray(), buildings.Length, SimConstants.MapSizeMetres);
        }

        [Test]
        public void TheCityGrowsFrameByFrame()
        {
            var g = new CityGrowth();
            Observe(g, 100, (0f, 0f));
            Observe(g, 101, (0f, 0f), (500f, 500f));
            Observe(g, 102, (0f, 0f), (500f, 500f), (-1500f, 200f));
            Assert.That(g.Months.Select(m => m.Cells), Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(g.Months.Select(m => m.Buildings), Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(g.CellsBuiltBy(99), Is.EqualTo(0), "before the first snapshot nothing stood");
            Assert.That(g.CellsBuiltBy(100), Is.EqualTo(1));
            Assert.That(g.CellsBuiltBy(101), Is.EqualTo(2));
            Assert.That(g.CellsBuiltBy(102), Is.EqualTo(3));
            int far = CityGrowth.CellOf(-1500f, 200f, SimConstants.MapSizeMetres);
            Assert.That(g.FirstMonth(far), Is.EqualTo(102));
            Assert.That(g.IsBuilt(far, 101), Is.False);
            Assert.That(g.Frame(101).Count(b => b), Is.EqualTo(2));
        }

        [Test]
        public void AMonthIsRecordedOnceAndInOrder()
        {
            var g = new CityGrowth();
            Observe(g, 50, (0f, 0f));
            Observe(g, 50, (100f, 100f));
            Observe(g, 49, (100f, 100f));
            Assert.That(g.Months.Count, Is.EqualTo(1));
            Assert.That(g.CellsBuiltBy(50), Is.EqualTo(1));
        }

        [Test]
        public void PointsOffTheMapAreKeptOnItsEdge()
        {
            Assert.That(CityGrowth.CellOf(-99999f, -99999f, 4000f), Is.EqualTo(0));
            Assert.That(CityGrowth.CellOf(99999f, 99999f, 4000f), Is.EqualTo(CityGrowth.Size * CityGrowth.Size - 1));
        }

        [Test]
        public void TheTimelapseIsSavedWhole()
        {
            var g = new CityGrowth();
            Observe(g, 300, (10f, 10f));
            Observe(g, 301, (10f, 10f), (900f, -300f));
            var ms = new MemoryStream();
            g.Write(new BinaryWriter(ms));
            var back = new CityGrowth();
            back.Read(new BinaryReader(new MemoryStream(ms.ToArray())));
            Assert.That(back.Months.Select(m => (m.Month, m.Cells, m.Buildings)), Is.EqualTo(g.Months.Select(m => (m.Month, m.Cells, m.Buildings))));
            Assert.That(back.Frame(301), Is.EqualTo(g.Frame(301)));
            Assert.That(back.MonthAt(0f), Is.EqualTo(300));
            Assert.That(back.MonthAt(1f), Is.EqualTo(301));
        }

        [Test]
        public void ADamagedTimelapseIsRefused()
        {
            var ms = new MemoryStream();
            var o = new BinaryWriter(ms);
            o.Write(CityGrowth.Version);
            o.Write(CityGrowth.Size + 1);
            Assert.Throws<InvalidDataException>(() => new CityGrowth().Read(new BinaryReader(new MemoryStream(ms.ToArray()))));

            ms = new MemoryStream();
            o = new BinaryWriter(ms);
            o.Write(CityGrowth.Version);
            o.Write(CityGrowth.Size);
            for (int c = 0; c < CityGrowth.Size * CityGrowth.Size; c++) o.Write((ushort)0);
            o.Write(int.MaxValue);
            Assert.Throws<InvalidDataException>(() => new CityGrowth().Read(new BinaryReader(new MemoryStream(ms.ToArray()))));
        }

        [Test]
        public void ItKeepsOnlyTheLastTwelveHundredMonths()
        {
            var g = new CityGrowth();
            for (int m = 1; m <= CityGrowth.MaxMonths + 10; m++) Observe(g, m, (0f, 0f));
            Assert.That(g.Months.Count, Is.EqualTo(CityGrowth.MaxMonths));
            Assert.That(g.Months[0].Month, Is.EqualTo(11));
        }

        // ---------- #753 and #682 ----------

        static GoodsCatalog Catalog()
        {
            var c = new GoodsCatalog();
            c.Add(new GoodDef { Id = "grain", Sector = GoodSector.Primary, Cargo = CargoClass.Bulk, WorldPriceCents = 230_00 });
            var farm = new IndustryDef { Id = "farm", LandUse = "agricultural", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 3 };
            farm.Outputs.Add(new GoodRate(0, 1000));
            c.Add(farm);
            return c;
        }

        static EconomyWorld World(int households, out ExternalRegion town)
        {
            var connections = new FixedConnections();
            var services = new EconomyServices { Households = new SyntheticHouseholds(households, new MapPoint(0, 0), 1500, 7), Sites = new VirtualSites(), Connections = connections };
            var w = new EconomyWorld(Catalog(), new FixedFiscalRules(), services, 7, Start);
            town = w.AddRegion(new ExternalRegion { Name = "Town", Kind = RegionKind.Neighbour, Population = 100_000 });
            connections.Set(new[] { new ExternalLinkView { Id = 1, Mode = TransportMode.Road, Position = new MapPoint(-3000, 0), RegionId = town.Id } });
            return w;
        }

        static Firm Farm(EconomyWorld w)
        {
            ((VirtualSites)w.Services.Sites).TryFindSite("agricultural", 0, 100, null, new MapPoint(100, 0), out FirmSite site);
            return w.Found(w.Catalog.Industry("farm"), site);
        }

        [Test]
        public void AFirmWithoutWorkersIsShortAndNobodyIsLooking()
        {
            EconomyWorld w = World(0, out _);
            Firm f = Farm(w);
            List<FirmNeed> needs = w.FirmsInNeed();
            Assert.That(needs.Count, Is.EqualTo(1));
            Assert.That(needs[0].Firm, Is.SameAs(f));
            Assert.That(needs[0].Kind, Is.EqualTo(FirmNeedKind.Workers));
            Assert.That(needs[0].Skill, Is.EqualTo(SkillLevel.Basic));
            Assert.That(needs[0].Missing, Is.EqualTo(3));
            Assert.That(needs[0].Help, Is.EqualTo(FirmHelp.NoOneLooking));
        }

        [Test]
        public void AFullyStaffedFirmNeedsNothing()
        {
            EconomyWorld w = World(0, out _);
            Firm f = Farm(w);
            for (int i = 0; i < 3; i++) f.Employees.Add(new Employee { PersonId = -100 - i, HouseholdId = -1, Skill = SkillLevel.Basic, RegionId = -1 });
            Assert.That(w.FirmsInNeed(), Is.Empty);
        }

        [Test]
        public void SeekersWhoCannotReachItAreAnotherHelp()
        {
            EconomyWorld w = World(0, out _);
            Farm(w);
            w.Labour[(int)SkillLevel.Basic].Seekers = 12;
            Assert.That(w.FirmsInNeed().Single().Help, Is.EqualTo(FirmHelp.OutOfReach));
        }

        [Test]
        public void AnOutageAndUnsoldGoodsAreListedToo()
        {
            EconomyWorld w = World(0, out _);
            Firm f = Farm(w);
            for (int i = 0; i < 3; i++) f.Employees.Add(new Employee { PersonId = -100 - i, HouseholdId = -1, Skill = SkillLevel.Basic, RegionId = -1 });
            f.Hindered = "no power";
            Assert.That(w.FirmsInNeed().Select(n => n.Kind), Is.EqualTo(new[] { FirmNeedKind.Utilities }));

            f.Hindered = null;
            f.Stock[0] = 100_000_000;
            Assert.That(w.FirmsInNeed(), Is.Empty, "a firm still finding its feet is not judged");
            f.FoundedMs = Start - 60L * GameCalendar.MsPerDay;
            FirmNeed need = w.FirmsInNeed().Single();
            Assert.That(need.Kind, Is.EqualTo(FirmNeedKind.Buyers));
            Assert.That(need.Help, Is.EqualTo(FirmHelp.FreightLinks));
        }

        [Test]
        public void TheWorstShortfallComesFirstAndTheListIsCapped()
        {
            EconomyWorld w = World(0, out _);
            Firm a = Farm(w);
            Firm b = Farm(w);
            a.Employees.Add(new Employee { PersonId = -1, HouseholdId = -1, Skill = SkillLevel.Basic, RegionId = -1 });
            List<FirmNeed> needs = w.FirmsInNeed();
            Assert.That(needs[0].Firm, Is.SameAs(b), "three missing before two");
            Assert.That(w.FirmsInNeed(1).Count, Is.EqualTo(1));
        }

        [Test]
        public void OutCommutersAreCountedByRegionWithTheirPay()
        {
            EconomyWorld w = World(400, out ExternalRegion town);
            long now = w.NowMs;
            for (int h = 0; h < 24; h++) w.Step(now += EconomyMath.MsPerHour);
            List<OutCommuterRegion> regions = w.OutCommutersByRegion();
            Assert.That(w.OutsideJobs.Count, Is.GreaterThan(0));
            Assert.That(regions.Count, Is.EqualTo(1));
            Assert.That(regions[0].RegionId, Is.EqualTo(town.Id));
            Assert.That(regions[0].Workers, Is.EqualTo(w.OutsideJobs.Count));
            Assert.That(regions[0].BySkill.Sum(), Is.EqualTo(regions[0].Workers));
            Assert.That(regions[0].MonthlyWagesCents, Is.EqualTo(w.OutsideJobs.MonthlyWagesCents));
        }

        [Test]
        public void NobodyWorkingOutsideGivesAnEmptyList()
        {
            Assert.That(World(0, out _).OutCommutersByRegion(), Is.Empty);
        }
    }
}
