using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Explain;
using OpenSquare.Core.Politics;

namespace OpenSquare.Tests
{
    /// <summary>How long the last blocks of a politics save are, for tests that rebuild an older layout from a current one.</summary>
    static class PoliticsSaveBytes
    {
        /// <summary>The blocks of versions 16 and 17 at the very end: the interest groups (issue #756) and the mayors' terms (#656).</summary>
        internal static int Groups(PoliticsWorld w)
        {
            using var bytes = new MemoryStream();
            using var o = new BinaryWriter(bytes);
            w.WriteGroups(o);
            o.Flush();
            return (int)bytes.Length + Legacy(w);
        }

        /// <summary>The version 17 block and all after it (<see cref="Version19"/>).</summary>
        internal static int Legacy(PoliticsWorld w)
        {
            using var bytes = new MemoryStream();
            using var o = new BinaryWriter(bytes);
            w.WriteLegacy(o);
            o.Flush();
            return (int)bytes.Length + Version19(w);
        }

        /// <summary>The version 19 blocks, the last ones: this budget year's state transfers and the year (#1794), who asked (#1796), the coalition's (#1790) and what proposals are about (#1789).</summary>
        internal static int Version19(PoliticsWorld w)
        {
            using var bytes = new MemoryStream();
            using var o = new BinaryWriter(bytes);
            w.WriteIssuers(o);
            w.WriteCoalition(o);
            w.WriteMatters(o);
            o.Flush();
            return 4 + 4 + (int)bytes.Length;
        }

        /// <summary>An upgraded save's version 19 blocks, all zeros: no factor or year, nobody else asked, no partners, nobody who left, no proposal that says what it is about.</summary>
        internal const int EmptyVersion19 = 4 + 4 + 4 * 4;
    }

    /// <summary>Interest groups (issue #756): who belongs, what they ask, their mood, the sides they take and whom they endorse.</summary>
    public class InterestGroupTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        sealed class City : ICityReadings
        {
            public int Tax = 40, Unemployment = 700;
            public long MoneyCents => 0;
            public long DebtCents => 0;
            public int UnemploymentRateBp => Unemployment;
            public int TaxRateBp(string taxId) => Tax;
        }

        /// <summary>Two districts, west and east of x = 2 000, while drawn; and one street name everywhere.</summary>
        sealed class Places : IPoliticalAreas
        {
            public bool Drawn;
            public int DistrictAt(MapPoint at) => !Drawn ? 0 : at.X < 2_000 ? 1 : 2;
            public string DistrictName(int district) => district == 1 ? "West" : "East";

            public void MainStreets(IReadOnlyList<MapPoint> centres, int reachM, string[] names)
            {
                for (int i = 0; i < names.Length; i++) names[i] = "Rua " + i;
            }
        }

        static PoliticsServices Services(City city, IPoliticalAreas places, int households = 1_500, uint seed = 3) => new PoliticsServices
        {
            Voters = new StubVoters { Count = () => households, Seed = seed }, City = city, Areas = places,
        };

        static PoliticsWorld World(City city = null, Places places = null, int households = 1_500, uint seed = 3)
        {
            var w = new PoliticsWorld(new SimpleRules(), Services(city ?? new City(), places ?? new Places(), households, seed), seed, Start, new PoliticsSetup());
            w.StepDay(Start);
            return w;
        }

        static void RunDays(PoliticsWorld w, int days)
        {
            for (int i = 0; i < days; i++) w.StepDay((w.Day + 1) * GameCalendar.MsPerDay);
        }

        static void RunUntil(PoliticsWorld w, long day)
        {
            while (w.Day < day) RunDays(w, 1);
        }

        static byte[] Save(PoliticsWorld w)
        {
            using var bytes = new MemoryStream();
            using (var o = new BinaryWriter(bytes)) w.Write(o);
            return bytes.ToArray();
        }

        static PoliticsWorld Load(byte[] saved, PoliticsServices services, int version = PoliticsWorld.SaveVersion)
        {
            using var reader = new BinaryReader(new MemoryStream(saved));
            return PoliticsWorld.Read(reader, new SimpleRules(), services, version);
        }

