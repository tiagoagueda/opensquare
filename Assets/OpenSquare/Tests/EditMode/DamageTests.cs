using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Economy;

namespace OpenSquare.Tests
{
    /// <summary>The shared damage model (issue #360): damage states, rebuilding over time and who pays, recovery funds by ruleset, saving.</summary>
    public class DamageTests
    {
        sealed class Purse : IDamagePurse
        {
            public bool CanPay = true;
            public long City, Owners, Refunds, Aid;
            public int Refusals;

            public bool TryPay(DamageRecord record, long cents)
            {
                if (!CanPay)
                {
                    Refusals++;
                    return false;
                }

                City += cents;
                return true;
            }

            /// <summary>Who owns each thing, when not a landlord with its number; and who nobody pays for (the state's own housing).</summary>
            public readonly Dictionary<ulong, DamagePayer> OwnerOf = new Dictionary<ulong, DamagePayer>();
            public readonly HashSet<ulong> NoAccount = new HashSet<ulong>();

            public void OwnersPay(DamageRecord record, long cents, List<(DamagePayer payer, long cents)> payers)
            {
                Owners += cents;
                if (NoAccount.Contains(record.Id)) return;
                payers.Add((OwnerOf.TryGetValue(record.Id, out DamagePayer owner) ? owner : new DamagePayer(PayerKind.Landlord, (long)record.Id), cents));
            }

            public void Refund(RecoveryRule rule, long cents) => Refunds += cents;

            /// <summary>Who was given what for which thing, in the order it was given, and those gone, who cannot be.</summary>
            public readonly List<(DamageKey thing, DamagePayer payer, long cents)> Aided = new List<(DamageKey, DamagePayer, long)>();
            public readonly HashSet<DamagePayer> Gone = new HashSet<DamagePayer>();

            public bool AidOwner(RecoveryRule rule, DamageKey thing, DamagePayer payer, long cents)
            {
                if (Gone.Contains(payer)) return false;
                Aided.Add((thing, payer, cents));
                Aid += cents;
                return true;
            }
        }

        static DamageHit Road(ulong id, int severity, int disaster = 1, DisasterHazard cause = DisasterHazard.Shaking) => new DamageHit
        {
            Target = DamageTarget.Road, Id = id, SeverityPermille = severity, Cause = cause, DisasterId = disaster, Size = 100f, CityPays = true,
        };

        static DamageHit House(ulong id, int severity, int disaster = 1) => new DamageHit
        {
            Target = DamageTarget.Building, Id = id, SeverityPermille = severity, Cause = DisasterHazard.Wind, DisasterId = disaster, Size = 200f,
        };

        /// <summary>Steps day by day until nothing is left to repair or the limit, returning the last day stepped.</summary>
        static long RunOut(CityDamage city, IDamagePurse purse, long from, int maxDays = 2_000)
        {
            long day = from;
            for (; day < from + maxDays; day++)
            {
                city.Step(day, purse);
                if (city.Count == 0) break;
            }

            return day;
        }

        [Test]
        public void SeverityGivesTheState()
        {
            Assert.That(DamageRules.StateOf(0), Is.EqualTo(DamageState.Intact));
            Assert.That(DamageRules.StateOf(49), Is.EqualTo(DamageState.Intact));
            Assert.That(DamageRules.StateOf(50), Is.EqualTo(DamageState.Damaged));
            Assert.That(DamageRules.StateOf(399), Is.EqualTo(DamageState.Damaged));
            Assert.That(DamageRules.StateOf(400), Is.EqualTo(DamageState.Unusable));
            Assert.That(DamageRules.StateOf(900), Is.EqualTo(DamageState.Destroyed));
            Assert.That(DamageRules.Combine(500, 500), Is.EqualTo(750));
            Assert.That(DamageRules.Combine(0, 300), Is.EqualTo(300));
            Assert.That(DamageRules.Combine(1000, 300), Is.EqualTo(1000));
            Assert.That(DamageRules.ConditionAfter(800, 500), Is.EqualTo(400));
        }

