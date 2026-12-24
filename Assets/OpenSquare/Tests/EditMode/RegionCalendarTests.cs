using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Festivities;
using OpenSquare.Core.People;
using OpenSquare.Core.Regions;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The region calendars of festive lights and city events (issues #761, #785):
    /// which days an entry holds, what a file may say, which calendar a place takes,
    /// and the shipped ones (core.festive). Pure: runs in .NET too.
    /// </summary>
    public class RegionCalendarTests
    {
        RegionCalendars m_Before;

        [SetUp]
        public void KeepTheGamesCalendars() => m_Before = RegionCalendars.Current;

        [TearDown]
        public void PutThemBack()
        {
            RegionCalendars.Use(m_Before);
            RegionCalendars.Force(string.Empty);
            FestiveLighting.Set(FestiveMode.Auto);
            RestDays.Reset();
        }

        static int Day(int year, int month, int day) => (int)GameCalendar.DaysFromCivil(year, month, day);

        static RegionCalendar Parse(string text, out List<string> errors)
        {
            errors = new List<string>();
            return RegionCalendar.Parse("pack", "calendars/test.toml", text, errors);
        }

        /// <summary>The days of one festive period written with <paramref name="when"/>.</summary>
        static CalendarDays Days(string when)
        {
            RegionCalendar c = Parse("id = \"t\"\n[[festive]]\nname = \"N\"\nstrings = \"p/s-\"\n" + when + "\n", out List<string> errors);
            Assert.That(errors, Is.Empty);
            return c.Festive.Single().Days;
        }

        static string Refused(string text)
        {
            Assert.That(Parse(text, out List<string> errors), Is.Null, text);
            Assert.That(errors.Count, Is.EqualTo(1));
            return errors[0];
        }

        [Test]
        public void AStretchMayRunOverTheNewYear()
        {
            CalendarDays d = Days("from = \"12-01\"\nto = \"01-06\"");
            foreach (int day in new[] { Day(2026, 12, 1), Day(2026, 12, 31), Day(2027, 1, 1), Day(2027, 1, 6) }) Assert.That(d.Holds(day, false, null), Is.True);
            foreach (int day in new[] { Day(2026, 11, 30), Day(2027, 1, 7), Day(2026, 7, 1) }) Assert.That(d.Holds(day, false, null), Is.False);

            CalendarDays spring = Days("from = \"03-25\"\nto = \"04-10\"");
            Assert.That(spring.Holds(Day(2026, 4, 10), false, null), Is.True);
            Assert.That(spring.Holds(Day(2026, 4, 11), false, null), Is.False);
        }

        [Test]
        public void MovingFeastsCarryTheirLengths()
        {
            CalendarDays carnival = Days("easter = -47\ndays = 2"); // Shrove Tuesday 2026: 17 February, Easter being 5 April
            Assert.That(carnival.Holds(Day(2026, 2, 17), false, null) && carnival.Holds(Day(2026, 2, 18), false, null), Is.True);
            Assert.That(carnival.Holds(Day(2026, 2, 16), false, null) || carnival.Holds(Day(2026, 2, 19), false, null), Is.False);

            CalendarDays newYear = Days("chinese_new_year = -7\ndays = 8"); // 17 February 2026
            Assert.That(newYear.Holds(Day(2026, 2, 10), false, null) && newYear.Holds(Day(2026, 2, 17), false, null), Is.True);
            Assert.That(newYear.Holds(Day(2026, 2, 18), false, null), Is.False);

            CalendarDays diwali = Days("diwali = 0"); // 8 November 2026
            Assert.That(diwali.Holds(Day(2026, 11, 8), false, null), Is.True);
            Assert.That(diwali.Holds(Day(2026, 11, 9), false, null), Is.False);
        }

        [Test]
        public void WeeklyDaysFollowTheRegionsWeek()
        {
            CalendarDays d = Days("day = \"main_rest\"");
            Assert.That(d.Holds(Day(2026, 10, 4), false, null), Is.True, "a Sunday");
            Assert.That(d.Holds(Day(2026, 10, 2), false, null), Is.False);
            RestDays.Set(new WeekShape((1 << 4) | (1 << 5), 4), null, null); // Friday and Saturday, Friday the main one
            Assert.That(d.Holds(Day(2026, 10, 4), false, null), Is.False);
            Assert.That(d.Holds(Day(2026, 10, 2), false, null), Is.True, "a Friday");
        }

        [Test]
        public void EveryOtherWeekIsOneOfTwo()
        {
            CalendarDays d = Days("day = \"other_rest\"\nevery_weeks = 2");
            int saturday = Day(2026, 10, 3);
            Assert.That(d.Holds(saturday, false, null), Is.Not.EqualTo(d.Holds(saturday + 7, false, null)));
            Assert.That(d.Holds(saturday, false, null), Is.EqualTo(d.Holds(saturday + 14, false, null)));
        }

        [Test]
        public void SeasonsTurnRoundSouthOfTheEquator()
        {
            Assert.That(CalendarDays.FirstMonth(YearSeason.Spring, false), Is.EqualTo(3));
            Assert.That(CalendarDays.FirstMonth(YearSeason.Spring, true), Is.EqualTo(9));
            Assert.That(CalendarDays.FirstMonth(YearSeason.Summer, true), Is.EqualTo(12));
            Assert.That(CalendarDays.FirstMonth(YearSeason.Winter, true), Is.EqualTo(6));

            CalendarDays run = Days("day = \"main_rest\"\nseason = \"spring\"\nweek_of_season = 6");
            var north = Enumerable.Range(Day(2026, 1, 1), 365).Where(day => run.Holds(day, false, null)).ToList();
            var south = Enumerable.Range(Day(2026, 1, 1), 365).Where(day => run.Holds(day, true, null)).ToList();
            Assert.That(north, Is.EqualTo(new[] { Day(2026, 4, 5) }), "one Sunday, 35 to 41 days into March");
            Assert.That(south, Is.EqualTo(new[] { Day(2026, 10, 11) }));

            // Winter runs over the new year.
            CalendarDays winter = Days("day = \"any\"\nseason = \"winter\"");
            Assert.That(winter.Holds(Day(2026, 12, 1), false, null) && winter.Holds(Day(2027, 2, 28), false, null), Is.True);
            Assert.That(winter.Holds(Day(2026, 11, 30), false, null) || winter.Holds(Day(2027, 3, 1), false, null), Is.False);
        }

        [Test]
        public void TheRulesetsFestivalsAreHeldWithTheDaysBeforeThem()
        {
            var holidays = new PublicHolidayCalendar(new[] { PublicHoliday.OnDate("Fair", 6, 24, festival: true), PublicHoliday.OnDate("Quiet", 5, 1) });
            CalendarDays d = Days("on = \"festivals\"\nbefore = 3");
            Assert.That(d.Holds(Day(2026, 6, 21), false, holidays) && d.Holds(Day(2026, 6, 24), false, holidays), Is.True);
            Assert.That(d.Holds(Day(2026, 6, 20), false, holidays) || d.Holds(Day(2026, 6, 25), false, holidays), Is.False);
            Assert.That(d.Holds(Day(2026, 5, 1), false, holidays), Is.False, "not a festival");
            Assert.That(d.Holds(Day(2026, 6, 24), false, null), Is.False);
        }

        [Test]
        public void AFileIsRefusedForWhatItCannotSay()
        {
            const string Lights = "id = \"t\"\n[[festive]]\nname = \"N\"\n";
            Assert.That(Refused("id = \"Bad Id\"\n"), Does.Contain("'id'"));
            Assert.That(Refused("id = \"t\"\ncolour = 1\n"), Does.Contain("colour"));
            Assert.That(Refused("id = \"t\"\ncountries = [\"Portugal\"]\n"), Does.Contain("Portugal"));
            Assert.That(Refused(Lights + "strings = \"p/s-\"\n"), Does.Contain("when it is"));
            Assert.That(Refused(Lights + "date = \"02-30\"\nstrings = \"p/s-\"\n"), Does.Contain("date"));
            Assert.That(Refused(Lights + "date = \"12-01\"\n"), Does.Contain("motifs"));
            Assert.That(Refused(Lights + "date = \"12-01\"\nmotifs = [\"star\"]\n"), Does.Contain("full asset ids"));
            Assert.That(Refused(Lights + "day = \"sunday\"\nstrings = \"p/s-\"\n"), Does.Contain("main_rest"));
            Assert.That(Refused(Lights + "day = \"rest\"\nweek_of_season = 2\nstrings = \"p/s-\"\n"), Does.Contain("season"));

            const string Event = "id = \"t\"\n[[event]]\nid = \"e\"\nname = \"E\"\nday = \"rest\"\n";
            Assert.That(Refused(Event + "kind = \"opera\"\nstart = \"10:00\"\n"), Does.Contain("kind"));
            Assert.That(Refused(Event + "kind = \"market\"\nstart = \"25:00\"\n"), Does.Contain("start"));
            Assert.That(Refused(Event + "kind = \"market\"\nstart = \"20:00\"\nhours = 8\n"), Does.Contain("02:00"));
            Assert.That(Refused(Event + "kind = \"race\"\nstart = \"10:00\"\n"), Does.Contain("route"));
            Assert.That(Refused(Event + "kind = \"market\"\nstart = \"10:00\"\nplaces = [\"church\"]\n"), Does.Contain("places"));
            Assert.That(Refused(Event + "kind = \"market\"\nstart = \"10:00\"\n[[event]]\nid = \"e\"\nname = \"E\"\nday = \"rest\"\nkind = \"market\"\nstart = \"10:00\"\n"), Does.Contain("twice"));
        }

        [Test]
        public void ARegionsEventTakesThePlaceOfTheWorldsWithItsId()
        {
            const string Event = "[[event]]\nid = \"{0}\"\nname = \"{1}\"\nkind = \"market\"\nday = \"rest\"\nstart = \"10:00\"\n";
            var errors = new List<string>();
            var all = new RegionCalendars();
            all.Add(RegionCalendar.Parse("core.festive", "w", "id = \"world\"\n[[festive]]\nname = \"Lights\"\ndate = \"12-01\"\nstrings = \"p/s-\"\n"
                + string.Format(Event, "market", "Market") + string.Format(Event, "fair", "Fair"), errors));
            all.Add(RegionCalendar.Parse("pack", "r", "id = \"r\"\n" + string.Format(Event, "market", "Night market") + string.Format(Event, "kites", "Kites"), errors));
            Assert.That(errors, Is.Empty);
            RegionCalendars.Use(all);
            RegionCalendars.Force(string.Empty);
            Assert.That(RegionCalendars.Events.Select(e => e.Name), Is.EqualTo(new[] { "Market", "Fair" }));
            int version = RegionCalendars.Version;
            RegionCalendars.Force("pack/r");
            Assert.That(RegionCalendars.Version, Is.Not.EqualTo(version));
            Assert.That(RegionCalendars.Events.Select(e => e.Name), Is.EqualTo(new[] { "Night market", "Fair", "Kites" }));
            Assert.That(RegionCalendars.FindEvent("kites").Name, Is.EqualTo("Kites"));
            Assert.That(RegionCalendars.FindEvent("opera"), Is.Null);
            Assert.That(RegionCalendars.FestiveOn(Day(2026, 12, 1), false).Name, Is.EqualTo("Lights"), "one with no lights of its own hangs the world's");
            RegionCalendars.Force("pack/gone");
            Assert.That(RegionCalendars.InForce.Id, Is.EqualTo(RegionCalendars.WorldId));
        }

        [Test]
        public void APlaceTakesItsCountrysCalendarElseTheOneThatListsItElseItsRegions()
        {
            var errors = new List<string>();
            var kits = new RegionKitCatalog();
            string Kit(string id, string calendar) => $"id = \"{id}\"\nname = \"{id}\"\nregion = \"middle-east\"\ncountries = [\"{id.ToUpperInvariant()}\"]\n" + (calendar == null ? "" : $"calendar = \"{calendar}\"\n");
            kits.Add(RegionKit.Parse("a", Kit("aa", "p/one"), errors));
            kits.Add(RegionKit.Parse("b", Kit("bb", "p/one"), errors));
            kits.Add(RegionKit.Parse("c", Kit("cc", null), errors));
            var all = new RegionCalendars();
            all.Add(RegionCalendar.Parse("p", "one", "id = \"one\"\n", errors));
            all.Add(RegionCalendar.Parse("p", "two", "id = \"two\"\ncountries = [\"KW\", \"CC\"]\n", errors));
            Assert.That(errors, Is.Empty);
            var region = new[] { "middle-east" };
            Assert.That(all.For(kits, "AA", region), Is.EqualTo("p/one"));
            Assert.That(all.For(kits, "CC", region), Is.Empty, "a kit that names none keeps the world's, whoever lists its country");
            Assert.That(all.For(kits, "kw", region), Is.EqualTo("p/two"));
            Assert.That(all.For(kits, "QA", region), Is.EqualTo("p/one"), "the one most of the region's kits name");
            Assert.That(all.For(kits, null, null), Is.Empty);
            Assert.That(all.For(null, "ZZ", region), Is.Empty);
        }

        // ---------- The shipped calendars ----------

        static string Packages()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string packages = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(packages)) return packages;
                }
            }

            Assert.Fail("the repository's packages were not found");
            return null;
        }

        static List<RegionCalendar> Shipped()
        {
            var errors = new List<string>();
            List<RegionCalendar> all = Directory.GetFiles(Path.Combine(Packages(), "core.festive", "calendars"), "*.toml").OrderBy(f => f, System.StringComparer.Ordinal)
                .Select(f => RegionCalendar.Parse("core.festive", Path.GetFileName(f), File.ReadAllText(f), errors)).ToList();
            Assert.That(errors, Is.Empty);
            return all;
        }

        [Test]
        public void TheShippedCalendarsAreSoundAndNameTheGamesLights()
        {
            List<RegionCalendar> all = Shipped();
            Assert.That(all.Select(c => c.Id), Has.Member(RegionCalendars.WorldId));
            foreach (RegionCalendar c in all)
            {
                Assert.That(c.Festive, Is.Not.Empty, c.Id);
                foreach (FestivePeriod p in c.Festive)
                {
                    foreach (string motif in p.Motifs) Assert.That(FestiveLighting.Motifs, Has.Member(motif), c.Id);
                    if (p.Strings.Length > 0) Assert.That(FestiveLighting.Strings, Has.Member(p.Strings), c.Id);
                }
            }

            List<string> countries = all.SelectMany(c => c.Countries).ToList();
            Assert.That(countries, Is.Unique, "a country is in one calendar");
        }

        [Test]
        public void EveryKitsCalendarIsShipped()
        {
            var ids = new HashSet<string>(Shipped().Select(c => c.Id));
            int named = 0;
            foreach (string file in Directory.GetFiles(Packages(), "*.toml", SearchOption.AllDirectories).Where(f => Path.GetFileName(Path.GetDirectoryName(f)) == "regions"))
            {
                var errors = new List<string>();
                RegionKit kit = RegionKit.Parse(file, File.ReadAllText(file), errors);
                Assert.That(errors, Is.Empty, file);
                if (kit.Calendar.Length == 0) continue;
                named++;
                Assert.That(ids, Has.Member(kit.Calendar), file);
            }

            Assert.That(named, Is.GreaterThan(30));
        }

        /// <summary>Every motif and every string of every span is in the package (Tools/assets/festive_lights.py writes them).</summary>
        [Test]
        public void TheLightsModelsAreShipped()
        {
            var models = new List<string>(FestiveLighting.Motifs);
            foreach (string prefix in FestiveLighting.Strings)
            {
                foreach (int span in FestiveLighting.Spans) models.Add(FestiveLighting.StringModel(prefix, span));
            }

            foreach (string model in models)
            {
                string[] parts = model.Split('/');
                Assert.That(File.Exists(Path.Combine(Packages(), parts[0], "assets", parts[1], "asset.toml")), Is.True, model);
            }
        }

        // ---------- The lights ----------

        [Test]
        public void TheLightsHangByTheCalendarOrAsThePlayerSays()
        {
            var all = new RegionCalendars();
            foreach (RegionCalendar c in Shipped()) all.Add(c);
            RegionCalendars.Use(all);
            RegionCalendars.Force(string.Empty);
            var none = new PublicHolidayCalendar(new PublicHoliday[0]);
            int christmas = Day(2026, 12, 24), march = Day(2026, 3, 3);
            Assert.That(FestiveLighting.Now(christmas, false, none).Name, Is.EqualTo("Christmas lights"));
            Assert.That(FestiveLighting.Now(march, false, none), Is.Null);
            FestiveLighting.Set(FestiveMode.On);
            Assert.That(FestiveLighting.Now(march, false, none).Name, Is.EqualTo("Christmas lights"), "the next that comes");
            FestiveLighting.Set(FestiveMode.Off);
            Assert.That(FestiveLighting.Now(christmas, false, none), Is.Null);
            FestiveLighting.Set(FestiveMode.Auto);
            RegionCalendars.Force("core.festive/india");
            Assert.That(FestiveLighting.Now(Day(2026, 11, 8), false, none).Name, Is.EqualTo("Diwali lights"));
        }

        [Test]
        public void AStringSpansTheCarriagewayFromTheStreet()
        {
            Assert.That(FestiveLighting.SpanFor(7f, 12f), Is.EqualTo(10));
            Assert.That(FestiveLighting.SpanFor(14f, 24f), Is.EqualTo(16));
            Assert.That(FestiveLighting.SpanFor(28f, 36f), Is.EqualTo(30));
            Assert.That(FestiveLighting.SpanFor(6f, 8f), Is.EqualTo(0), "no room for its posts");
            Assert.That(FestiveLighting.SpanFor(40f, 60f), Is.EqualTo(0), "too wide");
            Assert.That(FestiveLighting.StringModel("core.festive/bunting-", 16), Is.EqualTo("core.festive/bunting-16"));
            Assert.That(FestiveLighting.StringModel(string.Empty, 16), Is.Empty);
            var motifs = new[] { "a", "b", "c" };
            Assert.That(Enumerable.Range(0, 4).Select(i => FestiveLighting.MotifAt(motifs, 1, i)), Is.EqualTo(new[] { "b", "c", "a", "b" }));
            Assert.That(FestiveLighting.MotifAt(motifs, int.MinValue, 0), Is.Not.Empty);
            Assert.That(FestiveLighting.MotifAt(null, 0, 0), Is.Empty);
        }
    }
}
