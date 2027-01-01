using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// The tracks a drawn terminal's trains stand on (#1760, <see cref="TerminalStands"/>). Before, every train of a terminal
    /// went to one place and let go of the track there, so that two stood in each other. Now each has tracks of its own and
    /// keeps them, whichever of the terminal's services it runs for:
    /// <list type="bullet">
    /// <item>a train leaves the map's edge only for tracks it can have. Without any it stays beyond the map, where it holds
    /// nothing, and never waits on the running line; the first that asked goes first;</item>
    /// <item>while the tracks it is worked on are taken it waits on an arrival or a holding track, if those there can still
    /// get out past it, and goes on from there;</item>
    /// <item>one longer than any track stands divided over several (<see cref="StandingPose"/>), and is whole again as it
    /// leaves.</item>
    /// </list>
    /// A terminal whose tracks no train reaches (an old yard's, whose trains come in where they did) has none of this, nor
    /// has a parcel terminal, whose trains stand at a platform. Nothing here is saved: what a train holds is, and where it
    /// stands says the rest (<see cref="TakeSavedStands"/>).
    /// <para>
    /// A trip to a sorting yard (#1364) has tracks at both its ends: those of its terminal, and there the arrival and
    /// departure tracks, which it shares with the yard's own trains. It stays at one end until it can have a track at the other.
    /// </para>
    /// </summary>
    public sealed partial class BusService
    {
        /// <summary>Metres a train keeps from a buffer stop, where the track is long enough, and from the foot of a lorry ramp.</summary>
        const float BufferGap = 5f, RampGap = 1f;

        /// <summary>Tracks side by side in one segment, at most.</summary>
        const int MostTracksAbreast = 16;

        /// <summary>One of a terminal's tracks on the lanes: along its pieces, and back.</summary>
        public sealed class StandLanes
        {
            public StandTrack Track;
            public readonly List<long> Blocks = new List<long>();

            /// <summary>Its lanes each way, in order, and the metres along the track (that way) at which each begins; null where no train runs that way.</summary>
            public readonly List<(int lane, float from)>[] Ways = new List<(int, float)>[2];

            public float Length;

            /// <summary>The stretch trains stand on, along its first way: short of the buffer stop and of the ramp.</summary>
            public float Low, High;

            /// <summary>The middle of its places, along its first way.</summary>
            public float Spot;

            /// <summary>At which end its lorry ramp is: -1 the start of its first way, 1 the end, 0 none.</summary>
            public int RampEnd;

            /// <summary>The way trains come in.</summary>
            public int WayIn;

            /// <summary>The way that leads from its lorry ramp; -1 where there is no ramp, or no train runs that way.</summary>
            public int FromRamp => RampEnd == 0 || Ways[RampEnd > 0 ? 1 : 0] == null ? -1 : RampEnd > 0 ? 1 : 0;

            /// <summary>Where the front of a train stands there, metres along a way.</summary>
            public float Front(int way, float train, bool atRamp)
            {
                float half = train * 0.5f, centre = Spot;
                if (High - Low >= train) centre = math.clamp(centre, Low + half, High - half);
                else if (RampEnd == 0) centre = Length >= train ? math.clamp(centre, half, Length - half) : Length * 0.5f;
                if (RampEnd != 0 && (atRamp || High - Low < train)) centre = RampEnd > 0 ? High - half : Low + half;
                return way == 0 ? centre + half : Length - centre + half;
            }

            /// <summary>The lane <paramref name="along"/> metres along a way, and the metres along that; at its ends, the end.</summary>
            public (int lane, float along) At(int way, float along)
            {
                List<(int lane, float from)> lanes = Ways[way];
                int i = lanes.Count - 1;
                while (i > 0 && lanes[i].from >= along) i--;
                float length = (i + 1 < lanes.Count ? lanes[i + 1].from : Length) - lanes[i].from;
                return (lanes[i].lane, math.clamp(along - lanes[i].from, 0f, length));
            }

            public int WayOf(int lane)
            {
                for (int w = 0; w < 2; w++)
                {
                    if (Ways[w] != null && Ways[w].Exists(l => l.lane == lane)) return w;
                }

                return -1;
            }
        }

        /// <summary>The tracks of a line's terminal.</summary>
        public sealed class LineStands
        {
            public bool Rolling;

            /// <summary>The place in the line's round they are at, and its key: the lines with the same key share them.</summary>
            public int Index;
            public long Key;

            public readonly List<StandTrack> Tracks = new List<StandTrack>();

            /// <summary>The same, by the same place, on the lanes.</summary>
            public readonly List<StandLanes> On = new List<StandLanes>();

            /// <summary>Whether those there get out past waiting trains, by the blocks these stand on (<see cref="WayOutPast"/>).</summary>
            internal readonly Dictionary<string, bool> WaysOut = new Dictionary<string, bool>();

            public int IndexOf(long block) => On.FindIndex(t => t.Blocks.Contains(block));
        }

        /// <summary>The tracks a train has: the one it runs in on first, then those the rest of it stands on.</summary>
        public sealed class Stand
        {
            public readonly List<StandLanes> Tracks = new List<StandLanes>();

            /// <summary>The terminal's or the yard's tracks these are of.</summary>
            public LineStands Of;

            /// <summary>It only waits there for a track it is worked on.</summary>
            public bool Waits;

            public bool Has(long block) => Tracks.Exists(t => t.Blocks.Contains(block));

            public List<long> Blocks
            {
                get
                {
                    var blocks = new List<long>();
                    foreach (StandLanes t in Tracks) blocks.AddRange(t.Blocks);
                    return blocks;
                }
            }
        }

        public sealed partial class Line
        {
            /// <summary>The tracks its trains stand on at its terminal (#1760); null for every other line.</summary>
            public LineStands Stands;

            /// <summary>The same at the other end, where that is a sorting yard (#1364); null for every line but a trip to one.</summary>
            public LineStands FarStands;

            /// <summary>The tracks at a place of its round.</summary>
            public LineStands StandsAt(int index) => index == 0 ? Stands : index == 1 ? FarStands : null;

            public bool HasStands => Stands != null || FarStands != null;
        }

        /// <summary>The place in its round a train is at, or held short of; -1 for the depot.</summary>
        static int EndOf(Line line, Run run) => run.At < 0 ? -1 : run.ShortLeg ? (run.At + 1) % line.Round.Count : run.At;

        /// <summary>The tracks the train setting off now is to stand on; null when it goes elsewhere.</summary>
        Stand m_GoingTo;

        // ---------------------------------------------------------------- the tracks

        /// <summary>A line's tracks at a place of its round on the lanes, those its trains reach and get out of again; null without one they are worked on.</summary>
        LineStands StandsOf(Line line, IReadOnlyList<StandTrack> tracks, int index)
        {
            if (tracks == null || tracks.Count == 0 || !line.Freight || line.Travel != TravelMode.Train || OtherEnd(line, index) == index) return null;
            var lanes = new Dictionary<long, List<int>>();
            foreach (Lane lane in m_Sim.Network.Lanes)
            {
                if (lane.Kind != LaneKind.Rail || !CanStopOn(line, lane)) continue;
                long block = BlockOf(lane);
                if (!lanes.TryGetValue(block, out List<int> ways)) lanes[block] = ways = new List<int>();
                ways.Add(lane.Id);
            }

            var stands = new LineStands { Rolling = IsRollingRoad(line), Index = index, Key = line.Round[index].Key };
            Point other = line.Round[OtherEnd(line, index)];
            foreach (StandTrack t in tracks)
            {
                StandLanes on = OnLanes(t, lanes);
                if (on == null || (!t.Works(stands.Rolling) && !t.Waits)) continue;
                on.WayIn = -1;
                float seconds = 0f;
                for (int w = 0; w < 2; w++)
                {
                    if (on.Ways[w] == null) continue;
                    (int lane, float along) = on.At(w, on.Front(w, line.Profile.Length, stands.Rolling));
                    foreach ((int from, float start) in other.ToLeaveFrom)
                    {
                        Route way = Way(line, line.Profile, from, start, lane, along);
                        if (way == null || (on.WayIn >= 0 && way.Seconds >= seconds)) continue;
                        on.WayIn = w;
                        seconds = way.Seconds;
                    }
                }

                if (on.WayIn < 0 || (t.Works(stands.Rolling) && !GetsOut(line, stands, on, line.Profile))) continue;
                stands.Tracks.Add(t);
                stands.On.Add(on);
            }

            // One to wait on leads to those they are worked on.
            for (int i = stands.On.Count - 1; i >= 0; i--)
            {
                if (stands.Tracks[i].Works(stands.Rolling) || LeadsOn(line, stands, stands.On[i])) continue;
                stands.Tracks.RemoveAt(i);
                stands.On.RemoveAt(i);
            }

            return stands.Tracks.Exists(t => t.Works(stands.Rolling)) ? stands : null;
        }

        /// <summary>The far end of a freight line from one of its ends; the same place where it has none.</summary>
        static int OtherEnd(Line line, int index) => index != 0 ? 0 : line.FarIndex;

        Route Way(Line line, AgentProfile profile, int from, float start, int to, float end) =>
            m_Sim.Pathfinder.Find(line.Travel, profile.MaxSpeed, from, start, to, end, profile.BannedTurns, profile.LaneFilter, VehicleClasses.None, profile.RoadClassCost);

        bool GetsOut(Line line, LineStands stands, StandLanes on, AgentProfile profile)
        {
            for (int w = 0; w < 2; w++)
            {
                if (on.Ways[w] == null) continue;
                (int lane, float along) = on.At(w, on.Front(w, line.Profile.Length, IsRollingRoad(line)));
                if (Best(line.Travel, profile, lane, along, line.Round[OtherEnd(line, stands.Index)], out _, out _) != null) return true;
            }

            return false;
        }

        bool LeadsOn(Line line, LineStands stands, StandLanes from)
        {
            for (int i = 0; i < stands.On.Count; i++)
            {
                if (!stands.Tracks[i].Works(stands.Rolling)) continue;
                for (int w = 0; w < 2; w++)
                {
                    if (from.Ways[w] == null) continue;
                    (int lane, float along) = from.At(w, from.Front(w, line.Profile.Length, false));
                    if (Best(line.Travel, line.Profile, lane, along, PointOn(line, stands, stands.On[i], line.Profile.Length), out _, out _) != null) return true;
                }
            }

            return false;
        }

        StandLanes OnLanes(StandTrack track, Dictionary<long, List<int>> lanes)
        {
            TrafficNetwork network = m_Sim.Network;
            var on = new StandLanes { Track = track };
            var pieces = new List<List<int>>();
            foreach (StandPiece piece in track.Pieces)
            {
                List<int> found = null;
                long block = 0;
                float nearest = float.MaxValue;
                for (int i = 0; i < MostTracksAbreast; i++)
                {
                    long b = (long)(LaneNetworkBuilder.LaneKey((ulong)piece.Segment, i) & ~TrafficNetworkAdapter.ReverseKeyBit);
                    if (!lanes.TryGetValue(b, out List<int> at)) continue;
                    // Of tracks side by side, the one its places are on.
                    float away = piece.HasSpot ? LaneLocator.Project(network.Lanes[at[0]].Path, new float2(piece.SpotX, piece.SpotZ), out _) : 0f;
                    if (found != null && away >= nearest) continue;
                    (found, block, nearest) = (at, b, away);
                }

                if (found == null) return null;
                pieces.Add(found);
                on.Blocks.Add(block);
            }

            foreach (int first in pieces[0])
            {
                for (int w = 0; w < 2; w++)
                {
                    if (on.Ways[w] != null) continue;
                    // The first way runs from the first piece to the last, the other back.
                    var way = new List<int> { first };
                    for (int i = 1; i < pieces.Count; i++)
                    {
                        Lane last = network.Lanes[way[i - 1]];
                        int next = pieces[i].Find(l => w == 0 ? network.Lanes[l].From == last.To : network.Lanes[l].To == last.From);
                        if (!pieces[i].Contains(next) || (w == 0 ? network.Lanes[next].From != last.To : network.Lanes[next].To != last.From)) break;
                        way.Add(next);
                    }

                    if (way.Count < pieces.Count || (w == 1 && on.Ways[0] != null && on.Ways[0][0].lane == first)) continue;
                    if (w == 1) way.Reverse();
                    var from = new List<(int, float)>();
                    float at = 0f;
                    foreach (int l in way)
                    {
                        from.Add((l, at));
                        at += network.Lanes[l].Length;
                    }

                    on.Ways[w] = from;
                    on.Length = at;
                    break;
                }
            }

            if (on.Ways[0] == null && on.Ways[1] == null) return null;
            Lay(on);
            return on;
        }

        // Where on the track its places, its buffer stops and its ramp are.
        void Lay(StandLanes on)
        {
            TrafficNetwork network = m_Sim.Network;
            int way = on.Ways[0] != null ? 0 : 1;
            List<(int lane, float from)> lanes = on.Ways[way];
            float Along(float2 at)
            {
                float best = 0f, nearest = float.MaxValue;
                foreach ((int lane, float from) in lanes)
                {
                    float away = LaneLocator.Project(network.Lanes[lane].Path, at, out float along);
                    if (away < nearest) (best, nearest) = (from + along, away);
                }

                return way == 0 ? best : on.Length - best;
            }

            bool Ends(bool atStart)
            {
                Lane lane = network.Lanes[(atStart == (way == 0) ? lanes[0] : lanes[lanes.Count - 1]).lane];
                return OnlyWayAt(atStart == (way == 0) ? lane.From : lane.To, on);
            }

            on.Low = Ends(true) ? BufferGap : 0f;
            on.High = on.Length - (Ends(false) ? BufferGap : 0f);
            float sum = 0f;
            int spots = 0;
            foreach (StandPiece piece in on.Track.Pieces)
            {
                if (piece.HasFoot)
                {
                    float foot = Along(new float2(piece.FootX, piece.FootZ));
                    on.RampEnd = math.abs(foot - on.Track.RampMetres) < math.abs(on.Length - foot - on.Track.RampMetres) ? -1 : 1;
                    if (on.RampEnd < 0) on.Low = foot + RampGap;
                    else on.High = foot - RampGap;
                }

                if (!piece.HasSpot) continue;
                sum += Along(new float2(piece.SpotX, piece.SpotZ));
                spots++;
            }

            on.Spot = spots > 0 ? sum / spots : (on.Low + on.High) * 0.5f;
        }

        // Whether nothing but this track comes to a junction: its buffer stop.
        bool OnlyWayAt(int junction, StandLanes on)
        {
            foreach (Lane lane in m_Sim.Network.Lanes)
            {
                if (lane.Kind == LaneKind.Rail && (lane.From == junction || lane.To == junction) && !on.Blocks.Contains(BlockOf(lane))) return false;
            }

            return true;
        }

        /// <summary>A track as the place a train goes to, or leaves from: its front there either way.</summary>
        static Point PointOn(Line line, LineStands stands, StandLanes on, float train)
        {
            Point p = line.Round[stands.Index];
            p.All = null;
            p.Candidates = new List<(int lane, float along)>();
            for (int k = 0; k < 2; k++)
            {
                int w = k == 0 ? on.WayIn : 1 - on.WayIn;
                if (on.Ways[w] != null) p.Candidates.Add(on.At(w, on.Front(w, train, stands.Rolling)));
            }

            (p.Lane, p.Distance) = p.Candidates[0];
            return p;
        }

        Point PointOf(Line line, Run run, Stand stand) => PointOn(line, stand.Of, stand.Tracks[0], FirstRake(line, run, stand));

        /// <summary>Metres of a train on the first of its tracks: all of it, unless it is divided.</summary>
        float FirstRake(Line line, Run run, Stand stand) => stand.Tracks.Count > 1 ? RakesOf(line, run, stand)[1] : line.ProfileFor(run).Length;

        static List<float> RakesOf(Line line, Run run, Stand stand)
        {
            TransitVehicleType type = line.TypeOf(run);
            float train = line.ProfileFor(run).Length;
            int wagons = math.max(1, type.Cars - type.EndCars);
            float wagon = type.MiddleAssetId != null && AssetCatalog.Current?.Find(type.MiddleAssetId) is CatalogAsset one ? (float)one.Definition.DepthMetres : 0f;
            if (!(wagon > 0f) || wagon * wagons >= train) wagon = train / math.max(1, type.Cars);
            var room = new List<float>();
            foreach (StandLanes t in stand.Tracks) room.Add(math.max(0f, t.High - t.Low));
            return TrainRakes.Cuts(train, train - wagon * wagons, wagon, room);
        }

        // ---------------------------------------------------------------- who has which

        bool FreeFor(LineStands stands, int track, Run run) => !stands.On[track].Blocks.Exists(b => BlockHeld(b, run));

        static Stand StandOn(LineStands stands, List<int> tracks, bool waits)
        {
            var stand = new Stand { Of = stands, Waits = waits };
            foreach (int i in tracks) stand.Tracks.Add(stands.On[i]);
            return stand;
        }

        Stand WorkFor(Line line, Run run, LineStands stands)
        {
            List<int> on = TerminalStands.Work(stands.Tracks, line.ProfileFor(run).Length, stands.Rolling, run.Stock, i => FreeFor(stands, i, run));
            return on == null ? null : StandOn(stands, on, false);
        }

        /// <summary>Whether a train stands on a track of its own, not on its way there.</summary>
        bool OnItsStand(Run run) => run.Stand != null && run.Agent < 0 && run.Lane >= 0 && run.Stand.Has(BlockOf(m_Sim.Network.Lanes[run.Lane]));

        /// <summary>
        /// The tracks a train sets off for: those it has there already, else free ones to be worked on, else, coming in, one to
        /// wait on. False when it stays where it is for now, on its waiting track, at its other end or beyond the map.
        /// </summary>
        bool FindStand(Line line, Run run, LineStands stands, ulong tick, out Stand stand)
        {
            stand = run.Stand != null && run.Stand.Of == stands ? run.Stand : null;
            if (stand != null && !stand.Waits) return true;
            Stand work = WorkFor(line, run, stands);
            if (work != null && !OthersFirst(line, run, work, tick))
            {
                stand = work;
                return true;
            }

            if (stand != null) return !OnItsStand(run);
            int on = TerminalStands.Wait(stands.Tracks, line.ProfileFor(run).Length, i => FreeFor(stands, i, run) && WayOutPast(line, run, stands, stands.On[i]));
            if (on < 0) return false;
            stand = StandOn(stands, new List<int> { on }, true);
            return true;
        }

        /// <summary>
        /// Whether another train of the terminal goes first to tracks this one could have: one on a waiting track before one
        /// beyond the map, then the one that asked first. Only one that is about to ask again and could have them now.
        /// </summary>
        bool OthersFirst(Line line, Run run, Stand work, ulong tick)
        {
            bool here = OnItsStand(run) && run.Stand.Of == work.Of;
            int me = line.Runs.IndexOf(run);
            foreach (Line other in m_Lines)
            {
                LineStands same = SameStands(other, work.Of.Key);
                if (same == null || other.Suspended || !other.Powered) continue;
                for (int i = 0; i < other.Runs.Count; i++)
                {
                    Run w = other.Runs[i];
                    if (w == run || w.Agent >= 0 || w.WaitingSince == NotWaiting || w.Wants.Count > 0 || w.ReadyTick > tick + (ulong)BlockWaitTicks) continue;
                    if (w.Stand != null && w.Stand.Of == same ? !w.Stand.Waits : w.At < 0 || (w.At + 1) % other.Round.Count != same.Index) continue;
                    bool there = OnItsStand(w) && w.Stand.Of == same;
                    if (here != there ? here : !Core.Rail.SingleTrack.Before(w.WaitingSince, other.Number, i, run.WaitingSince, line.Number, me)) continue;
                    if (WorkFor(other, w, same)?.Tracks.Exists(t => t.Blocks.Exists(work.Has)) == true) return true;
                }
            }

            return false;
        }

        /// <summary>A line's tracks at the terminal or yard with a key; null when it has none there.</summary>
        static LineStands SameStands(Line line, long key) => line.Stands != null && line.Stands.Key == key ? line.Stands : line.FarStands != null && line.FarStands.Key == key ? line.FarStands : null;

        /// <summary>
        /// Whether the trains worked at a terminal still get out when one waits on <paramref name="wait"/>, beside those that
        /// wait there already. Nobody waits on the only way out: the train there and the one before it would stand for good.
        /// </summary>
        bool WayOutPast(Line line, Run run, LineStands stands, StandLanes wait)
        {
            var waiting = new List<long>();
            foreach (Line other in m_Lines)
            {
                LineStands same = SameStands(other, stands.Key);
                if (same == null) continue;
                foreach (Run w in other.Runs)
                {
                    if (w != run && w.Stand != null && w.Stand.Of == same && w.Stand.Waits) waiting.AddRange(w.Stand.Blocks);
                }
            }

            return WayOutPast(line, stands, waiting, wait);
        }

        /// <summary>The same with trains on the blocks <paramref name="waiting"/>.</summary>
        bool WayOutPast(Line line, LineStands stands, IEnumerable<long> waiting, StandLanes wait)
        {
            var shut = new SortedSet<long>(wait.Blocks);
            shut.UnionWith(waiting);
            string key = string.Join(",", shut);
            if (stands.WaysOut.TryGetValue(key, out bool open)) return open;
            AgentProfile past = Without(line, shut);
            open = true;
            for (int i = 0; open && i < stands.On.Count; i++)
            {
                if (stands.Tracks[i].Works(stands.Rolling)) open = GetsOut(line, stands, stands.On[i], past);
            }

            return stands.WaysOut[key] = open;
        }

        // ---------------------------------------------------------------- what the player is told of it

        /// <summary>
        /// On which of a terminal's tracks for waiting the trains of a line would not wait, by the segments of the track. Asked
        /// of what the trains go by themselves (<see cref="StandsOf"/>, <see cref="WayOutPast(Line, LineStands, IEnumerable{long}, StandLanes)"/>),
        /// one train after another as they would come: so the terminal's card counts the trains there is room for. The line
        /// need not run yet. Null when its trains do not reach the terminal's own tracks, or it has none to wait on.
        /// </summary>
        public static Dictionary<long, WaitBar> WaitBars(TrafficSim sim, BusLineInput input)
        {
            if (sim == null || input.Stands == null || !input.Stands.Exists(t => t.Waits)) return null;
            var trains = new BusService { m_Sim = sim };
            var locator = new LaneLocator(sim.Network);
            Line line = Build(locator, input);
            OpenOtherTracks(sim, input, line, locator);
            return trains.BarsFor(line, input.Stands);
        }

        /// <summary>The same for the lines that run to a terminal, with its tracks as they would be: for the tool that gives them a role. Null when none runs.</summary>
        public Dictionary<long, WaitBar> WaitBars(long yard, bool rolling, IReadOnlyList<StandTrack> tracks)
        {
            Line line = m_Sim == null ? null : m_Lines.Find(l => l.Freight && l.Round.Count > 0 && l.Round[0].Key == yard && IsRollingRoad(l) == rolling);
            return line == null ? null : BarsFor(line, tracks);
        }

        /// <summary>On which tracks of the terminals no train waits, by segment, and why.</summary>
        public void AddBarred(Dictionary<long, WaitBar> into)
        {
            foreach (KeyValuePair<long, FreightYard> yard in m_Yards)
            {
                if (yard.Value.Work == null) continue;
                foreach (TerminalTrack t in yard.Value.Work.Tracks)
                {
                    WaitBar bar = TerminalModel.BarOf(t);
                    if (bar > WaitBar.None) into[t.Segment] = bar;
                }
            }
        }

        Dictionary<long, WaitBar> BarsFor(Line line, IReadOnlyList<StandTrack> tracks)
        {
            LineStands stands = StandsOf(line, tracks, 0);
            if (stands == null) return null;
            var waiting = new List<long>();
            var taken = new HashSet<int>();
            float train = line.Profile.Length;
            int Next() => TerminalStands.Wait(stands.Tracks, train, i => !taken.Contains(i) && WayOutPast(line, stands, waiting, stands.On[i]));
            for (int on = Next(); on >= 0; on = Next())
            {
                taken.Add(on);
                waiting.AddRange(stands.On[on].Blocks);
            }

            var bars = new Dictionary<long, WaitBar>();
            foreach (StandTrack t in tracks)
            {
                if (!t.Waits) continue;
                int at = stands.Tracks.IndexOf(t);
                // One that is only too short for the train is nothing the way there could mend.
                WaitBar bar = at < 0 ? WaitBar.LeadsNowhere : taken.Contains(at) || t.Metres < train ? WaitBar.None : WaitBar.ShutsIn;
                foreach (StandPiece piece in t.Pieces) bars[piece.Segment] = bar;
            }

            return bars;
        }

        static AgentProfile Without(Line line, ICollection<long> blocks)
        {
            AgentProfile profile = line.Profile.Clone();
            System.Func<Lane, bool> keep = line.Profile.LaneFilter;
            profile.LaneFilter = lane => (keep == null || keep(lane)) && !blocks.Contains(BlockOf(lane));
            return profile;
        }

        /// <summary>
        /// Whether others get past a train held on <paramref name="block"/> short of its terminal: on a track of a passing loop,
        /// not on the running line.
        /// </summary>
        bool OthersPass(Line line, int fromLane, float fromDistance, Point to, long block) =>
            Best(line.Travel, Without(line, new[] { block }), fromLane, fromDistance, to, out _, out _) != null;

        /// <summary>What a train claims to run in: its way and all of its tracks. At a ground frame also the single track back out, which it keeps until the points are locked again.</summary>
        List<long> ClaimStand(Line line, List<long> way, int endLane, out List<long> onward)
        {
            var claim = new List<long>(way);
            foreach (long b in m_GoingTo.Blocks)
            {
                if (!claim.Contains(b)) claim.Add(b);
            }

            onward = new List<long>();
            if (m_GoingTo.Waits || m_GoingTo.Of.Index != 0 || !m_Yards.TryGetValue(line.Round[0].Key, out FreightYard yard) || !GroundFrame.Holds(yard.Work)) return claim;
            StandLanes on = m_GoingTo.Tracks[0];
            for (int k = 0; k < 2; k++)
            {
                int w = k == 0 ? on.WayOf(endLane) : 1 - on.WayOf(endLane);
                if (w < 0 || w > 1 || on.Ways[w] == null) continue;
                (int lane, float along) = on.At(w, on.Front(w, line.Profile.Length, m_GoingTo.Of.Rolling));
                Route back = Best(line.Travel, line.Profile, lane, along, line.Round[OtherEnd(line, 0)], out _, out _);
                if (back == null) continue;
                foreach (long b in BlocksOn(back))
                {
                    if (m_GoingTo.Has(b)) continue;
                    if (!m_Sections.Contains(b)) break;
                    onward.Add(b);
                    if (!claim.Contains(b)) claim.Add(b);
                }

                break;
            }

            return claim;
        }

        /// <summary>A train sets off with <paramref name="claim"/>: its tracks from now on are those it goes to, and it lets go of the ones it leaves but for what it runs over.</summary>
        void TakeStand(Run run, List<long> claim, List<long> onward)
        {
            Stand before = run.Stand;
            run.Stand = m_GoingTo;
            if (before == null || before == run.Stand) return;
            foreach (long b in before.Blocks)
            {
                if (claim.Contains(b) || onward.Contains(b) || OnTail(run, b) || (run.Stand != null && run.Stand.Has(b))) continue;
                LetGo(b, run);
                run.Blocks.Remove(b);
            }
        }

        /// <summary>A train is lost or finds no way: its tracks are free.</summary>
        void LeaveStand(Run run)
        {
            if (run.Stand == null) return;
            run.Stand = null;
            Release(run);
        }

        /// <summary>A train stands on its tracks: it lets go of the way it came by.</summary>
        void StandThere(Line line, Run run)
        {
            float room = 0f;
            foreach (StandLanes t in run.Stand.Tracks) room += t.Track.Metres;
            foreach (long b in run.Onward) LetGo(b, run);
            run.Onward.Clear();
            // One longer than all the tracks there keeps what its tail is still on.
            if (room + 1f >= line.ProfileFor(run).Length) run.Tail.RemoveAll(x => !run.Stand.Has(x.block));
            run.InSiding = true;
            Release(run);
        }

        /// <summary>Its wagons were changed for others where it stands: longer than before, it takes another track if there is one.</summary>
        void FitStand(Line line, Run run)
        {
            if (run.Stand == null || run.Stand.Waits || run.Lane < 0) return;
            LineStands stands = run.Stand.Of;
            int first = stands.On.IndexOf(run.Stand.Tracks[0]);
            float train = line.ProfileFor(run).Length;
            float held = 0f;
            foreach (StandLanes t in run.Stand.Tracks) held += t.Track.Metres;
            List<int> on = first < 0 || held >= train ? null : TerminalStands.Divided(stands.Tracks, train, stands.Rolling, i => FreeFor(stands, i, run), first);
            if (on != null && on[0] == first)
            {
                run.Stand = StandOn(stands, on, false);
                Hold(run, run.Stand.Blocks);
            }

            PutOn(line, run);
        }

        /// <summary>
        /// The way a rolling road's train stands at its ramp (#2069): facing away from it, so that its last wagon is at the foot and
        /// the lorries drive on there. The locomotive that brought it in nose first has run round it by then, as one that hauls
        /// coaches does at a terminus. -1 for every other train, and one that only waits.
        /// </summary>
        static int WayAtRamp(Stand stand) => stand.Of.Rolling && !stand.Waits ? stand.Tracks[0].FromRamp : -1;

        /// <summary>Whether a rolling road's train stands at its ramp with its last wagon at the foot (<see cref="WayAtRamp"/>), for who draws the lorries on its wagons.</summary>
        public static bool TurnedAtRamp(Run run) => run.Agent < 0 && run.Lane >= 0 && run.Stand != null && WayAtRamp(run.Stand) is int way && way >= 0 && run.Stand.Tracks[0].WayOf(run.Lane) == way;

        /// <summary>Puts a standing train where it stands on its tracks: away from a lorry ramp, else the way it is facing where it is on them.</summary>
        void PutOn(Line line, Run run)
        {
            StandLanes on = run.Stand.Tracks[0];
            int way = WayAtRamp(run.Stand);
            if (way < 0 && run.Lane >= 0) way = on.WayOf(run.Lane);
            if (way < 0) way = on.WayIn;
            (run.Lane, run.Distance) = on.At(way, on.Front(way, FirstRake(line, run, run.Stand), run.Stand.Of.Rolling));
        }

        /// <summary>
        /// Whether a train is worked on a running line, for want of any other way through (#1760): the others wait behind it, so it is
        /// worked at any hour and leaves as soon as it is.
        /// </summary>
        static bool OnRunningLine(Run run) => run.Stand != null && !run.Stand.Waits && run.Stand.Tracks.Exists(t => t.Track.OnLine);

        // ---------------------------------------------------------------- without a track

        /// <summary>
        /// A train that is at its terminal, or at a sorting yard, but has no track (it is new, or the tracks or an old save left it
        /// none): it is given one as soon as one is free. Until then it is nowhere on the map, with its goods, and holds nothing:
        /// the way it came by to a track that is gone would keep the others from ever leaving theirs.
        /// </summary>
        bool Settle(Line line, Run run, LineStands stands)
        {
            Stand stand = WorkFor(line, run, stands);
            run.Lane = -1;
            run.InSiding = true; // off the running line; with nobody's place in the queue to leave
            run.HeldUntil = 0;
            run.Onward.Clear();
            run.Tail.Clear();
            Release(run);
            if (stand == null) return false;
            run.Stand = stand;
            Hold(run, stand.Blocks);
            PutOn(line, run);
            return true;
        }

        /// <summary>A terminal's new train appears on a free track; without one it comes in from beyond the map, or where its line does not leave it tries again.</summary>
        void Appear(Line line, Run run, ulong tick, int hour)
        {
            run.FromDepot = false;
            run.HeldUntil = 0;
            run.Battery.Recharge();
            for (int index = 0; index < 2; index++)
            {
                LineStands stands = line.StandsAt(index);
                if (stands == null || !Settle(line, run, stands)) continue;
                run.At = index;
                Arrive(line, run, index, tick, hour);
                return;
            }

            run.InSiding = false;
            if (line.OutsideIndex < 0)
            {
                run.ReadyTick = tick + (ulong)RetryTicks;
                return;
            }

            run.At = line.OutsideIndex;
            Arrive(line, run, line.OutsideIndex, tick, hour);
        }

        /// <summary>
        /// The tracks a train has by the lane it stands on, or comes in on: that track, and where the train is divided those it
        /// had (<paramref name="before"/>) or holds. Null when that is no track of its terminal, or another train's now.
        /// </summary>
        Stand StandAt(Line line, Run run, LineStands stands, int lane, Stand before)
        {
            int first = lane >= 0 && lane < m_Sim.Network.Lanes.Count ? stands.IndexOf(BlockOf(m_Sim.Network.Lanes[lane])) : -1;
            if (first < 0 || !FreeFor(stands, first, run)) return null;
            if (!stands.Tracks[first].Works(stands.Rolling)) return StandOn(stands, new List<int> { first }, true);
            float train = line.ProfileFor(run).Length;
            bool Had(int i) => FreeFor(stands, i, run) && (i == first || stands.On[i].Blocks.TrueForAll(run.Blocks.Contains) || (before != null && before.Tracks.Exists(t => t.Track.Id == stands.Tracks[i].Id)));
            if (stands.Tracks[first].Metres + 0.01f >= train) return StandOn(stands, new List<int> { first }, false);
            List<int> on = TerminalStands.Divided(stands.Tracks, train, stands.Rolling, Had, first) ?? TerminalStands.Divided(stands.Tracks, train, stands.Rolling, i => FreeFor(stands, i, run), first);
            return StandOn(stands, on != null && on[0] == first ? on : new List<int> { first }, false);
        }

        /// <summary>The tracks a train held short of its terminal has kept for itself, by what it holds.</summary>
        Stand StandHeld(Run run, LineStands stands, Stand before)
        {
            var work = new List<int>();
            int wait = -1;
            for (int i = 0; i < stands.On.Count; i++)
            {
                bool had = before != null ? before.Tracks.Exists(t => t.Track.Id == stands.Tracks[i].Id) : stands.On[i].Blocks.TrueForAll(run.Blocks.Contains);
                if (!had || !FreeFor(stands, i, run)) continue;
                if (stands.Tracks[i].Works(stands.Rolling)) work.Add(i);
                else wait = i;
            }

            if (work.Count == 0) return wait < 0 ? null : StandOn(stands, new List<int> { wait }, true);
            work.Sort((a, b) => stands.Tracks[a].Metres != stands.Tracks[b].Metres ? stands.Tracks[b].Metres.CompareTo(stands.Tracks[a].Metres) : a.CompareTo(b));
            return StandOn(stands, work, false);
        }

        /// <summary>
        /// A standing train keeps its tracks when the lines are built again or loaded; the one it had is another's or gone: one at its
        /// terminal is given another later (<see cref="SettleStands"/>), one that waited there goes back beyond the map.
        /// False for a train held at a passing place, which stands there as any other.
        /// </summary>
        bool KeepStand(Line line, Run run)
        {
            Stand before = run.Stand;
            run.Stand = null;
            LineStands stands = line.StandsAt(EndOf(line, run));
            if (stands == null) return false;
            Stand stand = StandAt(line, run, stands, run.Lane, before);
            if (run.ShortLeg && stand == null && stands.IndexOf(BlockOf(m_Sim.Network.Lanes[run.Lane])) < 0)
            {
                run.Stand = StandHeld(run, stands, before);
                if (run.Stand != null) Hold(run, run.Stand.Blocks);
                return false;
            }

            if (run.ShortLeg && (stand == null || !stand.Waits))
            {
                run.ShortLeg = false;
                run.WaitingSince = NotWaiting;
                run.Wants.Clear();
                run.Tail.Clear();
                run.Lane = -1;
                Release(run);
                return true;
            }

            bool moved = stand != null && !stand.Tracks[0].Blocks.TrueForAll(run.Blocks.Contains);
            run.Stand = stand;
            if (stand == null)
            {
                run.Lane = -1;
                run.InSiding = true;
                run.HeldUntil = 0;
                run.Onward.Clear();
                run.Tail.Clear();
                Release(run);
                return true;
            }

            Hold(run, stand.Blocks);
            if (run.HeldUntil == 0 && !run.ShortLeg)
            {
                // An old save's: it stood where every train of the terminal did, or with its locomotive at the ramp (#2069).
                if (moved || (WayAtRamp(stand) >= 0 && !TurnedAtRamp(run))) PutOn(line, run);
                StandThere(line, run);
            }
            else
            {
                run.InSiding = false;
            }

            return true;
        }

        /// <summary>A train on its way in keeps the tracks it goes to.</summary>
        void KeepStandAhead(Line line, Run run)
        {
            Stand before = run.Stand;
            run.Stand = null;
            LineStands stands = run.Agent < 0 || run.At < 0 ? null : line.StandsAt((run.At + 1) % line.Round.Count);
            if (stands == null) return;
            run.Stand = StandAt(line, run, stands, run.NextLane, before) ?? StandHeld(run, stands, before);
            if (run.Stand != null) Hold(run, run.Stand.Blocks);
        }

        /// <summary>Trains at a terminal without a track are given the free ones, in the order of the lines and their trains.</summary>
        void SettleStands()
        {
            foreach (Line line in m_Lines)
            {
                if (!line.HasStands) continue;
                foreach (Run run in line.Runs)
                {
                    if (run.Agent < 0 && !run.ShortLeg && run.Stand == null && line.StandsAt(run.At) is LineStands stands) Settle(line, run, stands);
                }
            }
        }

        /// <summary>In saves from before #1760 a train beyond the map may hold the track on from where it comes in: a terminal's, where another stands.</summary>
        void LetGoAway()
        {
            foreach (Line line in m_Lines)
            {
                foreach (Run run in line.Runs)
                {
                    if (line.Travel != TravelMode.Train || !line.IsAway(run)) continue;
                    run.Onward.Clear();
                    run.Tail.Clear();
                    Release(run);
                }
            }
        }

        /// <summary>
        /// The tracks of loaded trains, from what they hold and where they stand. In a save from before (#1760) several may
        /// stand in one place holding nothing: the first keeps it, the others go to free tracks, and one there is none for waits
        /// off the map with its goods until there is.
        /// </summary>
        void TakeSavedStands()
        {
            foreach (Line line in m_Lines)
            {
                if (!line.HasStands) continue;
                foreach (Run run in line.Runs) KeepStandAhead(line, run);
            }

            foreach (Line line in m_Lines)
            {
                if (!line.HasStands) continue;
                foreach (Run run in line.Runs)
                {
                    if (run.Agent < 0 && run.Lane >= 0) KeepStand(line, run);
                }
            }

            SettleStands();
        }

        // ---------------------------------------------------------------- how it is seen

        /// <summary>
        /// Where the cars of a train that stands on tracks of its own are: for metres behind its front, the place on the
        /// centre line, the way it faces and whether that lies on the ground. A divided train's rakes stand each on its own
        /// track, the same way round. Null for any other train, which is one piece behind its front.
        /// </summary>
        public System.Func<float, (float3 at, float3 dir, bool onSurface)> StandingPose(Line line, Run run)
        {
            if (!line.HasStands || m_Sim == null || !OnItsStand(run)) return null;
            Stand stand = run.Stand;
            TrafficNetwork network = m_Sim.Network;
            int first = stand.Tracks[0].WayOf(run.Lane);
            if (first < 0) return null;
            if (stand.Tracks.Count > 1 && !run.InSiding && !GroundFrame.OnTheWayIn(run.HeldUntil, run.ArrivedTick)) return null; // whole again, on its way out
            List<float> cuts = stand.Tracks.Count > 1 ? RakesOf(line, run, stand) : new List<float> { 0f, line.ProfileFor(run).Length };
            float3 facing = network.Lanes[run.Lane].Path.DirectionAt(run.Distance);
            var ways = new int[stand.Tracks.Count];
            for (int i = 0; i < ways.Length; i++)
            {
                StandLanes t = stand.Tracks[i];
                ways[i] = i == 0 ? first : t.Ways[0] == null ? 1 : t.Ways[1] == null || math.dot(network.Lanes[t.Ways[0][0].lane].Path.DirectionAt(0f), facing) >= 0f ? 0 : 1;
            }

            return back =>
            {
                int k = 0;
                while (k < cuts.Count - 2 && back >= cuts[k + 1]) k++;
                k = math.min(k, ways.Length - 1);
                StandLanes t = stand.Tracks[k];
                float along = t.Front(ways[k], cuts[k + 1] - cuts[k], stand.Of.Rolling) - (back - cuts[k]);
                (int lane, float on) = t.At(ways[k], along);
                Lane l = network.Lanes[lane];
                float3 dir = l.Path.DirectionAt(on);
                float past = along < 0f ? along : along > t.Length ? along - t.Length : 0f;
                return (l.Path.PointAt(on) + dir * past, dir, l.OnSurface);
            };
        }

        /// <summary>Whether a standing train is divided over several tracks, for who draws its cars.</summary>
        public static bool Divided(Run run) => run.Stand != null && run.Stand.Tracks.Count > 1;
    }
}
