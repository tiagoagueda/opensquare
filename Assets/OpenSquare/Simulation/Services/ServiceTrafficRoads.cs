using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Services;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Services
{
    /// <summary>
    /// Service vehicles as traffic agents (issue #281): puts each leg of a run
    /// on the traffic on the player's roads, as a road vehicle of the service's
    /// kind (<see cref="AgentProfile.Role"/>: "refuse", "police", "fire"...),
    /// and tells the <see cref="ServiceDispatcher"/> when the agent's trip
    /// ended. Follows the traffic across road edits as freight does: agents
    /// the rebuilt traffic kept drive on, the others go on from where they were
    /// (issue #1867), as those taken off a jam do. Trip ends are queued and
    /// handed over in the dispatch system's update, never from inside the traffic step.
    /// </summary>
    public sealed class ServiceTrafficRoads : IServiceRoads, IServiceTravelTimes
    {
        /// <summary>Furthest a building or a call may be from the road its vehicle uses, metres.</summary>
        public const float MaxAccessMetres = 500f;

        /// <summary>Lanes a little further than the nearest are tried too (the nearest may lead nowhere).</summary>
        const float LaneSpread = 15f;
        const int MaxLaneTries = 4;

        readonly ServiceDispatcher m_Dispatcher;

        /// <summary>Trips that ended since the last flush: the agent, and where it was taken off the road (null: it arrived).</summary>
        readonly List<(int agent, float2? lostAt)> m_Ended = new List<(int, float2?)>();
        readonly Dictionary<ServiceVehicles, AgentProfile> m_Profiles = new Dictionary<ServiceVehicles, AgentProfile>();
        TrafficSim m_Bound;
        LaneLocator m_Locator;

        public ServiceTrafficRoads(ServiceDispatcher dispatcher)
        {
            m_Dispatcher = dispatcher;
        }

        /// <summary>The traffic the vehicles drive on now, or null.</summary>
        public TrafficSim Bound => m_Bound;

        /// <summary>
        /// Follows <paramref name="sim"/> (null: no traffic, every leg by estimate).
        /// After a road edit (<see cref="TrafficSim.Predecessor"/>) agents the new
        /// traffic kept drive on; the others, and all on any other change, go on from where they were.
        /// </summary>
        public void Follow(TrafficSim sim, ulong tick)
        {
            if (sim == m_Bound) return;
            bool followed = sim != null && m_Bound != null && sim.Predecessor == m_Bound;
            Bind(sim, tick, followed);
        }

        /// <summary>After a loaded game: drives on <paramref name="sim"/> (null for none), keeping the agents it still has when <paramref name="sameTraffic"/>.</summary>
        public void Adopt(TrafficSim sim, ulong tick, bool sameTraffic)
        {
            m_Ended.Clear();
            Bind(sim, tick, sim != null && sameTraffic, flush: false);
        }

        void Bind(TrafficSim sim, ulong tick, bool keep, bool flush = true)
        {
            if (flush) Flush(tick);
            if (m_Bound != null)
            {
                m_Bound.TripEnded -= OnTripEnded;
                m_Bound.IsEmergency = null;
            }

            System.Predicate<int> kept = null;
            if (keep) kept = a => a >= 0 && a < sim.Agents.Count && !sim.Agents[a].Finished;
            // Where they are on the roads they are leaving; after a load those were another game's.
            TrafficSim left = flush ? m_Bound : null;
            m_Dispatcher.LoseAgents(kept, tick, a => PlaceOf(left, a));
            m_Bound = sim;
            m_Locator = sim == null ? null : new LaneLocator(sim.Network);
            if (sim != null)
            {
                sim.TripEnded += OnTripEnded;
                // A lane filter is not saved: heavy vehicles on the road get theirs back (#1679).
                for (int a = 0; a < sim.Agents.Count; a++)
                {
                    TrafficAgent agent = sim.Agents[a];
                    if (!agent.Finished && agent.Profile.LaneFilter == null && agent.Profile.Length >= AgentProfile.HeavyFromLength && m_Dispatcher.VehicleOfAgent(agent.Id) != null)
                    {
                        agent.Profile.LaneFilter = FitsTall;
                    }
                }

                sim.IsEmergency = m_Dispatcher.IsEmergency; // blue lights: signal pre-emption, others give way (issue #157)
            }
        }

        void OnTripEnded(TrafficAgent agent)
        {
            ServiceVehicle v = m_Dispatcher.VehicleOfAgent(agent.Id);
            if (v == null) return;
            if (agent.Arrived)
            {
                m_Ended.Add((agent.Id, null));
                return;
            }

            (float x, float z)? at = PlaceOf(m_Bound, agent.Id);
            m_Ended.Add((agent.Id, at.HasValue ? new float2(at.Value.x, at.Value.z) : new float2(v.FromX, v.FromZ)));
        }

        /// <summary>Where an agent is, or null when that is not known (forgotten). One waiting to go on after a jam is where it was taken off.</summary>
        static (float x, float z)? PlaceOf(TrafficSim sim, int agent)
        {
            if (sim == null || agent < 0 || agent >= sim.Agents.Count) return null;
            TrafficAgent a = sim.Agents[agent];
            if (a?.Route == null || a.Route.Steps.Count == 0) return null;
            sim.GetPose(a, out float3 p, out _);
            return math.isfinite(p.x) && math.isfinite(p.z) ? (p.x, p.z) : ((float, float)?)null;
        }

        /// <summary>Hands the trips that ended since the last call to the dispatcher, in the order they ended.</summary>
        public void Flush(ulong tick)
        {
            foreach ((int agent, float2? lostAt) in m_Ended)
            {
                if (lostAt.HasValue) m_Dispatcher.DriveLost(agent, lostAt.Value.x, lostAt.Value.y, tick);
                else m_Dispatcher.DriveEnded(agent, tick);
            }

            m_Ended.Clear();
        }

        public int Drive(ServiceVehicles vehicles, bool emergency, float fromX, float fromZ, float toX, float toZ, ulong tick)
        {
            if (m_Bound == null || m_Locator == null) return ServiceDispatcher.NoTraffic;
            AgentProfile profile = ProfileOf(vehicles);
            if (FindWay(profile, fromX, fromZ, toX, toZ, out (int lane, float along) start, out (int lane, float along) end) == null) return ServiceDispatcher.NoRoute;
            return m_Bound.AddTrip(TravelMode.Car, start.lane, start.along, end.lane, end.along, tick, profile);
        }

        public bool TravelTime(ServiceVehicles vehicles, float fromX, float fromZ, float toX, float toZ, out float seconds)
        {
            if (m_Bound == null || m_Locator == null)
            {
                seconds = ServiceDispatcher.EstimateTicks(vehicles, fromX, fromZ, toX, toZ) / (float)SimConstants.TicksPerSecond;
                return true;
            }

            Route way = FindWay(ProfileOf(vehicles), fromX, fromZ, toX, toZ, out _, out _);
            seconds = way?.Seconds ?? 0f;
            return way != null;
        }

        /// <summary>The way between the roads nearest two places (a few lanes tried at each end), or null when no road is near or none leads there.</summary>
        Route FindWay(AgentProfile profile, float fromX, float fromZ, float toX, float toZ, out (int lane, float along) start, out (int lane, float along) end)
        {
            start = end = default;
            var from = new float2(fromX, fromZ);
            var to = new float2(toX, toZ);
            if (!m_Locator.TryNearest(from, TravelMode.Car, MaxAccessMetres, out _, out _, out float nearFrom)
                || !m_Locator.TryNearest(to, TravelMode.Car, MaxAccessMetres, out _, out _, out float nearTo))
            {
                return null;
            }

            List<(int lane, float along, float away)> starts = m_Locator.Nearby(from, TravelMode.Car, nearFrom + LaneSpread);
            List<(int lane, float along, float away)> ends = m_Locator.Nearby(to, TravelMode.Car, nearTo + LaneSpread);
            for (int a = 0; a < starts.Count && a < MaxLaneTries; a++)
            {
                for (int b = 0; b < ends.Count && b < MaxLaneTries; b++)
                {
                    Route way = m_Bound.Pathfinder.Find(TravelMode.Car, profile.MaxSpeed, starts[a].lane, starts[a].along, ends[b].lane, ends[b].along, null, profile.LaneFilter);
                    if (way == null) continue;
                    start = (starts[a].lane, starts[a].along);
                    end = (ends[b].lane, ends[b].along);
                    return way;
                }
            }

            return null;
        }

        /// <summary>The lanes of fire engines and refuse lorries: they drive as cars, so no lorry rule keeps them out of a low tunnel (#1679).</summary>
        static readonly System.Func<Lane, bool> FitsTall = lane => lane.FitsTall;

        /// <summary>The traffic profile of a service's vehicles: its length, top speed, role and model; heavy from 7.5 m.</summary>
        public AgentProfile ProfileOf(ServiceVehicles v)
        {
            if (m_Profiles.TryGetValue(v, out AgentProfile p)) return p;
            bool heavy = v.LengthMetres >= AgentProfile.HeavyFromLength;
            p = new AgentProfile
            {
                Length = v.LengthMetres,
                MaxSpeed = v.SpeedMetresPerSecond,
                Accel = heavy ? 0.8f : 1.5f,
                Decel = heavy ? 2f : 2.5f,
                MinGap = heavy ? 2.5f : 2f,
                Headway = heavy ? 1.6f : 1.2f,
                Role = string.IsNullOrEmpty(v.Kind) ? null : v.Kind,
                AssetKey = string.IsNullOrEmpty(v.Asset) ? null : v.Asset,
                LaneFilter = heavy ? FitsTall : null,
            };
            m_Profiles[v] = p;
            return p;
        }
    }
}
