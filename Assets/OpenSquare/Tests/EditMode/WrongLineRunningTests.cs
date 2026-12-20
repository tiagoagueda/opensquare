using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;
using Lane = OpenSquare.Core.Traffic.Lane;
using TrafficNetwork = OpenSquare.Core.Traffic.TrafficNetwork;
using TravelMode = OpenSquare.Core.Traffic.TravelMode;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Crossovers between tracks that run opposite ways (#1116, decided 15 Dec 2026): imported as two
    /// switches and a diagonal, and trains may take them as signalled wrong-line running, along the
    /// other track against its way as far as the line simply runs on.
    /// </summary>
    public class WrongLineRunningTests
    {
        static string DoubleTrack => RailPresets.DefaultId(RailKind.Commuter, 2, Electrification.Overhead, RailRules.Current);
        static string SingleTrack => RailPresets.DefaultId(RailKind.Commuter, 1, Electrification.Overhead, RailRules.Current);

        /// <summary>
        /// A double-track line along x: segment 0 from the crossover's node 0 west to node 1 (-600 m),
        /// segment 1 from node 0 east to node 2 (+300 m), segment 2 from node 2 on east to node 3 (+600 m),
        /// of <paramref name="beyond"/>'s preset. Each segment's lanes run left to right from its start: on
        /// segment 0, read westwards, the eastbound track (Backward) lies south; on 1 and 2 the westbound
        /// track (Backward) lies north. Trains keep right.
        /// </summary>
        static NetworkInput Line(List<LaneRule> rules = null, string beyond = null, float room = 0f)
        {
            var input = new NetworkInput();
            float3[] at = { float3.zero, new float3(-600f, 0f, 0f), new float3(300f, 0f, 0f), new float3(600f, 0f, 0f) };
            foreach (float3 p in at) input.Nodes.Add(new NetworkInput.Node { Position = p });
            input.Nodes[0].Junction = rules == null ? null : new JunctionInput { LaneRules = rules };
            (int start, int end, string preset)[] pieces = { (0, 1, DoubleTrack), (0, 2, DoubleTrack), (2, 3, beyond ?? DoubleTrack) };
            for (int i = 0; i < pieces.Length; i++)
            {
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = pieces[i].start, End = pieces[i].end,
                    Curve = Bezier3.Line(at[pieces[i].start], at[pieces[i].end]), Section = RoadPresets.Get(pieces[i].preset),
                });
            }

            input.ShapeJunctions();
            input.Segments[0].StartTrim = math.max(input.Segments[0].StartTrim, room);
            input.Segments[1].StartTrim = math.max(input.Segments[1].StartTrim, room);
            return input;
        }

        static int Track(CrossSection section, LaneDirection direction) =>
            Enumerable.Range(0, section.Lanes.Count).First(i => section.Lanes[i].Type == LaneType.Rail && section.Lanes[i].Direction == direction);

        /// <summary>OSM's crossover from the eastbound track west of node 0 (south, -z) to the westbound one east of it (north): its switches face the trains.</summary>
        static List<LaneRule> FacingCrossover(out OsmStreetControl flags)
        {
            NetworkInput bare = Line();
            flags = ImportCrossovers.Describe(System.Numerics.Vector2.Zero, new System.Numerics.Vector2(1f, 0f),
                new System.Numerics.Vector2(-20f, -2.25f), new System.Numerics.Vector2(20f, 2.25f));
            List<TrackLink> possible = ImportTrackLinks.At(bare, 0, ImportTrackLinks.Every(bare, 0));
            List<TrackLink> game = ImportTrackLinks.At(bare, 0, null);
            return ImportCrossovers.Rules(possible, game, flags);
        }

        [Test]
        public void ACrossoverBetweenTracksRunningOppositeWaysIsLaid()
        {
            CrossSection section = RoadPresets.Get(DoubleTrack);
            Assume.That(section, Is.Not.Null);
            int back = Track(section, LaneDirection.Backward);
            List<LaneRule> rules = FacingCrossover(out OsmStreetControl flags);
            Assert.That(flags & ImportCrossovers.StepsLeft, Is.Not.EqualTo(OsmStreetControl.None), "heading east, a train steps to its left");
            Assert.That(rules, Is.EquivalentTo(new[] { LaneRule.Connect(0, back, 1, back), LaneRule.Connect(1, back, 0, back) }),
                "one diagonal, taken both ways: each train off its own track onto the other against its way");
            Assert.That(ImportTrackLinks.At(Line(), 0, null).Any(l => l.FromAgainst || l.ToAgainst), Is.False, "without the crossover, no train runs a track against its way");

            HashSet<(int, int)> wrong = LaneNetworkBuilder.WrongLineTracks(Line(rules));
            Assert.That(wrong, Is.EquivalentTo(new[] { (0, back), (1, back), (2, back) }),
                "west of the crossover the eastbound track to its end, and east of it the westbound track on through node 2 to the line's end");
        }

        [Test]
        public void TheDiagonalIsTwoFacingSwitchesAndTheWrongLineRunsOnlyStraightOn()
        {
            CrossSection section = RoadPresets.Get(DoubleTrack);
            Assume.That(section, Is.Not.Null);
            int back = Track(section, LaneDirection.Backward), forward = Track(section, LaneDirection.Forward);
            List<LaneRule> rules = FacingCrossover(out _);
            float step = LaneNetworkBuilder.TrackStep(section, back, false, section, back, true);
            byte size = RailSwitches.ForLine(RailKind.Commuter, section.SpeedLimit);
            LaneNetwork n = LaneNetworkBuilder.Build(Line(rules, room: RailSwitches.CrossoverLength(step, RailSwitches.Of(size).Value.Radius) * 0.5f));

            int Lane(int segment, int index) => Enumerable.Range(0, n.Lanes.Length).First(l => n.Lanes[l].Segment == segment && n.Lanes[l].Index == index);
            Assert.That(n.Lanes[Lane(1, back)].WrongLine && n.Lanes[Lane(2, back)].WrongLine && n.Lanes[Lane(0, back)].WrongLine, Is.True);
            Assert.That(n.Lanes[Lane(1, forward)].WrongLine || n.Lanes[Lane(0, forward)].WrongLine, Is.False, "the other track of each side keeps to its way");

            // The diagonal, each way: off a track run its way, through a facing switch, at the switch's diverging speed.
            foreach ((int fromSeg, int toSeg) in new[] { (0, 1), (1, 0) })
            {
                NetTurn d = n.Turns.Single(t => t.Junction == 0 && t.From == Lane(fromSeg, back) && t.To == Lane(toSeg, back));
                Assert.That(d.Diverging, Is.True);
                Assert.That(d.SwitchSize, Is.GreaterThan(0));
                Assert.That(d.SpeedLimit, Is.LessThanOrEqualTo(RailSwitches.DivergingSpeed(d.SwitchSize, RailKind.Commuter) + 0.01f));
                List<TrackSwitch> switches = TrackSwitches.Find(n).Where(s => n.Turns[s.Diverging].From == d.From && n.Turns[s.Diverging].To == d.To).ToList();
                Assert.That(switches.Any(s => s.Facing), Is.True, "a facing switch where it leaves its track");
            }

            // Node 2: the wrong line runs straight on along its own track, never across to the other.
            NetTurn[] atTwo = n.Turns.Where(t => t.Junction == 2 && n.Lanes[t.From].Type == LaneType.Rail).ToArray();
            Assert.That(atTwo.Any(t => t.From == Lane(1, back) && t.To == Lane(2, back)), Is.True, "eastwards against the way, on along the same track");
            Assert.That(atTwo.Any(t => n.Lanes[t.From].Index != n.Lanes[t.To].Index), Is.False, "no crossover and no switch where only the line runs on");
            Assert.That(atTwo.Any(t => t.Diverging || t.SwitchSize > 0), Is.False);
        }

        [Test]
        public void TheWrongLineEndsWhereTheLineDoesNotSimplyRunOn()
        {
            // Beyond node 2 the line is single track: running against the way ends there, with no turn of its own.
            CrossSection section = RoadPresets.Get(DoubleTrack);
            Assume.That(section, Is.Not.Null);
            int back = Track(section, LaneDirection.Backward);
            List<LaneRule> rules = FacingCrossover(out _);
            NetworkInput input = Line(rules, SingleTrack);
            Assert.That(LaneNetworkBuilder.WrongLineTracks(input), Is.EquivalentTo(new[] { (0, back), (1, back) }));
            LaneNetwork n = LaneNetworkBuilder.Build(input);
            int wrong = Enumerable.Range(0, n.Lanes.Length).First(l => n.Lanes[l].Segment == 1 && n.Lanes[l].Index == back);
            Assert.That(n.Turns.Any(t => t.Junction == 2 && t.From == wrong && n.Lanes[wrong].FromJunction == 2), Is.False,
                "a train on it eastwards goes no further than node 2");
            Assert.That(n.Turns.Count(t => t.Junction == 2 && n.Lanes[t.To].Segment == 2), Is.EqualTo(1), "only the eastbound track runs on into the single line");

            // A crossover between tracks that run the same way gives no wrong line.
            Assert.That(LaneNetworkBuilder.WrongLineTracks(Line(new List<LaneRule> { LaneRule.Connect(0, back, 1, Track(section, LaneDirection.Forward)) })), Is.Empty);
        }

        [Test]
        public void ATrainTakesTheWrongLineOnlyToReachAPlaceOnIt()
        {
            CrossSection section = RoadPresets.Get(DoubleTrack);
            Assume.That(section, Is.Not.Null);
            int back = Track(section, LaneDirection.Backward), forward = Track(section, LaneDirection.Forward);
            LaneNetwork lanes = LaneNetworkBuilder.Build(Line(FacingCrossover(out _)));
            TrafficNetworkAdapter.Result built = TrafficNetworkAdapter.Build(lanes);
            TrafficNetwork traffic = built.Network;
            int NetLane(int segment, int index) => Enumerable.Range(0, lanes.Lanes.Length).First(l => lanes.Lanes[l].Segment == segment && lanes.Lanes[l].Index == index);
            Lane Reverse(int segment, int index)
            {
                long key = (long)(lanes.Lanes[NetLane(segment, index)].Key ^ TrafficNetworkAdapter.ReverseKeyBit);
                return traffic.Lanes.FirstOrDefault(l => l.RoadId == key);
            }

            Lane eastbound = traffic.Lanes[built.TrafficLane[NetLane(0, back)]];
            Lane wrongEast = Reverse(2, back);
            Assert.That(wrongEast, Is.Not.Null, "the westbound track beyond the crossover may be run eastwards");
            Assert.That(Reverse(2, forward), Is.Null, "the eastbound track has no lane the other way");

            var finder = new Pathfinder(traffic);
            Route onWrong = finder.Find(TravelMode.Train, 30f, eastbound.Id, 10f, wrongEast.Id, 100f);
            Assert.That(onWrong, Is.Not.Null, "across the diagonal and on eastwards along the westbound track, to a platform there");

            Lane right = traffic.Lanes[built.TrafficLane[NetLane(2, forward)]];
            Route onRight = finder.Find(TravelMode.Train, 30f, eastbound.Id, 10f, right.Id, 100f);
            Assert.That(onRight, Is.Not.Null);
            Assert.That(onRight.Steps.Any(s => !traffic.IsTurnTraversable(s.Traversable) && traffic.Lanes[s.Traversable].RoadId == wrongEast.RoadId ||
                                               !traffic.IsTurnTraversable(s.Traversable) && traffic.Lanes[s.Traversable].Id == Reverse(1, back).Id), Is.False,
                "a train for the eastbound track keeps to it");
        }
    }
}
