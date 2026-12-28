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
        const float Points = 200f, MapEdge = 1_200f;
        static readonly long Night = GameCalendar.ToMilliseconds(2027, 4, 14, 3);

        [SetUp]
        public void SetUp()
        {
            SignallingCosts.Current = null;
            FreightPlaceRules.Set(AllKinds());
        }

        [TearDown]
        public void TearDown()
        {
            SignallingCosts.Current = null;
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
            readonly bool m_Loop, m_InSeries;
            readonly YardConnection m_Connection;
            readonly int m_Goods, m_Lorries;
            public readonly RailFreightBook Book = new RailFreightBook();
            public TrafficSim Sim;
            public BusService Service;
            public ulong Tick;

            /// <summary>Whether the trains are given tracks of their own; before, they were not.</summary>
            public bool Stands = true;

            /// <param name="loop">The line has a passing loop on its way.</param>
            /// <param name="inSeries">The last track lies on the way to the others.</param>
            public Site(Track[] tracks, int goods = 1, int lorries = 0, bool loop = false, bool inSeries = false, YardConnection connection = YardConnection.Signalled, bool stands = true)
            {
                m_Tracks = tracks;
                m_Goods = goods;
                m_Lorries = lorries;
                m_Loop = loop;
                m_InSeries = inSeries;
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
                void Add(in Track t, long segment, long whole, float metres, bool place, float2 spot, float2 foot, long start, long end)
                {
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

                if (m_Loop)
                {
                    int near = Node(500f, 0f), a = Node(600f, 20f), b = Node(900f, 20f), c = Node(600f, -20f), d = Node(900f, -20f), far = Node(1_000f, 0f);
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
                void Line(TerminalServiceKind kind, int count)
                {
                    if (count == 0) return;
                    int number = FreightRouting.LineOf(work.Number, kind);
                    TerminalTrack at = work.Tracks.First(t => kind == TerminalServiceKind.RollingRoad ? t.HasRamp : t.HasPlace);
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
                    if (i % 20 == 0) ExpectNoneInAnother();
                }

                Assert.That(done(), Is.True, what);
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
                                if (math.distancesq(p, q) < 4f) Assert.Fail($"tick {Tick}: {all[a].name} and {all[b].name} are both at {p}");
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

            /// <summary>What each train is doing, for a comparison.</summary>
            public string State() => string.Join("; ", Trains.Select(t =>
                $"{t.run.At}/{t.run.Agent}/{t.run.InSiding}/{t.run.ShortLeg}/{t.run.HeldUntil}/{t.run.Distance:0.0}/{(t.run.Stand == null ? "-" : string.Join("+", t.run.Stand.Tracks.Select(s => s.Track.Id)) + (t.run.Stand.Waits ? "w" : ""))}" +
                $"/{string.Join(",", t.run.Blocks.OrderBy(b => b))}"));
        }

        [Test]
        public void EveryTrainHasATrackOfItsOwn([Values] bool twoPieces)
        {
            var site = new Site(new[] { Loading(330f, twoPieces), Loading(330f, twoPieces) }, goods: 3);
            site.StepUntil(() => site.There == 2, 5, "two stand there from the start");
            Assert.That(site.Trains.Where(t => t.run.At == 0).Select(t => t.run.Stand.Tracks.Single().Track.Id).Distinct().Count(), Is.EqualTo(2));
            Assert.That(site.Away, Is.EqualTo(1), "the third comes from beyond the map");
            Assert.That(site.Service.TrainsInSidings(Yard), Is.EqualTo(2));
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

            Assert.That(calls.Count, Is.EqualTo(3), "each gets its turn");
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
            var site = new Site(new[] { Loading(330f), Arrival(330f) }, goods: 2);
            site.StepUntil(() => site.There == 1 && site.Away == 1, 5, "only a loading track is for new trains");
            BusService.Run first = site.Line.Runs.Single(r => r.At == 0), second = site.Line.Runs.Single(r => r != first);
            first.ReadyTick = ulong.MaxValue; // its loading takes for ever
            site.StepUntil(() => site.Waiting == 1, 180, "the other comes in and waits");
            Assert.That((second.Stand.Waits, second.Lane >= 0, second.InSiding), Is.EqualTo((true, true, false)));
            Assert.That(site.Under(site.Line.Runs.IndexOf(second)).All(p => p.x < Points), Is.True, "clear of the line");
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
            Assert.That(second.Stand.Waits, Is.False);
        }

        [Test]
        public void NobodyWaitsOnTheOnlyWayOut()
        {
            var site = new Site(new[] { Loading(330f), Arrival(330f) }, goods: 2, inSeries: true);
            site.StepUntil(() => site.There == 1 && site.Away == 1, 5, "one there");
            BusService.Run first = site.Line.Runs.Single(r => r.At == 0);
            first.ReadyTick = ulong.MaxValue;
            for (int i = 0; i < 180 * 60 * SimConstants.TicksPerSecond; i++) site.Step();
            Assert.That((site.Waiting, site.Away), Is.EqualTo((0, 1)));
            first.ReadyTick = site.Tick + 1;
            site.StepUntil(() => first.Agent >= 0, 60, "the first gets out");
        }

        [Test]
        public void ALongTrainStandsDividedAndLeavesWhole()
        {
            var site = new Site(new[] { Loading(150f), Loading(150f) });
            Assert.That(site.Length, Is.GreaterThan(160f), "longer than either track");
            for (int round = 0; round < 2; round++)
            {
                site.StepUntil(() => site.There == 1 && site.Train(0).InSiding, 240, "it stands there");
                BusService.Run train = site.Train(0);
                Assert.That(train.Stand.Tracks.Count, Is.EqualTo(2));
                List<float2> under = site.Under(0);
                Assert.That(under.All(p => p.x < 0f && p.x > -150f), Is.True, "all of it on its tracks");
                Assert.That(under.Any(p => p.y < 0f) && under.Any(p => p.y > 0f), Is.True, "on both");
                Assert.That(site.Service.HeldBlocks, Is.EqualTo(2), "and nothing else");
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
            Assert.That((site.Train(0).InSiding, site.Train(0).HeldUntil > site.Tick), Is.EqualTo((false, true)), "its points are not locked yet");
            Assert.That(site.Service.HeldBlocks, Is.GreaterThan(1), "nor is the line free");
            string before = site.State();
            site.SaveAndLoad();
            Assert.That(site.State(), Is.EqualTo(before));
            site.StepUntil(() => site.Train(0).InSiding, 10, "then it is on its track");
            Assert.That(site.Service.HeldBlocks, Is.EqualTo(1));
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

        [Test]
        public void TrainsOfAnOldSaveInOnePlaceGoToTracksOfTheirOwn()
        {
            var site = new Site(new[] { Loading(330f), Loading(330f) }, goods: 3, stands: false);
            for (int i = 0; i < 120 * 60 * SimConstants.TicksPerSecond && site.Trains.Count(t => t.run.InSiding) < 2; i++) site.Step();
            Assert.That(site.Trains.Where(t => t.run.InSiding).Select(t => t.run.Lane).Distinct().Count(), Is.EqualTo(1), "one in another, as they were");
            site.Stands = true;
            site.SaveAndLoad();
            site.ExpectNoneInAnother();
            Assert.That(site.Trains.Where(t => t.run.Stand != null && t.run.At == 0).Select(t => t.run.Stand.Tracks.Single().Track.Id).Distinct().Count(), Is.EqualTo(math.min(2, site.There)));
            Assert.That(site.Trains.Where(t => t.run.At == 0 && t.run.Agent < 0 && t.run.Stand == null).All(t => t.run.Lane < 0), Is.True, "one more is not drawn");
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

        [Test]
        public void HeldTrainsWaitInAPassingLoopNotBeforeThePoints([Values] bool loop)
        {
            var site = new Site(new[] { Loading(330f), Loading(330f) }, goods: 3, loop: loop);
            for (int i = 0; i < 240 * 60 * SimConstants.TicksPerSecond; i++)
            {
                site.Step();
                if (i % 40 == 0) site.ExpectNoneInAnother();
                foreach ((BusService.Line _, BusService.Run run) in site.Trains)
                {
                    if (run.Agent >= 0 || !run.ShortLeg) continue;
                    Assert.That(loop, Is.True, "never on the line itself");
                    Lane lane = site.Sim.Network.Lanes[run.Lane];
                    Assert.That(math.abs(lane.Path.PointAt(run.Distance).z), Is.GreaterThan(5f), "on a track of the loop");
                }
            }

            Assert.That(site.Line.DeparturesSoFar, Is.GreaterThan(3), "and the trains run");
        }
    }
}