        static InterestGroup Business(PoliticsWorld w) => w.Group(InterestGroup.BusinessId);
        static InterestGroup Green(PoliticsWorld w) => w.Group(InterestGroup.EnvironmentId);
        static List<InterestGroup> Associations(PoliticsWorld w) => w.Groups.Where(g => g.Kind == InterestGroupKind.Neighbourhood).ToList();

        static ProposalRequest Landfill(PoliticsWorld w, MapPoint at, int sponsor) =>
            ContestedProjects.Request(sponsor, "service:garbage.landfill", "Landfill", 1_000_000_00, at.X, at.Z, 1_200, null);

        [Test]
        public void ATownHasItsThreeKindsOfGroupEachAskingAFewThings()
        {
            PoliticsWorld w = World();
            Assert.That(Business(w), Is.Not.Null);
            Assert.That(Green(w), Is.Not.Null);
            Assert.That(Associations(w).Count, Is.InRange(5, 16), "a 4 km square is 16 square kilometres");
            foreach (InterestGroup g in w.Groups)
            {
                Assert.That(g.Demands.Count, Is.InRange(1, PoliticsWorld.MaxGroupDemands), g.Name.ToString());
                Assert.That(g.Members, Is.GreaterThan(0));
                Assert.That(g.MoodBp, Is.EqualTo(5_000), "nobody has a grudge on the first day");
                Assert.That(g.EndorsedParty, Is.EqualTo(-1));
            }

            Assert.That(Business(w).Demands[0].Spec.Topic, Is.EqualTo(Topic.Taxes));
            Assert.That(Associations(w).All(g => g.Place.StartsWith("Rua ", System.StringComparison.Ordinal)), Is.True, "named after a street");
            Assert.That(w.Groups.Select(g => g.Id).Distinct().Count(), Is.EqualTo(w.Groups.Count));
        }

        [Test]
        public void AVillageHasNoGroupsAndAnEmptyTownDoesNotFail()
        {
            Assert.That(World(households: 5).Groups, Is.Empty);
            PoliticsWorld empty = World(households: 0);
            RunDays(empty, 40);
            Assert.That(empty.Groups, Is.Empty);
        }

        [Test]
        public void MembersAreThoseTheGroupStandsFor()
        {
            PoliticsWorld w = World();
            Electorate e = w.Electorate;
            double Mean(System.Func<int, bool> who, System.Func<int, double> what) =>
                Enumerable.Range(0, e.Voters.Count).Where(who).Select(what).Average();

            Assert.That(Mean(i => e.Opinions[i].Business != null, i => e.Voters[i].MonthlyIncomeCents),
                Is.GreaterThan(1.2 * Mean(i => true, i => e.Voters[i].MonthlyIncomeCents)), "businesses' households earn more");
            Assert.That(Mean(i => e.Opinions[i].Environment != null, i => e.Opinions[i].Ideology.Environment),
                Is.GreaterThan(20 + Mean(i => true, i => e.Opinions[i].Ideology.Environment)));
            Assert.That(Mean(i => e.Opinions[i].Association != null, i => e.Voters[i].OwnsHome ? 1 : 0),
                Is.GreaterThan(Mean(i => true, i => e.Voters[i].OwnsHome ? 1 : 0)), "homeowners join more");
            foreach (InterestGroup g in Associations(w))
            {
                long members = Enumerable.Range(0, e.Voters.Count).Where(i => e.Opinions[i].Association == g).Sum(i => (long)e.Voters[i].Electors);
                Assert.That(g.Members, Is.EqualTo(members));
            }
        }

        [Test]
        public void DrawingDistrictsMakesTheAssociationsTheirsAndTheyRemember()
        {
            var places = new Places();
            PoliticsWorld w = World(places: places);
            foreach (InterestGroup g in Associations(w)) g.MoodBp = 2_000;
            places.Drawn = true;
            RunUntil(w, GameCalendar.DaysFromCivil(2026, 2, 1));
            List<InterestGroup> now = Associations(w);
            Assert.That(now.Select(g => g.District), Is.EqualTo(new[] { 1, 2 }));
            Assert.That(now.Select(g => g.Place), Is.EqualTo(new[] { "West", "East" }));
            Assert.That(now.All(g => g.MoodBp < 2_500), Is.True, "a new border does not wipe the slate clean");
        }

