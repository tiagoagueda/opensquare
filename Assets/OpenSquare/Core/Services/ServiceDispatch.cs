using System;
using System.Collections.Generic;
using System.IO;

namespace OpenSquare.Core.Services
{
    /// <summary>
    /// A call for a service vehicle (issue #281): a bin to empty, a crime, a
    /// fire, a patient, a body, a parcel. The service that makes it says which
    /// fleet answers (<see cref="Category"/>) and which handler hears how it
    /// went (<see cref="Kind"/>); <see cref="Target"/> and <see cref="Amount"/>
    /// are the service's own, kept and saved but never read by the dispatcher.
    /// </summary>
    public struct ServiceCall
    {
        /// <summary>The service category whose buildings answer it (those whose type has <see cref="ServiceType.Vehicles"/>).</summary>
        public string Category;

        /// <summary>The handler that hears how it went (<see cref="ServiceDispatcher.Handle"/>); empty: the category's.</summary>
        public string Kind;

        /// <summary>Where the vehicle goes, map metres.</summary>
        public float X;
        public float Z;

        /// <summary>
        /// Blue lights: the vehicle drives to it as an emergency vehicle
        /// (<see cref="ServiceDispatcher.IsEmergency"/>, read by signal pre-emption,
        /// issue #157), and the call is answered before ordinary ones.
        /// </summary>
        public bool Emergency;

        /// <summary>Seconds on site (movement clock); 0: the vehicles' <see cref="ServiceVehicles.ServiceSeconds"/>.</summary>
        public int ServiceSeconds;

        /// <summary>The service's own reference (a building's persistent id, a household id...).</summary>
        public long Target;

        /// <summary>The service's own quantity (kilograms of waste, patients, letters...).</summary>
        public int Amount;

        /// <summary>Ticks it may wait for a free vehicle before it fails as <see cref="ServiceJobEnd.Expired"/>; 0: no limit.</summary>
        public ulong ExpiresAfterTicks;

        /// <summary>
        /// The calls of its kind this one stands for (issue #1862), itself among them;
        /// 0 reads as 1 (<see cref="Stands"/>). At the faster paces days go by many
        /// times quicker than vehicles drive, so one call in <c>SimClock.TripSampleEvery</c>
        /// is driven and stands for the others, as trips do (<c>TripSampling</c>). Fixed
        /// when the call is made, so a change of pace counts nothing twice. The vehicle on
        /// it stands for that many vehicles: they share its <see cref="Amount"/>, and its next
        /// stop may be that much farther (<see cref="ServiceRounds"/>). What it is a
        /// weight of is the service's own to count.
        /// </summary>
        public int Weight;

        /// <summary>The real calls this one stands for, at least 1.</summary>
        public int Stands => Math.Max(1, Weight);

        /// <summary>The handler key: <see cref="Kind"/>, or the category when it is empty.</summary>
        public string HandlerKey => string.IsNullOrEmpty(Kind) ? Category ?? string.Empty : Kind;
    }

    /// <summary>
    /// The arithmetic of calls that stand for several (<see cref="ServiceCall.Weight"/>,
    /// issue #1862), shared by refuse, post, hearses and the police.
    /// </summary>
    public static class ServiceRounds
    {
        /// <summary>The weight of a call made now: the clock's sampling rate (<c>SimClock.TripSampleEvery</c>), at least 1.</summary>
        public static int WeightOf(int sampleEvery) => Math.Max(1, sampleEvery);

        /// <summary>What each of the <paramref name="weight"/> vehicles a call stands for carries of its amount, rounded up.</summary>
        public static int Share(int amount, int weight)
        {
            if (amount <= 0) return 0;
            int w = Math.Max(1, weight);
            return (int)(((long)amount + w - 1) / w);
        }

        /// <summary>
        /// Whole calendar days that pass in <paramref name="seconds"/> of the movement clock at
        /// a pace, given as its sampling rate (<c>TripSampling.SampleEvery</c> of the pace alone:
        /// 1 is a day an hour): what a vehicle on its way must be allowed, for a delay counted in days.
        /// </summary>
        public static int DaysIn(int seconds, int paceRate) => (int)((long)Math.Max(0, seconds) * Math.Max(1, paceRate) / 3600);

        /// <summary>
        /// How far a call of a weight reaches where an ordinary one reaches
        /// <paramref name="metres"/>: it covers that many times the ground, so the
        /// square root of it as far.
        /// </summary>
        public static float Reach(float metres, int weight) => metres * (float)Math.Sqrt(Math.Max(1, weight));
    }

    /// <summary>Where a job is.</summary>
    public enum ServiceJobStatus : byte
    {
        /// <summary>No vehicle free yet.</summary>
        Waiting,

        /// <summary>A vehicle is on its way.</summary>
        EnRoute,

        /// <summary>The vehicle is there, at work.</summary>
        OnSite,

        /// <summary>Done; the vehicle drives back to its building.</summary>
        Done,

        /// <summary>Cancelled while a vehicle was out: it goes back without working.</summary>
        Cancelled,
    }

    /// <summary>Why a job ended without the work being done.</summary>
    public enum ServiceJobEnd : byte
    {
        /// <summary>The city has no building of the category with vehicles.</summary>
        NoFleet,

        /// <summary>No vehicle was free, or none had a way there, within <see cref="ServiceCall.ExpiresAfterTicks"/>.</summary>
        Expired,

        /// <summary><see cref="ServiceDispatcher.Cancel"/>.</summary>
        Cancelled,
    }

    /// <summary>One call being answered. Read only outside the dispatcher.</summary>
    public sealed class ServiceJob
    {
        public long Id { get; internal set; }
        public ServiceCall Call { get; internal set; }
        public ServiceJobStatus Status { get; internal set; }

        /// <summary>Movement-clock tick it was called, and the tick its vehicle got there (0 until then).</summary>
        public ulong CalledTick { get; internal set; }
        public ulong ArrivedTick { get; internal set; }

        /// <summary>The vehicle answering it (<see cref="ServiceVehicle.Id"/>), or 0.</summary>
        public int Vehicle { get; internal set; }

        /// <summary>The building the vehicle came from, or 0.</summary>
        public int Building { get; internal set; }

        /// <summary>
        /// What the job put on its vehicle, in <see cref="ServiceCall.Amount"/> units: from
        /// arrival the call's amount, at most the room left (<see cref="ServiceDispatcher.RoomLeft"/>);
        /// a handler may change it in <see cref="ServiceJobHandler.Arrived"/> (<see cref="ServiceDispatcher.SetLoaded"/>).
        /// Counted on the vehicle's load once the work is done.
        /// </summary>
        public int Loaded { get; internal set; }

