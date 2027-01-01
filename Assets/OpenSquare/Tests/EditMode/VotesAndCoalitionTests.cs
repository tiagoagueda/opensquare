using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Politics.Policies;
using OpenSquare.Core.Zoning;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What a vote is won by (issue #1789: the state of the town, trust once, nothing that can be farmed) and what
    /// parties and partners do with theirs (issue #1790).
    /// </summary>
    public class VotesAndCoalitionTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        sealed class City : ICityReadings
        {
            public int Tax = 40, Unemployment = 700;
            public long Debt;
            public long MoneyCents => 0;
            public long DebtCents => Debt;
            public int UnemploymentRateBp => Unemployment;
            public int TaxRateBp(string taxId) => Tax;
        }

        /// <summary>The invented town, whose life may be made miserable.</summary>
        sealed class Town : IVoterDirectory
        {
            public bool Misery;
            readonly StubVoters m_Stub;

            public Town(int households, uint seed) => m_Stub = new StubVoters { Count = () => households, Seed = seed };

            public void GetVoters(List<VoterHousehold> into)
            {
                m_Stub.GetVoters(into);
                if (!Misery) return;
                for (int i = 0; i < into.Count; i++)
                {
                    VoterHousehold v = into[i];
                    v.CommuteMinutes = 95;
                    v.HousingCostShareBp = 7_000;
                    v.ServiceAccessBp = 500;
                    v.PollutionBp = 8_000;
                    v.NoiseBp = 8_000;
                    v.CrimeBp = 7_000;
                    v.Unemployed = 1;
                    into[i] = v;
                }
            }
        }

        /// <summary>Offices as a coalition sees them: free ones, and those a colleague holds.</summary>
        sealed class Offices : IPartnerOffices
        {
            public readonly List<PartnerDepartment> Free = new List<PartnerDepartment> { PartnerDepartment.Treasury, PartnerDepartment.Services };
            public readonly HashSet<PartnerDepartment> Held = new HashSet<PartnerDepartment>();
            public string OfficeFor(PartnerDepartment d) => Free.Contains(d) ? d.ToString() : null;
            public bool RunByColleague(string office, PartnerDepartment d) => office == d.ToString() && Held.Contains(d);
            public void Vacate(string office, PartnerDepartment d) => Held.Remove(d);
        }

        static PoliticsWorld World(out City city, out Town town, uint seed = 3, SimpleRules rules = null, IPartnerOffices offices = null)
        {
            city = new City();
            town = new Town(600, seed);
            var w = new PoliticsWorld(rules ?? new SimpleRules(), new PoliticsServices { Voters = town, City = city, Offices = offices }, seed, Start, new PoliticsSetup());
            w.StepDay(Start);
            return w;
        }

        static PoliticsWorld World(uint seed = 3, SimpleRules rules = null, IPartnerOffices offices = null) => World(out _, out _, seed, rules, offices);

        static void RunDays(PoliticsWorld w, int days)
        {
            for (int i = 0; i < days; i++) w.StepDay((w.Day + 1) * GameCalendar.MsPerDay);
        }

        static void RunUntil(PoliticsWorld w, long day)
        {
            while (w.Day < day) RunDays(w, 1);
        }

        static ProposalRequest TaxRise(PoliticsWorld w, int sponsor) => new ProposalRequest
        {
            Kind = Decisions.TaxRate, Title = "Raise property tax", SponsorParty = sponsor, Stance = new Ideology(-60, 0, 0, 0),
            Effect = new ProposalEffect { Kind = Decisions.TaxRate, Target = "property_residential", Value = 60 },
        };

        /// <summary>A party of one mind with the player, which any mayor can govern with.</summary>
        static Party Kindred(PoliticsWorld w, int number = 1)
        {
            Party p = w.Parties.Where(x => !x.IsPlayer).ElementAt(number - 1);
            p.Ideology = w.PlayerParty.Ideology;
            p.Goals.Clear();
            p.Goals.AddRange(PromiseCatalog.General.Where(g => g.Kind == PromiseKind.Build).Take(3));
            Assert.That(p.Goals.Count, Is.EqualTo(3));
            return p;
        }

        // ------------------------------------------------------------------ what wins a vote (#1789)

        [Test]
        public void TrustIsWorthFortyPointsOnceAndNotInApproval()
        {
            PoliticsWorld w = World();
            HouseholdOpinion o = w.Electorate.Opinions[0];
            VoterHousehold v = w.Electorate.Voters[0];
            var none = new List<Promise>();
            Party player = w.PlayerParty;
            int[] At(int trust)
            {
                player.TrustBp = trust;
                return new[] { Electorate.Utility(o, player, w, none, 3, 0), Electorate.ApprovalOf(o, v, w).Approval };
            }

            int[] low = At(0), middle = At(5_000), high = At(10_000);
            Assert.That(high[0] - middle[0], Is.EqualTo(40));
            Assert.That(middle[0] - low[0], Is.EqualTo(40));
            Assert.That(high[1], Is.EqualTo(low[1]), "approval is of the town as it is, not of the party's name");
        }

        [Test]
        public void TrustDriftsBackToNeutralOverATerm()
        {
            PoliticsWorld w = World();
            Party up = w.Parties[1], down = w.Parties[2];
            up.TrustBp = 9_500;
            down.TrustBp = 500;
            RunDays(w, 365);
            Assert.That(up.TrustBp, Is.InRange(6_500, 8_000), "about half of the way in a year");
            Assert.That(down.TrustBp, Is.InRange(2_000, 3_500));
            RunUntil(w, w.NextElectionDay);
            Assert.That(up.TrustBp, Is.InRange(5_000, 5_400));
            Assert.That(down.TrustBp, Is.InRange(4_600, 5_000));
        }

        [Test]
        public void ATrustedMayorOfAMiserableTownLosesTheElection([Values(3u, 5u, 9u)] uint seed)
        {
            PoliticsWorld w = World(out _, out Town town, seed);
            town.Misery = true;
            long election = w.NextElectionDay; // the next one is set once it is held
            while (w.Day < election)
            {
                w.PlayerParty.TrustBp = 9_500; // whatever was done to earn it
                RunDays(w, 1);
            }

            Assert.That(w.ApprovalBp, Is.LessThan(3_500));
            Assert.That(w.Elections.Count, Is.EqualTo(1));
            Assert.That(w.PlayerIsMayor, Is.False, "the state of the town decides");
        }

        [Test]
        public void ACoalitionLoopIsPaidOnceAndCostsTrustAndAYear()
        {
            PoliticsWorld w = World();
            Party partner = Kindred(w);
            Assert.That(w.ProposeCoalition(partner.Id, out string reason), Is.True, reason);
            int trust = w.PlayerParty.TrustBp;
            foreach (Promise p in w.Promises.Where(p => p.CoalitionTerm).ToList()) w.ReportBuilt(p.Spec.Target);
            RunDays(w, 1);
            Assert.That(w.PlayerParty.TrustBp, Is.EqualTo(trust + 600 * w.Promises.Count(p => p.CoalitionTerm)), "each kept term is thanked");

            trust = w.PlayerParty.TrustBp;
            Assert.That(w.EndCoalition(partner.Id), Is.True);
            Assert.That(w.PlayerParty.TrustBp, Is.EqualTo(trust - PoliticsWorld.CoalitionBreakTrustBp), "ending it costs trust");
            Assert.That(w.ProposeCoalition(partner.Id, out reason), Is.False);
            Assert.That(reason, Is.Not.Null);
            RunDays(w, PoliticsWorld.CoalitionWaitDays - 1);
            Assert.That(w.ProposeCoalition(partner.Id, out _), Is.False, "not within the year");
            RunDays(w, 1);
            Assert.That(w.ProposeCoalition(partner.Id, out reason), Is.True, reason);

            // The same things built again in the same term are no news and earn nothing.
            trust = w.PlayerParty.TrustBp;
            foreach (Promise p in w.OpenPlayerPromises()) w.ReportBuilt(p.Spec.Target);
            RunDays(w, 1);
            Assert.That(w.PlayerParty.TrustBp, Is.LessThanOrEqualTo(trust + 5));
        }

        [Test]
        public void NothingIsPromisedThatChangesNothing()
        {
            PoliticsWorld w = World(out City city, out _);
            city.Tax = 200; // the legal maximum: freezing it is nothing
            city.Unemployment = 0;
            RunUntil(w, w.CampaignStartDay);
            Assert.That(w.PromiseOptions().Any(s => s.Kind == PromiseKind.FreezeTax || s.Kind == PromiseKind.MoreJobs), Is.False);
            var freeze = new PromiseSpec { Kind = PromiseKind.FreezeTax, Target = "property_residential", Topic = Topic.Taxes };
            Assert.That(w.MakePromise(freeze, out string reason), Is.False);
            Assert.That(reason, Is.Not.Null);
            city.Tax = 10; // the legal minimum: there is nothing to cut
            Assert.That(w.PromiseOptions().Any(s => s.Kind == PromiseKind.CutTax), Is.False);
        }

        [Test]
        public void ARoutineVoteIsNoNewsForOrAgainstAnyone()
        {
            PoliticsWorld w = World();
            Proposal p = w.Submit(new ProposalRequest { Kind = Decisions.Budget, Title = "Budget", SponsorParty = w.PlayerPartyId });
            for (int i = 0; i < 60 && p.Vote == null; i++) RunDays(w, 1);
            Assert.That(p.Vote, Is.Not.Null);
            Assert.That(w.News.Items.Where(n => n.Kind == NewsKind.Vote).Select(n => n.Sentiment), Is.All.EqualTo(0));
        }

        // ------------------------------------------------------------------ what was turned down (#1789)

        static Proposal Refused(PoliticsWorld w, ProposalRequest r)
        {
            Proposal p = w.Submit(r);
            Assert.That(p.IsOpen, Is.True);
            foreach (Party x in w.Parties.Where(x => !x.IsPlayer)) x.Ideology = new Ideology(100, 0, 0, 0); // against any rise
            for (int i = 0; i < 60 && p.IsOpen; i++) RunDays(w, 1);
            Assert.That(p.Stage, Is.EqualTo(ProposalStage.Rejected));
            return p;
        }

        [Test]
        public void ARefusedProposalWaitsHalfAYear()
        {
            PoliticsWorld w = World();
            Proposal first = Refused(w, TaxRise(w, w.PlayerPartyId));
            int count = w.Proposals.Count;
            ProposalRequest higher = TaxRise(w, w.PlayerPartyId);
            higher.Effect.Value = 65;
            Proposal again = w.Submit(higher);
            Assert.That(again.Stage, Is.EqualTo(ProposalStage.Rejected), "whatever the figure");
            Assert.That(w.Proposals.Count, Is.EqualTo(count), "never on the agenda");
            Assert.That(w.RetryDay(higher), Is.InRange(first.SettledDay + 180, first.SettledDay + 184));
            Assert.That(w.Preview(higher).RetryDay, Is.EqualTo(w.RetryDay(higher)));

            // Another party's is another matter, and so is another subject.
            Assert.That(w.RetryDay(TaxRise(w, 1)), Is.EqualTo(0));
            ProposalRequest other = TaxRise(w, w.PlayerPartyId);
            other.Effect.Target = "business";
            Assert.That(w.RetryDay(other), Is.EqualTo(0));

            RunUntil(w, w.RetryDay(higher));
            Assert.That(w.Submit(higher).IsOpen, Is.True);
        }

        [Test]
        public void TheWaitIsTheRulesetsAndACheaperOfferIsANewOne()
        {
            var rules = new SimpleRules { RetryMonths = 0 };
            rules.Approvals[Decisions.Loan] = new ApprovalRule { By = Approver.Body, BodyId = "assembly" };
            PoliticsWorld w = World(rules: rules);
            ProposalRequest Loan(long cents) => new ProposalRequest
            {
                Kind = Decisions.Loan, Title = "Borrow", SponsorParty = w.PlayerPartyId, CostCents = cents, Stance = new Ideology(-80, 0, 0, 0),
            };
            Refused(w, Loan(1_000_000_00));
            Assert.That(w.RetryDay(Loan(1_000_000_00)), Is.EqualTo(0), "a ruleset may ask for no wait");
            rules.RetryMonths = 6;
            Assert.That(w.RetryDay(Loan(1_000_000_00)), Is.GreaterThan(w.Day));
            Assert.That(w.RetryDay(Loan(800_000_00)), Is.GreaterThan(w.Day), "a fifth less is the same offer");
            Assert.That(w.RetryDay(Loan(700_000_00)), Is.EqualTo(0));
        }

        [Test]
        public void WhatTheVotersRefusedWaitsAYearThroughASave()
        {
            PoliticsWorld w = World();
            var ruin = new int[Topics.Count];
            for (int t = 0; t < ruin.Length; t++) ruin[t] = -9_000;
            ProposalRequest merger = new ProposalRequest
            {
                Kind = Decisions.Merger, Title = "Merge", SponsorParty = w.PlayerPartyId, CityImpactBp = ruin,
                Effect = new ProposalEffect { Kind = Decisions.Merger, Value = 4 },
            };
            Proposal p = w.Submit(merger);
            for (int i = 0; i < 200 && p.IsOpen; i++) RunDays(w, 1);
            Assert.That(p.Vote?.Referendum, Is.True);
            Assert.That(p.Stage, Is.EqualTo(ProposalStage.Rejected));
            Assert.That(w.RetryDay(merger), Is.EqualTo(p.SettledDay + 365));
            PoliticsWorld b = Load(Save(w));
            Assert.That(b.RetryDay(merger), Is.EqualTo(p.SettledDay + 365));
            merger.Effect.Value = 5;
            Assert.That(b.RetryDay(merger), Is.EqualTo(0), "another neighbour");
        }

        /// <summary>Everything goes to the elected body.</summary>
        static SimpleRules AllToTheBody()
        {
            var rules = new SimpleRules();
            foreach (string kind in new[] { Decisions.Fees, Decisions.Policy, Decisions.Budget, Decisions.TransitLine, Decisions.Agreement, Decisions.SellLand,
                Decisions.Expropriation, Decisions.HeritageDemolition, Decisions.LandUsePlanChange, Decisions.Concession, Decisions.ServiceLevel, GovernanceDecisions.Appointment })
            {
                rules.Approvals[kind] = new ApprovalRule { By = Approver.Body, BodyId = "assembly" };
            }

            return rules;
        }

        /// <summary>Puts a request forward and has it turned down there and then, whatever the parties make of it.</summary>
        static Proposal TurnedDown(PoliticsWorld w, ProposalRequest r)
        {
            Proposal p = w.Submit(r);
            Assert.That(p.IsOpen, Is.True, p.ToString());
            p.Stage = ProposalStage.Rejected;
            p.SettledDay = w.Day;
            return p;
        }

        static void Waits(PoliticsWorld w, ProposalRequest r, string why) => Assert.That(w.RetryDay(r), Is.GreaterThan(w.Day), why);

        static void MayBePut(PoliticsWorld w, ProposalRequest r, string why) => Assert.That(w.RetryDay(r), Is.EqualTo(0), why);

        [Test]
        public void TheOppositeOfWhatWasRefusedDoesNotWait()
        {
            PoliticsWorld w = World(rules: AllToTheBody());
            int me = w.PlayerPartyId;
            TurnedDown(w, PlayerRequests.TransitFares(me, 200, 250, 4_000, null, 4_000));
            Waits(w, PlayerRequests.TransitFares(me, 200, 230, 4_000, null, 4_000), "a smaller rise is a rise");
            MayBePut(w, PlayerRequests.TransitFares(me, 200, 150, 4_000, null, 4_000), "cheaper tickets were not refused");
            MayBePut(w, PlayerRequests.TransitFares(me, 200, 200, 3_000, null, 4_000), "nor a cheaper pass");
            Waits(w, PlayerRequests.TransitFares(me, 200, 200, 5_000, null, 4_000), "a dearer pass is a rise too");

            PolicyCatalog policies = PolicyCatalog.WithDefaults();
            PolicyDefinition cars = policies.Find(PolicyDefaults.AutonomousVehicles);
            TurnedDown(w, PolicyRequests.Enact(cars, PolicyPlace.City, 2, null, me, null));
            Waits(w, PolicyRequests.Enact(cars, PolicyPlace.City, 2, null, me, null), "the same choice");
            MayBePut(w, PolicyRequests.Enact(cars, PolicyPlace.City, 0, null, me, null), "a ban is the opposite of leave to drive alone");

            PolicyDefinition focus = policies.Find(PolicyDefaults.DistrictFocus);
            var place = new PolicyPlace { District = 3, Name = "Harbour", Centre = new MapPoint(500, 500), RadiusM = 400 };
            TurnedDown(w, PolicyRequests.Enact(focus, place, 1, null, me, null));
            Waits(w, PolicyRequests.Enact(focus, place, 1, null, me, null), "the same focus");
            MayBePut(w, PolicyRequests.Enact(focus, place, 2, null, me, null), "another focus");

            PolicyDefinition speed = policies.Find(PolicyDefaults.SpeedLimit);
            TurnedDown(w, PolicyRequests.Enact(speed, place, 30, 40, me, null));
            Waits(w, PolicyRequests.Enact(speed, place, 20, 40, me, null), "lower still");
            MayBePut(w, PolicyRequests.Enact(speed, place, 50, 40, me, null), "higher");

            TurnedDown(w, PlayerRequests.Winter(me, 10, 20, 2, null));
            Waits(w, PlayerRequests.Winter(me, 10, 15, 1, null), "more trucks, if not so many");
            MayBePut(w, PlayerRequests.Winter(me, 10, 5, 0, null), "fewer trucks were not refused");
        }

        [Test]
        public void ARefusedBuyBackIsOfThatFacility()
        {
            PoliticsWorld w = World(rules: AllToTheBody());
            ProposalRequest BuyBack(ulong facility) => ConcessionRequests.BuyBack(w.PlayerPartyId, new LocalText("Water tower"), 50_000_000, null, facility);
            TurnedDown(w, BuyBack(7));
            Waits(w, BuyBack(7), "the same tower");
            MayBePut(w, BuyBack(8), "another of its type");
            MayBePut(w, BuyBack(0), "the network");
        }

        [Test]
        public void ChangingWhatIsOpenIsAboutTheNewValueAndSkipsNoWait()
        {
            PoliticsWorld w = World(rules: AllToTheBody());
            PolicyDefinition speed = PolicyCatalog.WithDefaults().Find(PolicyDefaults.SpeedLimit);
            var place = new PolicyPlace { District = 3, Name = "Harbour", Centre = new MapPoint(500, 500), RadiusM = 400 };
            ProposalRequest Limit(int kmh) => PolicyRequests.Enact(speed, place, kmh, 40, w.PlayerPartyId, null);
            Proposal open = w.Submit(Limit(50));
            Assert.That(open.IsOpen, Is.True);
            Assert.That(w.Submit(Limit(50)), Is.SameAs(open), "asked already");

            // Nothing refused: the open proposal is changed, and is about the new value.
            Proposal changed = w.Submit(Limit(20));
            Assert.That(changed.IsOpen, Is.True);
            Assert.That(changed.Id, Is.EqualTo(open.Id));
            Assert.That(changed.Matter.Id, Is.EqualTo(Limit(20).Matter.Id).And.Not.EqualTo(open.Matter.Id));

            // Turned down, it is the lower limit that waits; and what waits takes no number.
            changed.Stage = ProposalStage.Rejected;
            changed.SettledDay = w.Day;
            Assert.That(w.Submit(Limit(20)).Stage, Is.EqualTo(ProposalStage.Rejected));
            Assert.That(w.Proposals.Count(p => p.Id == changed.Id), Is.EqualTo(1));
            Assert.That(w.Submit(Limit(50)).Id, Is.EqualTo(changed.Id + 1), "the higher one was never refused");

            // With the higher one open, it is not changed into the lower one, which waits; it stays as it was.
            Proposal higher = w.Submit(Limit(50));
            Waits(w, Limit(20), "a change into what was refused");
            Assert.That(w.Preview(Limit(20)).RetryDay, Is.EqualTo(w.RetryDay(Limit(20))));
            Assert.That(w.Submit(Limit(20)).Stage, Is.EqualTo(ProposalStage.Rejected));
            Assert.That(higher.IsOpen, Is.True);
            Assert.That(w.Proposal(higher.Id), Is.SameAs(higher));
        }

        [Test]
        public void OnlyANewScandalBringsASecondMotionInAYear()
        {
            PoliticsWorld w = World();
            Proposal Motion() => w.Proposals.LastOrDefault(p => p.Kind == Decisions.NoConfidence);
            w.ReportFailure(FailureKind.CostOverrun, "Harbour bridge", 100, 300);
            Proposal first = Motion();
            Assert.That(first, Is.Not.Null, "a big scandal");
            first.Stage = ProposalStage.Rejected;
            first.SettledDay = w.Day;
            Assert.That(w.TableNoConfidence(first.SponsorParty), Is.Null, "one a year");
            w.ReportFailure(FailureKind.CostOverrun, "Town hall", 100, 300);
            Assert.That(Motion(), Is.Not.SameAs(first));
            Assert.That(Motion().SponsorParty, Is.EqualTo(first.SponsorParty));
            Assert.That(Motion().IsOpen, Is.True);
        }

        [Test]
        public void ARefusalIsOfOneBuildingNotOfItsNeighbours()
        {
            PoliticsWorld w = World(rules: AllToTheBody());
            int me = w.PlayerPartyId;
            MapPoint here = new MapPoint(100, 100), next = new MapPoint(120, 100);
            var requests = new Func<MapPoint, ProposalRequest>[]
            {
                at => Expropriation.Request(me, 4, 4, 0, 50_000_000, at, false, null),
                at => LandSale.Request(me, 4, 50_000_000, at, null),
                at => HeritageDemolition.Request(me, 1890, 4, 50_000_000, at, null),
                at => HeritageListing.ListRequest(me, 1890, at, null),
                at => HeritageListing.DelistRequest(me, 1890, at, null),
            };
            foreach (Func<MapPoint, ProposalRequest> request in requests)
            {
                TurnedDown(w, request(here));
                Waits(w, request(here), request(here).Title);
                MayBePut(w, request(next), request(next).Title);
            }
        }

        [Test]
        public void ARefusedLineIsKnownByItsStopsNotItsDepot()
        {
            PoliticsWorld w = World(rules: AllToTheBody());
            var depot = new MapPoint(0, 0);
            ProposalRequest Line(params MapPoint[] stops) => PlayerRequests.TransitLine(w.PlayerPartyId, stops.Length, depot, null, stops);
            MapPoint a = new MapPoint(500, 0), b = new MapPoint(1_000, 0), c = new MapPoint(1_500, 0), d = new MapPoint(2_000, 0);
            TurnedDown(w, Line(a, b, c, d));
            Waits(w, Line(a, b, c, d), "the same line");
            Waits(w, Line(a, b, c, new MapPoint(2_000, 900)), "with one stop moved");
            Waits(w, Line(new MapPoint(550, 0), new MapPoint(1_050, 0), new MapPoint(1_550, 0), new MapPoint(2_050, 0)), "with every stop moved along the street");
            MayBePut(w, Line(new MapPoint(-500, 0), new MapPoint(-1_000, 0), new MapPoint(-1_500, 0)), "the other way out of the depot");
            MayBePut(w, Line(a, b, new MapPoint(1_000, 900), new MapPoint(1_000, 1_800)), "half of it elsewhere");
        }

        [Test]
        public void AgreementsAndPeopleAreTurnedDownOneByOne()
        {
            PoliticsWorld w = World(rules: AllToTheBody());
            int me = w.PlayerPartyId;
            ProposalRequest Agreement(AgreementKind kind, AgreementSide side) =>
                Agreements.Request(me, new AgreementTerms { Kind = kind, Partner = 3, Side = side, Quantity = 100, PriceCents = 5_000, SharePermille = 500, Months = 24 }, "Northport", null);
            TurnedDown(w, Agreement(AgreementKind.WasteDisposal, AgreementSide.PartnerProvides));
            Waits(w, Agreement(AgreementKind.WasteDisposal, AgreementSide.PartnerProvides), "the same agreement");
            MayBePut(w, Agreement(AgreementKind.WasteDisposal, AgreementSide.CityProvides), "the other way round");
            MayBePut(w, Agreement(AgreementKind.SharedTransit, AgreementSide.PartnerProvides), "another matter with the same neighbour");

            ProposalRequest Appoint(int person) => new ProposalRequest
            {
                Kind = GovernanceDecisions.Appointment, Title = "Fill the office of {0}", TitleArgs = new object[] { "Deputy" }, SponsorParty = me,
                Matter = ProposalMatter.Office("deputy", 0, person),
            };
            TurnedDown(w, Appoint(1));
            Waits(w, Appoint(1), "the same person");
            MayBePut(w, Appoint(2), "somebody else");
        }

        [Test]
        public void ABudgetTurnedDownDoesNotComeBackAStepAway()
        {
            PoliticsWorld w = World(rules: AllToTheBody());
            int[] now = { 2_500, 2_500, 2_500, 2_500 };
            ProposalRequest Budget(params int[] shares) => PlayerRequests.BudgetShares(w.PlayerPartyId, now, shares, null);
            TurnedDown(w, Budget(3_500, 2_500, 2_500, 1_500));
            Waits(w, Budget(3_500, 2_500, 2_500, 1_500), "the same");
            Waits(w, Budget(3_400, 2_600, 2_500, 1_500), "a step away");
            Waits(w, Budget(4_000, 2_500, 2_500, 1_000), "more of the same");
            MayBePut(w, Budget(3_000, 2_500, 2_500, 2_000), "half of what was asked");
            MayBePut(w, Budget(1_500, 2_500, 2_500, 3_500), "the opposite");
        }

        [Test]
        public void WhatWasTurnedDownIsKnownAgainAfterALoad()
        {
            PoliticsWorld w = World(rules: AllToTheBody());
            MapPoint a = new MapPoint(500, 0), b = new MapPoint(1_000, 0);
            ProposalRequest Line(params MapPoint[] stops) => PlayerRequests.TransitLine(w.PlayerPartyId, stops.Length, new MapPoint(0, 0), null, stops);
            TurnedDown(w, Line(a, b));
            byte[] saved = Save(w);
            using var r = new BinaryReader(new MemoryStream(saved));
            PoliticsWorld loaded = PoliticsWorld.Read(r, AllToTheBody(), new PoliticsServices { Voters = new Town(600, 3), City = new City() });
            Assert.That(Save(loaded), Is.EqualTo(saved));
            Waits(loaded, Line(a, b), "the same line");
            MayBePut(loaded, Line(new MapPoint(-500, 0), new MapPoint(-1_000, 0)), "another");
        }

        [Test]
        public void WhatTheMayorNowDecidesAloneDoesNotWait()
        {
            var rules = AllToTheBody();
            PoliticsWorld w = World(rules: rules);
            ProposalRequest fares = PlayerRequests.TransitFares(w.PlayerPartyId, 200, 250, 4_000, null);
            TurnedDown(w, fares);
            Waits(w, fares, "the assembly said no");
            rules.Approvals[Decisions.Fees] = new ApprovalRule { By = Approver.Mayor };
            MayBePut(w, fares, "nobody else is asked");
            Assert.That(w.Submit(fares).Stage, Is.EqualTo(ProposalStage.Enacted));
        }

        // ------------------------------------------------------------------ how parties vote (#1790)

        [Test]
        public void PartiesOfOppositeViewsVoteDifferentlyOnATax([Values(3u, 7u, 21u)] uint seed)
        {
            PoliticsWorld w = World(seed);
            Party left = w.Parties[1], right = w.Parties[2];
            left.Ideology = new Ideology(-80, 0, 0, 0);
            right.Ideology = new Ideology(80, 0, 0, 0);
            RunDays(w, 8);
            Proposal rise = w.Submit(TaxRise(w, w.PlayerPartyId));
            Assert.That(w.PartyVote(left, rise), Is.EqualTo(Vote.For));
            Assert.That(w.PartyVote(right, rise), Is.EqualTo(Vote.Against));
        }

        [Test]
        public void APartyHearsItsOwnVotersBeforeTheTown()
        {
            PoliticsWorld w = World();
            Proposal p = w.Submit(TaxRise(w, w.PlayerPartyId));
            p.CityFor = p.CityAgainst = 0; // the town is even
            p.VotersOf = new long[w.Parties.Count];
            p.VotersFor = new long[w.Parties.Count];
            p.VotersAgainst = new long[w.Parties.Count];
            p.VotersOf[1] = p.VotersOf[2] = 100;
            p.VotersFor[1] = p.VotersAgainst[2] = 80;
            w.PartyVote(w.Parties[1], p, out PartyBallot one);
            w.PartyVote(w.Parties[2], p, out PartyBallot two);
            Assert.That(one.Voters, Is.EqualTo(60));
            Assert.That(two.Voters, Is.EqualTo(-60));
        }

        [Test]
        public void PlainWorksPassWithoutAMajorityButAContestedProjectDoesNot([Values(3u, 7u, 21u)] uint seed)
        {
            var rules = new SimpleRules();
            rules.Approvals[Decisions.TransitLine] = new ApprovalRule { By = Approver.Body, BodyId = "assembly" };
            PoliticsWorld w = World(seed, rules);
            Assume.That(w.CoalitionHasMajority, Is.False, "the mayor starts without a majority");
            Proposal line = w.Submit(PlayerRequests.TransitLine(w.PlayerPartyId, 3, new MapPoint(100, 200), null));
            Proposal landfill = w.Submit(new ProposalRequest { Kind = Decisions.ContestedProject, Title = "Landfill", SponsorParty = w.PlayerPartyId });
            Assert.That(PoliticsWorld.Disputed(line), Is.False);
            Assert.That(PoliticsWorld.Disputed(landfill), Is.True);
            for (int i = 0; i < 200 && (line.Vote == null || landfill.Vote == null) && (line.IsOpen || landfill.IsOpen); i++) RunDays(w, 1);
            Assert.That(line.Vote?.Passed, Is.True, "plain works still pass (#619)");
            Assert.That(landfill.Vote?.Passed, Is.False, "what the town argues about needs a majority");
        }

        // ------------------------------------------------------------------ partners (#1790)

        [Test]
        public void ADistantPartyRefusesAndANearOneJoins([Values(3u, 7u, 21u, 42u)] uint seed)
        {
            PoliticsWorld w = World(seed);
            Party far = w.Parties[1];
            Ideology me = w.PlayerParty.Ideology;
            far.Ideology = new Ideology(me.Economy > 0 ? -100 : 100, me.Environment > 0 ? -100 : 100, me.Growth > 0 ? -100 : 100, me.Social > 0 ? -100 : 100);
            w.PlayerParty.TrustBp = 9_500;
            Assert.That(w.ProposeCoalition(far.Id, out string reason), Is.False, "no trust buys a party of the opposite views");
            Assert.That(reason, Is.Not.Null);
            Assert.That(w.ProposeCoalition(Kindred(w, 2).Id, out reason), Is.True, reason);
        }

        [Test]
        public void SomeoneCanBeGovernedWithInMostTownsButNotEveryone()
        {
            int towns = 0, all = 0, parties = 0, willing = 0;
            for (uint seed = 1; seed <= 40; seed++)
            {
                PoliticsWorld w = World(seed);
                int here = w.Parties.Count(p => !p.IsPlayer && w.CoalitionScore(p) >= 0);
                parties += w.Parties.Count - 1;
                willing += here;
                if (here > 0) towns++;
                if (here == w.Parties.Count - 1) all++;
            }

            TestContext.WriteLine($"{towns} towns of 40 with a partner, {all} where all would, {willing} of {parties} parties");
            Assert.That(towns, Is.GreaterThanOrEqualTo(30));
            Assert.That(all, Is.LessThanOrEqualTo(8));
        }

        [Test]
        public void EachFurtherPartnerAsksForMore()
        {
            PoliticsWorld w = World(offices: new Offices());
            Party first = Kindred(w), second = Kindred(w, 2);
            int one = w.CoalitionPrice(second, out _, out _).Count;
            Assert.That(w.ProposeCoalition(first.Id, out string reason), Is.True, reason);
            int two = w.CoalitionPrice(second, out _, out _).Count;
            Assert.That(one, Is.EqualTo(1));
            Assert.That(two, Is.EqualTo(2));
            Assert.That(w.ProposeCoalition(second.Id, out reason), Is.True, reason);
            Assert.That(w.Promises.Count(p => p.CoalitionTerm && p.WithParty == first.Id), Is.EqualTo(1));
            Assert.That(w.Promises.Count(p => p.CoalitionTerm && p.WithParty == second.Id), Is.EqualTo(2));
            Assert.That(w.Promises.Where(p => p.CoalitionTerm).All(p => p.DueDay > w.Day && p.DueDay <= w.Day + PoliticsWorld.CoalitionTermDays), Is.True, "with a deadline");
            Assert.That(w.Partners.Select(p => p.Department).Distinct().Count(), Is.EqualTo(2), "each its own department");
        }

        [Test]
        public void APartnerWithAnUnmetTermWarnsThenLeavesAndTakesItsColleagueAlong()
        {
            var offices = new Offices();
            PoliticsWorld w = World(offices: offices);
            Party partner = Kindred(w);
            Assert.That(w.ProposeCoalition(partner.Id, out string reason), Is.True, reason);
            offices.Held.Add(w.PartnerOf(partner.Id).Department);
            Assert.That(w.RunsItsDepartment(w.PartnerOf(partner.Id)), Is.True);

            // Nothing it was promised is done.
            long warned = -1, left = -1;
            long election = w.NextElectionDay;
            while (w.Day < election && left < 0)
            {
                RunDays(w, 1);
                CoalitionPartner p = w.PartnerOf(partner.Id);
                if (p == null) left = w.Day;
                else if (p.Warned && warned < 0) warned = w.Day;
            }

            Assert.That(warned, Is.GreaterThan(0), "it warns the mayor first");
            Assert.That(left - warned, Is.InRange(90, 184), "a quarter ahead, at a quarterly review");
            Assert.That(left, Is.EqualTo(GameCalendar.DayNumber(Start) + PoliticsWorld.CoalitionTermDays), "and leaves when the term runs out");
            Assert.That(w.Coalition.Contains(partner.Id), Is.False);
            Assert.That(offices.Held, Is.Empty, "its colleague goes with it");
            Assert.That(w.News.Items.Any(n => n.Kind == NewsKind.Coalition && n.Headline.Contains("warns the mayor")), Is.True);
        }

        /// <summary>Whatever the day a coalition is signed, and however content the partner is but for its term, it gives the quarter's notice it speaks of.</summary>
        [Test]
        public void AnUnmetTermIsWarnedOfAQuarterAhead([Values(1, 5, 10)] int month, [Values(1, 20)] int day, [Values] bool content)
        {
            var offices = new Offices();
            PoliticsWorld w = World(offices: content ? offices : null);
            w.PlayerParty.Ideology = new Ideology(100, 0, 0, 0);
            Party partner = Kindred(w);
            RunUntil(w, GameCalendar.DaysFromCivil(2026, month, day));
            Assert.That(w.ProposeCoalition(partner.Id, out string reason), Is.True, reason);
            if (content) offices.Held.Add(w.PartnerOf(partner.Id).Department);

            long warned = -1, left = -1;
            for (long n = 1_000; left < 0 && w.Day < w.NextElectionDay - 1; n++)
            {
                if (content && n % 60 == 0) Carry(w, partner.Ideology, n);
                RunDays(w, 1);
                CoalitionPartner p = w.PartnerOf(partner.Id);
                if (p == null) left = w.Day;
                else if (!p.Warned) warned = -1;
                else if (warned < 0) warned = p.WarnedDay;
            }

            Assert.That(left, Is.GreaterThan(0), "nothing it was promised was done");
            Assert.That(warned, Is.GreaterThan(0), "it warned");
            Assert.That(left - warned, Is.GreaterThanOrEqualTo(PoliticsWorld.PartnerNoticeDays));
        }

        [Test]
        public void ATermMetAfterTheWarningContentsThePartner()
        {
            var offices = new Offices();
            PoliticsWorld w = World(offices: offices);
            Party partner = Kindred(w);
            Assert.That(w.ProposeCoalition(partner.Id, out string reason), Is.True, reason);
            CoalitionPartner p = w.PartnerOf(partner.Id);
            offices.Held.Add(p.Department);
            for (int i = 0; i < PoliticsWorld.CoalitionTermDays && !p.Warned; i++) RunDays(w, 1);
            Assert.That(w.News.Items.Any(n => n.Kind == NewsKind.Coalition && n.Headline.Contains("unless this is done in time")), Is.True);
            foreach (Promise t in w.Promises.Where(t => t.CoalitionTerm).ToList()) w.ReportBuilt(t.Spec.Target);
            RunDays(w, 200);
            Assert.That(w.Coalition.Contains(partner.Id), Is.True);
            Assert.That(p.Warned, Is.False);
        }

        [Test]
        public void APartnerGovernedAgainstWarnsAndLeavesAQuarterLater()
        {
            PoliticsWorld w = World();
            w.PlayerParty.Ideology = new Ideology(100, 0, 0, 0);
            Party partner = Kindred(w);
            Assert.That(w.ProposeCoalition(partner.Id, out string reason), Is.True, reason);
            long warned = -1, left = -1, end = w.Day + 365;
            for (long n = 1_000; left < 0 && w.Day < end; n++)
            {
                if (n % 20 == 0) Carry(w, new Ideology(-100, 0, 0, 0), n);
                RunDays(w, 1);
                CoalitionPartner p = w.PartnerOf(partner.Id);
                if (p == null) left = w.Day;
                else if (p.Warned && warned < 0) warned = w.Day;
            }

            Assert.That(warned, Is.GreaterThan(0));
            Assert.That(left - warned, Is.InRange(89, 93));
        }

        [Test]
        public void AContentPartnerStays()
        {
            var offices = new Offices();
            PoliticsWorld w = World(offices: offices);
            Party partner = Kindred(w);
            Assert.That(w.ProposeCoalition(partner.Id, out string reason), Is.True, reason);
            offices.Held.Add(w.PartnerOf(partner.Id).Department);
            foreach (Promise p in w.Promises.Where(p => p.CoalitionTerm).ToList()) w.ReportBuilt(p.Spec.Target);
            RunUntil(w, w.NextElectionDay - 1);
            Assert.That(w.Coalition.Contains(partner.Id), Is.True);
            Assert.That(w.MoodOf(w.PartnerOf(partner.Id)).Sum, Is.GreaterThanOrEqualTo(PoliticsWorld.PartnerPatience));
        }

        [Test]
        public void APartnerInTheTreasuryMovesTaxesItsWay([Values] bool colleagueInOffice)
        {
            var offices = new Offices();
            offices.Free.Remove(PartnerDepartment.Services);
            PoliticsWorld w = World(offices: offices);
            Party partner = Kindred(w);
            Assert.That(w.ProposeCoalition(partner.Id, out string reason), Is.True, reason);
            Assert.That(w.PartnerOf(partner.Id).Department, Is.EqualTo(PartnerDepartment.Treasury));
            if (colleagueInOffice) offices.Held.Add(PartnerDepartment.Treasury);
            foreach (Promise p in w.Promises.Where(p => p.CoalitionTerm).ToList()) w.ReportBuilt(p.Spec.Target); // content with the rest
            partner.Ideology = new Ideology(100, 0, 0, 0); // low taxes
            RunUntil(w, GameCalendar.DaysFromCivil(2027, 1, 2));
            Proposal cut = w.Proposals.FirstOrDefault(p => p.Kind == Decisions.TaxRate && p.SponsorParty == w.PlayerPartyId);
            if (!colleagueInOffice)
            {
                Assert.That(cut, Is.Null, "not before a colleague holds the office");
                return;
            }

            Assert.That(w.Coalition.Contains(partner.Id), Is.True);
            Assert.That(cut, Is.Not.Null);
            Assert.That(cut.Effect.Value, Is.LessThan(40));
        }

        [Test]
        public void ThePartnerInTheTreasuryKeepsTheMayorsFreeze([Values] bool frozen)
        {
            var offices = new Offices();
            offices.Free.Remove(PartnerDepartment.Services);
            PoliticsWorld w = World(offices: offices);
            Party partner = Kindred(w);
            if (frozen)
            {
                partner.Goals.Insert(0, new PromiseSpec { Kind = PromiseKind.FreezeTax, Target = "property_residential", Topic = Topic.Taxes, Text = "Freeze {0}" });
            }

            Assert.That(w.ProposeCoalition(partner.Id, out string reason), Is.True, reason);
            Assert.That(w.OpenPlayerPromises().Any(p => p.Spec.Kind == PromiseKind.FreezeTax), Is.EqualTo(frozen));
            offices.Held.Add(PartnerDepartment.Treasury);
            foreach (Promise p in w.Promises.Where(p => p.CoalitionTerm && p.Spec.Kind == PromiseKind.Build).ToList()) w.ReportBuilt(p.Spec.Target);
            partner.Ideology = new Ideology(-100, 0, 0, 0); // high taxes
            RunUntil(w, GameCalendar.DaysFromCivil(2027, 1, 2));
            Assert.That(w.Coalition.Contains(partner.Id), Is.True);
            Assert.That(w.Proposals.Any(p => p.Kind == Decisions.TaxRate && p.SponsorParty == w.PlayerPartyId), Is.EqualTo(!frozen));
        }

        [Test]
        public void APartyThatLeftAnotherMayorHasNothingAgainstThePlayer()
        {
            PoliticsWorld w = World();
            Party partner = Kindred(w), other = w.Parties.First(p => !p.IsPlayer && p != partner);
            void Seat(int party) => typeof(PoliticsWorld).GetProperty(nameof(PoliticsWorld.MayorPartyId)).SetValue(w, party);
            Assert.That(w.ProposeCoalition(partner.Id, out string reason), Is.True, reason);
            // The same government under another mayor, whose partner has had enough; then the player is back in office.
            Seat(other.Id);
            Assert.That(w.LeaveGovernment(partner.Id), Is.True);
            Seat(w.PlayerPartyId);
            Assert.That(w.ProposeCoalition(partner.Id, out reason), Is.True, reason);
        }

        /// <summary>The mayor's side carries something by vote that suits <paramref name="stance"/>.</summary>
        static void Carry(PoliticsWorld w, Ideology stance, long value)
        {
            Proposal p = w.Submit(new ProposalRequest
            {
                Kind = Decisions.Fees, Title = "Change a fee", SponsorParty = w.MayorPartyId, Stance = stance, Effect = new ProposalEffect { Kind = Decisions.Fees, Target = "waste", Value = value },
            });
            Assert.That(p.Stage, Is.EqualTo(ProposalStage.Enacted), "the mayor's own under these rules");
            p.Vote = new VoteRecord { Day = w.Day, Passed = true };
        }

        /// <summary>Nobody but the player decides what the player's party does in another mayor's government.</summary>
        [Test]
        public void ThePlayersPartyNeverLeavesAGovernmentByItself()
        {
            PoliticsWorld w = World();
            int me = w.PlayerPartyId;
            w.PlayerParty.Ideology = new Ideology(100, 0, 0, 0);
            Party old = w.Parties.Where(p => !p.IsPlayer).ElementAt(0), next = w.Parties.Where(p => !p.IsPlayer).ElementAt(1);
            typeof(PoliticsWorld).GetProperty(nameof(PoliticsWorld.MayorPartyId)).SetValue(w, old.Id);
            var seats = (int[])w.SeatsIn("assembly");
            Array.Clear(seats, 0, seats.Length);
            seats[old.Id] = 4;
            seats[next.Id] = 12;
            seats[me] = 5;
            Proposal motion = w.TableNoConfidence(next.Id);
            Assert.That(motion, Is.Not.Null);
            Assert.That(w.SetPlayerVote(motion.Id, Vote.For), Is.True);
            for (int i = 0; i < 200 && motion.IsOpen; i++) RunDays(w, 1);
            Assert.That(w.MayorPartyId, Is.EqualTo(next.Id), "the motion passes");
            Assert.That(w.InCoalition(me), Is.True, "with those who backed it");

            // A year against the player's line.
            long year = w.Day + 365;
            for (long n = 1_000; w.Day < year; n++)
            {
                if (n % 20 == 0) Carry(w, new Ideology(-100, 0, 0, 0), n);
                RunDays(w, 1);
            }

            Assert.That(w.PartnerOf(me), Is.Null);
            Assert.That(w.InCoalition(me), Is.True);
        }

        [Test]
        public void AColleagueTheAssemblyRefusesIsNotTheMayorsFault()
        {
            PoliticsWorld w = World(rules: AllToTheBody(), offices: new Offices());
            Party party = Kindred(w);
            Assert.That(w.ProposeCoalition(party.Id, out string reason), Is.True, reason);
            CoalitionPartner partner = w.PartnerOf(party.Id);
            ProposalRequest colleague = new ProposalRequest
            {
                Kind = GovernanceDecisions.Appointment, Title = "Fill the office of {0}", TitleArgs = new object[] { partner.Office }, SponsorParty = w.PlayerPartyId,
                Matter = ProposalMatter.Office(partner.Office, 0, GovernanceActors.Ai, new[] { "finance.taxes" }),
            };
            RunDays(w, PoliticsWorld.DepartmentPatienceDays);
            Assert.That(w.MoodOf(partner).Department, Is.LessThan(0), "nobody was put forward");
            TurnedDown(w, colleague);
            Assert.That(w.MoodOf(partner).Department, Is.EqualTo(0), "the mayor did their part");
        }

        // ------------------------------------------------------------------ the town's own offices

        static GovernanceState Government(bool treasurer)
        {
            IReadOnlyDictionary<string, object> Map(params (string, object)[] e) => e.ToDictionary(x => x.Item1, x => x.Item2);
            IReadOnlyList<object> List(params object[] items) => items;
            var offices = new List<object>
            {
                Map(("id", "mayor"), ("level", "town"), ("head", true), ("playable", true), ("body", "council"), ("elected_by", "council"), ("permissions", List("*"))),
                Map(("id", "councillor"), ("level", "town"), ("body", "council"), ("elected_by", "council"), ("playable", true), ("max_holders", 21.0), ("permissions", List("politics.vote"))),
                Map(("id", "deputy"), ("level", "town"), ("appointed_by", "mayor"), ("playable", true), ("permissions", List("politics.vote")),
                    ("delegable", List("finance.*", "services.*"))),
            };
            if (treasurer) offices.Add(Map(("id", "treasurer"), ("level", "town"), ("appointed_by", "mayor"), ("playable", true), ("permissions", List("finance.*"))));
            GovernanceDefinition d = GovernanceReader.Read(new DataTable(Map(
                ("id", "town"), ("levels", List(Map(("id", "town"), ("kind", "municipality")))), ("bodies", List(Map(("id", "council"), ("level", "town")))),
                ("offices", offices), ("opposition_office", "councillor")), "test"), "test");
            var s = new GovernanceState(d, VacancyPolicy.AppointerActs);
            s.SyncElection(0, true);
            return s;
        }

        [Test]
        public void ADepartmentIsAnOfficeOfTheTownsOwnGovernment()
        {
            GovernanceState s = Government(treasurer: true);
            var offices = new GovernanceOffices(() => s);
            Assert.That(offices.OfficeFor(PartnerDepartment.Treasury), Is.EqualTo("treasurer"), "an office with the powers of its own");
            Assert.That(offices.OfficeFor(PartnerDepartment.Services), Is.EqualTo("deputy"), "else one they are delegated to");
            Assert.That(offices.RunByColleague("treasurer", PartnerDepartment.Treasury), Is.False);
            Assert.That(s.Appoint(0, "treasurer", GovernanceActors.Ai).IsDone, Is.True);
            Assert.That(offices.RunByColleague("treasurer", PartnerDepartment.Treasury), Is.True);
            offices.Vacate("treasurer", PartnerDepartment.Treasury);
            Assert.That(offices.RunByColleague("treasurer", PartnerDepartment.Treasury), Is.False);
        }

        [Test]
        public void AColleagueWithTwoDepartmentsKeepsTheOther()
        {
            GovernanceState s = Government(treasurer: false);
            var offices = new GovernanceOffices(() => s);
            GovernanceDefinition d = s.Definition;
            OfficeDefinition deputy = d.Office("deputy");
            Assert.That(offices.OfficeFor(PartnerDepartment.Treasury), Is.EqualTo("deputy"));
            string[] both = GovernanceOffices.DelegationFor(d, deputy, PartnerDepartment.Treasury)
                .Concat(GovernanceOffices.DelegationFor(d, deputy, PartnerDepartment.Services)).ToArray();
            Assert.That(both, Is.Not.Empty);
            Assert.That(s.Appoint(0, "deputy", GovernanceActors.Ai, both).IsDone, Is.True);
            Assert.That(offices.RunByColleague("deputy", PartnerDepartment.Treasury), Is.True);
            Assert.That(offices.RunByColleague("deputy", PartnerDepartment.Services), Is.True);
            offices.Vacate("deputy", PartnerDepartment.Treasury);
            Assert.That(offices.RunByColleague("deputy", PartnerDepartment.Treasury), Is.False);
            Assert.That(offices.RunByColleague("deputy", PartnerDepartment.Services), Is.True);
        }

        // ------------------------------------------------------------------ saves

        static byte[] Save(PoliticsWorld w)
        {
            using var m = new MemoryStream();
            using (var o = new BinaryWriter(m)) w.Write(o);
            return m.ToArray();
        }

        static PoliticsWorld Load(byte[] saved, int version = PoliticsWorld.SaveVersion, IPartnerOffices offices = null)
        {
            using var r = new BinaryReader(new MemoryStream(saved));
            return PoliticsWorld.Read(r, new SimpleRules(), new PoliticsServices { Voters = new Town(600, 3), City = new City(), Offices = offices }, version);
        }

        [Test]
        public void PartnersAndThoseWhoLeftAreSavedAndOlderSavesHaveNone()
        {
            var offices = new Offices();
            PoliticsWorld w = World(offices: offices);
            Party stays = Kindred(w), goes = Kindred(w, 2);
            Assert.That(w.ProposeCoalition(goes.Id, out string reason), Is.True, reason);
            Assert.That(w.EndCoalition(goes.Id), Is.True);
            Assert.That(w.ProposeCoalition(stays.Id, out reason), Is.True, reason);
            w.National.BudgetTransferFactorBp = 9_100;
            byte[] saved = Save(w);
            PoliticsWorld b = Load(saved, offices: offices);
            Assert.That(b.National.BudgetTransferFactorBp, Is.EqualTo(9_100), "before them, in the same version (#1794)");
            Assert.That(Save(b), Is.EqualTo(saved));
            CoalitionPartner p = b.PartnerOf(stays.Id);
            Assert.That(p, Is.Not.Null);
            Assert.That(p.SinceDay, Is.EqualTo(w.Day));
            Assert.That(p.Department, Is.EqualTo(w.PartnerOf(stays.Id).Department));
            Assert.That(p.Office, Is.EqualTo(w.PartnerOf(stays.Id).Office));
            Assert.That(b.ProposeCoalition(goes.Id, out _), Is.False, "it left less than a year ago");

            // Version 18 ends before them.
            using var tail = new MemoryStream();
            using (var o = new BinaryWriter(tail))
            {
                w.WriteCoalition(o);
                w.WriteMatters(o);
            }

            byte[] older = saved.Take(saved.Length - PoliticsSaveBytes.Version19(w)).ToArray();
            PoliticsWorld old = Load(older, 18, offices);
            Assert.That(old.Coalition.Contains(stays.Id), Is.True);
            Assert.That(old.Partners, Is.Empty);
            Assert.That(Save(old).Take(older.Length), Is.EqualTo(older));
            Assert.That(Save(Load(older.Concat(new byte[PoliticsSaveBytes.EmptyVersion19]).ToArray(), offices: offices)), Is.EqualTo(Save(old)), "as the save section upgrades it");
            RunDays(old, 100);
            Assert.That(old.Partners.Count == 1 || !old.Coalition.Contains(stays.Id), Is.True, "it is judged from the next quarter on");

            byte[] bad = (byte[])saved.Clone();
            bad[saved.Length - tail.ToArray().Length + 3] = 0x7F;
            Assert.Throws<InvalidDataException>(() => Load(bad), "a hostile count is refused");
        }
    }
}
