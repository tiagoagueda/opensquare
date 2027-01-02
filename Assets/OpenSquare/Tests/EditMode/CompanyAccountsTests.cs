using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Companies' own accounts (issue #1411): booking money and the cash it
    /// moves, the monthly settlement (the town covering its own company,
    /// nobody a private one), insolvency after three months overdrawn or past
    /// the debt limit, and the new start after it,
    /// what a leg and a fare book by the operator's terms, who covers whom
    /// from the governance, and saves. Plain C#; runs in Unity and with
    /// <c>dotnet test DotNet/OpenSquare.Pure.sln</c>.
    /// </summary>
    public class CompanyAccountsTests
    {
        const string Buses = "buses";
        const long Capital = 1_000_000;
        const int March = 56 * 12 + 2; // March 2026

        static CompanyAccounts Played(out CompanyBook book, long cash = Capital)
        {
            var a = new CompanyAccounts();
            book = a.Open(Buses, cash, March);
            return a;
        }

        static CompanyCover Nobody(string _) => CompanyCover.None;

        // ---- booking ------------------------------------------------------------

        [Test]
        public void MoneyIsBookedToItsMonthAndMovesTheCash()
        {
            CompanyAccounts a = Played(out CompanyBook b);
            Assert.That(b.CashCents, Is.EqualTo(Capital), "a company opens with its capital");
            a.Book(Buses, Capital, March, CompanyMoney.Contract, 50_000);
            a.Book(Buses, Capital, March, CompanyMoney.Staff, 30_000);
            a.Book(Buses, Capital, March, CompanyMoney.Energy, 10_000);
            a.Book(Buses, Capital, March + 1, CompanyMoney.Fleet, 5_000);
            a.Book(Buses, Capital, March, CompanyMoney.Energy, -99);
            a.Book(Buses, Capital, March, CompanyMoney.Energy, 0);

            Assert.That(b.CashCents, Is.EqualTo(Capital + 50_000 - 30_000 - 10_000 - 5_000));
            CompanyMonth m = b.Of(March);
            Assert.That(m.IncomeCents, Is.EqualTo(50_000));
            Assert.That(m.CostCents, Is.EqualTo(40_000));
            Assert.That(m.OperatingCents, Is.EqualTo(10_000));
            Assert.That(m[CompanyMoney.Energy], Is.EqualTo(10_000), "nothing negative or empty is booked");
            Assert.That(b.Of(March + 1)[CompanyMoney.Fleet], Is.EqualTo(5_000));
            Assert.That(b.Of(March + 2), Is.Null);
            Assert.That(b.Year(2026).CostCents, Is.EqualTo(45_000));
        }

        [Test]
        public void ACompanyIsOpenedOnItsFirstMoneyWithTheCapitalItWasGiven()
        {
            var a = new CompanyAccounts();
            Assert.That(a.IsEmpty, Is.True);
            a.Book("water", 500, March, CompanyMoney.Billing, 100);
            CompanyBook b = a.Of("water");
            Assert.That(b.CashCents, Is.EqualTo(600));
            Assert.That(b.CapitalCents, Is.EqualTo(500));
            Assert.That(b.SettledMonth, Is.EqualTo(March - 1), "its first month is the one it opened in");
            a.Book("water", 9_999, March, CompanyMoney.Billing, 100);
            Assert.That(a.Of("water").CapitalCents, Is.EqualTo(500), "opening again changes nothing");
        }

        [Test]
        public void BooksKeepThreeYears()
        {
            CompanyAccounts a = Played(out CompanyBook b);
            for (int k = 0; k < 40; k++) a.Book(Buses, Capital, March + k, CompanyMoney.Staff, 1);
            Assert.That(b.Months.Count, Is.EqualTo(CompanyAccounts.KeptMonths));
            Assert.That(b.Months[0].Month, Is.EqualTo(March + 4));
        }

        [Test]
        public void RidershipGivesPunctualityAndShare()
        {
            CompanyAccounts a = Played(out CompanyBook b);
            a.Ridership(Buses, Capital, March, 300, 300 * 400, 300 * 300, 1_200);
            a.Ridership(Buses, Capital, March, 100, 100 * 200, 100 * 300, 400);
            CompanyMonth m = b.Of(March);
            Assert.That(m.Boardings, Is.EqualTo(400));
            Assert.That(m.ShareBp, Is.EqualTo(2_500));
            Assert.That(m.PunctualityBp, Is.EqualTo(120_000L * 10_000 / 140_000), "scheduled wait over the wait riders had");
            a.Ridership(Buses, Capital, March + 1, 10, 10, 100, 10);
            Assert.That(b.Of(March + 1).PunctualityBp, Is.EqualTo(10_000), "never above all on time");
            Assert.That(new CompanyMonth().PunctualityBp, Is.EqualTo(-1));
            Assert.That(new CompanyMonth().ShareBp, Is.EqualTo(-1));
        }

        // ---- settlement and insolvency -----------------------------------------

        [Test]
        public void OwnersCoverTheOverdraftOfABookTheyCover()
        {
            CompanyAccounts a = Played(out CompanyBook b);
            a.Book(Buses, Capital, March, CompanyMoney.Staff, Capital + 2_000);
            List<CompanySettlement> events = a.Settle(March, _ => CompanyCover.Owners);
            Assert.That(events, Is.Empty);
            Assert.That(b.CashCents, Is.EqualTo(0));
            Assert.That(b.Of(March)[CompanyMoney.Capital], Is.EqualTo(2_000));
            Assert.That(b.Standing, Is.EqualTo(CompanyStanding.Sound));
            Assert.That(b.Of(March).OperatingCents, Is.EqualTo(-(Capital + 2_000)), "the capital put in is not part of the result");
        }

        [Test]
        public void TheTownCoversItsOwnCompanyAndTakesItsSurplus()
        {
            CompanyAccounts a = Played(out CompanyBook b);
            a.Book(Buses, Capital, March, CompanyMoney.Fares, 40_000);
            a.Book(Buses, Capital, March, CompanyMoney.Staff, 100_000);
            a.Settle(March, _ => CompanyCover.Town);
            Assert.That(b.CashCents, Is.EqualTo(Capital));
            Assert.That(b.Of(March)[CompanyMoney.Compensation], Is.EqualTo(60_000));
            Assert.That(b.Of(March).OperatingCents, Is.EqualTo(-60_000));

            a.Book(Buses, Capital, March + 1, CompanyMoney.Fares, 70_000);
            a.Book(Buses, Capital, March + 1, CompanyMoney.Staff, 20_000);
            a.Settle(March + 1, _ => CompanyCover.Town);
            Assert.That(b.CashCents, Is.EqualTo(Capital));
            Assert.That(b.Of(March + 1)[CompanyMoney.TownShare], Is.EqualTo(50_000));
            Assert.That(b.Of(March + 1).OperatingCents, Is.EqualTo(50_000));
        }

        [Test]
        public void APrivateCompanyThreeMonthsOverdrawnIsInsolventAtTheFourth()
        {
            CompanyAccounts a = Played(out CompanyBook b);
            a.Book(Buses, Capital, March, CompanyMoney.Vehicles, Capital + 5_000);
            CompanySettlement s = a.Settle(March, Nobody).Single();
            Assert.That(s.Event, Is.EqualTo(CompanyEvent.Overdrawn));
            Assert.That(s.CashCents, Is.EqualTo(-5_000));
            Assert.That(b.Standing, Is.EqualTo(CompanyStanding.Overdrawn));
            Assert.That(b.MonthsToInsolvency, Is.EqualTo(2));
            Assert.That(a.Settle(March, Nobody), Is.Empty, "a month is settled once");

            Assert.That(a.Settle(March + 1, Nobody).Single().Event, Is.EqualTo(CompanyEvent.StillOverdrawn));
            Assert.That(a.Settle(March + 2, Nobody).Single().Event, Is.EqualTo(CompanyEvent.StillOverdrawn));
            Assert.That(b.MonthsToInsolvency, Is.EqualTo(0));

            s = a.Settle(March + 3, Nobody).Single();
            Assert.That(s.Event, Is.EqualTo(CompanyEvent.Insolvent));
            Assert.That(s.OverdrawnMonths, Is.EqualTo(4));
            Assert.That(b.Insolvencies, Is.EqualTo(1));
            Assert.That(b.LastInsolventMonth, Is.EqualTo(March + 3));
            Assert.That(b.CashCents, Is.EqualTo(0), "its debts are written off, and nobody starts it again yet");
            Assert.That(b.IsOut, Is.True);
            Assert.That(b.Standing, Is.EqualTo(CompanyStanding.Sound));
            Assert.That(b.Of(March + 3)[CompanyMoney.Capital], Is.EqualTo(5_000));
        }

        /// <summary>Issue #1786: a company that failed is out for some years, and asks more once it is back.</summary>
        [Test]
        public void AFailedCompanyStaysOutForYearsAndComesBackDearer()
        {
            CompanyAccounts a = Played(out CompanyBook b);
            Assert.That((b.IsOut, b.PriceBp), Is.EqualTo((false, 10_000)));
            a.Book(Buses, Capital, March, CompanyMoney.Vehicles, 2 * Capital + 1);
            Assert.That(a.Settle(March, Nobody).Single().Event, Is.EqualTo(CompanyEvent.Insolvent));
            int back = March + 1 + CompanyAccounts.YearsOut * 12;
            Assert.That(b.OutUntilMonth, Is.EqualTo(back));

            CompanyAccounts read = RoundTrip(a);
            foreach (CompanyAccounts x in new[] { a, read })
            {
                for (int m = March + 1; m < back - 1; m++) Assert.That(x.Settle(m, Nobody), Is.Empty);
                Assert.That((x.Of(Buses).IsOut, x.Of(Buses).CashCents), Is.EqualTo((true, 0L)));
                Assert.That(x.Settle(back - 1, Nobody).Single().Event, Is.EqualTo(CompanyEvent.Returned));
                Assert.That((x.Of(Buses).IsOut, x.Of(Buses).CashCents), Is.EqualTo((false, Capital)));
                Assert.That(x.PriceBp(Buses), Is.EqualTo(10_000 + CompanyAccounts.PremiumBp));
            }

            for (int n = 1; n <= 8; n++)
            {
                int m = back + n * 100;
                a.Book(Buses, Capital, m, CompanyMoney.Vehicles, 2 * Capital + 1);
                a.Settle(m, Nobody);
                a.Settle(m + 40, Nobody);
            }

            Assert.That(b.PriceBp, Is.EqualTo(10_000 + CompanyAccounts.MostPremiumBp), "no dearer than that");
        }

        [Test]
        public void AnOverdraftPastTheDebtLimitIsInsolventAtOnce()
        {
            CompanyAccounts a = Played(out CompanyBook b);
            a.Book(Buses, Capital, March, CompanyMoney.Staff, Capital + 10_000);
            CompanySettlement s = a.Settle(March, Nobody, _ => 10_000).Single();
            Assert.That(s.Event, Is.EqualTo(CompanyEvent.Overdrawn), "owing just its limit is not past it");
            Assert.That(s.DebtLimitCents, Is.EqualTo(10_000));
            Assert.That(s.PastDebtLimit, Is.False);

            a.Book(Buses, Capital, March + 1, CompanyMoney.Staff, 1);
            s = a.Settle(March + 1, Nobody, _ => 10_000).Single();
            Assert.That(s.Event, Is.EqualTo(CompanyEvent.Insolvent), "a month's grace left, but too deep");
            Assert.That(s.PastDebtLimit, Is.True);
            Assert.That(s.OverdrawnMonths, Is.EqualTo(2));
            Assert.That(b.CashCents, Is.EqualTo(0));
            Assert.That(b.Insolvencies, Is.EqualTo(1));

            // With no limit given, its capital is the limit: overdrawn deeper than that in its first month ends it.
            CompanyAccounts c = Played(out CompanyBook _);
            c.Book(Buses, Capital, March, CompanyMoney.Vehicles, 2 * Capital + 1);
            s = c.Settle(March, Nobody).Single();
            Assert.That(s.Event, Is.EqualTo(CompanyEvent.Insolvent));
            Assert.That(s.PastDebtLimit, Is.True);
            Assert.That(s.DebtLimitCents, Is.EqualTo(Capital));
        }

        [Test]
        public void BackInCreditItRecovers()
        {
            CompanyAccounts a = Played(out CompanyBook b);
            a.Book(Buses, Capital, March, CompanyMoney.Staff, Capital + 1);
            a.Settle(March, Nobody);
            a.Book(Buses, Capital, March + 1, CompanyMoney.Contract, 10);
            Assert.That(a.Settle(March + 1, Nobody).Single().Event, Is.EqualTo(CompanyEvent.Recovered));
            Assert.That(b.OverdrawnMonths, Is.EqualTo(0));
            Assert.That(b.Standing, Is.EqualTo(CompanyStanding.Sound));
        }

        [Test]
        public void SettlingSeveralMonthsLateSettlesOnce()
        {
            CompanyAccounts a = Played(out CompanyBook b);
            a.Book(Buses, Capital, March, CompanyMoney.Staff, Capital + 1);
            Assert.That(a.Settle(March + 5, Nobody).Single().Event, Is.EqualTo(CompanyEvent.Overdrawn), "a clock that jumped counts one month");
            Assert.That(b.SettledMonth, Is.EqualTo(March + 5));
        }

        [Test]
        public void APrivateCompanySpendsOnlyTheCashItHas()
        {
            CompanyAccounts a = Played(out CompanyBook _, 1_000);
            Assert.That(a.CanAfford(Buses, 1_000, CompanyCover.None, 1_000), Is.True);
            Assert.That(a.CanAfford(Buses, 1_000, CompanyCover.None, 1_001), Is.False);
            Assert.That(a.CanAfford(Buses, 1_000, CompanyCover.Owners, 1_000_000), Is.True, "owners who cover it pay");
            Assert.That(a.CanAfford(Buses, 1_000, CompanyCover.Town, 1_000_000), Is.True, "the town pays its own company's");
            Assert.That(a.CanAfford("new", 500, CompanyCover.None, 500), Is.True, "a company without books has its capital");
        }

        // ---- routes --------------------------------------------------------------

        static readonly TransitVehicleType Bus = new TransitVehicleType { Id = "bus", Mode = TransitMode.Bus, MaintenanceCentsPerKm = 100, CostPerHourCents = 3_000 };
        static readonly TransitVehicleType Train = new TransitVehicleType { Id = "train", Mode = TransitMode.CommuterRail, MaintenanceCentsPerKm = 500, CostPerHourCents = 6_000 };

        static OrganisationDefinition Org(OrganisationKind kind = OrganisationKind.Company) =>
            new OrganisationDefinition { Id = Buses, Kind = kind, CapitalCents = Capital, Owns = new[] { "transit_operator:concession" } };

        [Test]
        public void ALegBooksCrewsEnergyTheContractAndTrackAccess()
        {
            var a = new CompanyAccounts();
            var gross = new TransitOperator { Id = "concession", Kind = OperatorKind.Concession, PricePerKmCents = 320 };
            CompanyRoutes.BookLeg(a, Org(), March, gross, Bus, 10, 0.5, 300);
            CompanyMonth m = a.Of(Buses).Of(March);
            Assert.That(m[CompanyMoney.Staff], Is.EqualTo(1_500));
            Assert.That(m[CompanyMoney.Energy], Is.EqualTo(1_000));
            Assert.That(m[CompanyMoney.Contract], Is.EqualTo(3_200));
            Assert.That(m[CompanyMoney.TrackAccess], Is.EqualTo(0), "buses pay no track access");

            CompanyRoutes.BookLeg(a, Org(), March, gross, Train, 10, 0.25, 300);
            Assert.That(m[CompanyMoney.TrackAccess], Is.EqualTo(3_000), "main-line trains do");

            var own = new TransitOperator { Id = "municipal", Kind = OperatorKind.Municipal };
            var b = new CompanyAccounts();
            CompanyRoutes.BookLeg(b, Org(OrganisationKind.PublicCompany), March, own, Train, 10, 0.25, 300);
            Assert.That(b.Of(Buses).Of(March)[CompanyMoney.TrackAccess], Is.EqualTo(3_000), "the town's own company pays it too, and the town covers it");
            Assert.That(b.Of(Buses).Of(March)[CompanyMoney.Contract], Is.EqualTo(0));
        }

        // ---- track access in companies' tunnels (issue #1414) ----------------------

        // Who owns which operator: "shuttle" and its sister "freight" are one company's, "rival" another's; the national operator and "loose" have none.
        static string CompanyOf(string op) => op == "shuttle" || op == "freight" ? "tunnel" : op == "rival" ? "rival-co" : null;

        static SortedDictionary<string, double> HalfInTheTunnel() =>
            TrackAccess.Shares(new[] { ("shuttle", 300.0), ((string)null, 500.0), ("shuttle", 200.0), (null, 0.0) });

        [Test]
        public void TheShareOfAWayInEachTunnelIsByLength()
        {
            Assert.That(HalfInTheTunnel()["shuttle"], Is.EqualTo(0.5).Within(1e-9));
            Assert.That(TrackAccess.Shares(new[] { ((string)null, 500.0) }), Is.Empty);
            Assert.That(TrackAccess.Shares(new (string, double)[0]), Is.Empty);
            Assert.That(TrackAccess.Shares(new[] { ("shuttle", 10.0) })["shuttle"], Is.EqualTo(1.0));
        }

        [Test]
        public void TrackAccessInATunnelIsDueToItsOwnerAndTheRestGoesWhereItWent()
        {
            foreach (string payer in new[] { "rival", TransitOperator.MunicipalId, TransitOperator.NationalId, "loose" })
            {
                // 30 km, 10 of them beyond the map, where there is no tunnel.
                TrackAccess a = TrackAccess.Of(30, 20, HalfInTheTunnel(), payer, 300, CompanyOf);
                Assert.That(a.Due, Is.EqualTo(new[] { ("shuttle", 3_000L) }), payer);
                Assert.That(a.DueCents, Is.EqualTo(3_000), payer);
                Assert.That(a.OpenKm, Is.EqualTo(20).Within(1e-9), payer);
            }

            TrackAccess none = TrackAccess.Of(30, 20, null, "rival", 300, CompanyOf);
            Assert.That(none.Due, Is.Empty);
            Assert.That(none.OpenKm, Is.EqualTo(30));
        }

        [Test]
        public void ACompanyPaysNothingInItsOwnTunnel()
        {
            foreach (string payer in new[] { "shuttle", "freight" })
            {
                TrackAccess a = TrackAccess.Of(20, 20, HalfInTheTunnel(), payer, 300, CompanyOf);
                Assert.That(a.Due, Is.Empty, payer);
                Assert.That(a.OpenKm, Is.EqualTo(10).Within(1e-9), $"{payer}: it still pays on the way to it");
            }
        }

        [Test]
        public void ATunnelWhoseOwnerKeepsNoBooksIsChargedAsAnyMainLine()
        {
            TrackAccess a = TrackAccess.Of(20, 20, HalfInTheTunnel(), "rival", 300, op => op == "rival" ? "rival-co" : null);
            Assert.That(a.Due, Is.Empty);
            Assert.That(a.OpenKm, Is.EqualTo(20));
        }

        [Test]
        public void ThePayersBooksAndTheOwnersShowTheSameCents()
        {
            var books = new CompanyAccounts();
            var rival = new TransitOperator { Id = "rival", Kind = OperatorKind.Commercial };
            long received = 0;
            for (int i = 1; i <= 50; i++)
            {
                double km = i * 0.777;
                TrackAccess a = TrackAccess.Of(km, km, TrackAccess.Shares(new[] { ("shuttle", 1.0) }), "rival", 300, CompanyOf);
                CompanyRoutes.BookLeg(books, Org(), March, rival, Train, km, 0, 300, a);
                foreach ((string _, long cents) in a.Due)
                {
                    books.Book("tunnel", Capital, March, CompanyMoney.TunnelAccess, cents);
                    received += cents;
                }
            }

            CompanyMonth owner = books.Of("tunnel").Of(March);
            Assert.That(received, Is.GreaterThan(0));
            Assert.That(books.Of(Buses).Of(March)[CompanyMoney.TrackAccess], Is.EqualTo(received));
            Assert.That(owner[CompanyMoney.TunnelAccess], Is.EqualTo(received));
            Assert.That(owner.IncomeCents, Is.EqualTo(received), "it comes in");
            Assert.That(owner.CostCents, Is.Zero);
            Assert.That(owner.OperatingCents, Is.EqualTo(received));
            Assert.That(books.Of("tunnel").CashCents, Is.EqualTo(Capital + received));
            Assert.That(RoundTrip(books).Of("tunnel").Of(March)[CompanyMoney.TunnelAccess], Is.EqualTo(received), "and survives a save");
        }

        [Test]
        public void FaresAreTheCompanysOnANetCostConcessionAndShownForTheTownsOwn()
        {
            var gross = new TransitOperator { Kind = OperatorKind.Concession, Contract = ConcessionContract.GrossCost };
            var net = new TransitOperator { Kind = OperatorKind.Concession, Contract = ConcessionContract.NetCost };
            var own = new TransitOperator { Kind = OperatorKind.Municipal };
            var commercial = new TransitOperator { Kind = OperatorKind.Commercial }; // on its own account (#1414)
            foreach ((TransitOperator op, long kept) in new[] { (gross, 0L), (net, 250L), (own, 250L), (commercial, 250L) })
            {
                var a = new CompanyAccounts();
                CompanyRoutes.BookFare(a, Org(), March, op, 250);
                Assert.That(a.Of(Buses)?.Of(March)?[CompanyMoney.Fares] ?? 0, Is.EqualTo(kept), op.Kind + " " + op.Contract);
            }
        }

        [Test]
        public void OperatorsAndLayersFindTheirCompanyButTheNationalOperatorIsTheStates()
        {
            GovernanceDefinition d = Town();
            Assert.That(CompanyRoutes.OfOperator(d, "concession")?.Id, Is.EqualTo(Buses));
            Assert.That(CompanyRoutes.OfOperator(d, "municipal"), Is.Null, "nobody owns it in this file");
            Assert.That(CompanyRoutes.OfOperator(d, TransitOperator.NationalId), Is.Null);
            Assert.That(CompanyRoutes.OfOperator(null, "concession"), Is.Null);
            Assert.That(CompanyRoutes.OfUtilityLayer(d, "water_distribution")?.Id, Is.EqualTo("water"));
        }

        [Test]
        public void NobodyCoversAPrivateCompanyPlayedOrNot()
        {
            var s = new GovernanceState(Town(), VacancyPolicy.AppointerActs);
            s.SyncElection(0, true);
            OrganisationDefinition buses = s.Definition.Organisation(Buses);
            Assert.That(CompanyRoutes.CoverOf(s, buses), Is.EqualTo(CompanyCover.None), "nobody plays it");
            s.TakeOffice(1, "ceo");
            Assert.That(CompanyRoutes.CoverOf(s, buses), Is.EqualTo(CompanyCover.None));
            Assert.That(s.Drop(1), Is.True);
            Assert.That(CompanyRoutes.CoverOf(s, buses), Is.EqualTo(CompanyCover.None), "its player is away");
            Assert.That(CompanyRoutes.CoverOf(s, Org(OrganisationKind.PublicCompany)), Is.EqualTo(CompanyCover.Town));
        }

        [Test]
        public void TheGovernanceFileGivesTheCapitalAndTheDebtLimit()
        {
            GovernanceDefinition d = Town();
            Assert.That(d.Organisation(Buses).CapitalCents, Is.EqualTo(300_000_000L));
            Assert.That(d.Organisation(Buses).DebtLimitCents, Is.EqualTo(50_000_000L));
            Assert.That(d.Organisation("water").CapitalCents, Is.EqualTo(OrganisationDefinition.DefaultCapitalCents));
            Assert.That(d.Organisation("water").DebtLimitCents, Is.EqualTo(OrganisationDefinition.DefaultCapitalCents), "its capital when unnamed");
            Assert.That(Org().DebtLimitCents, Is.EqualTo(Capital), "made in code: its capital");
        }

        static IReadOnlyDictionary<string, object> Map(params (string key, object value)[] entries) => entries.ToDictionary(e => e.key, e => e.value);

        static IReadOnlyList<object> List(params object[] items) => items;

        static GovernanceDefinition Town() => GovernanceReader.Read(new DataTable(Map(
            ("id", "town"),
            ("levels", List(Map(("id", "nation"), ("kind", "state")), Map(("id", "town"), ("kind", "municipality"), ("parent", "nation")))),
            ("bodies", List(Map(("id", "council"), ("level", "town")))),
            ("offices", List(
                Map(("id", "mayor"), ("level", "town"), ("head", true), ("playable", true), ("body", "council"), ("elected_by", "council"), ("permissions", List("politics.*", "team.*"))),
                Map(("id", "transport"), ("level", "town"), ("appointed_by", "mayor"), ("playable", true), ("permissions", List("transport.*"))))),
            ("organisations", List(
                Map(("id", Buses), ("capital", 3_000_000.0), ("debt_limit", 500_000.0), ("owns", List("transit_operator:concession")),
                    ("offices", List(Map(("id", "ceo"), ("playable", true), ("permissions", List("transport.lines")))))),
                Map(("id", "water"), ("owns", List("utility_concession:*")),
                    ("offices", List(Map(("id", "water_ceo"), ("playable", true), ("permissions", List("utilities.build")))))))))
            , "test"), "test");

        // ---- saves ---------------------------------------------------------------

        [Test]
        public void TheBooksSurviveASave()
        {
            CompanyAccounts a = Played(out CompanyBook _);
            a.Book(Buses, Capital, March, CompanyMoney.Staff, Capital + 7);
            a.Ridership(Buses, Capital, March, 5, 50, 40, 20);
            a.Settle(March, Nobody);
            a.Book("water", 9, March + 1, CompanyMoney.Billing, 123);

            CompanyAccounts back = RoundTrip(a);
            Assert.That(back.Books.Select(b => b.Organisation), Is.EqualTo(new[] { Buses, "water" }));
            CompanyBook b2 = back.Of(Buses);
            Assert.That(b2.CashCents, Is.EqualTo(-7));
            Assert.That(b2.CapitalCents, Is.EqualTo(Capital));
            Assert.That(b2.Standing, Is.EqualTo(CompanyStanding.Overdrawn));
            Assert.That(b2.OverdrawnMonths, Is.EqualTo(1));
            Assert.That(b2.SettledMonth, Is.EqualTo(March));
            Assert.That(b2.Of(March)[CompanyMoney.Staff], Is.EqualTo(Capital + 7));
            Assert.That(b2.Of(March).Boardings, Is.EqualTo(5));
            Assert.That(b2.Of(March).TownBoardings, Is.EqualTo(20));
            Assert.That(back.Of("water").Of(March + 1)[CompanyMoney.Billing], Is.EqualTo(123));
            Assert.That(Bytes(back), Is.EqualTo(Bytes(a)), "the same books save to the same bytes");
        }

        [Test]
        public void ABadSaveIsRefused()
        {
            byte[] good = Bytes(Played(out CompanyBook _));
            byte[] newer = (byte[])good.Clone();
            newer[0] = CompanyAccounts.Layout + 1;
            Assert.Throws<InvalidDataException>(() => CompanyAccounts.Read(new BinaryReader(new MemoryStream(newer))));

            var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms))
            {
                w.Write((byte)1);
                w.Write(-1);
            }

            Assert.Throws<InvalidDataException>(() => CompanyAccounts.Read(new BinaryReader(new MemoryStream(ms.ToArray()))));
        }

        static byte[] Bytes(CompanyAccounts a)
        {
            var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms)) a.Write(w);
            return ms.ToArray();
        }

        static CompanyAccounts RoundTrip(CompanyAccounts a) => CompanyAccounts.Read(new BinaryReader(new MemoryStream(Bytes(a))));
    }
}