        [Test]
        public void AMoodMovesItsMembersApprovalByTenPointsAtMost()
        {
            PoliticsWorld w = World();
            HouseholdOpinion member = w.Electorate.Opinions.First(o => o.Business != null && o.Association != null);
            int i = w.Electorate.Opinions.ToList().IndexOf(member);
            Assert.That(Electorate.ApprovalOf(member, w.Electorate.Voters[i], w).Groups, Is.Zero, "neutral");
            foreach (InterestGroup g in w.Groups) g.MoodBp = 10_000;
            Assert.That(Electorate.ApprovalOf(member, w.Electorate.Voters[i], w).Groups, Is.EqualTo(1_000));
            foreach (InterestGroup g in w.Groups) g.MoodBp = 0;
            Assert.That(Electorate.ApprovalOf(member, w.Electorate.Voters[i], w).Groups, Is.EqualTo(-1_000));
            Assert.That(WhyBuilders.ApprovalNow(w).Parts.Single(p => p.Icon == "Handshake").Value, Is.LessThan(0));

            HouseholdOpinion outsider = w.Electorate.Opinions.First(o => o.Business == null && o.Association == null && o.Environment == null);
            Assert.That(PoliticsWorld.GroupEffect(outsider), Is.Zero);
        }

        [Test]
        public void BusinessesTurnOnAMayorWhoRaisesTheirTax()
        {
            var city = new City();
            PoliticsWorld kept = World(city), broken = World(new City { Tax = 40 });
            var raised = (City)broken.Services.City;
            Assert.That(Business(broken).Demands[0].Spec.Kind, Is.EqualTo(PromiseKind.FreezeTax));
            raised.Tax = 60;
            RunDays(kept, 150);
            RunDays(broken, 150);
            Assert.That(Business(broken).MoodBp, Is.LessThan(Business(kept).MoodBp - 800));
            Assert.That(broken.News.Items.Any(n => n.Kind == NewsKind.Group && n.Sentiment < 0), Is.EqualTo(Business(broken).MoodBp < 3_000));
        }

        [Test]
        public void AParkPleasesTheAssociationThatGotIt()
        {
            PoliticsWorld w = World();
            List<InterestGroup> all = Associations(w);
            foreach (InterestGroup g in all)
            {
                g.Demands.Clear();
                g.Demands.Add(new GroupDemand { Spec = PromiseCatalog.General[0], SinceDay = w.Day });
            }

            InterestGroup here = all[0];
            // A home of its own, so that the point is inside its area.
            MapPoint at = w.Electorate.Voters[w.Electorate.Opinions.ToList().FindIndex(o => o.Association == here)].Home;
            w.ReportBuilt(PromiseTags.Park, at);
            Assert.That(w.ProgressOf(here, here.Demands[0]).Met, Is.True);
            Assert.That(all.Skip(1).Any(g => w.ProgressOf(g, g.Demands[0]).Met), Is.False, "the park is not in their streets");
            RunUntil(w, GameCalendar.DaysFromCivil(2026, 2, 1));
            Assert.That(here.MoodBp, Is.GreaterThan(5_000));
            Assert.That(all[1].MoodBp, Is.EqualTo(5_000), "still patient");
            w.ReportBuilt(PromiseTags.Park);
            Assert.That(all.All(g => w.ProgressOf(g, g.Demands[0]).Met), Is.True, "built, nobody says where: everyone's");
        }