        [Test]
        public void VulnerabilityDependsOnTheHazard()
        {
            Assert.That(DamageRules.VulnerabilityPermille(DamageTarget.Line, DisasterHazard.Wind),
                Is.GreaterThan(DamageRules.VulnerabilityPermille(DamageTarget.Road, DisasterHazard.Wind)));
            Assert.That(DamageRules.VulnerabilityPermille(DamageTarget.Building, DisasterHazard.Disease), Is.EqualTo(0));
            Assert.That(DamageRules.VulnerabilityPermille(DamageTarget.Building, DisasterHazard.Dryness), Is.EqualTo(0));
            // The worst of several hazards.
            Assert.That(DamageRules.VulnerabilityPermille(DamageTarget.Road, DisasterHazard.Wind | DisasterHazard.Ground), Is.EqualTo(1200));
            Assert.That(DamageRules.Reaches(DamageTargets.Roads | DamageTargets.Lines, DamageTarget.Line), Is.True);
            Assert.That(DamageRules.Reaches(DamageTargets.Roads, DamageTarget.Building), Is.False);
        }

        [Test]
        public void ABlowMakesARecordAndATollAndSmallOnesNone()
        {
            var city = new CityDamage();
            DamageOutcome small = city.Damage(House(1, 30), 10);
            Assert.That(small.Worse, Is.False);
            Assert.That(city.Count, Is.EqualTo(0));

            DamageOutcome o = city.Damage(House(1, 950), 10);
            Assert.That(o.Worse, Is.True);
            Assert.That(o.After, Is.EqualTo(DamageState.Destroyed));
            Assert.That(o.NowUnusable, Is.True);
            Assert.That(o.Toll.Destroyed, Is.EqualTo(1));
            Assert.That(o.Toll.Damaged, Is.EqualTo(0));
            // 200 m² at 1 200: 240 000 of value; 95 % of it plus 10 % to clear the ruins.
            long value = 200L * DamageRules.BuildingPerM2Cents;
            Assert.That(o.AddedCostCents, Is.EqualTo(value / 1000 * 950 + value / 10));
            Assert.That(o.Toll.CostCents, Is.EqualTo(o.AddedCostCents));
            Assert.That(city.StateOf(DamageTarget.Building, 1), Is.EqualTo(DamageState.Destroyed));
            Assert.That(city.StateOf(DamageTarget.Road, 1), Is.EqualTo(DamageState.Intact), "kinds are kept apart");
            DamageRecord r = city.Record(DamageTarget.Building, 1);
            Assert.That(r.StartDay, Is.EqualTo(10 + DamageRules.AssessDays(DamageTarget.Building, 950)));

            // A road's toll carries only the cost.
            DamageOutcome road = city.Damage(Road(7, 500), 10);
            Assert.That(road.Toll.Damaged + road.Toll.Destroyed, Is.EqualTo(0));
            Assert.That(road.Toll.CostCents, Is.GreaterThan(0));
        }

        [Test]
        public void BlowsCombineOrRaise()
        {
            var city = new CityDamage();
            city.Damage(Road(1, 500), 0);
            DamageOutcome again = city.Damage(Road(1, 500), 0);
            Assert.That(again.Record.SeverityPermille, Is.EqualTo(750));
            Assert.That(again.Before, Is.EqualTo(DamageState.Unusable));

            city.RaiseTo(Road(2, 300), 0);
            DamageOutcome lower = city.RaiseTo(Road(2, 200), 0);
            Assert.That(lower.Worse, Is.False);
            Assert.That(city.Record(DamageTarget.Road, 2).SeverityPermille, Is.EqualTo(300));
            DamageOutcome higher = city.RaiseTo(Road(2, 600), 0);
            Assert.That(higher.Worse, Is.True);
            Assert.That(city.Record(DamageTarget.Road, 2).SeverityPermille, Is.EqualTo(600));
            Assert.That(higher.Toll.CostCents, Is.EqualTo(higher.Record.CostLeftCents - DamageRules.RepairCostCents(higher.Record.ValueCents, 300)));
        }

        [Test]
        public void TheCityPaysARoadsRepairADayAtATimeAndItEnds()
        {
            var city = new CityDamage { Rule = RecoveryRule.None };
            var purse = new Purse();
            DamageRecord r = city.Damage(Road(1, 600), 0).Record;
            long cost = r.CostLeftCents;
            int days = r.WorkDays;
            Assert.That(cost, Is.EqualTo(DamageRules.RepairCostCents(DamageRules.ValueCents(DamageTarget.Road, 100f), 600)));

            // Nothing happens while it is assessed.
            city.Step(0, purse);
            city.Step(1, purse);
            Assert.That(purse.City, Is.EqualTo(0));
            Assert.That(r.RepairedPercent, Is.EqualTo(0));

            var states = new List<DamageState>();
            DamageDay last = null;
            for (long day = 2; day < 2 + days; day++)
            {
                last = city.Step(day, purse);
                states.Add(r.State);
            }

            Assert.That(purse.City, Is.EqualTo(cost), "the instalments add up to the cost");
            Assert.That(city.Count, Is.EqualTo(0));
            Assert.That(last.Repaired, Has.Member(r));
            Assert.That(states, Has.Member(DamageState.Damaged), "the damage left falls with the work: closed, then half open");
            Assert.That(city.CityPaidTotalCents, Is.EqualTo(cost));
            Assert.That(city.Event(r.EventId).CityPaidCents, Is.EqualTo(cost));
        }

