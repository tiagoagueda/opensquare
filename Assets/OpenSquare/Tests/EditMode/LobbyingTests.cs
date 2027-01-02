using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Politics;

namespace OpenSquare.Tests
{
    /// <summary>Lobbying the state and the state's budget (issue #325), on the politics model alone.</summary>
    public class LobbyingTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        sealed class City : ICityReadings
        {
            public long Money = 1_000_000_000_00;
            public long MoneyCents => Money;
            public long DebtCents => 0;
            public int UnemploymentRateBp => 700;
            public int TaxRateBp(string taxId) => 40;
        }

        /// <summary>A payload the tests can save and read back.</summary>
        sealed class Works : IProposalPayload
        {
            public int Value;
            public string PayloadId => "test.lobby.works";
            public void WritePayload(BinaryWriter o) => o.Write(Value);
        }

        static PoliticsWorld World(out City city, uint seed = 5)
        {
            city = new City();
            var services = new PoliticsServices { Voters = new StubVoters { Count = () => 800, Seed = seed }, City = city };
            var w = new PoliticsWorld(new SimpleRules(), services, seed, Start);
            w.StepDay(Start);
            return w;
        }

        static void RunUntil(PoliticsWorld w, long day)
        {
            while (w.Day < day) w.StepDay((w.Day + 1) * GameCalendar.MsPerDay);
        }

        static int Sign(int v) => v < 0 ? -1 : 1;

        /// <summary>A stance along the national government's own line (it agrees), or against it.</summary>
        static Ideology Along(PoliticsWorld w, int sign)
        {
            Ideology n = w.National.Ideology;
            return new Ideology(sign * Sign(n.Economy) * 100, sign * Sign(n.Environment) * 100, sign * Sign(n.Growth) * 100, sign * Sign(n.Social) * 100);
        }

        static long DayOf(int year, int month, int day) => GameCalendar.DayNumber(GameCalendar.ToMilliseconds(year, month, day));

        [Test]
        public void WhatAToolDrewIsFoundAsARequestAndItsStandingSaid()
        {
            // Issue #608: the hint and the card find the request for what was drawn, and a project from its notice.
            PoliticsWorld w = World(out _);
            var at = new OpenSquare.Core.Economy.MapPoint(1_000, 2_000);
            LobbyRequest r = w.RequestFromState(new LobbySpec
            {
                Kind = LobbyKind.Grid, Target = "power.substation_400", Title = new LocalText("A substation"),
                CostCents = 1_000_00, HasLocation = true, Location = at,
            }, out string refusal);
            Assert.That(r, Is.Not.Null, refusal);
            Assert.That(w.CityRequestAt(LobbyKind.Grid, "power.substation_400", new OpenSquare.Core.Economy.MapPoint(1_040, 2_000), 60), Is.SameAs(r));
            Assert.That(w.CityRequestAt(LobbyKind.Grid, "power.substation_400", new OpenSquare.Core.Economy.MapPoint(1_061, 2_000), 60), Is.Null);
            Assert.That(w.CityRequestAt(LobbyKind.Grid, "power.vhv_400_overhead", at, 60), Is.Null, "another type");
            Assert.That(w.CityRequestAt(LobbyKind.Works, "power.substation_400", at, 60), Is.Null, "another kind");
            Assert.That(w.RequestNear(at, 40), Is.SameAs(r));
            Assert.That(PoliticsWorld.LobbyStatus(r), Does.StartWith("Asked"));
            Assert.That(w.CityRequestAt(LobbyKind.Grid, "power.substation_400", at, 60, again: true), Is.SameAs(r), "it waits for its answer");

            Assert.That(w.WithdrawLobby(r.Id), Is.True);
            Assert.That(w.CityRequestAt(LobbyKind.Grid, "power.substation_400", at, 60), Is.Null, "withdrawn: it can be asked again");
            Assert.That(w.RequestNear(at, 40), Is.Null);

            string notice = null;
            w.News.Published += n => notice = new LocalText(n.Headline, n.Args).ToString();
            LobbyRequest project = w.AnnounceStateProject(new LobbySpec
            {
                Kind = LobbyKind.Service, Target = "prisons", Title = new LocalText("A prison"), CostCents = 1_000_00, HasLocation = true, Location = at,
            });
            Assert.That(project, Is.Not.Null);
            Assert.That(notice, Is.Not.Null);
            Assert.That(w.AnnouncedByNotice(notice), Is.SameAs(project), "its own notice finds it");
            Assert.That(w.AnnouncedByNotice("Something else"), Is.Null);
            Assert.That(w.CityRequestAt(LobbyKind.Service, "prisons", at, 60), Is.Null, "the state's own, not the city's asking");
            Assert.That(PoliticsWorld.LobbyStatus(project), Does.StartWith("Planned"));
            Assert.That(w.ObjectToStateProject(project.Id, out refusal), Is.True, refusal);
            Assert.That(PoliticsWorld.LobbyStatus(project), Does.StartWith("The city objected"));
        }

