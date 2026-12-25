using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>A line's stop for the way back across the street, and the side of the street it calls from (#1321).</summary>
    public class WayBackStopsTests
    {
        // ---------------------------------------------------------------- which stops are a pair

        static FacingStop At(long key, float x, float z, bool facesNorth, float half = 10f, float y = 0f) =>
            new FacingStop { Key = key, X = x, Y = y, Z = z, FacingX = 0f, FacingZ = facesNorth ? 1f : -1f, StreetHalfWidth = half };

        [Test]
        public void TheStopAcrossTheStreetIsFound()
        {
            FacingStop stop = At(1, 0f, -11f, true);
            Assert.That(OppositeStops.AreOpposite(stop, At(2, 60f, 11f, false), 100f, out float along), Is.True);
            Assert.That(along, Is.EqualTo(60f).Within(0.01f));
            Assert.That(OppositeStops.AreOpposite(stop, At(2, 120f, 11f, false), 100f, out _), Is.False, "too far along");
            Assert.That(OppositeStops.AreOpposite(stop, At(2, 60f, -11f, true), 100f, out _), Is.False, "the same side");
            Assert.That(OppositeStops.AreOpposite(stop, At(2, 0f, 60f, false), 100f, out _), Is.False, "the next street");
            Assert.That(OppositeStops.AreOpposite(stop, At(2, 0f, -14f, false), 100f, out _), Is.False, "behind it: another street's stop");
            Assert.That(OppositeStops.AreOpposite(stop, At(2, 0f, 11f, false, y: 6f), 100f, out _), Is.False, "on the bridge above");
        }

        [Test]
        public void TwoBusStopsOnOneMedianAreEachOthersWayBack()
        {
            // On a 3 m median, each facing the lane beside it: back to back, both in the median's middle (#1579).
            FacingStop OnMedian(long key, float x, float z, bool facesNorth, float runs)
            {
                FacingStop s = At(key, x, z, facesNorth);
                s.Median = true;
                s.MedianHalfWidth = 1.5f;
                s.RunsX = runs;
                return s;
            }

            FacingStop east = OnMedian(1, 40f, 0f, false, 1f);
            Assert.That(OppositeStops.AreOpposite(east, OnMedian(2, 0f, 0f, true, -1f), 100f, out float along), Is.True);
            Assert.That(along, Is.EqualTo(40f).Within(0.01f), "the poles at the front of each");
            Assert.That(OppositeStops.AreOpposite(OnMedian(2, 0f, 0f, true, -1f), east, 100f, out _), Is.True, "either way round");
            Assert.That(OppositeStops.AreOpposite(east, OnMedian(2, 0f, 0f, true, 0f), 100f, out _), Is.True, "which way it runs is not known");
            Assert.That(OppositeStops.AreOpposite(east, OnMedian(2, 0f, 0f, true, 1f), 100f, out _), Is.False, "for buses the same way");
            Assert.That(OppositeStops.AreOpposite(east, OnMedian(2, 0f, 0f, false, -1f), 100f, out _), Is.False, "on the same side");
            Assert.That(OppositeStops.AreOpposite(east, OnMedian(2, 0f, 12f, true, -1f), 100f, out _), Is.False, "another street's median");
            Assert.That(OppositeStops.AreOpposite(east, OnMedian(2, 200f, 0f, true, -1f), 100f, out _), Is.False, "too far along");
            Assert.That(OppositeStops.AreOpposite(At(1, 40f, 0f, false), At(2, 0f, 0f, true), 100f, out _), Is.False, "stops not on a median still have to face each other");
            Assert.That(OppositeStops.Pair(new[] { east }, new[] { OnMedian(2, 0f, 0f, true, -1f) }, 100f), Is.EqualTo(new[] { 0 }));
        }

        [Test]
        public void EachStopTakesTheNearestAndNoStopServesTwo()
        {
            var line = new[] { At(1, 0f, -11f, true), At(2, 80f, -11f, true) };
            var others = new[] { At(10, 30f, 11f, false), At(11, 95f, 11f, false), At(12, 20f, 11f, false) };
            Assert.That(OppositeStops.Pair(line, others, 100f), Is.EqualTo(new[] { 2, 1 }));
            Assert.That(OppositeStops.Pair(line, new[] { At(10, 60f, 11f, false) }, 100f), Is.EqualTo(new[] { -1, 0 }), "the nearer of the two has it");
            Assert.That(OppositeStops.Pair(new[] { line[0], At(3, 10f, 11f, false) }, new[] { At(3, 10f, 11f, false) }, 100f), Is.EqualTo(new[] { -1, -1 }), "a stop the line names itself");
        }

        // ---------------------------------------------------------------- which side each call is from

        const string Avenue = RoadPresets.TramAvenue;

        /// <summary>A street from x = -600 to x = 600, with a junction to a side street at 0. South (z below 0) is its right-hand side going east.</summary>
        static TrafficNetwork Street(string preset, TrafficSide side = TrafficSide.Right)
        {
            var input = new NetworkInput { Side = side, TramSide = side };
            foreach (float3 p in new[] { new float3(-600f, 0f, 0f), float3.zero, new float3(600f, 0f, 0f), new float3(0f, 0f, 200f) }) input.Nodes.Add(new NetworkInput.Node { Position = p });
            void Add(ulong key, int a, int b, string section) => input.Segments.Add(new NetworkInput.Segment
            {
                Key = key, Start = a, End = b, Curve = Bezier3.Line(input.Nodes[a].Position, input.Nodes[b].Position), Section = RoadPresets.Get(section, side),
            });
            Add(1, 0, 1, preset);
            Add(2, 1, 2, preset);
            Add(3, 1, 3, RoadPresets.LocalStreet);
            input.ShapeJunctions();
            return TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
        }

        sealed class Rig
        {
            public TrafficNetwork Network;
            public TravelMode Mode;
            LaneLocator m_Locator;
            Pathfinder m_Finder;

            public Rig(TrafficNetwork network, TravelMode mode)
            {
                Network = network;
                Mode = mode;
                m_Locator = new LaneLocator(network);
                m_Finder = new Pathfinder(network);
            }

            public CallSides.Place Place(long key, float x, float z)
            {
                List<(int lane, float along, float away)> near = m_Locator.Nearby(new float2(x, z), Mode, 30f);
                near.Sort((a, b) => a.away != b.away ? a.away.CompareTo(b.away) : a.lane.CompareTo(b.lane));
                if (near.Count > 4) near.RemoveRange(4, near.Count - 4);
                return new CallSides.Place { Key = key, All = near.Select(n => (n.lane, n.along)).ToList(), Own = CallSides.Beside(Network, near) };
            }

            public CallSides Find(LineShape shape, CallSides.Place[] stops, CallSides.Place[] across = null, CallSides.Place[] back = null, bool oneStopEnds = false, float detour = 120f) =>
                CallSides.Find(new CallSides.Asked
                {
                    Shape = shape, Stops = stops, Across = across, Return = back, ChangesEnds = Mode == TravelMode.Tram, OneStopEnds = oneStopEnds, DetourSeconds = detour,
                    Seconds = (a, at, b, to) => m_Finder.Find(Mode, 12f, a, at, b, to)?.Seconds ?? -1f,
                });

            /// <summary>Whether a lane runs east at a stop.</summary>
            public bool East(int lane) => Network.Lanes[lane].Path.End.x > Network.Lanes[lane].Path.Start.x;
        }

        static long[] Keys(IEnumerable<CallSides.Call> calls) => calls.Select(c => c.Key).ToArray();

        [Test]
        public void EachWayCallsAtTheStopOnItsOwnSide([Values(TravelMode.Tram, TravelMode.Bus)] TravelMode mode, [Values(1f, -1f)] float named)
        {
            // The player named the stops of one kerb; the other kerb's lie across, some way along.
            var rig = new Rig(Street(Avenue), mode);
            float z = -14.3f * named;
            CallSides.Place[] stops = { rig.Place(1, -400f, z), rig.Place(2, -100f, z), rig.Place(3, 400f, z) };
            CallSides.Place[] across = { rig.Place(11, -380f, -z), rig.Place(12, -130f, -z), rig.Place(13, 390f, -z) };
            for (int i = 0; i < 3; i++) Assert.That(CallSides.RunOpposite(rig.Network, stops[i], across[i]), Is.True);
            CallSides calls = rig.Find(LineShape.TwoWay, stops, across);
            Assert.That(calls, Is.Not.Null);
            Assert.That(calls.HasOwnWayBack, Is.True);

            // Eastwards from the first stop to the last: the stops of the south kerb on the way out, whichever the player named.
            Assert.That(Keys(calls.Out), Is.EqualTo(named > 0f ? new long[] { 1, 2, 3 } : new long[] { 11, 12, 13 }));
            Assert.That(Keys(calls.Back), Is.EqualTo(named > 0f ? new long[] { 13, 12, 11 } : new long[] { 3, 2, 1 }));
            Assert.That(calls.Out.Concat(calls.Back).All(c => c.OwnSide), Is.True, "each from its own side");
        }

        [Test]
        public void AStopWithNoneAcrossServesBothWays([Values(TravelMode.Tram, TravelMode.Bus)] TravelMode mode)
        {
            var rig = new Rig(Street(Avenue), mode);
            CallSides.Place[] stops = { rig.Place(1, -400f, -14.3f), rig.Place(2, -100f, -14.3f), rig.Place(3, 400f, -14.3f) };
            CallSides calls = rig.Find(LineShape.TwoWay, stops, new[] { null, rig.Place(12, -130f, 14.3f), null });
            Assert.That(Keys(calls.Out), Is.EqualTo(new long[] { 1, 2, 3 }));
            Assert.That(Keys(calls.Back), Is.EqualTo(new long[] { 3, 12, 1 }), "only the middle one has a pair");

            calls = rig.Find(LineShape.TwoWay, stops, new CallSides.Place[3]);
            Assert.That(calls.HasOwnWayBack, Is.False);
            Assert.That(calls.Out[1].OwnSide, Is.True);
            Assert.That(calls.Back[1].OwnSide, Is.False, "on the way back it calls from across the street, as before");
            Assert.That(calls.InRound().Select(c => c.Key), Is.EqualTo(new long[] { 1, 2, 3, 2 }));
        }

        [Test]
        public void ACentralPlatformServesBothTracks()
        {
            var rig = new Rig(Street(Avenue), TravelMode.Tram);
            CallSides.Place middle = rig.Place(2, -100f, 0f);
            Assert.That(middle.Own.Select(l => rig.East(l.lane)).Distinct().Count(), Is.EqualTo(2), "both tracks are beside it");
            CallSides calls = rig.Find(LineShape.TwoWay, new[] { rig.Place(1, -400f, 0f), middle, rig.Place(3, 400f, 0f) });
            Assert.That(calls.HasOwnWayBack, Is.False);
            Assert.That(calls.InRound().All(c => c.OwnSide), Is.True);
        }

        [Test]
        public void BatteryBusesKeepOneStopAtEachEnd()
        {
            var rig = new Rig(Street(Avenue), TravelMode.Bus);
            CallSides.Place[] stops = { rig.Place(1, -400f, -14.3f), rig.Place(2, -100f, -14.3f), rig.Place(3, 400f, -14.3f) };
            CallSides.Place[] across = { rig.Place(11, -380f, 14.3f), rig.Place(12, -130f, 14.3f), rig.Place(13, 390f, 14.3f) };
            CallSides calls = rig.Find(LineShape.TwoWay, stops, across, oneStopEnds: true);
            Assert.That(calls.Out[2].Key, Is.EqualTo(calls.Back[0].Key));
            Assert.That(calls.Out[0].Key, Is.EqualTo(calls.Back[2].Key));
            Assert.That(calls.Back[1].Key, Is.EqualTo(12));
        }

        [Test]
        public void ALoopCallsFromItsOwnSideUnlessThatIsALongWayRound()
        {
            var rig = new Rig(Street(Avenue), TravelMode.Tram);
            CallSides.Place[] stops = { rig.Place(1, -400f, -14.3f), rig.Place(2, 400f, -14.3f), rig.Place(3, 400f, 14.3f), rig.Place(4, -400f, 14.3f) };
            CallSides calls = rig.Find(LineShape.Loop, stops);
            if (calls == null) Assert.Ignore("no way round at the ends of this street for trams");
            Assert.That(calls.Out.All(c => c.OwnSide), Is.True);
            Assert.That(calls.Back, Is.Empty);
            Assert.That(Keys(calls.Out), Is.EqualTo(new long[] { 1, 2, 3, 4 }));
        }

        [Test]
        public void AnImportedLineKeepsItsOwnStopsEachWay([Values(TravelMode.Tram, TravelMode.Bus)] TravelMode mode)
        {
            var rig = new Rig(Street(Avenue), mode);
            CallSides.Place[] there = { rig.Place(1, -400f, -14.3f), rig.Place(2, -100f, -14.3f), rig.Place(3, 400f, -14.3f) };
            CallSides.Place[] back = { rig.Place(13, 390f, 14.3f), rig.Place(14, 200f, 14.3f), rig.Place(11, -380f, 14.3f) };
            CallSides calls = rig.Find(LineShape.TwoWay, there, new CallSides.Place[3], back);
            Assert.That(Keys(calls.Out), Is.EqualTo(new long[] { 1, 2, 3 }));
            Assert.That(Keys(calls.Back), Is.EqualTo(new long[] { 13, 14, 11 }));
            Assert.That(calls.InRound().All(c => c.OwnSide), Is.True);
        }

        // ---------------------------------------------------------------- what carries over

        [Test]
        public void PlacesMoveOverWhenAPairIsFoundOrLost()
        {
            long[] one = { 1, 2, 3 }, oneBack = { 3, 2, 1 }, pairOut = { 1, 2, 3 }, pairBack = { 13, 12, 11 };
            int[] map = CallSides.MapRound(one, oneBack, pairOut, pairBack);
            Assert.That(map, Is.EqualTo(new[] { 0, 1, 2, 4 }), "1 2 3 2 to 1 2 3 13 12 11: the way back's 2 is now 12");
            map = CallSides.MapRound(pairOut, pairBack, one, oneBack);
            Assert.That(map, Is.EqualTo(new[] { 0, 1, 2, 2, 3, 0 }), "and back: both ends are one stop again");
            Assert.That(CallSides.MapRound(one, oneBack, new long[] { 1, 2 }, new long[] { 2, 1 }), Is.Null, "other stops");
        }

        [Test]
        public void ALineWithItsOwnStopsEachWayRestsAtTheSecondOfEachPair()
        {
            var line = new TransitLine { Shape = LineShape.TwoWay };
            line.Outbound.AddRange(new long[] { 1, 2, 3 });
            line.Return.AddRange(new long[] { 13, 12, 11 });
            Assert.That(line.RoundStops(), Is.EqualTo(new long[] { 1, 2, 3, 13, 12, 11 }));
            Assert.That(line.TerminusIndices(), Is.EqualTo(new[] { 0, 3 }));
            Assert.That(line.SegmentEnds(), Is.EqualTo(new[] { 2, 2, 2, 5, 5, 5 }), "nobody boards the wrong way: each stop's riders go its own way");
        }
    }
}
