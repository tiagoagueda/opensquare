using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Politics.Policies;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Sky;
using OpenSquare.Simulation.Traffic;
using OpenSquare.UI;
using Unity.Entities;

namespace OpenSquare.Tests
{
    /// <summary>Issue #1789: a command whose proposal waits says so, not "proposed", and the forecast says it before the click.</summary>
    public class RefusedCommandsTests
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
            m_World = new World("Refused commands test");
            Entity clock = m_World.EntityManager.CreateEntity(typeof(SimClock));
            m_World.EntityManager.SetComponentData(clock, SimClock.Create(42, Start));
            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            m_Budget = EconomySession.Start(42, Start, false).Budget;
            PolicySession.BeginGame();
            var rules = new SimpleRules();
            foreach (string kind in new[] { Decisions.Fees, Decisions.Budget, Decisions.Policy, Decisions.ServiceLevel })
            {
                rules.Approvals[kind] = new ApprovalRule { By = Approver.Body, BodyId = "assembly" };
            }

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

        void TurnDown()
        {
            Proposal p = m_Politics.Proposals.Single(x => x.IsOpen);
            p.Stage = ProposalStage.Rejected;
            p.SettledDay = m_Politics.Day;
        }

        [Test]
        public void ARefusedShareOutIsNotShownAsProposed()
        {
            int[] shares = { 2_500, 2_500, 2_500, 2_000 };
            Apply(new SetBudgetSharesCommand(shares, approved: false));
            TurnDown();
            var again = new SetBudgetSharesCommand(shares, approved: false);
            Apply(again);
            Assert.That(again.Proposed, Is.False);
            Assert.That(again.Error, Is.Not.Null);
            Assert.That(m_Budget.Shares, Is.Null);
        }

        [Test]
        public void ARefusedPolicyIsNotShownAsProposed()
        {
            Apply(new EnactPolicyCommand(PolicyDefaults.SpeedLimit, 0, 30, approved: false));
            TurnDown();
            var again = new EnactPolicyCommand(PolicyDefaults.SpeedLimit, 0, 30, approved: false);
            Apply(again);
            Assert.That(again.Proposed, Is.False);
            Assert.That(again.Refusal, Is.Not.Null);
        }

        [Test]
        public void ARefusedWinterServiceIsNotShownAsProposed()
        {
            WinterServiceLevel now = RoadSnowSession.Level;
            WinterServiceLevel asked = now == WinterServiceLevel.Full ? now - 1 : now + 1;
            var first = new SetWinterServiceCommand(asked, approved: false);
            Apply(first);
            Assert.That(first.Proposed, Is.True);
            TurnDown();
            var again = new SetWinterServiceCommand(asked, approved: false);
            Apply(again);
            Assert.That(again.Proposed, Is.False);
            Assert.That(RoadSnowSession.Level, Is.EqualTo(now));
        }

        [Test]
        public void TheForecastSaysTheWaitBeforeTheClick()
        {
            ProposalRequest Fares(PoliticsWorld w) => PlayerRequests.TransitFares(w.PlayerPartyId, 200, 250, 4_000, null, 4_000);
            m_Politics.Submit(Fares(m_Politics));
            TurnDown();
            long days = m_Politics.RetryDay(Fares(m_Politics)) - m_Politics.Day;
            Assert.That(VoteForecasts.Words(Fares), Does.StartWith(PoliticsSession.WaitWords(days)));
        }
    }
}
