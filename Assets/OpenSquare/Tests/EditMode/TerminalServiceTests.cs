using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>Which freight lines a city with drawn terminals has (#1363, <see cref="FreightServicePlan"/>).</summary>
    public class TerminalServiceTests
    {
        const long West = 11, East = 12;
        static readonly (long id, MapPoint at)[] OneEnd = { (West, new MapPoint(0, 0)) };
        static readonly (long id, MapPoint at)[] TwoEnds = { (West, new MapPoint(0, 0)), (East, new MapPoint(10_000, 0)) };

        [SetUp]
        public void SetUp() => FreightPlaceRules.Set(AllKinds());

        [TearDown]
        public void TearDown() => ResetRules();

        static TerminalModel Pad(long key, int x, float track = 400f) => Terminal(key, new MapPoint(x, 0), track, Place(LoadingPlaceKind.ContainerPad));

        static FreightPlace At(TerminalModel t) => new FreightPlace { Key = t.Key, At = t.Gate, Work = t };

        static FreightPlace Old(long key, int x) => new FreightPlace { Key = key, At = new MapPoint(x, 0) };

        static List<FreightLinePlan> Lines(FreightPlace[] yards, (long, MapPoint)[] ends, FreightPlace[] stations = null, HashSet<int> used = null, System.Func<long, long, bool> reaches = null) =>
            FreightServicePlan.Lines(yards, stations ?? new FreightPlace[0], ends, used ?? new HashSet<int>(), reaches ?? ((y, e) => true));

        [Test]
        public void OldYardsKeepTheirLinesTrainsAndTimetable()
        {
            FreightLinePlan line = Lines(new[] { Old(5, 900), Old(6, 300) }, OneEnd).Single();
            Assert.That((line.Number, line.Yard, line.End, line.Trains, line.HeadwaySeconds), Is.EqualTo((RailFreight.LineNumberFor(West), 6L, West, 2, 1_800)));
            Assert.That(Lines(new[] { Old(5, 900) }, OneEnd, used: new HashSet<int> { RailFreight.LineNumberFor(West) }).Single().Number, Is.EqualTo(RailFreight.LineNumberFor(West) + 1));
        }

        [Test]
        public void AStationStandsInOnlyWhereNoYardIsReached()
        {
            var station = new[] { Old(90, 50) };
            Assert.That(Lines(new[] { Old(5, 900) }, OneEnd, station).Single().Yard, Is.EqualTo(5));
            Assert.That(Lines(new[] { Old(5, 900) }, OneEnd, station, reaches: (y, e) => y == 90).Single().Yard, Is.EqualTo(90));
        }

        [Test]
        public void EveryTerminalHasALineByItsOwnNumber()
        {
            TerminalModel a = Pad(1, 100), b = Pad(2, 200), c = Pad(3, 300);
            List<FreightLinePlan> all = Lines(new[] { At(a), At(b), At(c) }, OneEnd);
            Assert.That(all.Select(l => (l.Number, l.Yard)), Is.EqualTo(new[]
            {
                (FreightRouting.LineOf(1, TerminalServiceKind.Goods), 1L), (FreightRouting.LineOf(2, TerminalServiceKind.Goods), 2L), (FreightRouting.LineOf(3, TerminalServiceKind.Goods), 3L),
            }));
        }

        [Test]
        public void DrawingOrRemovingATerminalChangesNoOthersLine([Values(1, 2, 3, 4)] int which, [Values] bool twoEnds, [Values] bool closed)
        {
            // Two near the western end, one between them and the east, one at the eastern end.
            var all = new[] { Pad(1, 100), Pad(2, 200), Pad(3, 6_000), Pad(4, 9_900) };
            (long, MapPoint)[] ends = twoEnds ? TwoEnds : OneEnd;
            Dictionary<long, (int, long)> Own(IEnumerable<TerminalModel> terminals) =>
                Lines(terminals.Select(At).ToArray(), ends).Where(l => l.Number >= FreightRouting.LineBase).ToDictionary(l => l.Yard, l => (l.Number, l.End));

            Dictionary<long, (int, long)> with = Own(all);
            Assert.That(with.Keys, Is.EquivalentTo(new[] { 1L, 2L, 3L, 4L }));
            Dictionary<long, (int, long)> without;
            if (closed)
            {
                all[which - 1].GateLanes = 0;
                Assert.That(all[which - 1].Missing, Is.Not.Null);
                without = Own(all);
            }
            else
            {
                without = Own(all.Where(t => t.Key != which));
            }

            Assert.That(with.Remove(which), Is.True);
            Assert.That(without, Is.EquivalentTo(with));
        }

        [Test]
        public void ASecondRailwaysLineToATerminalHasTheEndsNumber()
        {
            List<FreightLinePlan> lines = Lines(new[] { At(Pad(1, 4_000)) }, TwoEnds);
            Assert.That(lines.Select(l => (l.Number, l.End)), Is.EqualTo(new[] { (FreightRouting.LineOf(1, TerminalServiceKind.Goods), West), (RailFreight.LineNumberFor(East), East) }));

            // An old yard near the west takes that end's line; the terminal keeps both of its own.
            lines = Lines(new[] { At(Pad(1, 4_000)), Old(5, 100) }, TwoEnds);
            Assert.That(lines.Select(l => (l.Number, l.Yard, l.End)), Is.EqualTo(new[]
            {
                (RailFreight.LineNumberFor(West), 5L, West), (RailFreight.LineNumberFor(East), 1L, East), (FreightRouting.LineOf(1, TerminalServiceKind.Goods), 1L, West),
            }));
        }

        [Test]
        public void ATerminalNotOpenIsPassedOver()
        {
            TerminalModel near = Pad(1, 100), far = Pad(2, 5_000);
            near.Connected = false;
            Assert.That(Lines(new[] { At(near), At(far) }, OneEnd).Single().Yard, Is.EqualTo(2));
            near.LegacyAccess = true;
            Assert.That(Lines(new[] { At(near), At(far) }, OneEnd).First().Yard, Is.EqualTo(1), "its trains still come in where the old yard's did");
        }

        [Test]
        public void AFirmsSidingAndAParcelTerminalHaveALineOfTheirOwn()
        {
            TerminalModel siding = Pad(1, 100), parcels = Pad(2, 200);
            siding.Firm = 77;
            parcels.Parcels = true;
            FreightLinePlan[] lines = Lines(new[] { At(siding), At(parcels) }, OneEnd).OrderBy(l => l.Yard).ToArray();
            Assert.That(lines.Select(l => (l.Yard, l.Service)), Is.EqualTo(new[] { (1L, TerminalServiceKind.Goods), (2L, TerminalServiceKind.Parcels) }));
            Assert.That((lines[0].Number, lines[0].Trains, lines[0].HeadwaySeconds), Is.EqualTo((FreightRouting.LineOf(1, TerminalServiceKind.Goods), 1, 3_600)));
        }

        [TestCase(200f, 1, 2, 1_800)]
        [TestCase(900f, 1, 3, 1_200)]
        [TestCase(9_000f, 1, 3, 1_200)] // one train on a track (#1760)
        [TestCase(900f, 9, 6, 600)]
        public void ATerminalRunsTwoToSixTrainsByWhatItHolds(float holding, int tracks, int trains, int headway)
        {
            TerminalModel t = Pad(1, 100, 100f);
            t.Tracks[0] = new TerminalTrack { Role = FreightTrackRole.Loading, Length = 760f, HasPlace = true };
            for (int i = 0; i < tracks; i++) t.Tracks.Add(new TerminalTrack { Role = FreightTrackRole.Holding, Length = holding });
            FreightLinePlan line = Lines(new[] { At(t) }, OneEnd).Single();
            int held = t.Figures(null, RailFreight.LocoMetres, RailFreight.WagonMetres).TrainsHeld;
            Assert.That(line.Trains, Is.EqualTo(System.Math.Max(2, System.Math.Min(6, held + 1))));
            Assert.That((line.Trains, line.HeadwaySeconds), Is.EqualTo((trains, headway)));
        }

        [Test]
        public void TwoRailwaysToOneTerminalShareItsTrains()
        {
            TerminalModel t = Pad(1, 5_000, 200f);
            for (int i = 0; i < 9; i++) t.Tracks.Add(new TerminalTrack { Role = FreightTrackRole.Holding, Length = 900f });
            List<FreightLinePlan> lines = Lines(new[] { At(t) }, TwoEnds);
            Assert.That(lines.Select(l => l.End), Is.EqualTo(new[] { West, East }));
            Assert.That(lines.Sum(l => l.Trains), Is.EqualTo(6));
            Assert.That(lines.Select(l => l.HeadwaySeconds), Is.All.EqualTo(1_200));
        }
    }
}
