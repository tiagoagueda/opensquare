using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Traffic;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Tram signals on single track (#1259 with #1263): the sections by traffic lane, the blocks defined
    /// for them, and the rules the traffic follows, with two trams on a line with a passing loop.
    /// </summary>
    public class TramBlockRulesTests
    {
        // Nodes 0..4 along a line, 100 m apart: single track 0-1-2 (lanes 0 and 1 of the lane network), a
        // passing loop 2-3 (lane 2 eastbound, lane 3 westbound), single track 3-4 (lane 4).
        static TramSingleTrack.Sections LoopLine() => TramSingleTrack.Find(new[]
        {
            new TramSingleTrack.Piece(0, 0, 1, true),
            new TramSingleTrack.Piece(1, 1, 2, true),
            new TramSingleTrack.Piece(2, 2, 3, false),
            new TramSingleTrack.Piece(3, 3, 2, false),
            new TramSingleTrack.Piece(4, 3, 4, true),
        });

        // The traffic lanes: both ways of each single track, one each way on the loop.
        //  0: 0→1   1: 1→0   2: 1→2   3: 2→1   4: 2→3 (loop east)   5: 3→2 (loop west)   6: 3→4   7: 4→3
        static readonly int[] RoadLaneOf = { 0, 0, 1, 1, 2, 3, 4, 4 };
        static readonly (int from, int to)[] Ends = { (0, 1), (1, 0), (1, 2), (2, 1), (2, 3), (3, 2), (3, 4), (4, 3) };
        const float LaneMetres = 100f;

        [Test]
        public void BothWaysOfASingleTrackAreOneSectionAndTheLoopIsNone()
        {
            TramBlockMap map = TramBlockMap.Of(LoopLine(), RoadLaneOf);
            Assert.That(map.Count, Is.EqualTo(2));
            int west = map.SectionOfLane(0), east = map.SectionOfLane(6);
            Assert.That(new[] { map.SectionOfLane(1), map.SectionOfLane(2), map.SectionOfLane(3) }, Is.All.EqualTo(west));
            Assert.That(map.SectionOfLane(7), Is.EqualTo(east));
            Assert.That(west, Is.Not.EqualTo(east));
            Assert.That(map.SectionOfLane(4), Is.EqualTo(-1), "trams pass on the loop");
            Assert.That(map.SectionOfLane(5), Is.EqualTo(-1));
            Assert.That(map.SectionOfLane(99), Is.EqualTo(-1));
            Assert.That(map.Ends(west), Is.EquivalentTo(new[] { 0, 2 }));
            Assert.That(map.Ends(east), Is.EquivalentTo(new[] { 3, 4 }));
            Assert.That(TramBlockMap.Of(TramSingleTrack.Find(new TramSingleTrack.Piece[0]), RoadLaneOf), Is.SameAs(TramBlockMap.None));
        }

        [Test]
        public void TheBlocksFollowTheSectionsAndKeepWhoIsInThem()
        {
            TramBlockMap map = TramBlockMap.Of(LoopLine(), RoadLaneOf);
            var blocks = new SingleTrackBlocks();
            blocks.Define(7, 2); // a section no longer there
            map.DefineIn(blocks);
            Assert.That(blocks.Count, Is.EqualTo(2));
            Assert.That(blocks.Has(7), Is.False);
            int east = map.SectionOfLane(6);
            Assert.That(blocks.EndAt(east, 3), Is.GreaterThanOrEqualTo(0));
            Assert.That(blocks.RequestAt(east, 1, 3, 10), Is.True);

            map.DefineIn(blocks); // the same network again (a rebuild that left the track as it was)
            Assert.That(blocks.Holds(east, 1), Is.True, "a rebuild keeps the tram that holds the section");
        }

        [Test]
        public void TheRulesEnterPassAndLeave()
        {
            Assert.That(TramBlockRules.Entering(-1, 3), Is.EqualTo(3), "from the loop onto single track");
            Assert.That(TramBlockRules.Entering(3, 3), Is.EqualTo(-1), "on along the same section");
            Assert.That(TramBlockRules.Entering(3, -1), Is.EqualTo(-1), "off it");
            Assert.That(TramBlockRules.Entering(2, 3), Is.EqualTo(3), "from one section straight into another");

            Assert.That(TramBlockRules.Follow(passed: false, onSection: false, tailWithin: false, goingIn: true), Is.EqualTo(TramBlockRules.Hold.Keep));
            Assert.That(TramBlockRules.Follow(false, true, true, false), Is.EqualTo(TramBlockRules.Hold.Passed));
            Assert.That(TramBlockRules.Follow(true, true, true, false), Is.EqualTo(TramBlockRules.Hold.Keep));
            Assert.That(TramBlockRules.Follow(true, false, true, false), Is.EqualTo(TramBlockRules.Hold.Keep), "its tail still on it");
            Assert.That(TramBlockRules.Follow(true, false, false, false), Is.EqualTo(TramBlockRules.Hold.Leave));
            Assert.That(TramBlockRules.Follow(false, false, false, false), Is.EqualTo(TramBlockRules.Hold.Leave), "let in, then went another way");

            // A 30 m tram 10 m onto the loop, the single track behind it.
            Assert.That(TramBlockRules.TailWithin(5, -1, 10f, 30f, new[] { 5 }, new[] { 100f }), Is.True);
            Assert.That(TramBlockRules.TailWithin(5, -1, 31f, 30f, new[] { 5 }, new[] { 100f }), Is.False);
            Assert.That(TramBlockRules.TailWithin(5, -1, 10f, 30f, new[] { -1, 5 }, new[] { 25f, 100f }), Is.False, "the turn behind it is longer than the rest of it");
            Assert.That(TramBlockRules.TailWithin(5, -1, 10f, 30f, new int[0], new float[0]), Is.False, "its trip began here");
            Assert.That(TramBlockRules.ParkedTooLong(100, 100 + TramBlockRules.ParkedTicks), Is.False);
            Assert.That(TramBlockRules.ParkedTooLong(100, 101 + TramBlockRules.ParkedTicks), Is.True);
        }

        /// <summary>A tram on its way along traffic lanes, moved a metre a tick, the way the traffic holds it.</summary>
        sealed class Tram
        {
            public int Id;
            public int[] Lanes;
            public int Step;
            public float Along;
            public float Length = 30f;
            public int WaitedTicks;
            public bool Done;
        }

        /// <summary>One tick of the traffic's rules (TrafficSim.TramBlocks.cs) for each tram in id order, then each moves if it may.</summary>
        static void Tick(List<Tram> trams, TramBlockMap map, SingleTrackBlocks blocks, ulong tick, (int from, int to)[] ends)
        {
            var held = new List<int>();
            foreach (Tram t in trams)
            {
                if (t.Done) continue;
                int here = map.SectionOfLane(t.Lanes[t.Step]);
                var behindSections = new List<int>();
                var behindLengths = new List<float>();
                for (int s = t.Step - 1; s >= 0; s--)
                {
                    behindSections.Add(map.SectionOfLane(t.Lanes[s]));
                    behindLengths.Add(LaneMetres);
                }

                bool atEnd = t.Along >= LaneMetres && t.Step + 1 < t.Lanes.Length;
                int goingInto = atEnd ? TramBlockRules.Entering(here, map.SectionOfLane(t.Lanes[t.Step + 1])) : -1;
                blocks.BlocksOf(t.Id, held);
                foreach (int b in held)
                {
                    bool tail = TramBlockRules.TailWithin(b, here, t.Along, t.Length, behindSections, behindLengths);
                    switch (TramBlockRules.Follow(blocks.HasPassed(b, t.Id), here == b, tail, goingInto == b))
                    {
                        case TramBlockRules.Hold.Passed: blocks.Passed(b, t.Id); break;
                        case TramBlockRules.Hold.Leave: blocks.Leave(b, t.Id); break;
                    }
                }

                if (here >= 0 && !blocks.Holds(here, t.Id)) blocks.Occupy(here, t.Id, 0); // found on it (it set off there)
                if (goingInto >= 0 && !blocks.Holds(goingInto, t.Id)) blocks.RequestAt(goingInto, t.Id, ends[t.Lanes[t.Step]].to, tick);
            }

            foreach (Tram t in trams)
            {
                if (t.Done) continue;
                if (t.Along < LaneMetres)
                {
                    t.Along += 1f;
                    continue;
                }

                if (t.Step + 1 >= t.Lanes.Length)
                {
                    t.Done = true;
                    blocks.Forget(t.Id);
                    continue;
                }

                int into = TramBlockRules.Entering(map.SectionOfLane(t.Lanes[t.Step]), map.SectionOfLane(t.Lanes[t.Step + 1]));
                if (into >= 0 && !blocks.Holds(into, t.Id))
                {
                    t.WaitedTicks++; // at its signal
                    continue;
                }

                t.Step++;
                t.Along = 1f;
            }
        }

        [Test]
        public void TwoTramsOnASingleLineWithAPassingLoopOneWaitsThenGoes()
        {
            TramBlockMap map = TramBlockMap.Of(LoopLine(), RoadLaneOf);
            var blocks = new SingleTrackBlocks();
            map.DefineIn(blocks);
            int east = map.SectionOfLane(6);

            // East on the loop towards the single track 3-4, while the other comes west off it, both at the start of their lanes.
            var eastbound = new Tram { Id = 1, Lanes = new[] { 4, 6 } };
            var westbound = new Tram { Id = 2, Lanes = new[] { 7, 5, 3, 1 } };
            var trams = new List<Tram> { eastbound, westbound };
            bool bothOnIt = false, eastboundWasHeldThere = false;
            for (ulong tick = 1; tick < 2000 && !(eastbound.Done && westbound.Done); tick++)
            {
                Tick(trams, map, blocks, tick, Ends);
                bool eastOn = map.SectionOfLane(eastbound.Lanes[eastbound.Step]) == east && !eastbound.Done;
                bool westTail = !westbound.Done && TramBlockRules.TailWithin(east, map.SectionOfLane(westbound.Lanes[westbound.Step]), westbound.Along, westbound.Length,
                    westbound.Step > 0 ? new[] { map.SectionOfLane(westbound.Lanes[westbound.Step - 1]) } : new int[0], new[] { LaneMetres });
                bothOnIt |= eastOn && westTail;
                eastboundWasHeldThere |= eastbound.Step == 0 && eastbound.WaitedTicks > 0 && blocks.IsCalled(east, blocks.EndAt(east, 3));
            }

            Assert.That(eastbound.Done && westbound.Done, Is.True, "both got through");
            Assert.That(bothOnIt, Is.False, "never both on the single track");
            Assert.That(eastbound.WaitedTicks, Is.InRange(25, 40), "held at the signal until the other's tail was off the single track (its 30 m)");
            Assert.That(eastboundWasHeldThere, Is.True, "its call lamp lit while it waited");
            Assert.That(westbound.WaitedTicks, Is.EqualTo(0), "the loop let the other by");
            Assert.That(blocks.Occupants(east), Is.EqualTo(0));
            Assert.That(blocks.Occupants(map.SectionOfLane(0)), Is.EqualTo(0));
        }

        [Test]
        public void TheFirstToAskGoesAndTheOtherEndWaits()
        {
            // Double track 0-1, single track 1-2, double track 2-3; traffic lanes 0: 0→1, 1: 1→0, 2: 1→2, 3: 2→1, 4: 2→3, 5: 3→2.
            TramSingleTrack.Sections sections = TramSingleTrack.Find(new[]
            {
                new TramSingleTrack.Piece(0, 0, 1, false), new TramSingleTrack.Piece(1, 1, 0, false),
                new TramSingleTrack.Piece(2, 1, 2, true),
                new TramSingleTrack.Piece(3, 2, 3, false), new TramSingleTrack.Piece(4, 3, 2, false),
            });
            TramBlockMap map = TramBlockMap.Of(sections, new[] { 0, 1, 2, 2, 3, 4 });
            (int, int)[] ends = { (0, 1), (1, 0), (1, 2), (2, 1), (2, 3), (3, 2) };
            var blocks = new SingleTrackBlocks();
            map.DefineIn(blocks);
            int single = map.SectionOfLane(2);
            Assert.That(single, Is.GreaterThanOrEqualTo(0));

            // Both come to the single track from either end; the eastbound one is 10 m nearer its signal.
            var eastbound = new Tram { Id = 7, Lanes = new[] { 0, 2, 4 }, Along = 10f };
            var westbound = new Tram { Id = 3, Lanes = new[] { 5, 3, 1 } };
            var trams = new List<Tram> { westbound, eastbound };
            for (ulong tick = 1; tick < 2000 && !(eastbound.Done && westbound.Done); tick++)
            {
                Tick(trams, map, blocks, tick, ends);
                bool eastOn = !eastbound.Done && eastbound.Step == 1;
                bool westOn = !westbound.Done && westbound.Step == 1;
                Assert.That(eastOn && westOn, Is.False, $"never both on the single track (tick {tick})");
            }

            Assert.That(eastbound.Done && westbound.Done, Is.True);
            Assert.That(eastbound.WaitedTicks, Is.EqualTo(0), "the first to ask goes");
            Assert.That(westbound.WaitedTicks, Is.GreaterThan(100), "the other waits for the whole single track and the tail");
            Assert.That(blocks.Occupants(single) + blocks.Waiting(single), Is.EqualTo(0));
        }

        [Test]
        public void ABlockSavedWithAFoundTramLoadsTheSame()
        {
            var blocks = new SingleTrackBlocks();
            blocks.Define(0, new[] { 3, 4 });
            blocks.Occupy(0, 9, 1);
            Assert.That(blocks.HasPassed(0, 9), Is.True);
            Assert.That(blocks.Hand(0, 9, 12), Is.True, "its next trip takes the hold");
            Assert.That(blocks.Holds(0, 9), Is.False);
            Assert.That(blocks.RequestAt(0, 20, 3, 5), Is.False, "the other end waits");

            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true)) blocks.Write(w);
            stream.Position = 0;
            var loaded = new SingleTrackBlocks();
            using (var r = new BinaryReader(stream)) loaded.Read(r, SingleTrackBlocks.SaveVersion);
            Assert.That(loaded.Holds(0, 12) && loaded.HasPassed(0, 12), Is.True);
            Assert.That(loaded.IsCalled(0, 0), Is.True);
            var holdings = new List<(int block, int tram)>();
            loaded.HoldingsInto(holdings);
            Assert.That(holdings, Is.EqualTo(new List<(int, int)> { (0, 12) }));
        }
    }
}