        /// <summary>Waiting because no free vehicle has a way to it: tried again from this tick; 0: whenever a vehicle is free.</summary>
        public ulong RetryTick { get; internal set; }
    }

    /// <summary>
    /// What a service does when its calls are answered: count the waste
    /// collected, catch the burglar, put the fire out. Register one per call
    /// kind with <see cref="ServiceDispatcher.Handle"/>; handlers are code, not
    /// state, so register them again whenever a world (or a loaded game) starts.
    /// Each is called from the dispatcher's update, in a fixed order, and may
    /// make or cancel calls.
    /// </summary>
    public class ServiceJobHandler
    {
        /// <summary>The vehicle got there; it works for the call's service time.</summary>
        public virtual void Arrived(ServiceDispatcher dispatcher, ServiceJob job, ulong tick)
        {
        }

        /// <summary>The work is done; the vehicle sets off back.</summary>
        public virtual void Completed(ServiceDispatcher dispatcher, ServiceJob job, ulong tick)
        {
        }

        /// <summary>The vehicle of a completed job is back at its building (unload the truck, free the bed). Not called when its building has gone.</summary>
        public virtual void Returned(ServiceDispatcher dispatcher, ServiceJob job, ulong tick)
        {
        }

        /// <summary>The job ended without the work: no fleet, expired, or cancelled.</summary>
        public virtual void Failed(ServiceDispatcher dispatcher, ServiceJob job, ServiceJobEnd why, ulong tick)
        {
        }
    }

    /// <summary>
    /// How service vehicles get about: the simulation's traffic
    /// (<c>Simulation/Services/ServiceTrafficRoads.cs</c>) or, in tests, anything.
    /// </summary>
    public interface IServiceRoads
    {
        /// <summary>
        /// Puts a vehicle on the road from one place to another, leaving at
        /// <paramref name="tick"/>. Returns the traffic agent that drives it
        /// (report its end with <see cref="ServiceDispatcher.DriveEnded"/> or
        /// <see cref="ServiceDispatcher.DriveLost"/>); <see cref="ServiceDispatcher.NoTraffic"/>
        /// where the map has no traffic: the dispatcher then times it by an estimate; or
        /// <see cref="ServiceDispatcher.NoRoute"/> when there is no way by road (issue #1867).
        /// </summary>
        int Drive(ServiceVehicles vehicles, bool emergency, float fromX, float fromZ, float toX, float toZ, ulong tick);
    }

    /// <summary>Roads that can also say how long a drive takes now, for choosing between a few buildings (issue #1867).</summary>
    public interface IServiceTravelTimes
    {
        /// <summary>Seconds a vehicle takes from one place to another, as the traffic is now; false when there is no way.</summary>
        bool TravelTime(ServiceVehicles vehicles, float fromX, float fromZ, float toX, float toZ, out float seconds);
    }

    /// <summary>Which leg of a run a vehicle is on.</summary>
    public enum ServiceVehicleLeg : byte
    {
        Outbound,
        OnSite,
        Returning,
    }

    /// <summary>A service vehicle out of its building. Vehicles at home are only counted (<see cref="ServiceDispatcher.Free"/>).</summary>
    public sealed class ServiceVehicle
    {
        /// <summary>Never reused.</summary>
        public int Id { get; internal set; }
        public int Building { get; internal set; }

        /// <summary>The <see cref="ServiceType.Id"/> of its building, kept so it can drive home after the type or building changed.</summary>
        public string TypeId { get; internal set; } = string.Empty;
        public long Job { get; internal set; }
        public ServiceVehicleLeg Leg { get; internal set; }

        /// <summary>The traffic agent driving this leg, or -1 (on site, or a leg timed by estimate).</summary>
        public int Agent { get; internal set; } = -1;

        /// <summary>When the leg ends, when <see cref="Agent"/> is -1.</summary>
        public ulong Until { get; internal set; }

        /// <summary>Where the leg goes (the call's place, or its building).</summary>
        public float ToX { get; internal set; }
        public float ToZ { get; internal set; }

        /// <summary>Its building's position when it left (it goes back there).</summary>
        public float HomeX { get; internal set; }
        public float HomeZ { get; internal set; }

        /// <summary>Where the leg it is on started, and the tick it did (issue #221: where a helicopter is in the air, <see cref="ServiceFlight"/>).</summary>
        public float FromX { get; internal set; }
        public float FromZ { get; internal set; }
        public ulong Departed { get; internal set; }

        /// <summary>Traffic took it off the road at <see cref="FromX"/>, <see cref="FromZ"/> (stuck, or its street was rebuilt): it goes on from there at the next update.</summary>
        public bool Lost { get; internal set; }

        /// <summary>Times it went on from where traffic lost it on this leg (<see cref="ServiceDispatcher.MaxRestarts"/>).</summary>
        public int Restarts { get; internal set; }

        /// <summary>What it carries from the calls done this run (<see cref="ServiceJob.Loaded"/> summed, each shared by the vehicles it stands for: <see cref="ServiceRounds.Share"/>).</summary>
        public int Load { get; internal set; }

        /// <summary>Calls it reached this run (rounds, <see cref="ServiceVehicles.Stops"/>).</summary>
        public int Stops { get; internal set; }

        /// <summary>Jobs done earlier on this run's round, carried home (their handlers hear <c>Returned</c> when it gets back), in order.</summary>
        public List<long> Carried { get; } = new List<long>();
    }

    /// <summary>What the dispatcher has done since the game started (saved).</summary>
    public sealed class ServiceDispatchStats
    {
        public int Calls;
        public int Dispatched;
        public int Completed;
        public int NoFleet;
        public int Expired;
        public int Cancelled;

        /// <summary>Legs that went by estimate: a map without traffic, or a way home that is gone.</summary>
        public int Estimated;

        /// <summary>Times a vehicle traffic lost (stuck, a road edit, a loaded game) drove on from where it was (issue #1867).</summary>
        public int Resumed;

        /// <summary>Ticks from call to arrival, summed over arrivals; with <see cref="Arrivals"/>, the mean response time.</summary>
        public ulong ResponseTicks;
        public int Arrivals;

        /// <summary>Calls answered by a vehicle already out on a round, going on from the last one (issue #283).</summary>
        public int Chained;

        /// <summary>Legs flown (issue #221: helicopters, <see cref="ServiceVehicles.Flies"/>), out and back.</summary>
        public int Flights;
    }

