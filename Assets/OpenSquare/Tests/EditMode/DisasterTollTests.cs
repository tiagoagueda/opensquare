using System;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Economy;

namespace OpenSquare.Tests
{
    /// <summary>What a disaster costs, in people and in money (issue #1817): the rates of the kinds that had none, and storm-felled lines charged when mended.</summary>
    public class DisasterTollTests
    {
        // ------------------------------------------------------------------ people

        [Test]
        public void DeepDebrisKillsAndShallowDoesNot()
        {
            Assert.That(NaturalCasualtyRates.Debris(0f).None, Is.True);
            Assert.That(NaturalCasualtyRates.Debris(0.7f).Death, Is.Zero, "nobody died under less than 0.8 m");
            Assert.That(NaturalCasualtyRates.Debris(0.7f).Injury, Is.GreaterThan(0));
            Assert.That(NaturalCasualtyRates.Debris(1f).Death, Is.EqualTo(0.336).Within(0.002), "the published curve at one metre");
            Assert.That(NaturalCasualtyRates.Debris(2f).Death, Is.EqualTo(0.504).Within(0.002), "and at two");
            Assert.That(NaturalCasualtyRates.Debris(2f, 5).Death, Is.LessThan(NaturalCasualtyRates.Debris(2f, 1).Death / 2), "upper floors are safer");
        }

        [Test]
        public void AshRoofsKillMostInLowBuildingsAndLavaFew()
        {
            Assert.That(NaturalCasualtyRates.RoofCollapse(1).Death, Is.EqualTo(1.0 / 6).Within(1e-9));
            Assert.That(NaturalCasualtyRates.RoofCollapse(2).Death, Is.EqualTo(0.05).Within(1e-9));
            Assert.That(NaturalCasualtyRates.RoofCollapse(5).Death, Is.EqualTo(0.02).Within(1e-9));
            CasualtyChance one = NaturalCasualtyRates.RoofCollapse(1);
            Assert.That((1 - one.Death) * one.Injury, Is.EqualTo(one.Death).Within(1e-9), "as many badly hurt as killed");
            Assert.That(NaturalCasualtyRates.Lava.Death, Is.EqualTo(0.002).Within(0.0001));
            Assert.That(NaturalCasualtyRates.WildfireInside.Death, Is.EqualTo(0.0149).Within(0.0001));
        }

        [Test]
        public void AStormKillsAFewInAMillionOutOfDoors()
        {
            Assert.That(NaturalCasualtyRates.StormOutdoors(NaturalCasualtyRates.FallingFromMs, false).None, Is.True);
            // A country of 57 million, an eighth of them out of doors, for six hours of 41 m/s: the 47 of 25 January 1990.
            double dead = NaturalCasualtyRates.StormOutdoors(41f, false).Death * 57e6 * 0.12 * 6;
            Assert.That(dead, Is.EqualTo(47).Within(0.1));
            Assert.That(NaturalCasualtyRates.StormOutdoors(41f, true).Death, Is.EqualTo(NaturalCasualtyRates.StormOutdoors(41f, false).Death / 2).Within(1e-12));
            Assert.That(NaturalCasualtyRates.StormOutdoors(30f, false).Death, Is.LessThan(NaturalCasualtyRates.StormOutdoors(41f, false).Death / 10));
            Assert.That(NaturalCasualtyRates.StormOutdoors(500f, false).Death, Is.LessThan(1e-4), "bounded");
        }

        // ------------------------------------------------------------------ storm-felled lines

