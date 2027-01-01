using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Politics;

namespace OpenSquare.Tests
{
    /// <summary>Issue #1791: asking again changes the open proposal instead of filing another, and its forecast changes nothing.</summary>
    public class PendingProposalsTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        sealed class Payload : IProposalPayload
        {
            public int Value;
            public string PayloadId => "test.pending";
            public void WritePayload(BinaryWriter o) => o.Write(Value);
        }

        static PoliticsWorld World(SimpleRules rules = null)
        {
            rules ??= new SimpleRules();
            foreach (string kind in new[] { Decisions.Fees, Decisions.Budget, Decisions.Loan, Decisions.Works })
            {
                if (!rules.Approvals.ContainsKey(kind)) rules.Approvals[kind] = new ApprovalRule { By = Approver.Body, BodyId = "assembly" };
            }

            var w = new PoliticsWorld(rules, new PoliticsServices { Voters = new StubVoters { Count = () => 400, Seed = 5 } }, 42, Start);
            w.StepDay(Start);
            return w;
        }

        static Proposal Fee(PoliticsWorld w, long cents, string id = "waste", int? sponsor = null) =>
            w.Submit(PlayerRequests.Fee(sponsor ?? w.PlayerPartyId, id, id, 1_000, cents, null));

        static int Open(PoliticsWorld w) => w.Proposals.Count(p => p.IsOpen);

        [Test]
        public void TwoClicksLeaveOneProposal()
        {
            PoliticsWorld w = World();
            int before = Open(w);
            Proposal first = Fee(w, 1_100);
            Assert.That(Fee(w, 1_100), Is.SameAs(first), "asked already");
            Assert.That(Open(w), Is.EqualTo(before + 1));

            w.StepDay(Start + 2 * GameCalendar.MsPerDay);
            Proposal changed = Fee(w, 1_200);
            Assert.That(Open(w), Is.EqualTo(before + 1), "changed in place");
            Assert.That(changed.Id, Is.EqualTo(first.Id));
            Assert.That(changed.Effect.Value, Is.EqualTo(1_200));
            Assert.That(w.Proposal(first.Id), Is.SameAs(changed));
            Assert.That(changed.StageEndsDay, Is.GreaterThan(first.StageEndsDay), "another amount has its own notice before the vote");
            Assert.That(w.PendingFor(ProposalSubjects.Fee("waste"), w.PlayerPartyId), Is.SameAs(changed));
        }

        [Test]
        public void OtherThingsAndOtherPartiesKeepTheirOwnProposals()
        {
            PoliticsWorld w = World();
            int before = Open(w);
            Fee(w, 1_100);
            Fee(w, 1_100, "water");
            Fee(w, 1_100, sponsor: w.Parties.First(p => p.Id != w.PlayerPartyId && p.Id != w.MayorPartyId).Id);
            Assert.That(Open(w), Is.EqualTo(before + 3));
        }

        [Test]
        public void SignaturesAgainstItStayWhenItIsChanged()
        {
            PoliticsWorld w = World();
            Proposal p = Fee(w, 1_100);
            p.Petition = new Petition { Signatures = 25, Needed = 100 };
            Assert.That(Fee(w, 1_300).Petition, Is.SameAs(p.Petition));
        }

        [Test]
        public void BackToTheValueInForceWithdrawsIt()
        {
            PoliticsWorld w = World();
            Proposal p = Fee(w, 1_100);
            Assert.That(w.WithdrawPending(ProposalSubjects.Fee("waste"), w.PlayerPartyId), Is.True);
            Assert.That(p.Stage, Is.EqualTo(ProposalStage.Withdrawn));
            Assert.That(w.PendingFor(ProposalSubjects.Fee("waste"), w.PlayerPartyId), Is.Null);
        }