    /// <summary>
    /// The generic dispatch layer for service vehicles (issue #281; see
    /// docs/design/SERVICES.md, "Service vehicles"). Services make calls
    /// (<see cref="Call"/>); each update the waiting calls, emergencies first,
    /// then oldest first, get the free vehicle that is there first (the quickest
    /// by road of the few nearest, ties by building id) among the open buildings of the
    /// call's category whose type has vehicles. The vehicle drives out through
    /// traffic (<see cref="IServiceRoads"/>), works its service time, and
    /// drives back; the call's handler hears each step. Pure and deterministic
    /// (fixed orders, the movement clock) and saved (<see cref="Write"/>).
    /// </summary>
    public sealed class ServiceDispatcher
    {
        /// <summary>Fastest an estimated leg takes, seconds.</summary>
        public const float MinLegSeconds = 5f;

        /// <summary>Estimated legs: straight line times this, at the vehicle's top speed.</summary>
        public const float DetourFactor = 1.3f;

        /// <summary>What <see cref="IServiceRoads.Drive"/> answers where the map has no traffic: the leg is timed by an estimate.</summary>
        public const int NoTraffic = -1;

        /// <summary>What <see cref="IServiceRoads.Drive"/> answers when no road leads there: that vehicle cannot take the call.</summary>
        public const int NoRoute = -2;

        /// <summary>Buildings whose way to a call is looked up at once, nearest first in a straight line; more only while none of them has a way.</summary>
        public const int NearestTimed = 3;

        /// <summary>Most buildings (and next stops of a round) tried for one call, so a cut-off call costs little.</summary>
        public const int MostTried = 6;

        /// <summary>A call no free vehicle has a way to is tried again after this long, seconds.</summary>
        public const int RetrySeconds = 30;

        /// <summary>The same for a call that is no emergency, so a district cut off from the roads costs few searches.</summary>
        public const int OrdinaryRetrySeconds = 300;

        /// <summary>Times on one leg a vehicle goes on from where traffic lost it; then its call goes to another, and one on its way home is timed.</summary>
        public const int MaxRestarts = 3;

        /// <summary>For vehicles whose type is gone: what they drive as on their way home.</summary>
        static readonly ServiceVehicles Fallback = new ServiceVehicles();

        readonly SortedDictionary<long, ServiceJob> m_Jobs = new SortedDictionary<long, ServiceJob>();
        readonly SortedDictionary<int, ServiceVehicle> m_Vehicles = new SortedDictionary<int, ServiceVehicle>();
        readonly Dictionary<int, int> m_ByAgent = new Dictionary<int, int>();
        readonly Dictionary<string, ServiceJobHandler> m_Handlers = new Dictionary<string, ServiceJobHandler>(StringComparer.Ordinal);
        readonly SortedDictionary<int, ServicePoint> m_Buildings = new SortedDictionary<int, ServicePoint>();
        readonly Dictionary<int, int> m_Out = new Dictionary<int, int>();
        ServiceRegistry m_Registry = new ServiceRegistry();
        long m_NextJob = 1;
        int m_NextVehicle = 1;
        bool m_AssignDue;

        public ServiceDispatchStats Stats { get; private set; } = new ServiceDispatchStats();

        /// <summary>The latest emergency calls, where they were and how long the first vehicle took (issue #741). Saved.</summary>
        public ResponseLog Responses { get; } = new ResponseLog();

        /// <summary>The service types the buildings are of (<see cref="SetBuildings"/>).</summary>
        public ServiceRegistry Registry => m_Registry;

        /// <summary>Jobs not yet over, by id (waiting, on the way, on site; and done or cancelled ones whose vehicle is still out).</summary>
        public IEnumerable<ServiceJob> Jobs => m_Jobs.Values;

        /// <summary>The service buildings as last set (<see cref="SetBuildings"/>), by id.</summary>
        public IEnumerable<ServicePoint> Buildings => m_Buildings.Values;

        /// <summary>Vehicles out of their buildings, by id.</summary>
        public IEnumerable<ServiceVehicle> Vehicles => m_Vehicles.Values;

        public int VehiclesOut => m_Vehicles.Count;

        /// <summary>Calls waiting for a free vehicle.</summary>
        public int Waiting
        {
            get
            {
                int n = 0;
                foreach (ServiceJob j in m_Jobs.Values)
                {
                    if (j.Status == ServiceJobStatus.Waiting) n++;
                }

                return n;
            }
        }

        /// <summary>Hears how calls of a kind (<see cref="ServiceCall.HandlerKey"/>) went; null removes it. Not saved.</summary>
        public void Handle(string kind, ServiceJobHandler handler)
        {
            if (kind == null) throw new ArgumentNullException(nameof(kind));
            if (handler == null) m_Handlers.Remove(kind);
            else m_Handlers[kind] = handler;
        }

        /// <summary>
        /// The service buildings as they are now, and the types they are of.
        /// Call whenever they change; vehicles out finish their runs even when
        /// their building closed or went.
        /// </summary>
        public void SetBuildings(IEnumerable<ServicePoint> buildings, ServiceRegistry registry)
        {
            m_Registry = registry ?? new ServiceRegistry();
            m_Buildings.Clear();
            if (buildings != null)
            {
                foreach (ServicePoint p in buildings)
                {
                    m_Buildings[p.Id] = p;
                }
            }

            m_AssignDue = true;
        }

        /// <summary>The vehicles a building has now (its type's count, by staffing; none when closed or with no vehicles).</summary>
        public int Fleet(int building)
        {
            if (!m_Buildings.TryGetValue(building, out ServicePoint p)) return 0;
            ServiceVehicles v = m_Registry.Find(p.TypeKey)?.Vehicles;
            return v?.FleetAt(p.StaffingBp, p.Open) ?? 0;
        }

        /// <summary>Vehicles of a building out on runs.</summary>
        public int Out(int building) => m_Out.TryGetValue(building, out int n) ? n : 0;

        /// <summary>Vehicles at a building, free to go.</summary>
        public int Free(int building) => Math.Max(0, Fleet(building) - Out(building));

        /// <summary>Vehicles free in a category's buildings, less the calls already waiting for one: what new calls can count on.</summary>
        public int FreeFor(string category)
        {
            int n = 0;
            foreach (ServicePoint p in m_Buildings.Values)
            {
                if (m_Registry.Find(p.TypeKey)?.CategoryId == category) n += Free(p.Id);
            }

            foreach (ServiceJob j in m_Jobs.Values)
            {
                if (j.Status == ServiceJobStatus.Waiting && j.Call.Category == category) n--;
            }

            return Math.Max(0, n);
        }

        public ServiceJob Job(long id) => m_Jobs.TryGetValue(id, out ServiceJob j) ? j : null;

