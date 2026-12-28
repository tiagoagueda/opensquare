using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Freight;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Which of a terminal's tracks each of its trains stands on (#1760, <see cref="TerminalStands"/>): one train a track, the
    /// divided ones, those that wait, whole tracks out of their pieces (<see cref="YardTracks"/>), and the lorry ramp in line.
    /// </summary>
    public class TerminalStandsTests
    {
        const FreightTrackRole Loading = FreightTrackRole.Loading;

        [TearDown]
        public void TearDown() => FreightFixtures.ResetRules();

        static TerminalTrack Track(long id, float metres, FreightTrackRole role = Loading, bool place = true, bool ramp = false, uint classes = 0) =>
            new TerminalTrack { Segment = id, Track = id, Role = role, Length = metres + FreightTrackRules.Current.BufferClearance, HasPlace = place, HasRamp = ramp, Classes = classes };

        static List<StandTrack> Tracks(params TerminalTrack[] tracks)
        {
            var t = new TerminalModel { GateLanes = 1, Connected = true };
            t.Tracks.AddRange(tracks);
            return TerminalStands.Tracks(t, null);
        }

        static long[] Work(List<StandTrack> tracks, float train, params long[] taken) =>
            TerminalStands.Work(tracks, train, false, StockClass.None, i => !taken.Contains(tracks[i].Id))?.Select(i => tracks[i].Id).ToArray();

        static long Wait(List<StandTrack> tracks, float train, params long[] taken)
        {
            int i = TerminalStands.Wait(tracks, train, k => !taken.Contains(tracks[k].Id));
            return i < 0 ? 0 : tracks[i].Id;
        }

        [Test]
        public void EachTrainHasTheShortestTrackThatHoldsIt()
        {
            List<StandTrack> tracks = Tracks(Track(1, 600f), Track(2, 300f), Track(3, 400f), Track(4, 300f));
            Assert.That(Work(tracks, 300f), Is.EqualTo(new long[] { 2 }), "the first of two alike");
            Assert.That(Work(tracks, 300f, 2), Is.EqualTo(new long[] { 4 }));
            Assert.That(Work(tracks, 300f, 2, 4), Is.EqualTo(new long[] { 3 }));
            Assert.That(Work(tracks, 300f, 2, 4, 3), Is.EqualTo(new long[] { 1 }));
            Assert.That(Work(tracks, 300f, 1, 2, 3, 4), Is.Null, "a train more waits");
            Assert.That(TerminalStands.Count(tracks, 300f, false), Is.EqualTo(4), "one on a track, however long it is");
        }

        [Test]
        public void ATrainThatFitsATrackIsNotDividedWhileThatOneIsTaken()
        {
            List<StandTrack> tracks = Tracks(Track(1, 400f), Track(2, 250f), Track(3, 250f));
            Assert.That(Work(tracks, 380f, 1), Is.Null);
            Assert.That(TerminalStands.Count(tracks, 380f, false), Is.EqualTo(1));
        }

        [Test]
        public void ALongTrainIsDividedOverTheFewestTracksTheLongestFirst()
        {
            List<StandTrack> tracks = Tracks(Track(1, 200f), Track(2, 300f), Track(3, 250f), Track(4, 100f), Track(5, 280f));
            Assert.That(Work(tracks, 560f), Is.EqualTo(new long[] { 2, 5 }));
            Assert.That(Work(tracks, 560f, 2), Is.EqualTo(new long[] { 5, 3, 1 }), "of the free ones");
            Assert.That(Work(tracks, 560f, 2, 5, 3), Is.Null, "300 m are not enough");
            Assert.That(Work(tracks, 5_000f), Is.EqualTo(new long[] { 2, 5, 3, 1, 4 }), "one that came in before the tracks changed: over them all");
            Assert.That(Work(tracks, 5_000f, 4), Is.Null);
            Assert.That(TerminalStands.Count(tracks, 560f, false), Is.EqualTo(1));
        }

        [Test]
        public void ATrainMadeLongerKeepsTheTrackItIsOn()
        {
            List<StandTrack> tracks = Tracks(Track(1, 200f), Track(2, 300f), Track(3, 250f));
            Assert.That(TerminalStands.Divided(tracks, 420f, false, _ => true, 0), Is.EqualTo(new[] { 0, 1 }));
        }

        [Test]
        public void ItWaitsOnArrivalTracksFirstAndNeverDivided()
        {
            List<StandTrack> tracks = Tracks(Track(1, 400f), Track(2, 400f, FreightTrackRole.Departure, false), Track(3, 400f, Loading, false),
                Track(4, 400f, FreightTrackRole.Holding, false), Track(5, 500f, FreightTrackRole.Arrival, false), Track(6, 400f, FreightTrackRole.Arrival, false),
                Track(7, 200f, FreightTrackRole.Arrival, false), Track(8, 400f, FreightTrackRole.Bowl, false));
            Assert.That(tracks.Select(t => t.Id), Is.EqualTo(new long[] { 1, 2, 3, 4, 5, 6, 7 }), "no train stands on a sorting track");
            var taken = new List<long>();
            foreach (long next in new long[] { 6, 5, 4, 3, 2, 0 })
            {
                Assert.That(Wait(tracks, 380f, taken.ToArray()), Is.EqualTo(next));
                taken.Add(next);
            }

            Assert.That(TerminalStands.Count(tracks, 380f, false), Is.EqualTo(6));
            Assert.That(TerminalStands.Count(tracks, 380f, true), Is.Zero, "no ramp, no rolling road");
        }

        [Test]
        public void ATrackWithPlacesForItsGoodsComesFirst()
        {
            uint bulk = 1u << (int)StockClass.Bulk, box = 1u << (int)StockClass.Box;
            List<StandTrack> tracks = Tracks(Track(1, 300f, classes: box), Track(2, 600f, classes: bulk), Track(3, 400f, classes: bulk));
            long For(StockClass stock, params long[] taken) => tracks[TerminalStands.Work(tracks, 250f, false, stock, i => !taken.Contains(tracks[i].Id))[0]].Id;
            Assert.That(For(StockClass.Bulk), Is.EqualTo(3));
            Assert.That(For(StockClass.Bulk, 3), Is.EqualTo(2));
            Assert.That(For(StockClass.Bulk, 2, 3), Is.EqualTo(1), "any rather than none: all its places work for all its trains");
            Assert.That(For(StockClass.Box), Is.EqualTo(1));
        }

        [Test]
        public void GoodsAndLorryTrainsShareATrackWithBoth()
        {
            FreightTrackRules.Set(null);
            var t = new TerminalModel { GateLanes = 1, Connected = true, RampConnected = true };
            t.Tracks.Add(new TerminalTrack { Segment = 1, Track = 1, Role = Loading, Length = 430f, HasPlace = true, HasRamp = true, RampMetres = 30f });
            t.Tracks.Add(new TerminalTrack { Segment = 2, Track = 2, Role = Loading, Length = 430f, HasRamp = true, RampMetres = 30f });
            t.Tracks.Add(new TerminalTrack { Segment = 3, Track = 3, Role = Loading, Length = 430f, HasPlace = true });
            List<StandTrack> tracks = TerminalStands.Tracks(t, null);
            Assert.That(tracks.Select(k => k.Metres), Is.EqualTo(new[] { 400f, 400f, 430f - FreightTrackRules.Current.BufferClearance }), "the train stands in line with the ramp, short of it");
            Assert.That(tracks.Count(k => k.Works(true)), Is.EqualTo(2));
            Assert.That(tracks.Count(k => k.Works(false)), Is.EqualTo(2));
            Assert.That(tracks.Exists(k => k.Waits), Is.False, "a ramp's track is no waiting track");
            Assert.That(t.RollingRoadFigures(null, 20f, 20f).UsableMetres, Is.EqualTo(800f));
        }

        [Test]
        public void ItsTrainsAreCountedAsTheyStand()
        {
            var t = new TerminalModel { GateLanes = 1, Connected = true };
            for (int i = 1; i <= 4; i++) t.Tracks.Add(Track(i, 120f));
            Assert.That(t.Holds(null, 300f), Is.EqualTo(1), "divided over three, one is left");
            Assert.That(t.Holds(null, 100f), Is.EqualTo(4));
            Assert.That(t.Holds(null, 60f), Is.EqualTo(4), "not two on a track");
            Assert.That(t.Holds(null, 0f), Is.Zero);
            Assert.That(t.Holds(null, 500f), Is.Zero, "it hangs out over the points");
            t.Tracks.RemoveAll(k => true);
            t.Tracks.Add(Track(9, 500f, FreightTrackRole.Arrival, false));
            Assert.That(t.Holds(null, 100f), Is.Zero, "nobody waits where nothing is worked");
        }

        [Test]
        public void ATrackNoTrainWaitsOnIsNoRoomForOne()
        {
            var t = new TerminalModel { GateLanes = 1, Connected = true };
            t.Tracks.Add(Track(1, 400f));
            t.Tracks.Add(new TerminalTrack { Segment = 2, Track = 2, Role = Loading, Length = 440f, HasRamp = true, RampMetres = 30f });
            foreach (long id in new long[] { 3, 4 }) t.Tracks.Add(new TerminalTrack { Segment = id, Track = 3, Role = FreightTrackRole.Arrival, Length = 300f });
            TerminalTrack Arrival() => t.Tracks[2];
            (int goods, int lorries) Held() => (t.Holds(null, 350f), t.Holds(null, 350f, true));
            Assert.That(Held(), Is.EqualTo((2, 2)), "nobody has looked yet");
            Assert.That(TerminalModel.BarOf(Arrival()), Is.EqualTo(WaitBar.Unknown));

            t.SetBars(false, new Dictionary<long, WaitBar> { [3] = WaitBar.LeadsNowhere, [4] = WaitBar.LeadsNowhere });
            Assert.That(Held(), Is.EqualTo((1, 2)), "it leads on to the ramp, not to the pad");
            t.SetBars(true, new Dictionary<long, WaitBar> { [3] = WaitBar.None, [4] = WaitBar.None });
            Assert.That(Held(), Is.EqualTo((1, 2)));
            Assert.That(TerminalModel.BarOf(Arrival()), Is.EqualTo(WaitBar.None), "one of the two waits there: nothing to say");
            t.SetBars(true, new Dictionary<long, WaitBar> { [3] = WaitBar.ShutsIn, [4] = WaitBar.ShutsIn });
            Assert.That(Held(), Is.EqualTo((1, 1)));
            Assert.That(TerminalStands.Reason(TerminalModel.BarOf(Arrival())), Does.Contain("does not lead on"));
            t.SetBars(false, null);
            Assert.That(Held(), Is.EqualTo((1, 1)), "nothing found leaves it as it was");
            Assert.That(TerminalStands.Reason(WaitBar.None) ?? TerminalStands.Reason(WaitBar.Unknown), Is.Null);
        }

        [Test]
        public void TrainsForSeveralTracksAreNoShorterForOneNobodyWaitsOn()
        {
            var t = new TerminalModel { GateLanes = 1, Connected = true };
            t.Tracks.Add(Track(1, 600f));
            t.Tracks.Add(new TerminalTrack { Segment = 2, Track = 2, Role = FreightTrackRole.Arrival, Length = 400f });
            float one = TerminalStands.MetresFor(TerminalStands.Tracks(t, null), 1), two = TerminalStands.MetresFor(TerminalStands.Tracks(t, null), 2);
            Assert.That(two, Is.LessThan(one).And.GreaterThan(300f), "both fit on the shorter");
            Assert.That(t.Holds(null, two), Is.EqualTo(2));
            t.SetBars(false, new Dictionary<long, WaitBar> { [2] = WaitBar.ShutsIn });
            Assert.That(TerminalStands.MetresFor(TerminalStands.Tracks(t, null), 2), Is.EqualTo(one), "a trip's trains go by the same count");
            Assert.That(t.Holds(null, one), Is.EqualTo(1));
        }

        // ---- whole tracks -----------------------------------------------------------------

        static YardArc Arc(long id, long a, long b, FreightTrackRole role = Loading) => new YardArc { Segment = id, Start = a, End = b, Role = role, Freight = true };

        [Test]
        public void PiecesThatRunOnAreOneTrackAndPointsPartThem()
        {
            // 1 - 2 - 3 -(points at 4, a lead joins)- 4 - 5
            var yard = new YardTracks(new[] { Arc(12, 1, 2), Arc(11, 3, 2), Arc(13, 3, 4), Arc(14, 4, 5), Arc(20, 4, 9, FreightTrackRole.None) });
            foreach (long piece in new long[] { 11, 12, 13 }) Assert.That(yard.TrackOf(piece), Is.EqualTo(11));
            Assert.That(yard.TrackOf(14), Is.EqualTo(14), "a train on it stands on no points");
            Assert.That(yard.TrackOf(20), Is.EqualTo(20));
            Assert.That(yard.TrackOf(99), Is.Zero);
            Assert.That(new YardTracks(new[] { Arc(1, 1, 2), Arc(2, 2, 3), Arc(3, 3, 1) }).TrackOf(2), Is.EqualTo(1), "round in a circle");

            var t = new TerminalModel { GateLanes = 1, Connected = true };
            foreach (long id in new long[] { 11, 12, 13 })
            {
                Assert.That(yard.TryArc(id, out YardArc arc), Is.True);
                t.Tracks.Add(new TerminalTrack { Segment = id, Track = yard.TrackOf(id), Start = arc.Start, End = arc.End, Role = Loading, Length = 100f, HasPlace = id == 13 });
            }

            StandTrack track = TerminalStands.Tracks(t, null).Single();
            Assert.That(track.Id, Is.EqualTo(11));
            Assert.That(track.Metres, Is.EqualTo(300f - FreightTrackRules.Current.BufferClearance), "all of it, one buffer stop off");
            Assert.That(track.Pieces.Select(p => (p.Segment, p.Along)), Is.EqualTo(new[] { (12L, true), (11L, false), (13L, true) }), "from one end to the other");
            Assert.That(t.Figures(null, 20f, 20f).UsableMetres, Is.EqualTo(track.Metres));
        }

        [Test]
        public void OnlyATrackWithNoWayRoundItShutsTheLine()
        {
            var none = FreightTrackRole.None;
            var ends = new HashSet<long> { 1, 9 };
            // The edge at 1, a station at 9, the loading track between.
            Assert.That(new YardTracks(new[] { Arc(1, 1, 2, none), Arc(2, 2, 3), Arc(3, 3, 9, none) }).CutsLine(2, ends), Is.True);
            // In a loop: the others go by the other track.
            Assert.That(new YardTracks(new[] { Arc(1, 1, 2, none), Arc(2, 2, 3), Arc(4, 2, 3, none), Arc(3, 3, 9, none) }).CutsLine(2, ends), Is.False);
            // A siding off the line, with a buffer stop, or with a stub beyond it where nobody goes.
            var siding = new YardTracks(new[] { Arc(1, 1, 2, none), Arc(3, 2, 9, none), Arc(2, 2, 5), Arc(6, 5, 6, none) });
            Assert.That(siding.CutsLine(2, ends), Is.False);
            Assert.That(siding.CutsLine(2, new HashSet<long> { 1, 9, 6 }), Is.True, "with another terminal there it is on the way");
            // Two pieces, one with the place: the whole track counts.
            Assert.That(new YardTracks(new[] { Arc(1, 1, 2, none), Arc(2, 2, 3), Arc(4, 3, 4), Arc(3, 4, 9, none) }).CutsLine(4, ends), Is.True);
            Assert.That(siding.CutsLine(99, ends), Is.False);
        }

        // ---- divided trains ---------------------------------------------------------------

        [Test]
        public void ADividedTrainIsPartedBetweenItsWagons()
        {
            // A 20 m locomotive and 20 wagons of 14.5 m on 120, 120 and 120 m.
            List<float> cuts = TrainRakes.Cuts(310f, 20f, 14.5f, new[] { 120f, 120f, 120f });
            Assert.That(cuts, Is.EqualTo(new[] { 0f, 107f, 223f, 310f }).Within(1e-3));
            Assert.That(TrainRakes.Cuts(310f, 20f, 14.5f, new[] { 400f }), Is.EqualTo(new[] { 0f, 310f }));
            Assert.That(TrainRakes.Cuts(310f, 20f, 14.5f, new[] { 120f, 5f, 400f }), Is.EqualTo(new[] { 0f, 107f, 107f, 310f }).Within(1e-3), "no wagon fits on the second");
            Assert.That(TrainRakes.Cuts(310f, 20f, 14.5f, new[] { 10f, 400f })[1], Is.EqualTo(20f).Within(1e-3), "the locomotive stays whole");
        }
    }
}
