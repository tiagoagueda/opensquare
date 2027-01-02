using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;
using Lanes = OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Stops and depots a disaster wrecked (#1816): the line passes them by while its way is whole and calls again once
    /// they are repaired, a wrecked depot sends nothing out, and a line whose way is cut runs as two where depots reach both parts.
    /// </summary>
    public class WreckedStopsTests
    {
        const long DepotKey = 1;

        /// <summary>An avenue from x = -300 to 300 along z = 0.</summary>
        static TrafficNetwork Avenue()
        {
            var input = new Lanes.NetworkInput();
            input.Nodes.Add(new Lanes.NetworkInput.Node { Position = float3.zero });
            float3[] ends = { new float3(300, 0, 0), new float3(-300, 0, 0) };
            for (int i = 0; i < ends.Length; i++)
            {
                input.Nodes.Add(new Lanes.NetworkInput.Node { Position = ends[i] });
                input.Segments.Add(new Lanes.NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = 0, End = i + 1, Curve = Bezier3.Line(float3.zero, ends[i]), Section = Lanes.RoadPresets.Get(Lanes.RoadPresets.Avenue),
                });
            }

            input.ShapeJunctions();
            return Lanes.TrafficNetworkAdapter.Build(Lanes.LaneNetworkBuilder.Build(input)).Network;
        }

        static readonly long Noon = GameCalendar.ToMilliseconds(2027, 4, 14, 12);

        /// <summary>Four stops round the avenue, keys 2 to 5: the places 0 to 3 of its round when it is a loop.</summary>
        static BusLineInput Line(LineShape shape = LineShape.Loop)
        {
            var line = new BusLineInput { Number = 1, Shape = shape, Timetable = Timetable.Every(120), Depot = (DepotKey, new float2(-280, 20)), Buses = 1 };
            line.Stops.AddRange(new List<(long, float2)> { (2, new float2(-200, 12)), (3, new float2(200, 12)), (4, new float2(200, -12)), (5, new float2(-200, -12)) });
            return line;
        }

        sealed class City
        {
            public readonly TrafficSim Sim = new TrafficSim(Avenue());
            public readonly BusService Buses = new BusService();
            public ulong Tick;

            public City(LineShape shape = LineShape.Loop, params long[] wrecked)
            {
                Buses.Wrecked.UnionWith(wrecked);
                Buses.Rebuild(Sim, new[] { Line(shape) }, 0);
            }

            /// <summary>A city loaded from what <see cref="Save"/> wrote.</summary>
            public City(byte[] saved, ulong tick, params long[] wrecked)
            {
                using var r = new BinaryReader(new MemoryStream(saved));
                Sim = TrafficSim.ReadState(r, Avenue());
                Buses.ReadState(r);
                Tick = tick;
                Buses.Wrecked.UnionWith(wrecked);
                Buses.Rebuild(Sim, new[] { Line() }, tick);
            }

            public byte[] Save()
            {
                using var s = new MemoryStream();
                using (var w = new BinaryWriter(s))
                {
                    Sim.WriteState(w);
                    Buses.WriteState(w);
                }

                return s.ToArray();
            }

            public BusService.Run Bus => Buses.Lines[0].Runs[0];

            /// <summary>Runs some minutes; the places of the round the bus stood at.</summary>
            public HashSet<int> Run(int minutes)
            {
                var stood = new HashSet<int>();
                for (int i = 0; i < minutes * 60 * SimConstants.TicksPerSecond; i++)
                {
                    Sim.Step(++Tick);
                    Buses.Update(Tick, Noon);
                    if (Bus.Agent < 0 && Bus.At >= 0) stood.Add(Bus.At);
                }

                return stood;
            }

            public bool Ride(int from, int to, ulong trip = 1)
            {
                var rider = new Rider { TripId = trip };
                rider.Legs.Add(new TransitLeg(1, from, to));
                return Buses.AddRider(rider, Tick);
            }
        }

        [Test]
        public void ALinePassesAWreckedStopByAndCallsThereAgainOnceItIsRepaired()
        {
            var city = new City(LineShape.Loop, 3);
            Assert.That(city.Buses.Lines[0].Suspended, Is.False, "its way is whole");
            HashSet<int> stood = city.Run(15);
            Assert.That(stood, Is.EquivalentTo(new[] { 0, 2, 3 }), "every stop but the wrecked one");
            Assert.That(city.Buses.Stats.StopCalls, Is.GreaterThanOrEqualTo(4), "round and round all the same");
            Assert.That(city.Buses.Stats.NoRoute, Is.Zero);

            city.Buses.KeepWrecked(Array.Empty<long>(), city.Tick);
            Assert.That(city.Run(15), Is.EquivalentTo(new[] { 0, 1, 2, 3 }), "repaired: it calls there again");
        }

        [Test]
        public void AStopWreckedWhileTheLineRunsIsPassedAtOnce()
        {
            var city = new City();
            Assert.That(city.Run(12), Has.Member(1));
            Assert.That(city.Ride(1, 3), Is.True);
            city.Buses.TakeFinished();
            city.Buses.KeepWrecked(new long[] { 3 }, city.Tick);

            List<(Rider rider, bool arrived, ulong tick)> gone = city.Buses.TakeFinished();
            Assert.That(gone.Count, Is.EqualTo(1), "who waited there leaves");
            Assert.That(gone[0].arrived, Is.False);
            Assert.That(city.Ride(1, 3), Is.False, "nobody waits at a wreck");
            Assert.That(city.Ride(0, 2), Is.True, "the other stops serve as before");
            city.Run(3); // the bus that was on its way there turns up and goes on
            Assert.That(city.Run(15), Has.No.Member(1));
        }

        [Test]
        public void AVehicleOnItsWayPastAWreckedStopIsLoadedAsItWas()
        {
            var city = new City(LineShape.Loop, 3);
            for (int i = 0; i < 20 * 60 * SimConstants.TicksPerSecond && city.Bus.PassedMetres <= 0f; i++)
            {
                city.Sim.Step(++city.Tick);
                city.Buses.Update(city.Tick, Noon);
            }

            Assert.That(city.Bus.PassedMetres, Is.GreaterThan(0f), "it passes the wreck by");
            var loaded = new City(city.Save(), city.Tick, 3);
            Assert.That(loaded.Bus.PassedMetres, Is.EqualTo(city.Bus.PassedMetres));

            // The leg past the wreck is paid for whole and is no measure of the leg's time, in both alike.
            city.Run(8);
            loaded.Run(8);
            Assert.That(loaded.Buses.Lines[0].LegSeconds, Is.EqualTo(city.Buses.Lines[0].LegSeconds));
            Assert.That(loaded.Save(), Is.EqualTo(city.Save()));
        }

        [Test]
        public void ARiderReachesTheStopAfterAWreckedOne()
        {
            var city = new City(LineShape.Loop, 3);
            Assert.That(city.Ride(0, 2, 7), Is.True);
            var finished = new List<(Rider rider, bool arrived, ulong tick)>();
            for (int minute = 0; minute < 25 && finished.Count == 0; minute++)
            {
                city.Run(1);
                finished.AddRange(city.Buses.TakeFinished());
            }

            Assert.That(finished.Count, Is.EqualTo(1));
            Assert.That(finished[0].arrived, Is.True);
        }

        [Test]
        public void AWreckedTerminusStillTurnsTheVehiclesRound()
        {
            var city = new City(LineShape.TwoWay, 2);
            HashSet<int> stood = city.Run(20);
            Assert.That(stood, Is.SupersetOf(new[] { 1, 2, 3 }), "the line runs on");
            Assert.That(city.Ride(0, 2), Is.False, "nobody boards at the wrecked terminus");
        }

        [Test]
        public void ThePlannerKnowsNoStopAtAWreck()
        {
            var city = new City();
            Assert.That(city.Buses.Graph.StopOf(3), Is.Not.Null);
            city.Buses.KeepWrecked(new long[] { 3 }, 0);
            Assert.That(city.Buses.Graph.StopOf(3), Is.Null);
            Assert.That(city.Buses.Graph.StopOf(4), Is.Not.Null);
            city.Buses.KeepWrecked(Array.Empty<long>(), 0);
            Assert.That(city.Buses.Graph.StopOf(3), Is.Not.Null);
        }

        [Test]
        public void AWreckedDepotSendsNothingOutUntilItIsRepaired()
        {
            var city = new City(LineShape.Loop, DepotKey);
            city.Run(5);
            Assert.That(city.Bus.At, Is.LessThan(0), "still in the depot");
            Assert.That(city.Buses.Stats.StopCalls, Is.Zero);
            city.Buses.KeepWrecked(Array.Empty<long>(), city.Tick);
            city.Run(10);
            Assert.That(city.Buses.Stats.StopCalls, Is.GreaterThan(0));

            // On the road when it is wrecked: it goes on with its rounds.
            int calls = city.Buses.Stats.StopCalls;
            city.Buses.KeepWrecked(new[] { DepotKey }, city.Tick);
            city.Run(10);
            Assert.That(city.Buses.Stats.StopCalls, Is.GreaterThan(calls));
        }

        [Test]
        public void TheLinesOfAStopAndOfADepotAreToldApart()
        {
            var city = new City();
            Assert.That(city.Buses.LinesAt(3, depot: false), Is.EqualTo(new[] { 1 }));
            Assert.That(city.Buses.LinesAt(3, depot: true), Is.Empty);
            Assert.That(city.Buses.LinesAt(DepotKey, depot: true), Is.EqualTo(new[] { 1 }));
            Assert.That(city.Buses.LinesAt(DepotKey, depot: false), Is.Empty);
        }

        [Test]
        public void AFirmInAWreckedAssetIsShut()
        {
            var wrecked = SiteServices.All;
            wrecked.Wrecked = true;
            var shop = new IndustryDef { Kind = IndustryKind.Retail };
            Assert.That(FirmOutages.WorkPermille(shop, SiteServices.All), Is.EqualTo(FirmOutages.Full));
            Assert.That(FirmOutages.WorkPermille(shop, wrecked), Is.Zero);
            Assert.That(FirmOutages.Reason(shop, wrecked), Is.EqualTo("wrecked premises"));
        }

        // ---------------------------------------------------------------- the split

        /// <summary>Vehicles of depot d reach the stops of its side of a cut before stop <paramref name="cut"/>; -1: none.</summary>
        static Func<int, int, int, bool> Sides(int cut, params int[] sideOfDepot) => (depot, from, count) =>
            sideOfDepot[depot] == 0 ? from + count <= cut : sideOfDepot[depot] == 1 && from >= cut;

        [Test]
        public void ACutLineIsSplitWhereADepotReachesEachPart()
        {
            Assert.That(LineSplit.TryPlan(7, 2, Sides(3, 0, 1), out LineSplit.Part a, out LineSplit.Part b), Is.True);
            Assert.That((a.From, a.Count, a.Depot), Is.EqualTo((0, 3, 0)));
            Assert.That((b.From, b.Count, b.Depot), Is.EqualTo((3, 4, 1)));

            // The line's own depot is on the far side.
            Assert.That(LineSplit.TryPlan(7, 2, Sides(3, 1, 0), out a, out b), Is.True);
            Assert.That((a.Count, a.Depot, b.Count, b.Depot), Is.EqualTo((3, 1, 4, 0)));
        }

        [Test]
        public void ALineIsNotSplitWithoutADepotOnBothSides()
        {
            Assert.That(LineSplit.TryPlan(7, 1, Sides(3, 0), out _, out _), Is.False, "nothing reaches the far part");
            Assert.That(LineSplit.TryPlan(7, 1, Sides(3, 1), out _, out _), Is.False, "nor the near one");
            Assert.That(LineSplit.TryPlan(7, 0, Sides(3), out _, out _), Is.False);
        }

        [Test]
        public void APartOfOneStopIsNoLine()
        {
            Assert.That(LineSplit.TryPlan(4, 2, Sides(1, 0, 1), out _, out _), Is.False);
            Assert.That(LineSplit.TryPlan(4, 2, Sides(3, 0, 1), out _, out _), Is.False);
            Assert.That(LineSplit.TryPlan(4, 2, Sides(2, 0, 1), out _, out _), Is.True);
            Assert.That(LineSplit.TryPlan(3, 2, Sides(2, 0, 1), out _, out _), Is.False);
        }

        [Test]
        public void StopsBetweenTwoCutsAreLeftOutForNow()
        {
            // Stops 0 to 2 one side, 5 to 7 the other, 3 and 4 on an island of their own.
            bool Runs(int depot, int from, int count) => depot == 0 ? from + count <= 3 : from >= 5;
            Assert.That(LineSplit.TryPlan(8, 2, Runs, out LineSplit.Part a, out LineSplit.Part b), Is.True);
            Assert.That((a.Count, b.From, b.Count), Is.EqualTo((3, 5, 3)));
        }

        [Test]
        public void TheJoinedLineHasTheVehiclesItHadUnlessThePlayerChangedAPart()
        {
            Assert.That(LineSplit.Joined(10, 3, 1, 3, 1), Is.EqualTo(10), "the parts' depots had room for four");
            Assert.That(LineSplit.Joined(1, 1, 1, 1, 1), Is.EqualTo(1), "a line of one got a second for its other part");
            Assert.That(LineSplit.Joined(10, 3, 1, 5, 1), Is.EqualTo(6), "the first part was given more");
            Assert.That(LineSplit.Joined(10, 5, 5, 5, 2), Is.EqualTo(7), "the second part was given fewer");
        }

        [Test]
        public void ALineWhoseDepotAloneIsCutOffIsServedWholeByAnother()
        {
            Assert.That(LineSplit.WholeFrom(3, depot => depot >= 1), Is.EqualTo(1), "the first that reaches it all");
            Assert.That(LineSplit.WholeFrom(3, depot => false), Is.EqualTo(-1), "none: split it, or wait");
            Assert.That(LineSplit.WholeFrom(0, depot => true), Is.EqualTo(-1));
        }

        // ---------------------------------------------------------------- the news of a cut

        static CutWay.Stretch Way(int a, int b, float metres, bool damaged = false) => new CutWay.Stretch { A = a, B = b, Metres = metres, Damaged = damaged };

        [Test]
        public void OnlyDamageOnTheLinesOwnWayIsToldAsItsCause()
        {
            // 1 -- 2 -- 3 -- 4 along the line; 2 -- 9 a side street; 1 -- 8 -- 4 a long way round.
            var ways = new List<CutWay.Stretch> { Way(1, 2, 100f), Way(2, 3, 100f, true), Way(3, 4, 100f), Way(2, 9, 50f), Way(1, 8, 900f), Way(8, 4, 900f) };
            Assert.That(CutWay.ThroughDamage(ways, 0, 2), Is.True, "the piece between its stops is closed");
            Assert.That(CutWay.ThroughDamage(ways, 1, 2), Is.True, "a stop stands on it");

            ways[1] = Way(2, 3, 100f);
            ways[3] = Way(2, 9, 50f, true);
            Assert.That(CutWay.ThroughDamage(ways, 0, 2), Is.False, "damage in a side street is not why");
            Assert.That(CutWay.ThroughDamage(ways, 0, 0), Is.False);

            ways[1] = Way(20, 21, 100f, true);
            Assert.That(CutWay.ThroughDamage(ways, 0, 2), Is.False, "the piece was taken away: no repair brings it back");
            Assert.That(CutWay.ThroughDamage(ways, -1, 2), Is.False, "no way at the stop at all");
        }

        [Test]
        public void TheVehiclesAreSharedByTheStops()
        {
            Assert.That(LineSplit.Share(8, 3, 5), Is.EqualTo((3, 5)));
            Assert.That(LineSplit.Share(2, 9, 2), Is.EqualTo((1, 1)));
            Assert.That(LineSplit.Share(1, 3, 3), Is.EqualTo((1, 1)), "a line of one vehicle needs another");
        }
    }
}