        [Test]
        public void ALandfillIsOpposedByItsNeighboursAssociationAndTheEnvironmentalGroupWhoAskToStopIt()
        {
            PoliticsWorld w = World();
            InterestGroup near = Associations(w).OrderByDescending(g => g.Members).First();
            Proposal p = w.Submit(Landfill(w, near.Centre, w.PlayerPartyId));
            RunDays(w, 1);
            Assert.That(p.SideOf(near), Is.EqualTo(-1));
            Assert.That(p.SideOf(Green(w)), Is.EqualTo(-1));
            Assert.That(near.Demands.Last().Spec.Kind, Is.EqualTo(PromiseKind.BlockProject));
            Assert.That(near.Demands.Last().Spec.Target, Is.EqualTo(p.Id.ToString()));
            InterestGroup far = Associations(w).OrderByDescending(g => g.Centre.DistanceTo(near.Centre)).First();
            Assert.That(p.SideOf(far), Is.Zero, "nothing of theirs");

            // The members say so with their group, and the consultation counts it.
            int i = w.Electorate.Opinions.ToList().FindIndex(o => o.Association == near);
            VoterHousehold v = w.Electorate.Voters[i];
            int own = Electorate.Stance(w.Electorate.Opinions[i], v, p), stated = Electorate.StatedStance(w.Electorate.Opinions[i], v, p);
            Assert.That(stated, Is.EqualTo(System.Math.Max(-10_000, own - PoliticsWorld.GroupStanceShift)));

            // Withdrawn, they are grateful; and the demand is gone.
            int before = near.MoodBp;
            Assert.That(w.Withdraw(p.Id, w.PlayerPartyId), Is.True);
            RunDays(w, 1);
            Assert.That(near.MoodBp, Is.GreaterThan(before));
            Assert.That(near.Demands.Any(d => d.Spec.Kind == PromiseKind.BlockProject), Is.False);
        }

        [Test]
        public void APreviewsHomesAgreeWithItsCount()
        {
            PoliticsWorld w = World();
            InterestGroup near = Associations(w).OrderByDescending(g => g.Members).First();
            ProposalRequest landfill = Landfill(w, near.Centre, w.PlayerPartyId);
            VotePreview preview = w.Preview(landfill, maxHomes: int.MaxValue);
            // The same households, in the same order: those marked as against are those the count has against.
            List<VoterHousehold> homes = w.Electorate.Voters.Where(v => v.Home.DistanceTo(landfill.Location) < landfill.RadiusM).ToList();
            Assert.That(preview.HomeAgainst.Count, Is.EqualTo(homes.Count));
            Assert.That(homes.Where((v, k) => preview.HomeAgainst[k]).Sum(v => (long)v.Electors), Is.EqualTo(preview.NeighbourElectorsAgainst));
            Assert.That(preview.NeighbourElectorsAgainst, Is.GreaterThan(0));
        }

        [Test]
        public void BusinessesObjectToATaxRiseAndBackACut()
        {
            PoliticsWorld w = World();
            Proposal Tax(bool raise)
            {
                var city = new int[Topics.Count];
                city[(int)Topic.Taxes] = raise ? -2_000 : 2_000;
                return w.Submit(new ProposalRequest
                {
                    Kind = Decisions.TaxRate, Title = raise ? "Raise it" : "Cut it", SponsorParty = 1, Stance = new Ideology(raise ? -50 : 50, 0, 0, 0), CityImpactBp = city,
                });
            }

            Proposal rise = Tax(true), cut = Tax(false);
            RunDays(w, 1);
            Assert.That(rise.SideOf(Business(w)), Is.EqualTo(-1));
            Assert.That(cut.SideOf(Business(w)), Is.EqualTo(1));
            Assert.That(Associations(w).All(g => rise.SideOf(g) == 0), Is.True, "associations speak on their own streets");
        }

        [Test]
        public void AFewMembersDoNotSpeakForAnUndecidedTown()
        {
            PoliticsWorld w = World();
            var city = new int[Topics.Count];
            city[(int)Topic.Taxes] = -500;
            Proposal fee = w.Submit(new ProposalRequest
            {
                Kind = Decisions.TaxRate, Title = "Raise it a little", SponsorParty = w.PlayerPartyId, Stance = new Ideology(-30, 0, 0, 0), CityImpactBp = city,
            });
            // Whatever the views, a party weighs those against by the share of its voters, and of the town, that they are.
            long electors = w.Electorate.Electors;
            fee.CityFor = 0;
            fee.CityAgainst = 100;
            fee.VotersOf = new long[w.Parties.Count];
            fee.VotersFor = new long[w.Parties.Count];
            fee.VotersAgainst = new long[w.Parties.Count];
            fee.VotersOf[1] = electors;
            fee.VotersAgainst[1] = 100;
            w.PartyVote(w.Parties[1], fee, out PartyBallot few);
            Assert.That(few.Voters, Is.EqualTo((int)(-100 * 100 / electors)));
            Assert.That(few.Voters, Is.GreaterThan(-20));
            fee.VotersAgainst[1] = electors;
            w.PartyVote(w.Parties[1], fee, out PartyBallot all);
            Assert.That(all.Voters, Is.InRange(-100, -75), "all of its own voters against it");
        }

