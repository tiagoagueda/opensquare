using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Economy;

namespace OpenSquare.Simulation.Traffic
{
    // What the goods lens asks the carrier (#1358): which lorry and which freight service has each shipment. Reads only.
    public sealed partial class TrafficFreightCarrier
    {
        /// <summary>Shipments with a part no vehicle carries (no road there, a pipeline). For the goods lens only and not saved: those of a loaded game count as being unloaded.</summary>
        readonly HashSet<long> m_ByEstimate = new HashSet<long>();

        /// <summary>
        /// Whether a van or lorry is there and stands in its lane while it is unloaded (#182). Its trip ends only when that is
        /// done, but its goods have arrived, as those of one at a bay, whose trip is over by then.
        /// </summary>
        bool UnloadsInLane(int agent) => m_Bound != null && (uint)agent < (uint)m_Bound.Agents.Count && m_Bound.Agents[agent].Standing;

        /// <summary>
        /// Adds every van and lorry with goods, loading or on the road, by agent, once for each shipment it has goods of: its
        /// route is the agent's (<see cref="TrafficAgent.Route"/>). Not those being unloaded (<see cref="AddArriving"/>).
        /// After them those that are not drawn (#1694), by when they are there: the one drawn for them has only its own goods (#2131).
        /// </summary>
        public void AddLorries(List<CargoLorry> into)
        {
            int first = into.Count;
            foreach (KeyValuePair<int, Vehicle> kv in m_InTransit)
            {
                if (UnloadsInLane(kv.Key)) continue;
                PartsOf(kv.Key, kv.Value, m_Parts);
                foreach ((long shipment, long kg) in m_Parts) into.Add(new CargoLorry(kv.Key, shipment, kv.Value.Good, kg));
            }

            into.Sort(first, into.Count - first, s_ByAgent);
            foreach (ReckonedLoad r in m_Reckoned)
            {
                string good = r.Good.Length > 0 ? r.Good : r.Goods?.Good ?? string.Empty;
                into.Add(new CargoLorry(r.Shipment, good, r.Load.MassKg, r.Load.Vehicle, r.From, r.To));
            }
        }

        /// <summary>What a van or lorry that is not drawn drives as: it keeps out of the same roads and tunnels as if it were.</summary>
        public static AgentProfile ProfileOf(in CargoLorry lorry) => ProfileOf(GoodOf(lorry.Good) ?? GoodUnderWay(lorry.Shipment), lorry.Vehicle);

        /// <summary>Where the lanes of a network are, if the carrier is on that one now; else null.</summary>
        public LaneLocator LocatorOn(OpenSquare.Core.Traffic.TrafficNetwork network) => m_Bound != null && ReferenceEquals(m_Bound.Network, network) ? m_Locator : null;

        static readonly IComparer<CargoLorry> s_ByAgent = Comparer<CargoLorry>.Create((a, b) => a.Agent != b.Agent ? a.Agent.CompareTo(b.Agent) : a.Shipment.CompareTo(b.Shipment));

        /// <summary>
        /// Adds the goods that go by freight train, with the service's line: those still to go or aboard, and those a train brought
        /// that are on their lorry from the yard now, so a journey stays whole on the map until the goods are there.
        /// </summary>
        public void AddByTrain(List<CargoByTrain> into)
        {
            Rail.AddGoing(into);
            EconomyWorld economy = EconomySession.Current;
            if (economy == null) return;
            foreach (KeyValuePair<int, Vehicle> kv in m_InTransit)
            {
                Vehicle v = kv.Value;
                if (v.Terminal == 0 || UnloadsInLane(kv.Key)) continue;
                foreach (ExternalLink l in economy.Links)
                {
                    if (l.Id != v.LinkId) continue;
                    if (Rail.TryRoute(l.View.Position, v.Terminal, out FreightRoute route))
                    {
                        PartsOf(kv.Key, v, m_Parts);
                        foreach ((long shipment, long kg) in m_Parts) into.Add(new CargoByTrain(route.Line, shipment, v.Good, kg));
                    }

                    break;
                }
            }
        }

        /// <summary>
        /// Adds the shipments being unloaded where they were going, at a bay or in the lane, which need no route any more.
        /// Not those an estimate brings: they are still on a way nobody knows. Nor those of loads that are not drawn (#1694) while
        /// they drive: they are on the road, as <see cref="AddLorries"/> says.
        /// </summary>
        public void AddArriving(HashSet<long> into)
        {
            foreach ((ulong tick, long sequence, long id) a in m_Arrivals)
            {
                if (!m_ByEstimate.Contains(a.id)) into.Add(a.id);
            }

            foreach (KeyValuePair<int, Vehicle> kv in m_InTransit)
            {
                if (!UnloadsInLane(kv.Key)) continue;
                PartsOf(kv.Key, kv.Value, m_Parts);
                foreach ((long shipment, long kg) in m_Parts) into.Add(shipment);
            }
        }
    }
}