        [Test]
        public void TheStateSetsItsBudgetOnTheFirstDayAndEachYear()
        {
            PoliticsWorld w = World(out _);
            StateBudget b = w.National.Budget;
            Assert.AreEqual(2026, b.Year);
            Assert.AreEqual(StateBudget.For(w.National.Ideology, w.Electorate.Electors), b.YearCents);
            Assert.That(b.YearCents, Is.GreaterThan(0));
            Assert.AreEqual(b.YearCents, b.LeftCents, "nothing granted yet");

            RunUntil(w, DayOf(2027, 1, 2));
            Assert.AreEqual(2027, b.Year);
            Assert.AreEqual(0, b.GrantedCents);
        }

        [Test]
        public void GrowthMindedGovernmentsSpendMoreWithinLimits()
        {
            long keen = StateBudget.For(new Ideology(-50, 0, 80, 0), 2_000);
            long neutral = StateBudget.For(new Ideology(0, 0, 0, 0), 2_000);
            long thrifty = StateBudget.For(new Ideology(100, 0, -100, 0), 2_000);
            Assert.That(keen, Is.GreaterThan(neutral));
            Assert.That(thrifty, Is.LessThan(neutral));
            Assert.That(thrifty, Is.EqualTo(neutral / 2), "never below half");
            Assert.AreEqual(StateBudget.BaseCents + 2_000 * StateBudget.PerElectorCents, neutral);
            Assert.That(StateBudget.For(new Ideology(0, 0, 0, 0), 4_000), Is.GreaterThan(neutral), "bigger towns get more");
        }

        [Test]
        public void AWellArguedRequestIsGrantedAtTheQuarterlyReview()
        {
            PoliticsWorld w = World(out City city);
            w.PlayerParty.FundsCents = 10_000_000;
            var granted = new List<LobbyRequest>();
            var payloads = new List<object>();
            w.LobbyGranted += r2 =>
            {
                granted.Add(r2);
                payloads.Add(r2.Payload);
            };
            long cost = w.National.Budget.YearCents / 50;
            var payload = new Works { Value = 7 };
            LobbyRequest r = w.RequestFromState(new LobbySpec
            {
                Kind = LobbyKind.Works, Title = new LocalText("A motorway link"), Target = "motorway", CostCents = cost, CityShareBp = 9_000,
                Stance = Along(w, 1), Payload = payload,
            }, out string refusal);
            Assert.IsNull(refusal);
            Assert.IsNotNull(r);
            Assert.AreEqual(LobbyStage.Waiting, r.Stage);
            Assert.AreEqual(cost * 9 / 10, r.CityShareCents);
            Assert.AreEqual(cost - r.CityShareCents, r.StateShareCents);
            Assert.That(w.News.Items.Any(n => n.Headline == "The mayor's request to the state: {0}"));

            Assert.IsTrue(w.MeetAboutLobby(r.Id, out _));
            Assert.IsFalse(w.MeetAboutLobby(r.Id, out string again), "once a month");
            Assert.IsNotNull(again);
            RunUntil(w, w.Day + PoliticsWorld.LobbyMeetingDays);
            Assert.IsTrue(w.MeetAboutLobby(r.Id, out _));
            RunUntil(w, w.Day + PoliticsWorld.LobbyMeetingDays);
            Assert.IsTrue(w.MeetAboutLobby(r.Id, out _));
            Assert.AreEqual(3, r.Meetings);
            Assert.That(w.PlayerParty.FundsCents, Is.LessThan(10_000_000), "meetings are paid by the party");
            Assert.AreEqual(LobbyStage.Waiting, r.Stage, "the state decides each quarter");

            RunUntil(w, DayOf(2026, 4, 1));
            Assert.AreEqual(LobbyStage.Granted, r.Stage);
            Assert.That(r.LastScore, Is.GreaterThanOrEqualTo(0));
            Assert.AreEqual(1, granted.Count);
            Assert.AreSame(payload, payloads[0], "the requester gets the works to carry out");
            Assert.IsNull(r.Payload, "then the request lets go of it");
            Assert.AreEqual(r.StateShareCents, w.National.Budget.GrantedCents);
            Assert.That(w.News.Items.Any(n => n.Headline == "Granted by the state: {0}"));
        }

