using System;
using System.Collections.Generic;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    // Track access in companies' own tunnels (issue #1414): what a leg just run owes their owners (TrackAccess), by the
    // way the line's trains take between the two stops. Worked out from the game as it stands when the leg ends, and
    // kept no longer than the tick, so a player who joins or opens a save books the same.
    public sealed partial class BusService
    {
        /// <summary>Companies' tunnels: the transit operator that owns each track lane, by <see cref="Lane.RoadId"/> (<see cref="InfrastructureOwners.TunnelLanes"/>); null for none.</summary>
        public Func<Dictionary<long, string>> TunnelLanes { get; set; }

        Dictionary<long, string> m_TunnelLanes;
        ulong m_TunnelLanesTick = ulong.MaxValue;

        /// <summary>The track access of a leg just run on place <paramref name="index"/> of the line's round, <paramref name="km"/> train-km in the accounts.</summary>
        TrackAccess TrackAccessOf(Line line, TransitVehicleType type, int index, double km, ulong tick)
        {
            SortedDictionary<string, double> shares = null;
            double onMap = 0;
            string payer = line.IsThrough && line.Freight ? ThroughLines.FreightOperator : line.Operator?.Id;
            if (type != null && (TransitRules.PaysTrackAccess(type.Mode) || (line.IsThrough && line.Freight)) && payer != null)
            {
                if (m_TunnelLanesTick != tick)
                {
                    m_TunnelLanes = TunnelLanes?.Invoke();
                    m_TunnelLanesTick = tick;
                }

                if (m_TunnelLanes != null && m_TunnelLanes.Count > 0)
                {
                    shares = TunnelShares(line, index, m_TunnelLanes);
                    onMap = line.LegMetres[index] / 1000.0 * TimeScale;
                }
            }

            return TrackAccess.Of(km, onMap, shares, payer, TransitRules.Current.TrackAccessPerKmCents, id => CompanyBooks.OfOperator(id)?.Id);
        }

        /// <summary>How much of the way from a place of the round to the next is in each company's tunnel; a turn between two of its lanes counts with them.</summary>
        SortedDictionary<string, double> TunnelShares(Line line, int index, Dictionary<long, string> lanes)
        {
            Route route = LegRoute(line, line.Round[index], line.Round[(index + 1) % line.Round.Count]);
            if (route == null) return null;
            TrafficNetwork network = m_Sim.Network;
            string OwnerAt(int step)
            {
                if (step < 0 || step >= route.Steps.Count) return null;
                int t = route.Steps[step].Traversable;
                return !network.IsTurnTraversable(t) && lanes.TryGetValue(network.Lanes[t].RoadId, out string owner) ? owner : null;
            }

            var way = new List<(string owner, double metres)>(route.Steps.Count);
            for (int i = 0; i < route.Steps.Count; i++)
            {
                int t = route.Steps[i].Traversable;
                float length = network.LengthOf(t);
                float from = i == 0 ? math.clamp(route.StartOffset, 0f, length) : 0f;
                float to = i == route.Steps.Count - 1 ? math.clamp(route.EndOffset, 0f, length) : length;
                string owner = OwnerAt(i);
                if (network.IsTurnTraversable(t) && OwnerAt(i - 1) is string before && before == OwnerAt(i + 1)) owner = before;
                way.Add((owner, to - from));
            }

            return TrackAccess.Shares(way);
        }
    }
}
