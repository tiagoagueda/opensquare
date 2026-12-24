using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The ridership map (#674): riders counted leg by leg in the day's
    /// statistics, kept in saves (format 2, format 1 still read), started again
    /// when a line's stops change; legs drawn as wide as their riders and
    /// coloured by crowding; lines sharing a street spread side by side.
    /// </summary>
    public class RidershipMapTests
    {
        static readonly long[] Stops = { 11, 12, 13, 12 };

        [Test]
        public void LegsCountTheLoadLeavingEachStop()
        {
            var book = new TransitStatsBook();
            book.Roll(10);
            int layout = LegLayouts.Key(Stops);
            book.RecordLeg(5, layout, 4, 0, new StopCall { Boarded = 30, Load = 30 }, 40);
            book.RecordLeg(5, layout, 4, 1, new StopCall { Boarded = 20, Alighted = 5, Load = 45, Denied = 3 }, 40);
            book.RecordLeg(5, layout, 4, 1, new StopCall { Boarded = 10, Load = 20 }, 40);
            // Those who came while it stood, boarding as it leaves: riders on the leg, not a call.
            book.RecordLeg(5, layout, 4, 1, new StopCall { Boarded = 4, Load = 24 }, 40, late: true);

            LineDayStats s = book.Line(5);
            Assert.That(s.LegCount, Is.EqualTo(4));
            Assert.That(s.LegRiders, Is.EqualTo(new[] { 30, 69, 0, 0 }));
            Assert.That(s.LegCalls, Is.EqualTo(new[] { 1, 2, 0, 0 }));
            Assert.That(s.LegCrowded, Is.EqualTo(new[] { 0, 1, 0, 0 }));
            Assert.That(s.LegLeftBehind, Is.EqualTo(new[] { 0, 3, 0, 0 }));
            Assert.That(s.LegPeakLoad[1], Is.EqualTo(45));
            Assert.That(s.LegPeakComfort[1], Is.EqualTo(40));

            // Out of range: nothing counted, nothing thrown.
            book.RecordLeg(5, layout, 4, 4, new StopCall { Load = 9 }, 40);
            book.RecordLeg(5, layout, 4, -1, new StopCall { Load = 9 }, 40);
            book.RecordLeg(6, layout, LineDayStats.MaxLegs + 1, 0, new StopCall { Load = 9 }, 40);
            Assert.That(s.LegRiders, Is.EqualTo(new[] { 30, 69, 0, 0 }));
            Assert.That(book.Line(6).LegCount, Is.EqualTo(0));

            LegRidership[] legs = Ridership.Legs(s, layout, 24);
            Assert.That(legs[1].Riders, Is.EqualTo(69 * 24), "real trips");
            Assert.That(legs[1].LeftBehind, Is.EqualTo(3 * 24));
            Assert.That(Ridership.Legs(s, layout + 1, 24), Is.Null, "counted over other stops");
        }

        [Test]
        public void ALineWhoseStopsChangeStartsItsLegsAgain()
        {
            var book = new TransitStatsBook();
            book.Roll(10);
            int before = LegLayouts.Key(Stops);
            book.RecordLeg(1, before, 4, 2, new StopCall { Load = 7 }, 40);
            int after = LegLayouts.Key(new long[] { 11, 14, 13, 14 });
            Assert.That(after, Is.Not.EqualTo(before));
            Assert.That(LegLayouts.Key(new long[] { 11, 12, 13 }), Is.Not.EqualTo(before), "a stop fewer");
            Assert.That(LegLayouts.Key(Stops), Is.EqualTo(before), "the same stops, the same key");

            book.RecordLeg(1, after, 4, 0, new StopCall { Load = 5 }, 40);
            LineDayStats s = book.Line(1);
            Assert.That(s.LegLayout, Is.EqualTo(after));
            Assert.That(s.LegRiders, Is.EqualTo(new[] { 5, 0, 0, 0 }), "the old leg's riders are gone");

            book.RecordLeg(1, after, 3, 0, new StopCall { Load = 5 }, 40);
            Assert.That(s.LegCount, Is.EqualTo(3));
        }

        [Test]
        public void LegsComeBackFromASaveAndOldSavesStartEmpty()
        {
            var book = new TransitStatsBook();
            book.Roll(10);
            int layout = LegLayouts.Key(Stops);
            book.RecordCall(2, 8, new StopCall { Boarded = 5, Load = 5 }, 10f, 40, 60, 500f);
            book.RecordLeg(2, layout, 4, 3, new StopCall { Boarded = 5, Load = 50, Denied = 2 }, 40);
            book.Roll(11);
            book.RecordLeg(2, layout, 4, 0, new StopCall { Load = 6 }, 40);

            var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) book.Write(w);
            byte[] bytes = stream.ToArray();
            Assert.That(bytes[0], Is.EqualTo(TransitStatsBook.SaveFormat));

            var back = new TransitStatsBook();
            using (var r = new BinaryReader(new MemoryStream(bytes))) back.Read(r);
            LineDayStats y = back.Yesterday[2];
            Assert.That(y.LegLayout, Is.EqualTo(layout));
            Assert.That(y.LegRiders, Is.EqualTo(new[] { 0, 0, 0, 50 }));
            Assert.That(y.LegLeftBehind, Is.EqualTo(new[] { 0, 0, 0, 2 }));
            Assert.That(y.LegCrowded, Is.EqualTo(new[] { 0, 0, 0, 1 }));
            Assert.That(y.LegPeakLoad[3], Is.EqualTo(50));
            Assert.That(back.Today[2].LegRiders, Is.EqualTo(new[] { 6, 0, 0, 0 }));
            var again = new MemoryStream();
            using (var w = new BinaryWriter(again, System.Text.Encoding.UTF8, true)) back.Write(w);
            Assert.That(again.ToArray(), Is.EqualTo(bytes), "written again, the same bytes");

            // Format 1, before legs: one line, read with no legs.
            var old = new MemoryStream();
            using (var w = new BinaryWriter(old, System.Text.Encoding.UTF8, true))
            {
                w.Write((byte)1);
                w.Write(10);
                w.Write(3);
                for (int split = 0; split < 2; split++)
                {
                    w.Write(13);
                    for (int i = 0; i < 13; i++) w.Write((long)i);
                }

                w.Write(1);
                w.Write(4);
                for (int i = 0; i < 7 * LineDayStats.Hours; i++) w.Write(i == LineDayStats.Hours + 8 ? 9 : 0);
                for (int i = 0; i < 3 * LineDayStats.Hours; i++) w.Write(0.0);
                w.Write(1.5);
                w.Write(2.5);
                w.Write(123L);
                w.Write(0);
            }

            var fromOld = new TransitStatsBook();
            using (var r = new BinaryReader(new MemoryStream(old.ToArray()))) fromOld.Read(r);
            Assert.That(fromOld.Today[4].Boardings[8], Is.EqualTo(9));
            Assert.That(fromOld.Today[4].FaresCents, Is.EqualTo(123));
            Assert.That(fromOld.Today[4].LegCount, Is.EqualTo(0), "no legs before format 2: they fill after a day");
            Assert.That(fromOld.TripsPerRider, Is.EqualTo(3));
        }

        [Test]
        public void AHostileLegCountIsRefused()
        {
            var book = new TransitStatsBook();
            book.Roll(10);
            book.RecordLeg(2, 77, 2, 0, new StopCall { Load = 5 }, 40);
            var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) book.Write(w);
            byte[] bytes = stream.ToArray();

            // The leg count sits just before the two legs' figures (6 ints each), the riders turned away (a long), the empty yesterday,
            // and the empty stops of today, yesterday and their averages (one int each, #1533).
            int legsAt = bytes.Length - 4 * 4 - 8 - 2 * 6 * 4 - 4;
            Assert.That(System.BitConverter.ToInt32(bytes, legsAt), Is.EqualTo(2));
            System.BitConverter.GetBytes(int.MaxValue).CopyTo(bytes, legsAt);
            Assert.Throws<InvalidDataException>(() => new TransitStatsBook().Read(new BinaryReader(new MemoryStream(bytes))));
            System.BitConverter.GetBytes(-1).CopyTo(bytes, legsAt);
            Assert.Throws<InvalidDataException>(() => new TransitStatsBook().Read(new BinaryReader(new MemoryStream(bytes))));
            bytes[0] = 3;
            Assert.Throws<InvalidDataException>(() => new TransitStatsBook().Read(new BinaryReader(new MemoryStream(bytes))), "a newer format");
        }

        [Test]
        public void CrowdingGoesFromTheLinesColourThroughAmberToRed()
        {
            Assert.That(Ridership.Crowding(10, 0, 100, 0), Is.EqualTo(0f));
            Assert.That(Ridership.Crowding(10, 5, 100, 0), Is.EqualTo(1f), "half the calls crowded: amber");
            Assert.That(Ridership.Crowding(10, 2, 100, 0), Is.EqualTo(0.4f).Within(1e-5));
            Assert.That(Ridership.Crowding(0, 0, 0, 0), Is.EqualTo(0f), "no calls");
            Assert.That(Ridership.Crowding(10, 0, 95, 5), Is.EqualTo(2f), "one in twenty left behind: red");
            Assert.That(Ridership.Crowding(10, 0, 1000, 1), Is.GreaterThan(1f).And.LessThan(1.1f), "any left behind is at least amber");

            Assert.That(Ridership.Step(0f), Is.EqualTo(0));
            Assert.That(Ridership.Step(0.5f), Is.EqualTo(1));
            Assert.That(Ridership.Step(1f), Is.EqualTo(2));
            Assert.That(Ridership.Step(2f), Is.EqualTo(Ridership.Steps - 1));
            Assert.That(Ridership.Step(9f), Is.EqualTo(Ridership.Steps - 1));

            const int line = 0x0000FF, amber = 0xFFAA00, red = 0xFF0000;
            Assert.That(Ridership.Colour(line, 0, amber, red), Is.EqualTo(line));
            Assert.That(Ridership.Colour(line, 2, amber, red), Is.EqualTo(amber));
            Assert.That(Ridership.Colour(line, 4, amber, red), Is.EqualTo(red));
            Assert.That(Ridership.Colour(line, 1, amber, red), Is.EqualTo(0x805580), "half way from blue to amber");
            Assert.That(Ridership.Colour(line, 3, amber, red), Is.EqualTo(0xFF5500));
        }

        [Test]
        public void ALegIsAsWideAsItsRiders()
        {
            Assert.That(Ridership.HalfWidth(0, 1000, 1f, 9f), Is.EqualTo(1f));
            Assert.That(Ridership.HalfWidth(1000, 1000, 1f, 9f), Is.EqualTo(9f));
            Assert.That(Ridership.HalfWidth(250, 1000, 1f, 9f), Is.EqualTo(5f).Within(1e-5), "by the square root");
            Assert.That(Ridership.HalfWidth(5000, 1000, 1f, 9f), Is.EqualTo(9f), "never wider than the widest");
            Assert.That(Ridership.HalfWidth(10, 0, 1f, 9f), Is.EqualTo(1f));
            Assert.That(Ridership.HalfWidth(400, 1000, 1f, 9f), Is.GreaterThan(Ridership.HalfWidth(100, 1000, 1f, 9f)));
        }

        [Test]
        public void LinesSharingAStreetLieSideBySide()
        {
            // Two lines along the same street (one each way along it), a third on a street of its own.
            var a = new List<(float x, float z)> { (0f, 0f), (40f, 0f), (80f, 0f) };
            var b = new List<(float x, float z)> { (80f, 0f), (40f, 0f), (0f, 0f) };
            var c = new List<(float x, float z)> { (0f, 200f), (40f, 200f) };
            var lines = new List<(IReadOnlyList<(float x, float z)> path, IReadOnlyList<float> halfWidths)>
            {
                (a, new[] { 2f, 2f }),
                (b, new[] { 3f, 3f }),
                (c, new[] { 2f }),
            };

            List<(float dx, float dz)[]> offsets = SharedStreets.Offsets(lines);
            Assert.That(offsets.Count, Is.EqualTo(3));
            Assert.That(offsets[2][0], Is.EqualTo((0f, 0f)), "alone on its street: not moved");
            for (int k = 0; k < 2; k++)
            {
                (float dx, float dz) first = offsets[0][k], second = offsets[1][1 - k];
                Assert.That(first.dx, Is.EqualTo(0f).Within(0.5f), "across an east-west street is north or south");
                float gap = System.Math.Abs(first.dz - second.dz);
                Assert.That(gap, Is.EqualTo(2f + 3f + SharedStreets.Gap).Within(0.05f), "centres apart by their half widths and the gap");
                Assert.That(System.Math.Sign(first.dz), Is.Not.EqualTo(System.Math.Sign(second.dz)), "one each side of the street's middle");
            }

            // Lines given in number order keep their sides wherever they meet.
            List<(float dx, float dz)[]> again = SharedStreets.Offsets(lines);
            Assert.That(again[0][0], Is.EqualTo(offsets[0][0]));
            Assert.That(SharedStreets.Offsets(null), Is.Empty);
        }
    }
}
