using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The car shuttles' record (issue #1414): trains on time, waits, the year's vehicles, the through traffic's share, and the save.
    /// </summary>
    public class ShuttleRecordsTests
    {
        const int Tps = 30;
        const int June = 56 * 12 + 5;

        static ulong Minute(int m) => (ulong)(m * 60 * Tps);

        [Test]
        public void ATrainIsLateAfterItsHeadwayAndMissingOnesCount()
        {
            var r = new ShuttleRecords();
            r.Keep(June);
            Assert.That(r.Year().PunctualityBp, Is.EqualTo(-1), "no train yet");
            r.Departed(7, 0, Minute(0), 600, Tps);
            Assert.That(r.Year().TrainsDue, Is.Zero, "the first has nothing to be late for");
            r.Departed(7, 0, Minute(10), 600, Tps);
            r.Departed(7, 0, Minute(23), 600, Tps); // three minutes late: still on time
            r.Departed(7, 0, Minute(37), 600, Tps); // four: late
            Assert.That((r.Year().TrainsDue, r.Year().TrainsOnTime), Is.EqualTo((3L, 2L)));
            r.Departed(7, 1, Minute(37), 600, Tps);
            Assert.That(r.Year().TrainsDue, Is.EqualTo(3), "the other end has its own");
            r.Departed(7, 0, Minute(72), 600, Tps); // 25 minutes late: two trains did not run
            Assert.That((r.Year().TrainsDue, r.Year().TrainsOnTime), Is.EqualTo((6L, 2L)));
            Assert.That(r.Year().PunctualityBp, Is.EqualTo(3_333));
        }

        [Test]
        public void ANightWithoutServiceAndANewTimetableMakeNoTrainLate()
        {
            var r = new ShuttleRecords();
            r.Keep(June);
            r.Departed(7, 0, Minute(0), 1_200, Tps);
            r.Departed(7, 0, Minute(20), 600, Tps); // the peak began: it was due after the old headway
            Assert.That(r.Year().PunctualityBp, Is.EqualTo(10_000));
            r.Stopped(7);
            r.Departed(7, 0, Minute(400), 600, Tps);
            Assert.That(r.Year().TrainsDue, Is.EqualTo(1));

            var shuttles = new CarShuttles();
            r.KeepLines(shuttles); // the line is gone; another takes its number later
            r.Departed(7, 0, Minute(900), 600, Tps);
            Assert.That(r.Year().TrainsDue, Is.EqualTo(1));
        }

        [Test]
        public void AYearIsTheLastTwelveMonths()
        {
            var r = new ShuttleRecords();
            r.Keep(June);
            r.Carry(ShuttleVehicle.Car, 100);
            r.Carry(ShuttleVehicle.Lorry, 7);
            r.Waited(2, 2 * 50 * 60);
            r.Keep(June + 1);
            r.Carry(ShuttleVehicle.Car, 20);
            r.Carry(ShuttleVehicle.Coach, 3);
            r.Waited(1, 10 * 60);
            ShuttleMonth year = r.Year();
            Assert.That((year.Cars, year.Coaches, year.Lorries, year.Vehicles), Is.EqualTo((120L, 3L, 7L, 130L)));
            Assert.That(r.Of(June).WaitMinutes, Is.EqualTo(50));
            Assert.That(year.WaitMinutes, Is.EqualTo(36));
            Assert.That(r.LongestWaitMinutes(), Is.EqualTo(50), "the worst month, not the year's average");

            r.Keep(June + 11);
            Assert.That(r.Year().Cars, Is.EqualTo(120), "June is the twelfth");
            r.Keep(June + 12);
            Assert.That(r.Year().Cars, Is.EqualTo(20));
            Assert.That(r.Of(June), Is.Null);
        }

        [Test]
        public void TheThroughTrafficsMonthReplacesWhatWasKnownOfIt()
        {
            var demand = new CrossingDemand();
            long june = GameCalendar.ToMilliseconds(2026, 6, 10);
            demand.Step(new CarShuttles(), null, new CrossingMoment { CalendarMs = june, TicksPerSecond = Tps }, null, new List<CrossingStart>());
            Assert.That(demand.Month, Is.EqualTo(June));
            var r = new ShuttleRecords();
            r.Keep(June);
            demand.CheckedIn(ShuttleVehicle.Car, 300);
            r.Crossed(demand.Month, demand.ThisMonth);
            demand.TurnedAway(ShuttleVehicle.Lorry, 100);
            r.Crossed(demand.Month, demand.ThisMonth);
            ShuttleMonth m = r.Of(June);
            Assert.That((m.CrossedByShuttle, m.CrossedByFerry, m.TurnedAway), Is.EqualTo((300L, 100L, 100L)));
            Assert.That(m.ShareBp, Is.EqualTo(7_500));
            r.Keep(June + 1);
            r.Crossed(demand.Month, demand.ThisMonth);
            Assert.That(r.Of(June + 1), Is.Null, "June's traffic is not July's");
        }

        [Test]
        public void TheWaitIsFromTheCheckInToDrivingOn()
        {
            var s = new CarShuttles();
            ShuttleLine line = s.Keep(7, new ShuttleTrain(new[] { new[] { ShuttleVehicle.Car, ShuttleVehicle.Car } }), 0f, 0f, 2_000f, 0f, 120f, 120f, 600, 0);
            Assert.That(s.Book(7, 0, ShuttleVehicle.Car, 1, 0, Tps), Is.True);
            Assert.That(s.Work(line, 0, 0, Minute(5), Tps), Is.EqualTo(1));
            Assert.That(s.TakeWaits(), Is.EqualTo((1, (long)Minute(5))));
            Assert.That(s.TakeWaits(), Is.EqualTo((0, 0L)), "taken once");
        }

        [Test]
        public void ASavedRecordGoesOnTheSame()
        {
            byte[] Bytes(ShuttleRecords x)
            {
                using var ms = new MemoryStream();
                using (var w = new BinaryWriter(ms)) x.Write(w);
                return ms.ToArray();
            }

            var r = new ShuttleRecords();
            r.Keep(June);
            r.Carry(ShuttleVehicle.Car, 100);
            r.Departed(7, 0, Minute(0), 600, Tps);
            r.Departed(9, 1, Minute(3), 600, Tps);
            r.Keep(June + 1);
            r.Waited(3, 600);
            byte[] saved = Bytes(r);
            var read = new ShuttleRecords();
            using (var b = new BinaryReader(new MemoryStream(saved)))
            {
                read.Read(b);
                Assert.That(b.BaseStream.Position, Is.EqualTo(saved.Length));
            }

            Assert.That(Bytes(read), Is.EqualTo(saved));
            r.Departed(7, 0, Minute(20), 600, Tps);
            read.Departed(7, 0, Minute(20), 600, Tps);
            Assert.That(Bytes(read), Is.EqualTo(Bytes(r)), "the train is as late in both");

            // The first month's cars below zero.
            for (int i = 0; i < 8; i++) saved[1 + 8 + 4 + 8 + i] = 0xff;
            using (var b = new BinaryReader(new MemoryStream(saved))) Assert.Throws<InvalidDataException>(() => new ShuttleRecords().Read(b));
            read.Clear();
            Assert.That(Bytes(read), Is.EqualTo(Bytes(new ShuttleRecords())));
        }

        [Test]
        public void NextMonthBringsMoreCarsInSpringAndFewerInAutumn()
        {
            int Of(int month) => CrossingSeason.NextMonthPermille((int)GameCalendar.DaysFromCivil(2026, month, 10), null, false, null);
            Assert.That(Of(2), Is.GreaterThan(1_050), "March after February");
            Assert.That(Of(9), Is.LessThan(950), "October after September");
            Assert.That(CrossingSeason.NextMonthPermille((int)GameCalendar.DaysFromCivil(2026, 12, 31), null, false, null), Is.GreaterThan(0), "over the year's end");
        }
    }
}