        [Test]
        public void AnExactRepeatIsRefusedButAnotherOfItsKindIsNot()
        {
            PoliticsWorld w = World();
            int before = Open(w);
            ProposalRequest Works(int value) => new ProposalRequest { Kind = Decisions.Works, Title = "Works", SponsorParty = w.PlayerPartyId, Payload = new Payload { Value = value } };
            Proposal a = w.Submit(Works(1));
            Assert.That(w.Submit(Works(1)), Is.SameAs(a));
            Assert.That(w.Submit(Works(2)), Is.Not.SameAs(a));
            Proposal loan = w.Submit(PlayerRequests.Loan(w.PlayerPartyId, 1_000_000_00, 10, null));
            Assert.That(w.Submit(PlayerRequests.Loan(w.PlayerPartyId, 1_000_000_00, 10, null)), Is.SameAs(loan));
            Assert.That(w.Submit(PlayerRequests.Loan(w.PlayerPartyId, 5_000_000_00, 10, null)), Is.Not.SameAs(loan));
            Assert.That(Open(w), Is.EqualTo(before + 4));
        }

        [Test]
        public void TwoShareChangesBothSurviveTheVote()
        {
            PoliticsWorld w = World();
            int[] inForce = { 2_500, 2_500, 2_000, 2_000 };
            int[] first = BudgetDraft.Shifted(BudgetDraft.Start(inForce, null), 0, 500);
            w.Submit(PlayerRequests.BudgetShares(w.PlayerPartyId, inForce, first, null));

            Proposal pending = w.PendingFor(ProposalSubjects.Budget, w.PlayerPartyId);
            int[] second = BudgetDraft.Shifted(BudgetDraft.Start(inForce, pending), 1, 500);
            Proposal p = w.Submit(PlayerRequests.BudgetShares(w.PlayerPartyId, inForce, second, null));

            Assert.That(p.Id, Is.EqualTo(pending.Id));
            Assert.That(Departments.Parse(p.Effect.Target), Is.EqualTo(new[] { 3_000, 3_000, 2_000, 2_000 }));
        }

        [Test]
        public void AFirstShareOutIsShownWhileItIsAskedFor()
        {
            PoliticsWorld w = World();
            Assert.That(BudgetDraft.NothingAsked(null, null), Is.True, "nothing shared out, nothing asked: the panel offers to");
            int[] suggested = { 4_000, 3_000, 2_000, 1_000 };
            w.Submit(PlayerRequests.BudgetShares(w.PlayerPartyId, null, suggested, null));

            Proposal pending = w.PendingFor(ProposalSubjects.Budget, w.PlayerPartyId);
            Assert.That(BudgetDraft.NothingAsked(null, pending), Is.False, "asked: not offered a second time");
            Assert.That(BudgetDraft.Start(null, pending), Is.EqualTo(suggested), "edited on from what is asked");
        }

        [Test]
        public void WhatIsDecidedAtOnceIsJustWhatSubmitEnacts([Values] bool decree, [Values] bool asState, [Values] bool players,
            [Values(Approver.Mayor, Approver.Body, Approver.State)] Approver by)
        {
            var rules = new SimpleRules();
            rules.Approvals[Decisions.Works] = new ApprovalRule { By = by, BodyId = "assembly" };
            PoliticsWorld w = World(rules);
            w.RuleByDecree = decree;
            if (asState) w.StateRoles = StatePlayers.Local;
            int sponsor = players ? w.PlayerPartyId : w.Parties.First(p => p.Id != w.PlayerPartyId && p.Id != w.MayorPartyId).Id;
            foreach (string kind in new[] { Decisions.Works, Decisions.NoConfidence })
            {
                var r = new ProposalRequest { Kind = kind, Title = "Asked", SponsorParty = sponsor };
                bool said = w.DecidedAtOnce(r);
                Assert.That(said, Is.EqualTo(w.Submit(r).Stage == ProposalStage.Enacted), kind);
            }
        }

        [Test]
        public void AForecastChangesNothingAndCountsEverySeat()
        {
            PoliticsWorld w = World();
            Proposal p = Fee(w, 1_100);
            byte[] before = Saved(w);
            VotePreview f = w.Forecast(p);
            Assert.That(Saved(w), Is.EqualTo(before));
            Assert.That(f.DecidedBy, Is.EqualTo(Approver.Body));
            Assert.That(f.SeatsTotal, Is.EqualTo(w.TotalSeats("assembly")));
            Assert.That(f.SeatsFor + f.SeatsAgainst, Is.InRange(1, f.SeatsTotal));
        }

        static byte[] Saved(PoliticsWorld w)
        {
            using var bytes = new MemoryStream();
            using (var o = new BinaryWriter(bytes)) w.Write(o);
            return bytes.ToArray();
        }
    }
}
