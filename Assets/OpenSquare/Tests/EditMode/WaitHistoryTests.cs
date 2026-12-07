using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Traffic;

namespace OpenSquare.Tests
{
    /// <summary>Each road's wait at a junction hour by hour over the last few days, and its save (issue #411). Plain .NET.</summary>
    public sealed class WaitHistoryTests
    {
        const int Hours = WaitHistory<int>.Hours;
        static readonly long Second = SimConstants.TicksPerSecond;

        static (double[] seconds, int[] vehicles) Series(WaitHistory<int> history, int junction, int road)
        {
            var seconds = new double[Hours];
            var vehicles = new int[Hours];
            Assert.That(history.Series(junction, road, seconds, vehicles), Is.True, "road " + road);
            return (seconds, vehicles);
        }

        [Test]
        public void DrainingHandsOverWhatCameSinceAndKeepsTheTotals()
        {
            var waits = new ApproachWaits(3);
            waits.Record(2, 10 * Second);
            waits.Record(0, 4 * Second);
            waits.Record(2, 20 * Second);
            var drained = new List<(int lane, long ticks, int count)>();
            waits.Drain((lane, ticks, count) => drained.Add((lane, ticks, count)));
            Assert.That(drained, Is.EqualTo(new List<(int, long, int)> { (2, 30 * Second, 2), (0, 4 * Second, 1) }));
            Assert.That(waits.HasNew, Is.False);

            drained.Clear();
            waits.Drain((lane, ticks, count) => drained.Add((lane, ticks, count)));
            Assert.That(drained, Is.Empty, "nothing new");
            Assert.That(waits.At(2), Is.EqualTo((2, 15f)), "the totals stay for the card");
        }

        [Test]
        public void EachHourKeepsItsMeanWaitAndTheNewestIsLast()
        {
            var history = new WaitHistory<int>();
            history.Add(1, 10, 100, 30 * Second, 2);
            history.Add(1, 10, 100, 0, 1);
            history.Add(1, 11, 101, 60 * Second, 1);
            Assert.That(history.NewestHour, Is.EqualTo(101));

            (double[] seconds, int[] vehicles) = Series(history, 1, 10);
            Assert.That(seconds[Hours - 2], Is.EqualTo(10.0).Within(1e-9), "30 s over three vehicles, an hour ago");
            Assert.That(vehicles[Hours - 2], Is.EqualTo(3));
            Assert.That(double.IsNaN(seconds[Hours - 1]), Is.True, "nobody came this hour");
            Assert.That(vehicles[Hours - 1], Is.Zero);
            Assert.That(Series(history, 1, 11).seconds[Hours - 1], Is.EqualTo(60.0).Within(1e-9));
            Assert.That(history.Has(2, 10), Is.False, "another junction");
            Assert.That(history.Series(2, 10, new double[Hours], null), Is.False);
        }

        [Test]
        public void AnHourFallsOutAfterTheWindowAndAQuietRoadIsForgotten()
        {
            var history = new WaitHistory<int>();
            history.Add(1, 10, 0, 5 * Second, 1);
            history.Add(1, 11, 0, 5 * Second, 1);
            history.Add(1, 11, Hours - 1, 7 * Second, 1);
            Assert.That(Series(history, 1, 10).vehicles[0], Is.EqualTo(1), "hour 0 is the oldest kept");

            history.Advance(Hours);
            Assert.That(history.Has(1, 10), Is.False, "nobody along it for the whole window");
            (double[] seconds, int[] vehicles) = Series(history, 1, 11);
            Assert.That(vehicles[Hours - 2], Is.EqualTo(1));
            Assert.That(vehicles[Hours - 1], Is.Zero, "the new hour starts empty, not with hour 0's vehicles");
            Assert.That(seconds[Hours - 2], Is.EqualTo(7.0).Within(1e-9));

            history.Advance(10 * Hours);
            Assert.That(history.Approaches, Is.Empty, "a long gap empties it");
        }

