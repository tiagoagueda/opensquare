using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Advisors;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A company's advisors (issue #1411): its chief executive hears of losses
    /// and of being overdrawn, of riders waiting longer than the timetable says
    /// and of a falling share of the town's riders; nobody else hears them.
    /// Plain C#; runs in Unity and with <c>dotnet test DotNet/OpenSquare.Pure.sln</c>.
    /// </summary>
    public class CompanyAdvisorTests
    {
        const int Mayor = 0, Ceo = 1;
        const int March = 56 * 12 + 2;

        static IReadOnlyDictionary<string, object> Map(params (string key, object value)[] entries) => entries.ToDictionary(e => e.key, e => e.value);

        static IReadOnlyList<object> List(params object[] items) => items;

        static GovernanceState Played(bool publicCompany = false, double debtLimit = 0)
        {
            GovernanceDefinition d = GovernanceReader.Read(new DataTable(Map(
                ("id", "town"),
                ("levels", List(Map(("id", "nation"), ("kind", "state")), Map(("id", "town"), ("kind", "municipality"), ("parent", "nation")))),
                ("bodies", List(Map(("id", "council"), ("level", "town")))),
                ("offices", List(
                    Map(("id", "mayor"), ("level", "town"), ("head", true), ("playable", true), ("body", "council"), ("elected_by", "council"), ("permissions", List("politics.*", "team.*", "finance.*"))),
                    Map(("id", "transport"), ("level", "town"), ("appointed_by", "mayor"), ("playable", true), ("permissions", List("transport.*"))))),
                ("organisations", List(
                    Map(("id", "buses"), ("name", "Bus Co"), ("kind", publicCompany ? "public_company" : "company"), ("owns", List("transit_operator:concession")),
                        ("debt_limit", debtLimit > 0 ? debtLimit : 2_000_000.0),
                        ("offices", List(Map(("id", "ceo"), ("playable", true), ("permissions", List("transport.lines"))))))))), "test"), "test");
            var s = new GovernanceState(d, VacancyPolicy.Ai);
            s.SyncElection(Mayor, true);
            s.TakeOffice(Ceo, "ceo");
            return s;
        }

        static AdvisorReadings Read(CompanyAccounts a, GovernanceState s, int player)
        {
            var r = new AdvisorReadings();
            AdvisorGather.Company(r, a, s, player);
            return r;
        }

        [Test]
        public void OnlyTheChiefExecutiveGetsTheCompanysReadings()
        {
            GovernanceState s = Played();
            var a = new CompanyAccounts();
            a.Book("buses", 1_000, March, CompanyMoney.Staff, 400);
            a.Settle(March, _ => CompanyCover.None);

            AdvisorReadings mayor = Read(a, s, Mayor);
            Assert.That(mayor.CompanyName, Is.Null, "the mayor plays no company");
            Assert.That(new CompanyProfitCheck().Evaluate(mayor, out _), Is.False);

            AdvisorReadings ceo = Read(a, s, Ceo);
            Assert.That(ceo.CompanyName, Is.EqualTo("Bus Co"));
            Assert.That(ceo.CompanyHasMonth, Is.True);
            Assert.That(ceo.CompanyLastMonthCents, Is.EqualTo(-400));
            Assert.That(ceo.CompanyCashCents, Is.EqualTo(600));
            Assert.That(new CompanyProfitCheck().Evaluate(ceo, out Advice loss), Is.True);
            Assert.That(loss.Severity, Is.EqualTo(1));
        }

        [Test]
        public void OverdrawnItIsWarnedMoreSharplyEachMonth()
        {
            GovernanceState s = Played();
            var a = new CompanyAccounts();
            a.Book("buses", 0, March, CompanyMoney.Staff, 400);
            var check = new CompanyProfitCheck();
            a.Settle(March, _ => CompanyCover.None, _ => 1_000_000);
            Assert.That(check.Evaluate(Read(a, s, Ceo), out Advice first), Is.True);
            Assert.That(first.Severity, Is.EqualTo(2));
            a.Settle(March + 1, _ => CompanyCover.None, _ => 1_000_000);
            a.Settle(March + 2, _ => CompanyCover.None, _ => 1_000_000);
            Assert.That(check.Evaluate(Read(a, s, Ceo), out Advice last), Is.True);
            Assert.That(last.Severity, Is.EqualTo(3), "the last month before insolvency");
            Assert.That(last.Importance, Is.EqualTo(Importance.Critical));
        }

        [Test]
        public void NearItsDebtLimitItIsWarnedAtOnce()
        {
            GovernanceState s = Played(debtLimit: 10.0); // 1 000 cents
            var a = new CompanyAccounts();
            a.Book("buses", 1_000, March, CompanyMoney.Staff, 1_800);
            CompanySettlement settled = a.Settle(March, _ => CompanyCover.None, _ => 1_000).Single();
            Assert.That(settled.Event, Is.EqualTo(CompanyEvent.Overdrawn), "owing 800 of the 1 000 it may");
            AdvisorReadings r = Read(a, s, Ceo);
            Assert.That(r.CompanyDebtLimitCents, Is.EqualTo(1_000));
            Assert.That(new CompanyProfitCheck().Evaluate(r, out Advice advice), Is.True);
            Assert.That(advice.Severity, Is.EqualTo(3), "three months' grace left, but near the limit");
            Assert.That(advice.Importance, Is.EqualTo(Importance.Critical));

            // A month's books deep in debt before it is settled: warned already.
            var b = new CompanyAccounts();
            b.Book("buses", 1_000, March, CompanyMoney.Staff, 100);
            b.Settle(March, _ => CompanyCover.None, _ => 1_000);
            b.Book("buses", 1_000, March + 1, CompanyMoney.Staff, 1_700);
            r = Read(b, s, Ceo);
            Assert.That(r.CompanyOverdrawnMonths, Is.EqualTo(0));
            Assert.That(new CompanyProfitCheck().Evaluate(r, out advice), Is.True);
            Assert.That(advice.Severity, Is.EqualTo(3));
        }

        [Test]
        public void TheTownsOwnCompanyIsToldWhatTheTownCovered()
        {
            GovernanceState s = Played(publicCompany: true);
            var a = new CompanyAccounts();
            a.Book("buses", 0, March, CompanyMoney.Staff, 400);
            a.Settle(March, _ => CompanyCover.Town);
            AdvisorReadings r = Read(a, s, Ceo);
            Assert.That(r.CompanyTownCovers, Is.True);
            Assert.That(r.CompanyOverdrawnMonths, Is.EqualTo(0));
            Assert.That(new CompanyProfitCheck().Evaluate(r, out Advice advice), Is.True);
            Assert.That(advice.Body, Does.Contain("town"));
        }

        [Test]
        public void PunctualityAndShareAreWatched()
        {
            GovernanceState s = Played();
            var a = new CompanyAccounts();
            a.Ridership("buses", 0, March, 400, 400 * 300, 400 * 300, 1_000);
            a.Ridership("buses", 0, March + 1, 200, 200 * 400, 200 * 280, 1_000);
            a.Settle(March + 1, _ => CompanyCover.None);
            AdvisorReadings r = Read(a, s, Ceo);
            Assert.That(r.CompanyShareBp, Is.EqualTo(2_000));
            Assert.That(r.CompanyShareBeforeBp, Is.EqualTo(4_000));
            Assert.That(r.CompanyPunctualityBp, Is.EqualTo(7_000));
            Assert.That(new CompanyPunctualityCheck().Evaluate(r, out Advice late), Is.True);
            Assert.That(late.Severity, Is.EqualTo(1));
            Assert.That(new CompanyShareCheck().Evaluate(r, out Advice share), Is.True);
            Assert.That(share.Severity, Is.EqualTo(1), "half its share is not yet less than half");

            r.CompanyPunctualityBp = 9_000;
            r.CompanyShareBp = 3_800;
            Assert.That(new CompanyPunctualityCheck().Evaluate(r, out _), Is.False);
            Assert.That(new CompanyShareCheck().Evaluate(r, out _), Is.False, "a small fall is not worth telling");
        }

        [Test]
        public void AShuttleCompanyHearsOfLateTrainsQueuesTheFerryAndThePeak()
        {
            // Issue #1414: May and June closed, July being counted.
            const int July = 56 * 12 + 6;
            var records = new ShuttleRecords();
            var demand = new CrossingDemand();
            void Crossing(int month, int byShuttle, int away)
            {
                records.Keep(month);
                demand.Step(new CarShuttles(), null, new CrossingMoment { CalendarMs = Core.Calendar.GameCalendar.ToMilliseconds(1970 + month / 12, month % 12 + 1, 2), TicksPerSecond = 30 },
                    null, new List<CrossingStart>());
                demand.CheckedIn(ShuttleVehicle.Car, byShuttle);
                if (away > 0) demand.TurnedAway(ShuttleVehicle.Car, away);
                records.Crossed(demand.Month, demand.ThisMonth);
            }

            Crossing(July - 2, 1_000, 0);
            Crossing(July - 1, 300, 100);
            records.Departed(7, 0, 0, 600, 1);
            records.Departed(7, 0, 600, 600, 1);
            records.Departed(7, 0, 1_600, 600, 1);
            records.Waited(1, 50 * 60);
            records.Keep(July);

            var r = new AdvisorReadings();
            AdvisorGather.Shuttle(r, records, 1_250);
            Assert.That(new ShuttlePunctualityCheck().Evaluate(r, out Advice late), Is.True);
            Assert.That(late.Severity, Is.EqualTo(2), "half of them");
            Assert.That(new ShuttleQueueCheck().Evaluate(r, out Advice queue), Is.True);
            Assert.That(queue.Severity, Is.EqualTo(2), "some were turned away");
            Assert.That(new ShuttleShareCheck().Evaluate(r, out Advice share), Is.True);
            Assert.That(share.Severity, Is.EqualTo(1), "three quarters, from all of it");
            Assert.That(new ShuttlePeakCheck().Evaluate(r, out _), Is.True);

            AdvisorGather.Shuttle(r, null, 1_250);
            foreach (AdvisorCheck c in new AdvisorCheck[] { new ShuttlePunctualityCheck(), new ShuttleQueueCheck(), new ShuttleShareCheck(), new ShuttlePeakCheck() })
            {
                Assert.That(c.Evaluate(r, out _), Is.False, c.Id + ": its company runs no shuttle");
            }
        }

        [Test]
        public void TheCompanysAdvisorsSpeakToWhoeverPlaysACompany()
        {
            GovernanceState s = Played();
            foreach (AdvisorCheck c in new AdvisorCheck[] { new CompanyProfitCheck(), new CompanyPunctualityCheck(), new CompanyShareCheck(),
                new ShuttlePunctualityCheck(), new ShuttleQueueCheck(), new ShuttleShareCheck(), new ShuttlePeakCheck() })
            {
                Assert.That(AdvisorBoard.FirstChecks().Any(x => x.Id == c.Id), Is.True, c.Id);
                Assert.That(CoopRoles.IsCompanyCheck(c.Id), Is.True, c.Id);
                Assert.That(CoopRoles.Hears(s, Ceo, c.Id, c.Area, 3), Is.EqualTo(AdvisorHearing.Heard), c.Id);
                Assert.That(CoopRoles.Hears(s, Mayor, c.Id, c.Area, 3), Is.EqualTo(AdvisorHearing.NotHeard), c.Id + ": the mayor runs no company");
            }

            Assert.That(CoopRoles.Hears(s, Mayor, "finance.deficit", NotificationArea.Finance, 1), Is.EqualTo(AdvisorHearing.Heard), "the town's own advice is unchanged");
        }
    }
}