        [Test]
        public void WorkWaitsWhileTheCityCannotPay()
        {
            var city = new CityDamage { Rule = RecoveryRule.None };
            var purse = new Purse { CanPay = false };
            DamageRecord r = city.Damage(Road(1, 300), 0).Record;
            for (long day = 0; day < 30; day++) city.Step(day, purse);
            Assert.That(r.WorkDaysLeft, Is.EqualTo(r.WorkDays));
            Assert.That(r.WaitingDays, Is.GreaterThan(0));
            Assert.That(purse.Refusals, Is.GreaterThan(0));
            purse.CanPay = true;
            RunOut(city, purse, 30);
            Assert.That(city.Count, Is.EqualTo(0));
            Assert.That(purse.City, Is.EqualTo(r.PaidCents));
        }

        [Test]
        public void OwnersPayForTheirBuildingsAndARuinTakesAboutAYear()
        {
            var city = new CityDamage { Rule = RecoveryRule.None };
            var purse = new Purse { CanPay = false };
            DamageRecord r = city.Damage(House(1, 1000), 0).Record;
            long cost = r.CostLeftCents;
            Assert.That(r.WorkDays + (r.StartDay - 0), Is.InRange(330, 480));
            long end = RunOut(city, purse, 0);
            Assert.That(city.Count, Is.EqualTo(0), "a city that cannot pay does not hold up private rebuilding");
            Assert.That(purse.Owners, Is.EqualTo(cost));
            Assert.That(purse.City, Is.EqualTo(0));
            Assert.That(end, Is.EqualTo(r.StartDay + r.WorkDays - 1));
        }

        [Test]
        public void HitsMakeEventsByDisasterOrByCauseAndTime()
        {
            var city = new CityDamage();
            city.Damage(Road(1, 500, disaster: 7), 0);
            city.Damage(Road(2, 500, disaster: 7), 3);
            city.Damage(Road(3, 500, disaster: 8), 3);
            Assert.That(city.EventOfDisaster(7).Damaged, Is.EqualTo(2));
            Assert.That(city.EventOfDisaster(8).Damaged, Is.EqualTo(1));

            // Without a disaster: the same cause within a week joins, later starts a new event.
            int a = city.Damage(Road(10, 500, 0, DisasterHazard.Wind), 0).Record.EventId;
            int b = city.Damage(Road(11, 500, 0, DisasterHazard.Wind), 5).Record.EventId;
            int c = city.Damage(Road(12, 500, 0, DisasterHazard.Water), 5).Record.EventId;
            int d = city.Damage(Road(13, 500, 0, DisasterHazard.Wind), 30).Record.EventId;
            Assert.That(b, Is.EqualTo(a));
            Assert.That(c, Is.Not.EqualTo(a));
            Assert.That(d, Is.Not.EqualTo(a));
        }

        [Test]
        public void TheStateRefundsItsShareOfACalamity()
        {
            var rule = new RecoveryRule { Id = "fund", Name = "Fund", MinLossCents = 10_000_00, PublicShareBp = 6_000, PrivateAidBp = 2_000, DelayDays = 45 };
            var city = new CityDamage { Rule = rule };
            var purse = new Purse();
            // Ten destroyed streets and a destroyed house: well over the threshold.
            for (ulong id = 1; id <= 10; id++) city.Damage(Road(id, 1000), 0);
            city.Damage(House(1, 1000), 0);
            DamageEvent ev = city.EventOfDisaster(1);
            Assert.That(ev.LossCents, Is.GreaterThan(rule.MinLossCents));

            DamageDay first = city.Step(0, purse);
            Assert.That(first.Declared, Has.Member(ev));
            Assert.That(ev.Declared, Is.True);
            for (long day = 1; day < 45; day++) city.Step(day, purse);
            Assert.That(purse.Refunds, Is.EqualTo(0), "nothing before the delay");
            city.Step(45, purse);
            Assert.That(purse.Refunds, Is.GreaterThan(0));
            Assert.That(purse.Refunds, Is.LessThanOrEqualTo(purse.City * 6 / 10 + 1));

            long end = RunOut(city, purse, 46);
            for (long day = end + 1; day <= end + 10; day++) city.Step(day, purse);
            Assert.That(ev.Over, Is.True);
            Assert.That(ev.RefundedCents, Is.EqualTo(ev.CityPaidCents / 10_000 * 6_000 + ev.CityPaidCents % 10_000 * 6_000 / 10_000));
            Assert.That(purse.Refunds, Is.EqualTo(ev.RefundedCents));
            Assert.That(purse.Aid, Is.EqualTo(ev.OwnersPaidCents / 10_000 * 2_000 + ev.OwnersPaidCents % 10_000 * 2_000 / 10_000));
            Assert.That(city.RefundedTotalCents, Is.EqualTo(ev.RefundedCents));
        }