        /// <summary>
        /// Room left on the vehicle answering a job, in <see cref="ServiceCall.Amount"/> units
        /// (its type's <see cref="ServiceVehicles.Capacity"/> less what it carries); int.MaxValue
        /// when its vehicles carry without limit, 0 when no vehicle answers it. A call that
        /// stands for several has the room of that many vehicles (<see cref="ServiceCall.Weight"/>).
        /// </summary>
        public int RoomLeft(ServiceJob job)
        {
            if (job == null || !m_Vehicles.TryGetValue(job.Vehicle, out ServiceVehicle v)) return 0;
            int capacity = SpecOf(v).Capacity;
            return capacity <= 0 ? int.MaxValue : (int)Math.Min(int.MaxValue, Math.Max(0L, capacity - v.Load) * job.Call.Stands);
        }

        /// <summary>
        /// Sets what a job puts on its vehicle (a handler, on arrival: the waste
        /// actually there), clamped to 0 and the room left. Only while it is on site.
        /// </summary>
        public void SetLoaded(ServiceJob job, int amount)
        {
            if (job == null || job.Status != ServiceJobStatus.OnSite) return;
            job.Loaded = Math.Max(0, Math.Min(amount, RoomLeft(job)));
        }

        public ServiceVehicle Vehicle(int id) => m_Vehicles.TryGetValue(id, out ServiceVehicle v) ? v : null;

        /// <summary>The service vehicle a traffic agent drives, or null when it is not one.</summary>
        public ServiceVehicle VehicleOfAgent(int agent) => m_ByAgent.TryGetValue(agent, out int id) ? Vehicle(id) : null;

        /// <summary>
        /// Whether a traffic agent is a service vehicle on its way to an emergency
        /// call: blue lights. For signal pre-emption and giving way (issue #157).
        /// </summary>
        public bool IsEmergency(int agent)
        {
            ServiceVehicle v = VehicleOfAgent(agent);
            return v != null && v.Leg == ServiceVehicleLeg.Outbound && m_Jobs.TryGetValue(v.Job, out ServiceJob j)
                   && j.Status == ServiceJobStatus.EnRoute && j.Call.Emergency;
        }

        /// <summary>Makes a call; returns the job's id (never reused). It is answered at the next <see cref="Update"/>.</summary>
        public long Call(in ServiceCall call, ulong tick)
        {
            if (string.IsNullOrEmpty(call.Category)) throw new ArgumentException("a service call needs a category");
            var job = new ServiceJob { Id = m_NextJob++, Call = call, CalledTick = tick, Status = ServiceJobStatus.Waiting };
            m_Jobs[job.Id] = job;
            Stats.Calls++;
            m_AssignDue = true;
            return job.Id;
        }

        /// <summary>
        /// Calls a job off. A waiting one ends now; a vehicle on its way turns back
        /// when it gets there, without working. False when the job is over or unknown.
        /// </summary>
        public bool Cancel(long id, ulong tick)
        {
            if (!m_Jobs.TryGetValue(id, out ServiceJob job)) return false;
            switch (job.Status)
            {
                case ServiceJobStatus.Waiting:
                    m_Jobs.Remove(id);
                    break;
                case ServiceJobStatus.EnRoute:
                case ServiceJobStatus.OnSite:
                    job.Status = ServiceJobStatus.Cancelled;
                    if (m_Vehicles.TryGetValue(job.Vehicle, out ServiceVehicle v) && v.Leg == ServiceVehicleLeg.OnSite)
                    {
                        v.Until = tick; // stops work at the next update
                    }

                    break;
                default:
                    return false;
            }

            Stats.Cancelled++;
            HandlerOf(job)?.Failed(this, job, ServiceJobEnd.Cancelled, tick);
            return true;
        }

        /// <summary>Traffic reports that the agent driving a leg arrived: the leg ends at the next update.</summary>
        public void DriveEnded(int agent, ulong tick)
        {
            if (!m_ByAgent.TryGetValue(agent, out int id)) return;
            m_ByAgent.Remove(agent);
            ServiceVehicle v = m_Vehicles[id];
            v.Agent = -1;
            v.Until = tick;
        }

        /// <summary>
        /// Traffic reports that it took the agent driving a leg off the road before it
        /// arrived (stuck, a jam broken up) at <paramref name="x"/>, <paramref name="z"/>:
        /// the vehicle goes on from there at the next update (issue #1867).
        /// </summary>
        public void DriveLost(int agent, float x, float z, ulong tick)
        {
            if (!m_ByAgent.TryGetValue(agent, out int id)) return;
            ServiceVehicle v = m_Vehicles[id];
            v.FromX = x;
            v.FromZ = z;
            Lose(agent, tick);
        }

        void Lose(int agent, ulong tick)
        {
            ServiceVehicle v = m_Vehicles[m_ByAgent[agent]];
            v.Lost = true;
            DriveEnded(agent, tick);
        }

        /// <summary>
        /// The traffic changed under the vehicles (a road edit it could not follow, a
        /// loaded game): those whose agent <paramref name="kept"/> says is gone go on at
        /// the next update from <paramref name="where"/> they were, or from where the leg
        /// started when that is not known.
        /// </summary>
        public void LoseAgents(Predicate<int> kept, ulong tick, Func<int, (float x, float z)?> where = null)
        {
            var lost = new List<int>();
            foreach (KeyValuePair<int, int> a in m_ByAgent)
            {
                if (kept == null || !kept(a.Key)) lost.Add(a.Key);
            }

            lost.Sort();
            foreach (int agent in lost)
            {
                (float x, float z)? at = where?.Invoke(agent);
                if (at.HasValue) DriveLost(agent, at.Value.x, at.Value.z, tick);
                else Lose(agent, tick);
            }
        }

        /// <summary>Agents driving service vehicles now, in agent order.</summary>
        public List<int> Agents()
        {
            var list = new List<int>(m_ByAgent.Keys);
            list.Sort();
            return list;
        }

        /// <summary>
        /// Moves every run on to <paramref name="tick"/>: legs that ended go on to the
        /// next (arrive and work, set off back, come home), expired calls fail, and
        /// waiting calls get free vehicles. <paramref name="roads"/> null: every leg by estimate.
        /// </summary>
        public void Update(ulong tick, IServiceRoads roads)
        {
            var due = new List<int>();
            foreach (ServiceVehicle v in m_Vehicles.Values)
            {
                if (v.Agent < 0 && v.Until <= tick) due.Add(v.Id);
            }

            foreach (int id in due)
            {
                // A leg may end at once (no time on site): go on until the vehicle waits.
                for (int guard = 0; guard < 4 && m_Vehicles.TryGetValue(id, out ServiceVehicle v) && v.Agent < 0 && v.Until <= tick; guard++)
                {
                    Advance(v, tick, roads);
                }
            }

            ExpireAndAssign(tick, roads);
        }

