using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>Station staff as pure functions (#1377, #1394): posts into jobs by the hours the lines call, staffed, unstaffed and closed, gates, assisted boarding, the budget.</summary>
    public class StationStaffingTests
    {
        GameSetup m_Setup;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            StationStaffRules.Current = null;
            StationPartCosts.Current = null;
        }

        [TearDown]
        public void TearDown()
        {
            GameSetup.Current = m_Setup;
            StationStaffRules.Current = null;
            StationPartCosts.Current = null;
        }

        static Timetable Day(int from, int to, int headway = 600)
        {
            var t = new Timetable();
            t.SetAllDays(new[] { new ServicePeriod(from, to, headway) });
            return t;
        }

        [Test]
        public void OpeningRunsFromHalfAnHourBeforeTheFirstCallToTheLast()
        {
            StationOpening o = StationStaffing.Opening(new[] { Day(6 * 60, 24 * 60) });
            Assert.That((o.WeekdayOpen, o.WeekdayClose), Is.EqualTo((5 * 60 + 30, 24 * 60)));
            Assert.That(o.HoursPerYear, Is.EqualTo(18.5 * 365).Within(0.01));
        }

        [Test]
        public void ManyLinesGiveTheEarliestAndTheLatest()
        {
            StationOpening o = StationStaffing.Opening(new[] { Day(7 * 60, 20 * 60), Day(5 * 60, 23 * 60) });
            Assert.That((o.WeekdayOpen, o.WeekdayClose), Is.EqualTo((4 * 60 + 30, 23 * 60)));
        }

        [Test]
        public void NoServiceIsNotOpen()
        {
            StationOpening o = StationStaffing.Opening(new Timetable[0]);
            Assert.That(o.Any, Is.False);
            Assert.That(o.HoursPerYear, Is.EqualTo(0));
            Assert.That(o.StaffHours().AlwaysOpen, Is.True);
        }

        [Test]
        public void ServiceAfterMidnightWrapsTheStaffHours()
        {
            OpeningHours h = StationStaffing.Opening(new[] { Day(18 * 60, 26 * 60) }).StaffHours();
            Assert.That(h.OpenMinute, Is.EqualTo(17 * 60 + 30));
            Assert.That(h.CloseMinute, Is.EqualTo(2 * 60));
            Assert.That(h.PastMidnight, Is.True);
        }

        [Test]
        public void ShortWeekendServiceOpensOnlyThoseDays()
        {
            var t = new Timetable();
            t.SetPeriods(ServiceDay.Weekday, new[] { new ServicePeriod(6 * 60, 22 * 60, 600) });
            t.SetPeriods(ServiceDay.Saturday, new[] { new ServicePeriod(8 * 60, 20 * 60, 900) });
            StationOpening o = StationStaffing.Opening(new[] { t });
            Assert.That(o.SundayClose, Is.EqualTo(0));
            OpeningHours h = o.StaffHours();
            Assert.That(h.OpensOn(0), Is.True);
            Assert.That(h.OpensOn(5), Is.True);
            Assert.That(h.OpensOn(6), Is.False);
        }

        static StationStaffInput Halt()
        {
            var i = new StationStaffInput { OpenAreaM2 = 160 * 4 };
            return i;
        }

        [Test]
        public void AHaltWithNothingOnItHasNoStaff()
        {
            StationOpening o = StationStaffing.Opening(new[] { Day(6 * 60, 24 * 60) });
            StationStaffPlan p = StationStaffing.Plan(Halt(), o);
            Assert.That(p.Staffed, Is.False);
            Assert.That(p.Jobs, Is.EqualTo(0), "a quarter of a cleaning post is no job");
        }

        [Test]
        public void AStaffPointStaffsTheStationAndTheJobsFollowTheHours()
        {
            StationOpening o = StationStaffing.Opening(new[] { Day(6 * 60, 24 * 60) });
            StationStaffInput i = Halt();
            i.Add(StationPartKeys.StaffPoint);
            StationStaffPlan p = StationStaffing.Plan(i, o);
            Assert.That(p.Staffed, Is.True);
            // One post and the cleaning's tenth for 18.5 h a day all year: 1.107 × 6752.5 h ÷ 1650 h = 4.5 jobs, rounded to 5.
            Assert.That(p.Posts, Is.EqualTo(1f + 640f / 6000f).Within(0.001f));
            Assert.That(p.Jobs, Is.EqualTo(5));
        }

        [Test]
        public void LongerHoursAndShorterFullTimeYearsHireMore()
        {
            StationStaffInput i = Halt();
            i.Add(StationPartKeys.StaffPoint);
            StationOpening day = StationStaffing.Opening(new[] { Day(6 * 60, 22 * 60) });
            StationOpening night = StationStaffing.Opening(new[] { Day(0, 24 * 60) });
            Assert.That(StationStaffing.Plan(i, night).Jobs, Is.GreaterThan(StationStaffing.Plan(i, day).Jobs));
            var rules = new StationStaffRules { FteHours = 1000 };
            Assert.That(StationStaffing.Plan(i, day, rules).Jobs, Is.GreaterThan(StationStaffing.Plan(i, day).Jobs));
        }

        [Test]
        public void GatePostsAreHiredOnlyWhereSomebodyIsOnDuty()
        {
            StationOpening o = StationStaffing.Opening(new[] { Day(6 * 60, 24 * 60) });
            StationStaffInput gates = Halt();
            gates.Add(StationPartKeys.TicketGate, 20);
            Assert.That(StationStaffing.Plan(gates, o).Posts, Is.LessThan(0.5f));
            gates.Add(StationPartKeys.StaffPoint);
            Assert.That(StationStaffing.Plan(gates, o).Posts, Is.EqualTo(1f + 20 * 0.1f + 640f / 6000f).Within(0.01f));
        }

        [Test]
        public void ABigStationHasAManager()
        {
            StationOpening o = StationStaffing.Opening(new[] { Day(6 * 60, 24 * 60) });
            StationStaffInput i = Halt();
            i.Add(StationPartKeys.StaffPoint);
            int without = StationStaffing.Plan(i, o).Jobs;
            i.Add(StationPartKeys.ControlRoom, 2);
            i.Add(StationPartKeys.TicketGate, 10);
            StationStaffPlan big = StationStaffing.Plan(i, o);
            Assert.That(big.Posts, Is.GreaterThanOrEqualTo(4f));
            Assert.That(big.Jobs, Is.GreaterThan(without + 4));
        }

        [Test]
        public void RidersAddCountersAndGuards()
        {
            StationOpening o = StationStaffing.Opening(new[] { Day(6 * 60, 24 * 60) });
            StationStaffInput i = Halt();
            i.Add(StationPartKeys.StaffPoint);
            float quiet = StationStaffing.Plan(i, o).Posts;
            i.PassengersPerDay = 60_000;
            Assert.That(StationStaffing.Plan(i, o).Posts, Is.EqualTo(quiet + 3f + 2f).Within(0.01f));
        }

        [Test]
        public void ContractCleaningIsUpkeepNotJobs()
        {
            StationOpening o = StationStaffing.Opening(new[] { Day(0, 24 * 60) });
            StationStaffInput i = new StationStaffInput { OpenAreaM2 = 60_000 };
            Assert.That(StationStaffing.Plan(i, o).Jobs, Is.GreaterThan(0));
            var rules = new StationStaffRules { ContractCleaning = true };
            StationStaffPlan p = StationStaffing.Plan(i, o, rules);
            Assert.That(p.Jobs, Is.EqualTo(0));
            Assert.That(p.ContractPosts, Is.EqualTo(10f).Within(0.01f));
            Assert.That(StationStaffing.ContractCleaningCents(p, 1_650_000), Is.EqualTo(16_500_000));
        }

        [Test]
        public void StaffedUnstaffedAndClosedUnderground()
        {
            StationOpening o = StationStaffing.Opening(new[] { Day(6 * 60, 24 * 60) });
            StationStaffInput staffed = Halt();
            staffed.Add(StationPartKeys.StaffPoint);
            StationStaffPlan on = StationStaffing.Plan(staffed, o);
            StationStaffPlan off = StationStaffing.Plan(Halt(), o);
            Assert.That(StationStaffing.State(on, -1, false, false, true), Is.EqualTo(StationStaffState.Staffed));
            Assert.That(StationStaffing.State(off, -1, false, false, true), Is.EqualTo(StationStaffState.Unstaffed));
            Assert.That(StationStaffing.State(off, -1, true, false, true), Is.EqualTo(StationStaffState.Closed));
            Assert.That(StationStaffing.State(off, -1, true, true, true), Is.EqualTo(StationStaffState.Unstaffed), "driverless with remote supervision stays open");
            Assert.That(StationStaffing.State(off, -1, true, false, false), Is.EqualTo(StationStaffState.None), "no line calls: nothing to judge");
        }

        [Test]
        public void NobodyHiredMeansUnstaffed()
        {
            StationOpening o = StationStaffing.Opening(new[] { Day(6 * 60, 24 * 60) });
            StationStaffInput i = Halt();
            i.Add(StationPartKeys.StaffPoint);
            StationStaffPlan p = StationStaffing.Plan(i, o);
            Assert.That(StationStaffing.State(p, 0, false, false, true), Is.EqualTo(StationStaffState.Unstaffed));
            Assert.That(StationStaffing.State(p, 2, false, false, true), Is.EqualTo(StationStaffState.Staffed));
        }

        [Test]
        public void OldStationsHireTheirFlatJobs()
        {
            Assert.That(StationStaffing.LegacyJobs(6, false), Is.EqualTo(6));
            Assert.That(StationStaffing.LegacyJobs(20, false), Is.EqualTo(20), "the tube's own");
            Assert.That(StationStaffing.LegacyJobs(0, true), Is.EqualTo(10), "an underground station's flat figure");
            Assert.That(StationStaffing.LegacyJobs(0, false), Is.EqualTo(0));
            Assert.That(StationStaffing.LegacyState(6, -1, false, false, true), Is.EqualTo(StationStaffState.Staffed));
            Assert.That(StationStaffing.LegacyState(10, 0, true, false, true), Is.EqualTo(StationStaffState.Unstaffed), "nobody could be hired, but an old station never closes");
        }

        [Test]
        public void GatesAreOpenWhenNobodyIsThereAndLiftsAlwaysWork()
        {
            Assert.That(StationStaffing.GatesChecked(StationStaffState.Staffed), Is.True);
            Assert.That(StationStaffing.GatesChecked(StationStaffState.Unstaffed), Is.False);
            Assert.That(StationStaffing.GatesChecked(StationStaffState.Closed), Is.False);
            Assert.That(StationStaffing.EvasionBonusBp, Is.GreaterThan(0));
            Assert.That(StationStaffing.LiftsNeedStaff, Is.False);
        }

        [Test]
        public void AssistedBoardingNeedsStaffOrTheTrainsCrew()
        {
            Assert.That(StationStaffing.AssistAvailable(StationStaffState.Staffed, false, false), Is.True);
            Assert.That(StationStaffing.AssistAvailable(StationStaffState.Unstaffed, true, true), Is.True);
            Assert.That(StationStaffing.AssistAvailable(StationStaffState.Unstaffed, true, false), Is.False);
            Assert.That(StationStaffing.AssistAvailable(StationStaffState.Unstaffed, false, true), Is.False, "a driver-only train cannot put out a ramp");
        }

        [Test]
        public void TheSkillMixSplitsTheJobs()
        {
            int[] posts = StationStaffing.Split(10);
            Assert.That(posts.Sum(), Is.EqualTo(10));
            Assert.That(posts[0], Is.EqualTo(5), "450 milli of ten rounds to the largest remainder");
            Assert.That(posts[3], Is.EqualTo(0));
        }

        [Test]
        public void EnergyFollowsPartsHoursAndArea()
        {
            StationOpening o = StationStaffing.Opening(new[] { Day(6 * 60, 24 * 60) });
            var over = new StationStaffInput { OpenAreaM2 = 1000, EnclosedAreaM2 = 500 };
            Assert.That(StationStaffing.EnergyKwhPerYear(over, o), Is.EqualTo(1000 * 20 + 500 * 100).Within(0.01));
            over.Underground = true;
            Assert.That(StationStaffing.EnergyKwhPerYear(over, o), Is.EqualTo(1500 * 200).Within(0.01));
            var hot = new StationStaffRules { CoolingFactorBp = 25_000 };
            Assert.That(StationStaffing.EnergyKwhPerYear(over, o, hot), Is.EqualTo(1500 * 200 * 2.5).Within(0.01));
            var lifts = new StationStaffInput();
            lifts.Add(StationPartKeys.Escalator, 2);
            double kwh = StationStaffing.EnergyKwhPerYear(lifts, o);
            Assert.That(kwh, Is.EqualTo(2 * 7 * o.HoursPerYear).Within(0.01), "an escalator runs all the time it is open");
        }

        [Test]
        public void TheBudgetIsUpkeepEnergyAndWages()
        {
            long month = StationBudget.MonthlyCents(1_200_000, 600_000, new[] { 1, 2 }, id => id * 1000L);
            Assert.That(month, Is.EqualTo(150_000 + 3000));
            Assert.That(StationBudget.MonthlyCents(1_200_000, 0, null, null), Is.EqualTo(100_000));
        }

        [Test]
        public void PostsCarryTheirOwnIdsAndSkills()
        {
            Assert.That(StationBudget.PostId(5), Is.EqualTo(StationBudget.PostIdBase + 5));
            Assert.That(StationBudget.PostId(5), Is.LessThan(1 << 27), "below the airports'");
            Assert.That(StationBudget.TryPost(7, new MapPoint(3, 4), 0, StationStaffing.DefaultHours, StationStaffRules.Current, out _), Is.False);
            Assert.That(StationBudget.TryPost(7, new MapPoint(3, 4), 10, StationStaffing.DefaultHours, StationStaffRules.Current, out PublicPost post), Is.True);
            Assert.That(post.Posts.Sum(), Is.EqualTo(10));
            Assert.That(post.Hours.IsSet, Is.True);
        }

        [Test]
        public void RulesCloneIndependently()
        {
            StationStaffRules a = new StationStaffRules();
            StationStaffRules b = a.Clone();
            b.SkillsMilli[0] = 1;
            Assert.That(a.SkillsMilli[0], Is.EqualTo(450));
        }

        /// <summary>#1519: the hours of a full-time job follow the country the railway is in.</summary>
        [Test]
        public void FullTimeHoursFollowTheCountry()
        {
            var rules = new StationStaffRules();
            rules.SetRegions(new[]
            {
                new StationStaffRegion { Key = "france", Countries = new[] { "FR" }, FteHours = 1550 },
                new StationStaffRegion { Key = "india", Countries = new[] { "IN" }, FteHours = 2300 },
            });
            Assert.That(rules.ForCountry("FR").FteHours, Is.EqualTo(1550));
            Assert.That(rules.ForCountry("ZZ"), Is.SameAs(rules), "in no region: the general figure");
            StationStaffRules.Current = rules;
            Assert.That(StationStaffRules.Current.FteHours, Is.EqualTo(1650));
            GameSetup.Current.RailCountry = "IN";
            Assert.That(StationStaffRules.Current.FteHours, Is.EqualTo(2300));
            GameSetup.Current.RailCountry = "FR";
            Assert.That(StationStaffRules.Current.FteHours, Is.EqualTo(1550), "follows a change of country");

            StationStaffInput i = Halt();
            i.Add(StationPartKeys.StaffPoint);
            i.Add(StationPartKeys.ControlRoom, 2);
            StationOpening o = StationStaffing.Opening(new[] { Day(6 * 60, 24 * 60) });
            Assert.That(StationStaffing.Plan(i, o, rules.ForCountry("FR")).Jobs, Is.GreaterThan(StationStaffing.Plan(i, o, rules.ForCountry("IN")).Jobs));
            Assert.That(() => rules.SetRegions(new[]
            {
                new StationStaffRegion { Key = "a", Countries = new[] { "FR" } }, new StationStaffRegion { Key = "b", Countries = new[] { "FR" } },
            }), Throws.ArgumentException, "a country in two regions");
        }

        /// <summary>#1519: contract cleaning costs the wages of the jobs its posts need.</summary>
        [Test]
        public void AContractCleaningPostCostsItsHoursAtTheBasicWage()
        {
            StationOpening o = StationStaffing.Opening(new[] { Day(0, 24 * 60) });
            var rules = new StationStaffRules { FteHours = 1000 };
            double jobs = o.HoursPerYear / 1000.0;
            Assert.That(StationStaffing.CleaningPostCentsPerYear(o, 150_000, rules), Is.EqualTo((long)System.Math.Round(jobs * 12 * 150_000)));
            Assert.That(StationStaffing.CleaningPostCentsPerYear(StationStaffing.Opening(new Timetable[0]), 150_000, rules), Is.EqualTo(0), "never open");
        }
    }
}