        [Test]
        public void SmallLossesOrNoFundGetNoHelp()
        {
            var city = new CityDamage { Rule = RecoveryRule.Default };
            var purse = new Purse();
            city.Damage(Road(1, 100), 0);
            long end = RunOut(city, purse, 0);
            for (long day = end + 1; day <= end + 10; day++) city.Step(day, purse);
            DamageEvent ev = city.EventOfDisaster(1);
            Assert.That(ev.Declared, Is.False);
            Assert.That(ev.Over, Is.True);
            Assert.That(purse.Refunds, Is.EqualTo(0));

            var none = new CityDamage { Rule = RecoveryRule.None };
            for (ulong id = 1; id <= 50; id++) none.Damage(Road(id, 1000), 0);
            Assert.That(none.Step(0, purse).Declared.Count, Is.EqualTo(0));
            Assert.That(RecoveryRule.None.Helps, Is.False);
        }

        [Test]
        public void ForgettingAThingClosesItsPartOfTheEvent()
        {
            var city = new CityDamage();
            int ev = city.Damage(House(5, 700), 0).Record.EventId;
            Assert.That(city.Event(ev).Open, Is.EqualTo(1));
            Assert.That(city.Forget(DamageTarget.Building, 5), Is.True);
            Assert.That(city.Forget(DamageTarget.Building, 5), Is.False);
            Assert.That(city.Event(ev).Open, Is.EqualTo(0));
            Assert.That(city.Count, Is.EqualTo(0));
        }

        [Test]
        public void DamageIsSavedAndLoaded()
        {
            var city = new CityDamage();
            var purse = new Purse();
            for (ulong id = 1; id <= 4; id++) city.Damage(Road(id, 300 * (int)id % 1000 + 100), 0);
            city.Damage(House(9, 950), 2).Record.Before = 700;
            city.Record(DamageTarget.Building, 9).Closed = true;
            for (long day = 0; day < 20; day++) city.Step(day, purse);

            byte[] saved = Save(city);
            var loaded = new CityDamage();
            using (var reader = new BinaryReader(new MemoryStream(saved))) loaded.Read(reader, CityDamage.SaveVersion);
            Assert.That(Save(loaded), Is.EqualTo(saved));
            DamageRecord r = loaded.Record(DamageTarget.Building, 9);
            Assert.That(r.Before, Is.EqualTo(700));
            Assert.That(r.Closed, Is.True);
            Assert.That(loaded.LastStepDay, Is.EqualTo(19));

            // Both go on the same way.
            var p1 = new Purse();
            var p2 = new Purse();
            for (long day = 20; day < 400; day++)
            {
                city.Step(day, p1);
                loaded.Step(day, p2);
            }

            Assert.That(p2.City, Is.EqualTo(p1.City));
            Assert.That(p2.Owners, Is.EqualTo(p1.Owners));
            Assert.That(Save(loaded), Is.EqualTo(Save(city)));
        }

        [Test]
        public void TheFiscalProfileCarriesTheRecoveryRule()
        {
            var profile = new Dictionary<string, object>
            {
                ["ruleset"] = "test/rules",
                ["recovery"] = new Dictionary<string, object>
                {
                    ["id"] = "fem", ["name"] = "Emergency fund", ["min_loss"] = 500000d, ["public_share"] = 0.6d, ["private_aid"] = 0.2d, ["delay_days"] = 90d,
                },
            };
            List<FiscalProfile> read = GoodsContentReader.ReadFiscal(new List<object> { profile, new Dictionary<string, object> { ["ruleset"] = "*" } }, "test");
            RecoveryRule rule = read[0].Recovery;
            Assert.That(rule.Id, Is.EqualTo("fem"));
            Assert.That(rule.MinLossCents, Is.EqualTo(500_000_00L));
            Assert.That(rule.PublicShareBp, Is.EqualTo(6_000));
            Assert.That(rule.PrivateAidBp, Is.EqualTo(2_000));
            Assert.That(rule.DelayDays, Is.EqualTo(90));
            Assert.That(read[1].Recovery.Id, Is.EqualTo(RecoveryRule.Default.Id), "a profile without the table gets the default");
        }