        [Test]
        public void EveryGroupEndorsesAPartyInTheCampaignAndAPromiseCanWinOne()
        {
            PoliticsWorld w = World();
            RunUntil(w, w.CampaignStartDay - 1);
            Assert.That(w.Groups.All(g => g.EndorsedParty == -1), Is.True);
            RunDays(w, 1);
            Assert.That(w.Groups.All(g => g.EndorsedParty >= 0), Is.True);
            Assert.That(w.News.Items.Count(n => n.Kind == NewsKind.Group && n.Day == w.Day), Is.InRange(1, 5), "the big ones make the news, not every one");

            // A group that backs another party, by less than a promise is worth, comes over when the player promises what it asks.
            InterestGroup lost = w.Groups.First();
            foreach (InterestGroup g in w.Groups)
            {
                if (g.EndorsedParty == w.PlayerPartyId) continue;
                lost = g;
                break;
            }

            GroupDemand asked = lost.Demands.First(d => d.Spec.Kind != PromiseKind.BlockProject);
            int before = w.EndorsementScore(lost, w.PlayerParty);
            Assert.That(w.MakePromise(asked.Spec, out string why), Is.True, why);
            Assert.That(w.EndorsementScore(lost, w.PlayerParty), Is.EqualTo(before + 120));
            lost.MoodBp = 7_000;
            RunDays(w, 1);
            Assert.That(lost.EndorsedParty, Is.EqualTo(w.PlayerPartyId));
        }

        [Test]
        public void AnEndorsementIsWorthAboutAKeptPromiseToItsMembersOnly()
        {
            PoliticsWorld w = World();
            HouseholdOpinion member = w.Electorate.Opinions.First(o => o.Business != null && o.Association == null && o.Environment == null);
            HouseholdOpinion other = w.Electorate.Opinions.First(o => o.Business == null);
            Party party = w.Parties[1];
            int U(HouseholdOpinion o) => Electorate.Utility(o, party, w, w.Promises, w.Seed, 1);
            int before = U(member), otherBefore = U(other);
            Business(w).EndorsedParty = party.Id;
            Assert.That(U(member), Is.EqualTo(before + PoliticsWorld.GroupEndorsement));
            Assert.That(U(other), Is.EqualTo(otherBefore));
        }

        [Test]
        public void AfterTheElectionTheyAskAfreshAndForgetMostOfAnOldMayor()
        {
            PoliticsWorld w = World();
            RunUntil(w, w.NextElectionDay - 1);
            int mayor = w.MayorPartyId;
            foreach (InterestGroup g in w.Groups) g.MoodBp = 1_000;
            RunDays(w, 1);
            Assert.That(w.Elections.Count, Is.EqualTo(1));
            Assert.That(w.Groups.All(g => g.EndorsedParty == -1), Is.True);
            Assert.That(w.Groups.All(g => g.Demands.Where(d => d.Spec.Kind != PromiseKind.BlockProject).All(d => d.SinceDay == w.Day)), Is.True);
            // The election is on no month's first day in the simple rules, so only the change of mayor moves the mood.
            Assert.That(w.Groups.All(g => g.MoodBp == (w.MayorPartyId == mayor ? 1_000 : 4_000)), Is.True);
        }