        [Test]
        public void AFelledLineIsPaidWhenMendedAndTheReportAgreesWithTheBudget()
        {
            var lines = new StormLines();
            var city = new CityDamage { Rule = RecoveryRule.None };
            var budget = new MunicipalBudget(new FixedFiscalRules(), GameCalendar.ToMilliseconds(2030, 1, 1));
            var fund = new ReliefFund();
            const int storm = 12;
            foreach ((ulong id, ushort rating) in new[] { (1UL, (ushort)150), (2UL, (ushort)2200) })
            {
                Assert.That(lines.BringDown(id, rating, 0, storm), Is.True);
                city.LostOutside(storm, DisasterHazard.Wind, 0f, 0f, StormRules.LineRepairCents(rating), 0);
            }

            DamageEvent ev = city.EventOfDisaster(storm);
            Assert.That(ev.PublicLossCents, Is.EqualTo(15_500_000L));
            Assert.That(ev.Open, Is.EqualTo(2));

            var bills = new System.Collections.Generic.List<DownedLine>();
            int before = 0;
            for (int hour = 0; hour < 500 && lines.Count > 0; hour++)
            {
                lines.RepairHour(0f, false, bills);
                for (; before < bills.Count; before++)
                {
                    long cents = StormRules.LineRepairCents(bills[before].Rating);
                    fund.Pay(budget, "repairs:storm-lines", cents);
                    city.MendedOutside(bills[before].DisasterId, cents);
                }
            }

            Assert.That(bills.Count, Is.EqualTo(2));
            Assert.That(budget.Current.Expenses["repairs:storm-lines"], Is.EqualTo(ev.PublicLossCents), "the budget pays what the report says");
            Assert.That(ev.CityPaidCents, Is.EqualTo(ev.PublicLossCents));
            Assert.That(ev.Open, Is.Zero);
        }

        [Test]
        public void TheEventWaitsForItsLinesAndADemolishedOneIsNotPaid()
        {
            var city = new CityDamage { Rule = RecoveryRule.None };
            city.LostOutside(3, DisasterHazard.Wind, 0f, 0f, 500_000, 0);
            city.LostOutside(0, DisasterHazard.Wind, 0f, 0f, 500_000, 0);
            Assert.That(city.LossTotalCents, Is.EqualTo(500_000L), "nothing without a disaster");
            for (long day = 1; day <= 30; day++) city.Step(day, null);
            Assert.That(city.EventOfDisaster(3).Over, Is.False);
            city.MendedOutside(3, 0);
            city.Step(31, null);
            Assert.That(city.EventOfDisaster(3).Over, Is.True);
            Assert.That(city.EventOfDisaster(3).CityPaidCents, Is.Zero);
        }

        [Test]
        public void ADownedLineRemembersItsStormAndAnOldSaveReads()
        {
            var lines = new StormLines();
            lines.BringDown(7, 150, 5, 44);
            var ms = new MemoryStream();
            lines.Write(new BinaryWriter(ms));
            var back = new StormLines();
            back.Read(new BinaryReader(new MemoryStream(ms.ToArray())));
            Assert.That(back.Down[0].DisasterId, Is.EqualTo(44));

            // Layout 1: the same without the disaster at the end of the (only) line.
            byte[] v1 = ms.ToArray();
            Array.Resize(ref v1, v1.Length - 4);
            v1[0] = 1;
            back.Read(new BinaryReader(new MemoryStream(v1)));
            Assert.That(back.Down[0].DisasterId, Is.Zero);
            Assert.That(back.Down[0].CrewHoursLeft, Is.EqualTo(lines.Down[0].CrewHoursLeft));
        }

        [Test]
        public void TheReliefFundPaysFirstForWhatCannotWait()
        {
            var budget = new MunicipalBudget(new FixedFiscalRules(), GameCalendar.ToMilliseconds(2030, 1, 1));
            var fund = new ReliefFund();
            fund.SetRate(5);
            budget.Receive("tax:income", 100_000_000);
            budget.CloseMonth(GameCalendar.ToMilliseconds(2030, 2, 1), 0, _ => true);
            fund.MonthClosed(budget);
            long set = fund.BalanceCents, treasury = budget.BalanceCents;
            Assert.That(set, Is.GreaterThan(0));
            fund.Pay(budget, "flood:roads", set + 1_000);
            Assert.That(fund.BalanceCents, Is.Zero);
            Assert.That(budget.BalanceCents, Is.EqualTo(treasury - 1_000));
            Assert.That(budget.Current.Expenses["flood:roads"], Is.EqualTo(set + 1_000));

            // It is paid even when the treasury has not enough.
            fund.Pay(budget, "flood:roads", budget.BalanceCents + 500);
            Assert.That(budget.BalanceCents, Is.EqualTo(-500L));
        }
    }
}
