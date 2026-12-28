using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>Sorting yards as terminals (#1364): which tracks make one, whose each track is, what a yard costs switched on and off, and its place in the save.</summary>
    public class SortingYardTests
    {
        const FreightTrackRole None = FreightTrackRole.None, Arrival = FreightTrackRole.Arrival, Departure = FreightTrackRole.Departure, Loading = FreightTrackRole.Loading, Bowl = FreightTrackRole.Bowl, Hump = FreightTrackRole.Hump;

        static YardArc Arc(long id, long a, long b, FreightTrackRole role, float metres = 50f, bool freight = true) =>
            new YardArc { Segment = id, Start = a, End = b, Role = role, Freight = freight, Metres = metres };

        // Tracks side by side, 1 to n, joined at one end by points of ordinary track.
        static List<YardArc> Ladder(params FreightTrackRole[] roles)
        {
            var arcs = new List<YardArc>();
            for (int i = 0; i < roles.Length; i++)
            {
                arcs.Add(Arc(i + 1, 10 + i, 30 + i, roles[i], 500f));
                if (i > 0) arcs.Add(Arc(100 + i, 10 + i - 1, 10 + i, None));
            }

            return arcs;
        }

        static readonly Dictionary<int, List<long>> Nobody = new Dictionary<int, List<long>>();

        [Test]
        public void TracksJoinedByPointsAreOneYard()
        {
            var tracks = new YardTracks(Ladder(Departure, Arrival, Arrival, Bowl));
            Assert.That(tracks.Groups(), Is.EqualTo(new[] { new List<long> { 1, 2, 3, 4 } }));
            Assert.That(tracks.NewYards(Nobody), Is.EqualTo(new long[] { 2 }), "found by its first arrival track");
        }

        [Test]
        public void TracksNotJoinedYetAreNoYard()
        {
            var tracks = new YardTracks(new[] { Arc(1, 1, 2, Arrival), Arc(2, 3, 4, Departure) });
            Assert.That(tracks.Groups().Count, Is.EqualTo(2));
            Assert.That(tracks.NewYards(Nobody), Is.Empty);
        }

        [TestCase(YardTracks.LadderReach, true, 1)]
        [TestCase(YardTracks.LadderReach + 1f, true, 0)]
        [TestCase(10f, false, 0)]
        public void OrdinaryTrackJoinsAYardOnlyWithinReach(float metres, bool freight, int yards)
        {
            // Two pieces: it is the whole way that counts. No goods train runs on metro track.
            var tracks = new YardTracks(new[] { Arc(1, 1, 2, Arrival), Arc(2, 2, 3, None, metres - 5f, freight), Arc(3, 3, 4, None, 5f), Arc(4, 4, 5, Departure) });
            Assert.That(tracks.NewYards(Nobody).Count, Is.EqualTo(yards));
        }

        [TestCase(Arrival, Loading, Loading, Departure)]
        [TestCase(Arrival, FreightTrackRole.Siding, Departure, Departure)]
        [TestCase(Arrival, Arrival, FreightTrackRole.Holding, Arrival)]
        [TestCase(Departure, Bowl, Bowl, Departure)]
        public void OtherTracksAreNoSortingYard(params FreightTrackRole[] roles) => Assert.That(new YardTracks(Ladder(roles)).NewYards(Nobody), Is.Empty);

        [Test]
        public void TheTracksTheYardBrushOffersAreAGoodsTerminals() =>
            Assert.That(new YardTracks(Ladder(YardPlanner.DefaultRoles(6))).NewYards(Nobody), Is.Empty);

        [Test]
        public void AYardThatATerminalHasIsNotFoundAgain()
        {
            var tracks = new YardTracks(Ladder(Arrival, Departure, Bowl));
            Assert.That(tracks.NewYards(new Dictionary<int, List<long>> { [4] = new List<long> { 3 } }), Is.Empty);
        }

        [Test]
        public void AYardHasTheTracksOfItsGroupThatNobodyElseHas()
        {
            // The goods terminal's place is on track 3; tracks 1, 2 and 4 are the yard's, found by 1.
            var tracks = new YardTracks(Ladder(Arrival, Departure, Loading, Bowl, Loading));
            Dictionary<int, List<long>> own = tracks.TracksOf(new[] { (3L, 1), (1L, 2) });
            tracks.GiveYards(own, new[] { (1L, 2) });
            Assert.That(own[1], Is.EqualTo(new long[] { 3 }));
            Assert.That(own[2], Is.EqualTo(new long[] { 1, 2, 4 }), "a loading track waits for a place");
        }

        [Test]
        public void OfTwoYardsInOneGroupTheLowerNumberHasTheRest()
        {
            var tracks = new YardTracks(Ladder(Arrival, Departure, Arrival));
            (long, int)[] yards = { (3L, 2), (1L, 7) };
            Dictionary<int, List<long>> own = tracks.TracksOf(yards);
            tracks.GiveYards(own, yards);
            Assert.That(own[2], Is.EqualTo(new long[] { 2, 3 }));
            Assert.That(own[7], Is.EqualTo(new long[] { 1 }));
        }

        static TerminalModel Yard(bool sorts, params FreightTrackRole[] roles)
        {
            var t = new TerminalModel { Yard = true, Sorts = sorts, Hours = TerminalBudget.DefaultHours };
            for (int i = 0; i < roles.Length; i++) t.Tracks.Add(new TerminalTrack { Segment = i + 1, Track = i + 1, Role = roles[i], Length = 500f });
            return t;
        }

        [Test]
        public void AYardSaysWhatItNeeds()
        {
            TerminalModel t = Yard(true, Arrival);
            Assert.That(t.IsYard && !t.CanSort, Is.True);
            Assert.That(t.SortingMissing, Is.EqualTo(TerminalModel.NoSorting));
            Assert.That(RollingRoadLines.GoodsMissing(t), Is.EqualTo(TerminalModel.NoSorting), "not a loading place");
            t.Tracks.Add(new TerminalTrack { Segment = 2, Role = Departure, Length = 500f });
            Assert.That(t.SortingMissing, Does.Contain("arrival tracks do not reach"));
            t.ArrivalsConnected = true;
            t.NeedsConnection = true;
            Assert.That(t.SortingMissing, Does.Contain("points"));
            t.NeedsConnection = false;
            Assert.That(t.SortingMissing, Is.Null);
            Assert.That(t.Missing, Is.Not.Null, "still no goods terminal: no train of goods comes there");
        }

        [Test]
        public void ATrackCutInPiecesIsOneTrack()
        {
            TerminalModel t = Yard(true, Arrival, Departure);
            Assert.That(t.Figures(null, 20f, 20f).WagonsSortedPerDay, Is.EqualTo(100));
            float posts = TerminalBudget.Posts(t, null);
            t.Tracks.Add(new TerminalTrack { Segment = 9, Track = 1, Role = Arrival, Length = 100f });
            Assert.That(t.Figures(null, 20f, 20f).WagonsSortedPerDay, Is.EqualTo(100));
            Assert.That(TerminalBudget.Posts(t, null), Is.EqualTo(posts));
        }

        [Test]
        public void AFlatYardHasStaffOnlyWhileItIsOn()
        {
            FreightPartCosts costs = FreightPartCosts.Default();
            TerminalModel on = Yard(true, Arrival, Departure, Departure), off = Yard(false, Arrival, Departure, Departure);
            Assert.That(TerminalBudget.Posts(on, costs), Is.EqualTo(3 * costs.Part(FreightPartKeys.FlatYard).Posts).Within(1e-4f));
            Assert.That(TerminalBudget.JobsOf(on, costs), Is.GreaterThan(0));
            Assert.That(TerminalBudget.NoiseDb(on, costs), Is.GreaterThan(0f));
            Assert.That((TerminalBudget.JobsOf(off, costs), TerminalBudget.NoiseDb(off, costs)), Is.EqualTo((0, 0f)));
        }

        [Test]
        public void AHumpAndItsBrakesCostOnlyWhileTheYardIsOn()
        {
            FreightPartCosts costs = FreightPartCosts.Default();
            TerminalModel on = Yard(true, Arrival, Hump, Bowl, Bowl), off = Yard(false, Arrival, Hump, Bowl, Bowl);
            Assert.That(TerminalBudget.SortingUpkeepCents(on, costs), Is.EqualTo(costs.RoleUpkeepCents(Hump) + 2 * costs.RoleUpkeepCents(Bowl)));
            Assert.That(TerminalBudget.HumpPosts(on, costs), Is.GreaterThan(0f));
            Assert.That((TerminalBudget.SortingUpkeepCents(off, costs), TerminalBudget.HumpPosts(off, costs), TerminalBudget.JobsOf(off, costs)), Is.EqualTo((0L, 0f, 0)));
        }

        [Test]
        public void AGoodsTerminalCostsTheSameWhateverItsSwitch()
        {
            TerminalModel t = Terminal(1, default, 410f, Place(LoadingPlaceKind.ContainerPad, 2));
            t.Tracks.Add(new TerminalTrack { Segment = 8, Role = Arrival, Length = 400f });
            t.Tracks.Add(new TerminalTrack { Segment = 9, Role = Departure, Length = 400f });
            (float, int, long, float) Costs() => (TerminalBudget.Posts(t, null), TerminalBudget.JobsOf(t), TerminalBudget.SortingUpkeepCents(t), TerminalBudget.NoiseDb(t));
            (float, int, long, float) off = Costs();
            t.Sorts = true;
            Assert.That(Costs(), Is.EqualTo(off));
        }

        [Test]
        public void ASortingYardComesBackFromASave()
        {
            var a = new FreightTerminalState { NextNumber = 9 };
            a.Terminals.Add(new FreightTerminalState.Terminal
            {
                Id = 5, Number = 8, Name = "Entroncamento", Train = "", Operator = "", Sorts = true, Yard = true, YardTrack = 1UL << 40, YardX = -12.25f, YardZ = 900.5f,
            });
            var stream = new MemoryStream();
            a.Write(new BinaryWriter(stream));
            FreightTerminalState b = FreightTerminalState.Read(new BinaryReader(new MemoryStream(stream.ToArray())), FreightTerminalState.Version);
            Assert.That(b.Terminals, Is.EqualTo(a.Terminals));
            Assert.That(b.OldYards, Is.False);
        }

        [Test]
        public void InASaveOfVersionOneNothingSorts()
        {
            var stream = new MemoryStream();
            var w = new BinaryWriter(stream);
            w.Write(3);                                    // the next number
            w.Write(1);                                    // a role
            w.Write(77UL);
            w.Write((byte)Arrival);
            w.Write(1);                                    // a terminal
            w.Write(5UL);
            w.Write(2);
            w.Write("Docks");
            w.Write(0UL);
            w.Write(-40);
            w.Write(90);
            w.Write((byte)YardConnection.Signalled);
            w.Write(false);
            w.Write((ushort)300);
            w.Write((ushort)1_260);
            w.Write((byte)31);
            w.Write(0UL);
            w.Write("");
            w.Write(true);
            w.Write("org.port-company");
            for (int i = 0; i < 3; i++) w.Write(0);        // no places, stores or parts
            var r = new BinaryReader(new MemoryStream(stream.ToArray()));
            FreightTerminalState s = FreightTerminalState.Read(r, 1);
            Assert.That(r.BaseStream.Position, Is.EqualTo(r.BaseStream.Length), "read to its end");
            FreightTerminalState.Terminal t = s.Terminals[0];
            Assert.That((t.Number, t.Name, t.GateX, t.Connection, t.Operator), Is.EqualTo((2, "Docks", -40, YardConnection.Signalled, "org.port-company")));
            Assert.That(t.Sorts || t.Yard, Is.False);
            Assert.That(s.OldYards, Is.True, "its yards get terminals switched off");
        }
    }
}
