using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Companies' own accounts on a real ECS world (issue #1411): a private
    /// company, played or not, buys vehicles only out of its cash, what its
    /// fleet does is booked to its books, its month is settled each month, and
    /// once insolvent (after its grace, or past its debt limit) its lines and
    /// vehicles go to the town's own company.
    /// </summary>
    public class CompanyAccountsWorldTests
    {
        World m_World;
        TransportSystem m_Transport;
        EntityManager Em => m_World.EntityManager;
        static readonly long Start = GameCalendar.ToMilliseconds(2027, 4, 14, 12);

        static IReadOnlyDictionary<string, object> Map(params (string key, object value)[] entries) => entries.ToDictionary(e => e.key, e => e.value);

        static IReadOnlyList<object> List(params object[] items) => items;

        static GovernanceDefinition Town(double capital, double debtLimit) => GovernanceReader.Read(new DataTable(Map(
            ("id", "town"),
            ("levels", List(Map(("id", "nation"), ("kind", "state")), Map(("id", "town"), ("kind", "municipality"), ("parent", "nation")))),
            ("bodies", List(Map(("id", "council"), ("level", "town")))),
            ("offices", List(
                Map(("id", "mayor"), ("level", "town"), ("head", true), ("playable", true), ("body", "council"), ("elected_by", "council"), ("permissions", List("politics.*", "team.*"))),
                Map(("id", "transport"), ("level", "town"), ("appointed_by", "mayor"), ("playable", true), ("permissions", List("transport.*"))))),
            ("organisations", List(
                Map(("id", "buses"), ("name", "Bus Co"), ("capital", capital), ("debt_limit", debtLimit >= 0 ? debtLimit : capital), ("owns", List("transit_operator:concession")),
                    ("offices", List(Map(("id", "ceo"), ("playable", true), ("permissions", List("transport.lines"))))))))), "test"), "test");

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Company accounts test world");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, Start));
            m_Transport = m_World.CreateSystemManaged<TransportSystem>();
            CompanyAccounts.Reset();
            TransitRules.Current = null;
        }

        [TearDown]
        public void TearDown()
        {
            GovernanceSession.EndGame();
            CompanyAccounts.Reset();
            TransitRules.Current = null;
            m_World.Dispose();
        }

        GovernanceState Govern(double capital, bool played, double debtLimit = -1)
        {
            GovernanceState s = GovernanceSession.Start(Town(capital, debtLimit), VacancyPolicy.AppointerActs, Start);
            s.SyncElection(0, true);
            if (played) s.TakeOffice(1, "ceo");
            return s;
        }

        [Test]
        public void APrivateCompanyBuysOnlyWhatItsCashPaysAndBooksIt()
        {
            Govern(1_000, played: true);
            TransitVehicleType bus = TransitVehicleCatalog.Type("bus.city");
            Assert.That(bus, Is.Not.Null);
            var buy = new BuyTransitVehiclesCommand("bus.city", 1, "concession");
            buy.Apply(Em, 0);
            Assert.That(buy.Reason, Is.EqualTo("The company cannot afford it."));
            Assert.That(m_Transport.Fleet.Vehicles.Count(), Is.EqualTo(0));

            GovernanceSession.EndGame();
            Govern(1_000, played: false);
            buy = new BuyTransitVehiclesCommand("bus.city", 1, "concession");
            buy.Apply(Em, 0);
            Assert.That(buy.Reason, Is.EqualTo("The company cannot afford it."), "nobody playing it, its owners pay no more");

            GovernanceSession.EndGame();
            CompanyAccounts.Reset();
            Govern(10_000_000, played: false);
            buy = new BuyTransitVehiclesCommand("bus.city", 1, "concession");
            buy.Apply(Em, 0);
            Assert.That(buy.Reason, Is.Null);
            CompanyBook book = CompanyAccounts.Current.Of("buses");
            Assert.That(book.Of(CompanyBooks.MonthOf(Start))[CompanyMoney.Vehicles], Is.EqualTo(bus.PurchaseCents));
            Assert.That(book.CashCents, Is.EqualTo(1_000_000_000L - bus.PurchaseCents));
        }

        [Test]
        public void ThePlayedCompanyOverdrawnFourMonthsEndsInsolventAndTheTownTakesItsLinesAndVehicles()
        {
            Govern(0, played: true, debtLimit: 10_000_000); // deep enough for its fleet's months
            Entity line = Em.CreateEntity(typeof(BusLine));
            Em.SetComponentData(line, new BusLine { Number = 4, Buses = 1, Operator = new FixedString32Bytes("concession") });
            long day = GameCalendar.DayNumber(Start);
            FleetVehicle v = m_Transport.Fleet.Buy(TransitVehicleCatalog.Type("bus.city"), "concession", day);

            int april = CompanyBooks.MonthOf(Start);
            CompanyAccounts.Current.Book("buses", 0, april, CompanyMoney.Staff, 1);
            var none = new List<FleetEvent>();
            for (int m = 1; m <= 3; m++)
            {
                m_Transport.KeepCompanies(day, GameCalendar.ToMilliseconds(2027, 4 + m, 1, 1), none);
                Assert.That(CompanyAccounts.Current.Of("buses").Standing, Is.EqualTo(CompanyStanding.Overdrawn));
                Assert.That(CompanyAccounts.Current.Of("buses").Of(april + m - 1)[CompanyMoney.Fleet], Is.GreaterThan(0), "its fleet's month is booked");
            }

            Assert.That(Em.GetComponentData<BusLine>(line).OperatorId, Is.EqualTo("concession"));
            m_Transport.KeepCompanies(day, GameCalendar.ToMilliseconds(2027, 8, 1, 1), none);
            CompanyBook b = CompanyAccounts.Current.Of("buses");
            Assert.That(b.Insolvencies, Is.EqualTo(1));
            Assert.That(b.CashCents, Is.EqualTo(0), "nobody starts it again yet");
            Assert.That(Em.GetComponentData<BusLine>(line).OperatorId, Is.EqualTo(TransitOperator.MunicipalId), "the town's company runs its line");
            Assert.That(v.OperatorId, Is.EqualTo(TransitOperator.MunicipalId), "and its vehicles");

            // Out of business for some years (issue #1786): no line and no order for it.
            var hand = new SetBusLineServiceCommand(4, operatorId: "concession");
            hand.Apply(Em, 0);
            Assert.That(hand.Reason, Is.Not.Null);
            Assert.That(Em.GetComponentData<BusLine>(line).OperatorId, Is.EqualTo(TransitOperator.MunicipalId));
            var buy = new BuyTransitVehiclesCommand("bus.city", 1, "concession");
            buy.Apply(Em, 0);
            Assert.That(buy.Reason, Is.EqualTo(CompanyBooks.OutRefusal(CompanyBooks.OfOperator("concession"))));
            Assert.That(CompanyBooks.PriceBp("concession"), Is.EqualTo(11_000));
        }

        [Test]
        public void ACompanyNobodyPlaysGoesInsolventTooAfterItsGrace()
        {
            Govern(0, played: false, debtLimit: 10_000_000);
            Entity line = Em.CreateEntity(typeof(BusLine));
            Em.SetComponentData(line, new BusLine { Number = 4, Buses = 1, Operator = new FixedString32Bytes("concession") });
            int april = CompanyBooks.MonthOf(Start);
            CompanyAccounts.Current.Book("buses", 0, april, CompanyMoney.Staff, 500);
            long day = GameCalendar.DayNumber(Start);
            for (int m = 1; m <= 3; m++)
            {
                m_Transport.KeepCompanies(day, GameCalendar.ToMilliseconds(2027, 4 + m, 1, 1), new List<FleetEvent>());
                Assert.That(CompanyAccounts.Current.Of("buses").Standing, Is.EqualTo(CompanyStanding.Overdrawn), "its owners cover nothing");
            }

            Assert.That(Em.GetComponentData<BusLine>(line).OperatorId, Is.EqualTo("concession"));
            m_Transport.KeepCompanies(day, GameCalendar.ToMilliseconds(2027, 8, 1, 1), new List<FleetEvent>());
            Assert.That(CompanyAccounts.Current.Of("buses").Insolvencies, Is.EqualTo(1));
            Assert.That(Em.GetComponentData<BusLine>(line).OperatorId, Is.EqualTo(TransitOperator.MunicipalId));
        }

        [Test]
        public void OverdrawnPastItsDebtLimitItIsInsolventAtTheMonthsEnd()
        {
            Govern(0, played: false); // no debt_limit: its capital, nothing
            Entity line = Em.CreateEntity(typeof(BusLine));
            Em.SetComponentData(line, new BusLine { Number = 4, Buses = 1, Operator = new FixedString32Bytes("concession") });
            int april = CompanyBooks.MonthOf(Start);
            CompanyAccounts.Current.Book("buses", 0, april, CompanyMoney.Staff, 500);
            m_Transport.KeepCompanies(GameCalendar.DayNumber(Start), GameCalendar.ToMilliseconds(2027, 5, 1, 1), new List<FleetEvent>());
            CompanyBook b = CompanyAccounts.Current.Of("buses");
            Assert.That(b.Insolvencies, Is.EqualTo(1), "no grace past the limit");
            Assert.That(b.LastInsolventMonth, Is.EqualTo(april));
            Assert.That(Em.GetComponentData<BusLine>(line).OperatorId, Is.EqualTo(TransitOperator.MunicipalId));
        }

        [Test]
        public void RepairsAreBookedToTheVehiclesCompany()
        {
            Govern(1_000, played: false);
            long day = GameCalendar.DayNumber(Start);
            var events = new List<FleetEvent> { new FleetEvent { Kind = FleetEventKind.BrokeDown, Cents = 4_200, OperatorId = "concession", Line = 4 } };
            m_Transport.KeepCompanies(day, Start, events);
            Assert.That(CompanyAccounts.Current.Of("buses").Of(CompanyBooks.MonthOf(Start))[CompanyMoney.Repairs], Is.EqualTo(4_200));
        }
    }
}
