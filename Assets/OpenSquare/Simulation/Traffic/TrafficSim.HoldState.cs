using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Traffic;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// The holds <c>BusService</c> puts on the traffic, kept over a save and a road edit (#1289):
    /// the lanes whose traffic waits behind a tram at its stop (TrafficSim.StopHolds.cs) and the
    /// railway turns at danger (TrafficSim.RouteHolds.cs). The service works them out after each
    /// traffic step, for the next one, so a traffic without them would run its first step with
    /// nobody held, and a game loaded or joined would drift from the one that kept running. They are
    /// saved as they stand (<see cref="TrafficHoldsSaveSection"/>) and carried to the rebuilt traffic
    /// (<see cref="Rebuild"/>); the service compares with what the traffic holds
    /// (<see cref="StopHeldLanes"/>, <see cref="HeldTurns"/>), so one that no longer applies goes after
    /// that step.
    /// </summary>
    public sealed partial class TrafficSim
    {
        /// <summary>The lanes held behind trams now, in lane order, into <paramref name="lanes"/>.</summary>
        public void StopHeldLanes(List<int> lanes)
        {
            lanes.Clear();
            lanes.AddRange(m_StopHolds.Keys);
            lanes.Sort();
        }

        /// <summary>The turns at danger now, in turn order, into <paramref name="turns"/>.</summary>
        public void HeldTurns(List<int> turns)
        {
            turns.Clear();
            turns.AddRange(m_HeldTurns);
            turns.Sort();
        }

        /// <summary>Writes the holds, in lane and turn order.</summary>
        public void WriteHolds(BinaryWriter w)
        {
            var ids = new List<int>();
            StopHeldLanes(ids);
            w.Write(ids.Count);
            foreach (int lane in ids)
            {
                w.Write(lane);
                w.Write(m_Network.Lanes[lane].RoadId);
                w.Write(m_Network.Lanes[lane].Length);
                w.Write(m_StopHolds[lane]);
            }

            HeldTurns(ids);
            w.Write(ids.Count);
            foreach (int turn in ids) w.Write(turn);
        }

        /// <summary>
        /// Reads what <see cref="WriteHolds"/> wrote. On the very network it was saved on
        /// (<see cref="LoadedExactly"/>) the holds go back as they were, and nobody is woken: who waits
        /// where is in the traffic's own state. Otherwise held lanes are found by their road key and turns
        /// are left to the service. False when the service should work them out again now.
        /// </summary>
        public bool ReadHolds(BinaryReader r)
        {
            m_StopHolds.Clear();
            m_HeldTurns.Clear();
            Dictionary<long, int> byKey = null;
            int count = BoundedRead.Count(r, 20, what: "the lanes held behind trams");
            for (int i = 0; i < count; i++)
            {
                int lane = r.ReadInt32();
                long key = r.ReadInt64();
                float length = r.ReadSingle();
                float distance = r.ReadSingle();
                if (!LoadedExactly)
                {
                    byKey ??= LanesByKey();
                    if (!byKey.TryGetValue(key, out lane)) continue;
                    distance = Scaled(distance, length, m_Network.Lanes[lane].Length);
                }

                if (lane >= 0 && lane < m_LaneCount && distance >= 0f) m_StopHolds[lane] = distance; // (not a number: not held)
            }

            count = BoundedRead.Count(r, 4, what: "the turns at danger");
            for (int i = 0; i < count; i++)
            {
                int turn = r.ReadInt32();
                if (LoadedExactly && turn >= 0 && turn < m_Network.Turns.Count) m_HeldTurns.Add(turn);
            }

            return LoadedExactly;
        }

        Dictionary<long, int> LanesByKey()
        {
            var byKey = new Dictionary<long, int>();
            foreach (Lane lane in m_Network.Lanes) byKey.TryAdd(lane.RoadId, lane.Id);
            return byKey;
        }

        static float Scaled(float distance, float was, float now) => was > 0f ? System.Math.Min(distance / was * now, now) : 0f;

        /// <summary>
        /// After a road edit: the holds of the traffic this one replaces, on the lanes and turns still
        /// there, before anyone is put back on the road. The service sets its own after the first step.
        /// </summary>
        void CarryHoldsFrom(TrafficSim old, Dictionary<long, int> byKey, HashSet<long> sharedKeys)
        {
            var ids = new List<int>();
            old.StopHeldLanes(ids);
            foreach (int lane in ids)
            {
                Lane was = old.m_Network.Lanes[lane];
                if (!sharedKeys.Contains(was.RoadId) && byKey.TryGetValue(was.RoadId, out int now))
                {
                    m_StopHolds[now] = Scaled(old.m_StopHolds[lane], was.Length, m_Network.Lanes[now].Length);
                }
            }

            old.HeldTurns(ids);
            foreach (int turn in ids)
            {
                int now = SameTurn(old.m_Network, old.m_Network.Turns[turn], byKey, sharedKeys);
                if (now >= 0) m_HeldTurns.Add(now);
            }
        }
    }
}
