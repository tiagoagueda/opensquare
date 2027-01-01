using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Multiplayer;
using OpenSquare.Core.Politics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// One region government over several municipalities (issue #1409): the
    /// region's offices in a government of their own, players seated above the
    /// town and checked for the region's permissions only in every member town,
    /// regional elections through SyncElection, the region's budget and its
    /// grants to each town, and the save (layout 7, and the move from an older
    /// save's copy). Plain C#; runs in Unity and with
    /// <c>dotnet test DotNet/OpenSquare.Pure.sln</c>.
    /// </summary>
    public class RegionGovernmentTests
    {
        const byte Home = LobbyState.GovernedMunicipality;
        const byte North = 2, South = 3;

        static GovernanceDefinition RegionAndTown()
        {
            IReadOnlyDictionary<string, object> Map(params (string key, object value)[] e) => e.ToDictionary(x => x.key, x => x.value);
            IReadOnlyList<object> List(params object[] items) => items;
            return GovernanceReader.Read(new DataTable(Map(
                ("id", "region"),
                ("levels", List(
                    Map(("id", "state"), ("kind", "state")),
                    Map(("id", "region"), ("kind", "region"), ("parent", "state")),
                    Map(("id", "county"), ("kind", "intermunicipal"), ("parent", "region")),
                    Map(("id", "town"), ("kind", "municipality"), ("parent", "region")))),
                ("bodies", List(Map(("id", "council"), ("level", "town")))),
                ("offices", List(
                    Map(("id", "head_of_government"), ("level", "state"), ("head", true), ("playable", "god_mode"), ("permissions", List("state.*"))),
                    Map(("id", "president"), ("level", "region"), ("filled_by", "election"), ("head", true), ("playable", true),
                        ("permissions", List("state.oversight", "region.funding", "region.networks", "region.opinion"))),
                    Map(("id", "region_clerk"), ("level", "region"), ("appointed_by", "president"), ("playable", true), ("permissions", List("region.opinion"))),
                    Map(("id", "county_head"), ("level", "county"), ("filled_by", "election"), ("head", true), ("playable", true), ("permissions", List("region.funding"))),
                    Map(("id", "mayor"), ("level", "town"), ("head", true), ("playable", true), ("body", "council"), ("elected_by", "council"),
                        ("permissions", List("politics.*", "team.*", "finance.*", "transport.*"))),
                    Map(("id", "treasurer"), ("level", "town"), ("appointed_by", "mayor"), ("playable", true), ("permissions", List("finance.*"))),
                    Map(("id", "councillor"), ("level", "town"), ("body", "council"), ("elected_by", "council"), ("playable", true), ("max_holders", 9.0),
                        ("permissions", List("politics.vote"))))),
                ("opposition_office", "councillor")), "test"), "test");
        }

        static GovernanceDefinition TownOnly()
        {
            IReadOnlyDictionary<string, object> Map(params (string key, object value)[] e) => e.ToDictionary(x => x.key, x => x.value);
            IReadOnlyList<object> List(params object[] items) => items;
            return GovernanceReader.Read(new DataTable(Map(
                ("id", "town"),
                ("levels", List(Map(("id", "town"), ("kind", "municipality")))),
                ("offices", List(Map(("id", "mayor"), ("level", "town"), ("head", true), ("playable", true), ("permissions", List("*")))))), "test"), "test");
        }

        static void Ok(LobbyState s, LobbyChange c) => Assert.That(s.Sequence(c), Is.Null, c.ToString());

        System.Func<IEnumerable<byte>> m_MapNeighbours;

        [SetUp]
        public void SetUp()
        {
            m_MapNeighbours = LobbyStart.MapNeighbours;
            LobbyStart.MapNeighbours = null;
            GovernanceSession.EndGame();
        }

        [TearDown]
        public void TearDown()
        {
            LobbyStart.Disarm();
            LobbyStart.MapNeighbours = m_MapNeighbours;
            GovernanceSession.EndGame();
            GovernanceSession.NextVacancies = VacancyPolicy.AppointerActs;
        }

        /// <summary>Ana (0) is mayor of the main municipality, Bea (1) the region's president, Carl (2) mayor of North.</summary>
        static GovernanceState StartWithPresident(bool northToo = true)
        {
            LobbyState s = LobbyState.Create(LobbySessionKind.Mesh, "Ana", new[] { (Home, "Lisboa"), (North, "Loures"), (South, "Almada") });
            Ok(s, LobbyChange.Join(0, 1, "Bea"));
            Ok(s, LobbyChange.Join(0, 2, "Carl"));
            Ok(s, LobbyChange.Seat(0, 1, Home, "president"));
            if (northToo) Ok(s, LobbyChange.Seat(0, 2, North));
            LobbyStart.Arm(LobbyStart.Plan(s, 0));
            return GovernanceSession.Start(RegionAndTown(), GovernanceSession.NextVacancies);
        }

        static byte[] SaveSection(GovernanceState state)
        {
            using var m = new MemoryStream();
            using (var o = new BinaryWriter(m))
            {
                state.Write(o);
                GovernanceSession.WriteMunicipalities(o);
            }

            return m.ToArray();
        }

        // ---- the region's own government ---------------------------------------------

        [Test]
        public void AHierarchyWithoutARegionHasNoRegionGovernment()
        {
            GovernanceSession.Start(TownOnly(), VacancyPolicy.AppointerActs);
            Assert.That(GovernanceSession.Region, Is.Null);
            Assert.That(GovernanceSession.ChecksPerMunicipality, Is.False);
            Assert.That(GovernanceSession.SeatAboveTown(0), Is.False);
            Assert.That(GovernanceSession.MunicipalityOf(0), Is.EqualTo(Home));
        }

        [Test]
        public void ANewGameHasOneRegionRunByTheGame()
        {
            GovernanceDefinition d = RegionAndTown();
            Assert.That(RegionGovernment.HeadOf(d).Id, Is.EqualTo("president"), "the region's head, not the county's (another branch) nor the state's");

            GovernanceState home = GovernanceSession.Start(d, VacancyPolicy.AppointerActs);
            home.SetElected("mayor", 0);
            RegionGovernment region = GovernanceSession.Region;
            Assert.That(region, Is.Not.Null);
            Assert.That(region.Offices, Is.EqualTo(new[] { "president", "region_clerk" }));
            Assert.That(region.State.HoldersOf("president").Single().Player, Is.EqualTo(GovernanceActors.Ai));
            Assert.That(RegionalOffice.Played(Permissions.RegionFunding), Is.False, "nobody plays it: the formula answers");
            Assert.That(GovernanceSession.ChecksPerMunicipality, Is.False, "single player is unchanged");
            Assert.That(GovernanceSession.Allows(0, Permissions.RegionFunding), Is.False, "the mayor is not the region");
            Assert.That(GovernanceSession.RegionMembers, Is.EqualTo(new[] { Home }));
        }

        [Test]
        public void TheLobbySeatsTheRegionsHeadAboveTheTown()
        {
            GovernanceState home = StartWithPresident(northToo: false);
            RegionGovernment region = GovernanceSession.Region;
            Assert.That(GovernanceSession.IsAboveTown(1), Is.True);
            Assert.That(GovernanceSession.MunicipalityOf(1), Is.EqualTo(GovernanceSession.AboveTown));
            Assert.That(GovernanceSession.GovernmentOf(1), Is.SameAs(region.State));
            Assert.That(GovernanceSession.For(GovernanceSession.AboveTown), Is.SameAs(region.State));
            Assert.That(region.State.Holds(1, "president"), Is.True);
            Assert.That(home.Holds(1, "president"), Is.False, "not in the town's copy");
            Assert.That(region.ElectionPlayer, Is.EqualTo(1));
            Assert.That(RegionalOffice.Played(Permissions.RegionFunding), Is.True);
            Assert.That(RegionalOffice.Holders(Permissions.RegionNetworks), Is.EqualTo(new[] { 1 }));
            Assert.That(GovernanceSession.ChecksPerMunicipality, Is.True);
            Assert.That(LocalMunicipality.IsNeighbour, Is.False);

            Assert.That(GovernanceSession.Allows(1, Permissions.RegionFunding), Is.True);
            Assert.That(GovernanceSession.Allows(1, Permissions.StateOversight), Is.True, "the woodland oversight the region keeps");
            Assert.That(GovernanceSession.Allows(1, Permissions.FinanceTaxes), Is.False, "a town's power");
            Assert.That(GovernanceSession.Allows(0, Permissions.RegionFunding), Is.False);
        }

        [Test]
        public void TheRegionActsInEveryMemberTownWithItsOwnPowersOnly()
        {
            StartWithPresident();
            Assert.That(GovernanceSession.For(North), Is.Not.Null, "Carl's North has a government of its own");
            Assert.That(GovernanceSession.RegionMembers, Is.EqualTo(new[] { Home, North }), "neighbours share the region");
            Assert.That(GovernanceSession.IsRegionMember(North), Is.True);
            Assert.That(GovernanceSession.IsRegionMember(South), Is.False, "nobody governs South as a player");

            // City-wide and on any member's land: the region's own permissions.
            Assert.That(MunicipalChecks.Check(1, new[] { Permissions.RegionFunding }, null, out _), Is.EqualTo(MunicipalRefusal.None));
            Assert.That(MunicipalChecks.Check(1, new[] { Permissions.RegionNetworks }, new[] { new MunicipalPlace(North, 0) }, out _), Is.EqualTo(MunicipalRefusal.None));
            Assert.That(MunicipalChecks.Check(1, new[] { Permissions.RegionNetworks }, new[] { new MunicipalPlace(Home, 0) }, out _), Is.EqualTo(MunicipalRefusal.None));

            // Nothing of a town's.
            Assert.That(MunicipalChecks.Check(1, new[] { Permissions.FinanceTaxes }, null, out string refused), Is.EqualTo(MunicipalRefusal.NotTheRegions));
            Assert.That(refused, Is.EqualTo(Permissions.FinanceTaxes));
            Assert.That(MunicipalChecks.Check(1, new[] { Permissions.TransportLines }, new[] { new MunicipalPlace(North, 0) }, out _), Is.EqualTo(MunicipalRefusal.NotTheRegions));
            Assert.That(MunicipalChecks.Explain(MunicipalRefusal.NotTheRegions, Permissions.FinanceTaxes), Is.Not.Empty);

            // And the towns' players are not the region.
            Assert.That(MunicipalChecks.Check(0, new[] { Permissions.RegionFunding }, null, out _), Is.EqualTo(MunicipalRefusal.Missing));
            Assert.That(MunicipalChecks.Check(2, new[] { Permissions.RegionNetworks }, new[] { new MunicipalPlace(North, 0) }, out _), Is.EqualTo(MunicipalRefusal.Missing));
        }

        [Test]
        public void TakingATownSeatLeavesTheRegion()
        {
            StartWithPresident();
            RegionGovernment region = GovernanceSession.Region;
            Assert.That(GovernanceSession.SeatIn(1, Home), Is.True);
            Assert.That(GovernanceSession.IsAboveTown(1), Is.False);
            Assert.That(region.State.Holds(1, "president"), Is.False);
            Assert.That(region.State.HoldersOf("president").Single().Player, Is.EqualTo(GovernanceActors.Ai), "the game runs it again");
            Assert.That(region.ElectionPlayer, Is.EqualTo(GovernanceActors.Ai));

            // And back up, from North: out of North's offices.
            Assert.That(GovernanceSession.TakeRegionOffice(2, "president"), Is.True);
            Assert.That(GovernanceSession.IsAboveTown(2), Is.True);
            Assert.That(GovernanceSession.For(North).Holds(2, "mayor"), Is.False);
            Assert.That(GovernanceSession.For(North).HoldersOf("mayor").Single().Player, Is.EqualTo(GovernanceActors.Ai));
            Assert.That(GovernanceSession.TakeRegionOffice(2, "mayor"), Is.False, "not the region's office");
            Assert.That(GovernanceSession.TakeRegionOffice(GovernanceActors.Ai, "president"), Is.False);
        }

        // ---- elections ----------------------------------------------------------------

        [Test]
        public void TheRegionsVotersKeepOrDropItsHead()
        {
            StartWithPresident();
            RegionGovernment region = GovernanceSession.Region;
            region.Elections = new RegionElectionRules { TermYears = 4, Month = 3, Day = 1 };
            long start = GameCalendar.DaysFromCivil(2030, 1, 10);
            Assert.That(region.StepDay(start, GovernanceSession.RegionMembers, _ => 1000), Is.Null, "the first day sets the date");
            Assert.That(region.NextElectionDay, Is.EqualTo(GameCalendar.DaysFromCivil(2034, 3, 1)), "one term after the region starts");
            Assert.That(region.StepDay(region.NextElectionDay - 1, GovernanceSession.RegionMembers, _ => 1000), Is.Null);

            // The main municipality (9 000 people) turns against the region; North (1 000) likes it.
            for (int k = 0; k < 3; k++) region.Note(Home, RegionDeed.Refused);
            region.Note(North, RegionDeed.Granted);
            int Residents(byte n) => n == Home ? 9000 : 1000;
            Assert.That(region.ShareBp(GovernanceSession.RegionMembers, Residents), Is.LessThan(RegionGovernment.EvenBp));

            RegionVote lost = region.StepDay(region.NextElectionDay, GovernanceSession.RegionMembers, Residents);
            Assert.That(lost.Won, Is.False);
            Assert.That(lost.Player, Is.EqualTo(1));
            Assert.That(region.State.Holds(1, "president"), Is.False, "the game takes the office");
            Assert.That(RegionalOffice.Played(Permissions.RegionFunding), Is.False);
            Assert.That(GovernanceSession.IsAboveTown(1), Is.True, "still the region's, without its powers");
            Assert.That(GovernanceSession.Allows(1, Permissions.RegionFunding), Is.False);
            Assert.That(region.NextElectionDay, Is.EqualTo(GameCalendar.DaysFromCivil(2038, 3, 1)));

            // Counted one voice a town (a college of councillors), North's good opinion weighs as much.
            region.Elections.ByTowns = true;
            for (int k = 0; k < 2; k++) region.Note(North, RegionDeed.Granted);
            RegionVote back = region.StepDay(region.NextElectionDay, GovernanceSession.RegionMembers, Residents);
            Assert.That(back.Won, Is.True);
            Assert.That(region.State.Holds(1, "president"), Is.True, "won back");
        }

        [Test]
        public void ACycleYearFixesTheElectionYears()
        {
            var rules = new RegionElectionRules { TermYears = 6, CycleYear = 2028, Month = 3, Day = 15 };
            Assert.That(rules.First(GameCalendar.DaysFromCivil(2026, 5, 1)), Is.EqualTo(GameCalendar.DaysFromCivil(2028, 3, 15)));
            Assert.That(rules.First(GameCalendar.DaysFromCivil(2028, 4, 1)), Is.EqualTo(GameCalendar.DaysFromCivil(2034, 3, 15)), "this year's is past");
            Assert.That(rules.After(GameCalendar.DaysFromCivil(2028, 3, 15)), Is.EqualTo(GameCalendar.DaysFromCivil(2034, 3, 15)));
        }

        [Test]
        public void WithoutRegionalElectionsTheSeatLastsTheGame()
        {
            StartWithPresident();
            RegionGovernment region = GovernanceSession.Region;
            for (int k = 0; k < 5; k++) region.Note(Home, RegionDeed.Refused);
            Assert.That(region.StepDay(GameCalendar.DaysFromCivil(2040, 1, 1), GovernanceSession.RegionMembers, _ => 1), Is.Null);
            Assert.That(region.State.Holds(1, "president"), Is.True);
        }

        // ---- budget and agreements with each town ------------------------------------------

        [Test]
        public void TheRegionPaysItsGrantsFromItsOwnBudget()
        {
            StartWithPresident();
            RegionGovernment region = GovernanceSession.Region;
            long now = GameCalendar.DaysFromCivil(2030, 1, 1) * 86_400_000L;
            region.EnsureBudget(new FixedFiscalRules(), now, 10_000);
            Assert.That(region.Budget.BalanceCents, Is.EqualTo(10_000 * Agreements.RegionalCentsPerResident), "a year of its transfer to start with");

            var homeBudget = new MunicipalBudget(new FixedFiscalRules(), now);
            var northBudget = new MunicipalBudget(new FixedFiscalRules(), now);
            long month = GameCalendar.MonthNumber(now);
            Assert.That(region.SetGrant(North, 1_000_000, 2, month), Is.Null);
            Assert.That(region.SetGrant(North, -1, 2, month), Is.Not.Null);
            Assert.That(region.SetGrant(North, 1_000_000, 0, month), Is.Not.Null, "a grant runs at least a month");

            long northBefore = northBudget.BalanceCents, regionBefore = region.Budget.BalanceCents;
            int standing = region.Find(North).StandingBp;
            MunicipalBudget BudgetOf(byte n) => n == Home ? homeBudget : n == North ? northBudget : null;
            List<(byte town, long cents)> paid = region.CloseMonth(now, month, GovernanceSession.RegionMembers, _ => 5_000, BudgetOf);
            Assert.That(paid, Is.EqualTo(new[] { (North, 1_000_000L) }));
            Assert.That(northBudget.BalanceCents - northBefore, Is.EqualTo(1_000_000));
            Assert.That(region.Budget.BalanceCents, Is.EqualTo(regionBefore - 1_000_000 + 10_000L * Agreements.RegionalCentsPerResident / 12),
                "the grant paid, and the state's transfer by both towns' residents");
            Assert.That(region.Find(North).StandingBp, Is.GreaterThan(standing), "a grant paid: the town thinks better of the region");
            Assert.That(region.Find(Home), Is.Not.Null, "every member town has its row");

            region.CloseMonth(now, month + 1, GovernanceSession.RegionMembers, _ => 5_000, BudgetOf);
            Assert.That(region.Find(North).GrantedCents, Is.EqualTo(2_000_000));
            Assert.That(region.Find(North).GrantMonthlyCents, Is.EqualTo(0), "two months, then it ends");
        }

        [Test]
        public void ARegionGrantStopsWhenItsFundsRunOut()
        {
            StartWithPresident();
            RegionGovernment region = GovernanceSession.Region;
            long now = GameCalendar.DaysFromCivil(2030, 1, 1) * 86_400_000L;
            region.EnsureBudget(new FixedFiscalRules(), now, 0);
            var northBudget = new MunicipalBudget(new FixedFiscalRules(), now);
            long month = GameCalendar.MonthNumber(now);
            region.SetGrant(North, 1_000_000, 12, month);
            Assert.That(region.CloseMonth(now, month, GovernanceSession.RegionMembers, _ => 0, n => n == North ? northBudget : null), Is.Empty, "nothing in its budget");
            Assert.That(region.Budget.BalanceCents, Is.GreaterThanOrEqualTo(0));
        }

        // ---- saves ------------------------------------------------------------------------

        [Test]
        public void AnInsolventRegionIsStillInsolventAfterALoad()
        {
            GovernanceState home = StartWithPresident();
            RegionGovernment region = GovernanceSession.Region;
            long now = GameCalendar.DaysFromCivil(2030, 1, 1) * 86_400_000L;
            region.EnsureBudget(new FixedFiscalRules(), now, 100);
            region.Budget.Pay("construction:roads", region.Budget.BalanceCents + 100_000_000_000);
            for (int m = 1; m <= MunicipalBudget.OverdrawnMonthsToInsolvency; m++) region.Budget.CloseMonth(now + m * 31 * 86_400_000L, 0, _ => true);
            Assert.That(region.Budget.Insolvent, Is.True);

            byte[] bytes = SaveSection(home);
            GovernanceSession.EndGame();
            GovernanceSession.PendingLoad = bytes;
            GovernanceSession.Start(RegionAndTown(), VacancyPolicy.AppointerActs);
            GovernanceSession.Region.EnsureBudget(new FixedFiscalRules(), now, 100);
            Assert.That(GovernanceSession.Region.Budget.Insolvent, Is.True);
        }

        [Test]
        public void TheRegionRoundTripsThroughTheSave()
        {
            GovernanceState home = StartWithPresident();
            RegionGovernment region = GovernanceSession.Region;
            region.Elections = new RegionElectionRules();
            region.StepDay(GameCalendar.DaysFromCivil(2030, 1, 1), GovernanceSession.RegionMembers, _ => 1);
            region.Note(North, RegionDeed.Granted);
            long now = GameCalendar.DaysFromCivil(2030, 1, 1) * 86_400_000L;
            region.EnsureBudget(new FixedFiscalRules(), now, 100);
            region.SetGrant(North, 50_000, 6, GameCalendar.MonthNumber(now));
            long balance = region.Budget.BalanceCents;
            long next = region.NextElectionDay;

            byte[] bytes = SaveSection(home);
            GovernanceSession.EndGame();
            GovernanceSession.PendingLoad = bytes;
            GovernanceSession.Start(RegionAndTown(), VacancyPolicy.AppointerActs);

            RegionGovernment loaded = GovernanceSession.Region;
            Assert.That(loaded, Is.Not.Null);
            Assert.That(loaded.State.Holds(1, "president"), Is.True);
            Assert.That(loaded.ElectionPlayer, Is.EqualTo(1));
            Assert.That(GovernanceSession.IsAboveTown(1), Is.True);
            Assert.That(GovernanceSession.MunicipalityOf(2), Is.EqualTo(North));
            Assert.That(loaded.NextElectionDay, Is.EqualTo(next));
            Assert.That(loaded.Find(North).StandingBp, Is.EqualTo(RegionGovernment.EvenBp + RegionGovernment.GrantedBp));
            Assert.That(loaded.Find(North).GrantMonthlyCents, Is.EqualTo(50_000));
            Assert.That(loaded.Budget, Is.Null, "made again at the next tick, from the saved bytes");
            loaded.EnsureBudget(new FixedFiscalRules(), now, 100);
            Assert.That(loaded.Budget.BalanceCents, Is.EqualTo(balance));

            // The same bytes again (a joiner's copy of the save) give the same section.
            Assert.That(SaveSection(GovernanceSession.Current), Is.EqualTo(SaveSection(GovernanceSession.Current)));
        }

        [Test]
        public void AnOlderSavesRegionHolderMovesIntoTheRegion()
        {
            // Phase 1 (issue #1408): the president sat in the main municipality's copy of the region's offices.
            var old = new GovernanceState(RegionAndTown(), VacancyPolicy.Ai);
            old.SetElected("mayor", 0);
            old.TakeOffice(1, "president");
            old.SetElected("mayor", 0);
            using var m = new MemoryStream();
            using (var o = new BinaryWriter(m))
            {
                old.Write(o);
                o.Write((byte)2);   // the neighbours' block of layout 6: none
                o.Write(0);
                o.Write(0);
            }

            GovernanceSession.PendingLoad = m.ToArray();
            GovernanceState home = GovernanceSession.Start(RegionAndTown(), VacancyPolicy.AppointerActs);
            Assert.That(home.Holds(1, "president"), Is.False);
            Assert.That(home.Head, Is.EqualTo(0));
            Assert.That(GovernanceSession.Region.State.Holds(1, "president"), Is.True);
            Assert.That(GovernanceSession.Region.ElectionPlayer, Is.EqualTo(1));
            Assert.That(GovernanceSession.IsAboveTown(1), Is.True);
            Assert.That(RegionalOffice.Played(Permissions.RegionOpinion), Is.True);
        }

        [Test]
        public void ABadRegionBlockIsRefused()
        {
            GovernanceState home = StartWithPresident();
            byte[] good = SaveSection(home);
            GovernanceSession.EndGame();

            // The last four bytes are the one seat above the town: make it the AI.
            byte[] bad = (byte[])good.Clone();
            System.BitConverter.GetBytes(GovernanceActors.Ai).CopyTo(bad, bad.Length - 4);
            GovernanceSession.PendingLoad = bad;
            Assert.Throws<InvalidDataException>(() => GovernanceSession.Start(RegionAndTown(), VacancyPolicy.AppointerActs));
        }
    }
}
