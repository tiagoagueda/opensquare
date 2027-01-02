using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The lines the state runs at the town's request (issue #893), without the world: what may be asked, what it
    /// costs the state, the national operator keeping the money, and the request's review, grant and save.
    /// </summary>
    public class StateLineTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        sealed class City : ICityReadings
        {
            public long MoneyCents => 1_000_000_000_00;
            public long DebtCents => 0;
            public int UnemploymentRateBp => 700;
            public int TaxRateBp(string taxId) => 40;
        }

        static PoliticsWorld World()
        {
            var services = new PoliticsServices { Voters = new StubVoters { Count = () => 800, Seed = 5 }, City = new City() };
            var w = new PoliticsWorld(new SimpleRules(), services, 5, Start);
            w.StepDay(Start);
            return w;
        }

        static void RunUntil(PoliticsWorld w, long day)
        {
            while (w.Day < day) w.StepDay((w.Day + 1) * GameCalendar.MsPerDay);
        }

        static long DayOf(int year, int month, int day) => GameCalendar.DayNumber(GameCalendar.ToMilliseconds(year, month, day));

        static int Sign(int v) => v < 0 ? -1 : 1;

        static Ideology Along(PoliticsWorld w)
        {
            Ideology n = w.National.Ideology;
            return new Ideology(Sign(n.Economy) * 100, Sign(n.Environment) * 100, Sign(n.Growth) * 100, Sign(n.Social) * 100);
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

        [Test]
        public void ARequestNamesTheStatesDepotAndStationsThatStandAndAFrequencyOffered()
        {
            Assert.That(StateLinePlan.Reason(true, true, 2, 0, 0, 30), Is.Null);
            Assert.That(StateLinePlan.Reason(false, true, 2, 0, 0, 30), Does.Contain("depot"), "the town's own depot runs its own lines");
            Assert.That(StateLinePlan.Reason(true, false, 2, 0, 0, 30), Does.Contain("kind"), "a metro line is the town's");
            Assert.That(StateLinePlan.Reason(true, true, 1, 0, 0, 30), Does.Contain("two"));
            Assert.That(StateLinePlan.Reason(true, true, StateLinePlan.MaxStations + 1, 0, 0, 30), Is.Not.Null);
            Assert.That(StateLinePlan.Reason(true, true, 3, 1, 0, 30), Does.Contain("stands"), "a station pulled down since");
            Assert.That(StateLinePlan.Reason(true, true, 3, 0, 1, 30), Does.Contain("state's stations"), "a station of the town's");
            Assert.That(StateLinePlan.Reason(true, true, 3, 0, 0, 25), Is.Not.Null, "25 minutes is not offered");
            foreach (int m in StateLinePlan.HeadwayMinutes) Assert.That(StateLinePlan.Reason(true, true, 2, 0, 0, m), Is.Null);
        }

        [Test]
        public void TheFrequencyStepsThroughTheOffersAndGivesARailwayTimetable()
        {
            Assert.That(StateLinePlan.Offered(StateLinePlan.DefaultHeadwayMinutes), Is.True);
            Assert.That(StateLinePlan.StepHeadway(30, moreOften: true), Is.EqualTo(20));
            Assert.That(StateLinePlan.StepHeadway(30, moreOften: false), Is.EqualTo(60));
            Assert.That(StateLinePlan.StepHeadway(10, moreOften: true), Is.EqualTo(10), "the most often stays");
            Assert.That(StateLinePlan.StepHeadway(120, moreOften: false), Is.EqualTo(120));
            Assert.That(StateLinePlan.StepHeadway(7, moreOften: true), Is.EqualTo(StateLinePlan.DefaultHeadwayMinutes));

            Timetable t = StateLinePlan.TimetableFor(15);
            Assert.That(t.Kind, Is.EqualTo(TimetableKind.ClockFace));
            Assert.That(t.PeakHeadwaySeconds, Is.EqualTo(15 * 60));
            Assert.That(t.HeadwayAt(ServiceDay.Sunday, 12 * 60), Is.EqualTo(15 * 60), "every day");
        }

        [Test]
        public void RushHoursMayHaveMoreTrains()
        {
            Assert.That(StateLinePlan.PeakOffered(30, 0), Is.True, "none is always offered");
            Assert.That(StateLinePlan.PeakOffered(30, 10), Is.True);
            Assert.That(StateLinePlan.PeakOffered(30, 30), Is.False, "no more often than the rest of the day");
            Assert.That(StateLinePlan.PeakOffered(30, 60), Is.False);
            Assert.That(StateLinePlan.PeakOffered(30, 12), Is.False, "12 minutes is not offered");
            Assert.That(StateLinePlan.Reason(true, true, 2, 0, 0, 30, 60), Does.Contain("rush hours"));
            Assert.That(StateLinePlan.Reason(true, true, 2, 0, 0, 30, 15), Is.Null);

            Assert.That(StateLinePlan.StepPeak(30, 0, moreOften: true), Is.EqualTo(20), "the first step is the next more often");
            Assert.That(StateLinePlan.StepPeak(30, 20, moreOften: true), Is.EqualTo(15));
            Assert.That(StateLinePlan.StepPeak(30, 10, moreOften: true), Is.EqualTo(10), "the most often stays");
            Assert.That(StateLinePlan.StepPeak(30, 20, moreOften: false), Is.EqualTo(0), "back to none");
            Assert.That(StateLinePlan.StepPeak(30, 0, moreOften: false), Is.EqualTo(0));
            Assert.That(StateLinePlan.StepPeak(10, 0, moreOften: true), Is.EqualTo(0), "nothing is more often than every 10 minutes");
            Assert.That(StateLinePlan.StepPeak(15, 30, moreOften: true), Is.EqualTo(0), "one that no longer fits goes to none");

            Timetable t = StateLinePlan.TimetableFor(30, 10);
            Assert.That(t.Kind, Is.EqualTo(TimetableKind.ClockFace));
            Assert.That(t.HeadwayAt(ServiceDay.Weekday, 6 * 60 + 30), Is.EqualTo(30 * 60));
            Assert.That(t.HeadwayAt(ServiceDay.Weekday, 7 * 60), Is.EqualTo(10 * 60), "the morning rush from 7:00");
            Assert.That(t.HeadwayAt(ServiceDay.Weekday, 9 * 60 + 29), Is.EqualTo(10 * 60));
            Assert.That(t.HeadwayAt(ServiceDay.Weekday, 9 * 60 + 30), Is.EqualTo(30 * 60), "to 9:30");
            Assert.That(t.HeadwayAt(ServiceDay.Weekday, 17 * 60), Is.EqualTo(10 * 60), "the evening rush");
            Assert.That(t.HeadwayAt(ServiceDay.Weekday, 19 * 60), Is.EqualTo(30 * 60), "to 19:00");
            Assert.That(t.HeadwayAt(ServiceDay.Weekday, 23 * 60 + 59), Is.EqualTo(30 * 60), "base service to midnight");
            Assert.That(t.HeadwayAt(ServiceDay.Weekday, 5 * 60 + 59), Is.EqualTo(0), "and from 6:00");
            Assert.That(t.HeadwayAt(ServiceDay.Saturday, 8 * 60), Is.EqualTo(30 * 60), "weekends have no rush hours");
            Assert.That(t.HeadwayAt(ServiceDay.Sunday, 17 * 60), Is.EqualTo(30 * 60));
            Assert.That(StateLinePlan.HeadwayOf(t), Is.EqualTo(30));
            Assert.That(StateLinePlan.PeakOf(t), Is.EqualTo(10));
            Assert.That(StateLinePlan.PeakOf(StateLinePlan.TimetableFor(30)), Is.EqualTo(0));
            Timetable same = StateLinePlan.TimetableFor(30, 30), plain = StateLinePlan.TimetableFor(30);
            Assert.That(same.PeakHeadwaySeconds, Is.EqualTo(plain.PeakHeadwaySeconds), "a rush headway equal to the base is none");
            Assert.That(StateLinePlan.PeakOf(same), Is.EqualTo(StateLinePlan.PeakOf(plain)));

            TransitVehicleType train = TransitVehicleCatalog.Type("commuter.emu4");
            var stations = new List<(float x, float z)> { (-225f, 1450f), (-225f, 1700f), (-225f, 6000f) };
            FleetEstimate flat = StateLinePlan.Estimate(train, stations, 30);
            FleetEstimate rush = StateLinePlan.Estimate(train, stations, 30, 10);
            Assert.That(rush.Vehicles, Is.GreaterThan(flat.Vehicles), "the rush hours size the fleet");
            Assert.That(StateLinePlan.CostCents(rush), Is.GreaterThan(StateLinePlan.CostCents(flat)));

            string target = StateLinePlan.Target("commuter", 30, stations);
            Assert.That(StateLinePlan.Target("commuter", 30, stations, 0), Is.EqualTo(target), "no rush hours: the target as before");
            Assert.That(StateLinePlan.Target("commuter", 30, stations, 10), Does.StartWith("commuter.30p10."));
            Assert.That(StateLinePlan.Target("commuter", 30, stations, 15), Is.Not.EqualTo(StateLinePlan.Target("commuter", 30, stations, 10)),
                "another rush-hour frequency is another request");
        }

        [Test]
        public void ARequestIsForItsStationsAndFrequency()
        {
            var stations = new List<(float x, float z)> { (-225f, 1450f), (-225f, 1700f) };
            string target = StateLinePlan.Target("commuter", 30, stations);
            Assert.That(target, Does.StartWith("commuter.30."));
            Assert.That(StateLinePlan.Target("commuter", 30, new List<(float x, float z)> { (-225.2f, 1450.1f), (-225f, 1700f), (-225f, 1700.3f) }), Is.EqualTo(target),
                "to the whole metre, a station clicked twice in a row once");
            Assert.That(StateLinePlan.Target("commuter", 15, stations), Is.Not.EqualTo(target), "another frequency is another request");
            Assert.That(StateLinePlan.Target("commuter", 30, new List<(float x, float z)> { (-225f, 1700f), (-225f, 1450f) }), Is.Not.EqualTo(target), "so is another order");
            Assert.That(StateLinePlan.Target("intercity", 30, stations), Does.StartWith("intercity."));
        }

        [Test]
        public void MoreFrequentTrainsTakeMoreTrainsAndCostTheStateMore()
        {
            TransitVehicleType train = TransitVehicleCatalog.Type("commuter.emu4");
            Assert.That(train, Is.Not.Null);
            var stations = new List<(float x, float z)> { (-225f, 1450f), (-225f, 1700f), (-225f, 6000f) };
            FleetEstimate hourly = StateLinePlan.Estimate(train, stations, 60);
            FleetEstimate often = StateLinePlan.Estimate(train, stations, 10);
            Assert.That(hourly.Vehicles, Is.GreaterThanOrEqualTo(1));
            Assert.That(often.Vehicles, Is.GreaterThan(hourly.Vehicles));
            Assert.That(StateLinePlan.CostCents(often), Is.GreaterThan(StateLinePlan.CostCents(hourly)));
            Assert.That(StateLinePlan.CostCents(hourly), Is.EqualTo(hourly.FleetPurchaseCents + hourly.YearlyCents), "the trains and a year of running them");
            Assert.That(StateLinePlan.CostCents(null), Is.EqualTo(1));

            Assert.That(StateLinePlan.Trains(often, 99), Is.EqualTo(often.Vehicles));
            Assert.That(StateLinePlan.Trains(often, 1), Is.EqualTo(1), "as many as the depot has room for");
            Assert.That(StateLinePlan.Trains(often, 0), Is.EqualTo(1), "never none");
        }

        [Test]
        public void TheFleetIsSizedByTheBaysItsTrainsTakeNotOneEach()
        {
            // #1426: six bays of 200 m hold three 400 m sets; the plan shrinks to them, and what it asks for fits.
            Core.Transport.TransportFacilityType depot = Core.Transport.TransportCatalog.Type("rail.depot");
            int bays = DepotYards.BaysFor(depot, TransitMode.HighSpeedRail);
            Assert.That(depot.BayLength, Is.EqualTo(200f));
            Assert.That(StateLinePlan.TrainsThatFit(depot, 200f, bays), Is.EqualTo(bays), "a train a bay");
            Assert.That(StateLinePlan.TrainsThatFit(depot, 400f, bays), Is.EqualTo(bays / 2));
            Assert.That(StateLinePlan.TrainsThatFit(depot, 400f, 5), Is.EqualTo(2), "the odd bay holds none");
            Assert.That(StateLinePlan.TrainsThatFit(depot, 400f, 1), Is.EqualTo(0), "not even one: refused");
            Assert.That(StateLinePlan.TrainsThatFit(depot, 400f, -1), Is.EqualTo(0));
            Assert.That(StateLinePlan.TrainsThatFit(Core.Transport.TransportCatalog.Type("bus.depot"), 400f, 5), Is.EqualTo(5), "no bay length: one each");

            var far = new List<(float x, float z)> { (0f, 0f), (0f, 150_000f) };
            FleetEstimate wanted = StateLinePlan.Estimate(TransitVehicleCatalog.Type("highspeed.8car.x2"), far, 10);
            Assert.That(wanted.Vehicles, Is.GreaterThan(bays), "the timetable asks for more than the depot holds");
            int trains = StateLinePlan.Trains(wanted, StateLinePlan.TrainsThatFit(depot, 400f, bays));
            Assert.That(DepotYards.Fits(depot, TransitMode.HighSpeedRail, 400f, trains), Is.True, "the line is opened with fewer, not refused");
            Assert.That(DepotYards.Fits(depot, TransitMode.HighSpeedRail, 400f, trains + 1), Is.False, "and with no fewer than fit");
        }

        [Test]
        public void TheNationalOperatorKeepsTheFaresAndPaysTheCostsNotTheTown()
        {
            TransitRules rules = TransitRules.Default();
            TransitOperator national = rules.Operator(TransitOperator.NationalId);
            Assert.That(national, Is.Not.Null);
            Assert.That(national.Kind, Is.EqualTo(OperatorKind.Authority));
            Assert.That(StateLinePlan.IsNational(national.Id), Is.True);
            Assert.That(StateLinePlan.IsNational(TransitOperator.MunicipalId), Is.False);
            Assert.That(rules.DefaultOperatorFor(TransitMode.CommuterRail).Id, Is.EqualTo(TransitOperator.MunicipalId), "the town's own lines are not the state's");

            TransitVehicleType train = TransitVehicleCatalog.Type("commuter.emu4");
            var month = new LineMonth { VehicleKm = 10_000, VehicleHours = 300, Fleet = 3, FaresCents = 5_000_000 };
            LineAccounts town = TransitAccounting.Settle(national, train, month);
            Assert.That(town.FareIncomeCents, Is.Zero, "the state keeps the fares");
            Assert.That(town.OperatingCostCents + town.ConcessionPaymentCents, Is.Zero, "and pays to run the trains");
            Assert.That(town.OperatorCostCents, Is.GreaterThan(0), "what the operator spent is still shown on the line's card");
        }

        [Test]
        public void ALineRequestIsPaidByTheProgrammeGrantedAtTheReviewAndRunsItsLine()
        {
            PoliticsWorld w = World();
            var granted = new List<LobbyRequest>();
            w.LobbyGranted += granted.Add;
            LobbyRequest r = w.RequestFromState(new LobbySpec
            {
                Kind = LobbyKind.Line, Target = "commuter_rail", CostCents = 40_000_000_00, Stance = Along(w), HasLocation = true, Location = new MapPoint(-225, 1575),
            }, out string refusal);
            Assert.That(r, Is.Not.Null, refusal);
            Assert.That(r.FromProgramme, Is.True, "the national transport programme pays for the state's lines");
            Assert.That(r.CityShareCents, Is.Zero);
            Assert.That(PoliticsWorld.LobbyStatus(r), Does.StartWith("Asked"));
            Assert.That(w.RecordStateLine(r.Id, 4), Is.False, "not before it is granted");

            RunUntil(w, DayOf(2026, 4, 2));
            Assert.That(r.Stage, Is.EqualTo(LobbyStage.Granted));
            Assert.That(granted, Has.Member(r));
            Assert.That(w.National.Budget.ProgrammeGrantedCents, Is.EqualTo(40_000_000_00));

            // The national operator opens the line; what it really spends settles the request as running.
            Assert.That(w.RecordStateLine(r.Id, 4), Is.True);
            Assert.That(w.SettleStateCost(r.Id, 38_000_000_00), Is.Zero, "the town offered no share");
            Assert.That(PoliticsWorld.Progress(r), Is.EqualTo(LobbyProgress.Built));
            Assert.That(PoliticsWorld.LobbyStatus(r), Does.StartWith("Running"));
            Assert.That(w.StateLineRequest(4), Is.SameAs(r));
            Assert.That(w.StateLineRequest(5), Is.Null);
        }

        [Test]
        public void ALineTheStateDisagreesWithIsTurnedDownAtTheReviewWithItsReason()
        {
            // The same review and rules as every request to the state: rated, and turned down when rated poorly.
            PoliticsWorld w = World();
            Ideology n = w.National.Ideology;
            var against = new Ideology(-Sign(n.Economy) * 100, -Sign(n.Environment) * 100, -Sign(n.Growth) * 100, -Sign(n.Social) * 100);
            LobbyRequest r = w.RequestFromState(new LobbySpec
            {
                Kind = LobbyKind.Line, Target = "commuter.30.0", CostCents = w.National.Budget.ProgrammeYearCents * 2, Stance = against,
            }, out _);
            RunUntil(w, DayOf(2026, 4, 2));
            Assert.That(r.Stage, Is.EqualTo(LobbyStage.Refused));
            Assert.That(r.LastScore, Is.LessThan(-25), "the review's score is the reason the request's card gives");
            Assert.That(PoliticsWorld.LobbyStatus(r), Does.StartWith("Refused"));
            Assert.That(w.News.Items.Any(i => i.Headline == "Turned down by the state: {0}"), Is.True, "the timeline says so, as for any request");
            Assert.That(w.National.Budget.ProgrammeGrantedCents, Is.Zero);
        }

        [Test]
        public void TheStatesLinesAreSavedAndOlderSavesHaveNone()
        {
            PoliticsWorld a = World();
            a.StateRoles = StatePlayers.Local;   // granted at once
            LobbyRequest r = a.RequestFromState(new LobbySpec { Kind = LobbyKind.Line, Target = "commuter_rail", CostCents = 1_000_00 }, out _);
            Assert.That(r.Stage, Is.EqualTo(LobbyStage.Granted));
            Assert.That(a.RecordStateLine(r.Id, 7), Is.True);

            byte[] saved = Save(a);
            PoliticsWorld b = Load(saved, PoliticsWorld.SaveVersion);
            CollectionAssert.AreEqual(saved, Save(b), "a loaded game saves to the same bytes");
            Assert.That(b.Lobby(r.Id).Kind, Is.EqualTo(LobbyKind.Line));
            Assert.That(b.Lobby(r.Id).LineNumber, Is.EqualTo(7));
            Assert.That(b.StateLineRequest(7)?.Id, Is.EqualTo(r.Id));

            // A save from before (version 11) ends before the list; as the save section upgrades it, an empty one.
            Assert.That(Load(saved, 11).Lobby(r.Id).LineNumber, Is.Zero);
            byte[] upgraded = saved.Take(saved.Length - 12 - 8 - 4 - 4 - PoliticsSaveBytes.Groups(a)).Concat(new byte[4 + 8 + 4 + 4 + 4 + 1 + PoliticsSaveBytes.EmptyVersion19]).ToArray();   // the list, the (empty) ledger, the region's say, people answering and interest groups after it
            Assert.That(Load(upgraded, PoliticsWorld.SaveVersion).Lobby(r.Id).LineNumber, Is.Zero);
        }

        [Test]
        public void TheStatesLedgerBooksByLineAndMonth()
        {
            var l = new StateLedger();
            Assert.That(l.IsEmpty, Is.True);
            int march = (int)GameCalendar.MonthNumber(GameCalendar.ToMilliseconds(2027, 3, 10));
            l.Book(4, march, trainsCents: 900_000_00);
            l.Book(4, march, runningCents: 1_200_00, faresCents: 800_00);
            l.Book(2, march, faresCents: 50_00);
            l.Book(4, march + 1, runningCents: 300_00);
            l.Book(4, march + 1, runningCents: -5, faresCents: 0);   // nothing, and never less

            Assert.That(l.Entries.Select(e => (e.Month, e.Line)), Is.EqualTo(new[] { (march, 2), (march, 4), (march + 1, 4) }), "by month, then line");
            StateLedger.Entry four = l.Of(4, march);
            Assert.That((four.TrainsCents, four.RunningCents, four.FaresCents), Is.EqualTo((900_000_00L, 1_200_00L, 800_00L)));
            Assert.That(four.NetCents, Is.EqualTo(800_00L - 900_000_00L - 1_200_00L));
            Assert.That(l.Month(march).FaresCents, Is.EqualTo(850_00));
            Assert.That(l.Lines(march).Count, Is.EqualTo(2));
            Assert.That(l.Year(2027).RunningCents, Is.EqualTo(1_500_00));
            Assert.That(l.Year(2026).RunningCents, Is.Zero);
            Assert.That(l.Of(9, march).FaresCents, Is.Zero);

            l.Book(4, march + StateLedger.KeptMonths, faresCents: 1);
            Assert.That(l.Entries.Any(e => e.Month == march), Is.False, "three years are kept");
            Assert.That(l.Entries.Any(e => e.Month == march + 1), Is.True);
        }

        [Test]
        public void TheStatesLedgerKeepsTrainsRunningCostsAndFaresApartByLineAndMonth()
        {
            var l = new StateLedger();
            int may = (int)GameCalendar.MonthNumber(GameCalendar.ToMilliseconds(2027, 5, 2));
            // As the transport system books them: trains when the line opens, running costs and fares as it runs.
            l.Book(1, may, trainsCents: 3_000_00);
            l.Book(2, may, trainsCents: 5_000_00);
            l.Book(1, may + 1, runningCents: 400_00, faresCents: 900_00);
            l.Book(2, may + 1, runningCents: 700_00, faresCents: 100_00);
            l.Book(1, may + 1, runningCents: 50_00);

            StateLedger.Entry one = l.Of(1, may + 1);
            Assert.That((one.TrainsCents, one.RunningCents, one.FaresCents), Is.EqualTo((0L, 450_00L, 900_00L)));
            Assert.That(l.Of(2, may).TrainsCents, Is.EqualTo(5_000_00));
            Assert.That(l.Of(2, may).RunningCents, Is.Zero);

            StateLedger.Entry total = l.Year(2027);
            Assert.That((total.TrainsCents, total.RunningCents, total.FaresCents), Is.EqualTo((8_000_00L, 1_150_00L, 1_000_00L)));
            Assert.That(l.Month(may + 1).NetCents, Is.EqualTo(1_000_00L - 1_150_00L));
            Assert.That(l.Lines(may).Count, Is.EqualTo(2));
            Assert.That(l.Lines(may + 1).Count, Is.EqualTo(2));
        }

        [Test]
        public void TheStatesLedgerIsSavedAndOlderSavesHaveAnEmptyOne()
        {
            PoliticsWorld a = World();
            int month = (int)GameCalendar.MonthNumber(Start);
            a.StateLedger.Book(3, month, trainsCents: 2_000_000_00, runningCents: 40_000_00, faresCents: 25_000_00);
            a.StateLedger.Book(5, month, faresCents: 7_00);
            a.StateLedger.FixedBookedMonth = month;

            byte[] saved = Save(a);
            PoliticsWorld b = Load(saved, PoliticsWorld.SaveVersion);
            CollectionAssert.AreEqual(saved, Save(b), "a loaded game saves to the same bytes");
            Assert.That(b.StateLedger.FixedBookedMonth, Is.EqualTo(month));
            Assert.That(b.StateLedger.Of(3, month).TrainsCents, Is.EqualTo(2_000_000_00));
            Assert.That(b.StateLedger.Of(5, month).FaresCents, Is.EqualTo(7_00));

            // Version 12 ends before the ledger; the save section gives it no month booked and no entries.
            // (Version 15's people answering, an empty list, come after it, and after them version 14's region's say.)
            int ledger = 8 + 2 * (4 + 4 + 3 * 8) + 4;
            Assert.That(Load(saved, 12).StateLedger.IsEmpty, Is.True);
            byte[] upgraded = saved.Take(saved.Length - ledger - 4 - PoliticsSaveBytes.Groups(a)).Concat(new byte[8 + 4 + 4 + 4 + 1 + PoliticsSaveBytes.EmptyVersion19]).ToArray();   // and the region's say (#1408), people answering (#1413) and interest groups (#756) after it
            PoliticsWorld migrated = Load(upgraded, PoliticsWorld.SaveVersion);
            Assert.That(migrated.StateLedger.IsEmpty, Is.True);
            Assert.That(migrated.StateLedger.FixedBookedMonth, Is.Zero);

            // A hostile count is refused.
            byte[] bad = (byte[])saved.Clone();
            int count = bad.Length - PoliticsSaveBytes.Groups(a) - 4 - ledger + 4;
            bad[count] = 0xFF;
            bad[count + 1] = 0xFF;
            bad[count + 2] = 0xFF;
            bad[count + 3] = 0x7F;
            Assert.Throws<InvalidDataException>(() => Load(bad, PoliticsWorld.SaveVersion));
        }
    }
}
