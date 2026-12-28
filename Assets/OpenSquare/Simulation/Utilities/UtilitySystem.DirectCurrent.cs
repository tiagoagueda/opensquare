using System.Collections.Generic;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Territory;
using OpenSquare.Core.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>A working direct-current link (issue #1756) at the last solve.</summary>
    public struct DirectLinkStatus
    {
        /// <summary>Its two ends: converter stations, one of which may be a landing at the map's edge. A was built first.</summary>
        public Entity StationA, StationB;

        /// <summary>Most it sends, watts, and most that then arrives.</summary>
        public long Capacity, MostDelivered;

        /// <summary>The drawn cables it runs along, from B back to A; the pieces under roads, along tracks and through tunnels are not among them.</summary>
        public Entity[] Cables;

        /// <summary>The cable's length, metres.</summary>
        public long CableM;

        /// <summary>What it carried, and the price of electricity at either end.</summary>
        public DirectCurrentFlow Flow;

        /// <summary>What it earns an hour at that, cents (<see cref="DirectCurrent.RentCentsPerHour"/>).</summary>
        public long RentCentsPerHour;

        /// <summary>Its link in the power graph.</summary>
        public int GraphLink;

        /// <summary>Whether power comes out at <paramref name="station"/> rather than going in there.</summary>
        public readonly bool ArrivesAt(Entity station) => station == StationB ? Flow.Delivered > 0 : Flow.Delivered < 0;
    }

    /// <summary>
    /// Direct-current links in the power solve (issue #1756, docs/design/NETWORKS.md "Direct-current links"): converter
    /// stations and landings become the ends of links, and a landing brings a national grid of its own beyond the map's edge.
    /// Every cable is in the graph as a line already: drawn, under a road or track, or through a tunnel.
    /// </summary>
    public partial class UtilitySystem
    {
        sealed class DirectLinks
        {
            readonly UtilityGraph m_Graph;
            readonly List<FacilityRef> m_Sites = new List<FacilityRef>();
            readonly List<DirectCurrentStation> m_Stations = new List<DirectCurrentStation>();
            readonly List<(int source, float3 at)> m_Connections = new List<(int, float3)>();
            ConverterState[] m_States = System.Array.Empty<ConverterState>();

            public DirectLinks(UtilityGraph graph) => m_Graph = graph;

            public void AddStation(FacilityRef f, int grid, int cable) => Add(f, grid, cable, outside: false);

            /// <summary>A landing: the cable leaves the map for a station that joins a grid outside it, a node of its own.</summary>
            public void AddLanding(FacilityRef f, int cable) => Add(f, m_Graph.AddNode(0), cable, outside: true);

            void Add(FacilityRef f, int grid, int cable, bool outside)
            {
                m_Sites.Add(f);
                m_Stations.Add(new DirectCurrentStation
                {
                    GridNode = grid, CableNode = cable, Capacity = CapacityOf(f), LossPpm = f.Type.LossPpm,
                    LineCommutated = f.Type.LineCommutated, Outside = outside,
                });
            }

            static long CapacityOf(FacilityRef f) => f.Data.CapacityOverride > 0 ? f.Data.CapacityOverride : f.Type.Capacity;

            /// <summary>An ordinary connection to the national grid.</summary>
            public void AddConnection(FacilityRef f, int source)
            {
                m_Graph.SetOutside(source);
                m_Connections.Add((source, f.Data.Position));
            }

            /// <summary>
            /// Finds the links once every cable, line, source and consumer is in the graph. With one, each national grid has its
            /// own price (<see cref="UtilityTrade.GridCentsPerMwh"/>), or a link would have nothing to go by; the city pays the
            /// bulk price at every connection as before, a landing's too. Without any, nothing changes.
            /// </summary>
            public void Join(Dictionary<Entity, int> powerSource)
            {
                m_States = DirectCurrent.Join(m_Graph, m_Stations);
                if (m_Graph.Direct.Count == 0) return;
                RoadCostRules prices = RoadCostRules.Current;
                foreach ((int source, float3 at) in m_Connections) m_Graph.SetGridPrice(source, UtilityTrade.GridCentsPerMwh(NeighbourAt(at), false, prices));
                for (int i = 0; i < m_Stations.Count; i++)
                {
                    if (!m_Stations[i].Outside || m_States[i] != ConverterState.Linked) continue;
                    FacilityRef f = m_Sites[i];
                    int source = m_Graph.AddSource(m_Stations[i].GridNode, m_Stations[i].Capacity, 0, f.Entity.Index);
                    m_Graph.SetOutside(source);
                    m_Graph.SetMerit(source, PowerPlants.ImportMeritCentsPerMwh(prices));
                    m_Graph.SetGridPrice(source, UtilityTrade.GridCentsPerMwh(NeighbourAt(f.Data.Position), true, prices));
                    powerSource[f.Entity] = source;
                }
            }

            static byte NeighbourAt(float3 at) =>
                MapSession.HasMap && MapSession.Current.Territory is TerritorySet territory ? UtilityTrade.NeighbourAt(territory, at.x, at.z) : (byte)0;

            /// <summary>
            /// Keeps what every link carried, for the cards, the lens and what its owner earns. <paramref name="lines"/>: the
            /// drawn lines and their links in the graphs.
            /// </summary>
            public void Keep(PowerResult result, Dictionary<Entity, (UtilityKind kind, int link)> lines)
            {
                UtilityStatus.DirectLinks.Clear();
                UtilityStatus.Converters.Clear();
                for (int i = 0; i < m_Sites.Count; i++) UtilityStatus.Converters[m_Sites[i].Entity] = (m_States[i], -1);
                if (m_Graph.Direct.Count == 0) return;
                long bulk = PowerPlants.ImportMeritCentsPerMwh(RoadCostRules.Current);
                var drawn = new Dictionary<int, Entity>();
                foreach (KeyValuePair<Entity, (UtilityKind kind, int link)> line in lines)
                {
                    if (line.Value.kind == UtilityKind.Power) drawn[line.Value.link] = line.Key;
                }

                for (int d = 0; d < m_Graph.Direct.Count; d++)
                {
                    DirectCurrentLink link = m_Graph.Direct[d];
                    Entity a = m_Sites[link.StationA].Entity, b = m_Sites[link.StationB].Entity;
                    UtilityStatus.Converters[a] = (ConverterState.Linked, d);
                    UtilityStatus.Converters[b] = (ConverterState.Linked, d);
                    var cables = new List<Entity>();
                    foreach (int cable in link.Cables)
                    {
                        if (drawn.TryGetValue(cable, out Entity line)) cables.Add(line);
                    }

                    UtilityStatus.DirectLinks.Add(new DirectLinkStatus
                    {
                        StationA = a, StationB = b, Capacity = link.Capacity, MostDelivered = link.MostDelivered, Cables = cables.ToArray(),
                        CableM = m_Graph.Links[link.Link].LengthM, Flow = result.Direct[d], GraphLink = link.Link,
                        RentCentsPerHour = DirectCurrent.RentCentsPerHour(result.Direct[d], bulk),
                    });
                }
            }

            /// <summary>What goes through a converter station in the map, watts, and the most that may: 0 without a link. False for any other facility.</summary>
            public static bool Through(FacilityRef f, out long watts, out long most)
            {
                watts = most = 0;
                if (f.Type.Role != FacilityRole.Converter || !UtilityStatus.Converters.TryGetValue(f.Entity, out (ConverterState state, int link) at)) return false;
                if (at.link < 0) return true;
                DirectLinkStatus link = UtilityStatus.DirectLinks[at.link];
                watts = link.ArrivesAt(f.Entity) ? math.abs(link.Flow.Delivered) : link.Flow.Sent;
                most = link.Capacity;
                return true;
            }
        }
    }
}