        void Advance(ServiceVehicle v, ulong tick, IServiceRoads roads)
        {
            m_Jobs.TryGetValue(v.Job, out ServiceJob job);
            if (v.Lost)
            {
                GoOn(v, job, tick, roads);
                return;
            }

            switch (v.Leg)
            {
                case ServiceVehicleLeg.Outbound:
                    if (job == null || job.Status == ServiceJobStatus.Cancelled)
                    {
                        Return(v, job, tick, roads);
                        return;
                    }

                    v.Leg = ServiceVehicleLeg.OnSite;
                    v.Stops++;
                    job.Status = ServiceJobStatus.OnSite;
                    job.ArrivedTick = tick;
                    job.Loaded = Math.Max(0, Math.Min(job.Call.Amount, RoomLeft(job)));
                    Stats.Arrivals++;
                    Stats.ResponseTicks += tick - job.CalledTick;
                    if (job.Call.Emergency)
                    {
                        Responses.Add(job.Call.X, job.Call.Z, (int)Math.Min(int.MaxValue, (tick - job.CalledTick) / SimConstants.TicksPerSecond), job.Call.Category);
                    }

                    int seconds = job.Call.ServiceSeconds > 0 ? job.Call.ServiceSeconds : SpecOf(v).ServiceSeconds;
                    v.Until = tick + (ulong)seconds * SimConstants.TicksPerSecond;
                    HandlerOf(job)?.Arrived(this, job, tick);
                    return;

                case ServiceVehicleLeg.OnSite:
                    if (job != null && job.Status == ServiceJobStatus.OnSite)
                    {
                        job.Status = ServiceJobStatus.Done;
                        Stats.Completed++;
                        v.Load += ServiceRounds.Share(job.Loaded, job.Call.Stands);
                        HandlerOf(job)?.Completed(this, job, tick);
                        if (job.Status == ServiceJobStatus.Done && TryNextStop(v, job, tick, roads)) return;
                    }

                    Return(v, job, tick, roads);
                    return;

                default:
                    Remove(v);
                    foreach (long id in v.Carried)
                    {
                        if (!m_Jobs.TryGetValue(id, out ServiceJob carried)) continue;
                        m_Jobs.Remove(id);
                        if (carried.Status == ServiceJobStatus.Done) HandlerOf(carried)?.Returned(this, carried, tick);
                    }

                    if (job != null)
                    {
                        m_Jobs.Remove(job.Id);
                        if (job.Status == ServiceJobStatus.Done) HandlerOf(job)?.Returned(this, job, tick);
                    }

                    return;
            }
        }

        /// <summary>
        /// A vehicle traffic lost goes on from where it was (issue #1867). One on its way
        /// out that has no way on, or was lost too often, gives its call back to wait for
        /// another vehicle and goes home; one on its way home always gets there.
        /// </summary>
        void GoOn(ServiceVehicle v, ServiceJob job, ulong tick, IServiceRoads roads)
        {
            v.Lost = false;
            v.Restarts++;
            bool again = v.Restarts <= MaxRestarts;
            if (v.Leg == ServiceVehicleLeg.Returning)
            {
                if (again) Stats.Resumed++;
                StartLeg(v, false, v.FromX, v.FromZ, v.ToX, v.ToZ, tick, again ? roads : null, home: true);
                return;
            }

            if (job == null || job.Status != ServiceJobStatus.EnRoute)
            {
                Return(v, job, v.FromX, v.FromZ, tick, roads);
                return;
            }

            if (again && StartLeg(v, job.Call.Emergency, v.FromX, v.FromZ, v.ToX, v.ToZ, tick, roads))
            {
                Stats.Resumed++;
                return;
            }

            job.Status = ServiceJobStatus.Waiting;
            job.Vehicle = 0;
            job.Building = 0;
            job.RetryTick = tick + (ulong)RetrySeconds * SimConstants.TicksPerSecond;
            v.Job = 0;
            Return(v, null, v.FromX, v.FromZ, tick, roads);
        }

        void Return(ServiceVehicle v, ServiceJob job, ulong tick, IServiceRoads roads) => Return(v, job, v.ToX, v.ToZ, tick, roads);

        /// <summary>Sends a vehicle back to its building from where it is; a vehicle whose building has gone ends its run there.</summary>
        void Return(ServiceVehicle v, ServiceJob job, float fromX, float fromZ, ulong tick, IServiceRoads roads)
        {
            if (!m_Buildings.TryGetValue(v.Building, out ServicePoint home))
            {
                Remove(v);
                foreach (long id in v.Carried) m_Jobs.Remove(id);
                if (job != null) m_Jobs.Remove(job.Id);
                return;
            }

            v.Leg = ServiceVehicleLeg.Returning;
            v.HomeX = home.X;
            v.HomeZ = home.Z;
            v.Restarts = 0;
            StartLeg(v, false, fromX, fromZ, home.X, home.Z, tick, roads, home: true);
        }

        /// <summary>
        /// Rounds (issue #283): a vehicle whose type makes rounds goes on from a call
        /// just done to the nearest waiting call of the same category and handler
        /// (not an emergency) within <see cref="ServiceVehicles.RoundMetres"/> (farther for
        /// one that stands for several, <see cref="ServiceRounds.Reach"/>), ties
        /// by job id, while it has stops and room left and its building stands. A call
        /// no road leads to from here is left waiting, and the next nearest tried.
        /// </summary>
        bool TryNextStop(ServiceVehicle v, ServiceJob done, ulong tick, IServiceRoads roads)
        {
            ServiceVehicles spec = SpecOf(v);
            if (!spec.Rounds || spec.Flies || v.Stops >= spec.Stops) return false;
            if (spec.Capacity > 0 && v.Load >= spec.Capacity) return false;
            if (!m_Buildings.ContainsKey(v.Building)) return false;
            string category = done.Call.Category, key = done.Call.HandlerKey;
            for (int tried = 0; tried < NearestTimed; tried++)
            {
                ServiceJob next = NearestStop(v, spec, category, key, tick);
                if (next == null) return false;
                v.Leg = ServiceVehicleLeg.Outbound;
                v.Restarts = 0;
                if (!StartLeg(v, false, v.ToX, v.ToZ, next.Call.X, next.Call.Z, tick, roads))
                {
                    next.RetryTick = tick + (ulong)RetrySeconds * SimConstants.TicksPerSecond;
                    continue;
                }

                v.Carried.Add(done.Id);
                v.Job = next.Id;
                next.Status = ServiceJobStatus.EnRoute;
                next.Vehicle = v.Id;
                next.Building = v.Building;
                Stats.Dispatched++;
                Stats.Chained++;
                return true;
            }

            return false;
        }

