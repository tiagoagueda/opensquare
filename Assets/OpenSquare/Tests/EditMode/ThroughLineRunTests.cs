using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;
using SimConstants = OpenSquare.Core.SimConstants;
using TrafficNetwork = OpenSquare.Core.Traffic.TrafficNetwork;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Trains of lines with both ends beyond the map (#1414, BusService.ThroughLines.cs): goods trains without a terminal and
    /// passenger trains with a stop on the way, both ways at once on two tracks and one after the other on one, saved on the
    /// way. The lines themselves are in ThroughLineEditTests.
    /// </summary>
    public class ThroughLineRunTests
    {
        const ulong Second = (ulong)SimConstants.TicksPerSecond;
        static readonly long Midday = GameCalendar.ToMilliseconds(2027, 4, 14, 12);

        /// <summary>A straight railway across a small map.</summary>
        static TrafficNetwork Railway(int tracks)
        {
            string preset = RailPresets.DefaultId(RailKind.Commuter, tracks, Electrification.Overhead, RailRules.Current);
            var input = new NetworkInput();
            float3[] at = { new float3(-600, 0, 0), float3.zero, new float3(600, 0, 0) };
            foreach (float3 p in at) input.Nodes.Add(new NetworkInput.Node { Position = p });
            for (int i = 0; i < 2; i++)
            {
                input.Segments.Add(new NetworkInput.Segment { Key = (ulong)(i + 1), Start = i, End = i + 1, Curve = Bezier3.Line(at[i], at[i + 1]), Section = RoadPresets.Get(preset) });
            }

            input.ShapeJunctions();
            return TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
        }

        static BusLineInput Through(string vehicle, int trains, Timetable timetable, params float[] stops)
        {
            const int number = 5;
            int km = CoachLinks.MinDistanceKm;
            var line = new BusLineInput
            {
                Number = number, Shape = LineShape.TwoWay, Timetable = timetable, VehicleType = vehicle, Buses = trains, Powered = true,
                Depot = (CoachLinks.NearEdgeKey(number), new float2(-595, 0)),
                Near = (CoachLinks.NearEdgeKey(number), new float2(-595, 0)), NearKm = km,
                Outside = (CoachLinks.EdgeKey(number), new float2(595, 0)), OutsideKm = km,
            };
            for (int i = 0; i < stops.Length; i++) line.Stops.Add((i + 1, new float2(stops[i], 0)));
            return line;
        }

        static BusLineInput Goods(int trains)
        {
            BusLineInput line = Through(RailFreight.TypeId, trains, RailFreight.Timetable(600));
            line.Operator = ThroughLines.FreightOperator;
            return line;
        }

        /// <summary>The service on its railway, and what it has seen of the trains since it began.</summary>
        sealed class Watch
        {
            readonly int m_Tracks;
            readonly BusLineInput m_Input;
            public TrafficSim Sim;
            public BusService Service;
            public ulong Tick;

            /// <summary>Trains that came in to the map from each place of the round, and that went out of it there.</summary>
            public readonly Dictionary<int, int> LeftFrom = new Dictionary<int, int>(), CameTo = new Dictionary<int, int>();

            /// <summary>The most trains on the map at once.</summary>
            public int MostOnMap;

            /// <summary>Where each train stood before: a place of the round, or one of the two below.</summary>
            int[] m_Before;

            const int OnTheTrack = -1, NotYet = -2;

            public Watch(int tracks, BusLineInput input)
            {
                m_Tracks = tracks;
                m_Input = input;
                Sim = new TrafficSim(Railway(tracks));
                Assert.That(BusService.Reachable(Sim, input, out long from, out long to), Is.True, $"cut from {from} to {to}");
                Service = new BusService { FreightBook = new RailFreightBook() };
                Service.Rebuild(Sim, new[] { input }, 0);
                Assert.That(Line.Runs.Count, Is.EqualTo(input.Buses));
            }

            public BusService.Line Line => Service.Lines[0];

            public int OnMap => Line.Runs.Count(r => r.Agent >= 0);

            public void Run(System.Func<bool> until, int minutes, string what)
            {
                for (ulong end = Tick + (ulong)minutes * 60 * Second; Tick < end;)
                {
                    Step();
                    if (until()) return;
                }

                Assert.Fail($"not in {minutes} minutes: {what}\n{State()}");
            }

            public void Step()
            {
                Sim.Step(++Tick);
                Service.Update(Tick, Midday);
                var agents = new HashSet<int>();
                m_Before ??= Enumerable.Repeat(NotYet, Line.Runs.Count).ToArray();
                for (int i = 0; i < Line.Runs.Count; i++)
                {
                    BusService.Run run = Line.Runs[i];
                    int stands = run.Agent >= 0 ? OnTheTrack : run.At >= 0 ? run.At : NotYet;
                    if (run.Agent >= 0) Assert.That(agents.Add(run.Agent), Is.True, $"train {i} is another's\n{State()}");
                    else if (m_Before[i] != NotYet || Tick > (ulong)(i * 10 + 1) * Second) Assert.That(run.At, Is.GreaterThanOrEqualTo(0), $"train {i} is nowhere\n{State()}"); // a line's trains start 10 s apart
                    if (stands != m_Before[i])
                    {
                        if (m_Before[i] >= 0) Count(LeftFrom, m_Before[i]);
                        if (stands >= 0 && m_Before[i] == OnTheTrack) Count(CameTo, stands);
                    }

                    m_Before[i] = stands;
                }

                MostOnMap = math.max(MostOnMap, OnMap);
            }

            static void Count(Dictionary<int, int> counts, int place) => counts[place] = (counts.TryGetValue(place, out int n) ? n : 0) + 1;

            public int Left(int place) => LeftFrom.TryGetValue(place, out int n) ? n : 0;
            public int Came(int place) => CameTo.TryGetValue(place, out int n) ? n : 0;

            public void ExpectNoneLost()
            {
                Assert.That(Service.Stats.Lost, Is.Zero, State());
                Assert.That(Service.Stats.NoRoute, Is.Zero, State());
                Assert.That(Line.Runs.Count, Is.EqualTo(m_Input.Buses));
                Assert.That(Line.Suspended, Is.False);
            }

            /// <summary>Saves the traffic and the trains and goes on with what was loaded.</summary>
            public void SaveAndLoad()
            {
                using var ms = new MemoryStream();
                using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true))
                {
                    Sim.WriteState(w);
                    Service.WriteState(w);
                }

                ms.Position = 0;
                Service = new BusService { FreightBook = new RailFreightBook() };
                using (var r = new BinaryReader(ms))
                {
                    Sim = TrafficSim.ReadState(r, Railway(m_Tracks));
                    Service.ReadState(r);
                }

                Service.Rebuild(Sim, new[] { m_Input }, Tick);
            }

            public string State() => string.Join("\n", Line.Runs.Select((r, i) =>
                $"train {i}: at {r.At}{(Line.IsAway(r) ? " away" : "")}, agent {r.Agent}, ready {r.ReadyTick}, holds {string.Join(",", r.Blocks.OrderBy(b => b))}")) + $"\ntick {Tick}";
        }

        [Test]
        public void GoodsTrainsWithoutATerminalCrossBothWaysAtOnce()
        {
            var watch = new Watch(2, Goods(2));
            Assert.That(watch.Line.Freight, Is.True);
            Assert.That(watch.Line.Round.Count, Is.EqualTo(2), "from edge to edge");
            watch.Run(() => watch.Came(0) >= 2 && watch.Came(watch.Line.OutsideIndex) >= 2, 4 * 60, "two trains out at each end");
            Assert.That(watch.MostOnMap, Is.EqualTo(2), "one each way, each on its own track");
            Assert.That(watch.Left(0), Is.GreaterThanOrEqualTo(2));
            Assert.That(watch.Left(watch.Line.OutsideIndex), Is.GreaterThanOrEqualTo(2));
            Assert.That(watch.Service.FreightBook.Routes, Is.Empty, "it takes none of the town's goods");
            Assert.That(watch.Service.Graph.Lines, Is.Empty, "nobody plans a journey on it");
            watch.ExpectNoneLost();
        }

        [Test]
        public void ATrainWaitsBeyondTheMapWhileTheOnlyTrackIsAnothers()
        {
            var watch = new Watch(1, Goods(2));
            watch.Run(() => watch.Came(0) >= 1 && watch.Came(1) >= 1, 4 * 60, "a train out at each end");
            Assert.That(watch.MostOnMap, Is.EqualTo(1), "never two against each other on one track");
            watch.ExpectNoneLost();
        }

        [Test]
        public void PassengerTrainsCallOnTheWayInBothDirections()
        {
            var watch = new Watch(2, Through("commuter.emu4", 2, Timetable.Every(600), 0f));
            Assert.That(watch.Line.Round.Count, Is.EqualTo(4), "in, the station, out, the station");
            Assert.That(watch.Line.OutsideIndex, Is.EqualTo(2));
            watch.Run(() => watch.Came(0) >= 1 && watch.Came(2) >= 1, 3 * 60, "a train out at each end");
            Assert.That(watch.Came(1), Is.GreaterThanOrEqualTo(1), "called on the way out");
            Assert.That(watch.Came(3), Is.GreaterThanOrEqualTo(1), "and on the way back");
            Assert.That(watch.Service.Stats.OutsideIn, Is.GreaterThan(0), "people came in from beyond the map");
            Assert.That(watch.Service.Stats.OutsideOut, Is.GreaterThan(0), "and went out");
            var income = new List<(string line, long cents)>();
            watch.Service.TakeMoney(income, new List<(string line, long cents)>());
            Assert.That(income.Sum(i => i.cents), Is.GreaterThan(0), "and paid");
            watch.ExpectNoneLost();
        }

        [Test]
        public void PassengerTrainsWithoutAStopCarryPeopleThrough()
        {
            var watch = new Watch(2, Through("commuter.emu4", 2, Timetable.Every(600)));
            watch.Run(() => watch.Came(0) >= 1 && watch.Came(1) >= 1, 3 * 60, "a train out at each end");
            Assert.That(watch.Service.Stats.OutsideOut, Is.GreaterThan(0));
            Assert.That(watch.Service.Graph.Lines, Is.Empty, "nobody in town can take it");
            watch.ExpectNoneLost();
        }

        [Test]
        public void TrainsOnTheWayAreSavedAndGoOn([Values] bool goods)
        {
            var watch = new Watch(2, goods ? Goods(2) : Through("commuter.emu4", 2, Timetable.Every(600), 0f));
            watch.Run(() => watch.OnMap > 0, 120, "a train on the map");
            for (int i = 0; i < 100; i++) watch.Step();
            string before = watch.State();
            watch.SaveAndLoad();
            Assert.That(watch.State(), Is.EqualTo(before), "on the map, and beyond it");
            int far = watch.Line.OutsideIndex, cameNear = watch.Came(0), cameFar = watch.Came(far);
            watch.Run(() => watch.Came(0) > cameNear && watch.Came(far) > cameFar, 3 * 60, "a train out at each end after the load");
            watch.ExpectNoneLost();
        }
    }
}
