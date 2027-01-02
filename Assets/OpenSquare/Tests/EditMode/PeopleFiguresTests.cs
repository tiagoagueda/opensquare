using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Modding;
using OpenSquare.Core.People;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The figures of people by country (issue #1870): how <c>people/*.toml</c>
    /// is read and chosen from, and whether the life tables and the births give
    /// back what the figures say. Pure: runs in .NET too. The numbers here are
    /// the tests' own, near the countries'.
    /// </summary>
    public class PeopleFiguresTests
    {
        const string Tables = @"
[[source]]
id = ""test""
name = ""The tests' own""

[world]
life_expectancy = { v = [710, 760], source = ""test"", year = 2025 }
births = { v = [38, 115, 126, 95, 50, 17, 4], source = ""test"", year = 2025 }
natural_change = { v = [85], source = ""test"", year = 2025 }
religious = { v = [76], source = ""test"", year = 2020 }

[NG]
life_expectancy = { v = [543, 549], source = ""test"", year = 2025 }
births = { v = [85, 190, 230, 205, 130, 55, 20], source = ""test"", year = 2025 }
natural_change = { v = [212], source = ""test"", year = 2025 }
household_kinds = { v = [16, 7, 52, 9, 16], source = ""test"", year = 2018, stand_in = true }

[JP]
life_expectancy = { v = [819, 879], source = ""test"", year = 2025 }
births = { v = [2, 16, 70, 97, 49, 11, 0], source = ""test"", year = 2025 }
holidays = { v = [721, 831, 1225, 107], source = ""test"", year = 2025 }
";

        static PeopleCatalog Catalog(string text = Tables)
        {
            var errors = new List<string>();
            var catalog = new PeopleCatalog();
            catalog.Read("test", text, errors);
            Assert.That(errors, Is.Empty);
            return catalog;
        }

        [Test]
        public void TheKeysFillTheFiguresInOrder()
        {
            int next = PeopleFigures.First;
            foreach (PeopleKey key in PeopleKeys.All)
            {
                Assert.That(key.Offset, Is.EqualTo(next), key.Name);
                next += key.Length;
                Assert.That(PeopleKeys.Find(key.Name), Is.SameAs(key));
                Assert.That(key.Problem(key.Of(PeopleFigures.Default)), Is.Null, "the game's own " + key.Name);
            }

            Assert.That(next, Is.EqualTo(PeopleFigures.Count));
            Assert.That(System.Runtime.InteropServices.Marshal.SizeOf<PeopleFigures>(), Is.EqualTo(PeopleFigures.Count * sizeof(int)));

            // Each key's first and last number, by the fields' names.
            var f = new PeopleFigures();
            for (int i = 0; i < PeopleFigures.Count; i++) f[i] = i + 1;
            int First(string key) => PeopleKeys.Find(key).Offset + 1;
            int Last(string key) => PeopleKeys.Find(key).Offset + PeopleKeys.Find(key).Length;
            Assert.That(new[] { f.LifeMen, f.LifeWomen }, Is.EqualTo(new[] { First("life_expectancy"), Last("life_expectancy") }));
            Assert.That(new[] { f.Births15, f.Births45 }, Is.EqualTo(new[] { First("births"), Last("births") }));
            Assert.That(new[] { f.Ages0To14, f.Ages80Up }, Is.EqualTo(new[] { First("ages"), Last("ages") }));
            Assert.That(f.NaturalChange, Is.EqualTo(First("natural_change")));
            Assert.That(new[] { f.KindOnePerson, f.KindOther }, Is.EqualTo(new[] { First("household_kinds"), Last("household_kinds") }));
            Assert.That(new[] { f.Size1, f.Size6Up }, Is.EqualTo(new[] { First("household_sizes"), Last("household_sizes") }));
            Assert.That(f.HouseholdSize, Is.EqualTo(First("household_size")));
            Assert.That(new[] { f.SchoolStart, f.DegreeEnd }, Is.EqualTo(new[] { First("school_ages"), Last("school_ages") }));
            Assert.That(new[] { f.Tertiary25To34, f.None25To34 }, Is.EqualTo(new[] { First("education_25_34"), Last("education_25_34") }));
            Assert.That(new[] { f.Tertiary35To54, f.None35To54 }, Is.EqualTo(new[] { First("education_35_54"), Last("education_35_54") }));
            Assert.That(new[] { f.Tertiary55Up, f.None55Up }, Is.EqualTo(new[] { First("education_55_plus"), Last("education_55_plus") }));
            Assert.That(f.LeavingHome, Is.EqualTo(First("leaving_home")));
            Assert.That(new[] { f.RetirementMen, f.RetirementWomen }, Is.EqualTo(new[] { First("retirement"), Last("retirement") }));
            Assert.That(f.Religious, Is.EqualTo(First("religious")));
            Assert.That(f.HomesLivedIn, Is.EqualTo(First("homes_lived_in")));
            Assert.That(new[] { f.SummerFrom, f.YearEndTo }, Is.EqualTo(new[] { First("holidays"), Last("holidays") }));
        }

        [Test]
        public void ACountryIsFilledUpFromTheWorldAndThenFromTheGame()
        {
            PeopleCatalog catalog = Catalog();
            PeopleFigures nigeria = catalog.For("ng");
            Assert.That(nigeria.BuiltIn, Is.Zero);
            Assert.That(nigeria.Country, Is.EqualTo("NG"));
            Assert.That(nigeria.LifeMen, Is.EqualTo(543));
            Assert.That(nigeria.KindCoupleWithChildren, Is.EqualTo(52));
            Assert.That(nigeria.Religious, Is.EqualTo(76), "the world's");
            Assert.That(nigeria.HomesLivedIn, Is.EqualTo(PeopleFigures.Default.HomesLivedIn), "nobody's, so the game's");
            Assert.That(nigeria.SummerFrom, Is.Zero, "no holidays known");
            Assert.That(catalog.For("JP").SummerFrom, Is.EqualTo(721));

            // A country without a table, and an invented map: the world's.
            foreach (string place in new[] { "XX", "", null, "world", "WORLD" })
            {
                PeopleFigures world = catalog.For(place);
                Assert.That(world.Country, Is.Empty, place);
                Assert.That(world.BuiltIn, Is.Zero, place);
                Assert.That(new[] { world.LifeMen, world.Births25, world.NaturalChange }, Is.EqualTo(new[] { 710, 126, 85 }), place);
            }

            Assert.That(new PeopleCatalog().For("NG"), Is.EqualTo(PeopleFigures.Default), "no packages: the built-in ones");
        }

        [Test]
        public void ARulesetGoesOverTheCountryKeyByKey()
        {
            var rules = new PeopleTable();
            Assert.That(rules.Set("life_expectancy", new[] { 700, 750 }), Is.Null);
            PeopleFigures f = Catalog().For("NG", rules);
            Assert.That(new[] { f.LifeMen, f.LifeWomen }, Is.EqualTo(new[] { 700, 750 }));
            Assert.That(f.Births25, Is.EqualTo(230), "the rest is the country's");
            Assert.That(f.Country, Is.EqualTo("NG"));

            f = new PeopleCatalog().For("NG", rules);
            Assert.That(f.LifeMen, Is.EqualTo(700), "without any package too");
            Assert.That(f.BuiltIn, Is.Zero);
        }

        /// <summary>The kinds of homes are often an older count than the sizes, and disagree on people living alone.</summary>
        [Test]
        public void TheSizesSayHowManyLiveAlone()
        {
            PeopleCatalog catalog = Catalog(@"
[world]
household_kinds = { v = [20, 20, 30, 10, 20] }
household_sizes = { v = [20, 40, 25, 15] }

[AA]
household_kinds = { v = [10, 20, 50, 10, 10] }
household_sizes = { v = [25, 50, 20, 5] }

[BB]
household_kinds = { v = [40, 20, 25, 10, 5] }

[CC]
household_sizes = { v = [36, 44, 15, 5] }
");
            int[] Kinds(PeopleFigures f) => PeopleKeys.Find("household_kinds").Of(f);
            int[] Sizes(PeopleFigures f) => PeopleKeys.Find("household_sizes").Of(f);

            // Both: 75 shared as 20, 50, 10, 10 of 90 is 16.67, 41.67, 8.33, 8.33.
            Assert.That(Kinds(catalog.For("AA")), Is.EqualTo(new[] { 25, 17, 42, 8, 8 }));
            Assert.That(Sizes(catalog.For("AA")), Is.EqualTo(new[] { 25, 50, 20, 5 }));

            // One of the two: it stands, and the world's other one follows it.
            Assert.That(Kinds(catalog.For("BB")), Is.EqualTo(new[] { 40, 20, 25, 10, 5 }));
            Assert.That(Sizes(catalog.For("BB")), Is.EqualTo(new[] { 40, 30, 19, 11 }));
            Assert.That(Sizes(catalog.For("CC")), Is.EqualTo(new[] { 36, 44, 15, 5 }));
            Assert.That(Kinds(catalog.For("CC")), Is.EqualTo(new[] { 36, 16, 24, 8, 16 }));
            Assert.That(Kinds(catalog.For("XX")), Is.EqualTo(new[] { 20, 20, 30, 10, 20 }), "they agree already");

            // A ruleset's own kinds go over the country's sizes.
            var rules = new PeopleTable();
            Assert.That(rules.Set("household_kinds", new[] { 50, 20, 20, 5, 5 }), Is.Null);
            Assert.That(Kinds(catalog.For("AA", rules)), Is.EqualTo(new[] { 50, 20, 20, 5, 5 }));
            Assert.That(Sizes(catalog.For("AA", rules))[0], Is.EqualTo(50));
        }

        [Test]
        public void SharesStayWholeAndAHundredInAll()
        {
            foreach (int[] shares in new[] { new[] { 9, 24, 44, 8, 15 }, new[] { 100, 0, 0, 0, 0 }, new[] { 0, 0, 0, 0, 100 }, new[] { 1, 33, 33, 33 } })
            {
                for (int first = 0; first <= 100; first++)
                {
                    int[] result = PeopleTable.WithFirst(shares, first);
                    Assert.That(result[0], Is.EqualTo(first));
                    Assert.That(result.Sum(), Is.EqualTo(100));
                    Assert.That(result.Min(), Is.GreaterThanOrEqualTo(0));
                }
            }
        }

        /// <summary>A break may run over new year, the two may overlap or be one, and the second need not be in December.</summary>
        [TestCase("1215, 131, 1215, 131", 48, 1215, 131, 1214, 201, TestName = "OneBreakOverNewYearCountsOnce")]
        [TestCase("1201, 110, 105, 120", 51, 1201, 120, 1130, 121, TestName = "BreaksThatOverlapCountEachDayOnce")]
        [TestCase("601, 831, 205, 214", 102, 205, 831, 215, 531, TestName = "TheSecondBreakMayBeInFebruary")]
        [TestCase("701, 831, 1224, 102", 72, 1224, 102, 1223, 103, TestName = "TheSecondBreakMayRunOverNewYear")]
        public void SchoolBreaksAreReadAsDaysOfTheYear(string days, int count, int inside, int insideToo, int outside, int outsideToo)
        {
            PeopleFigures f = Catalog("[AA]\nholidays = { v = [" + days + "] }\n").For("AA");
            int closed = 0;
            for (var day = new DateTime(2025, 1, 1); day.Year == 2025; day = day.AddDays(1))
            {
                if (f.IsSchoolBreak(day.Month, day.Day)) closed++;
            }

            Assert.That(closed, Is.EqualTo(count));
            foreach (int date in new[] { inside, insideToo }) Assert.That(f.IsSchoolBreak(date / 100, date % 100), Is.True, date.ToString());
            foreach (int date in new[] { outside, outsideToo }) Assert.That(f.IsSchoolBreak(date / 100, date % 100), Is.False, date.ToString());
            Assert.That(f.Sound(), Is.EqualTo(f), "kept when a saved city is read");
        }

        [Test]
        public void UnknownHolidaysAreNoDays()
        {
            for (int month = 1; month <= 12; month++) Assert.That(PeopleFigures.Default.IsSchoolBreak(month, 1), Is.False);
        }

        [Test]
        public void ALaterPackageReplacesKeysNotCountries()
        {
            const string Manifest = "id = \"{0}\"\nname = \"{0}\"\nversion = \"1.0.0\"\n";
            ModPackage first = ModPackage.FromMemory(Manifest.Replace("{0}", "test.first"), new Dictionary<string, string> { ["people/all.toml"] = Tables });
            ModPackage second = ModPackage.FromMemory(Manifest.Replace("{0}", "test.second"), new Dictionary<string, string>
            {
                ["people/more.toml"] = "[NG]\nnatural_change = { v = [190] }\n\n[PT]\nreligious = { v = [85] }\n",
                ["other/people.toml"] = "not read",
            });
            var errors = new List<string>();
            PeopleCatalog catalog = PeopleCatalog.Load(new[] { first, second }, errors);
            Assert.That(errors, Is.Empty);
            Assert.That(catalog.Count, Is.EqualTo(4));
            Assert.That(catalog.For("NG").NaturalChange, Is.EqualTo(190));
            Assert.That(catalog.For("NG").LifeMen, Is.EqualTo(543));
            Assert.That(catalog.For("PT").Religious, Is.EqualTo(85));
        }

        [TestCase("life_expectancy = { v = [543] }", "2 whole numbers")]
        [TestCase("life_expectancy = { v = [54, 55] }", "300 to 1000")]
        [TestCase("life_expectancy = { v = [54.3, 55.1] }", "whole numbers")]
        [TestCase("life_expectancy = { source = \"x\" }", "whole numbers")]
        [TestCase("household_kinds = { v = [20, 20, 20, 20, 21] }", "100, not 101")]
        [TestCase("education_25_34 = { v = [50, 50, 1] }", "at most 100")]
        [TestCase("school_ages = { v = [6, 15, 15, 22] }", "rise")]
        [TestCase("holidays = { v = [701, 931, 1224, 101] }", "month * 100 + day")]
        [TestCase("lifespan = { v = [1] }", "unknown key")]
        public void WhatIsNotSoundIsLeftOutAndReported(string line, string why)
        {
            var errors = new List<string>();
            var catalog = new PeopleCatalog();
            catalog.Read("test", "[NG]\nreligious = { v = [95] }\n" + line + "\n", errors);
            Assert.That(errors.Count, Is.EqualTo(1));
            Assert.That(errors[0], Does.Contain(why).And.Contain("[NG]"));
            PeopleFigures expected = PeopleFigures.Default;
            expected.BuiltIn = 0;
            expected.Country = "NG";
            expected.Religious = 95;
            Assert.That(catalog.For("NG"), Is.EqualTo(expected), "the other key stands");
        }

        [Test]
        public void APlaceMustBeACountryOrTheWorld()
        {
            var errors = new List<string>();
            var catalog = new PeopleCatalog();
            catalog.Read("test", "[Nigeria]\nreligious = { v = [95] }\n\n[ng]\nreligious = { v = [95] }\n", errors);
            Assert.That(errors.Count, Is.EqualTo(2));
            Assert.That(catalog.Count, Is.Zero);
        }

        [Test]
        public void ADamagedFigureIsPutBack()
        {
            PeopleFigures f = Catalog().For("NG"), broken = f;
            Assert.That(f.Sound(), Is.EqualTo(f));
            broken.LifeWomen = int.MaxValue;
            broken.KindOther = -3;
            broken.CountryCode = 1 << 30;
            broken.BuiltIn = 9;
            PeopleFigures sound = broken.Sound();
            Assert.That(new[] { sound.LifeMen, sound.LifeWomen }, Is.EqualTo(new[] { 780, 835 }));
            Assert.That(sound.KindOnePerson, Is.EqualTo(PeopleFigures.Default.KindOnePerson));
            Assert.That(sound.CountryCode, Is.Zero);
            Assert.That(sound.BuiltIn, Is.EqualTo(1));
            Assert.That(sound.Births25, Is.EqualTo(230));
        }

        // ---------- Deaths ----------

        /// <summary>
        /// How long people live on average with the tables' daily chances: the share of a year's children in each health,
        /// followed day by day, month by month and birthday by birthday as <c>LifeCycle.Birthday</c> and
        /// <c>HouseholdMonthSystem.Health</c> move it, with the care of an ordinary place (60).
        /// </summary>
        static double YearsLived(int lifeTenths, out double firstYear, out double adults)
        {
            var health = new double[101];
            for (int h = 80; h <= 100; h++) health[h] = 1.0 / 21;
            double years = 0, at15 = 0, at60 = 0;
            firstYear = 0;
            for (int age = 0; age <= 115; age++)
            {
                int normal = Demography.ExpectedHealth(age);
                if (age > 0)
                {
                    var moved = new double[101];
                    for (int h = 1; h <= 100; h++)
                    {
                        for (int draw = -3; draw <= 3; draw++) moved[Math.Clamp(h + (normal - h) / 4 + draw, 1, 100)] += health[h] / 7;
                    }

                    health = moved;
                }

                if (age == 15) at15 = health.Sum();
                if (age == 60) at60 = health.Sum();
                uint daily = LifeTables.DailyDeath(lifeTenths, age);
                int target = Math.Min(100, normal + 2);
                for (int month = 0; month < 12; month++)
                {
                    double before = health.Sum();
                    var after = new double[101];
                    for (int h = 1; h <= 100; h++)
                    {
                        if (health[h] == 0) continue;
                        uint chance = Demography.Scale(daily, Demography.HealthMortalityPercent(h, age));
                        double left = health[h] * Math.Pow(1 - chance / 4294967296.0, 365.2425 / 12);
                        int to = h + Math.Sign(target - h);
                        after[h] += to == h ? left : left * 2 / 3;
                        if (to != h) after[to] += left / 3;
                    }

                    health = after;
                    years += (before + health.Sum()) / 24;
                }

                if (age == 0) firstYear = 1 - health.Sum();
            }

            adults = 1 - at60 / at15;
            return years;
        }

        [Test]
        public void PeopleLiveAsLongAsTheirCountrysFigureSays()
        {
            // Nigeria, South Africa, India, the world, Portugal, Japan; and every step between the tables.
            var lives = new List<int> { 543, 549, 628, 694, 707, 738, 710, 760, 797, 850, 819, 879 };
            for (int tenths = 350; tenths <= 950; tenths += 25) lives.Add(tenths);
            foreach (int tenths in lives)
            {
                Assert.That(YearsLived(tenths, out _, out _), Is.EqualTo(tenths / 10.0).Within(0.5), $"life expectancy {tenths / 10.0}");
            }
        }

        [Test]
        public void ShortLivesAreLostInChildhoodAndByAdultsNotOnlyInOldAge()
        {
            YearsLived(545, out double infantsNigeria, out double adultsNigeria);
            YearsLived(850, out double infantsJapan, out double adultsJapan);
            Assert.That(infantsNigeria, Is.InRange(0.06, 0.11));
            Assert.That(infantsJapan, Is.InRange(0.001, 0.005));
            Assert.That(adultsNigeria, Is.InRange(0.25, 0.38));
            Assert.That(adultsJapan, Is.InRange(0.02, 0.08));
        }

        [Test]
        public void TheTablesHoldPastTheirEnds()
        {
            Assert.That(LifeTables.DailyDeath(100, 30), Is.EqualTo(LifeTables.DailyDeath(350, 30)));
            Assert.That(LifeTables.DailyDeath(2000, 30), Is.EqualTo(LifeTables.DailyDeath(950, 30)));
            Assert.That(LifeTables.DailyDeath(800, 300), Is.EqualTo(LifeTables.DailyDeath(800, LifeTables.MaxAge)));
            Assert.That(LifeTables.DailyDeath(800, -1), Is.EqualTo(LifeTables.DailyDeath(800, 0)));
            for (int age = 0; age <= LifeTables.MaxAge; age++)
            {
                for (int tenths = 350; tenths < 950; tenths += 10)
                {
                    Assert.That(LifeTables.DailyDeath(tenths + 10, age), Is.LessThanOrEqualTo(LifeTables.DailyDeath(tenths, age)), $"age {age} at {tenths}");
                }
            }
        }

        // ---------- Births ----------

        [Test]
        public void EachAgeGroupHasItsBirths()
        {
            PeopleCatalog catalog = Catalog();
            foreach (string country in new[] { "NG", "JP", "XX" })
            {
                PeopleFigures f = catalog.For(country);
                int[] births = PeopleKeys.Find("births").Of(f);
                double children = 0;
                for (int g = 0; g < births.Length; g++)
                {
                    double sum = 0;
                    for (int age = 15 + g * 5; age < 20 + g * 5; age++) sum += BirthRates.Daily(f, age) / 4294967296.0 * 365.2425;
                    Assert.That(sum, Is.EqualTo(births[g] * 5 / 1000.0).Within(0.0005), $"{country}, group {g}");
                    children += sum;
                }

                Assert.That(children, Is.EqualTo(BirthRates.ChildrenPerWoman(f) / 100.0).Within(0.02), country);
                Assert.That(BirthRates.Daily(f, 14), Is.Zero);
                Assert.That(BirthRates.Daily(f, 50), Is.Zero);
            }

            Assert.That(BirthRates.Daily(catalog.For("JP"), 30), Is.GreaterThan(BirthRates.Daily(catalog.For("JP"), 21)));
        }

        [Test]
        public void LargeFamiliesDoNotStopAtTwo()
        {
            PeopleCatalog catalog = Catalog();
            Assert.That(BirthRates.ThirdChildPercent(catalog.For("NG")), Is.EqualTo(100));
            Assert.That(BirthRates.ThirdChildPercent(catalog.For("JP")), Is.EqualTo(60));
            Assert.That(BirthRates.ThirdChildPercent(PeopleFigures.Default), Is.EqualTo(60));
        }

        [Test]
        public void TheTownsBirthsAreTheCountrysWhateverItsFamilies()
        {
            // Women by age: with a partner and none, one, two or more children; alone; and daughters at home, who have none.
            foreach (string country in new[] { "NG", "JP" })
            {
                PeopleFigures f = Catalog().For(country);
                int third = BirthRates.ThirdChildPercent(f);
                foreach (int couples in new[] { 45, 65, 95 })
                {
                    long expected = 0, given = 0;
                    void Women(Action<uint, int> each)
                    {
                        for (int age = 15; age <= 49; age++)
                        {
                            for (int n = 0; n < 100; n++)
                            {
                                int family = n < couples ? BirthRates.FamilyPercent(true, n % 4, third) : n < couples + (100 - couples) / 2 ? BirthRates.FamilyPercent(false, n % 2, third) : 0;
                                each(BirthRates.Daily(f, age), family);
                            }
                        }
                    }

                    Women((daily, family) =>
                    {
                        expected += daily;
                        given += (long)daily * family / 100;
                    });
                    int balance = BirthRates.BalancePermille(expected, given);
                    long births = 0;
                    Women((daily, family) => births += BirthRates.Of(daily, family, balance, 100));
                    Assert.That(births, Is.EqualTo(expected).Within(expected * 0.01), $"{country}, {couples} % with a partner");
                }
            }

            Assert.That(BirthRates.BalancePermille(0, 0), Is.EqualTo(1000));
            Assert.That(BirthRates.BalancePermille(100, 0), Is.EqualTo(1000));
            Assert.That(BirthRates.BalancePermille(100, 1), Is.EqualTo(BirthRates.MaxBalance));
            Assert.That(BirthRates.BalancePermille(1, 100), Is.EqualTo(BirthRates.MinBalance));
            Assert.That(BirthRates.Of(1000, 135, 1000, 0), Is.Zero);
        }
    }
}
