using NUnit.Framework;
using OpenSquare.Core.Rail;

namespace OpenSquare.Tests
{
    /// <summary>A tram-train's way by the railway's blocks (#1278): stretches of railway, and where it waits for them. Unity-free.</summary>
    public class TramTrainWayTests
    {
        const long S = TramTrainWay.Street, T = TramTrainWay.Turn;

        static TramTrainWay Way(params long[] steps)
        {
            var way = new TramTrainWay();
            foreach (long s in steps) way.Add(s);
            return way;
        }

        [Test]
        public void FromTheStreetItWaitsAtTheTurnOntoTheRailway()
        {
            TramTrainWay way = Way(S, T, S, T, 10, T, 11, T, 12);
            Assert.That(way.NextStretch(0, out int first, out int last), Is.True);
            Assert.That(first, Is.EqualTo(4));
            Assert.That(last, Is.EqualTo(8));
            Assert.That(way.Blocks(first, last), Is.EqualTo(new long[] { 10, 11, 12 }));
            Assert.That(way.Leaves(last), Is.False, "it stops on the railway");
            Assert.That(way.WaitBefore(first, 0), Is.EqualTo(3));
            Assert.That(way.WaitBefore(first, 2), Is.EqualTo(3));
            Assert.That(way.WaitBefore(first, 3), Is.EqualTo(-1), "on the turn: it is going in");
            Assert.That(way.OnRailway(4), Is.True);
            Assert.That(way.OnRailway(3), Is.False);
            Assert.That(way.OnRailway(2), Is.False);
            Assert.That(way.OnRailway(99), Is.False);
        }

        [Test]
        public void ItLeavesTheRailwayForTheStreetAndMayComeBack()
        {
            TramTrainWay way = Way(10, T, 11, T, S, T, S, T, 20);
            Assert.That(way.NextStretch(0, out int first, out int last), Is.True);
            Assert.That(way.Blocks(first, last), Is.EqualTo(new long[] { 10, 11 }), "only up to the street");
            Assert.That(way.Leaves(last), Is.True);
            Assert.That(way.WaitBefore(first, 0), Is.EqualTo(-1), "it set off on the railway");
            Assert.That(way.NextStretch(last + 1, out first, out last), Is.True);
            Assert.That(way.Blocks(first, last), Is.EqualTo(new long[] { 20 }));
            Assert.That(way.WaitBefore(first, 2), Is.EqualTo(7));
            Assert.That(Way(S, T, S).NextStretch(0, out _, out _), Is.False, "a way in the street asks nothing");
        }

        [Test]
        public void WhereSingleTramTrackLeadsToTheRailwayItWaitsBeforeThat()
        {
            var way = new TramTrainWay();
            way.Add(S);
            way.Add(T);
            way.Add(S, 5);
            way.Add(T);
            way.Add(S, 5);
            way.Add(T);
            way.Add(10);
            Assert.That(way.WaitBefore(6, 0), Is.EqualTo(1), "before the single track, where trams pass");
            Assert.That(way.WaitBefore(6, 2), Is.EqualTo(3), "in it already: at the next signal before the railway");
            Assert.That(way.WaitBefore(6, 4), Is.EqualTo(5));
        }

        /// <summary>#1310: its leg ends at a stop in the single track before the railway.</summary>
        [Test]
        public void AStopInSingleTrackIsWaitedForBeforeThatTrack()
        {
            var way = new TramTrainWay();
            way.Add(S);
            way.Add(T);
            way.Add(S);
            way.Add(T);
            way.Add(S, 5);
            way.Add(T);
            way.Add(S, 5);
            Assert.That(way.WaitBeforeEndSection(0), Is.EqualTo(3), "before the single track, where trams pass");
            Assert.That(way.WaitBeforeEndSection(2), Is.EqualTo(3));
            Assert.That(way.WaitBeforeEndSection(3), Is.EqualTo(-1), "on the turn into it: it is going in");
            Assert.That(way.WaitBeforeEndSection(4), Is.EqualTo(-1), "in it");
            Assert.That(way.SectionOf(4), Is.EqualTo(5));
            Assert.That(way.SectionOf(2), Is.EqualTo(-1));
            Assert.That(way.SectionOf(99), Is.EqualTo(-1));
            Assert.That(Way(S, T, S).WaitBeforeEndSection(0), Is.EqualTo(-1), "a stop where trams pass");

            var off = new TramTrainWay();
            off.Add(10);
            off.Add(T);
            off.Add(S, 5);
            Assert.That(off.WaitBeforeEndSection(0), Is.EqualTo(-1), "off the railway into the stop: nothing to wait for");
        }

        [Test]
        public void ABlockRunTwiceCountsOnce()
        {
            TramTrainWay way = Way(10, T, 11, T, 10);
            way.NextStretch(0, out int first, out int last);
            Assert.That(way.Blocks(first, last), Is.EqualTo(new long[] { 10, 11 }));
            way.Clear();
            Assert.That(way.Count, Is.Zero);
        }
    }
}
