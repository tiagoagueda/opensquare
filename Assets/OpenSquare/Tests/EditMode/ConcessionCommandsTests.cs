using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// M13 decision 6: a concession covers a whole layer or one project. A concessionaire builds a
    /// facility the city cannot afford and is paid a monthly fee; the mayor buys a concession back
    /// early at its price, and a layer's contract lapses at the end unless the mayor renews it.
    /// On a real ECS world with a game's budget (no map: the ground is flat).
    /// </summary>
    public class ConcessionCommandsTests
    {
        static readonly long April = GameCalendar.ToMilliseconds(2027, 4, 14, 12);

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Concession Test World");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, April));
            UtilityRules.Current = null;
            UtilityStatus.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            EconomySession.Reset();
            UtilityRules.Current = null;
            m_World.Dispose();
        }

        void Apply(ISimCommand command) => command.Apply(Em, 0);

        /// <summary>A game's budget left with exactly <paramref name="cents"/>.</summary>
        static MunicipalBudget BudgetOf(long cents)
        {
            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            MunicipalBudget budget = EconomySession.Start(42, GameCalendar.DefaultStartMs, false).Budget;
            long over = budget.BalanceCents - cents;
            if (over > 0) budget.Pay("construction:roads", over);
            else if (over < 0) budget.Receive("grants:test", -over);
            return budget;
        }

        /// <summary>A project concession of a facility at <paramref name="p"/>, on the offer <paramref name="pick"/> (the last when there are fewer).</summary>
        ConcedeFacilityCommand Concede(string type, float3 p, int pick = 0, bool editor = false)
        {
            System.Collections.Generic.List<ConcessionBid> offers = ConcessionContracts.Offers(Em, type, p);
            Assert.That(offers.Count, Is.InRange(2, 3), "two or three concessionaires bid");
            return new ConcedeFacilityCommand(type, p, 0f, offers[System.Math.Min(pick, offers.Count - 1)], editor);
        }

        /// <summary>The first day of the month <paramref name="months"/> after April 2027.</summary>
        static long MonthsLater(int months) => GameCalendar.ToMilliseconds(2027 + (3 + months) / 12, (3 + months) % 12 + 1, 1, 6);

        [Test]
        public void AConcessionaireBuildsAProjectTheCityCannotAfford()
        {
            MunicipalBudget budget = BudgetOf(100_000_00);
            var p = new float3(300, 0, 300);
            var own = new PlaceUtilityFacilityCommand("water.tower", p, 0f, editor: false);
            Apply(own);
            Assert.That(own.Placed, Is.EqualTo(Entity.Null), "1.5 M is more than the city has");
            Assert.That(WaysOut.IsMoneyRefusal(own.Reason), Is.True, own.Reason);

            var conceded = Concede("water.tower", p, pick: 1);
            Apply(conceded);
            Assert.That(conceded.Reason, Is.Null);
            Assert.That(conceded.Placed, Is.Not.EqualTo(Entity.Null));
            Assert.That(budget.BalanceCents, Is.EqualTo(100_000_00), "the concessionaire paid to build it");
            Assert.That(UtilityEditor.OperatorOf(Em, UtilityLayer.WaterDistribution), Is.EqualTo(UtilityOperator.Direct), "the network stays the city's");

            ulong id = PersistentIds.Of(Em, conceded.Placed);
            Assert.That(ConcessionContracts.TryGetProject(Em, id, out ConcessionContract c), Is.True, "a project contract is signed");
            Assert.That(c.BuiltCents, Is.EqualTo(UtilityCatalog.Facility("water.tower").CostCents));
            Assert.That(c.FeeCents, Is.EqualTo(conceded.Bid.FeeCents(c.BuiltCents)), "on the terms of the bid taken");
            Assert.That(c.TermYears, Is.EqualTo(conceded.TermYears));
            Assert.That(c.Bidder, Is.EqualTo(conceded.Bidder).And.GreaterThan(0));
            Assert.That(ConcessionContracts.ProjectFacilities(Em), Has.Member(id));
            Assert.That(ConcessionContracts.TryGet(Em, UtilityLayer.WaterDistribution, out _), Is.False, "not a concession of the whole layer");

            // A month later the city pays the fee.
            long before = budget.BalanceCents;
            UtilityConcessionSystem.Step(Em, MonthsLater(1));
            Assert.That(budget.BalanceCents, Is.EqualTo(before - c.FeeCents));
            ConcessionContracts.TryGetProject(Em, id, out c);
            Assert.That(c.FeesPaidCents, Is.EqualTo(c.FeeCents));
        }

        [Test]
        public void TheMayorBuysAProjectBackAtItsPrice()
        {
            MunicipalBudget budget = BudgetOf(100_000_00);
            var conceded = Concede("water.tower", new float3(300, 0, 300));
            Apply(conceded);
            ulong id = PersistentIds.Of(Em, conceded.Placed);
            ConcessionContracts.TryGetProject(Em, id, out ConcessionContract c);
            long price = UtilityConcessions.Compensation(c, April);
            Assert.That(price, Is.GreaterThan(c.BuiltCents), "what it cost, and the compensation on it");

            var tooDear = new BuyBackConcessionCommand(UtilityLayer.WaterDistribution, id, editor: false);
            Apply(tooDear);
            Assert.That(WaysOut.IsMoneyRefusal(tooDear.Reason), Is.True, "the city cannot pay it yet");
            Assert.That(ConcessionContracts.TryGetProject(Em, id, out _), Is.True);

            budget.Receive("grants:test", price);
            long before = budget.BalanceCents;
            var buy = new BuyBackConcessionCommand(UtilityLayer.WaterDistribution, id, editor: false);
            Apply(buy);
            Assert.That(buy.Reason, Is.Null);
            Assert.That(buy.PaidCents, Is.EqualTo(price));
            Assert.That(budget.BalanceCents, Is.EqualTo(before - price));
            Assert.That(ConcessionContracts.TryGetProject(Em, id, out _), Is.False, "the city's now");
            Assert.That(Em.Exists(conceded.Placed), Is.True, "the tower stays");
        }

        [Test]
        public void ABidThatWasNotOfferedIsRefused()
        {
            BudgetOf(100_000_00);
            var p = new float3(300, 0, 300);
            ConcessionBid offered = ConcessionContracts.Offers(Em, "water.tower", p)[0];
            var cheeky = new ConcedeFacilityCommand("water.tower", p, 0f, new ConcessionBid(offered.Bidder, offered.TermYears, offered.MarginBp / 2), editor: false);
            Apply(cheeky);
            Assert.That(cheeky.Reason, Is.Not.Null, "a margin no concessionaire offered");
            Assert.That(cheeky.Placed, Is.EqualTo(Entity.Null));
            Assert.That(ConcessionContracts.All(Em), Is.Empty);

            var taken = new ConcedeFacilityCommand("water.tower", p, 0f, offered, editor: false);
            Apply(taken);
            Assert.That(taken.Reason, Is.Null, "the bid as offered");
        }

        [Test]
        public void RemovingAProjectBuysItBackFirst()
        {
            MunicipalBudget budget = BudgetOf(100_000_00);
            var p = new float3(-300, 0, 300);
            var conceded = Concede("water.tower", p);
            Apply(conceded);
            ulong id = PersistentIds.Of(Em, conceded.Placed);
            ConcessionContracts.TryGetProject(Em, id, out ConcessionContract c);
            long price = UtilityConcessions.Compensation(c, April);
            Assert.That(ProjectRemoval.Refusal(Em, p, 10f, false, out long quoted), Is.Not.Null, "the city cannot pay the buy-back yet");
            Assert.That(quoted, Is.EqualTo(price), "the price the card shows before the click");

            var tooDear = new RemoveUtilityCommand(p, 10f);
            Apply(tooDear);
            Assert.That(WaysOut.IsMoneyRefusal(tooDear.Reason), Is.True, tooDear.Reason);
            Assert.That(Em.Exists(conceded.Placed), Is.True, "it stays while the city cannot buy it back");
            Assert.That(ConcessionContracts.TryGetProject(Em, id, out _), Is.True);

            budget.Receive("grants:test", price);
            long before = budget.BalanceCents;
            var remove = new RemoveUtilityCommand(p, 10f);
            Apply(remove);
            Assert.That(remove.Reason, Is.Null);
            Assert.That(Em.Exists(conceded.Placed), Is.False);
            Assert.That(remove.BuyOutCents, Is.EqualTo(price));
            Assert.That(budget.BalanceCents, Is.EqualTo(before - price), "the unpaid part and a tenth on it");
            Assert.That(ConcessionContracts.TryGetProject(Em, id, out _), Is.False, "the contract ends at once, not the next month");
            UtilityConcessionSystem.Step(Em, MonthsLater(1));
            Assert.That(budget.BalanceCents, Is.EqualTo(before - price), "no more fees");
        }

        [Test]
        public void TheScenarioEditorRemovesAProjectForNothing()
        {
            BudgetOf(100_000_00);
            var p = new float3(-300, 0, 300);
            var conceded = Concede("water.tower", p);
            Apply(conceded);
            ulong id = PersistentIds.Of(Em, conceded.Placed);
            Assert.That(ProjectRemoval.Refusal(Em, p, 10f, true, out long price), Is.Null);
            Assert.That(price, Is.Zero);
            Assert.That(ProjectRemoval.BuyOut(Em, p, 10f, true), Is.Zero);
            Assert.That(ConcessionContracts.TryGetProject(Em, id, out _), Is.False);
        }

        [Test]
        public void NoProjectConcessionWhereTheRulesHaveNone()
        {
            BudgetOf(100_000_00);
            UtilityRules.Current = UtilityRules.FromOwners((network, part) => network == "water" ? UtilityOwner.Regional : UtilityOwner.Municipal);
            var refused = new ConcedeFacilityCommand("water.tower", new float3(300, 0, 300), 0f, new ConcessionBid(1, 15, 4_000), editor: false);
            Apply(refused);
            Assert.That(refused.Reason, Is.Not.Null);
            Assert.That(refused.Placed, Is.EqualTo(Entity.Null));

            UtilityRules.Current = null;
            var editor = Concede("water.tower", new float3(300, 0, 300), editor: true);
            Apply(editor);
            Assert.That(editor.Reason, Is.Not.Null, "the scenario editor builds for nothing anyway");
        }

        [Test]
        public void ALayersContractLapsesUnlessTheMayorRenewsIt()
        {
            BudgetOf(100_000_00);
            UtilityRules rules = UtilityRules.Default();
            rules.Concessions.TermYears = 1;
            UtilityRules.Current = rules;

            Apply(new SetUtilityOperatorCommand(UtilityLayer.WaterDistribution, UtilityOperator.Concession, editor: false));
            Apply(new SetUtilityOperatorCommand(UtilityLayer.PowerLowVoltage, UtilityOperator.Concession, editor: false));
            ConcessionContracts.TryGet(Em, UtilityLayer.WaterDistribution, out ConcessionContract water);
            Assert.That(water.Renew, Is.False, "it lapses unless renewed");

            var renew = new SetConcessionRenewalCommand(UtilityLayer.PowerLowVoltage, true);
            Apply(renew);
            Assert.That(renew.Reason, Is.Null);
            ConcessionContracts.TryGet(Em, UtilityLayer.PowerLowVoltage, out ConcessionContract power);
            Assert.That(power.Renew, Is.True);

            for (int month = 1; month <= 12; month++) UtilityConcessionSystem.Step(Em, MonthsLater(month));
            Assert.That(UtilityEditor.OperatorOf(Em, UtilityLayer.WaterDistribution), Is.EqualTo(UtilityOperator.Direct), "not renewed: the city takes the service back");
            Assert.That(ConcessionContracts.TryGet(Em, UtilityLayer.WaterDistribution, out _), Is.False);
            Assert.That(UtilityEditor.OperatorOf(Em, UtilityLayer.PowerLowVoltage), Is.EqualTo(UtilityOperator.Concession), "renewed for another term");
            ConcessionContracts.TryGet(Em, UtilityLayer.PowerLowVoltage, out power);
            Assert.That(power.Renewals, Is.EqualTo(1));

            var none = new SetConcessionRenewalCommand(UtilityLayer.WaterDistribution, true);
            Apply(none);
            Assert.That(none.Reason, Is.Not.Null, "no contract left to renew");
        }

        [Test]
        public void ALayerIsBoughtBackThroughTheSameCommand()
        {
            MunicipalBudget budget = BudgetOf(100_000_00);
            Apply(new SetUtilityOperatorCommand(UtilityLayer.PowerLowVoltage, UtilityOperator.Concession, editor: false));
            var buy = new BuyBackConcessionCommand(UtilityLayer.PowerLowVoltage, 0, editor: false);
            Apply(buy);
            Assert.That(buy.Reason, Is.Null);
            Assert.That(UtilityEditor.OperatorOf(Em, UtilityLayer.PowerLowVoltage), Is.EqualTo(UtilityOperator.Direct));
            Assert.That(budget.BalanceCents, Is.EqualTo(100_000_00 - buy.PaidCents));
        }

        [Test]
        public void AProjectContractSurvivesSaveAndLoad()
        {
            BudgetOf(100_000_00);
            var conceded = Concede("water.tower", new float3(300, 0, 300), pick: 2);
            Apply(conceded);
            ulong id = PersistentIds.Of(Em, conceded.Placed);
            Apply(new SetUtilityOperatorCommand(UtilityLayer.PowerLowVoltage, UtilityOperator.Concession, editor: false));
            Apply(new SetConcessionRenewalCommand(UtilityLayer.PowerLowVoltage, true));

            var sections = SaveRegistry.Sections.Where(x => x.Id == "utilities.networks" || x.Id == "utilities.concessions").ToList();
            Assert.That(sections.Count, Is.EqualTo(2));
            ulong saved = WorldSaver.StateHash(Em, sections);
            var warnings = new System.Collections.Generic.List<string>();
            var chunks = WorldSaver.Capture(Em, sections, warnings);
            Assert.That(warnings, Is.Empty);

            using var other = new World("Loaded Concession World");
            Entity clock = other.EntityManager.CreateEntity(typeof(SimClock));
            other.EntityManager.SetComponentData(clock, SimClock.Create(7, April));
            WorldSaver.Restore(other.EntityManager, chunks, sections, warnings);
            Assert.That(WorldSaver.StateHash(other.EntityManager, sections), Is.EqualTo(saved));
            Assert.That(ConcessionContracts.TryGetProject(other.EntityManager, id, out ConcessionContract c), Is.True);
            Assert.That(c.FeeCents, Is.GreaterThan(0));
            Assert.That(c.Bidder, Is.EqualTo(conceded.Bidder), "who bid is kept");
            Assert.That(c.TermYears, Is.EqualTo(conceded.TermYears));
            Assert.That(ConcessionContracts.FacilityOf(other.EntityManager, id), Is.Not.EqualTo(Entity.Null), "the contract still finds its tower");
            Assert.That(ConcessionContracts.TryGet(other.EntityManager, UtilityLayer.PowerLowVoltage, out ConcessionContract power), Is.True);
            Assert.That(power.Renew, Is.True);
            Assert.That(power.RenewAllowed, Is.True);
        }
    }
}