        [Test]
        public void AFellingPermitIsNamedInsideASentenceAndCostsNothing()
        {
            // Issues #1823, #2116: the news puts the card's title after a colon, so its capital is in place.
            PoliticsWorld w = World(out _);
            LobbyRequest r = w.RequestFromState(new LobbySpec
            {
                Kind = LobbyKind.Works, Title = new LocalText("A permit to fell wood for the city's works"), Target = PoliticsWorld.FellingPermitTarget,
                CostCents = 1, CityPaysAll = true, Stance = Along(w, 1),
            }, out _);
            Assert.IsNotNull(r);
            Assert.IsTrue(r.IsFree);
            Assert.AreEqual("A permit to fell wood for the city's works", r.Title.English);
            NewsItem asked = w.News.Items.Last(n => n.Headline == "The mayor's request to the state: {0}");
            Assert.AreEqual("A permit to fell wood for the city's works", ((LocalText)asked.Args[0]).English);
        }

        [Test]
        public void AWoodlandPermitIsAskedForWithTheCityPayingAllOfIt()
        {
            // Issue #692: a mayor offers at most 90 %, but the replanting fee is the city's alone.
            PoliticsWorld w = World(out _);
            LobbySpec Spec(bool all) => new LobbySpec
            {
                Kind = LobbyKind.Works, Title = new LocalText("A woodland clearing"), Target = "woodland-permit", CostCents = 50_000_00,
                CityShareBp = 10_000, CityPaysAll = all, Stance = Along(w, 1),
            };
            Assert.IsNull(w.RequestFromState(Spec(false), out string refusal));
            Assert.IsNotNull(refusal, "an offer keeps its limit");
            LobbyRequest r = w.RequestFromState(Spec(true), out refusal);
            Assert.IsNotNull(r, refusal);
            Assert.AreEqual(50_000_00, r.CityShareCents);
            Assert.AreEqual(0, r.StateShareCents, "nothing from the state's budget");
            long granted = w.National.Budget.GrantedCents;
            RunUntil(w, DayOf(2026, 4, 1));
            Assert.AreEqual(LobbyStage.Granted, r.Stage, "score " + r.LastScore);
            Assert.AreEqual(granted, w.National.Budget.GrantedCents);
        }

        [Test]
        public void BigTransportIsPaidByTheNationalProgrammeNotTheTownsYearlyMoney()
        {
            // Issue #887: a metro depot costs many times the state's yearly money for a town; the programme pays it.
            PoliticsWorld w = World(out _);
            StateBudget b = w.National.Budget;
            Assert.AreEqual(StateBudget.ProgrammeFor(w.National.Ideology), b.ProgrammeYearCents);
            Assert.That(b.ProgrammeYearCents, Is.GreaterThanOrEqualTo(StateBudget.ProgrammeBaseCents / 2));
            long depot = 112_000_000_00;
            Assert.That(depot, Is.GreaterThan(b.YearCents * 5), "far beyond the yearly money");
            Assert.That(depot, Is.LessThan(b.ProgrammeYearCents), "within the programme");

            LobbyRequest metro = w.RequestFromState(new LobbySpec { Kind = LobbyKind.Transport, Target = "metro.depot", CostCents = depot, Stance = Along(w, 1) }, out string refusal);
            Assert.IsNotNull(metro, refusal);
            Assert.IsTrue(metro.FromProgramme);
            LobbyRequest rail = w.RequestFromState(new LobbySpec
            {
                Kind = LobbyKind.Works, Target = "core.rail.commuter-double-overhead-25kv-50hz-standard", CostCents = 9_000_000_00, Stance = Along(w, 1),
            }, out refusal);
            Assert.IsTrue(rail.FromProgramme, "the state's railways too");
            LobbyRequest road = w.RequestFromState(new LobbySpec { Kind = LobbyKind.Works, Target = "core.motorway", CostCents = b.YearCents / 10, Stance = Along(w, 1) }, out refusal);
            Assert.IsFalse(road.FromProgramme, "roads stay on the yearly money");
            Assert.IsFalse(PoliticsWorld.PaidByProgramme(LobbyKind.Service, "hospitals"));
            Assert.IsFalse(PoliticsWorld.PaidByProgramme(LobbyKind.Funding, ProjectTags.Transit));

            RunUntil(w, DayOf(2026, 4, 1));
            Assert.AreEqual(LobbyStage.Granted, metro.Stage, "score " + metro.LastScore);
            Assert.AreEqual(LobbyStage.Granted, rail.Stage);
            Assert.AreEqual(LobbyStage.Granted, road.Stage);
            Assert.AreEqual(depot + 9_000_000_00, b.ProgrammeGrantedCents);
            Assert.AreEqual(road.StateShareCents, b.GrantedCents, "the yearly money paid the road alone");
            Assert.AreEqual(b.ProgrammeYearCents - depot - 9_000_000_00, b.ProgrammeLeftCents);

            // What it really cost comes off the programme too.
            Assert.AreEqual(0, w.SettleStateCost(metro.Id, depot + 1_000_000_00));
            Assert.AreEqual(depot + 10_000_000_00, b.ProgrammeGrantedCents);
            Assert.AreEqual(road.StateShareCents, b.GrantedCents);

            // A new year: the programme starts afresh, as the yearly money does.
            RunUntil(w, DayOf(2027, 1, 2));
            Assert.AreEqual(0, b.ProgrammeGrantedCents);
            Assert.AreEqual(depot + 10_000_000_00, b.ProgrammeGrantedTotalCents);
        }

