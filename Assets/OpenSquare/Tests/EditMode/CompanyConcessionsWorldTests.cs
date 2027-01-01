using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using ConcessionContract = OpenSquare.Core.Utilities.ConcessionContract;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Running a bus concessionaire and a utility concessionaire (issue
    /// #1412) on a real ECS world: the town's contract holds a played
    /// company's timetable and vehicles, its own rules renew its fleet out of
    /// its cash, it keeps its network up, answers on renewal and bids for
    /// facilities, and with nobody playing nothing of it applies.
    /// </summary>
    public class CompanyConcessionsWorldTests
    {
        static readonly long April = GameCalendar.ToMilliseconds(2027, 4, 14, 12);
        static readonly long May = GameCalendar.ToMilliseconds(2027, 5, 1, 6);

        /// <summary>A facility of <see cref="Layer"/>.</summary>
        const string Tower = "water.tower";
        const UtilityLayer Layer = UtilityLayer.WaterDistribution;

        World m_World;
        TransportSystem m_Transport;
        EntityManager Em => m_World.EntityManager;

        static IReadOnlyDictionary<string, object> Map(params (string key, object value)[] entries) => entries.ToDictionary(e => e.key, e => e.value);

        static IReadOnlyList<object> List(params object[] items) => items;

        static GovernanceDefinition Town(double capital) => GovernanceReader.Read(new DataTable(Map(
            ("id", "town"),
            ("levels", List(Map(("id", "nation"), ("kind", "state")), Map(("id", "town"), ("kind", "municipality"), ("parent", "nation")))),
            ("bodies", List(Map(("id", "council"), ("level", "town")))),
            ("offices", List(
                Map(("id", "mayor"), ("level", "town"), ("head", true), ("playable", true), ("body", "council"), ("elected_by", "council"), ("permissions", List("politics.*", "team.*", "transport.*", "utilities.*"))))),
            ("organisations", List(
                Map(("id", "buses"), ("name", "Bus Co"), ("capital", capital), ("owns", List("transit_operator:concession")),
                    ("offices", List(Map(("id", "ceo"), ("playable", true), ("permissions", List("transport.lines")))))),
                Map(("id", "water"), ("name", "Water Co"), ("capital", capital), ("owns", List("utility_concession:*")),
                    ("offices", List(Map(("id", "manager"), ("playable", true), ("permissions", List("utilities.build"))))))))), "test"), "test");

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Company concessions test world");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, April));
            m_Transport = m_World.CreateSystemManaged<TransportSystem>();
            CompanyAccounts.Reset();
            CompanyTerms.Reset();
            TransitRules.Current = null;
            UtilityRules.Current = null;
            UtilityStatus.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            GovernanceSession.EndGame();
            CompanyAccounts.Reset();
            CompanyTerms.Reset();
            EconomySession.Reset();
            TransitRules.Current = null;
            UtilityRules.Current = null;
            m_World.Dispose();
        }

        /// <summary>The town, with player 1 in <paramref name="office"/> (null: nobody plays a company).</summary>
        static GovernanceState Govern(string office, double capital = 50_000_000)
        {
            GovernanceState s = GovernanceSession.Start(Town(capital), VacancyPolicy.AppointerActs, April);
            s.SyncElection(0, true);
            if (office != null) s.TakeOffice(1, office);
            return s;
        }

        void Apply(ISimCommand command) => command.Apply(Em, 0);

        // ---- the bus concessionaire

        /// <summary>Line 4, every 20 minutes with six buses, run by the concession from a depot with room for more.</summary>
        Entity ConcededLine()
        {
            TransportFacilityType type = TransportCatalog.Types.First(t => t.Kind == TransportFacilityKind.BusDepot && t.LineBays >= 10 && t.Yards == null);
            Entity depot = Em.CreateEntity(typeof(TransportFacility));
            Em.SetComponentData(depot, new TransportFacility { Type = type.Id });
            Entity line = Em.CreateEntity(typeof(BusLine));
            Em.SetComponentData(line, new BusLine
            {
                Number = 4, Buses = 6, Depot = depot, VehicleType = "bus.city", Operator = new FixedString32Bytes("concession"),
            });
            Assert.That(TransportEditor.SetLineTimetable(Em, 4, Timetable.Every(1_200)), Is.Null);
            return line;
        }

        string Run(int headwaySeconds)
        {
            var c = new SetBusLineTimetableCommand(4, Timetable.Every(headwaySeconds));
            Apply(c);
            return c.Reason;
        }

        int Headway(Entity line) => TransportEditor.TimetableOf(Em, line, Em.GetComponentData<BusLine>(line)).HeadwayAt(ServiceDay.Weekday, 12 * 60);

        [Test]
        public void ThePlayedCompanyRunsItsLineWithinTheContract()
        {
            Govern("ceo");
            Entity line = ConcededLine();
            Assert.That(Run(900), Is.Null);
            Assert.That(Headway(line), Is.EqualTo(900));
            Assert.That(Run(700), Is.Not.Null, "within a third of what it runs now, but not of the contract");
            Assert.That(Run(1_800), Is.Not.Null);
            Assert.That(Headway(line), Is.EqualTo(900), "a refusal changes nothing");
            var peak = new SetBusLineServiceCommand(4, peakMinutes: 5);
            Apply(peak);
            Assert.That(peak.Reason, Is.Not.Null, "nor by the peak headway");

            var fewer = new SetBusLineBusesCommand(4, 4);
            Apply(fewer);
            Assert.That(fewer.Reason, Is.Null);
            var tooFew = new SetBusLineBusesCommand(4, 3);
            Apply(tooFew);
            Assert.That(tooFew.Reason, Is.Not.Null, "the contract's six, less a third");
            Assert.That(Em.GetComponentData<BusLine>(line).Buses, Is.EqualTo(4));
        }

        [Test]
        public void TheTownSetsANewContract()
        {
            Govern("ceo");
            Entity line = ConcededLine();
            Assert.That(Run(900), Is.Null);
            var contract = new SetLineContractCommand(4, Timetable.Every(600));
            Assert.That(CommandPermissions.For(contract), Is.EqualTo(Permissions.TransportLines));
            Assert.That(contract is IOwnedCommand, Is.False, "nobody's but the town's");
            Apply(contract);
            Assert.That(contract.Reason, Is.Null);
            Assert.That(Headway(line), Is.EqualTo(600), "it runs at once");
            Assert.That(Run(1_200), Is.Not.Null, "the old contract is over");
            Assert.That(Run(800), Is.Null);

            var vehicles = new SetLineContractCommand(4, null, 9);
            Apply(vehicles);
            Assert.That(vehicles.Reason, Is.Null);
            Assert.That(Headway(line), Is.EqualTo(800), "the line's timetable is left alone");
            LineTerms terms = LineContracts.TermsOf(Em, 4);
            Assert.That(terms.Buses, Is.EqualTo(9));
            Assert.That(terms.Timetable.SameAs(Timetable.Every(600)), Is.True, "and so is the contract's");
        }

        [Test]
        public void WithNobodyPlayingTheTownRunsTheLineAsBefore()
        {
            Govern(null);
            Entity line = ConcededLine();
            Assert.That(Run(300), Is.Null);
            Assert.That(Headway(line), Is.EqualTo(300));
            Assert.That(CompanyTerms.Current.Line(4, "concession"), Is.Null, "nothing agreed: the line as it runs is the contract");
        }

        [Test]
        public void HandingTheLineOnEndsTheContract()
        {
            Govern("ceo");
            ConcededLine();
            Assert.That(Run(900), Is.Null);
            Assert.That(CompanyTerms.Current.Line(4, "concession"), Is.Not.Null);
            var hand = new SetBusLineServiceCommand(4, operatorId: TransitOperator.MunicipalId);
            Apply(hand);
            Assert.That(hand.Reason, Is.Null);
            Assert.That(CompanyTerms.Current.Line(4, "concession"), Is.Null);
            Assert.That(Run(300), Is.Null, "the town's own line now");
        }

        [Test]
        public void ItsOwnRulesRenewItsFleetAndItKeepsTheSale()
        {
            Govern("ceo");
            long day = GameCalendar.DayNumber(April);
            FleetVehicle worn = m_Transport.Fleet.Buy(TransitVehicleCatalog.Type("bus.city"), "concession", day);
            FleetVehicle towns = m_Transport.Fleet.Buy(TransitVehicleCatalog.Type("bus.city"), TransitOperator.MunicipalId, day);
            worn.ConditionBp = towns.ConditionBp = FleetRenewal.WornConditionBp - 1;
            Assert.That(m_Transport.RenewCompanies(day, April), Is.False, "no rule, no replacement");

            var rule = new SetFleetRenewalCommand("bus.city", "bus.city", "concession");
            Assert.That(rule.OwnersIn(Em), Is.EqualTo(new[] { Owners.TransitOperator("concession") }));
            Apply(rule);
            Assert.That(rule.Reason, Is.Null);
            Assert.That(m_Transport.Fleet.Renewals, Is.Empty, "the city's rules are its own");

            Assert.That(m_Transport.RenewCompanies(day, April), Is.True);
            Assert.That(m_Transport.Fleet.Find(worn.Id), Is.Null, "no line needs it: sold");
            Assert.That(m_Transport.Fleet.Find(towns.Id), Is.Not.Null);
            Assert.That(CompanyAccounts.Current.Of("buses").Of(CompanyBooks.MonthOf(April))[CompanyMoney.Sales], Is.GreaterThan(0));
        }

        // ---- the utility concessionaire

        static void StartBudget()
        {
            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            EconomySession.Start(42, GameCalendar.DefaultStartMs, false);
        }

        void Concede()
        {
            StartBudget();
            var c = new SetUtilityOperatorCommand(Layer, UtilityOperator.Concession, editor: false);
            Apply(c);
            Assert.That(c.Reason, Is.Null);
        }

        ConcessionContract Contract()
        {
            Assert.That(ConcessionContracts.TryGet(Em, Layer, out ConcessionContract c), Is.True);
            return c;
        }

        [Test]
        public void ItsPlayerChoosesTheUpkeepAndAnswersOnRenewal()
        {
            Govern("manager");
            Concede();
            var lean = new SetConcessionUpkeepCommand(Layer, ConcessionUpkeep.Lean);
            Assert.That(lean.OwnersIn(Em).Single(), Is.EqualTo(Owners.UtilityConcession("water_distribution")));
            Apply(lean);
            Assert.That(lean.Reason, Is.Null);
            Assert.That(Contract().Upkeep, Is.EqualTo(ConcessionUpkeep.Lean));

            Apply(new SetConcessionRenewalCommand(Layer, true));
            Assert.That(UtilityConcessions.WillRenew(Contract()), Is.True);
            Apply(new SetConcessionStanceCommand(Layer, ConcessionStance.Declines));
            Assert.That(UtilityConcessions.WillRenew(Contract()), Is.False, "a company is not made to stay");
            var renew = new SetConcessionRenewalCommand(Layer, true);
            Apply(renew);
            Assert.That(renew.Reason, Is.Not.Null);

            UtilityConcessionSystem.Step(Em, May);
            Assert.That(Contract().ConditionBp, Is.EqualTo(10_000 - UtilityConcessions.LeanWearBp));

            // Its player gone, it keeps the network up as it needs and leaves renewal to the town.
            GovernanceSession.EndGame();
            Govern(null);
            UtilityConcessionSystem.Step(Em, GameCalendar.ToMilliseconds(2027, 6, 1, 6));
            Assert.That(Contract().Upkeep, Is.EqualTo(ConcessionUpkeep.Standard));
            Assert.That(Contract().Stance, Is.EqualTo(ConcessionStance.Open));
            var nobody = new SetConcessionUpkeepCommand(Layer, ConcessionUpkeep.Lean);
            Apply(nobody);
            Assert.That(nobody.Reason, Is.Not.Null);
        }

        [Test]
        public void ItBidsBuildsAndRunsAFacilityOnItsOwnBooks()
        {
            Govern("manager");
            StartBudget();
            var p = new float3(300, 0, 300);
            int others = ConcessionContracts.Offers(Em, Tower, p).Count;
            Apply(new SetProjectBidCommand(Layer, 12, 3_000));
            List<ConcessionBid> offers = ConcessionContracts.Offers(Em, Tower, p);
            Assert.That(offers.Count, Is.EqualTo(others + 1));
            ConcessionBid own = offers.Single(b => b.Bidder == ConcessionBids.CompanyBidder);
            Assert.That((own.TermYears, own.MarginBp), Is.EqualTo((12, 3_000)));

            var build = new ConcedeFacilityCommand(Tower, p, 0f, own, editor: false);
            Apply(build);
            Assert.That(build.Reason, Is.Null);
            long cost = UtilityCatalog.Facility(Tower).CostCents;
            CompanyBook book = CompanyAccounts.Current.Of("water");
            Assert.That(book.Of(CompanyBooks.MonthOf(April))[CompanyMoney.Works], Is.EqualTo(cost), "out of its own cash");

            ulong id = PersistentIds.Of(Em, build.Placed);
            Assert.That(ConcessionContracts.TryGetProject(Em, id, out ConcessionContract c), Is.True);
            Assert.That(c.Outside, Is.False);
            long running = UtilityConcessionSystem.ProjectCostCents(Em, id);
            Assert.That(running, Is.GreaterThan(0));
            UtilityConcessionSystem.Step(Em, May);
            CompanyMonth may = book.Of(CompanyBooks.MonthOf(May));
            Assert.That(may[CompanyMoney.Contract], Is.EqualTo(c.FeeCents), "the town's fee");
            Assert.That(may[CompanyMoney.Upkeep], Is.EqualTo(running), "and what the tower costs to run");

            ConcessionContracts.PayCompany(Em, c, 1_000);
            Assert.That(book.Of(CompanyBooks.MonthOf(April))[CompanyMoney.Contract], Is.EqualTo(1_000), "a buy-back is paid to it");

            Apply(new SetProjectBidCommand(Layer, 0, 0));
            Assert.That(ConcessionContracts.Offers(Em, Tower, p).Count, Is.EqualTo(others), "withdrawn");
        }

        /// <summary>Issue #1792: the council decides on the bid it was shown, whatever the company offers by then.</summary>
        [Test]
        public void ItsBidStandsWhileTheCouncilDecides()
        {
            Govern("manager");
            StartBudget();
            var p = new float3(300, 0, 300);
            Apply(new SetProjectBidCommand(Layer, 12, 3_000));
            ConcessionBid own = ConcessionContracts.Offers(Em, Tower, p).Single(b => b.Bidder == ConcessionBids.CompanyBidder);
            Apply(new SetProjectBidCommand(Layer, 20, 4_000));

            var asked = new ConcedeFacilityCommand(Tower, p, 0f, own, editor: false);
            Apply(asked);
            Assert.That(asked.Reason, Is.Not.Null, "the old bid is no longer offered to who asks now");

            var approved = new ConcedeFacilityCommand(Tower, p, 0f, own, editor: false, approved: true);
            Apply(approved);
            Assert.That(approved.Placed, Is.Not.EqualTo(Entity.Null), approved.Reason);
            Assert.That(ConcessionContracts.TryGetProject(Em, PersistentIds.Of(Em, approved.Placed), out ConcessionContract c), Is.True);
            Assert.That(c.Outside, Is.False);
            Assert.That(c.FeeCents, Is.EqualTo(UtilityConcessions.SignProject(Layer, 1, approved.BuiltCents, own, UtilityRules.Current.Concessions, April).FeeCents), "on the terms approved");
        }

        [Test]
        public void AnApprovedBidItCannotPayForSaysSo()
        {
            Govern("manager");
            StartBudget();
            var p = new float3(300, 0, 300);
            Apply(new SetProjectBidCommand(Layer, 12, 3_000));
            ConcessionBid own = ConcessionContracts.Offers(Em, Tower, p).Single(b => b.Bidder == ConcessionBids.CompanyBidder);
            OrganisationDefinition org = CompanyBooks.OfLayer(Layer);
            CompanyAccounts.Current.Book(org.Id, org.CapitalCents, CompanyBooks.MonthOf(April), CompanyMoney.Staff, org.CapitalCents);

            var broke = new ConcedeFacilityCommand(Tower, p, 0f, own, editor: false, approved: true);
            Apply(broke);
            Assert.That(broke.Placed, Is.EqualTo(Entity.Null));
            Assert.That(broke.Reason, Does.Contain("no longer pay"));

            GovernanceSession.EndGame();
            Govern(null);
            var gone = new ConcedeFacilityCommand(Tower, p, 0f, own, editor: false, approved: true);
            Apply(gone);
            Assert.That(gone.Placed, Is.EqualTo(Entity.Null));
            Assert.That(gone.Reason, Does.Contain("no longer in business"));
        }

        [Test]
        public void ItBidsOnlyWhatItsCashPaysAndLosesToOthers()
        {
            Govern("manager", capital: 1_000);
            StartBudget();
            var p = new float3(300, 0, 300);
            Apply(new SetProjectBidCommand(Layer, 12, 3_000));
            List<ConcessionBid> offers = ConcessionContracts.Offers(Em, Tower, p);
            Assert.That(offers.Any(b => b.Bidder == ConcessionBids.CompanyBidder), Is.False);

            var build = new ConcedeFacilityCommand(Tower, p, 0f, offers[0], editor: false);
            Apply(build);
            Assert.That(build.Reason, Is.Null);
            ConcessionContracts.TryGetProject(Em, PersistentIds.Of(Em, build.Placed), out ConcessionContract c);
            Assert.That(c.Outside, Is.True, "another firm's");
            UtilityConcessionSystem.Step(Em, May);
            Assert.That(CompanyAccounts.Current.Of("water")?.Of(CompanyBooks.MonthOf(May)), Is.Null, "nothing of it on the company's books");
        }

        /// <summary>Issue #1786: a company that failed runs no network and bids for nothing for some years.</summary>
        [Test]
        public void AFailedCompanyTakesNoConcessionAndNoProject()
        {
            Govern("manager");
            StartBudget();
            Apply(new SetProjectBidCommand(Layer, 12, 3_000));
            int april = CompanyBooks.MonthOf(April);
            OrganisationDefinition org = CompanyBooks.OfLayer(Layer);
            CompanyAccounts.Current.Book(org.Id, org.CapitalCents, april, CompanyMoney.Staff, 3 * org.CapitalCents + 1);
            CompanyAccounts.Current.Settle(april, _ => CompanyCover.None);
            Assert.That(CompanyBooks.IsOut(org), Is.True);

            var concede = new SetUtilityOperatorCommand(Layer, UtilityOperator.Concession, editor: false);
            Apply(concede);
            Assert.That(concede.Reason, Is.EqualTo(CompanyBooks.OutRefusal(org)));
            Assert.That(ConcessionContracts.Offers(Em, Tower, new float3(300, 0, 300)).Any(b => b.Bidder == ConcessionBids.CompanyBidder), Is.False);

            int back = CompanyAccounts.Current.Of(org.Id).OutUntilMonth;
            CompanyAccounts.Current.Settle(back - 1, _ => CompanyCover.None);
            concede = new SetUtilityOperatorCommand(Layer, UtilityOperator.Concession, editor: false);
            Apply(concede);
            Assert.That(concede.Reason, Is.Null, "back in business");
            Assert.That(Contract().RentBp, Is.EqualTo(UtilityRules.Current.ConcessionRentFor(Layer) * 10_000 / 11_000), "for less rent");
        }

        [Test]
        public void WithNobodyPlayingEveryProjectIsTheCompanys()
        {
            Govern(null);
            StartBudget();
            var bid = new SetProjectBidCommand(Layer, 12, 3_000);
            Apply(bid);
            Assert.That(bid.Reason, Is.Not.Null);
            var p = new float3(300, 0, 300);
            var build = new ConcedeFacilityCommand(Tower, p, 0f, ConcessionContracts.Offers(Em, Tower, p)[0], editor: false);
            Apply(build);
            ulong id = PersistentIds.Of(Em, build.Placed);
            ConcessionContracts.TryGetProject(Em, id, out ConcessionContract c);
            Assert.That(c.Outside, Is.False);
            UtilityConcessionSystem.Step(Em, May);
            CompanyMonth may = CompanyAccounts.Current.Of("water").Of(CompanyBooks.MonthOf(May));
            Assert.That(may[CompanyMoney.Contract], Is.EqualTo(c.FeeCents));
            Assert.That(may[CompanyMoney.Upkeep], Is.EqualTo(UtilityConcessionSystem.ProjectCostCents(Em, id)));
        }

        [Test]
        public void UpkeepConditionAndStanceSurviveSaveAndLoad()
        {
            Govern("manager");
            Concede();
            ConcessionContract c = Contract();
            c.Upkeep = ConcessionUpkeep.Thorough;
            c.ConditionBp = 7_150;
            c.Stance = ConcessionStance.Asks;
            ConcessionContracts.Set(Em, c);

            var sections = SaveRegistry.Sections.Where(x => x.Id == "utilities.networks" || x.Id == "utilities.concessions").ToList();
            var warnings = new List<string>();
            var chunks = WorldSaver.Capture(Em, sections, warnings);
            var other = new World("Restored");
            try
            {
                WorldSaver.Restore(other.EntityManager, chunks, sections, warnings);
                Assert.That(ConcessionContracts.TryGet(other.EntityManager, Layer, out ConcessionContract back), Is.True);
                Assert.That((back.Upkeep, back.ConditionBp, back.Stance, back.Outside), Is.EqualTo((c.Upkeep, c.ConditionBp, c.Stance, false)));
            }
            finally
            {
                other.Dispose();
            }
        }
    }
}
