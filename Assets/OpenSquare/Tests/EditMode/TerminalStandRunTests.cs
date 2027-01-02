using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;
using static OpenSquare.Tests.FreightFixtures;
using SimConstants = OpenSquare.Core.SimConstants;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A terminal's trains each on tracks of their own (#1760, BusService.Stands.cs): no two in one place, those without a track
    /// beyond the map or on an arrival track, divided trains, and all of it over saves, edits and saves from before.
    /// </summary>
    public class TerminalStandRunTests
    {
        const long Yard = 900;
        const float Points = 200f, MapEdge = 1_800f, RegionsTrain = 300f;
        static readonly long Night = GameCalendar.ToMilliseconds(2027, 4, 14, 3);

        [SetUp]
        public void SetUp()
        {
            SignallingCosts.Current = null;
            FreightPlaceRules.Set(AllKinds());
            // A terminal makes its trains as long as all its loading tracks together, up to the region's train: short enough here for one track.
            FreightTrackRules rules = FreightTrackRules.Default();
            rules.SetValue(RailKind.Heavy, Array.FindIndex(FreightTrackRules.Fields, f => f.Key == "train_length"), false, RegionsTrain);
            FreightTrackRules.Set(rules);
        }

        [TearDown]
        public void TearDown()
        {
            SignallingCosts.Current = null;
            FreightTrackRules.Set(null);
            ResetRules();
        }

        /// <summary>A track of the yard: what it is, how long, and whether a place stands beside it and a ramp at its end.</summary>
        struct Track
        {
            public FreightTrackRole Role;
            public float Metres;
            public bool Place, Ramp;

            /// <summary>Cut into two pieces in its middle.</summary>
            public bool TwoPieces;
        }

        static Track Loading(float metres, bool twoPieces = false) => new Track { Role = FreightTrackRole.Loading, Metres = metres, Place = true, TwoPieces = twoPieces };

        static Track Arrival(float metres) => new Track { Role = FreightTrackRole.Arrival, Metres = metres };

        /// <summary>A single track from the map's edge in the east to points in the west, and from there a fan of dead-end tracks.</summary>
        sealed class Site
        {
            readonly Track[] m_Tracks;
            readonly bool m_Loop, m_InSeries, m_Bypass, m_BothArrivals;
            readonly YardConnection m_Connection;
            readonly int m_Goods, m_Lorries;
            public readonly RailFreightBook Book = new RailFreightBook();
            public TrafficSim Sim;
            public BusService Service;
            public ulong Tick;

            /// <summary>The terminal as its card has it, and what its lines were built from.</summary>
            public TerminalModel Work;
            public List<BusLineInput> Inputs;

            /// <summary>Whether the trains are given tracks of their own; before, they were not.</summary>
            public bool Stands = true;

            /// <summary>The track (<see cref="StandTrack.Id"/>) the player has taken the loading place off, or its role too; 0 for none. From the next time the lines are built.</summary>
            public long Closed;

            public bool ClosedHasNoRole;

            /// <summary>The track the lines are given as their stop, where every train went before they had tracks of their own.</summary>
            public long StopTrack;

            /// <param name="loop">The line has a passing loop on its way.</param>
            /// <param name="inSeries">The last track lies on the way to the others.</param>
            /// <param name="bypass">The last track lies beside the way to the others, joined to it at both ends.</param>
            /// <param name="bothArrivals">With <paramref name="bypass"/>, the way beside it is an arrival track too.</param>
            public Site(Track[] tracks, int goods = 1, int lorries = 0, bool loop = false, bool inSeries = false, bool bypass = false, bool bothArrivals = false, YardConnection connection = YardConnection.Signalled, bool stands = true)
            {
                m_Tracks = tracks;
                m_Goods = goods;
                m_Lorries = lorries;
                m_Loop = loop;
                m_InSeries = inSeries;
                m_Bypass = bypass;
                m_BothArrivals = bothArrivals;
                m_Connection = connection;
                Stands = stands;
                Sim = new TrafficSim(Railway(out TerminalModel work));
                Service = new BusService { FreightBook = Book };
                Build(work);
            }

            TrafficNetwork Railway(out TerminalModel work)
            {
                var input = new NetworkInput();
                string track = RailPresets.DefaultId(RailKind.Commuter, 1, Electrification.Overhead, RailRules.Current);
                int Node(float x, float z)
                {
                    input.Nodes.Add(new NetworkInput.Node { Position = new float3(x, 0f, z) });
                    return input.Nodes.Count - 1;
                }

                long Join(int a, int b)
                {
                    input.Segments.Add(new NetworkInput.Segment
                    {
                        Key = (ulong)(input.Segments.Count + 1), Start = a, End = b, Curve = Bezier3.Line(input.Nodes[a].Position, input.Nodes[b].Position), Section = RoadPresets.Get(track),
                    });
                    return input.Segments.Count;
                }

                TerminalModel drawn = Terminal(1, new MapPoint(-100, 60), 210f, Place(LoadingPlaceKind.ContainerPad));
                drawn.Tracks.Clear();
                work = drawn;
                void Add(Track t, long segment, long whole, float metres, bool place, float2 spot, float2 foot, long start, long end)
                {
                    if (whole == Closed)
                    {
                        t.Place = false;
                        if (ClosedHasNoRole) t.Role = FreightTrackRole.None;
                    }

                    drawn.Tracks.Add(new TerminalTrack
                    {
                        Segment = segment, Track = whole, Start = start, End = end, Role = t.Role, Length = metres, HasPlace = place && t.Place, HasRamp = place && t.Ramp, RampMetres = place && t.Ramp ? 30f : 0f,
                        FootX = foot.x, FootZ = foot.y, HasSpot = place && t.Place, SpotX = spot.x, SpotZ = spot.y,
                    });
                }

                int points = Node(Points, 0f);
                int lead = points;
                int tracks = m_Tracks.Length;
                if (m_InSeries)
                {
                    Track last = m_Tracks[--tracks];
                    lead = Node(Points + last.Metres, 0f);
                    long id = Join(points, lead);
                    Add(last, id, id, last.Metres, true, new float2(Points + last.Metres * 0.5f, 0f), default, points, lead);
                }

                if (m_Bypass)
                {
                    Track last = m_Tracks[--tracks];
                    float end = Points + last.Metres + 100f;
                    int from = Node(Points + 50f, 20f), to = Node(end - 50f, 20f);
                    lead = Node(end, 0f);
                    long direct = Join(points, lead);
                    if (m_BothArrivals) Add(Arrival(end - Points), direct, direct, end - Points, false, default, default, points + 1, lead + 1);
                    Join(points, from);
                    long id = Join(from, to);
                    Join(to, lead);
                    Add(last, id, id, last.Metres, true, new float2((Points + end) * 0.5f, 20f), default, from + 1, to + 1);
                }

                if (m_Loop)
                {
                    int near = Node(700f, 0f), a = Node(800f, 20f), b = Node(1_250f, 20f), c = Node(800f, -20f), d = Node(1_250f, -20f), far = Node(1_350f, 0f);
                    Join(lead, near);
                    Join(near, a);
                    Join(a, b);
                    Join(b, far);
                    Join(near, c);
                    Join(c, d);
                    Join(d, far);
                    Join(far, Node(MapEdge, 0f));
                }
                else
                {
                    Join(lead, Node(MapEdge, 0f));
                }

                for (int i = 0; i < tracks; i++)
                {
                    float z = (i - (tracks - 1) * 0.5f) * 20f, end = -m_Tracks[i].Metres;
                    int first = Node(0f, z);
                    Join(points, first);
                    int last = Node(end, z);
                    var spot = new float2(end * 0.5f, z);
                    var foot = new float2(end + 30f, z);
                    if (!m_Tracks[i].TwoPieces)
                    {
                        long id = Join(first, last);
                        Add(m_Tracks[i], id, id, -end, true, spot, foot, first + 1, last + 1);
                        continue;
                    }

                    int middle = Node(end * 0.5f, z);
                    long one = Join(first, middle), two = Join(last, middle);
                    Add(m_Tracks[i], one, one, -end * 0.5f, false, default, default, first + 1, middle + 1);
                    Add(m_Tracks[i], two, one, -end * 0.5f, true, new float2(end * 0.75f, z), foot, last + 1, middle + 1);
                }

                input.ShapeJunctions();
                return TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
            }

            void Build(TerminalModel work)
            {
                work.Key = Yard;
                work.Connection = m_Connection;
                TerminalTrains trains = TerminalTrains.Of(new AssetCatalog(), new YardTrack(RailRules.StandardGaugeMm, false, false), work, null, null, null);
                work.Wagons = trains.Classes;
                Service.SetFreightYards(new Dictionary<long, FreightYard>
                {
                    [Yard] = new FreightYard { TrainsHeld = m_Goods + m_Lorries, SecondsPerWagon = RailFreight.SecondsPerWagon, LorryGates = 1, Cranes = 1, Gate = work.Gate, Work = work },
                });
                Service.SetTerminalTrains(new Dictionary<long, TerminalTrains> { [Yard] = trains });
                var lines = new List<BusLineInput>();
                (Work, Inputs) = (work, lines);
                void Line(TerminalServiceKind kind, int count)
                {
                    if (count == 0) return;
                    int number = FreightRouting.LineOf(work.Number, kind);
                    TerminalTrack at = work.Tracks.First(t => kind == TerminalServiceKind.RollingRoad ? t.HasRamp : t.HasPlace);
                    StopTrack = at.Segment;
                    var stop = at.HasSpot ? new float2(at.SpotX, at.SpotZ) : new float2(at.FootX, at.FootZ);
                    var line = new BusLineInput
                    {
                        Number = number, Shape = LineShape.TwoWay, Timetable = RailFreight.Timetable(), VehicleType = trains.Default.Id, Operator = "freight", Service = kind,
                        Depot = (Yard, stop), Buses = count, Powered = true, Outside = (CoachLinks.EdgeKey(number), new float2(MapEdge - 5f, 0f)), OutsideKm = RailFreight.OutsideKm,
                        Stands = Stands ? TerminalStands.Tracks(work, null) : null,
                    };
                    line.Stops.Add((Yard, stop));
                    lines.Add(line);
                }

                Line(TerminalServiceKind.Goods, m_Goods);
                Line(TerminalServiceKind.RollingRoad, m_Lorries);
                Service.Rebuild(Sim, lines, Tick);
                Assert.That(Service.Lines.Count, Is.EqualTo(lines.Count), "the trains find their way");
                if (Stands) Assert.That(Service.Lines.All(l => l.Stands != null), Is.True, "the terminal's tracks are on the railway");
            }

            public BusService.Line Line => Service.Lines[0];
            public BusService.Run Train(int i) => Line.Runs[i];
            public IEnumerable<(BusService.Line line, BusService.Run run)> Trains => Service.Lines.SelectMany(l => l.Runs.Select(r => (l, r)));
            public float Length => Line.Profile.Length;

            /// <summary>The trains standing at the terminal's place, whether they are drawn or not.</summary>
            public int There => Trains.Count(t => t.run.Agent < 0 && t.run.At == 0 && !t.run.ShortLeg);

            public int Waiting => Trains.Count(t => t.run.Agent < 0 && t.run.ShortLeg);
            public int Away => Trains.Count(t => t.line.IsAway(t.run));

            public void Step()
            {
                Sim.Step(++Tick);
                Service.Update(Tick, Night);
            }

            public void StepUntil(Func<bool> done, int minutes, string what)
            {
                for (int i = 0; i < minutes * 60 * SimConstants.TicksPerSecond && !done(); i++)
                {
                    Step();
                    if (i % 60 == 0) ExpectNoneInAnother();
                }

                Assert.That(done(), Is.True, $"{what}\n{Report()}");
            }

            /// <summary>Points under a train every few metres, standing or running; none beyond the map.</summary>
            List<float2> Under(BusService.Line line, BusService.Run run)
            {
                var points = new List<float2>();
                float length = line.ProfileFor(run).Length;
                Func<float, (float3 at, float3 dir, bool onSurface)> stands = Service.StandingPose(line, run);
                for (float back = 2f; back < length - 2f; back += 6f)
                {
                    if (stands != null) points.Add(stands(back).at.xz);
                    else if (run.Agent >= 0 && Sim.Agents[run.Agent].Spawned)
                    {
                        Sim.GetPoseBehind(Sim.Agents[run.Agent], back, out float3 p, out _);
                        if (p.x < MapEdge - 1f) points.Add(p.xz);
                    }
                    else if (run.Agent < 0 && run.Lane >= 0 && !line.IsAway(run))
                    {
                        Polyline path = Sim.Network.Lanes[run.Lane].Path;
                        points.Add((path.PointAt(math.clamp(run.Distance - back, 0f, path.Length))).xz);
                    }
                }

                return points;
            }

            public List<float2> Under(int train) => Under(Line, Train(train));

            public void ExpectNoneInAnother()
            {
                List<(string name, List<float2> under)> all = Trains.Select((t, i) => ($"train {i} of {t.line.Number}", Under(t.line, t.run))).ToList();
                for (int a = 0; a < all.Count; a++)
                {
                    for (int b = a + 1; b < all.Count; b++)
                    {
                        foreach (float2 p in all[a].under)
                        {
                            foreach (float2 q in all[b].under)
                            {
                                if (math.distancesq(p, q) < 4f) Assert.Fail($"{all[a].name} and {all[b].name} are both at {p}\n{Report()}");
                            }
                        }
                    }
                }
            }

            /// <summary>The roads are edited: the traffic goes on on a network built anew.</summary>
            public void EditRoads()
            {
                Sim = TrafficSim.Rebuild(Sim, Railway(out TerminalModel work));
                Build(work);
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
                Service.FreightBook = null;
                Service.Rebuild(null, new BusLineInput[0], Tick);
                Service = new BusService { FreightBook = Book };
                TerminalModel work;
                using (var r = new BinaryReader(ms))
                {
                    Sim = TrafficSim.ReadState(r, Railway(out work));
                    Service.ReadState(r);
                }

                Build(work);
            }

            /// <summary>Where every train is and what it holds, for a test that fails.</summary>
            public string Report()
            {
                var text = new System.Text.StringBuilder($"tick {Tick} ({Tick / (ulong)SimConstants.TicksPerSecond} s), blocks held {Service.HeldBlocks}");
                int i = 0;
                foreach ((BusService.Line line, BusService.Run run) in Trains)
                {
                    TrafficAgent agent = run.Agent >= 0 ? Sim.Agents[run.Agent] : null;
                    List<float2> under = Under(line, run);
                    text.Append($"\n train {i++} ({line.Service}, {line.ProfileFor(run).Length:0} m): at {run.At}{(line.IsAway(run) ? " away" : "")}, ")
                        .Append(agent == null ? "stands" : agent.Spawned ? "runs" : "not yet on the track")
                        .Append(under.Count == 0 ? ", nowhere on the map" : $", front {under[0]}, back {under[under.Count - 1]}")
                        .Append($", lane {run.Lane} at {run.Distance:0.0}, siding {run.InSiding}, short {run.ShortLeg}, ready {run.ReadyTick}, waits since {(run.WaitingSince == ulong.MaxValue ? "-" : run.WaitingSince.ToString())}, held until {run.HeldUntil}")
                        .Append($", track {(run.Stand == null ? "none" : string.Join("+", run.Stand.Tracks.Select(t => t.Track.Id)) + (run.Stand.Waits ? " to wait" : ""))}")
                        .Append($", holds {string.Join(",", run.Blocks)}, onward {string.Join(",", run.Onward)}, wants {string.Join(",", run.Wants)}");
                }

                return text.ToString();
            }

            /// <summary>The tracks the trains standing at the terminal have, each train's as one text.</summary>
            public List<string> TracksTaken => Trains.Where(t => t.run.At == 0 && t.run.Agent < 0 && t.run.Stand != null).Select(t => string.Join("+", t.run.Stand.Tracks.Select(s => s.Track.Id))).ToList();

            /// <summary>What each train is doing, for a comparison. One beyond the map is nowhere on it, so where on the edge's track it is put does not count.</summary>
            public string State() => string.Join("; ", Trains.Select(t =>
                $"{t.run.At}/{t.run.Agent}/{t.run.InSiding}/{t.run.ShortLeg}/{t.run.HeldUntil}/{(t.line.IsAway(t.run) ? "away" : t.run.Distance.ToString("0.0"))}/{(t.run.Stand == null ? "-" : string.Join("+", t.run.Stand.Tracks.Select(s => s.Track.Id)) + (t.run.Stand.Waits ? "w" : ""))}" +
                $"/{string.Join(",", t.run.Blocks.OrderBy(b => b))}"));
        }

        [Test]
        public void EveryTrainHasATrackOfItsOwn([Values] bool twoPieces)
        {
            var site = new Site(new[] { Loading(330f, twoPieces), Loading(330f, twoPieces) }, goods: 3);
            site.StepUntil(() => site.There == 2 && site.Away == 1, 5, "two stand there from the start and the third comes from beyond the map");
            Assert.That(site.Length, Is.InRange(250f, 320f), "one track holds a whole train");
            Assert.That(site.TracksTaken, Is.Unique, site.Report());
            Assert.That(site.TracksTaken.All(t => !t.Contains('+')), Is.True, $"nobody is divided\n{site.Report()}");
            Assert.That(site.Service.TrainsInSidings(Yard), Is.EqualTo(2), site.Report());
            var calls = new HashSet<BusService.Run>();
            for (int minute = 0; minute < 300 && calls.Count < 3; minute++)
            {
                site.StepUntil(() => site.Tick % (60 * SimConstants.TicksPerSecond) == 0, 2, "a minute");
                site.Step();
                foreach ((BusService.Line _, BusService.Run run) in site.Trains)
                {
                    if (run.At == 0 && run.InSiding) calls.Add(run);
                }
            }

            Assert.That(calls.Count, Is.EqualTo(3), $"each gets its turn\n{site.Report()}");
        }

        [Test]
        public void ASecondTrainWaitsBeyondTheMapNotOnTheLine()
        {
            var site = new Site(new[] { Loading(330f) }, goods: 2);
            site.StepUntil(() => site.There == 1 && site.Away == 1, 5, "one there, one beyond the map");
            BusService.Run first = site.Line.Runs.Single(r => r.At == 0), second = site.Line.Runs.Single(r => r != first);
            for (int i = 0; i < 180 * 60 * SimConstants.TicksPerSecond; i++)
            {
                site.Step();
                if (first.Agent >= 0) break;
                Assert.That(second.Agent, Is.LessThan(0), "nothing runs in while the only track is taken");
                Assert.That(second.Blocks, Is.Empty, "it holds no track");
            }

            site.StepUntil(() => second.At == 0 && second.InSiding, 240, "it comes in after");
            Assert.That(second.Stand.Tracks.Single().Track.Id, Is.GreaterThan(0));
        }

        [Test]
        public void ATrainWaitsOnAnArrivalTrackAndGoesOnToBeLoaded()
        {
            var site = new Site(new[] { Loading(330f), Arrival(330f) }, goods: 2, bypass: true);
            site.StepUntil(() => site.There == 1 && site.Away == 1, 5, "only a loading track is for new trains");
            BusService.Run first = site.Line.Runs.Single(r => r.At == 0), second = site.Line.Runs.Single(r => r != first);
            first.ReadyTick = ulong.MaxValue; // its loading takes for ever
            site.StepUntil(() => site.Waiting == 1, 180, "the other comes in and waits");
            Assert.That((second.Stand?.Waits, second.Lane >= 0, second.InSiding), Is.EqualTo(((bool?)true, true, false)), site.Report());
            List<float2> under = site.Under(site.Line.Runs.IndexOf(second));
            Assert.That(under.All(p => p.y > 19f && p.x > Points + 50f && p.x < Points + 380f), Is.True, $"the whole train is on the arrival track, clear of the line\n{site.Report()}");
            string before = site.State();
            site.SaveAndLoad();
            Assert.That(site.State(), Is.EqualTo(before));
            site.EditRoads();
            Assert.That(site.State(), Is.EqualTo(before));
            first = site.Line.Runs.Single(r => r.At == 0);
            second = site.Line.Runs.Single(r => r != first);
            first.ReadyTick = site.Tick + 1;
            site.StepUntil(() => first.Agent >= 0, 60, "the first gets out past it");
            site.StepUntil(() => second.At == 0 && second.InSiding, 60, "then it is loaded there");
            Assert.That(second.Stand.Waits, Is.False, site.Report());
        }

        [Test]
        public void AnArrivalTrackThatLeadsNowhereIsNotWaitedOn()
        {
            // Beside the loading track, a dead end as it is: from there a train could only go back out over the points.
            var site = new Site(new[] { Loading(330f), Arrival(330f) }, goods: 2);
            site.StepUntil(() => site.There == 1 && site.Away == 1, 5, "one there");
            BusService.Run first = site.Line.Runs.Single(r => r.At == 0);
            first.ReadyTick = ulong.MaxValue;
            for (int i = 0; i < 180 * 60 * SimConstants.TicksPerSecond; i++) site.Step();
            Assert.That((site.Waiting, site.Away), Is.EqualTo((0, 1)), site.Report());
            first.ReadyTick = site.Tick + 1;
            site.StepUntil(() => site.Line.Runs.Any(r => r != first && r.At == 0 && r.InSiding), 240, "the other has the loading track next");
        }

        [Test]
        public void NobodyWaitsOnTheOnlyWayOut()
        {
            var site = new Site(new[] { Loading(330f), Arrival(330f) }, goods: 2, inSeries: true);
            site.StepUntil(() => site.There == 1 && site.Away == 1, 5, "one there");
            BusService.Run first = site.Line.Runs.Single(r => r.At == 0);
            first.ReadyTick = ulong.MaxValue;
            for (int i = 0; i < 180 * 60 * SimConstants.TicksPerSecond; i++) site.Step();
            Assert.That((site.Waiting, site.Away), Is.EqualTo((0, 1)), site.Report());
            first.ReadyTick = site.Tick + 1;
            site.StepUntil(() => first.Agent >= 0, 60, "the first gets out");
        }

        [TestCase("beside the way, joined at both ends", 2, new[] { WaitBar.None })]
        [TestCase("a dead end", 1, new[] { WaitBar.LeadsNowhere })]
        [TestCase("the only way out", 1, new[] { WaitBar.ShutsIn })]
        [TestCase("both ways out", 2, new[] { WaitBar.None, WaitBar.ShutsIn })]
        [Category(TestCategories.Slow)]
        public void TheCardHasRoomForAsManyTrainsAsEverStandThere(string arrivals, int room, WaitBar[] bars)
        {
            bool both = bars.Length == 2, beside = both || bars[0] == WaitBar.None;
            var site = new Site(new[] { Loading(330f), Arrival(330f) }, goods: 3, bypass: beside, bothArrivals: both, inSeries: bars[0] == WaitBar.ShutsIn);
            site.Work.SetBars(false, BusService.WaitBars(site.Sim, site.Inputs[0]));
            List<TerminalTrack> found = site.Work.Tracks.Where(t => t.Role == FreightTrackRole.Arrival).OrderBy(t => t.Length).ToList();
            Assert.That(found.Select(TerminalModelBar), Is.EqualTo(bars), arrivals);
            Assert.That(site.Work.Tracks.Where(t => t.HasPlace).Select(TerminalModelBar), Is.All.EqualTo(WaitBar.Unknown), "trains are worked there");
            Assert.That(site.Work.Holds(null, site.Length), Is.EqualTo(room), arrivals);

            // The trains that run now say the same, for the tool that gives tracks a role.
            Dictionary<long, WaitBar> running = site.Service.WaitBars(Yard, false, TerminalStands.Tracks(site.Work, null));
            foreach (TerminalTrack t in found) Assert.That(running[t.Segment], Is.EqualTo(t.Bar), $"track {t.Segment}");
            Assert.That(site.Service.WaitBars(Yard, true, TerminalStands.Tracks(site.Work, null)), Is.Null, "no rolling road runs there");
            var barred = new Dictionary<long, WaitBar>();
            site.Service.AddBarred(barred);
            Assert.That(barred.Keys, Is.EquivalentTo(found.Where(t => t.Bar > WaitBar.None).Select(t => t.Segment)));

            // And so do the trains themselves: the first is loaded for ever, the others come as soon as they can.
            site.StepUntil(() => site.There == 1 && site.Away == 2, 5, "one is there");
            BusService.Run first = site.Line.Runs.Single(r => r.At == 0);
            first.ReadyTick = ulong.MaxValue;
            int most = 0;
            for (int i = 0; i < 180 * 60 * SimConstants.TicksPerSecond; i++)
            {
                site.Step();
                if (i % 60 == 0) site.ExpectNoneInAnother();
                most = math.max(most, site.There + site.Waiting);
            }

            Assert.That(most, Is.EqualTo(room), $"{arrivals}\n{site.Report()}");
        }

        static WaitBar TerminalModelBar(TerminalTrack t) => TerminalModel.BarOf(t);

        [Test]
        public void ALongTrainStandsDividedAndLeavesWhole()
        {
            var site = new Site(new[] { Loading(150f), Loading(150f) });
            Assert.That(site.Length, Is.GreaterThan(160f), "longer than either track");
            for (int round = 0; round < 2; round++)
            {
                site.StepUntil(() => site.There == 1 && site.Train(0).InSiding, 240, "it stands there");
                BusService.Run train = site.Train(0);
                Assert.That(train.Stand?.Tracks.Count, Is.EqualTo(2), site.Report());
                List<float2> under = site.Under(0);
                Assert.That(under.All(p => p.x < 0f && p.x > -150f), Is.True, $"all of it on its tracks\n{site.Report()}");
                Assert.That(under.Any(p => p.y < 0f) && under.Any(p => p.y > 0f), Is.True, "on both");
                Assert.That(site.Service.HeldBlocks, Is.EqualTo(2), $"and nothing else\n{site.Report()}");
                string before = site.State();
                site.SaveAndLoad();
                Assert.That(site.State(), Is.EqualTo(before));
                site.StepUntil(() => site.Train(0).Agent >= 0 && site.Sim.Agents[site.Train(0).Agent].Spawned, 180, "it sets off");
                Assert.That(site.Train(0).Stand, Is.Null);
                under = site.Under(0);
                Assert.That(under.Min(p => p.x), Is.GreaterThan(-151f), "no wagon past the buffer stop");
                for (int i = 1; i < under.Count; i++) Assert.That(math.distance(under[i], under[i - 1]), Is.LessThan(8f), "in one piece again");
            }
        }

        [Test]
        public void ATrainAtAGroundFrameHoldsTheLineAsBefore()
        {
            var site = new Site(new[] { Loading(330f), Loading(330f) }, goods: 1, connection: YardConnection.GroundFrame);
            site.StepUntil(() => site.There == 1, 5, "it is there");
            site.StepUntil(() => site.Train(0).At != 0 && site.Train(0).Agent >= 0, 180, "it leaves");
            site.StepUntil(() => site.Train(0).At == 0 && site.Train(0).Agent < 0, 240, "it comes back");
            Assert.That((site.Train(0).InSiding, site.Train(0).HeldUntil > site.Tick), Is.EqualTo((false, true)), $"its points are not locked yet\n{site.Report()}");
            Assert.That(site.Service.HeldBlocks, Is.GreaterThan(1), $"nor is the line free\n{site.Report()}");
            string before = site.State();
            site.SaveAndLoad();
            Assert.That(site.State(), Is.EqualTo(before));
            site.StepUntil(() => site.Train(0).InSiding, 10, "then it is on its track");
            Assert.That(site.Service.HeldBlocks, Is.EqualTo(1), $"that track and nothing else\n{site.Report()}");
        }

        [Test]
        public void GoodsAndLorryTrainsTakeTurnsOnATrackWithBoth()
        {
            Track both = Loading(330f);
            both.Ramp = true;
            var site = new Site(new[] { both }, goods: 1, lorries: 1);
            site.StepUntil(() => site.There == 1 && site.Away == 1, 5, "one has the track");
            var seen = new HashSet<TerminalServiceKind>();
            site.StepUntil(() =>
            {
                foreach ((BusService.Line line, BusService.Run run) in site.Trains)
                {
                    if (run.At == 0 && run.InSiding && run.Stand != null) seen.Add(line.Service);
                }

                return seen.Count == 2;
            }, 400, "both have had it");
        }

        [Test]
        public void ALorryTrainStandsAtTheFootOfItsRamp()
        {
            var site = new Site(new[] { new Track { Role = FreightTrackRole.Loading, Metres = 330f, Ramp = true }, Loading(330f) }, goods: 0, lorries: 1);
            site.StepUntil(() => site.There == 1, 5, "it is there");
            Func<float, (float3 at, float3 dir, bool onSurface)> pose = site.Service.StandingPose(site.Line, site.Train(0));
            float a = pose(0f).at.x, b = pose(site.Length).at.x;
            Assert.That(math.min(a, b), Is.EqualTo(-300f + 1f).Within(0.6f), "in line with it, a metre short");
        }

        static Track Ramp(float metres, bool twoPieces = false) => new Track { Role = FreightTrackRole.Loading, Metres = metres, Place = true, Ramp = true, TwoPieces = twoPieces };

        /// <summary>#2069: the locomotive in front, away from the ramp at x = <paramref name="foot"/>, and the last wagon a metre from its foot.</summary>
        static void ExpectWagonsAtTheRamp(Site site, float foot)
        {
            Func<float, (float3 at, float3 dir, bool onSurface)> pose = site.Service.StandingPose(site.Line, site.Train(0));
            float length = site.Line.ProfileFor(site.Train(0)).Length;
            Assert.That(pose(length).at.x, Is.EqualTo(foot + 1f).Within(0.6f), $"its last wagon, a metre short\n{site.Report()}");
            Assert.That(pose(0f).at.x, Is.EqualTo(foot + 1f + length).Within(0.6f), $"its locomotive at the other end\n{site.Report()}");
            Assert.That(pose(0f).dir.x, Is.GreaterThan(0.9f), "facing the line");
            Assert.That(BusService.TurnedAtRamp(site.Train(0)), Is.True);
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void ALorryTrainFromTheEdgeOfTheMapHasItsLastWagonAtTheRamp(
            [Values(YardConnection.Signalled, YardConnection.GroundFrame)] YardConnection connection, [Values] bool twoPieces)
        {
            var site = new Site(new[] { Ramp(330f, twoPieces) }, goods: 0, lorries: 1, connection: connection);
            site.StepUntil(() => site.There == 1, 5, "a new train is there");
            ExpectWagonsAtTheRamp(site, -300f);
            for (int round = 0; round < 2; round++)
            {
                site.StepUntil(() => site.Away == 1, 240, "it leaves the map");
                site.StepUntil(() => site.There == 1 && site.Train(0).InSiding, 240, "it comes in from the edge");
                ExpectWagonsAtTheRamp(site, -300f);
                string before = site.State();
                site.SaveAndLoad();
                Assert.That(site.State(), Is.EqualTo(before));
                site.EditRoads();
                Assert.That(site.State(), Is.EqualTo(before));
                ExpectWagonsAtTheRamp(site, -300f);
            }
        }

        /// <summary>A game saved with the locomotive at the ramp: the train is turned as it is loaded, and leaves.</summary>
        [Test]
        public void ALorryTrainSavedTheOtherWayRoundIsTurned()
        {
            var site = new Site(new[] { Ramp(330f) }, goods: 0, lorries: 1);
            site.StepUntil(() => site.There == 1, 5, "it is there");
            BusService.Run train = site.Train(0);
            BusService.StandLanes on = train.Stand.Tracks[0];
            int nose = 1 - on.FromRamp;
            (train.Lane, train.Distance) = on.At(nose, on.Front(nose, site.Length, true));
            Assert.That(BusService.TurnedAtRamp(train), Is.False);
            site.SaveAndLoad();
            ExpectWagonsAtTheRamp(site, -300f);
            site.StepUntil(() => site.Away == 1, 240, "it gets out");
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void ADividedLorryTrainHasWagonsAtEachRamp()
        {
            var site = new Site(new[] { Ramp(180f), Ramp(180f) }, goods: 0, lorries: 1);
            Assert.That(site.Length, Is.GreaterThan(150f), "longer than either track has beside its ramp");
            site.StepUntil(() => site.There == 1, 5, "a new train is there");
            site.StepUntil(() => site.Away == 1, 240, "it leaves the map");
            site.StepUntil(() => site.There == 1 && site.Train(0).InSiding, 240, "it comes in from the edge");
            Assert.That(site.Train(0).Stand.Tracks.Count, Is.EqualTo(2), site.Report());
            Func<float, (float3 at, float3 dir, bool onSurface)> pose = site.Service.StandingPose(site.Line, site.Train(0));
            List<float2> under = site.Under(0);
            Assert.That(under.Min(p => p.x), Is.GreaterThan(-150f), $"nothing on a ramp\n{site.Report()}");
            foreach (float side in new[] { -1f, 1f }) Assert.That(under.Where(p => p.y * side > 0f).Min(p => p.x), Is.LessThan(-140f), $"no gap to either\n{site.Report()}");
            Assert.That(pose(0f).dir.x, Is.GreaterThan(0.9f), "its locomotive faces the line");
            site.StepUntil(() => site.Away == 1, 240, "it gets out");
        }

        [Test]
        public void TrainsOfAnOldSaveInOnePlaceGoToTracksOfTheirOwn()
        {
            var site = new Site(new[] { Loading(330f), Loading(330f) }, goods: 3, stands: false);
            for (int i = 0; i < 120 * 60 * SimConstants.TicksPerSecond && site.Trains.Count(t => t.run.InSiding) < 2; i++) site.Step();
            Assert.That(site.Trains.Count(t => t.run.InSiding), Is.GreaterThanOrEqualTo(2), site.Report());
            Assert.That(site.Trains.Where(t => t.run.InSiding).Select(t => t.run.Lane).Distinct().Count(), Is.EqualTo(1), $"one in another, as they were\n{site.Report()}");
            site.Stands = true;
            site.SaveAndLoad();
            site.ExpectNoneInAnother();
            Assert.That(site.TracksTaken.Count, Is.EqualTo(2), site.Report());
            Assert.That(site.TracksTaken, Is.Unique, site.Report());
            Assert.That(site.Trains.Where(t => t.run.At == 0 && t.run.Agent < 0 && t.run.Stand == null).All(t => t.run.Lane < 0), Is.True, $"one more is not drawn\n{site.Report()}");
            string before = site.State();
            site.SaveAndLoad();
            Assert.That(site.State(), Is.EqualTo(before), "and so it stays");
            var left = new HashSet<BusService.Run>();
            site.StepUntil(() =>
            {
                foreach ((BusService.Line _, BusService.Run run) in site.Trains)
                {
                    if (run.Agent >= 0) left.Add(run);
                }

                return left.Count == 3;
            }, 400, "all of them run again");
        }

        public enum Then { RunsOn, IsSaved, IsEdited }

        /// <summary>Two tracks with a train each, and the second train's is closed while it is on its way there.</summary>
        static Site ClosedOnItsWay(YardConnection connection, bool noRole)
        {
            var site = new Site(new[] { Loading(330f), Loading(330f) }, goods: 2, connection: connection);
            site.StepUntil(() => site.There == 2, 5, "both there");
            site.Train(0).ReadyTick = ulong.MaxValue; // its loading takes for ever
            site.Train(1).ReadyTick = site.Tick + 1;
            site.StepUntil(() => site.Train(1).Agent >= 0 && site.Train(1).At == site.Line.OutsideIndex && site.Sim.Agents[site.Train(1).Agent].Spawned, 240, "the second is on its way in again");
            site.Closed = site.Train(1).Stand.Tracks.Single().Track.Id;
            site.ClosedHasNoRole = noRole;
            site.EditRoads();
            Assert.That(site.Train(1).Agent, Is.GreaterThanOrEqualTo(0), "its trip goes on");
            site.StepUntil(() => site.Train(1).At == 0 && site.Train(1).Agent < 0, 60, "it arrives");
            return site;
        }

        static void ExpectTurns(Site site)
        {
            site.Train(0).ReadyTick = site.Tick + 1;
            site.StepUntil(() => site.Line.IsAway(site.Train(0)), 120, "the first gets out");
            site.StepUntil(() => site.Train(1).At == 0 && site.Train(1).Agent < 0 && site.Train(1).Stand != null && !site.Train(1).Stand.Waits && site.Train(1).InSiding, 240, "the second has the track that is left");
        }

        /// <summary>A train that comes in to a track that is one no more must not keep the way to it, or the train on the other track never leaves it.</summary>
        [Test]
        [Category(TestCategories.Slow)]
        public void ATrainWhoseTrackIsClosedOnItsWayLetsTheOtherOut(
            [Values(YardConnection.Signalled, YardConnection.GroundFrame)] YardConnection connection, [Values] bool noRole, [Values] Then then)
        {
            Site site = ClosedOnItsWay(connection, noRole);
            for (int i = 0; i < 120 * 60 * SimConstants.TicksPerSecond; i++) site.Step();
            if (then == Then.IsSaved) site.SaveAndLoad();
            else if (then == Then.IsEdited) site.EditRoads();
            ExpectTurns(site);
        }

        /// <summary>A game saved with a train that has no track and still holds the way it came by.</summary>
        [Test]
        public void ASavedTrainThatKeptTheWayItCameByLetsGoOfIt()
        {
            Site site = ClosedOnItsWay(YardConnection.GroundFrame, true);
            BusService.Run train = site.Train(1);
            Assert.That((train.Stand, train.Onward.Count > 0, train.Blocks.Count > 0), Is.EqualTo(((BusService.Stand)null, true, true)), site.Report());
            train.Lane = -1;
            train.InSiding = true;
            train.HeldUntil = 0;
            site.SaveAndLoad();
            Assert.That((site.Train(1).At, site.Train(1).Blocks.Count, site.Train(1).Onward.Count), Is.EqualTo((0, 0, 0)), site.Report());
            Assert.That(site.Service.HeldBlocks, Is.EqualTo(1), $"the first one's track and nothing else\n{site.Report()}");
            ExpectTurns(site);
        }

        /// <summary>A save from before #1760 has a train on its way to a stop that is none of the terminal's tracks now, and all of those are taken.</summary>
        [Test]
        [Category(TestCategories.Slow)]
        public void ATrainOfAnOldSaveOnItsWayToNoTrackLetsTheOtherOut([Values(YardConnection.Signalled, YardConnection.GroundFrame)] YardConnection connection)
        {
            var site = new Site(new[] { Loading(330f), Loading(330f) }, goods: 2, connection: connection, stands: false);
            for (int i = 0; i < 240 * 60 * SimConstants.TicksPerSecond; i++)
            {
                site.Step();
                if (site.Train(0).At == 0 && site.Train(0).InSiding) site.Train(0).ReadyTick = ulong.MaxValue;
                if (site.Train(0).ReadyTick == ulong.MaxValue && site.Train(1).Agent >= 0 && site.Train(1).At == site.Line.OutsideIndex && site.Sim.Agents[site.Train(1).Agent].Spawned) break;
            }

            Assert.That((site.Train(0).InSiding, site.Train(1).Agent >= 0, site.Train(1).At), Is.EqualTo((true, true, site.Line.OutsideIndex)), site.Report());
            site.Closed = site.StopTrack;
            site.ClosedHasNoRole = true;
            site.Stands = true;
            site.SaveAndLoad();
            Assert.That(site.Train(0).Stand?.Tracks.Single().Track.Id, Is.Not.EqualTo(site.Closed), site.Report());
            Assert.That((site.Train(1).Agent >= 0, site.Train(1).Stand), Is.EqualTo((true, (BusService.Stand)null)), site.Report());
            site.StepUntil(() => site.Train(1).At == 0 && site.Train(1).Agent < 0, 60, "it arrives");
            for (int i = 0; i < 120 * 60 * SimConstants.TicksPerSecond; i++) site.Step();
            ExpectTurns(site);
        }

        [Test]
        public void ATrainCloseBehindAnotherWaitsInTheLoopWithATrackKeptForIt()
        {
            var site = new Site(new[] { Loading(330f), new Track { Role = FreightTrackRole.Loading, Metres = 330f, Ramp = true } }, goods: 1, lorries: 1, loop: true);
            site.StepUntil(() => site.There == 2, 5, "both there");
            foreach ((BusService.Line _, BusService.Run run) in site.Trains) run.ReadyTick = site.Tick + 1;
            site.StepUntil(() => site.Away == 2, 60, "both beyond the map");
            foreach ((BusService.Line _, BusService.Run run) in site.Trains) run.ReadyTick = site.Tick + 1;
            bool waited = false;
            site.StepUntil(() =>
            {
                foreach ((BusService.Line _, BusService.Run run) in site.Trains)
                {
                    if (run.Agent >= 0 || !run.ShortLeg) continue;
                    waited = true;
                    if (run.Stand == null || run.Stand.Waits) Assert.Fail($"it has no track to go on to\n{site.Report()}");
                }

                return site.There == 2;
            }, 120, "both there again");
            Assert.That(waited, Is.True, "the second waited on the way");
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void TrainsKeepApartThroughSavesAndEdits()
        {
            var site = new Site(new[] { Loading(330f), Loading(330f, true), new Track { Role = FreightTrackRole.Loading, Metres = 340f, Ramp = true }, Arrival(330f) }, goods: 4, lorries: 2, bypass: true, loop: true);
            var served = new Dictionary<(int line, int run), int>();
            var there = new HashSet<(int, int)>();
            for (int minute = 0; minute < 12 * 60; minute++)
            {
                for (int i = 0; i < 60 * SimConstants.TicksPerSecond; i++)
                {
                    site.Step();
                    if (i % 90 == 0) site.ExpectNoneInAnother();
                }

                foreach (BusService.Line line in site.Service.Lines)
                {
                    for (int i = 0; i < line.Runs.Count; i++)
                    {
                        var key = (line.Number, i);
                        if (line.Runs[i].At != 0 || !line.Runs[i].InSiding || line.Runs[i].Stand == null) there.Remove(key);
                        else if (there.Add(key)) served[key] = served.TryGetValue(key, out int n) ? n + 1 : 1;
                    }
                }

                string before = site.State();
                if (minute % 7 == 3) site.SaveAndLoad();
                else if (minute % 7 == 5) site.EditRoads();
                if (site.State() != before) Assert.Fail($"{(minute % 7 == 3 ? "the save" : "the edit")} changed the trains\n{before}\n{site.State()}\n{site.Report()}");
                site.ExpectNoneInAnother();
            }

            Assert.That(served.Count, Is.EqualTo(6), $"each has been there\n{site.Report()}");
            Assert.That(served.Values.All(n => n >= 2), Is.True, $"again and again: {string.Join(", ", served)}\n{site.Report()}");
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void HeldTrainsWaitInAPassingLoopNotBeforeThePoints([Values] bool loop)
        {
            var site = new Site(new[] { Loading(330f), Loading(330f) }, goods: 3, loop: loop);
            for (int i = 0; i < 240 * 60 * SimConstants.TicksPerSecond; i++)
            {
                site.Step();
                if (i % 60 == 0) site.ExpectNoneInAnother();
                foreach ((BusService.Line _, BusService.Run run) in site.Trains)
                {
                    if (run.Agent >= 0 || !run.ShortLeg) continue;
                    if (!loop) Assert.Fail($"never on the line itself\n{site.Report()}");
                    Lane lane = site.Sim.Network.Lanes[run.Lane];
                    if (math.abs(lane.Path.PointAt(run.Distance).z) <= 5f) Assert.Fail($"not on a track of the loop\n{site.Report()}");
                }
            }

            Assert.That(site.Line.DeparturesSoFar, Is.GreaterThan(3), $"and the trains run\n{site.Report()}");
        }
    }
}