        ServiceJob NearestStop(ServiceVehicle v, ServiceVehicles spec, string category, string key, ulong tick)
        {
            ServiceJob next = null;
            float bestD = float.MaxValue;
            foreach (ServiceJob j in m_Jobs.Values) // by id: ties go to the older call
            {
                if (j.Status != ServiceJobStatus.Waiting || tick < j.RetryTick || j.Call.Emergency || j.Call.Category != category || j.Call.HandlerKey != key) continue;
                float dx = j.Call.X - v.ToX, dz = j.Call.Z - v.ToZ;
                float d = dx * dx + dz * dz;
                float range = ServiceRounds.Reach(spec.RoundMetres, j.Call.Stands);
                if (d > range * range || d >= bestD) continue;
                next = j;
                bestD = d;
            }

            return next;
        }

        /// <summary>
        /// Puts a vehicle on its next leg; false, with nothing changed, when no road leads
        /// there. On a map without traffic the leg is timed by an estimate, and so is the
        /// way <paramref name="home"/> when no road leads back: a run always ends.
        /// </summary>
        bool StartLeg(ServiceVehicle v, bool emergency, float fromX, float fromZ, float toX, float toZ, ulong tick, IServiceRoads roads, bool home = false)
        {
            ServiceVehicles spec = SpecOf(v);
            int agent = spec.Flies ? NoTraffic : roads?.Drive(spec, emergency, fromX, fromZ, toX, toZ, tick) ?? NoTraffic;
            if (agent == NoRoute && !home) return false;
            v.ToX = toX;
            v.ToZ = toZ;
            v.FromX = fromX;
            v.FromZ = fromZ;
            v.Departed = tick;
            if (spec.Flies)
            {
                // A helicopter: straight there over everything, never on the roads (issue #221).
                Stats.Flights++;
                v.Agent = -1;
                v.Until = tick + FlightTicks(spec, fromX, fromZ, toX, toZ, v.Leg == ServiceVehicleLeg.Outbound);
                return true;
            }

            if (agent >= 0 && !m_ByAgent.ContainsKey(agent))
            {
                v.Agent = agent;
                m_ByAgent[agent] = v.Id;
                return true;
            }

            Stats.Estimated++;
            v.Agent = -1;
            v.Until = tick + EstimateTicks(spec, fromX, fromZ, toX, toZ);
            return true;
        }

        /// <summary>Ticks a leg takes when no traffic carries it: <see cref="DetourFactor"/> times the straight line at top speed.</summary>
        public static ulong EstimateTicks(ServiceVehicles spec, float fromX, float fromZ, float toX, float toZ)
        {
            float dx = toX - fromX, dz = toZ - fromZ;
            float seconds = Math.Max(MinLegSeconds, (float)Math.Sqrt(dx * dx + dz * dz) * DetourFactor / Math.Max(1f, spec.SpeedMetresPerSecond));
            return (ulong)Math.Ceiling(seconds * SimConstants.TicksPerSecond);
        }

        /// <summary>
        /// Ticks a flown leg takes (issue #221): the straight line at top speed (at
        /// least <see cref="MinLegSeconds"/>), plus the vehicles' <see cref="ServiceVehicles.LaunchSeconds"/>
        /// on the way out (<paramref name="outbound"/>).
        /// </summary>
        public static ulong FlightTicks(ServiceVehicles spec, float fromX, float fromZ, float toX, float toZ, bool outbound)
        {
            float dx = toX - fromX, dz = toZ - fromZ;
            float seconds = Math.Max(MinLegSeconds, (float)Math.Sqrt(dx * dx + dz * dz) / Math.Max(1f, spec.SpeedMetresPerSecond));
            if (outbound) seconds += Math.Max(0, spec.LaunchSeconds);
            return (ulong)Math.Ceiling(seconds * SimConstants.TicksPerSecond);
        }

        void ExpireAndAssign(ulong tick, IServiceRoads roads)
        {
            var waiting = new List<ServiceJob>();
            foreach (ServiceJob j in m_Jobs.Values)
            {
                if (j.Status == ServiceJobStatus.Waiting) waiting.Add(j);
            }

            if (waiting.Count == 0) return;

            // Emergencies first, then by id (the order calls were made).
            waiting.Sort((a, b) => a.Call.Emergency != b.Call.Emergency ? (a.Call.Emergency ? -1 : 1) : a.Id.CompareTo(b.Id));
            bool assign = m_AssignDue;
            m_AssignDue = false;
            foreach (ServiceJob job in waiting)
            {
                if (!HasFleet(job.Call.Category, job.Call.Emergency))
                {
                    m_Jobs.Remove(job.Id);
                    Stats.NoFleet++;
                    NoteNeverCame(job);
                    HandlerOf(job)?.Failed(this, job, ServiceJobEnd.NoFleet, tick);
                    continue;
                }

                // A call with no way to it asks again by itself; the others when a vehicle comes free.
                if (tick >= job.RetryTick && (assign || job.RetryTick > 0) && TrySend(job, tick, roads)) continue;

                if (job.Call.ExpiresAfterTicks > 0 && tick - job.CalledTick >= job.Call.ExpiresAfterTicks)
                {
                    m_Jobs.Remove(job.Id);
                    Stats.Expired++;
                    NoteNeverCame(job);
                    HandlerOf(job)?.Failed(this, job, ServiceJobEnd.Expired, tick);
                }
            }
        }

        void NoteNeverCame(ServiceJob job)
        {
            if (job.Call.Emergency) Responses.Add(job.Call.X, job.Call.Z, ResponseLog.NeverCame, job.Call.Category);
        }

        /// <summary>Whether any building of the category (open or not) is of a type with vehicles: calls of it would not fail at once.</summary>
        public bool HasFleet(string category) => HasFleet(category, true);

        /// <summary>
        /// Whether a call of the category could ever be answered: a building of a
        /// type with vehicles; flying ones (<see cref="ServiceVehicles.Flies"/>) only
        /// count for <paramref name="emergency"/> calls, the only ones they answer.
        /// </summary>
        public bool HasFleet(string category, bool emergency)
        {
            foreach (ServicePoint p in m_Buildings.Values)
            {
                ServiceType t = m_Registry.Find(p.TypeKey);
                if (t == null || t.Vehicles == null || t.Vehicles.Count <= 0 || t.CategoryId != category) continue;
                if (emergency || !t.Vehicles.Flies) return true;
            }

            return false;
        }

