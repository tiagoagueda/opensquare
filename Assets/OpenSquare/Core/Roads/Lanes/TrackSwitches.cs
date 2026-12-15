// Switches found among a lane network's track turns, and the roads through each, for drawing (#1147). OpenSquare's own (MIT).

using System.Collections.Generic;
using OpenSquare.Core.Rail;
using Unity.Mathematics;
using Vector3 = System.Numerics.Vector3;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>One switch in a lane network: its diverging and straight turns and whether a train meets its toe first.</summary>
    public struct TrackSwitch
    {
        /// <summary>The turn onto (facing) or off (trailing) the diverging road.</summary>
        public int Diverging;

        /// <summary>The turn through the straight road from the same track (facing) or into the same track (trailing).</summary>
        public int Straight;

        /// <summary>Facing: the track splits ahead (the toe at the turns' start); trailing: two tracks join (the toe at their end).</summary>
        public bool Facing;

        /// <summary>Its size, <see cref="RailSwitches.Sizes"/> index + 1.</summary>
        public byte Size;
    }

    /// <summary>
    /// The railway switches of a lane network (#1147): each diverging track turn
    /// (<see cref="NetTurn.Diverging"/>) paired with the straight turn through the
    /// same switch, and the centre lines of the two roads from the toe on, along
    /// the turn and the track beyond it, as <see cref="SwitchParts"/> lays them out.
    /// A single track used both ways has each switch once.
    /// </summary>
    public static class TrackSwitches
    {
        /// <summary>Points along a lane's or turn's curve when its line is sampled.</summary>
        const int Samples = 12;

        public static List<TrackSwitch> Find(LaneNetwork network)
        {
            var found = new List<TrackSwitch>();
            if (network?.Turns == null)
            {
                return found;
            }

            var outs = new Dictionary<int, List<int>>();
            var ins = new Dictionary<int, List<int>>();
            for (int t = 0; t < network.Turns.Length; t++)
            {
                NetTurn turn = network.Turns[t];
                if (turn.SwitchSize == 0) continue;
                if (!outs.TryGetValue(turn.From, out List<int> o)) outs[turn.From] = o = new List<int>();
                o.Add(t);
                if (!ins.TryGetValue(turn.To, out List<int> i)) ins[turn.To] = i = new List<int>();
                i.Add(t);
            }

            var seen = new HashSet<long>();
            for (int t = 0; t < network.Turns.Length; t++)
            {
                NetTurn turn = network.Turns[t];
                if (turn.SwitchSize == 0 || !turn.Diverging) continue;

                // A crossover's diagonal (#1116) leaves one track through a facing switch and joins the
                // other through a trailing one: both are switches of its own.
                foreach (bool facing in new[] { true, false })
                {
                    if (!(facing ? outs : ins).TryGetValue(facing ? turn.From : turn.To, out List<int> siblings) || siblings.Count < 2) continue;
                    int straight = -1;
                    foreach (int s in siblings)
                    {
                        if (s != t && !network.Turns[s].Diverging)
                        {
                            straight = s;
                            break;
                        }
                    }

                    if (straight < 0) continue;

                    // One switch, once: by where its toe lies and which way its diverging road leaves.
                    float3 toe = facing ? turn.Curve.A : turn.Curve.D;
                    float3 away = facing ? turn.Curve.D : turn.Curve.A;
                    long key = ((long)math.round(toe.x * 2f) & 0xFFFFF) | (((long)math.round(toe.z * 2f) & 0xFFFFF) << 20) |
                               (((long)math.round(away.x) & 0xFFF) << 40) | (((long)math.round(away.z) & 0xFFF) << 52);
                    if (!seen.Add(key)) continue;
                    found.Add(new TrackSwitch { Diverging = t, Straight = straight, Facing = facing, Size = turn.SwitchSize });
                }
            }

            return found;
        }

        /// <summary>The centre line of the road a turn of a switch takes, from the toe on: the turn and then the track beyond it.</summary>
        public static List<Vector3> Road(LaneNetwork network, int turn, bool facing)
        {
            NetTurn t = network.Turns[turn];
            var points = new List<Vector3>();
            Bezier3 first = facing ? t.Curve : t.Curve.Reversed();
            Add(points, first, skipFirst: false);

            // The track beyond: the lane the turn leads onto (facing) or comes off (trailing), from its end at the switch.
            NetLane lane = network.Lanes[facing ? t.To : t.From];
            float3 from = first.D;
            Bezier3 beyond = math.distancesq(lane.Curve.A.xz, from.xz) <= math.distancesq(lane.Curve.D.xz, from.xz) ? lane.Curve : lane.Curve.Reversed();
            Add(points, beyond, skipFirst: true);
            return points;
        }

        static void Add(List<Vector3> points, in Bezier3 curve, bool skipFirst)
        {
            for (int i = skipFirst ? 1 : 0; i <= Samples; i++)
            {
                float3 p = curve.Position(i / (float)Samples);
                points.Add(new Vector3(p.x, p.y, p.z));
            }
        }
    }
}
