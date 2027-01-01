using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Politics.Policies;
using OpenSquare.Core.Setup;
using Unity.Entities;

namespace OpenSquare.Tests
{
    /// <summary>Issue #1791: a command that asks for what is in force already takes the open proposal back.</summary>
    public class AskedBackTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        World m_World;
        PoliticsWorld m_Politics;
        MunicipalBudget m_Budget;

        [SetUp]
        public void SetUp()
        {
            GameSetup.Current = new GameSetup();
            GameSession.IsScenarioEditor = false;
            m_World = new World("Asked back test");
            Entity clock = m_World.EntityManager.CreateEntity(typeof(SimClock));
            m_World.EntityManager.SetComponentData(clock, SimClock.Create(42, Start));
            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            m_Budget = EconomySession.Start(42, Start, false).Budget;
            PolicySession.BeginGame();
            var rules = new SimpleRules(); // the assembly votes the budget
            rules.Approvals[Decisions.Policy] = new ApprovalRule { By = Approver.Body, BodyId = "assembly" };
            m_Politics = new PoliticsWorld(rules, new PoliticsServices { Voters = new StubVoters { Count = () => 400, Seed = 5 } }, 42, Start);
            m_Politics.StepDay(Start);
            PoliticsSession.Use(m_Politics);
        }

        [TearDown]
        public void TearDown()
        {
            PoliticsSession.Reset();
            EconomySession.Reset();
            PolicySession.BeginGame();
            GameSetup.Current = new GameSetup();
            m_World.Dispose();
        }

        void Apply(ISimCommand command) => command.Apply(m_World.EntityManager, 0);

        Proposal Pending(string subject) => m_Politics.PendingFor(subject, m_Politics.PlayerPartyId);

        [Test]
        public void StoppingTheShareOutTakesBackTheSharesAskedFor()
        {
            var ask = new SetBudgetSharesCommand(new[] { 2_500, 2_500, 2_500, 2_000 }, approved: false);
            Apply(ask);
            Assert.That(ask.Proposed, Is.True);
            Proposal p = Pending(ProposalSubjects.Budget);
            Assert.That(p, Is.Not.Null);

            Apply(new SetBudgetSharesCommand(null, approved: false));
            Assert.That(p.Stage, Is.EqualTo(ProposalStage.Withdrawn), "it would turn sharing back on");
            Assert.That(m_Budget.Shares, Is.Null);
        }

        [Test]
        public void ThePolicyInForceTakesBackAnotherValue()
        {
            string subject = ProposalSubjects.Policy(PolicyDefaults.SpeedLimit, 0);
            PolicySession.Book.Enact(PolicyDefaults.SpeedLimit, 0, 40, 0);
            Apply(new EnactPolicyCommand(PolicyDefaults.SpeedLimit, 0, 30, approved: false));
            Proposal p = Pending(subject);
            Assert.That(p, Is.Not.Null);

            var back = new EnactPolicyCommand(PolicyDefaults.SpeedLimit, 0, 40, approved: false);
            Apply(back);
            Assert.That(back.Refusal, Is.Null);
            Assert.That(p.Stage, Is.EqualTo(ProposalStage.Withdrawn));

            Apply(back);
            Assert.That(back.Refusal, Is.Not.Null, "nothing open to take back: in force already");
        }

        [Test]
        public void RepealingAPolicyOnlyAskedForTakesItBack()
        {
            Apply(new EnactPolicyCommand(PolicyDefaults.SpeedLimit, 0, 30, approved: false));
            Proposal p = Pending(ProposalSubjects.Policy(PolicyDefaults.SpeedLimit, 0));
            Assert.That(p, Is.Not.Null);
            var repeal = new RepealPolicyCommand(PolicyDefaults.SpeedLimit, 0, approved: false);
            Apply(repeal);
            Assert.That(repeal.Refusal, Is.Null);
            Assert.That(p.Stage, Is.EqualTo(ProposalStage.Withdrawn));
        }
    }
}
