// The single-track sections of a lane network's tram track (#1263), for tram signals (#1259). OpenSquare's own (MIT).

using System.Collections.Generic;
using OpenSquare.Core.Rail;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// The single-track sections of a lane network (#1263): every tram track
    /// (<see cref="LaneType.LightRail"/>, and light-rail railway track, which trams
    /// run on too, #1111) as a <see cref="TramSingleTrack.Piece"/> keyed by its lane
    /// index, two-way when trams run it both ways (<see cref="LaneNetworkBuilder.IsTwoWayTrack"/>),
    /// gauntlet when <see cref="NetLane.Gauntlet"/>. In the traffic network a
    /// two-way lane is two traffic lanes, one each way, both with the same road
    /// lane in <see cref="TrafficNetworkAdapter.Result.RoadLane"/>:
    /// <see cref="SectionOfTrafficLane"/> looks a traffic lane's section up by it.
    /// </summary>
    public static class TramSections
    {
        /// <summary>The sections of <paramref name="network"/>'s tram track, by lane-network lane index.</summary>
        public static TramSingleTrack.Sections Of(LaneNetwork network)
        {
            var pieces = new List<TramSingleTrack.Piece>();
            if (network?.Lanes != null)
            {
                for (int i = 0; i < network.Lanes.Length; i++)
                {
                    NetLane lane = network.Lanes[i];
                    if (!IsTramTrack(lane) || lane.FromJunction < 0 || lane.ToJunction < 0) continue;
                    pieces.Add(new TramSingleTrack.Piece(i, lane.FromJunction, lane.ToJunction, LaneNetworkBuilder.IsTwoWayTrack(lane), lane.Gauntlet));
                }
            }

            return TramSingleTrack.Find(pieces);
        }

        /// <summary>Track trams run on: tram track, and light-rail railway track.</summary>
        public static bool IsTramTrack(in NetLane lane) =>
            lane.Type == LaneType.LightRail || (lane.Type == LaneType.Rail && lane.RailKind == (byte)(RailKind.LightRail + 1));

        /// <summary>The section a traffic lane is in (both ways of a single track: the same), -1 when trams pass on it or it is no tram track.</summary>
        public static int SectionOfTrafficLane(TramSingleTrack.Sections sections, TrafficNetworkAdapter.Result traffic, int trafficLane) =>
            sections == null || traffic?.RoadLane == null || trafficLane < 0 || trafficLane >= traffic.RoadLane.Length
                ? -1
                : sections.SectionOf(traffic.RoadLane[trafficLane]);
    }
}