        [Test]
        public void AProjectAGroupAsksToStopCanBePromisedAndSaysWhich()
        {
            PoliticsWorld w = World();
            RunUntil(w, w.CampaignStartDay);
            InterestGroup near = Associations(w).OrderByDescending(g => g.Members).First();
            Proposal p = w.Submit(Landfill(w, near.Centre, 1));
            RunDays(w, 1);
            PoliticsSession.Use(w);
            try
            {
                PromiseSpec stop = w.PromiseOptions().Single(s => s.Kind == PromiseKind.BlockProject);
                StringAssert.Contains("Landfill", stop.Describe());
                Assert.That(w.MakePromise(stop, out _), Is.True);
                StringAssert.Contains("Landfill", w.News.Items.Last(n => n.Kind == NewsKind.Promise).Text());
                Assert.That(w.PromiseOptions().Any(s => s.Kind == PromiseKind.BlockProject), Is.False, "promised once");
            }
            finally
            {
                PoliticsSession.Reset();
            }
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void ALoadedGameGoesOnExactlyAsTheOneSaved()
        {
            var places = new Places();
            PoliticsWorld a = World(places: places);
            InterestGroup near = Associations(a).OrderByDescending(g => g.Members).First();
            a.Submit(Landfill(a, near.Centre, a.PlayerPartyId));
            RunDays(a, 45);
            byte[] saved = Save(a);
            PoliticsWorld b = Load(saved, Services(new City(), places));
            CollectionAssert.AreEqual(saved, Save(b), "a loaded game saves to the same bytes");
            Assert.That(b.Groups.Count, Is.EqualTo(a.Groups.Count));

            // Decided between two days, then the campaign: the same on a machine that loaded as on one that played on.
            foreach (PoliticsWorld w in new[] { a, b })
            {
                foreach (Proposal open in w.Proposals.Where(p => p.IsOpen).ToList()) w.Withdraw(open.Id, w.PlayerPartyId);
                RunUntil(w, w.CampaignStartDay + 5);
            }

            CollectionAssert.AreEqual(Save(a), Save(b));
        }

        [Test]
        public void TheSidesOnAProjectInCourtAreReadAgainAfterALoad()
        {
            var places = new Places();
            PoliticsWorld a = World(places: places);
            InterestGroup near = Associations(a).OrderByDescending(g => g.Members).First();
            Proposal p = a.Submit(Landfill(a, near.Centre, a.PlayerPartyId));
            RunDays(a, 1);
            p.Stage = ProposalStage.InCourt;
            p.StageEndsDay = a.Day + 200;
            PoliticsWorld b = Load(Save(a), Services(new City(), places));
            RunDays(a, 1);
            RunDays(b, 1);
            Assert.That(p.GroupSides, Is.Not.Empty);
            CollectionAssert.AreEqual(p.GroupSides.ToList(), b.Proposal(p.Id).GroupSides.ToList());
        }

        [Test]
        public void AnOlderSaveFormsItsGroupsTheNextDay()
        {
            PoliticsWorld a = World();
            byte[] saved = Save(a);
            int groups = PoliticsSaveBytes.Groups(a);
            byte[] v15 = saved.Take(saved.Length - groups).ToArray();
            PoliticsWorld old = Load(v15, Services(new City(), new Places()), 15);
            Assert.That(old.Groups, Is.Empty);
            // As the save section upgrades it.
            PoliticsWorld upgraded = Load(v15.Concat(new byte[4 + 1 + PoliticsSaveBytes.EmptyVersion19]).ToArray(), Services(new City(), new Places())); // with the flag of the terms (#656) and no partners (#1790)
            Assert.That(upgraded.Groups, Is.Empty);
            RunDays(upgraded, 1);
            Assert.That(upgraded.Groups.Count, Is.EqualTo(a.Groups.Count));

            byte[] bad = (byte[])saved.Clone();
            for (int k = 0; k < 3; k++) bad[bad.Length - groups + k] = 0xFF;
            Assert.Throws<InvalidDataException>(() => Load(bad, Services(new City(), new Places())), "a hostile count is refused");
        }

        [Test]
        public void AreasAreDistrictsOrSquareKilometres()
        {
            int a = GroupAreas.Of(new MapPoint(10, 10), 0);
            Assert.That(GroupAreas.Of(new MapPoint(990, 990), 0), Is.EqualTo(a));
            Assert.That(GroupAreas.Of(new MapPoint(-10, 10), 0), Is.Not.EqualTo(a), "west of the origin is another square");
            Assert.That(GroupAreas.Of(new MapPoint(-1_000, 10), 0), Is.EqualTo(GroupAreas.Of(new MapPoint(-1, 10), 0)));
            Assert.That(GroupAreas.DistrictOf(a), Is.Zero);
            Assert.That(GroupAreas.DistrictOf(GroupAreas.Of(new MapPoint(10, 10), 254)), Is.EqualTo(254));
        }
    }
}
