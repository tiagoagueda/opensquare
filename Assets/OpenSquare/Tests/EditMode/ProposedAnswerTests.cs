using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Politics;

namespace OpenSquare.Tests
{
    /// <summary>Issues #1789 and #1791: what a command is told when politics does not let it act, and what waits.</summary>
    public class ProposedAnswerTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        sealed class Land : IProposalPayload
        {
            public int Neighbour;
            public string PayloadId => "test.land";
            public void WritePayload(BinaryWriter o) => o.Write(Neighbour);
        }

        PoliticsWorld m_World;

        [SetUp]
        public void SetUp()
        {
            var rules = new SimpleRules();
            rules.Approvals[Decisions.Fees] = new ApprovalRule { By = Approver.Body, BodyId = "assembly" };
            rules.Approvals[Decisions.Merger] = new ApprovalRule { By = Approver.Body, BodyId = "assembly" };
            m_World = new PoliticsWorld(rules, new PoliticsServices { Voters = new StubVoters { Count = () => 400, Seed = 5 } }, 42, Start);
            m_World.StepDay(Start);
            PoliticsSession.Use(m_World);
        }

        [TearDown]
        public void TearDown() => PoliticsSession.Reset();

        ProposalRequest Fares(long single) => PlayerRequests.TransitFares(m_World.PlayerPartyId, 200, single, 4_000, null, 4_000);

        Proposal TurnedDown(ProposalRequest r)
        {
            Proposal p = m_World.Submit(r);
            Assert.That(p.IsOpen, Is.True, p.ToString());
            p.Stage = ProposalStage.Rejected;
            p.SettledDay = m_World.Day;
            return p;
        }

        [Test]
        public void ProposedOnlyWhileTheProposalIsOpen()
        {
            Assert.That(PoliticsSession.Gate(Fares(250), out Proposal asked), Is.False);
            Assert.That(PoliticsSession.StandsProposed(asked, out string why), Is.True);
            Assert.That(why, Is.Null);

            asked.Stage = ProposalStage.Rejected;
            asked.SettledDay = m_World.Day;
            long days = m_World.RetryDay(Fares(250)) - m_World.Day;
            Assert.That(days, Is.GreaterThan(0));

            Assert.That(PoliticsSession.Gate(Fares(250), out Proposal again), Is.False);
            Assert.That(PoliticsSession.StandsProposed(again, out why), Is.False);
            Assert.That(why, Is.EqualTo(PoliticsSession.WaitWords(days)));
            Assert.That(why, Does.Contain(days.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        [Test]
        public void TheWaitIsNotSkippedByChangingAnOpenProposal()
        {
            ProposalRequest Fee(long cents) => PlayerRequests.Fee(m_World.PlayerPartyId, "waste", "waste", 1_000, cents, null);
            TurnedDown(Fee(1_100));
            Proposal cut = m_World.Submit(Fee(900));
            Assert.That(cut.IsOpen, Is.True, "a cut was not refused");
            int count = m_World.Proposals.Count;

            Assert.That(m_World.RetryDay(Fee(1_200)), Is.GreaterThan(m_World.Day));
            Assert.That(m_World.Preview(Fee(1_200)).RetryDay, Is.EqualTo(m_World.RetryDay(Fee(1_200))));
            Proposal changed = m_World.Submit(Fee(1_200));
            Assert.That(changed.Stage, Is.EqualTo(ProposalStage.Rejected));
            Assert.That(cut.IsOpen, Is.True, "left as it was");
            Assert.That(m_World.Proposal(cut.Id), Is.SameAs(cut));
            Assert.That(m_World.Proposals.Count, Is.EqualTo(count));

            Assert.That(m_World.RetryDay(Fee(900)), Is.EqualTo(0), "the open one asked again does not wait");
            Assert.That(m_World.Submit(Fee(900)), Is.SameAs(cut));
        }

        [Test]
        public void TheSameLandIsAskedForOnlyOnce()
        {
            ProposalRequest Merger(int neighbour, int? sponsor = null) => PlayerRequests.Merger(sponsor ?? m_World.PlayerPartyId, "East", (byte)neighbour, 1_000,
                new Land { Neighbour = neighbour });
            Assert.That(PoliticsSession.AlreadyAsked(Merger(3)), Is.False);
            Proposal open = m_World.Submit(Merger(3));
            Assert.That(PoliticsSession.AlreadyAsked(Merger(3)), Is.True);
            Assert.That(PoliticsSession.AlreadyAsked(Merger(4)), Is.False, "other land");
            int other = m_World.Parties.First(p => p.Id != m_World.PlayerPartyId && p.Id != m_World.MayorPartyId).Id;
            Assert.That(PoliticsSession.AlreadyAsked(Merger(3, other)), Is.False, "another party's asking");
            open.Stage = ProposalStage.Rejected;
            Assert.That(PoliticsSession.AlreadyAsked(Merger(3)), Is.False, "settled: asking again is a new request");
        }
    }
}
