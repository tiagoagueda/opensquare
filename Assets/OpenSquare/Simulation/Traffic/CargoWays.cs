using System;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>Goods along a route, for the goods lens's bands (#1358): only read, never by the simulation.</summary>
    public static class CargoWays
    {
        /// <summary>
        /// Adds goods to <paramref name="bands"/> along a route: whole roads from junction to junction, and the part used of its
        /// first and last one. <paramref name="roadOf"/> gives the way (0 and up) of a lane's road, below 0 for none;
        /// <paramref name="along"/> where a place so many metres along a lane is on that way, 0 to 1. False when no lane of it is
        /// on a road: nothing is drawn, so the goods' way is not known (#2130).
        /// </summary>
        public static bool Add(CargoBands bands, TrafficNetwork network, Route route, TransportMode carrier, long massKg,
            Func<int, int> roadOf, Func<int, int, float, float> along)
        {
            bool any = false;
            int last = route.Steps.Count - 1;
            for (int i = 0; i <= last; i++)
            {
                int lane = route.Steps[i].Traversable;
                if (network.IsTurnTraversable(lane)) continue;
                int way = roadOf(lane);
                if (way < 0) continue;
                any = true;
                if (i > 0 && i < last)
                {
                    bands.Add(way, carrier, massKg);
                    continue;
                }

                float from = along(lane, way, i > 0 ? 0f : route.StartOffset);
                float to = along(lane, way, i < last ? network.PathOf(lane).Length : route.EndOffset);
                bands.Add(way, carrier, from, to, massKg);
            }

            return any;
        }

        /// <summary>
        /// The way a van or lorry that is not drawn takes between two places (#2131), as its time on the way was reckoned by; null when
        /// no street is within <paramref name="access"/> metres of one or none joins them. A path search on <paramref name="finder"/>,
        /// the view's own (<see cref="Finder"/>): keep it until the roads change.
        /// </summary>
        public static Route Of(Pathfinder finder, LaneLocator locator, MapPoint from, MapPoint to, AgentProfile profile, float access) =>
            locator.TryNearest(new float2(from.X, from.Z), TravelMode.Car, access, out int fromLane, out float fromAlong, out _)
            && locator.TryNearest(new float2(to.X, to.Z), TravelMode.Car, access, out int toLane, out float toAlong, out _)
                ? finder.Find(TravelMode.Car, profile.MaxSpeed, fromLane, fromAlong, toLane, toAlong, profile.BannedTurns, profile.LaneFilter,
                    profile.ClassFor(TravelMode.Car), profile.RoadClassCost)
                : null;

        /// <summary>
        /// A view's own pathfinder with today's costs of the traffic, made anew in <paramref name="own"/> for another network; ask for it
        /// before each search. Views never search on <see cref="TrafficSim.Pathfinder"/>: a search fills its cached cells, and one player
        /// has the lens up while another has not, so nothing there may hang on it (#2131). It only reads the measured congestion.
        /// </summary>
        public static Pathfinder Finder(TrafficSim sim, ref Pathfinder own)
        {
            if (own == null || !ReferenceEquals(own.Network, sim.Network)) own = new Pathfinder(sim.Network);
            own.Congestion = sim.Congestion;
            own.WeatherSpeedFactor = sim.WeatherSpeedFactor;
            return own;
        }
    }
}
