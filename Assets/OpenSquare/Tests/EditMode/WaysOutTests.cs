using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Politics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A town's first money (issue #882): the ways out of "the city cannot afford it", which apply to the
    /// thing refused and the loan that covers it, and the first small loan that the assembly lets through.
    /// </summary>
    public class WaysOutTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        static WayOutFacts Short(long costCents, long balanceCents = 0) => new WayOutFacts
        {
            CostCents = costCents,
            BalanceCents = balanceCents,
            DebtLimitCents = 10_000_000_00,
            MayBorrow = true,
        };

        [Test]
        public void TheCommandsRefusalsForMoneyAreKnown()
        {
            Assert.That(WaysOut.IsMoneyRefusal("The city cannot afford it."), Is.True);
            Assert.That(WaysOut.IsMoneyRefusal("The city cannot afford this grid."), Is.True);
            Assert.That(WaysOut.IsMoneyRefusal("The city cannot afford a new kind of thing."), Is.True, "a new refusal in the same words counts");
            Assert.That(WaysOut.IsMoneyRefusal("The ground is too steep."), Is.False);
            Assert.That(WaysOut.IsMoneyRefusal(null), Is.False);
        }

        [Test]
        public void TheLoanIsTheSmallestOfferThatCoversTheShortfall()
        {
            Assert.That(WaysOut.LoanCents(Short(3_600_000_00, 3_000_000_00)), Is.EqualTo(1_000_000_00), "600 000 short: the 1 million offer");
            Assert.That(WaysOut.LoanCents(Short(3_600_000_00)), Is.EqualTo(5_000_000_00), "3.6 million short: the 5 million offer");
            Assert.That(WaysOut.LoanCents(Short(0)), Is.EqualTo(1_000_000_00), "a price not known: the smallest offer");

            WayOutFacts big = Short(45_000_000_00);
            big.DebtLimitCents = 100_000_000_00;
            Assert.That(WaysOut.LoanCents(big), Is.EqualTo(45_000_000_00), "past the offers: whole millions");
            big.CostCents = 45_000_000_01;
            Assert.That(WaysOut.LoanCents(big), Is.EqualTo(46_000_000_00));
        }

        [Test]
        public void TheLoanStaysUnderTheDebtLimit()
        {
            WayOutFacts f = Short(3_600_000_00);
            f.DebtCents = 6_000_000_00; // 4 million of room
            Assert.That(WaysOut.LoanCents(f), Is.EqualTo(4_000_000_00), "the 5 million offer does not fit, 4 million does and covers it");
            f.DebtCents = 7_000_000_00; // 3 million of room: not enough
            Assert.That(WaysOut.LoanCents(f), Is.EqualTo(0));
            Assert.That(WaysOut.For(f) & WayOut.Borrow, Is.EqualTo(WayOut.None), "no loan within the limit covers it: borrowing is not offered");
        }

        [Test]
        public void OnlyTheWaysThatApplyAreOffered()
        {
            WayOutFacts f = Short(2_000_000_00);
            Assert.That(WaysOut.For(f), Is.EqualTo(WayOut.Borrow), "a bare refusal: borrow");

            f.MayBorrow = false;
            Assert.That(WaysOut.For(f), Is.EqualTo(WayOut.None), "an office that may not borrow is not offered a loan");
            f.MayBorrow = true;
            f.UnderOversight = true;
            Assert.That(WaysOut.For(f), Is.EqualTo(WayOut.None), "no new loans under the state's oversight");
            f.UnderOversight = false;

            f.FundingTag = ProjectTags.Roads;
            Assert.That(WaysOut.For(f), Is.EqualTo(WayOut.Borrow), "co-funding needs an office that lobbies");
            f.MayLobby = true;
            Assert.That(WaysOut.For(f), Is.EqualTo(WayOut.Borrow | WayOut.StateFunding));
            f.FundingAsked = true;
            Assert.That(WaysOut.For(f), Is.EqualTo(WayOut.Borrow), "already asked: not again");
            f.FundingAsked = false;

            f.StateDraft = true;
            Assert.That(WaysOut.For(f), Is.EqualTo(WayOut.Borrow | WayOut.AskState), "the state's to build: ask it to build, not to co-fund");

            f.ConcessionAllowed = true;
            Assert.That(WaysOut.For(f) & WayOut.Concession, Is.EqualTo(WayOut.None), "an office that may not change the operator");
            f.MayHandOver = true;
            Assert.That(WaysOut.For(f) & WayOut.Concession, Is.EqualTo(WayOut.Concession));
            Assert.That(WaysOut.For(f) & WayOut.ProjectConcession, Is.EqualTo(WayOut.None), "not one facility a concessionaire could build");

            // M13 decision 6: a concession of just this project.
            f.ProjectConcessionAllowed = true;
            Assert.That(WaysOut.For(f) & WayOut.ProjectConcession, Is.EqualTo(WayOut.ProjectConcession));
            f.MayHandOver = false;
            Assert.That(WaysOut.For(f) & (WayOut.ProjectConcession | WayOut.Concession), Is.EqualTo(WayOut.None), "an office that may not hand anything over");
        }

        [Test]
        public void CoFundingAsksForTheStatesShareInWholeTenThousands()
        {
            Assert.That(WaysOut.FundingAskCents(1_000_000_00), Is.EqualTo(700_000_00), "the city pays 30 % of the whole");
            Assert.That(WaysOut.FundingAskCents(1_000_001_00), Is.EqualTo(710_000_00));
            Assert.That(WaysOut.FundingAskCents(0), Is.EqualTo(0));
        }

        [Test]
        public void ATownsFirstSmallLoanIsAStartUpLoan()
        {
            Assert.That(PlayerRequests.IsStartUpLoan(0, 10_000_000_00, 5_000_000_00), Is.True, "half the limit, no debt");
            Assert.That(PlayerRequests.IsStartUpLoan(0, 10_000_000_00, 5_000_000_01), Is.False, "more than half the limit");
            Assert.That(PlayerRequests.IsStartUpLoan(1_000_000_00, 10_000_000_00, 1_000_000_00), Is.False, "a town that already owes");
        }

        [Test]
        public void TheAssemblyLetsATownsFirstSmallLoanThrough()
        {
            // A new town (no households yet) whose assembly is mostly parties that dislike borrowing for growth:
            // the plain loan is voted down, the start-up loan passes with the opposition abstaining.
            PoliticsWorld w = NewTown(out SimpleRules rules);
            rules.Approvals[Decisions.Loan] = new ApprovalRule { By = Approver.Body, BodyId = "assembly" };
            foreach (Party p in w.Parties.Where(p => !p.IsPlayer)) p.Ideology = new Ideology(100, 0, -100, 0);
            int[] seats = w.SeatsIn("assembly").ToArray();
            Assume.That(seats[w.PlayerPartyId] * 2, Is.LessThan(seats.Sum()), "the player's party has no majority of its own");

            Proposal plain = w.Submit(PlayerRequests.Loan(w.PlayerPartyId, 5_000_000_00, 20, "plain"));
            Proposal startUp = w.Submit(PlayerRequests.Loan(w.PlayerPartyId, 5_000_000_00, 20, "start-up", startUp: true));
            Assert.That(startUp.Stage, Is.EqualTo(ProposalStage.AwaitingVote), "it still goes to the vote");
            for (int i = 0; i < 200 && (plain.Vote == null || startUp.Vote == null); i++) w.StepDay((w.Day + 1) * GameCalendar.MsPerDay);

            Assert.That(plain.Vote, Is.Not.Null);
            Assert.That(plain.Vote.Passed, Is.False, "borrowing for growth, voted down by an assembly against it");
            Assert.That(startUp.Vote, Is.Not.Null);
            Assert.That(startUp.Vote.Passed, Is.True, "a town's first small loan passes");
            Assert.That(startUp.Vote.Against, Is.EqualTo(0), "no party votes against it");
        }

        static PoliticsWorld NewTown(out SimpleRules rules)
        {
            rules = new SimpleRules();
            var services = new PoliticsServices { Voters = new StubVoters { Count = () => 0, Seed = 5 } };
            var w = new PoliticsWorld(rules, services, 5, Start);
            w.StepDay(Start);
            return w;
        }
    }
}