        [Test]
        public void RepairsOnHoldNoticeIsSavedAndCleared()
        {
            // Issue #535: "Repairs on hold" is said once; a load must not say it again, a new game must not inherit it.
            var city = new CityDamage();
            city.Damage(House(3, 800), 0);
            city.WaitingNoticed = true;
            byte[] saved = Save(city);
            var loaded = new CityDamage();
            using (var reader = new BinaryReader(new MemoryStream(saved))) loaded.Read(reader, CityDamage.SaveVersion);
            Assert.That(loaded.WaitingNoticed, Is.True);
            Assert.That(Save(loaded), Is.EqualTo(saved));

            // Layout 1 had no flag after the records (nor the repair priority and the count of owners' claims after it): it reads as not said yet.
            byte[] v1 = new byte[saved.Length - 6];
            Array.Copy(saved, v1, v1.Length);
            var old = new CityDamage();
            using (var reader = new BinaryReader(new MemoryStream(v1))) old.Read(reader, 1);
            Assert.That(old.WaitingNoticed, Is.False);
            Assert.That(old.Count, Is.EqualTo(1));

            loaded.Clear();
            Assert.That(loaded.WaitingNoticed, Is.False);
        }

        static readonly RecoveryRule s_Aid = new RecoveryRule { Id = "aid", Name = "Aid", MinLossCents = 1, PublicShareBp = 0, PrivateAidBp = 2_500, DelayDays = 30 };

        [Test]
        public void TheStateAidsEachOwnerByWhatTheyPaid()
        {
            // Issue #1817: it went to nobody.
            var city = new CityDamage { Rule = s_Aid };
            var purse = new Purse();
            city.Damage(House(8, 900), 0);
            city.Damage(House(3, 300), 0);
            long big = city.Record(DamageTarget.Building, 8).CostLeftCents, small = city.Record(DamageTarget.Building, 3).CostLeftCents;
            long end = RunOut(city, purse, 0);
            for (long day = end + 1; day <= end + 10; day++) city.Step(day, purse);
            long To(ulong id)
            {
                long sum = 0;
                foreach ((DamageKey thing, DamagePayer _, long cents) in purse.Aided) if (thing.Id == id) sum += cents;
                return sum;
            }

            Assert.That(To(8), Is.EqualTo(big / 4).Within(1));
            Assert.That(To(3), Is.EqualTo(small / 4).Within(1));
            Assert.That(purse.Aided[0].thing.Id, Is.EqualTo(3UL), "in key order");
            Assert.That(city.EventOfDisaster(1).OwnerAidCents, Is.EqualTo(purse.Aid));
            Assert.That(city.EventOfDisaster(1).Over, Is.True);
        }

        [Test]
        public void WhoPaidIsAidedAfterASaleAndADemolition()
        {
            // Tiago's decision on #1817: the aid follows whoever paid, not the building.
            var city = new CityDamage { Rule = s_Aid };
            var purse = new Purse();
            DamagePayer seller = new DamagePayer(PayerKind.Household, 41), buyer = new DamagePayer(PayerKind.Firm, 7), builder = new DamagePayer(PayerKind.Landlord, 3);
            purse.OwnerOf[8] = seller;
            city.Damage(House(8, 900), 0);
            city.Damage(House(3, 300), 0);
            long half = city.Record(DamageTarget.Building, 3).StartDay + 5;
            for (long day = 0; day < half; day++) city.Step(day, purse);
            long paidForThree = city.Record(DamageTarget.Building, 3).PaidCents;
            Assert.That(paidForThree, Is.GreaterThan(0));
            city.Forget(DamageTarget.Building, 3); // pulled down
            long sale = city.Record(DamageTarget.Building, 8).StartDay + 40;
            for (long day = half; day < sale; day++) city.Step(day, purse);
            long bySeller = city.Record(DamageTarget.Building, 8).PaidCents;
            Assert.That(bySeller, Is.GreaterThan(0));
            purse.OwnerOf[8] = buyer; // sold
            long end = RunOut(city, purse, sale);
            for (long day = end + 1; day <= end + 10; day++) city.Step(day, purse);
            DamageEvent ev = city.EventOfDisaster(1);
            long To(DamagePayer who)
            {
                long sum = 0;
                foreach ((DamageKey _, DamagePayer payer, long cents) in purse.Aided) if (payer.Equals(who)) sum += cents;
                return sum;
            }

            Assert.That(To(builder), Is.EqualTo(paidForThree / 4).Within(1), "though nothing stands there now");
            Assert.That(To(seller), Is.EqualTo(bySeller / 4).Within(1), "each for the days they paid");
            Assert.That(To(buyer), Is.EqualTo((ev.OwnersPaidCents - paidForThree - bySeller) / 4).Within(1));
            Assert.That(ev.OwnerAidCents, Is.EqualTo(purse.Aid));
            Assert.That(ev.Over, Is.True);
        }

