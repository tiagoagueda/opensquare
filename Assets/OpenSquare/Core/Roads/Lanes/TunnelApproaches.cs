using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transport;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// Junctions of roads inside tunnels, as drivers come up to them (#1679): where the solid line between the lanes is
    /// broken so they can reach the lane of their turn, and how far before a junction they must give way or stop at they
    /// slow down, since they see it late round a tunnel's curve and under its lights.
    /// </summary>
    public static class TunnelApproaches
    {
        /// <summary>The last metres before a junction where lanes may be changed in a tunnel. An estimate: about ten seconds at 100 km/h.</summary>
        public const float LaneChoiceMetres = 300f;

        /// <summary>The most road traffic does over the last <see cref="SlowMetres"/> before a junction it may have to stop at in a tunnel, m/s: 60 km/h (an estimate).</summary>
        public const float SlowSpeed = 60f / 3.6f;

        /// <summary>How far before such a junction traffic has slowed down, metres: about the sight a driver needs to stop from 80 km/h, with a margin (an estimate).</summary>
        public const float SlowMetres = 150f;

        /// <summary>Whether a lane in a tunnel ends at a junction of three roads or more with traffic, where drivers choose their way.</summary>
        public static bool LeadsToChoice(LaneNetwork net, in NetLane lane) =>
            lane.Tunnel && lane.ToJunction >= 0 && TrafficArms(net, net.Junctions[lane.ToJunction]) >= 3;

        /// <summary>The roads with traffic that meet at a junction.</summary>
        static int TrafficArms(LaneNetwork net, in NetJunction junction)
        {
            int roads = 0;
            for (int a = junction.ArmStart; a < junction.ArmStart + junction.ArmCount; a++)
            {
                int s = net.Arms[a].Segment;
                for (int i = net.SegmentLaneStart[s]; i < net.SegmentLaneStart[s + 1]; i++)
                {
                    if (!IsTraffic(net.Lanes[i])) continue;
                    roads++;
                    break;
                }
            }

            return roads;
        }

        static bool IsTraffic(in NetLane lane) => lane.Type == LaneType.Driving || lane.Type == LaneType.Bus;

        /// <summary>
        /// The lanes in tunnels where traffic slows before a junction with lights, a roundabout or a line to give way at,
        /// and over how many of their last metres: back through the pieces of the same road, as far as <see cref="SlowMetres"/>.
        /// Not for those with the right of way, nor where roads fork and join without stopping.
        /// </summary>
        public static Dictionary<int, float> SlowLanes(LaneNetwork net)
        {
            var slow = new Dictionary<int, float>();
            var open = new Queue<(int lane, float metres)>();
            for (int j = 0; j < net.Junctions.Length; j++)
            {
                NetJunction junction = net.Junctions[j];
                if (junction.Control == IntersectionControl.None || TrafficArms(net, junction) < 3) continue;
                for (int a = junction.ArmStart; a < junction.ArmStart + junction.ArmCount; a++)
                {
                    NetArm arm = net.Arms[a];
                    if (junction.Control != IntersectionControl.Signal && arm.Rule == ApproachRule.Major) continue;
                    for (int i = net.SegmentLaneStart[arm.Segment]; i < net.SegmentLaneStart[arm.Segment + 1]; i++)
                    {
                        if (net.Lanes[i].ToJunction == j && net.Lanes[i].Tunnel && IsTraffic(net.Lanes[i])) open.Enqueue((i, SlowMetres));
                    }
                }
            }

            if (open.Count == 0) return slow;
            var into = new Dictionary<int, List<int>>(); // the lanes that lead straight into a lane, where a road only goes on
            foreach (NetTurn turn in net.Turns)
            {
                if (!net.Lanes[turn.To].Tunnel || !net.Lanes[turn.From].Tunnel || !IsTraffic(net.Lanes[turn.From]) || !IsTraffic(net.Lanes[turn.To])) continue;
                if (TrafficArms(net, net.Junctions[turn.Junction]) != 2) continue;
                if (!into.TryGetValue(turn.To, out List<int> from)) into[turn.To] = from = new List<int>();
                from.Add(turn.From);
            }

            while (open.Count > 0)
            {
                (int lane, float metres) = open.Dequeue();
                if (slow.TryGetValue(lane, out float already) && already >= metres) continue;
                slow[lane] = metres;
                float left = metres - System.Math.Max(net.Lanes[lane].Length, 1f);
                if (left <= 0f || !into.TryGetValue(lane, out List<int> before)) continue;
                foreach (int b in before) open.Enqueue((b, left));
            }

            return slow;
        }
    }

    public static partial class TrafficNetworkAdapter
    {
        /// <summary>Cars and buses slow before a junction in a tunnel they may have to stop at (<see cref="TunnelApproaches"/>), as over a raised road: a stretch of lower speed (<see cref="Lane.Curves"/>).</summary>
        static void SlowBeforeTunnelJunctions(LaneNetwork lanes, TrafficNetwork network, int[] trafficLane)
        {
            foreach (KeyValuePair<int, float> slow in TunnelApproaches.SlowLanes(lanes))
            {
                if (trafficLane[slow.Key] < 0) continue;
                Lane lane = network.Lanes[trafficLane[slow.Key]];
                if (lane.SpeedLimit <= TunnelApproaches.SlowSpeed) continue;
                float from = System.Math.Max(0f, lane.Length - slow.Value);
                lane.Curves = WithCurves(lane.Curves, new List<SpeedStretch> { new SpeedStretch(from, lane.Length, TunnelApproaches.SlowSpeed) });
            }
        }
    }
}
