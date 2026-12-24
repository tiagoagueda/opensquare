using System;
using OpenSquare.Core.Traffic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>The bits of <see cref="CarState.Flags"/>.</summary>
    public static class CarFlags
    {
        /// <summary>The place in the table holds a car.</summary>
        public const int Used = 1;

        /// <summary><see cref="TrafficAgent.Ticked"/>.</summary>
        public const int Ticked = 2;

        /// <summary><see cref="TrafficAgent.Spawned"/>.</summary>
        public const int Spawned = 4;

        /// <summary><see cref="TrafficAgent.Finished"/>.</summary>
        public const int Finished = 8;

        /// <summary><see cref="TrafficAgent.Granted"/>.</summary>
        public const int Granted = 16;

        /// <summary><see cref="TrafficAgent.Queued"/> (event mode: waiting at the end of its free run).</summary>
        public const int Queued = 32;

        /// <summary>A car, bus or bike: the weather's and the lane's time gaps apply (TrafficSim.HeadwayOf).</summary>
        public const int Road = 64;

        /// <summary>A metro train on moving blocks (#205), whose desired gap the managed step works out.</summary>
        public const int MovingBlock = 128;

        /// <summary>This tick: the job works out its acceleration (set by the managed pass before the job).</summary>
        public const int Todo = 256;
    }

    /// <summary>
    /// One vehicle in a queue, as the car-following job reads it (#565, round 5). Blittable: the table of
    /// them is copied into a native array in one block each tick.
    /// </summary>
    public struct CarState
    {
        /// <summary><see cref="TrafficAgent.Distance"/> and <see cref="TrafficAgent.Speed"/>, kept as they are written.</summary>
        public float Distance;
        public float Speed;

        /// <summary>Its profile's length, least gap, acceleration and time gap, and its braking term (<see cref="IdmMath.Braking"/>).</summary>
        public float Length;
        public float MinGap;
        public float Accel;
        public float Headway;
        public float Braking;

        /// <summary>This tick: 1 - (v / v0)^4, worked out by the managed pass (a power: not in Burst).</summary>
        public float Free;

        /// <summary>The traversable of its current step, and of the next two (-1: none), and how many steps its route has left after this one.</summary>
        public int Trav;
        public int Next1;
        public int Next2;
        public int StepsLeft;

        /// <summary>The traversable of its step before this one (-1: none), for junction admission's tails on turns (TrafficSim.AdmissionBurst.cs).</summary>
        public int Prev;

        /// <summary>The place in the table of the vehicle ahead in its queue (-1: it is the front), and the traversable of the queue it is in (-1: none).</summary>
        public int Ahead;
        public int QueueTrav;

        /// <summary><see cref="CarFlags"/>.</summary>
        public int Flags;
    }

    /// <summary>
    /// Every vehicle in a queue, by place in the table, as the car-following job reads them (#565, round 5;
    /// docs/PERFORMANCE.md, "Traffic step"). Kept as the game goes: an agent's setters write what changes
    /// (<see cref="TrafficAgent"/>), and the queues link each car to the one ahead and each traversable to
    /// its last car (TrafficSim.Queues.cs). So nothing is gathered each tick: the table is copied into a
    /// native array in one block. Nothing in it is saved, and the order of places changes no result.
    /// </summary>
    public sealed class CarTable
    {
        /// <summary>Every place's car (only places below <see cref="High"/> are used).</summary>
        public CarState[] States = new CarState[64];

        /// <summary>The agent at each place (null: free).</summary>
        public TrafficAgent[] Agents = new TrafficAgent[64];

        /// <summary>The free speed last worked out for each place, the traversable and the epoch it is for (-1: none kept).</summary>
        public float[] FreeSpeed = new float[64];
        public int[] FreeTrav = new int[64];
        public int[] FreeEpoch = new int[64];

        /// <summary>The job's answers by place: the acceleration, and 1 where the managed step must work it out instead.</summary>
        public float[] Accel = new float[64];
        public int[] Managed = new int[64];

        /// <summary>By traversable: the place of the last car in its queue (-1: empty).</summary>
        public readonly int[] Tails;

        /// <summary>One more than the highest place ever used: the job runs over places 0 to this.</summary>
        public int High { get; private set; }

        /// <summary>Cars in the table now.</summary>
        public int Count { get; private set; }

        int[] m_Free = new int[64];
        int m_FreeCount;

        /// <summary>Places of cars that left a queue: freed at the next <see cref="Settle"/> unless they joined another queue by then.</summary>
        int[] m_Leaving = new int[64];
        int m_LeavingCount;

        public CarTable(int traversables)
        {
            Tails = new int[traversables];
            Array.Fill(Tails, -1);
        }

        /// <summary>Puts an agent in the table, with everything the job reads of it, and returns its place.</summary>
        public int Add(TrafficAgent agent)
        {
            int car = m_FreeCount > 0 ? m_Free[--m_FreeCount] : High++;
            if (car >= States.Length)
            {
                Grow(States.Length * 2);
            }

            Count++;
            Agents[car] = agent;
            agent.Cars = this;
            agent.Car = car;
            States[car] = new CarState
            {
                Distance = agent.Distance,
                Speed = agent.Speed,
                Ahead = -1,
                QueueTrav = -1,
                Flags = CarFlags.Used
                    | (agent.Ticked ? CarFlags.Ticked : 0)
                    | (agent.Spawned ? CarFlags.Spawned : 0)
                    | (agent.Finished ? CarFlags.Finished : 0)
                    | (agent.Granted ? CarFlags.Granted : 0)
                    | (agent.Queued ? CarFlags.Queued : 0),
            };

            ProfileChanged(agent);
            RouteChanged(agent);
            return car;
        }

        /// <summary>Takes an agent out of the table (it left its queue); its place is free for the next.</summary>
        public void Remove(TrafficAgent agent)
        {
            int car = agent.Car;
            if (car < 0)
            {
                return;
            }

            agent.Car = -1;
            agent.Cars = null;
            Agents[car] = null;
            States[car] = new CarState { Ahead = -1, QueueTrav = -1, Trav = -1, Next1 = -1, Next2 = -1, Prev = -1 };
            FreeTrav[car] = -1;
            if (m_FreeCount == m_Free.Length)
            {
                Array.Resize(ref m_Free, m_Free.Length * 2);
            }

            m_Free[m_FreeCount++] = car;
            Count--;
        }

        /// <summary>
        /// A car left its queue. Most join the next queue at once (crossing onto their next step), so it keeps its
        /// place, still kept up to date by its setters, until <see cref="Settle"/> frees it if it has not.
        /// </summary>
        public void Leave(int car)
        {
            States[car].QueueTrav = -1;
            States[car].Ahead = -1;
            if (m_LeavingCount == m_Leaving.Length)
            {
                Array.Resize(ref m_Leaving, m_Leaving.Length * 2);
            }

            m_Leaving[m_LeavingCount++] = car;
        }

        /// <summary>Frees the places of cars that left a queue and joined none (before the job, and before counting).</summary>
        public void Settle()
        {
            for (int i = 0; i < m_LeavingCount; i++)
            {
                int car = m_Leaving[i];
                TrafficAgent agent = Agents[car];
                if (agent != null && agent.Car == car && States[car].QueueTrav < 0)
                {
                    Remove(agent);
                }
            }

            m_LeavingCount = 0;
        }

        /// <summary>Takes every agent out (the switch was turned off).</summary>
        public void Clear()
        {
            for (int car = 0; car < High; car++)
            {
                if (Agents[car] != null)
                {
                    Agents[car].Car = -1;
                    Agents[car].Cars = null;
                    Agents[car] = null;
                }
            }

            High = 0;
            Count = 0;
            m_FreeCount = 0;
            m_LeavingCount = 0;
            Array.Fill(Tails, -1);
        }

        public void SetFlag(int car, int flag, bool on)
        {
            if (on)
            {
                States[car].Flags |= flag;
            }
            else
            {
                States[car].Flags &= ~flag;
            }
        }

        /// <summary>Its current step and the two after it, from its route (a new route, step, or a step changed in place).</summary>
        public void RouteChanged(TrafficAgent agent)
        {
            ref CarState c = ref States[agent.Car];
            Route route = agent.Route;
            int step = agent.Step;
            int count = route?.Steps.Count ?? 0;
            if (step < 0 || step >= count)
            {
                // Between a new route and its step: the step comes next.
                c.Trav = c.Next1 = c.Next2 = c.Prev = -1;
                c.StepsLeft = 0;
                return;
            }

            c.Trav = route.Steps[step].Traversable;
            c.StepsLeft = count - 1 - step;
            c.Next1 = c.StepsLeft >= 1 ? route.Steps[step + 1].Traversable : -1;
            c.Next2 = c.StepsLeft >= 2 ? route.Steps[step + 2].Traversable : -1;
            c.Prev = step > 0 ? route.Steps[step - 1].Traversable : -1;
        }

        /// <summary>What it is: its profile's numbers, and whether time gaps and moving blocks apply.</summary>
        public void ProfileChanged(TrafficAgent agent)
        {
            int car = agent.Car;
            ref CarState c = ref States[car];
            FreeTrav[car] = -1; // its free speed is worked out again
            AgentProfile p = agent.Profile;
            if (p == null)
            {
                return;
            }

            c.Length = p.Length;
            c.MinGap = p.MinGap;
            c.Accel = p.Accel;
            c.Headway = p.Headway;
            c.Braking = IdmMath.Braking(p.Accel, p.Decel); // a square root: worked out here, managed, as the managed step does
            bool road = agent.Mode is TravelMode.Car or TravelMode.Bus or TravelMode.Bike; // as TrafficSim.HeadwayOf
            c.Flags = (c.Flags & ~(CarFlags.Road | CarFlags.MovingBlock))
                | (road ? CarFlags.Road : 0)
                | (p.MovingBlockMargin > 0f ? CarFlags.MovingBlock : 0);
        }

        void Grow(int length)
        {
            Array.Resize(ref States, length);
            Array.Resize(ref Agents, length);
            Array.Resize(ref FreeSpeed, length);
            Array.Resize(ref FreeTrav, length);
            Array.Resize(ref FreeEpoch, length);
            Array.Resize(ref Accel, length);
            Array.Resize(ref Managed, length);
        }
    }

    /// <summary>
    /// Car following in Burst over the car table (#565, round 5; docs/PERFORMANCE.md, "Traffic step").
    /// The vehicles in queues keep what the job reads in <see cref="CarTable"/> as the game goes, so each
    /// tick only three things happen in managed code before the job: each ticked vehicle's free speed (kept
    /// from tick to tick while nothing it depends on changes) and its power (1 - (v / v0)^4, which Burst's
    /// <c>pow</c> would give differently), and copying the table into a native array. The job then finds the
    /// gap ahead (the queues and the next two steps, as <see cref="GapAhead"/> does) and works out every
    /// acceleration with <see cref="IdmMath.Accel"/>, in the same order of operations, each rounded to a
    /// float. What the job cannot work out exactly it leaves to the managed step: a vehicle ahead moved by
    /// events (its place walks its queue), and metro trains on moving blocks.
    /// </summary>
    public sealed partial class TrafficSim
    {
        /// <summary>Every vehicle in a queue, while car following is in Burst (null otherwise).</summary>
        CarTable m_Cars;

        /// <summary>
        /// The epoch free speeds kept in the car table are for: it moves on whenever something a free
        /// speed depends on changes for the whole network (water, snow, wear, the weather).
        /// </summary>
        int m_CarEpoch;
        uint m_CarWater, m_CarSnow, m_CarWear;
        float m_CarWeather = float.NaN;

        /// <summary>
        /// For tests: run the round-5 job's code as plain C# rather than scheduling it, so the car table and
        /// the gap search can be checked against the managed step without the Burst compiler. The floats
        /// prove nothing about Burst then; the <c>[Explicit]</c> tests on pegasus do.
        /// </summary>
        public bool RunCarJobAsManaged { get; set; }

        /// <summary>Accelerations the job gave and the managed step used, since this traffic was made (tests and benchmarks).</summary>
        public long CarsFromJob { get; private set; }

        /// <summary>Accelerations the job left to the managed step (a vehicle ahead moved by events, moving blocks).</summary>
        public long CarsLeftManaged { get; private set; }

        /// <summary>Vehicles in the car table now (0 with the switch off).</summary>
        public int CarTableCount
        {
            get
            {
                m_Cars?.Settle();
                return m_Cars?.Count ?? 0;
            }
        }

        /// <summary>Makes the car table from the queues as they are (the switch turned on, or a game loaded).</summary>
        void BuildCars()
        {
            m_Cars?.Clear();
            m_Cars ??= new CarTable(m_Queues.Length);
            for (int trav = 0; trav < m_Queues.Length; trav++)
            {
                if (m_Queues[trav].Count > 0)
                {
                    CarsLinked(trav, 0, m_Queues[trav].Count);
                }
            }
        }

        /// <summary>The switch was turned off: nobody is in the table any more.</summary>
        void DropCars()
        {
            m_Cars?.Clear();
            m_Cars = null;
        }

        /// <summary>
        /// Links the places <paramref name="from"/> to <paramref name="from"/> + <paramref name="count"/> - 1 of a
        /// queue to the car ahead of each (putting any not in the table yet into it), and the queue's last car.
        /// </summary>
        void CarsLinked(int trav, int from, int count = 2)
        {
            CarTable cars = m_Cars;
            var queue = m_Queues[trav];
            int end = math.min(queue.Count, from + count);
            for (int i = math.max(0, from); i < end; i++)
            {
                TrafficAgent agent = m_Agents[queue[i]];
                int car = agent.Car >= 0 ? agent.Car : cars.Add(agent);
                ref CarState c = ref cars.States[car];
                c.QueueTrav = trav;
                c.Ahead = i > 0 ? m_Agents[queue[i - 1]].Car : -1;
            }

            cars.Tails[trav] = queue.Count > 0 ? m_Agents[queue[queue.Count - 1]].Car : -1;
        }

        /// <summary>A vehicle was put into a queue at <paramref name="index"/> (TrafficSim.Queues.cs): it and the one behind it are linked.</summary>
        void CarInserted(int trav, int index) => CarsLinked(trav, index);

        /// <summary>The vehicle at <paramref name="index"/> is about to leave a queue (its place in the table is freed later, if it joins none).</summary>
        void CarRemoving(int trav, int index)
        {
            int car = m_Agents[m_Queues[trav][index]].Car;
            if (car >= 0)
            {
                m_Cars.Leave(car);
            }
        }

        /// <summary>A vehicle left a queue at <paramref name="index"/>: the one now there is linked to the one ahead.</summary>
        void CarRemoved(int trav, int index) => CarsLinked(trav, index, 1);

        /// <summary>
        /// A vehicle took the place of <paramref name="replaced"/> at <paramref name="index"/> of a queue (two
        /// vehicles swapping lanes, TrafficSim.LaneChanges.cs). The one replaced has left this queue, unless it
        /// already took another place in it; it keeps its place in the table while it takes its new one.
        /// </summary>
        void CarReplaced(int trav, int index, TrafficAgent replaced)
        {
            if (replaced.Car >= 0 && m_Cars.States[replaced.Car].QueueTrav == trav && !m_Queues[trav].Contains(replaced.Id))
            {
                m_Cars.Leave(replaced.Car);
            }

            CarsLinked(trav, index);
        }

        /// <summary>One of the agent's route steps was changed in place (a lane change): the table reads its route again.</summary>
        void RouteStepChanged(TrafficAgent agent)
        {
            if (agent.Car >= 0)
            {
                agent.Cars.RouteChanged(agent);
            }
        }

        /// <summary>
        /// <see cref="MoveTicked"/>'s first half with the car table: every ticked vehicle's acceleration,
        /// from everyone's positions at the start of the tick, into <c>m_Accel</c>, with its free speed kept
        /// for the moving half.
        /// </summary>
        void CarAccelerations(int count)
        {
            CarTable cars = m_Cars;
            cars.Settle(); // cars that left their queues and joined none
            int high = cars.High;
            if (CompareBurstWithManaged && BurstMismatch == null)
            {
                string wrong = CarTableDiscrepancy();
                BurstMismatch = wrong != null ? $"tick {Tick}: the car table differs from the agents: {wrong}" : null;
            }

            FreeTermsOfCars(cars, high);
            EndPart(TrafficStepPart.CarFollowingGather); // timing, for the benchmarks: TrafficSim.Parts.cs
            if (high > 0)
            {
                CarFollowingInBurst(cars, high);
            }

            EndPart(TrafficStepPart.CarFollowingJob);
            CarState[] states = cars.States;
            for (int i = 0; i < count; i++)
            {
                m_FreeTrav[i] = -1; // no free speed kept for this place (yet)
                TrafficAgent agent = m_Agents[m_Active[i]];
                if (!agent.Ticked || agent.Finished)
                {
                    continue;
                }

                if (!agent.IsVehicle)
                {
                    m_Accel[i] = 0f;
                    continue;
                }

                int car = agent.Car;
                float accel;
                if (car >= 0 && (states[car].Flags & CarFlags.Todo) != 0 && cars.Managed[car] == 0)
                {
                    accel = cars.Accel[car];
                    m_FreeSpeed[i] = cars.FreeSpeed[car];
                    m_FreeTrav[i] = cars.FreeTrav[car];
                    CarsFromJob++;
                    if (CompareBurstWithManaged && BurstMismatch == null)
                    {
                        CompareCar(agent, car, accel);
                    }
                }
                else
                {
                    accel = VehicleAccel(agent, i); // the managed step's own (TrafficSim.cs), keeping the free speed
                    CarsLeftManaged++;
                }

                m_Accel[i] = math.min(accel, LetInAccel(agent)); // LetInAccel: TrafficSim.LaneChanges.cs
            }
        }

        /// <summary>
        /// Before the job, managed: each ticked vehicle's free speed and 1 - (v / v0)^4, as
        /// <see cref="IdmInputOf"/> works them out. A free speed is kept from tick to tick while the vehicle
        /// is on the same traversable and nothing else it depends on changed (<see cref="m_CarEpoch"/>);
        /// while an emergency vehicle is about (its speed through red depends on the signals) none is kept.
        /// </summary>
        void FreeTermsOfCars(CarTable cars, int high)
        {
            uint wear = m_Network.WearRevision;
            if (m_Network.WaterRevision != m_CarWater || m_Network.SnowRevision != m_CarSnow || wear != m_CarWear
                || BitConverter.SingleToInt32Bits(WeatherSpeedFactor) != BitConverter.SingleToInt32Bits(m_CarWeather))
            {
                m_CarEpoch++;
                m_CarWater = m_Network.WaterRevision;
                m_CarSnow = m_Network.SnowRevision;
                m_CarWear = wear;
                m_CarWeather = WeatherSpeedFactor;
            }

            bool keep = m_EmergencyNow.Count == 0;
            bool reuse = ReuseWithinTick;
            CarState[] states = cars.States;
            const int ticked = CarFlags.Used | CarFlags.Ticked;
            for (int car = 0; car < high; car++)
            {
                ref CarState c = ref states[car];
                int flags = c.Flags & ~CarFlags.Todo;
                int trav = c.Trav;
                if ((flags & (ticked | CarFlags.Finished)) != ticked || trav < 0)
                {
                    c.Flags = flags; // not this tick (the managed step takes any ticked vehicle not done here)
                    continue;
                }

                if (m_StopHolds.Count > 0 && (IsStopHeld(trav) || IsStopHeld(c.Next1) || IsStopHeld(c.Next2)))
                {
                    c.Flags = flags; // held behind a tram at its stop, or coming up to it (#1262): the managed step
                    continue;
                }

                if (m_ClearStretches != null && (HasClearStretch(trav) || HasClearStretch(c.Next1) || HasClearStretch(c.Next2)))
                {
                    c.Flags = flags; // on a lane with a stretch kept clear, or coming up to one (#1406): the managed step
                    continue;
                }

                if (m_IsShared != null && (IsShared(trav) || IsShared(c.Next1) || IsShared(c.Next2)))
                {
                    c.Flags = flags; // on lanes that share the road past a tram stop, or coming up to them (#1286): the managed step
                    continue;
                }

                if (IsBesideBusTrack(trav) || c.Ahead >= 0 && c.QueueTrav == trav && trav < m_LaneCount && m_Lines[trav] != m_Lengths[trav] &&
                    (flags & CarFlags.Granted) == 0 && (states[c.Ahead].Flags & CarFlags.Granted) != 0)
                {
                    c.Flags = flags; // behind one driving on over the line, which it may have to stop at itself, or beside a bus track (#1625, TrafficSim.StopLines.cs): the managed step
                    continue;
                }

                if (m_IsTapered != null && (IsTapered(trav) || IsTapered(c.Next1) || IsTapered(c.Next2)))
                {
                    c.Flags = flags; // in the taper beside a tram stop, or coming up to one (#1322): its free speed changes along the lane: the managed step
                    continue;
                }

                if (m_Filter.Allowed && NearRider(cars, car, trav))
                {
                    c.Flags = flags; // a motorcycle that may filter, or a vehicle behind one (#935, TrafficSim.Filtering.cs): the managed step
                    continue;
                }

                float v0;
                if (keep && cars.FreeTrav[car] == trav && cars.FreeEpoch[car] == m_CarEpoch)
                {
                    v0 = cars.FreeSpeed[car];
                }
                else
                {
                    v0 = FreeSpeed(cars.Agents[car], trav); // TrafficSim.cs
                    cars.FreeSpeed[car] = v0;
                    cars.FreeTrav[car] = trav;
                    // Kept only while no emergency vehicle is about; a train's changes as it brakes ahead (#1002, TrafficSim.TrainBraking.cs),
                    // and a tram's among its curves (#1308, TrafficSim.TramCurves.cs).
                    cars.FreeEpoch[car] = keep && cars.Agents[car].Mode != TravelMode.Train && cars.Agents[car].Mode != TravelMode.Tram ? m_CarEpoch : -1;
                }

                float v = c.Speed;
                c.Free = reuse ? IdmMath.Free(v, v0) : (float)(1f - math.pow((float)(v / v0), 4f)); // as IdmInputOf (TrafficSim.Flat.cs)
                c.Flags = flags | CarFlags.Todo;
            }
        }

        /// <summary>The car table into native arrays in one block each, the job over every place, and its answers back.</summary>
        void CarFollowingInBurst(CarTable cars, int high)
        {
            var states = new NativeArray<CarState>(high, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var lengths = new NativeArray<float>(m_Lengths, Allocator.TempJob);
            var lines = new NativeArray<float>(m_Lines, Allocator.TempJob);
            var tails = new NativeArray<int>(cars.Tails, Allocator.TempJob);
            var headways = new NativeArray<float>(m_HeadwayFactors, Allocator.TempJob);
            var accels = new NativeArray<float>(high, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var managed = new NativeArray<int>(high, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            try
            {
                NativeArray<CarState>.Copy(cars.States, states, high);
                var job = new CarFollowingJob
                {
                    Cars = states,
                    Lengths = lengths,
                    Lines = lines,
                    Tails = tails,
                    HeadwayFactors = headways,
                    LaneCount = m_LaneCount,
                    WeatherHeadway = WeatherHeadwayFactor,
                    Accel = accels,
                    Managed = managed,
                };

                if (RunCarJobAsManaged)
                {
                    for (int car = 0; car < high; car++)
                    {
                        job.Execute(car);
                    }
                }
                else
                {
                    job.Schedule(high, 64).Complete();
                }

                NativeArray<float>.Copy(accels, cars.Accel, high);
                NativeArray<int>.Copy(managed, cars.Managed, high);
            }
            finally
            {
                states.Dispose();
                lengths.Dispose();
                lines.Dispose();
                tails.Dispose();
                headways.Dispose();
                accels.Dispose();
                managed.Dispose();
            }
        }

        /// <summary>
        /// For tests: the first way the car table differs from the agents and queues it is kept from, or null.
        /// Checks every vehicle in every queue (its place, speed, flags, route ahead, profile, the car ahead),
        /// every queue's last car, and that the table holds nobody else.
        /// </summary>
        public string CarTableDiscrepancy()
        {
            CarTable cars = m_Cars;
            if (cars == null)
            {
                return null;
            }

            cars.Settle();
            int queued = 0;
            for (int trav = 0; trav < m_Queues.Length; trav++)
            {
                var queue = m_Queues[trav];
                int ahead = -1;
                for (int i = 0; i < queue.Count; i++, queued++)
                {
                    TrafficAgent a = m_Agents[queue[i]];
                    int car = a.Car;
                    if (car < 0 || cars.Agents[car] != a || a.Cars != cars)
                    {
                        return $"agent {a.Id}, place {i} in the queue of {trav}, has no place in the table ({car})";
                    }

                    CarState c = cars.States[car];
                    Route route = a.Route;
                    int left = route.Steps.Count - 1 - a.Step;
                    int flags = CarFlags.Used | (a.Ticked ? CarFlags.Ticked : 0) | (a.Spawned ? CarFlags.Spawned : 0) | (a.Finished ? CarFlags.Finished : 0)
                        | (a.Granted ? CarFlags.Granted : 0) | (a.Queued ? CarFlags.Queued : 0)
                        | (a.Mode is TravelMode.Car or TravelMode.Bus or TravelMode.Bike ? CarFlags.Road : 0) | (a.Profile.MovingBlockMargin > 0f ? CarFlags.MovingBlock : 0);
                    if (Bits(c.Distance) != Bits(a.Distance) || Bits(c.Speed) != Bits(a.Speed) || (c.Flags & ~CarFlags.Todo) != flags
                        || c.Trav != a.CurrentStep.Traversable || c.StepsLeft != left || c.Prev != (a.Step > 0 ? route.Steps[a.Step - 1].Traversable : -1)
                        || c.Next1 != (left >= 1 ? route.Steps[a.Step + 1].Traversable : -1) || c.Next2 != (left >= 2 ? route.Steps[a.Step + 2].Traversable : -1)
                        || Bits(c.Length) != Bits(a.Profile.Length) || Bits(c.MinGap) != Bits(a.Profile.MinGap) || Bits(c.Accel) != Bits(a.Profile.Accel)
                        || Bits(c.Headway) != Bits(a.Profile.Headway) || Bits(c.Braking) != Bits(IdmMath.Braking(a.Profile.Accel, a.Profile.Decel))
                        || c.QueueTrav != trav || c.Ahead != ahead)
                    {
                        return $"agent {a.Id} (place {car}): place {Bits(c.Distance)} against {Bits(a.Distance)}, speed {Bits(c.Speed)} against {Bits(a.Speed)}, "
                            + $"flags {c.Flags} against {flags}, step {c.Trav} against {a.CurrentStep.Traversable}, steps left {c.StepsLeft} against {left}, "
                            + $"next {c.Next1} {c.Next2}, queue {c.QueueTrav} against {trav}, ahead {c.Ahead} against {ahead}";
                    }

                    ahead = car;
                }

                if (cars.Tails[trav] != ahead)
                {
                    return $"the last car of {trav} is {cars.Tails[trav]} in the table, {ahead} in its queue";
                }
            }

            return cars.Count == queued ? null : $"{cars.Count} cars in the table, {queued} in queues";
        }

        /// <summary>
        /// For tests (<see cref="CompareBurstWithManaged"/>): the managed step's own acceleration for this
        /// vehicle, from the agent rather than the table, against the job's; keeps the first that differs.
        /// </summary>
        void CompareCar(TrafficAgent agent, int car, float burst)
        {
            int trav = agent.CurrentStep.Traversable;
            float v0 = FreeSpeed(agent, trav);
            IdmInput x = IdmInputOf(agent, trav, v0); // TrafficSim.Flat.cs
            float managed = IdmMath.Accel(x);
            CarState c = m_Cars.States[car];
            if (Bits(managed) == Bits(burst) && Bits(v0) == Bits(m_Cars.FreeSpeed[car]) && trav == c.Trav)
            {
                return;
            }

            BurstMismatch = $"tick {Tick}, agent {agent.Id} (car table place {car}): managed {managed:R} ({Bits(managed)}), job {burst:R} ({Bits(burst)}); "
                + $"free speed {Bits(v0)} against {Bits(m_Cars.FreeSpeed[car])}, step {trav} against {c.Trav}; managed inputs as bits: "
                + $"V {Bits(x.V)}, LeaderSpeed {Bits(x.LeaderSpeed)}, Gap {Bits(x.Gap)}, Free {Bits(x.Free)} (table {Bits(c.Free)}), HeadwayFactor {Bits(x.HeadwayFactor)}; "
                + $"table: place {Bits(c.Distance)}, speed {Bits(c.Speed)}, ahead {c.Ahead}, queue {c.QueueTrav}, next {c.Next1} {c.Next2}, steps left {c.StepsLeft}, flags {c.Flags}";
        }

        /// <summary>
        /// The gap search (<see cref="GapAhead"/>) and the formula (<see cref="IdmMath.Accel"/>) for every car
        /// to do this tick, from the car table. Every operation is the managed step's, in its order, each
        /// rounded to a float (<see cref="IdmMath.GapBehind"/>, <see cref="IdmMath.Plus"/>,
        /// <see cref="IdmMath.Minus"/>); compiled with <see cref="FloatMode.Deterministic"/>, so nothing is fused.
        /// </summary>
        [BurstCompile(FloatMode = FloatMode.Deterministic, FloatPrecision = FloatPrecision.Standard, CompileSynchronously = true)]
        struct CarFollowingJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<CarState> Cars;
            [ReadOnly] public NativeArray<float> Lengths;
            [ReadOnly] public NativeArray<float> Lines;
            [ReadOnly] public NativeArray<int> Tails;
            [ReadOnly] public NativeArray<float> HeadwayFactors;
            public int LaneCount;
            public float WeatherHeadway;
            [WriteOnly] public NativeArray<float> Accel;
            [WriteOnly] public NativeArray<int> Managed;

            public void Execute(int car)
            {
                CarState c = Cars[car];
                if ((c.Flags & CarFlags.Todo) == 0)
                {
                    Accel[car] = 0f;
                    Managed[car] = 0;
                    return;
                }

                if (!GapAhead(c, out float gap, out float leaderSpeed, out bool vehicle)
                    || (gap != float.PositiveInfinity && vehicle && (c.Flags & CarFlags.MovingBlock) != 0))
                {
                    // A vehicle ahead moved by events, or a metro train's desired gap from its braking: the managed step.
                    Accel[car] = 0f;
                    Managed[car] = 1;
                    return;
                }

                // TrafficSim.HeadwayOf: the weather's and the lane's time gaps for road vehicles, 1 for the others.
                float headwayFactor = 1f;
                if ((c.Flags & CarFlags.Road) != 0)
                {
                    float lane = c.Trav < LaneCount ? HeadwayFactors[c.Trav] : 1f;
                    headwayFactor = (float)(WeatherHeadway * lane);
                }

                var input = new IdmInput
                {
                    Accel = c.Accel,
                    MinGap = c.MinGap,
                    Headway = c.Headway,
                    HeadwayFactor = headwayFactor,
                    V = c.Speed,
                    LeaderSpeed = leaderSpeed,
                    Gap = gap,
                    Free = c.Free,
                    Braking = c.Braking,
                    Desired = float.NaN,
                };

                Accel[car] = IdmMath.Accel(input);
                Managed[car] = 0;
            }

            /// <summary>
            /// <see cref="TrafficSim.GapAhead"/> from the table: the bumper gap to the next vehicle or stop line
            /// within two steps, its speed, and whether it is a vehicle. False when a vehicle ahead is moved by
            /// events: its place walks its queue, which only the managed step does.
            /// </summary>
            bool GapAhead(in CarState c, out float gap, out float leaderSpeed, out bool vehicle)
            {
                gap = float.PositiveInfinity;
                leaderSpeed = 0f;
                vehicle = false;
                int lead = c.QueueTrav == c.Trav ? c.Ahead : -1; // its place in the queue of its step, when not the front
                if (lead >= 0)
                {
                    CarState l = Cars[lead];
                    if (!Exact(l))
                    {
                        return false;
                    }

                    gap = IdmMath.GapBehind(l.Distance, l.Length, c.Distance);
                    leaderSpeed = LeaderSpeed(l);
                    vehicle = true;
                    return true;
                }

                float ahead = IdmMath.Minus(Lengths[c.Trav], c.Distance);
                if (c.StepsLeft == 0)
                {
                    return true; // on its last step: nothing ahead
                }

                if (c.Trav < LaneCount && (c.Flags & CarFlags.Granted) == 0)
                {
                    ahead = IdmMath.Minus(LineOf(c, c.Trav), c.Distance);
                    gap = IdmMath.Plus(ahead, c.MinGap); // the stop line, as a stopped vehicle at the line less the stopping gap
                    return true;
                }

                for (int k = 1; k <= 2 && k <= c.StepsLeft; k++)
                {
                    int next = k == 1 ? c.Next1 : c.Next2;
                    int last = Tails[next];
                    if (last >= 0)
                    {
                        CarState l = Cars[last];
                        if (!Exact(l))
                        {
                            return false;
                        }

                        gap = IdmMath.Minus(IdmMath.Plus(ahead, l.Distance), l.Length);
                        leaderSpeed = LeaderSpeed(l);
                        vehicle = true;
                        return true;
                    }

                    bool waits = next < LaneCount && k + 1 <= c.StepsLeft;
                    ahead = IdmMath.Plus(ahead, waits ? LineOf(c, next) : Lengths[next]);
                    if (waits)
                    {
                        gap = IdmMath.Plus(ahead, c.MinGap); // the next junction's line: not asked for yet
                        return true;
                    }
                }

                return true;
            }

            /// <summary><see cref="TrafficSim.LineOf"/>: where the car waits at the end of a lane (#1625). Lanes with a stretch kept clear or shared are the managed step's.</summary>
            float LineOf(in CarState c, int lane)
            {
                float length = Lengths[lane], line = Lines[lane];
                return line == length || (c.Flags & CarFlags.Road) == 0 ? length : LineFor(line, length, c.Length, 0f);
            }

            /// <summary>Whether its place is <see cref="CarState.Distance"/> (<see cref="TrafficSim.CurrentDistance"/>: moved every tick, or not on the network).</summary>
            static bool Exact(in CarState l) => (l.Flags & CarFlags.Ticked) != 0 || (l.Flags & CarFlags.Spawned) == 0;

            /// <summary><see cref="TrafficSim.LeaderSpeed"/>.</summary>
            static float LeaderSpeed(in CarState l) => (l.Flags & CarFlags.Ticked) != 0 ? l.Speed : (l.Flags & CarFlags.Queued) != 0 ? 0f : l.Speed;
        }
    }
}