        [Test]
        public void NoAidIsCountedForAPayerWhoIsGoneAndTheEventStillEnds()
        {
            var city = new CityDamage { Rule = s_Aid };
            var purse = new Purse();
            var gone = new DamagePayer(PayerKind.Household, 41);
            purse.OwnerOf[3] = gone;
            purse.Gone.Add(gone);
            city.Damage(House(8, 900), 0);
            city.Damage(House(3, 300), 0);
            long end = RunOut(city, purse, 0);
            for (long day = end + 1; day <= end + 10; day++) city.Step(day, purse);
            foreach ((DamageKey thing, DamagePayer _, long _) in purse.Aided) Assert.That(thing.Id, Is.EqualTo(8UL));
            Assert.That(purse.Aid, Is.GreaterThan(0));
            Assert.That(city.EventOfDisaster(1).OwnerAidCents, Is.EqualTo(purse.Aid));
            Assert.That(city.EventOfDisaster(1).Over, Is.True);
        }

        [Test]
        public void AFirmIsAidedInCashUntilItCloses()
        {
            var catalog = new GoodsCatalog();
            catalog.Add(new GoodDef { Id = "bread", Cargo = CargoClass.General, WorldPriceCents = 3000_00, HouseholdMicroPerPersonDay = 1000, IncomeElasticityMilli = 300, Necessity = 5 });
            var shop = new IndustryDef { Id = "shop", Kind = IndustryKind.Retail, LandUse = "commercial", SkillMixMilli = new[] { 1000, 0, 0, 0 }, SalesCentsPerWorkerDay = 600_00, StartWorkers = 3 };
            shop.Sells.Add(0);
            catalog.Add(shop);
            var services = new EconomyServices { Households = new SyntheticHouseholds(400, new MapPoint(0, 0), 1500, 7), Sites = new VirtualSites() };
            var economy = new EconomyWorld(catalog, new FixedFiscalRules(), services, 7, 0);
            NeighbourFirms.Found(economy, p => true, new MapPoint(3_000, 0), 10, out int _);
            Firm firm = economy.Firms[0];
            long cash = firm.Cash;
            Assert.That(economy.AidFirm(firm.Id, 500_00), Is.True);
            Assert.That(firm.Cash, Is.EqualTo(cash + 500_00));
            // A robbery (#1867): a cost of the month, never more than it has.
            long inputs = firm.ThisMonth.Inputs;
            Assert.That(economy.RobFirm(firm.Id, 500_00), Is.EqualTo(500_00));
            Assert.That((firm.Cash, firm.ThisMonth.Inputs), Is.EqualTo((cash, inputs + 500_00)));
            Assert.That(economy.RobFirm(firm.Id, cash + 1), Is.EqualTo(cash));
            Assert.That(economy.RobFirm(firm.Id, 500_00), Is.Zero);
            Assert.That(economy.AidFirm(firm.Id, cash + 500_00), Is.True);
            firm.State = FirmState.Closed;
            Assert.That(economy.AidFirm(firm.Id, 500_00), Is.False);
            Assert.That(economy.RobFirm(firm.Id, 500_00), Is.Zero);
            Assert.That(firm.Cash, Is.EqualTo(cash + 500_00));
            Assert.That(economy.AidFirm(1_000_000, 500_00), Is.False);
        }

        [Test]
        public void NoAidIsCountedWhereNobodyPaid()
        {
            var city = new CityDamage { Rule = s_Aid };
            var purse = new Purse();
            purse.NoAccount.Add(3); // the state's own housing
            city.Damage(House(3, 900), 0);
            long end = RunOut(city, purse, 0);
            for (long day = end + 1; day <= end + 10; day++) city.Step(day, purse);
            DamageEvent ev = city.EventOfDisaster(1);
            Assert.That(ev.OwnersPaidCents, Is.GreaterThan(0));
            Assert.That(ev.OwnerAidCents, Is.Zero);
            Assert.That(purse.Aided, Is.Empty);
            Assert.That(ev.Over, Is.True);
        }