        /// <summary>
        /// Sends a free vehicle to a waiting call (issue #1867): from the nearest building in a
        /// straight line with a way there; to an emergency, of the few nearest, the one whose vehicle is there first by road
        /// (<see cref="IServiceTravelTimes"/>; without it, the nearest), ties by distance then
        /// building id; a building with no way there has no vehicle for it. For an emergency,
        /// a free helicopter instead when its flight (<see cref="FlightTicks"/>, fastest first,
        /// ties by building id) gets there before that vehicle, or when no ground vehicle
        /// can come (issue #221). False when the call goes on waiting.
        /// </summary>
        bool TrySend(ServiceJob job, ulong tick, IServiceRoads roads)
        {
            var near = new List<(float d, ServicePoint p, ServiceType t)>();
            ServicePoint air = default;
            ServiceType airType = null;
            ulong airTicks = ulong.MaxValue;
            foreach (ServicePoint p in m_Buildings.Values) // by id: ties go to the lower id
            {
                ServiceType t = m_Registry.Find(p.TypeKey);
                if (t?.Vehicles == null || t.CategoryId != job.Call.Category) continue;
                if (t.Vehicles.FleetAt(p.StaffingBp, p.Open) - Out(p.Id) <= 0) continue;
                if (t.Vehicles.Flies)
                {
                    if (!job.Call.Emergency) continue;
                    ulong ticks = FlightTicks(t.Vehicles, p.X, p.Z, job.Call.X, job.Call.Z, true);
                    if (ticks < airTicks)
                    {
                        airTicks = ticks;
                        air = p;
                        airType = t;
                    }

                    continue;
                }

                float dx = p.X - job.Call.X, dz = p.Z - job.Call.Z;
                near.Add((dx * dx + dz * dz, p, t));
            }

            ulong again = tick + (ulong)(job.Call.Emergency ? RetrySeconds : OrdinaryRetrySeconds) * SimConstants.TicksPerSecond;
            if (near.Count == 0 && airType == null)
            {
                // None free: when one is. A call found to have no way to it stays known as that, and asks again by itself.
                if (job.RetryTick > 0) job.RetryTick = again;
                return false;
            }

            job.RetryTick = 0;
            near.Sort((a, b) => a.d != b.d ? a.d.CompareTo(b.d) : a.p.Id.CompareTo(b.p.Id));
            // Every way asked for is a search of the streets: only an emergency is worth several. The others go by the nearest with a way.
            var times = job.Call.Emergency ? roads as IServiceTravelTimes : null;
            int most = Math.Min(near.Count, job.Call.Emergency ? MostTried : NearestTimed);
            for (int from = 0; from < most; from += NearestTimed)
            {
                // This batch's buildings with a way there, the quickest first.
                var ways = new List<(ulong ticks, int at)>();
                for (int k = from; k < Math.Min(most, from + NearestTimed); k++)
                {
                    (_, ServicePoint p, ServiceType t) = near[k];
                    ulong ticks = EstimateTicks(t.Vehicles, p.X, p.Z, job.Call.X, job.Call.Z);
                    // Alone, it is asked for the way only once, when it leaves.
                    if (times != null && (near.Count > 1 || airType != null))
                    {
                        if (!times.TravelTime(t.Vehicles, p.X, p.Z, job.Call.X, job.Call.Z, out float seconds)) continue;
                        ticks = (ulong)Math.Ceiling(Math.Max(0f, seconds) * SimConstants.TicksPerSecond);
                    }

                    ways.Add((ticks, k));
                }

                // Without travel times the nearest first, whatever their vehicles' speeds.
                if (times != null) ways.Sort((a, b) => a.ticks != b.ticks ? a.ticks.CompareTo(b.ticks) : a.at.CompareTo(b.at));
                foreach ((ulong ticks, int at) in ways)
                {
                    if (airTicks < ticks) break;
                    if (Dispatch(job, near[at].p, near[at].t, tick, roads)) return true;
                }

                if (ways.Count > 0 && airType != null) break; // the helicopter is quicker, or no way after all
            }

            if (airType != null && Dispatch(job, air, airType, tick, roads)) return true;
            job.RetryTick = again;
            return false;
        }

        /// <summary>Sends a vehicle of a building to a call; false, with nothing changed, when no road leads there.</summary>
        bool Dispatch(ServiceJob job, ServicePoint from, ServiceType type, ulong tick, IServiceRoads roads)
        {
            var v = new ServiceVehicle
            {
                Id = m_NextVehicle,
                Building = from.Id,
                TypeId = type.Id,
                Job = job.Id,
                Leg = ServiceVehicleLeg.Outbound,
                HomeX = from.X,
                HomeZ = from.Z,
            };
            if (!StartLeg(v, job.Call.Emergency, from.X, from.Z, job.Call.X, job.Call.Z, tick, roads)) return false;
            m_NextVehicle++;
            m_Vehicles[v.Id] = v;
            m_Out[from.Id] = Out(from.Id) + 1;
            job.Status = ServiceJobStatus.EnRoute;
            job.Vehicle = v.Id;
            job.Building = from.Id;
            Stats.Dispatched++;
            return true;
        }

        void Remove(ServiceVehicle v)
        {
            m_Vehicles.Remove(v.Id);
            if (v.Agent >= 0) m_ByAgent.Remove(v.Agent);
            int n = Out(v.Building) - 1;
            if (n > 0) m_Out[v.Building] = n;
            else m_Out.Remove(v.Building);
            m_AssignDue = true;
        }

        ServiceVehicles SpecOf(ServiceVehicle v) => m_Registry.Find(v.TypeId)?.Vehicles ?? Fallback;

        ServiceJobHandler HandlerOf(ServiceJob job) => m_Handlers.TryGetValue(job.Call.HandlerKey, out ServiceJobHandler h) ? h : null;

        // ---------------------------------------------------------------- saved games

        /// <summary>
        /// Format of <see cref="Write"/>; 1 is the first, 2 adds rounds (loads, stops, carried jobs; issue #283),
        /// 3 the legs flown and where and when each vehicle's leg started (helicopters, issue #221),
        /// 4 the latest emergency calls and their response times (<see cref="Responses"/>, issue #741),
        /// 5 how many calls each stands for (<see cref="ServiceCall.Weight"/>, issue #1862), calls no road leads to
        /// (<see cref="ServiceJob.RetryTick"/>) and vehicles traffic lost (<see cref="ServiceVehicle.Lost"/>, issue #1867).
        /// </summary>
        public const int SaveVersion = 5;

