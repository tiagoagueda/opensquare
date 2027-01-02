using System;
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
    /// Institutions per neighbour town (issue #1414): a neighbour that names a ruleset has
    /// that ruleset's offices, elections and taxes, and lies in the region only when it is of the
    /// main municipality's country; one that names none, or a ruleset that is not installed, is as
    /// before; and the names are saved (layout 8). Plain C#; runs in Unity and with
    /// <c>dotnet test DotNet/OpenSquare.Pure.sln</c>.
    /// </summary>
    public class NeighbourInstitutionsTests
    {
        const byte Home = GovernanceSession.HomeMunicipality;
        const byte North = 2, South = 3, East = 4;
        const string Abroad = "abroad.rules/district";
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        static IReadOnlyDictionary<string, object> Map(params (string key, object value)[] e) => e.ToDictionary(x => x.key, x => x.value);

        static IReadOnlyList<object> List(params object[] items) => items;

        /// <summary>The main municipality's country: a region above a town with a mayor.</summary>
        static GovernanceDefinition HomeOffices() => GovernanceReader.Read(new DataTable(Map(
            ("id", "town"),
            ("levels", List(
                Map(("id", "region"), ("kind", "region")),
                Map(("id", "town"), ("kind", "municipality"), ("parent", "region")))),
            ("bodies", List(Map(("id", "assembly"), ("level", "town")))),
            ("offices", List(
                Map(("id", "president"), ("level", "region"), ("filled_by", "election"), ("head", true), ("playable", true),
                    ("permissions", List("region.funding", "region.networks", "region.opinion"))),
                Map(("id", "mayor"), ("level", "town"), ("head", true), ("playable", true), ("body", "assembly"), ("elected_by", "assembly"), ("permissions", List("*"))),
                Map(("id", "councillor"), ("level", "town"), ("body", "assembly"), ("elected_by", "assembly"), ("playable", true), ("max_holders", 9.0),
                    ("permissions", List("politics.vote"))))),
            ("opposition_office", "councillor")), "home"), "home.rules");

        /// <summary>Another country's: a council whose leader heads the town.</summary>
        static GovernanceDefinition AbroadOffices() => GovernanceReader.Read(new DataTable(Map(
            ("id", "district"),
            ("levels", List(Map(("id", "district"), ("kind", "municipality")))),
            ("bodies", List(Map(("id", "council"), ("level", "district")))),
            ("offices", List(
                Map(("id", "leader"), ("level", "district"), ("head", true), ("playable", true), ("body", "council"), ("elected_by", "council"), ("permissions", List("*"))),
                Map(("id", "member"), ("level", "district"), ("body", "council"), ("elected_by", "council"), ("playable", true), ("max_holders", 9.0),
                    ("permissions", List("politics.vote"))))),
            ("opposition_office", "member")), "abroad"), "abroad.rules");

        static FixedFiscalRules AbroadTaxes() => new FixedFiscalRules
        {
            Id = Abroad,
            TaxList = new List<TaxRate>
            {
                new TaxRate { Id = "council_tax_home", Name = "Council tax", Base = TaxBase.Property, Scope = PropertyScope.Homes, RateBp = 100, MinRateBp = 0, MaxRateBp = 200, MunicipalShareBp = 1_000 },
                new TaxRate { Id = "business_rates", Name = "Business rates", Base = TaxBase.Property, Scope = PropertyScope.Business, RateBp = 200, MinRateBp = 200, MaxRateBp = 200, MunicipalShareBp = 4_000, SetByState = true },
            },
            FeeList = new List<FeeRule>(),
            TransferList = new List<TransferRule>(),
            StartingCashCents = 3_000_000_00,
        };

        /// <summary>Rules that elect a body called "council".</summary>
        sealed class CouncilRules : IPoliticalRules
        {
            readonly SimpleRules m_Simple = new SimpleRules { Seats = 30 };

            public string Id => Abroad;
            public IReadOnlyList<BodyView> Bodies { get; } = new[] { new BodyView { Id = "council", Name = "Council" } };
            public string MayorFrom => "council";
            public int MaxConsecutiveTerms => 0;
            public int TermYears => 4;
            public bool GovernmentSetsTransfers => m_Simple.GovernmentSetsTransfers;
            public int ReferendumMinTurnoutBp => m_Simple.ReferendumMinTurnoutBp;
            public int RetryMonths => m_Simple.RetryMonths;
            public int ReferendumRetryMonths => m_Simple.ReferendumRetryMonths;
            public IReadOnlyList<TaxView> MunicipalTaxes => Array.Empty<TaxView>();
            public IReadOnlyList<string> ContestedProjects => m_Simple.ContestedProjects;
            public CalendarDate NextElection(CalendarDate from, int gameStartYear) => m_Simple.NextElection(from, gameStartYear);
            public int SeatsFor(string bodyId, long electors) => 30;
            public int[] AllocateSeats(string bodyId, long[] votes, int seats, uint seed) => m_Simple.AllocateSeats(bodyId, votes, seats, seed);
            public ApprovalRule ApprovalFor(string kind, long cents) => new ApprovalRule { By = Approver.Body, BodyId = "council" };
        }

        Func<IEnumerable<byte>> m_MapNeighbours;
        Func<string, byte, TownInstitutions> m_Find;
        Func<Func<MapPoint, MunicipalBudget>> m_TaxedBy;
        bool m_Installed;
        int m_Asked;

        [SetUp]
        public void SetUp()
        {
            m_MapNeighbours = LobbyStart.MapNeighbours;
            m_Find = GovernanceSession.FindInstitutions;
            m_TaxedBy = BudgetScope.TaxedBy;
            LobbyStart.MapNeighbours = null;
            BudgetScope.TaxedBy = null;
            m_Installed = true;
            m_Asked = 0;
            GovernanceSession.EndGame();
            GovernanceSession.FindInstitutions = (id, n) =>
            {
                m_Asked++;
                return m_Installed && id == Abroad ? new TownInstitutions(Abroad, "ZZ", AbroadOffices(), AbroadTaxes(), new CouncilRules())
                    : id == "home.rules/other" ? new TownInstitutions(id, "XX", HomeOffices(), new FixedFiscalRules(), new SimpleRules())
                    : null;
            };
            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            EconomySession.Start(42, Start, false);
            PoliticsSession.Start(new SimpleRules(), 42, Start);
        }

        [TearDown]
        public void TearDown()
        {
            LobbyStart.Disarm();
            LobbyStart.MapNeighbours = m_MapNeighbours;
            GovernanceSession.EndGame();
            GovernanceSession.FindInstitutions = m_Find;
            BudgetScope.TaxedBy = m_TaxedBy;
            GovernanceSession.NextVacancies = VacancyPolicy.AppointerActs;
            PoliticsSession.EndGame();
            EconomySession.Reset();
            EconomySession.Prepare(null, null);
        }

        static void Ok(LobbyState s, LobbyChange c) => Assert.That(s.Sequence(c), Is.Null, c.ToString());

        /// <summary>Ana (0) runs the main municipality, Bea (1) heads North, Carl (2) heads South, Dan (3) is the region's president. North names <paramref name="north"/>.</summary>
        static GovernanceState StartGame(string north)
        {
            LobbyState s = LobbyState.Create(LobbySessionKind.Mesh, "Ana", new[] { (Home, "Coquelles"), (North, "Folkestone"), (South, "Calais") });
            Ok(s, LobbyChange.Join(0, 1, "Bea"));
            Ok(s, LobbyChange.Join(0, 2, "Carl"));
            Ok(s, LobbyChange.Join(0, 3, "Dan"));
            Ok(s, LobbyChange.Seat(0, 1, North));
            Ok(s, LobbyChange.Seat(0, 2, South));
            Ok(s, LobbyChange.Seat(0, 3, Home, "president"));
            LobbyStart.Arm(LobbyStart.Plan(s, 0));
            GovernanceSession.HomeInstitutions = new TownInstitutions("home.rules/town", "XX");
            if (north != null) GovernanceSession.NextNeighbourRulesets = new Dictionary<byte, string> { [North] = north };
            return GovernanceSession.Start(HomeOffices(), GovernanceSession.NextVacancies);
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

        static GovernanceState Load(byte[] saved)
        {
            GovernanceSession.EndGame();
            GovernanceSession.HomeInstitutions = new TownInstitutions("home.rules/town", "XX");
            GovernanceSession.PendingLoad = saved;
            return GovernanceSession.Start(HomeOffices(), VacancyPolicy.AppointerActs);
        }

        // ---- a town's own offices, politics and budget -------------------------------

        [Test]
        public void ANeighbourThatNamesNoRulesetIsAsBefore()
        {
            StartGame(null);
            Assert.That(GovernanceSession.NeighbourRulesets, Is.Empty);
            Assert.That(GovernanceSession.For(North).Definition, Is.SameAs(GovernanceSession.Current.Definition));
            Assert.That(GovernanceSession.AnyOwnInstitutions, Is.False);
            Assert.That(GovernanceSession.RegionMembers, Is.EqualTo(new[] { Home, North, South }));
            GovernanceSession.EnsureNeighbourWorlds(Start);
            Assert.That(GovernanceSession.BudgetOf(North).Rules, Is.SameAs(EconomySession.Rules));
            Assert.That(GovernanceSession.PoliticsOf(North).Rules, Is.SameAs(PoliticsSession.Home.Rules));
            Assert.That(GovernanceSession.LandBudget(North), Is.Null);
            Assert.That(m_Asked, Is.Zero, "nothing is looked for");
        }

        [Test]
        public void ANeighbourHasItsOwnRulesetsOfficesTaxesAndElections()
        {
            StartGame(Abroad);
            GovernanceState north = GovernanceSession.For(North);
            Assert.That(north.Definition.Id, Is.EqualTo("abroad.rules/district"));
            Assert.That(north.Head, Is.EqualTo(1), "Bea is its leader");
            Assert.That(north.Holds(1, "leader"), Is.True);
            Assert.That(GovernanceSession.For(South).Definition, Is.SameAs(GovernanceSession.Current.Definition), "the other neighbour follows the main municipality's rules");

            GovernanceSession.EnsureNeighbourWorlds(Start);
            MunicipalBudget budget = GovernanceSession.BudgetOf(North);
            Assert.That(budget.Rules.Id, Is.EqualTo(Abroad));
            Assert.That(budget.TaxRateBp("council_tax_home"), Is.EqualTo(100));
            Assert.That(budget.TaxRateBp("property_residential"), Is.Zero, "not the main municipality's tax");
            Assert.That(GovernanceSession.LandBudget(North), Is.SameAs(budget));
            Assert.That(GovernanceSession.LandBudget(South), Is.Null);
            Assert.That(GovernanceSession.LandBudget(Home), Is.Null);

            GovernanceSession.StepNeighbourPolitics(Start, GameCalendar.DayNumber(Start));
            PoliticsWorld politics = GovernanceSession.PoliticsOf(North);
            Assert.That(politics.TotalSeats("council"), Is.EqualTo(30));
            Assert.That(politics.TotalSeats("assembly"), Is.Zero);
            Assert.That(EconomySession.Current.Budget.Rules.Id, Is.EqualTo("fixed"), "the economy's rules are the game's");
        }

        [Test]
        public void ANeighboursRulesetIsNamedBeforeItsGovernmentStarts()
        {
            GovernanceSession.Start(HomeOffices(), VacancyPolicy.AppointerActs);
            Assert.That(GovernanceSession.SetNeighbourRuleset(Home, Abroad), Is.False, "the main municipality's are the game's");
            Assert.That(GovernanceSession.SetNeighbourRuleset(North, new string('x', GovernanceSession.MaxRulesetId + 1)), Is.False);
            Assert.That(GovernanceSession.SetNeighbourRuleset(North, Abroad), Is.True);
            GovernanceState north = GovernanceSession.StartNeighbour(North, HomeOffices(), VacancyPolicy.AppointerActs);
            Assert.That(north.Definition.HeadOffice, Is.EqualTo("leader"));
            Assert.That(GovernanceSession.SetNeighbourRuleset(North, null), Is.False, "a government that runs keeps its offices");
            Assert.That(GovernanceSession.SetNeighbourRuleset(South, Abroad), Is.True);
            Assert.That(GovernanceSession.SetNeighbourRuleset(South, null), Is.True);
            Assert.That(GovernanceSession.NeighbourRulesets.Keys, Is.EqualTo(new[] { North }));
        }

        // ---- the region ends at the border ---------------------------------------------

        [Test]
        public void TheRegionHasNoPowerOverATownOfAnotherCountry()
        {
            StartGame(Abroad);
            Assert.That(GovernanceSession.RegionMembers, Is.EqualTo(new[] { Home, South }));
            Assert.That(GovernanceSession.IsRegionMember(North), Is.False);
            Assert.That(GovernanceSession.IsRegionMember(South), Is.True);
            Assert.That(GovernanceSession.IsAboveTown(3), Is.True);

            var networks = new[] { Permissions.RegionNetworks };
            MunicipalRefusal At(params byte[] towns) => MunicipalChecks.Check(3, networks, towns.Select(t => new MunicipalPlace(t, 0)).ToList(), out _);
            Assert.That(At(Home), Is.EqualTo(MunicipalRefusal.None));
            Assert.That(At(South), Is.EqualTo(MunicipalRefusal.None));
            Assert.That(At(North), Is.EqualTo(MunicipalRefusal.OutsideRegion));
            Assert.That(At(Home, North), Is.EqualTo(MunicipalRefusal.OutsideRegion), "not across the border either");
            Assert.That(MunicipalChecks.Check(3, networks, null, out _), Is.EqualTo(MunicipalRefusal.None), "city-wide");
        }

        [Test]
        public void TheBorderHoldsForATownNobodyPlays()
        {
            GovernanceSession.HomeInstitutions = new TownInstitutions("home.rules/town", "XX");
            GovernanceSession.NextNeighbourRulesets = new Dictionary<byte, string> { [East] = Abroad };
            GovernanceSession.Start(HomeOffices(), VacancyPolicy.AppointerActs);
            Assert.That(GovernanceSession.TakeRegionOffice(3, "president"), Is.True);
            Assert.That(GovernanceSession.SharesRegion(East), Is.False);
            Assert.That(MunicipalChecks.Check(3, new[] { Permissions.RegionNetworks }, new[] { new MunicipalPlace(East, 0) }, out string refused),
                Is.EqualTo(MunicipalRefusal.OutsideRegion));
            Assert.That(refused, Is.EqualTo(Permissions.RegionNetworks));
        }

        [Test]
        public void AnotherRulesetOfTheSameCountryIsInTheRegion()
        {
            StartGame("home.rules/other");
            Assert.That(GovernanceSession.SharesRegion(North), Is.True);
            Assert.That(GovernanceSession.RegionMembers, Is.EqualTo(new[] { Home, North, South }));

            var a = new TownInstitutions("a/one", "");
            Assert.That(a.SharesRegionWith(new TownInstitutions("b/two", "")), Is.False, "no country is not a country in common");
            Assert.That(a.SharesRegionWith(new TownInstitutions("a/one", "")), Is.True);
            Assert.That(a.SharesRegionWith(null), Is.False);
        }

        // ---- the save -------------------------------------------------------------------

        [Test]
        public void TheRulesetsSurviveASave()
        {
            GovernanceState home = StartGame(Abroad);
            GovernanceSession.EnsureNeighbourWorlds(Start);
            GovernanceSession.StepNeighbourPolitics(Start, GameCalendar.DayNumber(Start));
            GovernanceSession.BudgetOf(North).SetTaxRate("council_tax_home", 150);
            byte[] saved = SaveSection(home);

            GovernanceState loaded = Load(saved);
            Assert.That(GovernanceSession.NeighbourRulesets[North], Is.EqualTo(Abroad));
            Assert.That(GovernanceSession.For(North).Holds(1, "leader"), Is.True);
            Assert.That(SaveSection(loaded), Is.EqualTo(saved));
            GovernanceSession.EnsureNeighbourWorlds(Start);
            Assert.That(GovernanceSession.BudgetOf(North).TaxRateBp("council_tax_home"), Is.EqualTo(150));
            Assert.That(GovernanceSession.PoliticsOf(North).TotalSeats("council"), Is.EqualTo(30));
            Assert.That(GovernanceSession.RegionMembers, Is.EqualTo(new[] { Home, South }));
        }

        [Test]
        public void ARulesetOfATownNobodyPlaysIsSavedToo()
        {
            GovernanceSession.NextNeighbourRulesets = new Dictionary<byte, string> { [East] = Abroad };
            byte[] saved = SaveSection(GovernanceSession.Start(HomeOffices(), VacancyPolicy.AppointerActs));
            Load(saved);
            Assert.That(GovernanceSession.HasNeighbourGovernments, Is.False);
            Assert.That(GovernanceSession.NeighbourRulesets[East], Is.EqualTo(Abroad));
        }

        [Test]
        public void AMissingPackageDoesNotBreakALoadAndMayComeBack()
        {
            GovernanceState home = StartGame(Abroad);
            GovernanceSession.EnsureNeighbourWorlds(Start);
            GovernanceSession.StepNeighbourPolitics(Start, GameCalendar.DayNumber(Start));
            Assert.That(GovernanceSession.PoliticsOf(North).PlayerIsMayor, Is.True);
            byte[] saved = SaveSection(home);

            m_Installed = false;
            GovernanceState loaded = Load(saved);
            GovernanceState north = GovernanceSession.For(North);
            Assert.That(north.Definition, Is.SameAs(loaded.Definition), "the main municipality's rules");
            Assert.That(GovernanceSession.MunicipalityOf(1), Is.EqualTo(North), "Bea still belongs there");
            Assert.That(GovernanceSession.IsRegionMember(North), Is.True);
            GovernanceSession.EnsureNeighbourWorlds(Start);
            Assert.That(GovernanceSession.LandBudget(North), Is.Null);
            Assert.That(GovernanceSession.BudgetOf(North).Rules, Is.SameAs(EconomySession.Rules));
            Assert.That(GovernanceSession.PoliticsOf(North).TotalSeats("assembly"), Is.EqualTo(21), "its assembly is seated by the last votes");
            GovernanceSession.StepNeighbourPolitics(Start, GameCalendar.DayNumber(Start));
            Assert.That(north.Holds(1, "mayor"), Is.True, "Bea, who led the council, is mayor");
            Assert.That(GovernanceSession.NeighbourRulesets[North], Is.EqualTo(Abroad), "the name is kept");

            saved = SaveSection(loaded);
            m_Installed = true;
            Load(saved);
            GovernanceSession.EnsureNeighbourWorlds(Start);
            GovernanceSession.StepNeighbourPolitics(Start, GameCalendar.DayNumber(Start));
            Assert.That(GovernanceSession.For(North).Holds(1, "leader"), Is.True, "the package is back, and its offices");
            Assert.That(GovernanceSession.IsRegionMember(North), Is.False);
        }

        [Test]
        public void ASaveOfLayout7HasNoRulesets()
        {
            GovernanceState home = StartGame(null);
            byte[] now = SaveSection(home);
            int government;
            using (var m = new MemoryStream())
            {
                using (var o = new BinaryWriter(m)) home.Write(o);
                government = m.ToArray().Length;
            }

            // Layout 7: the neighbours' block had layout 3 and no names (an int, none here).
            Assert.That(now[government], Is.EqualTo(4));
            byte[] old = now.Take(government).Append((byte)3).Concat(now.Skip(government + 1 + sizeof(int))).ToArray();
            Load(old);
            Assert.That(GovernanceSession.NeighbourRulesets, Is.Empty);
            Assert.That(GovernanceSession.For(North).Holds(1, "mayor"), Is.True);
            Assert.That(GovernanceSession.IsAboveTown(3), Is.True, "the region's block follows as before");
        }

        [Test]
        public void ABadListOfRulesetsIsRefused()
        {
            GovernanceState home = GovernanceSession.Start(HomeOffices(), VacancyPolicy.AppointerActs);
            byte[] With(Action<BinaryWriter> names)
            {
                using var m = new MemoryStream();
                using (var o = new BinaryWriter(m))
                {
                    home.Write(o);
                    o.Write((byte)4);
                    names(o);
                }

                return m.ToArray();
            }

            var bad = new[]
            {
                With(o => o.Write(-1)),
                With(o => o.Write(int.MaxValue)),
                With(o => { o.Write(1); o.Write(Home); o.Write(Abroad); }),
                With(o => { o.Write(1); o.Write(North); o.Write(string.Empty); }),
                With(o => { o.Write(1); o.Write(North); o.Write(new string('x', GovernanceSession.MaxRulesetId + 1)); }),
                With(o => { o.Write(2); o.Write(North); o.Write(Abroad); o.Write(North); o.Write(Abroad); }),
            };
            foreach (byte[] b in bad)
            {
                Assert.Throws<InvalidDataException>(() => Load(b));
            }
        }

        // ---- the taxes of its homes and firms ------------------------------------------

        static (EconomyWorld world, List<HouseholdView> homes) MonthOfTaxes(MunicipalBudget west)
        {
            var catalog = new GoodsCatalog();
            catalog.Add(new GoodDef { Id = "grain", Sector = GoodSector.Primary, Cargo = CargoClass.Bulk, WorldPriceCents = 230_00 });
            var farm = new IndustryDef { Id = "farm", LandUse = "agricultural", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2 };
            farm.Outputs.Add(new GoodRate(0, 1000));
            catalog.Add(farm);
            var services = new EconomyServices { Households = new SyntheticHouseholds(200, new MapPoint(0, 0), 1500, 7), Sites = new VirtualSites() };
            var world = new EconomyWorld(catalog, new FixedFiscalRules(), services, 7, Start);
            var homes = new List<HouseholdView>();
            services.Households.GetHouseholds(homes);
            BudgetScope.TaxedBy = west == null ? (Func<Func<MapPoint, MunicipalBudget>>)null : () => p => p.X < 0 ? west : null;
            long now = world.NowMs;
            while (world.Budget.History.Count == 0) world.Step(now += EconomyMath.MsPerHour);
            return (world, homes);
        }

        static long Due(IEnumerable<HouseholdView> homes, int rateBp, int shareBp) =>
            homes.Sum(h => EconomyMath.ApplyBp(EconomyMath.ApplyBp(h.HomeAssessedValueCents / 12, rateBp), shareBp));

        [Test]
        public void HomesOnItsLandPayItsOwnTaxes()
        {
            var west = new MunicipalBudget(AbroadTaxes(), Start);
            (EconomyWorld world, List<HouseholdView> homes) = MonthOfTaxes(west);
            List<HouseholdView> theirs = homes.Where(h => h.Home.X < 0).ToList();
            Assert.That(theirs, Is.Not.Empty);

            west.Current.Income.TryGetValue("tax:council_tax_home", out long received);
            Assert.That(received, Is.GreaterThan(0));
            Assert.That(received + west.Current.Uncollected, Is.EqualTo(Due(theirs, 100, 1_000)), "the town's share of its council tax, from its homes alone");
            Assert.That(west.Current.Income.Keys, Has.None.EqualTo("tax:property_residential"));

            BudgetMonth home = world.Budget.History[0];
            Assert.That(home.Income.Keys, Has.None.EqualTo("tax:council_tax_home"));
            Assert.That(home.Income["tax:property_residential"], Is.GreaterThan(0).And.LessThanOrEqualTo(Due(homes.Where(h => h.Home.X >= 0), 35, 10_000)));
        }

        [Test]
        public void WithoutOwnInstitutionsEveryHomePaysTheMainMunicipality()
        {
            (EconomyWorld world, List<HouseholdView> homes) = MonthOfTaxes(null);
            Assert.That(world.Budget.History[0].Income["tax:property_residential"],
                Is.GreaterThan(Due(homes.Where(h => h.Home.X >= 0), 35, 10_000)).And.LessThanOrEqualTo(Due(homes, 35, 10_000)));
        }
    }
}