        [Test]
        public void WhatStandsOnASiteIsOutOfUseUntilItsRepairIsDone()
        {
            // #1816: a stop, a depot or an asset opened again half repaired, on the day its damage fell below 400.
            foreach (DamageTarget target in new[] { DamageTarget.Transport, DamageTarget.Facility, DamageTarget.Asset })
            {
                var city = new CityDamage { Rule = RecoveryRule.None };
                var purse = new Purse();
                DamageHit hit = House(3, 900);
                hit.Target = target;
                hit.CityPays = true;
                DamageRecord r = city.Damage(hit, 0).Record;
                Assert.That(r.OutOfUse, Is.True, "at once");
                r.Closed = true; // as the simulation marks what it shuts
                bool half = false;
                for (long day = 0; day < 2_000 && city.Count > 0; day++)
                {
                    Assert.That(r.OutOfUse, Is.True, $"{target}, day {day}, {r.SeverityPermille} left");
                    if (!half && r.State < DamageState.Unusable)
                    {
                        half = true;
                        var loaded = new CityDamage();
                        using (var reader = new BinaryReader(new MemoryStream(Save(city)))) loaded.Read(reader, CityDamage.SaveVersion);
                        Assert.That(loaded.Record(target, 3).OutOfUse, Is.True, "a load does not open it either");
                    }

                    city.Step(day, purse);
                }

                Assert.That(half, Is.True, "it was half repaired for a while");
                Assert.That(city.Count, Is.Zero);
            }

            // A light blow shuts nothing, and a line carries again by the damage left.
            Assert.That(new CityDamage().Damage(House(1, 300), 0).Record.OutOfUse, Is.False);
            var lines = new CityDamage { Rule = RecoveryRule.None };
            DamageRecord line = lines.Damage(Line(2, 900), 0).Record;
            Assert.That(line.OutOfUse, Is.True);
            for (long day = 0; day < 500 && line.State >= DamageState.Unusable; day++) lines.Step(day, new Purse());
            Assert.That(line.OutOfUse, Is.False);
        }

        [Test]
        public void WhatOwnersPaidIsSavedAndAnOldSaveTakesItFromTheOpenRepairs()
        {
            var city = new CityDamage { Rule = s_Aid };
            var purse = new Purse();
            city.Damage(House(8, 900), 0);
            for (long day = 0; day < 100; day++) city.Step(day, purse);
            Assert.That(purse.Aid, Is.GreaterThan(0));
            byte[] saved = Save(city);
            var loaded = new CityDamage { Rule = s_Aid };
            using (var reader = new BinaryReader(new MemoryStream(saved))) loaded.Read(reader, CityDamage.SaveVersion);
            Assert.That(Save(loaded), Is.EqualTo(saved));

            // Layout 3 ended with the priority: 4 bytes of count, then one event of 8 + 34 bytes fewer.
            var old = new CityDamage { Rule = s_Aid };
            byte[] v3 = new byte[saved.Length - 4 - 8 - 34];
            Array.Copy(saved, v3, v3.Length);
            using (var reader = new BinaryReader(new MemoryStream(v3))) old.Read(reader, 3);
            var rest = new Purse();
            long end = RunOut(old, rest, 100);
            for (long day = end + 1; day <= end + 10; day++) old.Step(day, rest);
            DamageEvent ev = old.EventOfDisaster(1);
            Assert.That(ev.OwnerAidCents, Is.EqualTo(ev.OwnersPaidCents / 4).Within(2));
        }

        static DamageHit Line(ulong id, int severity) => new DamageHit
        {
            Target = DamageTarget.Line, Id = id, SeverityPermille = severity, Cause = DisasterHazard.Wind, DisasterId = 1, Size = 100f, CityPays = true,
        };

