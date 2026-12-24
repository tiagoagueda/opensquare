using System;
using System.Collections.Generic;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Finds the street too steep for a line's vehicles where one of its legs is cut (#1339): the leg is
    /// routed again with slopes ignored, and what they do not climb on that way is the reason. Free of Unity.
    /// </summary>
    public static class SteepWays
    {
        /// <summary>
        /// The stretches between two places that <paramref name="type"/> does not climb, on the way it would take over
        /// <paramref name="anySlope"/>, the lanes it may use slopes aside. Null when there is no such way either,
        /// or when slopes do not cut it (one of the ways climbs nothing too steep).
        /// </summary>
        public static SteepStretch Find(Pathfinder ways, TrafficNetwork network, TransitVehicleType type, TravelMode travel, float speed,
            IReadOnlyList<(int lane, float along)> from, IReadOnlyList<(int lane, float along)> to, ICollection<int> bannedTurns, Func<Lane, bool> anySlope)
        {
            if (ways == null || network == null || type == null || type.MaxGradientPermille <= 0 || from == null || to == null) return null;
            SteepStretch found = null;
            foreach ((int lane, float along) s in from)
            {
                foreach ((int lane, float along) q in to)
                {
                    Route route = ways.Find(travel, speed, s.lane, s.along, q.lane, q.along, bannedTurns, anySlope);
                    if (route == null) continue;
                    var lanes = new List<Lane>();
                    foreach (RouteStep step in route.Steps)
                    {
                        if (!network.IsTurnTraversable(step.Traversable)) lanes.Add(network.Lanes[step.Traversable]);
                    }

                    SteepStretch steep = SteepStreets.On(type, lanes);
                    if (steep == null) return null;
                    found ??= steep;
                }
            }

            return found;
        }
    }
}
