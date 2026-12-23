using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Concession contracts (issue #243): rent, the service standard, renewal and buying one out;
    /// M13 decision 6: a contract lapses unless the mayor renews it, and a project concession of one facility.
    /// </summary>
    public class UtilityConcessionsTests
    {
        static readonly long Signed = GameCalendar.ToMilliseconds(2026, 3, 10, 12);

        static long MonthsAfter(int months)
        {
            CalendarDate d = GameCalendar.ToDate(Signed);
            int m = d.Month - 1 + months;
            return GameCalendar.ToMilliseconds(d.Year + m / 12, m % 12 + 1, 1, 6);
        }

        [Test]
        public void AContractKeepsTheTermsItWasSignedUnder()
        {
            var terms = new ConcessionTerms { TermYears = 20, RentBp = 700, ServiceTargetBp = 9_000 };
            ConcessionContract c = UtilityConcessions.Sign(UtilityLayer.WaterDistribution, terms, Signed);
            terms.RentBp = 0;
            Assert.That(c.RentBp, Is.EqualTo(700));
            Assert.That(c.ServiceTargetBp, Is.EqualTo(9_000));
            Assert.That(c.EndsMonth - c.SignedMonth, Is.EqualTo(20 * 12));
            Assert.That(UtilityConcessions.MonthsLeft(c, Signed), Is.EqualTo(240));

            ConcessionContract own = UtilityConcessions.Sign(UtilityLayer.WaterDistribution, terms, Signed, rentBp: 250);
            Assert.That(own.RentBp, Is.EqualTo(250), "a layer's own rent wins over the ruleset's");
        }

        [Test]
        public void TheRentIsAShareOfTheMonthsBilling()
        {
            ConcessionContract c = UtilityConcessions.Sign(UtilityLayer.PowerLowVoltage, new ConcessionTerms { RentBp = 500 }, Signed);
            Assert.That(UtilityConcessions.Due(c, Signed), Is.False, "nothing to settle in the month it was signed");
            Assert.That(UtilityConcessions.Due(c, MonthsAfter(1)), Is.True);

            ConcessionMonth m = UtilityConcessions.Settle(ref c, 1_000_000_00, 10_000, MonthsAfter(1));
            Assert.That(m.RentCents, Is.EqualTo(50_000_00));
            Assert.That(m.PenaltyCents, Is.Zero);
            Assert.That(m.Breach, Is.False);
            Assert.That(c.RentPaidCents, Is.EqualTo(50_000_00));
            Assert.That(UtilityConcessions.Due(c, MonthsAfter(1)), Is.False, "a month is settled once");
            Assert.That(UtilityConcessions.Due(c, MonthsAfter(2)), Is.True);
        }

        [Test]
        public void AMonthBelowTheStandardIsPenalisedAndLongBreachesAreDefault()
        {
            var terms = new ConcessionTerms { RentBp = 0, ServiceTargetBp = 9_500, PenaltyBp = 1_000, DefaultMonths = 3, CompensationBp = 1_000 };
            ConcessionContract c = UtilityConcessions.Sign(UtilityLayer.WaterDistribution, terms, Signed);

            ConcessionMonth m = UtilityConcessions.Settle(ref c, 200_000_00, UtilityConcessions.ServedBp(90, 100), MonthsAfter(1));
            Assert.That(m.Breach, Is.True);
            Assert.That(m.PenaltyCents, Is.EqualTo(20_000_00));
            Assert.That(m.RentCents, Is.Zero);
            Assert.That(UtilityConcessions.Compensation(c, MonthsAfter(1)), Is.GreaterThan(0), "one bad month is not default");

            UtilityConcessions.Settle(ref c, 200_000_00, 9_000, MonthsAfter(2));
            UtilityConcessions.Settle(ref c, 200_000_00, 9_000, MonthsAfter(3));
            Assert.That(c.InDefault, Is.True);
            Assert.That(UtilityConcessions.Compensation(c, MonthsAfter(3)), Is.Zero, "the city ends a contract in default for nothing");

            UtilityConcessions.Settle(ref c, 200_000_00, 9_900, MonthsAfter(4));
            Assert.That(c.BreachMonths, Is.Zero, "a good month clears the run");
            Assert.That(c.PenaltiesPaidCents, Is.EqualTo(3 * 20_000_00));
        }

        [Test]
        public void BuyingOutPaysTheLostMarginForEveryMonthLeft()
        {
            ConcessionContract c = UtilityConcessions.Sign(UtilityLayer.SewageCollection, new ConcessionTerms { TermYears = 10, CompensationBp = 1_000 }, Signed);
            UtilityConcessions.Settle(ref c, 100_000_00, 10_000, MonthsAfter(1));
            long left = UtilityConcessions.MonthsLeft(c, MonthsAfter(1));
            Assert.That(left, Is.EqualTo(119));
            Assert.That(UtilityConcessions.Compensation(c, MonthsAfter(1)), Is.EqualTo(left * 10_000_00));
            Assert.That(UtilityConcessions.Compensation(c, MonthsAfter(200)), Is.Zero, "nothing once the term is over");
        }

        [Test]
        public void AtTheEndOfTheTermItIsRenewedOrReturns()
        {
            ConcessionContract renewing = UtilityConcessions.Sign(UtilityLayer.PowerLowVoltage, new ConcessionTerms { TermYears = 1, Renew = true }, Signed);
            Assert.That(renewing.Renew, Is.False, "a new contract lapses unless the mayor renews it");
            Assert.That(UtilityConcessions.MayRenew(renewing), Is.True);
            renewing.Renew = true;
            ConcessionContract returning = UtilityConcessions.Sign(UtilityLayer.PowerLowVoltage, new ConcessionTerms { TermYears = 1, Renew = false }, Signed);
            returning.Renew = true;
            Assert.That(UtilityConcessions.MayRenew(returning), Is.False, "the terms do not allow renewal");
            ConcessionMonth last = default, lastBack = default;
            for (int month = 1; month <= 12; month++)
            {
                last = UtilityConcessions.Settle(ref renewing, 1_000_00, 10_000, MonthsAfter(month));
                lastBack = UtilityConcessions.Settle(ref returning, 1_000_00, 10_000, MonthsAfter(month));
                if (month < 12)
                {
                    Assert.That(last.Renewed || last.Expired || lastBack.Expired, Is.False, $"month {month} is within the term");
                }
            }

            Assert.That(last.Renewed, Is.True);
            Assert.That(renewing.Renewals, Is.EqualTo(1));
            Assert.That(renewing.EndsMonth - renewing.SignedMonth, Is.EqualTo(12));
            Assert.That(renewing.Renew, Is.False, "the next term lapses too unless renewed again");
            Assert.That(lastBack.Expired, Is.True);

            ConcessionContract lapsing = UtilityConcessions.Sign(UtilityLayer.PowerLowVoltage, new ConcessionTerms { TermYears = 1, Renew = true }, Signed);
            ConcessionMonth lapsed = default;
            for (int month = 1; month <= 12; month++) lapsed = UtilityConcessions.Settle(ref lapsing, 1_000_00, 10_000, MonthsAfter(month));
            Assert.That(lapsed.Expired, Is.True, "not renewed: the service comes back to the city");

            ConcessionContract failing = UtilityConcessions.Sign(UtilityLayer.PowerLowVoltage, new ConcessionTerms { TermYears = 1, Renew = true, DefaultMonths = 2 }, Signed);
            failing.Renew = true;
            ConcessionMonth end = default;
            for (int month = 1; month <= 12; month++) end = UtilityConcessions.Settle(ref failing, 1_000_00, 0, MonthsAfter(month));
            Assert.That(end.Expired, Is.True, "a concessionaire in default is not renewed");
        }

        [Test]
        public void AYearBeforeTheEndAContractNotRenewedSaysSo()
        {
            ConcessionContract c = UtilityConcessions.Sign(UtilityLayer.WaterDistribution, new ConcessionTerms { TermYears = 3 }, Signed);
            int warned = 0, at = 0;
            for (int month = 1; month <= 36; month++)
            {
                if (UtilityConcessions.Settle(ref c, 1_000_00, 10_000, MonthsAfter(month)).YearLeft)
                {
                    warned++;
                    at = month;
                }
            }

            Assert.That(warned, Is.EqualTo(1), "said once");
            Assert.That(at, Is.EqualTo(24), "twelve months before the end");

            ConcessionContract renewed = UtilityConcessions.Sign(UtilityLayer.WaterDistribution, new ConcessionTerms { TermYears = 3 }, Signed);
            renewed.Renew = true;
            bool any = false;
            for (int month = 1; month <= 30; month++) any |= UtilityConcessions.Settle(ref renewed, 1_000_00, 10_000, MonthsAfter(month)).YearLeft;
            Assert.That(any, Is.False, "nothing to say about a contract that is renewed");
        }

        [Test]
        public void AProjectIsPaidForByAMonthlyFeeAndIsTheCitysAtTheEnd()
        {
            var terms = new ConcessionTerms { ProjectTermYears = 10, ProjectMarginBp = 2_000, CompensationBp = 1_000, RentBp = 900 };
            ConcessionContract p = UtilityConcessions.SignProject(UtilityLayer.PowerGeneration, 77, 1_200_000_00, terms, Signed);
            Assert.That(p.IsProject, Is.True);
            Assert.That(p.EndsMonth - p.SignedMonth, Is.EqualTo(120));
            Assert.That(p.FeeCents, Is.EqualTo(12_000_00), "1.2 M and a fifth more, over 120 months");
            Assert.That(p.RentBp, Is.Zero, "a project pays no rent");
            Assert.That(UtilityConcessions.MayRenew(p), Is.False, "a project is not renewed");
            Assert.That(UtilityConcessions.Compensation(p, Signed), Is.EqualTo(1_320_000_00), "bought back at once: what it cost, and the compensation on it");

            ConcessionMonth m = UtilityConcessions.Settle(ref p, 5_000_000_00, 0, MonthsAfter(1));
            Assert.That(m.FeeCents, Is.EqualTo(12_000_00));
            Assert.That(m.RentCents + m.PenaltyCents, Is.Zero, "no billing, no service standard");
            Assert.That(m.Breach, Is.False);
            Assert.That(p.FeesPaidCents, Is.EqualTo(12_000_00));
            Assert.That(UtilityConcessions.Compensation(p, MonthsAfter(1)), Is.EqualTo(1_309_000_00), "119 months of the cost left, and a tenth on it");

            ConcessionMonth jump = UtilityConcessions.Settle(ref p, 0, 0, MonthsAfter(4));
            Assert.That(jump.FeeCents, Is.EqualTo(3 * 12_000_00), "a clock that jumped pays each month it passed");

            ConcessionMonth last = default;
            for (int month = 5; month <= 120 && !last.Expired; month++) last = UtilityConcessions.Settle(ref p, 0, 0, MonthsAfter(month));
            Assert.That(last.Expired, Is.True);
            Assert.That(p.FeesPaidCents, Is.EqualTo(120 * 12_000_00), "the whole term, no more");
            Assert.That(UtilityConcessions.Compensation(p, MonthsAfter(121)), Is.Zero);
        }

        [Test]
        public void AProjectsUpkeepAndStaffAreTheConcessionairesItsEnergyTheCitys()
        {
            FacilityType pump = UtilityCatalog.Facility("water.pump");
            var run = new FacilityRun { Type = pump, PowerDrawW = 50_000, Output = 100_000 };
            UtilityRules rules = UtilityRules.Default();
            var roads = new OpenSquare.Core.Roads.RoadCostRules();
            UtilityMonthlyCosts own = UtilityCosts.Month(new (LineType, double)[0], new[] { run }, rules, roads, _ => UtilityOperator.Direct);
            run.Conceded = true;
            UtilityMonthlyCosts conceded = UtilityCosts.Month(new (LineType, double)[0], new[] { run }, rules, roads, _ => UtilityOperator.Direct);
            Assert.That(own.UpkeepCents, Is.GreaterThan(0));
            Assert.That(conceded.UpkeepCents + conceded.StaffCents, Is.Zero);
            Assert.That(conceded.EnergyCents, Is.EqualTo(own.EnergyCents).And.GreaterThan(0), "the city still pays for the electricity it draws");
            Assert.That(conceded.NotPaid, Is.EqualTo(1));
        }

        [Test]
        public void AProjectFeeSpreadsThePriceAndTheMargin()
        {
            Assert.That(UtilityConcessions.ProjectFee(0, 4_000, 15), Is.Zero);
            Assert.That(UtilityConcessions.ProjectFee(180_000_00, 0, 15), Is.EqualTo(1_000_00));
            Assert.That(UtilityConcessions.ProjectFee(180_000_00, 4_000, 15), Is.EqualTo(1_400_00));
            Assert.That(UtilityConcessions.ProjectFee(100, 0, 1), Is.EqualTo(9), "rounded up: never less than the price");
        }

        [Test]
        public void ServedSharesAndRulesetRents()
        {
            Assert.That(UtilityConcessions.ServedBp(0, 0), Is.EqualTo(10_000), "no customers, nobody let down");
            Assert.That(UtilityConcessions.ServedBp(1, 3), Is.EqualTo(3_333));

            UtilityRules rules = UtilityRules.Default();
            rules.Concessions.RentBp = 300;
            Assert.That(rules.ConcessionRentFor(UtilityLayer.WaterDistribution), Is.EqualTo(300));
            rules.Layer(UtilityLayer.WaterDistribution).ConcessionRentBp = 0;
            Assert.That(rules.ConcessionRentFor(UtilityLayer.WaterDistribution), Is.Zero, "a layer may waive the rent");
        }

        [Test]
        public void ALeanNetworkWearsOutAndInterruptsItsCustomers()
        {
            ConcessionContract c = UtilityConcessions.Sign(UtilityLayer.WaterDistribution, new ConcessionTerms { ServiceTargetBp = 9_500 }, Signed);
            UtilityConcessions.Settle(ref c, 100_000_00, 10_000, MonthsAfter(1));
            Assert.That(c.ConditionBp, Is.EqualTo(10_000), "kept up as it needs, it stays good");

            c.Upkeep = ConcessionUpkeep.Lean;
            int month = 2;
            while (c.BreachMonths == 0 && month < 60) UtilityConcessions.Settle(ref c, 100_000_00, 10_000, MonthsAfter(month++));
            Assert.That(c.ConditionBp, Is.EqualTo(6_850), "about two years of it break the service standard");
            Assert.That(c.LastServedBp, Is.LessThan(9_500));

            c.Upkeep = ConcessionUpkeep.Thorough;
            for (int i = 0; i < 12; i++) UtilityConcessions.Settle(ref c, 100_000_00, 10_000, MonthsAfter(month++));
            Assert.That(c.ConditionBp, Is.EqualTo(10_000), "a year of more than it needs mends it");
            Assert.That(c.BreachMonths, Is.Zero);
        }

        [Test]
        public void ConditionStaysWithinItsBounds()
        {
            int condition = 10_000;
            for (int i = 0; i < 100; i++) condition = UtilityConcessions.NextCondition(condition, ConcessionUpkeep.Lean);
            Assert.That(condition, Is.EqualTo(UtilityConcessions.WorstConditionBp));
            Assert.That(UtilityConcessions.UninterruptedBp(condition), Is.EqualTo(8_500));
            Assert.That(UtilityConcessions.UninterruptedBp(UtilityConcessions.FaultsBelowBp), Is.EqualTo(10_000));
            Assert.That(UtilityConcessions.UpkeepCostBp(ConcessionUpkeep.Standard), Is.EqualTo(10_000), "as every company ran before");
        }

        [Test]
        public void ACompanyThatDeclinesIsNotRenewed()
        {
            ConcessionContract c = UtilityConcessions.Sign(UtilityLayer.WaterDistribution, new ConcessionTerms { TermYears = 1, Renew = true }, Signed);
            c.Renew = true;
            c.Stance = ConcessionStance.Asks;
            ConcessionContract leaving = c;
            leaving.Stance = ConcessionStance.Declines;
            Assert.That(UtilityConcessions.WillRenew(c), Is.True);
            Assert.That(UtilityConcessions.WillRenew(leaving), Is.False);
            ConcessionMonth last = default, lastLeaving = default;
            for (int month = 1; month <= 12; month++)
            {
                last = UtilityConcessions.Settle(ref c, 1_000_00, 10_000, MonthsAfter(month));
                lastLeaving = UtilityConcessions.Settle(ref leaving, 1_000_00, 10_000, MonthsAfter(month));
            }

            Assert.That(last.Renewed, Is.True);
            Assert.That(c.Stance, Is.EqualTo(ConcessionStance.Open), "a new term, a new question");
            Assert.That(lastLeaving.Expired, Is.True);
        }

        [Test]
        public void TheSameMonthsSettleTheSame()
        {
            ConcessionContract a = UtilityConcessions.Sign(UtilityLayer.GasDistribution, new ConcessionTerms(), Signed);
            ConcessionContract b = a;
            for (int month = 1; month <= 30; month++)
            {
                long billing = 12_345_67 * month;
                int served = 9_000 + month * 37 % 1_000;
                UtilityConcessions.Settle(ref a, billing, served, MonthsAfter(month));
                UtilityConcessions.Settle(ref b, billing, served, MonthsAfter(month));
            }

            Assert.That(a.RentPaidCents, Is.EqualTo(b.RentPaidCents));
            Assert.That(a.PenaltiesPaidCents, Is.EqualTo(b.PenaltiesPaidCents));
            Assert.That(a.NextMonth, Is.EqualTo(b.NextMonth));
        }
    }
}