        [Test]
        public void AnHourBeforeTheNewestCountsInTheNewestAndGoneRoadsAreDropped()
        {
            var history = new WaitHistory<int>();
            history.Add(1, 10, 50, 2 * Second, 1);
            history.Add(1, 10, 40, 4 * Second, 1);
            Assert.That(Series(history, 1, 10).vehicles[Hours - 1], Is.EqualTo(2));

            history.Add(2, 20, 50, Second, 1);
            history.Keep(key => key != 20);
            Assert.That(history.Has(2, 20), Is.False);
            Assert.That(history.Has(1, 10), Is.True);
            history.Keep(key => key != 1);
            Assert.That(history.Approaches, Is.Empty, "the junction itself is gone");
        }

        [Test]
        public void ItReadsBackAsItWasAndGoesOnTheSame()
        {
            var history = new WaitHistory<int>();
            history.Add(1, 10, 200, 12 * Second, 3);
            history.Add(1, 11, 230, 9 * Second, 1);
            history.Add(2, 10, 250, 1, 1);
            history.Add(2, 12, 251, 40 * Second, 2);

            var copy = new WaitHistory<int>();
            using (var stream = new MemoryStream())
            {
                var order = new List<(int, int)> { (1, 10), (1, 11), (2, 10), (2, 12) };
                using (var w = new BinaryWriter(stream, Encoding.UTF8, true)) history.Write(w, order, key => w.Write(key));
                stream.Position = 0;
                using var r = new BinaryReader(stream);
                copy.Read(r, () => (true, r.ReadInt32()));
                Assert.That(stream.Position, Is.EqualTo(stream.Length), "read to the end");
            }

            Assert.That(copy.NewestHour, Is.EqualTo(history.NewestHour));
            Assert.That(copy.Approaches.Count, Is.EqualTo(4));
            history.Add(1, 10, 260, 6 * Second, 2);
            copy.Add(1, 10, 260, 6 * Second, 2);
            history.Advance(275);
            copy.Advance(275);
            foreach ((int junction, int road) in new[] { (1, 10), (1, 11), (2, 10), (2, 12) })
            {
                (double[] a, int[] av) = Series(history, junction, road);
                (double[] b, int[] bv) = Series(copy, junction, road);
                Assert.That(bv, Is.EqualTo(av), $"vehicles, {junction}/{road}");
                Assert.That(b, Is.EqualTo(a), $"waits, {junction}/{road}");
            }
        }

        [Test]
        public void ARoadOrJunctionGoneWhenLoadingIsDroppedAndTheRestRead()
        {
            var history = new WaitHistory<int>();
            history.Add(1, 10, 5, Second, 1);
            history.Add(1, 11, 5, 3 * Second, 1);
            history.Add(3, 12, 5, 3 * Second, 1);
            var copy = new WaitHistory<int>();
            using (var stream = new MemoryStream())
            {
                using (var w = new BinaryWriter(stream, Encoding.UTF8, true))
                {
                    history.Write(w, new List<(int, int)> { (1, 10), (1, 11), (3, 12) }, key => w.Write(key));
                }

                stream.Position = 0;
                using var r = new BinaryReader(stream);
                copy.Read(r, () =>
                {
                    int key = r.ReadInt32();
                    return (key != 10 && key != 3, key);
                });
            }

            Assert.That(copy.Has(1, 10), Is.False, "its road is gone");
            Assert.That(copy.Has(3, 12), Is.False, "its junction is gone");
            Assert.That(Series(copy, 1, 11).seconds[Hours - 1], Is.EqualTo(3.0).Within(1e-9));
        }

        [Test]
        public void ADamagedCountIsRefused()
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                w.Write(10L);
                w.Write(int.MaxValue);
            }

            stream.Position = 0;
            using var r = new BinaryReader(stream);
            Assert.Throws<InvalidDataException>(() => new WaitHistory<int>().Read(r, () => (true, r.ReadInt32())));
        }
    }
}