        [Test]
        public void ALandmarkOfTheStatesIsANationalProjectOutsideTheTownsYearlyMoney()
        {
            // #1665: a bridge on the state's motorway costs many times the state's yearly money for a town, and the
            // programme's too. The state weighs it by its politics and pays it from neither.
            PoliticsWorld w = World(out _);
            StateBudget b = w.National.Budget;
            long bridge = 1_540_000_000_00;
            Assert.That(bridge, Is.GreaterThan(b.YearCents * 5));
            Assert.That(bridge, Is.GreaterThan(b.ProgrammeYearCents));
            Assert.IsTrue(PoliticsWorld.IsNationalProject(LobbyKind.Works, PoliticsWorld.LandmarkTarget));
            Assert.IsTrue(PoliticsWorld.IsNationalProject(LobbyKind.Works, PoliticsWorld.LandmarkRailTarget));
            Assert.IsFalse(PoliticsWorld.IsNationalProject(LobbyKind.Works, "core.motorway"));
            Assert.IsFalse(PoliticsWorld.IsNationalProject(LobbyKind.Transport, PoliticsWorld.LandmarkTarget));
            Assert.AreEqual(Permissions.StateRoads, PoliticsWorld.StatePermissionOf(LobbyKind.Works, PoliticsWorld.LandmarkTarget));
            Assert.AreEqual(Permissions.StateRail, PoliticsWorld.StatePermissionOf(LobbyKind.Works, PoliticsWorld.LandmarkRailTarget), "a rail bridge is the railways' minister's");

            LobbyRequest road = w.RequestFromState(new LobbySpec { Kind = LobbyKind.Works, Target = "core.motorway", CostCents = b.YearCents / 1000, CityShareBp = 1_000, Stance = Along(w, 1) }, out _);
            LobbyRequest landmark = w.RequestFromState(new LobbySpec
            {
                Kind = LobbyKind.Works, Target = PoliticsWorld.LandmarkTarget, CostCents = bridge, CityShareBp = 1_000, Stance = Along(w, 1),
            }, out string refusal);
            Assert.IsNotNull(landmark, refusal);
            Assert.IsTrue(landmark.NationalProject);
            Assert.IsFalse(landmark.FromProgramme);
            Assert.IsFalse(road.NationalProject);
            Assert.AreEqual(long.MaxValue, w.MoneyLeftFor(landmark), "its size never keeps it from being granted");
            Assert.AreEqual(w.LobbyScore(road), w.LobbyScore(landmark), "rated as a road that costs next to nothing: its size takes nothing off");

            RunUntil(w, DayOf(2026, 4, 1));
            Assert.AreEqual(LobbyStage.Granted, landmark.Stage, "score " + landmark.LastScore);
            Assert.AreEqual(LobbyStage.Granted, road.Stage);
            Assert.AreEqual(road.StateShareCents, b.GrantedCents, "the yearly money paid the road alone");
            Assert.AreEqual(0, b.ProgrammeGrantedCents);
            Assert.AreEqual(road.StateShareCents + landmark.StateShareCents, b.GrantedTotalCents, "the sum of every year counts it");
            Assert.AreEqual(bridge / 10, landmark.CityShareCents, "the city pays the share it offered");

            // What it really cost: the city its share of the difference, and still nothing off the yearly money.
            Assert.AreEqual(1_000_000_00, w.SettleStateCost(landmark.Id, bridge + 10_000_000_00));
            Assert.AreEqual(road.StateShareCents, b.GrantedCents);
        }