        [Test]
        public void TheKindRepairedFirstGoesTwiceAsFastAndTheRestHalf()
        {
            var plain = new CityDamage { Rule = RecoveryRule.None };
            var first = new CityDamage { Rule = RecoveryRule.None, Priority = RepairPriority.Roads };
            foreach (CityDamage city in new[] { plain, first })
            {
                city.Damage(Road(1, 800), 0);
                city.Damage(Line(2, 800), 0);
                city.Damage(House(3, 800), 0);
            }

            var purse = new Purse();
            for (long day = 0; day < 12; day++)
            {
                plain.Step(day, purse);
                first.Step(day, purse);
            }

            // The road starts on day 2: ten working days against twenty.
            DamageRecord road = first.Record(DamageTarget.Road, 1), plainRoad = plain.Record(DamageTarget.Road, 1);
            Assert.That(plainRoad.WorkDays - plainRoad.WorkDaysLeft, Is.EqualTo(10));
            Assert.That(road.WorkDays - road.WorkDaysLeft, Is.EqualTo(20));

            // The city's line starts on day 1, alone that day, then every other day beside the road.
            DamageRecord line = first.Record(DamageTarget.Line, 2), plainLine = plain.Record(DamageTarget.Line, 2);
            Assert.That(line.WorkDays - line.WorkDaysLeft, Is.LessThan(plainLine == null ? line.WorkDays : plainLine.WorkDays - plainLine.WorkDaysLeft));

            // The owners' house is not the city's to reorder.
            Assert.That(first.Record(DamageTarget.Building, 3).WorkDaysLeft, Is.EqualTo(plain.Record(DamageTarget.Building, 3).WorkDaysLeft));
        }

        [Test]
        public void TheKindRepairedFirstIsPaidFirstWhenMoneyIsShort()
        {
            var city = new CityDamage { Rule = RecoveryRule.None, Priority = RepairPriority.Lines };
            city.Damage(Road(1, 800), 0);
            city.Damage(Line(2, 800), 0);
            var purse = new OneADay();
            city.Step(2, purse);
            Assert.That(purse.Paid, Is.EqualTo(new[] { DamageTarget.Line }));
        }

        /// <summary>Money for one instalment a day.</summary>
        sealed class OneADay : IDamagePurse
        {
            public readonly List<DamageTarget> Paid = new List<DamageTarget>();

            public bool TryPay(DamageRecord record, long cents)
            {
                if (Paid.Count > 0) return false;
                Paid.Add(record.Target);
                return true;
            }

            public void OwnersPay(DamageRecord record, long cents, List<(DamagePayer payer, long cents)> payers) { }
            public void Refund(RecoveryRule rule, long cents) { }
            public bool AidOwner(RecoveryRule rule, DamageKey thing, DamagePayer payer, long cents) => true;
        }

        [Test]
        public void AKindWithNothingToRepairHoldsNothingBack()
        {
            var city = new CityDamage { Rule = RecoveryRule.None, Priority = RepairPriority.PublicBuildings };
            city.Damage(Road(1, 800), 0);
            var purse = new Purse();
            for (long day = 0; day < 6; day++) city.Step(day, purse);
            DamageRecord road = city.Record(DamageTarget.Road, 1);
            Assert.That(road.WorkDays - road.WorkDaysLeft, Is.EqualTo(4));
        }

        [Test]
        public void ThePriorityRepairStillCostsTheSameAndEndsSooner()
        {
            var city = new CityDamage { Rule = RecoveryRule.None, Priority = RepairPriority.Roads };
            DamageOutcome hit = city.Damage(Road(1, 800), 0);
            var purse = new Purse();
            long end = RunOut(city, purse, 0);
            Assert.That(purse.City, Is.EqualTo(hit.AddedCostCents));
            Assert.That(end, Is.LessThan(2 + hit.Record.WorkDays - 1));
        }

        [Test]
        public void TheRepairPriorityIsSaved()
        {
            var city = new CityDamage { Priority = RepairPriority.CityHousing };
            city.Damage(Road(1, 800), 0);
            DamageHit council = House(2, 800);
            council.CityPays = true;
            city.Damage(council, 0);
            Assert.That(city.Outstanding(RepairPriority.CityHousing).Things, Is.EqualTo(1));
            Assert.That(city.Outstanding(RepairPriority.Roads).CostLeftCents, Is.GreaterThan(0));
            Assert.That(city.Outstanding(RepairPriority.Lines).Things, Is.EqualTo(0));

            byte[] saved = Save(city);
            var loaded = new CityDamage();
            using (var reader = new BinaryReader(new MemoryStream(saved))) loaded.Read(reader, CityDamage.SaveVersion);
            Assert.That(loaded.Priority, Is.EqualTo(RepairPriority.CityHousing));

            byte[] v2 = new byte[saved.Length - 1];
            Array.Copy(saved, v2, v2.Length);
            var old = new CityDamage();
            using (var reader = new BinaryReader(new MemoryStream(v2))) old.Read(reader, 2);
            Assert.That(old.Priority, Is.EqualTo(RepairPriority.None));

            loaded.Clear();
            Assert.That(loaded.Priority, Is.EqualTo(RepairPriority.None));
        }

        static byte[] Save(CityDamage city)
        {
            var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream)) city.Write(writer);
            return stream.ToArray();
        }
    }
}
