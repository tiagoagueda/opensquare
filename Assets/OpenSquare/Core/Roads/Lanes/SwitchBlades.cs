// The movable blades of central-rail tram switches and the way each lies (#1284). OpenSquare's own (MIT).

using System;
using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;
using Vector3 = System.Numerics.Vector3;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// Which way a set of facing points lies, as the traffic knows it (#1284): the turns (traffic turn ids)
    /// they moved from and to, and how far they have moved. Not <see cref="Known"/> until a tram has asked
    /// for them, or where the traffic keeps no points.
    /// </summary>
    public readonly struct BladeLie
    {
        public readonly bool Known;
        public readonly int To, From;

        /// <summary>0 (lying for <see cref="From"/>) to 1 (lying for <see cref="To"/>).</summary>
        public readonly float Thrown;

        public BladeLie(bool known, int to, int from, float thrown)
        {
            Known = known;
            To = to;
            From = from;
            Thrown = thrown;
        }
    }

    /// <summary>What the traffic tells of tram switches, for their blades to follow (#1284).</summary>
    public interface IBladeSource
    {
        /// <summary>How the facing points at the end of traffic lane <paramref name="lane"/> lie.</summary>
        BladeLie PointsAt(int lane);

        /// <summary>Whether a tram is on this traffic turn, or has been let onto it.</summary>
        bool TramTakes(int turn);
    }

    /// <summary>
    /// The movable blade of one central-rail switch (#1261, #1284): one flexible rail from the toe, which lies
    /// along one of two or more roads. It follows the traffic's points where the toe is a facing switch they
    /// know, and else the tram that passes: at a switch met from behind the blade is pushed or set over to the
    /// road the tram comes off. Between trams it stays as it was left.
    /// </summary>
    public sealed class SwitchBlade
    {
        /// <summary>One road past the blade: the network turns along it (one each way on single track) and its line from the toe.</summary>
        public sealed class Road
        {
            /// <summary>The lane beyond the junction.</summary>
            public int FarLane;

            /// <summary>The lane network's turns along it.</summary>
            public readonly List<int> NetTurns = new List<int>();

            /// <summary>The same turns in the traffic network (<see cref="SwitchBlades.Link"/>).</summary>
            public readonly List<int> Turns = new List<int>();

            public bool Facing, Diverging;

            public List<Vector3> Line;
        }

        /// <summary>A blade takes as long to move as the traffic's points (<see cref="TramPoints.ThrowTicks"/>), seconds.</summary>
        public static readonly float MoveSeconds = TramPoints.ThrowTicks / (float)SimConstants.TicksPerSecond;

        public int Junction;

        /// <summary>The lane whose end at the junction the toe is.</summary>
        public int Lane;

        /// <summary>The blade's length from the toe, metres.</summary>
        public float Length;

        public readonly List<Road> Roads = new List<Road>();

        /// <summary>The traffic lane a tram comes up to the toe on, or -1 (a switch only met from behind).</summary>
        public int TrafficLane = -1;

        /// <summary>The roads it moves between (indices in <see cref="Roads"/>), and how far it has: 1 lies along <see cref="To"/>.</summary>
        public int From, To;

        public float Thrown = 1f;

        /// <summary>Follows the traffic for <paramref name="seconds"/>; true when the blade moved.</summary>
        public bool Follow(IBladeSource source, float seconds)
        {
            int from = From, to = To;
            float thrown = Thrown;
            BladeLie points = TrafficLane >= 0 ? source.PointsAt(TrafficLane) : default;
            int lies = points.Known ? RoadOf(points.To) : -1;
            if (lies >= 0)
            {
                int before = RoadOf(points.From);
                To = lies;
                From = before >= 0 ? before : lies;
                Thrown = Math.Max(0f, Math.Min(1f, points.Thrown));
            }
            else
            {
                if (Thrown < 1f)
                {
                    Thrown = Math.Min(1f, Thrown + Math.Max(0f, seconds) / MoveSeconds);
                }
                else if (!Taken(source, To))
                {
                    for (int r = 0; r < Roads.Count; r++)
                    {
                        if (r == To || !Taken(source, r)) continue;
                        From = To;
                        To = r;
                        Thrown = 0f;
                        break;
                    }
                }
            }

            return from != From || to != To || thrown != Thrown;
        }

        int RoadOf(int turn)
        {
            for (int r = 0; r < Roads.Count; r++)
            {
                if (Roads[r].Turns.Contains(turn)) return r;
            }

            return -1;
        }

        bool Taken(IBladeSource source, int road)
        {
            foreach (int t in Roads[road].Turns)
            {
                if (source.TramTakes(t)) return true;
            }

            return false;
        }

        /// <summary>The blade as it lies now, as boxes to draw.</summary>
        public List<SwitchPart> Parts() => SwitchParts.CentralRailBlade(Roads[From].Line, Roads[To].Line, Thrown, Length);
    }

    /// <summary>Finds the blades of a lane network's central-rail switches and ties them to the traffic (#1284).</summary>
    public static class SwitchBlades
    {
        /// <summary>
        /// Whether a turn's rail starts at a blade (<paramref name="atStart"/>: another road leaves or enters the
        /// toe at the turn's start) and ends at one. Such a turn has no fixed rail there
        /// (<see cref="CentralRail.FixedRail"/>): the blade is drawn along the road it lies for.
        /// </summary>
        public static void AtBlades(LaneNetwork network, int turn, out bool atStart, out bool atEnd)
        {
            atStart = atEnd = false;
            NetTurn t = network.Turns[turn];
            if (t.SwitchSize == 0) return;
            NetJunction junction = network.Junctions[t.Junction];
            for (int o = junction.TurnStart; o < junction.TurnStart + junction.TurnCount; o++)
            {
                NetTurn other = network.Turns[o];
                if (o == turn || other.SwitchSize == 0) continue;
                atStart |= other.From == t.From && other.To != t.To || other.To == t.From && other.From != t.To;
                atEnd |= other.To == t.To && other.From != t.From || other.From == t.To && other.To != t.From;
            }
        }

        /// <summary>The blade length of the switch a turn passes, metres.</summary>
        public static float LengthOf(in NetTurn turn) =>
            CentralRail.BladeLength(RailSwitches.Of(turn.SwitchSize)?.Radius ?? CentralRail.TightestCurveMetres);

        public static List<SwitchBlade> Find(LaneNetwork network)
        {
            var found = new List<SwitchBlade>();
            if (network?.Turns == null) return found;
            var byToe = new Dictionary<(int junction, int lane), SwitchBlade>();
            for (int t = 0; t < network.Turns.Length; t++)
            {
                NetTurn turn = network.Turns[t];
                if (turn.SwitchSize == 0 || !CentralRail.Is(network.Lanes[turn.From].GaugeMm)) continue;
                AtBlades(network, t, out bool atStart, out bool atEnd);
                if (atStart) Add(network, found, byToe, t, true);
                if (atEnd) Add(network, found, byToe, t, false);
            }

            foreach (SwitchBlade blade in found)
            {
                // Until a tram comes it lies for the straight road, of a loop's two the one a tram comes up to.
                int best = 0;
                for (int r = 1; r < blade.Roads.Count; r++)
                {
                    if (Rank(blade.Roads[r]) < Rank(blade.Roads[best])) best = r;
                }

                blade.From = blade.To = best;
            }

            return found;
        }

        static int Rank(SwitchBlade.Road road) => (road.Diverging ? 2 : 0) + (road.Facing ? 0 : 1);

        static void Add(LaneNetwork network, List<SwitchBlade> found, Dictionary<(int junction, int lane), SwitchBlade> byToe, int t, bool facing)
        {
            NetTurn turn = network.Turns[t];
            int toe = facing ? turn.From : turn.To, far = facing ? turn.To : turn.From;
            if (!byToe.TryGetValue((turn.Junction, toe), out SwitchBlade blade))
            {
                byToe[(turn.Junction, toe)] = blade = new SwitchBlade { Junction = turn.Junction, Lane = toe, Length = float.MaxValue };
                found.Add(blade);
            }

            SwitchBlade.Road road = blade.Roads.Find(r => r.FarLane == far);
            if (road == null)
            {
                road = new SwitchBlade.Road { FarLane = far, Line = TrackSwitches.Road(network, t, facing), Diverging = turn.Diverging };
                blade.Roads.Add(road);
            }

            road.Facing |= facing;
            road.NetTurns.Add(t);
            blade.Length = Math.Min(blade.Length, Math.Min(LengthOf(turn), turn.Curve.Length()));
        }

        /// <summary>After a road edit: each blade that was there before, at the same lane's end, lies as it did.</summary>
        public static void Keep(IReadOnlyList<SwitchBlade> before, LaneNetwork was, IReadOnlyList<SwitchBlade> blades, LaneNetwork network)
        {
            if (was == null || network == null || before.Count == 0 || blades.Count == 0) return;
            var lay = new Dictionary<(ulong toe, bool end), ulong>();
            foreach (SwitchBlade b in before) lay[(was.Lanes[b.Lane].Key, was.Lanes[b.Lane].ToJunction == b.Junction)] = was.Lanes[b.Roads[b.To].FarLane].Key;
            foreach (SwitchBlade b in blades)
            {
                if (!lay.TryGetValue((network.Lanes[b.Lane].Key, network.Lanes[b.Lane].ToJunction == b.Junction), out ulong far)) continue;
                int road = b.Roads.FindIndex(r => network.Lanes[r.FarLane].Key == far);
                if (road >= 0) b.From = b.To = road;
            }
        }

        /// <summary>
        /// Ties the blades to the traffic network built from the same lanes: the traffic lane that ends at each
        /// toe and the traffic turns along each road, by the lanes' ids (<see cref="Traffic.Lane.RoadId"/>).
        /// </summary>
        public static void Link(IReadOnlyList<SwitchBlade> blades, LaneNetwork network, TrafficNetwork traffic)
        {
            if (blades.Count == 0) return;
            Dictionary<ulong, List<Traffic.Lane>> byRoad = TrackLanes(traffic);
            foreach (SwitchBlade blade in blades)
            {
                blade.TrafficLane = TrafficLaneOf(network.Lanes[blade.Lane], blade.Junction, true, byRoad);
                foreach (SwitchBlade.Road road in blade.Roads)
                {
                    road.Turns.Clear();
                    foreach (int t in road.NetTurns)
                    {
                        NetTurn turn = network.Turns[t];
                        int from = TrafficLaneOf(network.Lanes[turn.From], turn.Junction, true, byRoad), to = TrafficLaneOf(network.Lanes[turn.To], turn.Junction, false, byRoad);
                        if (from < 0 || to < 0) continue;
                        foreach (int id in traffic.Lanes[from].TurnsAtEnd)
                        {
                            if (traffic.Turns[id].ToLane == to) road.Turns.Add(id);
                        }
                    }
                }
            }
        }

        /// <summary>The traffic network's track lanes by the road lane each is, both ways of a two-way track together.</summary>
        internal static Dictionary<ulong, List<Traffic.Lane>> TrackLanes(TrafficNetwork traffic)
        {
            var byRoad = new Dictionary<ulong, List<Traffic.Lane>>();
            foreach (Traffic.Lane lane in traffic.Lanes)
            {
                if (lane.Kind != LaneKind.Tram && lane.Kind != LaneKind.Rail) continue;
                ulong key = (ulong)lane.RoadId & ~TrafficNetworkAdapter.ReverseKeyBit;
                if (!byRoad.TryGetValue(key, out List<Traffic.Lane> lanes)) byRoad[key] = lanes = new List<Traffic.Lane>();
                lanes.Add(lane);
            }

            return byRoad;
        }

        /// <summary>
        /// The traffic lane of a track that runs into a junction, or out of it; -1 when none does. Told by where it
        /// ends or starts: a lane's key may have the bit that marks the other way (<see cref="TrafficNetworkAdapter.ReverseKeyBit"/>)
        /// of itself, so the id alone does not tell the two ways apart.
        /// </summary>
        internal static int TrafficLaneOf(in NetLane lane, int junction, bool into, Dictionary<ulong, List<Traffic.Lane>> byRoad)
        {
            if (!byRoad.TryGetValue(lane.Key & ~TrafficNetworkAdapter.ReverseKeyBit, out List<Traffic.Lane> lanes)) return -1;
            float2 here = (lane.ToJunction == junction ? lane.Curve.D : lane.Curve.A).xz;
            foreach (Traffic.Lane l in lanes)
            {
                if (math.distancesq((into ? l.Path.End : l.Path.Start).xz, here) < 1f) return l.Id;
            }

            return -1;
        }
    }
}