        [Test]
        public void TheProgrammeDoesNotPayMoreThanItHasInAYear()
        {
            PoliticsWorld w = World(out _);
            StateBudget b = w.National.Budget;
            LobbyRequest first = w.RequestFromState(new LobbySpec { Kind = LobbyKind.Transport, Target = "monorail", CostCents = b.ProgrammeYearCents * 6 / 10, CityShareBp = 5_000, Stance = Along(w, 1) }, out _);
            LobbyRequest second = w.RequestFromState(new LobbySpec { Kind = LobbyKind.Transport, Target = "metro.depot", CostCents = b.ProgrammeYearCents * 9 / 10, Stance = Along(w, 1) }, out _);
            RunUntil(w, DayOf(2026, 4, 1));
            Assert.AreEqual(LobbyStage.Granted, first.Stage, "score " + first.LastScore);
            Assert.AreEqual(LobbyStage.Waiting, second.Stage, "the year's programme is spent: it waits for the next");
            Assert.That(w.MoneyLeftFor(second), Is.LessThan(second.StateShareCents));
        }

        [Test]
        public void ABigWorkCountsHalfAsMuchAgainstTheProgrammeAsAgainstTheYearlyMoney()
        {
            // Issue #887: the programme is there for works that take a good part of it; a monorail at four
            // sevenths of the year's programme was turned down however the mayor lobbied.
            PoliticsWorld w = World(out _);
            StateBudget b = w.National.Budget;
            LobbyRequest transport = w.RequestFromState(new LobbySpec { Kind = LobbyKind.Transport, Target = "monorail", CostCents = b.ProgrammeYearCents * 4 / 10, Stance = Along(w, 1) }, out _);
            LobbyRequest road = w.RequestFromState(new LobbySpec { Kind = LobbyKind.Works, Target = "core.motorway", CostCents = b.YearCents * 4 / 10, Stance = Along(w, 1) }, out _);
            Assert.IsTrue(transport.FromProgramme);
            Assert.IsFalse(road.FromProgramme);
            long ofYear = road.StateShareCents * 100 / b.YearCents, ofProgramme = transport.StateShareCents * 100 / b.ProgrammeYearCents;
            Assert.That(ofYear, Is.InRange(39, 40));
            Assert.That(ofProgramme, Is.InRange(39, 40));
            Assert.AreEqual(w.LobbyScore(road) + ofYear / 2 - ofProgramme / 4, w.LobbyScore(transport), "half a point a hundredth of the yearly money, a quarter of the programme's");
        }

        [Test]
        public void TheProgrammeIsSavedAndOlderSavesStartIt()
        {
            PoliticsWorld a = World(out _);
            a.RequestFromState(new LobbySpec { Kind = LobbyKind.Transport, Target = "tram.depot", CostCents = 18_000_000_00, Stance = Along(a, 1) }, out _);
            RunUntil(a, DayOf(2026, 4, 2));
            Assert.AreEqual(18_000_000_00, a.National.Budget.ProgrammeGrantedCents);

            byte[] saved = Save(a);
            PoliticsWorld b = Load(saved, PoliticsWorld.SaveVersion);
            CollectionAssert.AreEqual(saved, Save(b), "a loaded game saves to the same bytes");
            Assert.AreEqual(a.National.Budget.ProgrammeYearCents, b.National.Budget.ProgrammeYearCents);
            Assert.AreEqual(18_000_000_00, b.National.Budget.ProgrammeGrantedCents);
            Assert.AreEqual(18_000_000_00, b.National.Budget.ProgrammeGrantedTotalCents);
            Assert.AreEqual(LobbyKind.Transport, b.Lobbies[0].Kind);

            // A save from before the programme (version 10): it has this year's at once, with nothing granted from it.
            PoliticsWorld old = Load(saved, 10);
            Assert.AreEqual(StateBudget.ProgrammeFor(old.National.Ideology), old.National.Budget.ProgrammeYearCents);
            Assert.AreEqual(0, old.National.Budget.ProgrammeGrantedCents);

            // As the save section upgrades it: the old bytes with zeros for the programme (and, from versions 12 to 15, no state lines or ledger, no region's say, nobody answering for the state, no interest groups).
            byte[] upgraded = saved.Take(saved.Length - 44 - PoliticsSaveBytes.Groups(a)).Concat(new byte[44 + 4 + 1 + PoliticsSaveBytes.EmptyVersion19]).ToArray(); // and the flag of the terms (#656), false, and no partners (#1790)
            PoliticsWorld migrated = Load(upgraded, PoliticsWorld.SaveVersion);
            Assert.AreEqual(StateBudget.ProgrammeFor(migrated.National.Ideology), migrated.National.Budget.ProgrammeYearCents);
            Assert.AreEqual(0, migrated.National.Budget.ProgrammeGrantedCents);
        }

