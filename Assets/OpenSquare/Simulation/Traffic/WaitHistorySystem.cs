using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Traffic;
using Unity.Entities;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// The waits on each road into a junction over the last few days (issue #411,
    /// <see cref="WaitHistory{TKey}"/>, keyed by road node and segment): after each
    /// traffic step, what the junctions let through (<see cref="ApproachWaits.Drain"/>)
    /// goes into the calendar hour. Only the junction card reads it; nothing in the
    /// simulation does. Saved by traffic.junction-waits.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(TrafficSystem))]
    public partial class WaitHistorySystem : SystemBase
    {
        public readonly WaitHistory<Entity> History = new WaitHistory<Entity>();

        // The traffic the lanes were sorted for, each lane's road in (an index into m_Keys, -1 for none) and the roads in.
        TrafficSim m_MappedSim;
        int[] m_LaneApproach = Array.Empty<int>();
        readonly List<(Entity junction, Entity road)> m_Keys = new List<(Entity junction, Entity road)>();

        long m_Hour;
        Action<int, long, int> m_Add;

        /// <summary>The record of a world's junctions, or null when it keeps none.</summary>
        public static WaitHistory<Entity> Of(World world) =>
            world != null && world.IsCreated ? world.GetExistingSystemManaged<WaitHistorySystem>()?.History : null;

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
            m_Add = AddLane;
        }

        protected override void OnUpdate()
        {
            TrafficSystem traffic = World.GetExistingSystemManaged<TrafficSystem>();
            TrafficSim sim = traffic?.Sim;
            if (sim == null || traffic.DemoActive)
            {
                return;
            }

            m_Hour = SystemAPI.GetSingleton<SimClock>().CalendarMs / GameCalendar.MsPerHour;
            if (m_Hour > History.NewestHour && History.NewestHour != long.MinValue)
            {
                EntityManager em = EntityManager;
                History.Keep(e => em.Exists(e)); // roads and junctions removed since
            }

            History.Advance(m_Hour);
            ApproachWaits waits = sim.Approaches;
            if (!waits.HasNew)
            {
                return;
            }

            if (sim != m_MappedSim)
            {
                Map(traffic, sim);
            }

            waits.Drain(m_Add);
        }

        void AddLane(int lane, long ticks, int vehicles)
        {
            int approach = (uint)lane < (uint)m_LaneApproach.Length ? m_LaneApproach[lane] : -1;
            if (approach < 0) return;
            (Entity junction, Entity road) = m_Keys[approach];
            History.Add(junction, road, m_Hour, ticks, vehicles);
        }

        /// <summary>Sorts the lanes ending at a junction by the road they belong to, as the junction card does.</summary>
        void Map(TrafficSystem traffic, TrafficSim sim)
        {
            m_MappedSim = sim;
            m_Keys.Clear();
            TrafficNetwork network = sim.Network;
            m_LaneApproach = new int[network.Lanes.Count];
            for (int i = 0; i < m_LaneApproach.Length; i++) m_LaneApproach[i] = -1;
            var index = new Dictionary<(Entity, Entity), int>();
            for (int j = 0; j < network.Intersections.Count; j++)
            {
                Entity node = traffic.NodeOfJunction(j);
                if (node == Entity.Null) continue;
                foreach (int t in network.Intersections[j].Turns)
                {
                    Turn turn = network.Turns[t];
                    int lane = turn.FromLane;
                    if (turn.IsWalking || (uint)lane >= (uint)m_LaneApproach.Length || m_LaneApproach[lane] >= 0) continue;
                    Entity road = traffic.SegmentOfLane(lane);
                    if (road == Entity.Null) continue;
                    if (!index.TryGetValue((node, road), out int k))
                    {
                        k = m_Keys.Count;
                        m_Keys.Add((node, road));
                        index[(node, road)] = k;
                    }

                    m_LaneApproach[lane] = k;
                }
            }
        }
    }
}
