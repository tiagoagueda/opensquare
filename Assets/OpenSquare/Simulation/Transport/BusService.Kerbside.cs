using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Traffic waiting behind a tram at a kerbside stop or a boarding cape (#1262,
    /// <see cref="Core.Transit.TramStops.TrafficWaits"/>): while a tram stands there with its
    /// doors open, the traffic lanes between the pavement and its track (or that the cape takes)
    /// are held in the traffic a little behind its tail (<see cref="TrafficSim.SetStopHold"/>), and
    /// let go when its doors shut. At a cape a bus is waited for in the same way (#1611), as it stands on the cars' way
    /// there as a tram does. Worked out again each tick from the vehicles standing at stops,
    /// in the same order everywhere; the traffic keeps and saves what it holds (#1289).
    /// </summary>
    public sealed partial class BusService
    {
        /// <summary>How far from the middle of a lane that waits its point may be and still find it, metres.</summary>
        const float KerbsideLaneReach = 1.5f;

        /// <summary>How far behind the tram's tail the traffic stops, metres.</summary>
        public const float KerbsideHoldBack = TrafficSim.StopHoldRoom;

        /// <summary>The stops where traffic waits, by key: the middle of each lane that waits, beside the stop, on the ground plane.</summary>
        readonly Dictionary<long, float2[]> m_KerbsideStops = new Dictionary<long, float2[]>();

        /// <summary>The boarding capes among them, by key.</summary>
        readonly HashSet<long> m_Capes = new HashSet<long>();

        /// <summary>
        /// How long after its doors shut the cars still wait behind a tram or a bus at a cape, seconds (#1286): it stands on their
        /// way until it goes, but one laying over there must not close the street for good.
        /// </summary>
        public const float CapeWaitSeconds = 120f;

        /// <summary>Those lanes on the traffic <see cref="m_KerbsideSim"/>, by stop key, found once for it.</summary>
        readonly Dictionary<long, List<int>> m_KerbsideLanes = new Dictionary<long, List<int>>();
        TrafficSim m_KerbsideSim;

        /// <summary>Lanes to hold this tick, and where; the lanes looked at, in order.</summary>
        readonly Dictionary<int, float> m_KerbsideNext = new Dictionary<int, float>();
        readonly List<int> m_KerbsideHeld = new List<int>();

        /// <summary>The stops where traffic waits behind a tram, by key: the middle of each lane that waits, beside the stop. Set before <see cref="Rebuild"/>.</summary>
        /// <param name="capes">Those that are boarding capes, where the cars are on the track and wait for as long as the tram stands (#1286).</param>
        public void SetKerbsideStops(IEnumerable<KeyValuePair<long, float2[]>> stops, IEnumerable<long> capes = null)
        {
            m_KerbsideStops.Clear();
            m_Capes.Clear();
            if (capes != null) m_Capes.UnionWith(capes);
            m_KerbsideSim = null; // found again on the next tick
            if (stops == null)
            {
                return;
            }

            foreach (KeyValuePair<long, float2[]> s in stops)
            {
                if (s.Value != null && s.Value.Length > 0) m_KerbsideStops[s.Key] = s.Value;
            }
        }

        /// <summary>The lanes that wait at a stop on the traffic now (empty when none), for tests and the inspector.</summary>
        public IReadOnlyList<int> KerbsideLanesOf(long stop) =>
            m_KerbsideSim == m_Sim && m_KerbsideLanes.TryGetValue(stop, out List<int> lanes) ? lanes : (IReadOnlyList<int>)System.Array.Empty<int>();

        void FindKerbsideLanes(TrafficSim sim)
        {
            m_KerbsideSim = sim;
            m_KerbsideLanes.Clear();
            if (m_KerbsideStops.Count == 0)
            {
                return;
            }

            var locator = new LaneLocator(sim.Network);
            foreach (KeyValuePair<long, float2[]> stop in m_KerbsideStops)
            {
                var lanes = new List<int>();
                foreach (float2 p in stop.Value)
                {
                    foreach (TravelMode mode in new[] { TravelMode.Car, TravelMode.Bus })
                    {
                        foreach (var (lane, _, _) in locator.Nearby(p, mode, KerbsideLaneReach))
                        {
                            if (!lanes.Contains(lane)) lanes.Add(lane);
                        }
                    }
                }

                if (lanes.Count > 0) m_KerbsideLanes[stop.Key] = lanes;
            }
        }

        /// <summary>Whether a tram or a bus has its way but has not set off yet: it still stands at its stop.</summary>
        static bool IsSettingOff(TrafficSim sim, Run run) =>
            run.Agent < sim.Agents.Count && !sim.Agents[run.Agent].Spawned && !sim.Agents[run.Agent].Finished;

        /// <summary>Holds the lanes beside each tram standing with its doors open at a stop where traffic waits, and behind each bus at a cape; lets go the rest (from <see cref="Update"/>).</summary>
        void KeepKerbsideHolds(ulong tick)
        {
            TrafficSim sim = m_Sim;
            if (sim == null)
            {
                return;
            }

            if (m_KerbsideSim != sim)
            {
                FindKerbsideLanes(sim);
            }

            m_KerbsideNext.Clear();
            if (m_KerbsideLanes.Count > 0)
            {
                foreach (Line line in m_Lines)
                {
                    bool bus = line.Travel == TravelMode.Bus;
                    if (bus && m_Capes.Count == 0)
                    {
                        continue;
                    }

                    foreach (Run run in line.Runs)
                    {
                        if (run.At < 0 || run.At >= line.Round.Count || run.Lane < 0 || run.Lane >= sim.Network.Lanes.Count)
                        {
                            continue;
                        }

                        // In the cars' way at a cape for as long as it stands; on the other track (or where the lanes found no room to move over) only while its doors are open.
                        bool cape = m_Capes.Contains(line.Round[run.At].Key), inTheWay = cape && sim.OnSharedStretch(run.Lane);
                        if (bus && !cape)
                        {
                            continue; // at a stop on the pavement nobody crosses a lane to a bus; at a cape it stands on the cars' way (#1611)
                        }

                        if (run.Agent >= 0 && !(inTheWay && IsSettingOff(sim, run)))
                        {
                            continue;
                        }

                        ulong shut = run.ArrivedTick + (ulong)math.ceil(run.DwellSeconds * SimConstants.TicksPerSecond);
                        if (inTheWay) shut += (ulong)(CapeWaitSeconds * SimConstants.TicksPerSecond);
                        if (tick < run.ArrivedTick || tick >= shut || !m_KerbsideLanes.TryGetValue(line.Round[run.At].Key, out List<int> lanes))
                        {
                            continue;
                        }

                        Polyline track = sim.Network.Lanes[run.Lane].Path;
                        float length = line.ProfileFor(run)?.Length ?? 0f;
                        float stands = run.Distance - (BerthsOf(line.Round[run.At].Key).OneRow ? StandBack(line, run) : 0f); // behind the one in the berth ahead (#1568); the lanes are held behind the last (#1611)
                        float2 front = track.PointAt(math.clamp(stands, 0f, track.Length)).xz;
                        float2 tail = track.PointAt(math.clamp(stands - length, 0f, track.Length)).xz;
                        foreach (int lane in lanes)
                        {
                            Polyline path = sim.Network.Lanes[lane].Path;
                            LaneLocator.Project(path, front, out float a);
                            LaneLocator.Project(path, tail, out float b);
                            float at = math.max(0f, math.min(a, b) - KerbsideHoldBack);
                            m_KerbsideNext[lane] = m_KerbsideNext.TryGetValue(lane, out float other) ? math.min(other, at) : at;
                        }
                    }
                }
            }

            // Against what the traffic holds now: a loaded or rebuilt traffic holds what it held before (#1289).
            sim.StopHeldLanes(m_KerbsideHeld);
            foreach (int lane in m_KerbsideHeld)
            {
                if (!m_KerbsideNext.ContainsKey(lane)) sim.ReleaseStopHold(lane);
            }

            m_KerbsideHeld.Clear();
            m_KerbsideHeld.AddRange(m_KerbsideNext.Keys);
            m_KerbsideHeld.Sort();
            foreach (int lane in m_KerbsideHeld)
            {
                if (!sim.TryStopHold(lane, out float was) || was != m_KerbsideNext[lane])
                {
                    sim.SetStopHold(lane, m_KerbsideNext[lane]);
                }
            }
        }

        /// <summary>
        /// Works out the traffic's holds from the vehicles as they are, after a load of a game that did not
        /// save them (#1289): the turns at danger and the lanes waiting behind trams.
        /// </summary>
        public void KeepHolds(ulong tick)
        {
            KeepRoutes();
            KeepKerbsideHolds(tick);
        }
    }
}