        [Test]
        public void TheStateTurnsDownWhatItDisagreesWith()
        {
            PoliticsWorld w = World(out _);
            LobbyRequest r = w.RequestFromState(new LobbySpec
            {
                Kind = LobbyKind.Works, CostCents = w.National.Budget.YearCents * 4, Stance = Along(w, -1),
            }, out _);
            RunUntil(w, DayOf(2026, 4, 1));
            Assert.AreEqual(LobbyStage.Refused, r.Stage);
            Assert.That(r.LastScore, Is.LessThan(-25));
            Assert.AreEqual(0, w.National.Budget.GrantedCents);
            Assert.That(w.News.Items.Any(n => n.Headline == "Turned down by the state: {0}"));
        }

        [Test]
        public void ARequestTheCityCannotPayItsShareOfIsNeverGrantedAndIsShelved()
        {
            PoliticsWorld w = World(out City city);
            city.Money = 0;
            LobbyRequest r = w.RequestFromState(new LobbySpec
            {
                Kind = LobbyKind.Works, CostCents = 1_000_000_00, CityShareBp = 5_000, Stance = Along(w, 1),
            }, out _);
            var granted = new List<LobbyRequest>();
            w.LobbyGranted += granted.Add;
            RunUntil(w, w.Day + PoliticsWorld.LobbyShelfDays + 92);
            Assert.AreEqual(LobbyStage.Refused, r.Stage, "shelved (or turned down) in the end");
            Assert.IsEmpty(granted);
        }

        [Test]
        public void GodModeGrantsAtOnce()
        {
            PoliticsWorld w = World(out _);
            w.StateRoles = StatePlayers.Local;
            var granted = new List<LobbyRequest>();
            w.LobbyGranted += granted.Add;
            LobbyRequest r = w.RequestFromState(new LobbySpec { Kind = LobbyKind.Works, CostCents = 5_000_000_00, Stance = Along(w, -1) }, out _);
            Assert.AreEqual(LobbyStage.Granted, r.Stage, "the player decides for the state");
            Assert.AreEqual(1, granted.Count);
        }

        [Test]
        public void TheStatesFavourGrantsAtOnceWithoutMakingThePlayerTheState()
        {
            // Issue #894.
            PoliticsWorld w = World(out _);
            w.StateGrantsRequests = true;
            var granted = new List<LobbyRequest>();
            w.LobbyGranted += granted.Add;
            LobbyRequest r = w.RequestFromState(new LobbySpec { Kind = LobbyKind.Works, CostCents = 5_000_000_00, Stance = Along(w, -1) }, out _);
            Assert.AreEqual(LobbyStage.Granted, r.Stage);
            Assert.AreEqual(1, granted.Count);
            Assert.IsFalse(w.AnyoneActsAsState, "still not the state");
        }

        [Test]
        public void AcceptedBuildingAndBuiltAreToldApartAndSaved()
        {
            // Issue #829: granted, the works not started; then under way for their days; then built.
            PoliticsWorld w = World(out _);
            w.StateRoles = StatePlayers.Local;
            var at = new MapPoint(500, 500);
            LobbyRequest r = w.RequestFromState(new LobbySpec { Kind = LobbyKind.Works, Target = "motorway", CostCents = 1_000_000_00, HasLocation = true, Location = at }, out _);
            Assert.AreEqual(LobbyProgress.Accepted, PoliticsWorld.Progress(r));
            Assert.That(PoliticsWorld.LobbyStatus(r), Does.StartWith("Accepted"));

            Assert.AreEqual(0, w.SettleStateCost(r.Id, 1_000_000_00, worksDays: 10));
            Assert.AreEqual(LobbyProgress.Building, PoliticsWorld.Progress(r));
            Assert.That(PoliticsWorld.LobbyStatus(r), Does.StartWith("Building"));
            Assert.AreEqual(w.Day + 10, r.WorksEndDay);

            // Saved and read back under way; a save from before (version 8) has none, and reads as built.
            byte[] saved = Save(w);
            PoliticsWorld b = Load(saved, PoliticsWorld.SaveVersion);
            CollectionAssert.AreEqual(saved, Save(b), "a loaded game saves to the same bytes");
            Assert.AreEqual(LobbyProgress.Building, PoliticsWorld.Progress(b.Lobby(r.Id)));
            Assert.AreEqual(r.WorksEndDay, b.Lobby(r.Id).WorksEndDay);
            Assert.AreEqual(LobbyProgress.Built, PoliticsWorld.Progress(Load(saved, 8).Lobby(r.Id)));

            RunUntil(w, r.WorksEndDay - 1);
            Assert.AreEqual(LobbyProgress.Building, PoliticsWorld.Progress(r), "the day before they end");
            Assert.That(w.MarkedRequests(), Does.Contain(r));
            RunUntil(w, r.WorksEndDay);
            Assert.AreEqual(LobbyProgress.Built, PoliticsWorld.Progress(r));
            Assert.That(PoliticsWorld.LobbyStatus(r), Does.StartWith("Built"));

            // Works laid at once (no days) are built at once; co-funding granted is paid, not built.
            LobbyRequest grid = w.RequestFromState(new LobbySpec { Kind = LobbyKind.Grid, Target = "power.line", CostCents = 1_000_00 }, out _);
            w.SettleStateCost(grid.Id, 1_000_00);
            Assert.AreEqual(LobbyProgress.Built, PoliticsWorld.Progress(grid));
            Assert.That(w.MarkedRequests(), Has.No.Member(grid), "no place, no marker");
            LobbyRequest money = w.RequestFromState(new LobbySpec { Kind = LobbyKind.Funding, Target = ProjectTags.Roads, CostCents = 1_000_00, CityShareBp = 2_000 }, out _);
            Assert.AreEqual(LobbyProgress.Built, PoliticsWorld.Progress(money));
            Assert.That(PoliticsWorld.LobbyStatus(money), Does.Contain("paid"));
        }