        /// <summary>Writes the counters, the totals, every job not yet over and every vehicle out, by id. Not the buildings or the handlers.</summary>
        public void Write(BinaryWriter w)
        {
            w.Write(m_NextJob);
            w.Write(m_NextVehicle);
            w.Write(Stats.Calls);
            w.Write(Stats.Dispatched);
            w.Write(Stats.Completed);
            w.Write(Stats.NoFleet);
            w.Write(Stats.Expired);
            w.Write(Stats.Cancelled);
            w.Write(Stats.Estimated);
            w.Write(Stats.ResponseTicks);
            w.Write(Stats.Arrivals);
            w.Write(Stats.Chained);
            w.Write(Stats.Flights);
            w.Write(Stats.Resumed);

            w.Write(m_Jobs.Count);
            foreach (ServiceJob j in m_Jobs.Values)
            {
                ServiceCall c = j.Call;
                w.Write(j.Id);
                w.Write((byte)j.Status);
                w.Write(j.CalledTick);
                w.Write(j.ArrivedTick);
                w.Write(j.Vehicle);
                w.Write(j.Building);
                w.Write(c.Category ?? string.Empty);
                w.Write(c.Kind ?? string.Empty);
                w.Write(c.X);
                w.Write(c.Z);
                w.Write(c.Emergency);
                w.Write(c.ServiceSeconds);
                w.Write(c.Target);
                w.Write(c.Amount);
                w.Write(c.ExpiresAfterTicks);
                w.Write(j.Loaded);
                w.Write(c.Stands);
                w.Write(j.RetryTick);
            }

            w.Write(m_Vehicles.Count);
            foreach (ServiceVehicle v in m_Vehicles.Values)
            {
                w.Write(v.Id);
                w.Write(v.Building);
                w.Write(v.TypeId ?? string.Empty);
                w.Write(v.Job);
                w.Write((byte)v.Leg);
                w.Write(v.Agent);
                w.Write(v.Until);
                w.Write(v.ToX);
                w.Write(v.ToZ);
                w.Write(v.HomeX);
                w.Write(v.HomeZ);
                w.Write(v.Load);
                w.Write(v.Stops);
                w.Write(v.Carried.Count);
                foreach (long id in v.Carried) w.Write(id);
                w.Write(v.FromX);
                w.Write(v.FromZ);
                w.Write(v.Departed);
                w.Write(v.Lost);
                w.Write(v.Restarts);
            }

            Responses.Write(w);
        }

        /// <summary>
        /// Reads what <see cref="Write"/> wrote, replacing everything but the handlers and
        /// the buildings. The caller then checks the agents against the loaded traffic
        /// (<see cref="LoseAgents"/>).
        /// </summary>
        public void Read(BinaryReader r, int version = SaveVersion)
        {
            Clear();
            m_NextJob = r.ReadInt64();
            m_NextVehicle = r.ReadInt32();
            Stats = new ServiceDispatchStats
            {
                Calls = r.ReadInt32(),
                Dispatched = r.ReadInt32(),
                Completed = r.ReadInt32(),
                NoFleet = r.ReadInt32(),
                Expired = r.ReadInt32(),
                Cancelled = r.ReadInt32(),
                Estimated = r.ReadInt32(),
                ResponseTicks = r.ReadUInt64(),
                Arrivals = r.ReadInt32(),
            };
            if (version >= 2) Stats.Chained = r.ReadInt32();
            if (version >= 3) Stats.Flights = r.ReadInt32();
            if (version >= 5) Stats.Resumed = r.ReadInt32();

            int jobs = r.ReadInt32();
            for (int i = 0; i < jobs; i++)
            {
                var j = new ServiceJob
                {
                    Id = r.ReadInt64(),
                    Status = (ServiceJobStatus)r.ReadByte(),
                    CalledTick = r.ReadUInt64(),
                    ArrivedTick = r.ReadUInt64(),
                    Vehicle = r.ReadInt32(),
                    Building = r.ReadInt32(),
                };
                var call = new ServiceCall
                {
                    Category = r.ReadString(),
                    Kind = r.ReadString(),
                    X = r.ReadSingle(),
                    Z = r.ReadSingle(),
                    Emergency = r.ReadBoolean(),
                    ServiceSeconds = r.ReadInt32(),
                    Target = r.ReadInt64(),
                    Amount = r.ReadInt32(),
                    ExpiresAfterTicks = r.ReadUInt64(),
                };
                j.Loaded = version >= 2 ? r.ReadInt32() : (j.Status == ServiceJobStatus.Waiting ? 0 : call.Amount);
                call.Weight = version >= 5 ? r.ReadInt32() : 1; // before: each call was one
                if (version >= 5) j.RetryTick = r.ReadUInt64();
                j.Call = call;
                m_Jobs[j.Id] = j;
            }

            int vehicles = r.ReadInt32();
            for (int i = 0; i < vehicles; i++)
            {
                var v = new ServiceVehicle
                {
                    Id = r.ReadInt32(),
                    Building = r.ReadInt32(),
                    TypeId = r.ReadString(),
                    Job = r.ReadInt64(),
                    Leg = (ServiceVehicleLeg)r.ReadByte(),
                    Agent = r.ReadInt32(),
                    Until = r.ReadUInt64(),
                    ToX = r.ReadSingle(),
                    ToZ = r.ReadSingle(),
                    HomeX = r.ReadSingle(),
                    HomeZ = r.ReadSingle(),
                };
                if (version >= 2)
                {
                    v.Load = r.ReadInt32();
                    v.Stops = r.ReadInt32();
                    int carried = r.ReadInt32();
                    for (int k = 0; k < carried; k++) v.Carried.Add(r.ReadInt64());
                }
                else
                {
                    v.Stops = 1;
                }

                if (version >= 3)
                {
                    v.FromX = r.ReadSingle();
                    v.FromZ = r.ReadSingle();
                    v.Departed = r.ReadUInt64();
                }
                else
                {
                    // Older saves had no flying vehicles: only drawing reads these.
                    v.FromX = v.HomeX;
                    v.FromZ = v.HomeZ;
                }

                if (version >= 5)
                {
                    v.Lost = r.ReadBoolean();
                    v.Restarts = r.ReadInt32();
                }

                m_Vehicles[v.Id] = v;
                m_Out[v.Building] = Out(v.Building) + 1;
                if (v.Agent >= 0) m_ByAgent[v.Agent] = v.Id;
            }

            if (version >= 4) Responses.Read(r); // before: no calls kept (Clear above)
            m_AssignDue = true;
        }

        /// <summary>No jobs, no vehicles out, the counters and totals from the start. Keeps the handlers and the buildings.</summary>
        public void Clear()
        {
            m_Jobs.Clear();
            m_Vehicles.Clear();
            m_ByAgent.Clear();
            m_Out.Clear();
            m_NextJob = 1;
            m_NextVehicle = 1;
            Stats = new ServiceDispatchStats();
            Responses.Clear();
            m_AssignDue = true;
        }
    }
}
