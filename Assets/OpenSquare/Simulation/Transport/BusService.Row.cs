using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Vehicles standing one behind the other at a stop with one row of berths (#1568, <see cref="StopBerths.OneRow"/>), a
    /// cape or an island trams and buses share (#1611). One rule for buses and trams: a vehicle that calls there draws up
    /// behind the last one standing and opens its doors, when a berth is free and what is left of the stop behind that one
    /// takes its length; else it waits. It stops where it ends its trip (<see cref="TrafficSim.EndTripAt"/>), which is put
    /// behind that tail while nobody else is in between: cars waiting there already stay ahead of it. Where it stands is
    /// <see cref="Run.Distance"/>, which it also sets off from. All of it follows from the runs and the traffic, both
    /// saved, so nothing more is.
    /// </summary>
    public sealed partial class BusService
    {
        /// <summary>A vehicle may stand this much over the end of the row, metres.</summary>
        const float RowSlack = 0.5f;

        /// <summary>Whether any stop has one row of berths (from <see cref="SetBerths"/>).</summary>
        bool m_HasRows;

        /// <summary>The lanes the vehicles of the row last looked at stand in (<see cref="LookAtRow"/>).</summary>
        readonly List<int> m_RowLanes = new List<int>();

        /// <summary>Until when others wait for a vehicle at a stop, longest: <see cref="CapeWaitSeconds"/> after its doors shut.</summary>
        static ulong WaitedForUntil(Run run) => run.ArrivedTick + (ulong)math.ceil((run.DwellSeconds + CapeWaitSeconds) * SimConstants.TicksPerSecond);

        /// <summary>The place along a lane where a line's vehicle stops at a stop of its round with nobody ahead; NaN when it does not stop on that lane.</summary>
        static float FrontAt(Line line, int index, int lane)
        {
            if (index < 0 || index >= line.Round.Count) return float.NaN;
            Point stop = line.Round[index];
            float front = Along(stop.Candidates);
            return float.IsNaN(front) ? Along(stop.All) : front;

            float Along(List<(int lane, float along)> places)
            {
                for (int i = 0; places != null && i < places.Count; i++)
                {
                    if (places[i].lane == lane) return places[i].along;
                }

                return float.NaN;
            }
        }

        /// <summary>
        /// Whether a vehicle stands in the row of the stop <paramref name="key"/>, and where its front is: in a berth, or
        /// with its doors shut and its berth given up, waiting for a gap to set off into (not for ever, <see cref="WaitedForUntil"/>).
        /// </summary>
        bool InRow(Line line, Run run, long key, ulong tick, out int lane, out float front)
        {
            lane = -1;
            front = 0f;
            if (run.At < 0 || run.At >= line.Round.Count || line.Round[run.At].Key != key || run.Lane < 0 || run.Lane >= m_Sim.Network.Lanes.Count) return false;
            if (run.Agent < 0)
            {
                if (run.Bay < 0 || run.BayStop != key) return false;
                lane = run.Lane;
                front = run.Distance - StandBack(line, run);
                return true;
            }

            if (!IsSettingOff(m_Sim, run) || tick >= WaitedForUntil(run)) return false;
            Route route = m_Sim.Agents[run.Agent].Route;
            if (route == null || route.Steps[0].Traversable != run.Lane) return false; // a tram that has gone over to the other track
            lane = run.Lane;
            front = route.StartOffset;
            return true;
        }

        /// <summary>A place on lane <paramref name="other"/> as metres along <paramref name="lane"/>, beside it.</summary>
        float OnLane(int lane, int other, float along)
        {
            if (lane == other) return along;
            Polyline path = m_Sim.Network.Lanes[other].Path;
            LaneLocator.Project(m_Sim.Network.Lanes[lane].Path, path.PointAt(math.clamp(along, 0f, path.Length)).xz, out float at);
            return at;
        }

        /// <summary>The vehicles standing in a stop's row but <paramref name="asking"/>: how many, and the front and tail of the last, along <paramref name="lane"/>. Their berths are left in <see cref="m_TakenBays"/>.</summary>
        int LookAtRow(long key, Run asking, int lane, ulong tick, out float front, out float tail)
        {
            m_TakenBays.Clear();
            m_RowLanes.Clear();
            front = tail = float.PositiveInfinity;
            int count = 0;
            foreach (Line l in m_Lines)
            {
                foreach (Run r in l.Runs)
                {
                    if (r == asking || !InRow(l, r, key, tick, out int on, out float at)) continue;
                    count++;
                    if (r.Agent < 0) m_TakenBays.Add(r.Bay);
                    if (!m_RowLanes.Contains(on)) m_RowLanes.Add(on);
                    float end = OnLane(lane, on, at - (l.ProfileFor(r)?.Length ?? 0f));
                    if (end >= tail) continue;
                    tail = end;
                    front = OnLane(lane, on, at);
                }
            }

            return count;
        }

        /// <summary>
        /// The berth of a stop's row for a vehicle, and where on its lane its front stands there: at
        /// <paramref name="place"/> as given with nobody there, else behind the last one. False when it waits: every
        /// berth is taken, or the row is too short behind that one for this vehicle.
        /// </summary>
        bool RowBerth(Line line, Run run, int index, int lane, ulong tick, ref float place, out int bay, out float lastFront)
        {
            long key = line.Round[index].Key;
            StopBerths berths = BerthsOf(key);
            int count = LookAtRow(key, run, lane, tick, out lastFront, out float tail);
            bay = 0;
            if (count == 0) return true;
            bay = count < berths.Bays ? berths.NextBay(m_TakenBays) : -1;
            if (bay < 0) return false;
            float front = FrontAt(line, index, lane);
            if (float.IsNaN(front)) front = place;
            float behind = math.min(place, tail - StopBerths.GapMetres);
            if (behind <= 0f || !berths.HasRoom(front - behind, line.ProfileFor(run)?.Length ?? 0f, RowSlack)) return false;
            place = behind;
            return true;
        }

        /// <summary>
        /// Ends the trip of each vehicle coming up to a stop with one row of berths where it will stand there: behind the
        /// last one standing, or at the front once that has gone. With no berth for it, somebody waiting for one, or
        /// another vehicle between the two, its trip goes on to the front, and it waits on its way with the rest.
        /// </summary>
        void KeepRows(ulong tick)
        {
            if (!m_HasRows) return;
            foreach (Line line in m_Lines)
            {
                foreach (Run run in line.Runs)
                {
                    if (run.Agent < 0 || run.Agent >= m_Sim.Agents.Count || run.ShortLeg || run.NextLane < 0 || line.Round.Count == 0) continue;
                    int next = run.FromDepot ? 0 : (run.At + 1) % line.Round.Count;
                    long key = line.Round[next].Key;
                    if (!BerthsOf(key).OneRow) continue;
                    TrafficAgent agent = m_Sim.Agents[run.Agent];
                    if (!agent.Spawned || agent.Finished || !agent.OnLastStep || agent.CurrentStep.Traversable != run.NextLane) continue;
                    float front = FrontAt(line, next, run.NextLane);
                    if (float.IsNaN(front)) continue;

                    float at = m_Sim.CurrentDistance(agent), place = front, end = front;
                    if (RowBerth(line, run, next, run.NextLane, tick, ref place, out _, out float last) && place < front && at <= place + 1f &&
                        AtStop(key).waiting == 0 && !AnybodyBetween(agent, key, at, last))
                    {
                        end = math.max(place, at);
                    }

                    if (end == agent.EndDistance || end == front && agent.EndDistance >= front - 1f) continue;
                    if (m_Sim.EndTripAt(agent.Id, end)) run.NextDistance = end;
                }
            }
        }

        /// <summary>Whether another vehicle is ahead of one coming to a row and not past the last one standing there, whose front is at <paramref name="last"/>: in its lane, those of the row, or those that wait there.</summary>
        bool AnybodyBetween(TrafficAgent agent, long key, float at, float last)
        {
            int lane = agent.CurrentStep.Traversable;
            if (In(lane)) return true;
            foreach (int l in m_RowLanes)
            {
                if (l != lane && In(l)) return true;
            }

            foreach (int l in KerbsideLanesOf(key))
            {
                if (l != lane && !m_RowLanes.Contains(l) && In(l)) return true;
            }

            return false;

            bool In(int l)
            {
                foreach (int id in m_Sim.QueueOf(l))
                {
                    if (id == agent.Id) continue;
                    float o = OnLane(lane, l, m_Sim.CurrentDistance(m_Sim.Agents[id]));
                    if (o > at && o < last) return true;
                }

                return false;
            }
        }
    }
}