        [Test]
        public void MarkersShowWhatIsStillOfInterestAndTheToolOffersShares()
        {
            // Issue #829: the map marks waiting requests and recent answers, never withdrawn ones.
            PoliticsWorld w = World(out _);
            LobbyRequest waiting = w.RequestFromState(new LobbySpec
            {
                Kind = LobbyKind.Service, Target = "health", CostCents = 1_000_00, HasLocation = true, Location = new MapPoint(10, 10),
            }, out _);
            LobbyRequest withdrawn = w.RequestFromState(new LobbySpec
            {
                Kind = LobbyKind.Service, Target = "police", CostCents = 1_000_00, HasLocation = true, Location = new MapPoint(20, 20),
            }, out _);
            Assert.IsTrue(w.WithdrawLobby(withdrawn.Id));
            CollectionAssert.AreEqual(new[] { waiting }, w.MarkedRequests().ToList());
            Assert.AreEqual(LobbyProgress.Asked, PoliticsWorld.Progress(waiting));

            // A share offered from the tool counts in the request: the city pays it if granted.
            LobbyRequest shared = w.RequestFromState(new LobbySpec { Kind = LobbyKind.Works, Target = "trunk", CostCents = 1_000_00, CityShareBp = 2_500 }, out _);
            Assert.AreEqual(250_00, shared.CityShareCents);

            // The tool's coin goes none, 10, 25, 50 % and round again.
            Assert.AreEqual(0, PoliticsWorld.OfferedSharesBp[0]);
            int bp = 0;
            var seen = new List<int>();
            for (int k = 0; k < PoliticsWorld.OfferedSharesBp.Count; k++)
            {
                bp = PoliticsWorld.NextOfferedShareBp(bp);
                seen.Add(bp);
            }

            CollectionAssert.AreEqual(new[] { 1_000, 2_500, 5_000, 0 }, seen);
            Assert.AreEqual(0, PoliticsWorld.NextOfferedShareBp(1_234), "an unknown share starts again from none");
            Assert.That(PoliticsWorld.OfferedSharesBp, Has.All.InRange(0, 9_000), "within what the state takes");
        }

        [Test]
        public void RequestsHaveLimits()
        {
            PoliticsWorld w = World(out _);
            Assert.IsNull(w.RequestFromState(new LobbySpec { Kind = LobbyKind.Works, CostCents = 0 }, out string nothing));
            Assert.IsNotNull(nothing);
            Assert.IsNull(w.RequestFromState(new LobbySpec { Kind = LobbyKind.Funding, Target = ProjectTags.Roads, CostCents = 100_00, CityShareBp = 1_000 }, out string share),
                "the city pays at least 15 % of a co-funded project");
            Assert.IsNotNull(share);
            Assert.IsNotNull(w.RequestFromState(new LobbySpec { Kind = LobbyKind.Funding, Target = ProjectTags.Roads, CostCents = 100_00, CityShareBp = 3_000 }, out _));
            Assert.IsNull(w.RequestFromState(new LobbySpec { Kind = LobbyKind.Funding, Target = ProjectTags.Roads, CostCents = 100_00, CityShareBp = 3_000 }, out _),
                "one request for the same co-funding at a time");
            for (int i = 0; i < 4; i++)
            {
                Assert.IsNotNull(w.RequestFromState(new LobbySpec { Kind = LobbyKind.Works, CostCents = 100_00 }, out _));
            }

            Assert.IsNull(w.RequestFromState(new LobbySpec { Kind = LobbyKind.Works, CostCents = 100_00 }, out string many), "five waiting at most");
            Assert.IsNotNull(many);

            LobbyRequest first = w.Lobbies[0];
            Assert.IsTrue(w.WithdrawLobby(first.Id));
            Assert.AreEqual(LobbyStage.Withdrawn, first.Stage);
            Assert.IsFalse(w.WithdrawLobby(first.Id));
            Assert.IsNotNull(w.RequestFromState(new LobbySpec { Kind = LobbyKind.Works, CostCents = 100_00 }, out _), "room again");
        }

