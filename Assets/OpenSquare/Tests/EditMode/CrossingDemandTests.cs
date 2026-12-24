using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The through traffic of a crossing (issue #1414): how much comes by season, day and hour, how it shares out between
    /// the car shuttle, the ferry and staying at home, the vehicles that set off for the terminals, and the save.
    /// </summary>
    public class CrossingDemandTests
    {
        const int Tps = 30;
        const ShuttleVehicle Car = ShuttleVehicle.Car, Lorry = ShuttleVehicle.Lorry;

        static readonly long Noon = GameCalendar.ToMilliseconds(2026, 6, 10, 12);

        static ShuttleTrain Cars() => new ShuttleTrain(new[] { new[] { Car, Car }, new[] { Car, Car } });

        static (CarShuttles shuttles, ShuttleLine line) Line()
        {
            var s = new CarShuttles();
            return (s, s.Keep(7, Cars(), 0f, 0f, 40_000f, 0f, 120f, 120f, 600, 0));
        }

        // 8.76 million cars in a year of even days: 24 000 a day, 12 000 each way.
        static CrossingDemandRules Rules() => new CrossingDemandRules { CarsAYear = 8_760_000 };

        static CrossingMoment At(long ms) =>
            new CrossingMoment { CalendarMs = ms, LeisureDay = 1, LorryDay = 1, LeisureYear = 365, LorryYear = 365, TimeScale = 168, TicksPerSecond = Tps };

        static List<CrossingStart> AnHour(CrossingDemand demand, CarShuttles shuttles, CrossingDemandRules rules)
        {
            var starts = new List<CrossingStart>();
            demand.Step(shuttles, rules, At(Noon), null, starts);
            Assert.That(starts, Is.Empty, "the first look only starts the clock");
            demand.Step(shuttles, rules, At(Noon + GameCalendar.MsPerDay / 24), null, starts);
            return starts;
        }

        [Test]
        public void TheCheaperWayDrawsMoreAndTheDearerStillSome()
        {
            double none = double.PositiveInfinity;
            Assert.That(CrossingDemand.Shares(5_000, 5_000, none), Is.EqualTo((500_000L, 500_000L)));
            (long dearer, long cheaper) = CrossingDemand.Shares(6_000, 5_000, none);
            Assert.That(dearer / (double)cheaper, Is.EqualTo(1 / 2.0736).Within(0.001));
            Assert.That(CrossingDemand.Shares(none, 5_000, none), Is.EqualTo((0L, 1_000_000L)), "no shuttle: the ferry");
            Assert.That(CrossingDemand.Shares(none, none, 9_000), Is.EqualTo((0L, 0L)), "neither: they stay at home");
            Assert.That(CrossingDemand.Shares(none, none, none), Is.EqualTo((0L, 0L)));
            Assert.That(CrossingDemand.Cost(3_000, 1_800, 2_000), Is.EqualTo(4_000).Within(1e-9), "half an hour at 20 an hour");
        }

        [Test]
        public void AYearsHoursAddUpToTheYearsVehicles()
        {
            (long leisure, long lorry) = CrossingSeason.YearWeights(2026, null, false, null);
            double cars = 0, lorries = 0;
            int first = (int)GameCalendar.DaysFromCivil(2026, 1, 1);
            for (int day = first; day < first + 365; day++)
            {
                for (int h = 0; h < 24; h++)
                {
                    cars += CrossingDemand.Coming(4_000_000, CrossingSeason.DayWeight(false, day, null, false, false), leisure, CrossingSeason.HourPart(false, h), 3_600_000);
                    lorries += CrossingDemand.Coming(3_300_000, CrossingSeason.DayWeight(true, day, null, false, false), lorry, CrossingSeason.HourPart(true, h), 3_600_000);
                }
            }

            Assert.That(cars / CrossingCounts.Vehicle, Is.EqualTo(4_000_000).Within(400));
            Assert.That(lorries / CrossingCounts.Vehicle, Is.EqualTo(3_300_000).Within(330));
        }

        [Test]
        public void CarsComeInSummerAndLorriesInTheWorkingWeek()
        {
            int Day(int month, int day) => (int)GameCalendar.DaysFromCivil(2026, month, day);
            int august = CrossingSeason.DayWeight(false, Day(8, 5), null, false, true), february = CrossingSeason.DayWeight(false, Day(2, 4), null, false, false);
            Assert.That(august, Is.GreaterThan(2 * february), "two Wednesdays");
            Assert.That(CrossingSeason.DayWeight(false, Day(2, 4), null, true, false), Is.GreaterThan(february), "south of the equator it is summer");
            Assert.That(CrossingSeason.DayWeight(true, Day(6, 3), null, false, false), Is.GreaterThan(CrossingSeason.DayWeight(true, Day(6, 6), null, false, false)), "a Wednesday against a Saturday");
            Assert.That(CrossingSeason.HourPart(false, 10).part, Is.GreaterThan(5 * CrossingSeason.HourPart(false, 2).part), "few cars at night");
            Assert.That(CrossingSeason.HourPart(true, 2).part * 2, Is.GreaterThan(CrossingSeason.HourPart(true, 17).part), "lorries cross all night");
        }

        [Test]
        public void VehiclesSetOffBothWaysOneForEachPlace()
        {
            (CarShuttles s, ShuttleLine _) = Line();
            var demand = new CrossingDemand();
            List<CrossingStart> starts = AnHour(demand, s, Rules());
            // The noon hour brings about 755 cars each way; almost all take this cheap shuttle, and a place stands for 168.
            Assert.That(starts.Count(x => x.From == 0), Is.EqualTo(4));
            Assert.That(starts.Count(x => x.From == 1), Is.EqualTo(4));
            Assert.That(starts.All(x => x.Line == 7 && x.Kind == Car), Is.True);
            Assert.That(demand.ThisMonth.Ferry(Car), Is.GreaterThan(0));
            Assert.That(demand.ThisMonth.Shuttle(Car), Is.Zero, "counted when they check in");
            demand.CheckedIn(Car, 168);
            Assert.That(demand.ThisMonth.Shuttle(Car), Is.EqualTo(168));
        }

        [Test]
        public void ADearShuttleLosesThemToTheFerry()
        {
            (CarShuttles s, ShuttleLine line) = Line();
            var cheap = new CrossingDemand();
            int before = AnHour(cheap, s, Rules()).Count;
            line.Fares = new ShuttleFares(20_000, 0, 0, 20_000, 0, 0);
            var dear = new CrossingDemand();
            Assert.That(AnHour(dear, s, Rules()).Count, Is.LessThan(before));
            Assert.That(dear.ThisMonth.Ferry(Car), Is.GreaterThan(10 * cheap.ThisMonth.Ferry(Car)));

            // With no ferry some pay the fare after all, and more stay at home.
            var stopped = new CrossingDemand { FerryStopped = true };
            AnHour(stopped, s, Rules());
            Assert.That(stopped.ThisMonth.Ferry(Car), Is.Zero);
            Assert.That(stopped.ThisMonth.Home(Car), Is.GreaterThan(dear.ThisMonth.Home(Car)));
        }

        [Test]
        public void AQueueOnTheRoadCountsOnlyBeyondWhatTheTrainsTakeAway()
        {
            (CarShuttles s, ShuttleLine line) = Line();
            var demand = new CrossingDemand();
            AnHour(demand, s, Rules());
            double Cost(Func<int, int, (int, float)> onTheWay) => demand.BestShuttle(s, Rules(), 0, Car, onTheWay, 0, Tps).cost;
            double free = Cost(null);
            Assert.That(Cost((l, e) => (4, 600f)), Is.EqualTo(free), "a train's worth, and a train leaves meanwhile");
            Assert.That(Cost((l, e) => (12, 600f)), Is.EqualTo(free + 2 * 600 / 3600.0 * 3_000).Within(0.01), "two trains to wait for");
            line.HeadwaySeconds = 0;
            Assert.That(double.IsInfinity(Cost(null)), Is.True, "it does not run");
        }

        [Test]
        public void NobodyCrossesWithoutTrafficInTheRulesOrTwoTerminals()
        {
            (CarShuttles s, ShuttleLine line) = Line();
            var demand = new CrossingDemand();
            Assert.That(new CrossingDemandRules().Any, Is.False);
            Assert.That(AnHour(demand, s, new CrossingDemandRules()), Is.Empty);
            s.SetEnds(line, (6, 2_500, 2), (0, 0, 0), -1, 0);
            Assert.That(AnHour(new CrossingDemand(), s, Rules()), Is.Empty, "the far end is an ordinary station");
            Assert.That(demand.HasSides, Is.False);
        }

        [Test]
        public void ASecondLineServesTheCrossingEitherWayRound()
        {
            (CarShuttles s, ShuttleLine line) = Line();
            ShuttleLine lorries = s.Keep(9, new ShuttleTrain(new[] { new[] { Lorry }, new[] { Lorry } }), 41_000f, 500f, 800f, 0f, 120f, 120f, 600, 0);
            ShuttleLine elsewhere = s.Keep(12, Cars(), 0f, 30_000f, 40_000f, 30_000f, 120f, 120f, 600, 0);
            var demand = new CrossingDemand();
            CrossingDemandRules rules = Rules();
            rules.LorriesAYear = 8_760_000;
            List<CrossingStart> starts = AnHour(demand, s, rules);
            Assert.That((demand.EndAt(line, 0), demand.EndAt(lorries, 0), demand.EndAt(lorries, 1), demand.EndAt(elsewhere, 0)), Is.EqualTo((0, 1, 0, -1)));
            Assert.That(starts.Where(x => x.Kind == Lorry).All(x => x.Line == 9), Is.True);
            Assert.That(starts.Any(x => x.Kind == Lorry), Is.True);
            Assert.That(starts.Any(x => x.Line == 12), Is.False);
        }

        [Test]
        public void ThoseTurnedAwayTakeTheFerryAndMonthsAreKeptApart()
        {
            (CarShuttles s, ShuttleLine _) = Line();
            var demand = new CrossingDemand();
            demand.Step(s, null, At(Noon), null, new List<CrossingStart>());
            demand.CheckedIn(Lorry, 24);
            demand.TurnedAway(Lorry, 24);
            Assert.That((demand.ThisMonth.TurnedAway(Lorry), demand.ThisMonth.Ferry(Lorry)), Is.EqualTo((24L, 24L)));
            Assert.That(demand.ThisMonth.SharePermille(Lorry), Is.EqualTo(500));
            Assert.That(demand.ThisMonth.SharePermille(Car), Is.EqualTo(-1), "nobody yet");
            demand.FerryStopped = true;
            demand.TurnedAway(Lorry, 24);
            Assert.That(demand.ThisMonth.Home(Lorry), Is.EqualTo(24));

            demand.Step(s, null, At(GameCalendar.ToMilliseconds(2026, 7, 1)), null, new List<CrossingStart>());
            Assert.That(demand.LastMonth.Shuttle(Lorry), Is.EqualTo(24));
            Assert.That(demand.ThisMonth.Shuttle(Lorry), Is.Zero);
            demand.Step(s, null, At(GameCalendar.ToMilliseconds(2026, 10, 1)), null, new List<CrossingStart>());
            Assert.That(demand.LastMonth.Shuttle(Lorry), Is.Zero, "not last month's any more");
        }

        [Test]
        public void ASavedCrossingGoesOnTheSame()
        {
            byte[] Bytes(CrossingDemand d)
            {
                using var ms = new MemoryStream();
                using (var w = new BinaryWriter(ms)) d.Write(w);
                return ms.ToArray();
            }

            (CarShuttles s, ShuttleLine _) = Line();
            var demand = new CrossingDemand();
            AnHour(demand, s, Rules());
            demand.TurnedAway(Car, 168);
            byte[] saved = Bytes(demand);
            var read = new CrossingDemand();
            using (var r = new BinaryReader(new MemoryStream(saved)))
            {
                read.Read(r);
                Assert.That(r.BaseStream.Position, Is.EqualTo(saved.Length));
            }

            Assert.That(Bytes(read), Is.EqualTo(saved));
            List<CrossingStart> a = new List<CrossingStart>(), b = new List<CrossingStart>();
            CrossingMoment next = At(Noon + 2 * GameCalendar.MsPerDay / 24);
            demand.Step(s, Rules(), next, null, a);
            read.Step(s, Rules(), next, null, b);
            Assert.That(b, Is.EqualTo(a));
            Assert.That(Bytes(read), Is.EqualTo(Bytes(demand)));

            saved[0] = 99;
            using (var r = new BinaryReader(new MemoryStream(saved))) Assert.Throws<InvalidDataException>(() => new CrossingDemand().Read(r));
            read.Clear();
            Assert.That(Bytes(read), Is.EqualTo(Bytes(new CrossingDemand())));
        }
    }
}
