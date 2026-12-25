using OpenSquare.Core.Roads.Markings;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    public static partial class TrafficNetworkAdapter
    {
        /// <summary>
        /// Where each lane's traffic stops for the junction at its end: at the line painted across it (#1625,
        /// <see cref="ApproachLines"/>, which the paint is laid from too). Lanes without a line keep 0, their end.
        /// Done last, once the lanes that bend round a tram stop have their length.
        /// </summary>
        static void SetStopLines(LaneNetwork lanes, TrafficNetwork network, int[] trafficLane, RoadMarkingStyle style)
        {
            if (lanes.SegmentLaneStart == null || lanes.Arms == null) return;
            var lines = new ApproachLines();
            for (int j = 0; j < lanes.Junctions.Length; j++)
            {
                lines.Read(lanes, j, style);
                foreach (ApproachLaneLine line in lines.Lanes)
                {
                    int id = trafficLane[line.Lane];
                    if (id < 0) continue;
                    Lane lane = network.Lanes[id];
                    lane.LeavesRingRoom |= line.ShortLink;
                    if (line.StopBack <= 0f) continue;
                    lane.StopBack = math.min(math.max(lane.StopBack, line.StopBack), lane.Length * 0.9f);
                }
            }
        }
    }
}