        [Test]
        public void TheBudgetAndRequestsAreSavedAndOldSavesHaveNone()
        {
            using (ProposalPayloads.Register("test.lobby.works", i => new Works { Value = i.ReadInt32() }))
            {
                PoliticsWorld a = World(out _);
                a.PlayerParty.FundsCents = 10_000_000;
                LobbyRequest r = a.RequestFromState(new LobbySpec
                {
                    Kind = LobbyKind.Works, Title = new LocalText("{0} km of motorway", 3L), Target = "motorway", CostCents = 2_000_000_00, CityShareBp = 2_000,
                    HasLocation = true, Location = new MapPoint(100, -200), Payload = new Works { Value = 42 },
                }, out _);
                a.MeetAboutLobby(r.Id, out _);
                a.RequestFromState(new LobbySpec { Kind = LobbyKind.Funding, Target = ProjectTags.Water, CostCents = 500_000_00, CityShareBp = 3_000 }, out _);

                byte[] saved = Save(a);
                PoliticsWorld b = Load(saved, PoliticsWorld.SaveVersion);
                CollectionAssert.AreEqual(saved, Save(b), "a loaded game saves to the same bytes");
                Assert.AreEqual(a.National.Budget.YearCents, b.National.Budget.YearCents);
                Assert.AreEqual(2, b.Lobbies.Count);
                LobbyRequest rb = b.Lobby(r.Id);
                Assert.AreEqual(r.Title.ToString(), rb.Title.ToString());
                Assert.AreEqual(1, rb.Meetings);
                Assert.AreEqual(new MapPoint(100, -200), rb.Location);
                Assert.AreEqual(42, ((Works)rb.Payload).Value, "the works wait with the request");

                // Both play on to the review and decide the same.
                RunUntil(a, DayOf(2026, 7, 2));
                RunUntil(b, DayOf(2026, 7, 2));
                CollectionAssert.AreEqual(a.Lobbies.Select(x => x.Stage), b.Lobbies.Select(x => x.Stage));
                CollectionAssert.AreEqual(Save(a), Save(b));

                // A save from before lobbying (version 4) has no budget or requests; the next day sets the budget.
                PoliticsWorld old = Load(saved, 4);
                Assert.IsEmpty(old.Lobbies);
                Assert.AreEqual(0, old.National.Budget.Year);
                old.StepDay((old.Day + 1) * GameCalendar.MsPerDay);
                Assert.AreEqual(2026, old.National.Budget.Year);
                Assert.That(old.National.Budget.YearCents, Is.GreaterThan(0));
            }
        }

        [Test]
        public void CoFundingIsAGrantTheCityMustMatch()
        {
            var budget = new MunicipalBudget(new FixedFiscalRules(), Start);
            long cash = budget.BalanceCents;
            Grant g = budget.AwardGrant(new GrantRule
            {
                Id = "state_roads", Name = PoliticsWorld.FundingName(ProjectTags.Roads), AmountCents = 700_000_00, CoFundingBp = 3_000,
                DeadlineMonths = PoliticsWorld.FundingDeadlineMonths, Requires = ProjectTags.Roads,
            }, Start);
            Assert.AreEqual(GrantStatus.Approved, g.Status);
            Assert.AreEqual(cash + 700_000_00, budget.BalanceCents, "paid at once");
            Assert.AreEqual(1_000_000_00, g.RequiredSpendCents, "the state's 70 % and the city's 30 %");
            budget.ReportProject(ProjectTags.Roads, 1_000_000_00);
            long now = Start;
            for (int m = 0; m < 2; m++) budget.CloseMonth(now += 31 * EconomyMath.MsPerDay, 10_000, _ => true); // spent, then a month in which it could still be undone (#1786)
            Assert.AreEqual(GrantStatus.Completed, g.Status);
        }

        static byte[] Save(PoliticsWorld w)
        {
            using var bytes = new MemoryStream();
            using (var o = new BinaryWriter(bytes))
            {
                w.Write(o);
            }

            return bytes.ToArray();
        }

        static PoliticsWorld Load(byte[] saved, int version)
        {
            var services = new PoliticsServices { Voters = new StubVoters { Count = () => 800, Seed = 5 }, City = new City() };
            using var reader = new BinaryReader(new MemoryStream(saved));
            return PoliticsWorld.Read(reader, new SimpleRules(), services, version);
        }
    }
}
