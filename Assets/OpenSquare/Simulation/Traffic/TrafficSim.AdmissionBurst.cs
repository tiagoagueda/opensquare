using System.Collections.Generic;
using OpenSquare.Core.Traffic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// Junction admission's conflict check with Burst (#565, round 6; docs/PERFORMANCE.md, "Traffic step").
    /// A waiting vehicle may not take a turn that crosses or merges with a turn in use, or with one a long
    /// vehicle's tail is still on (<see cref="TailOnTurn"/>). Admission is sequential (each vehicle let through
    /// changes what the next may do, and the rules read signals, emergencies, trams and the ring), so the rules
    /// stay managed. What moves into Burst is the part that reads the queues: at the start of admission one job
    /// works out, from the car table (TrafficSim.Cars.cs), whether a tail is on each turn, by walking every lane's
    /// queue once from its back. The conflict check then reads those answers and each turn's conflicts from flat
    /// arrays, while no queue changes; a turn whose tail the job cannot tell (a vehicle moved by events, whose place
    /// walks its queue) or a queue changed since (a vehicle moved by events let through) is asked the managed way,
    /// as before. Only with the car table, so only with car following in Burst too.
    /// </summary>
    public sealed partial class TrafficSim
    {
        /// <summary>
        /// Whether new traffic checks junction conflicts from the Burst job (round 6). Off until the identity tests
        /// (<c>TrafficBurstTests.RoundSix*</c>, <c>BurstAdmission*</c>) pass on pegasus. The same for every machine of a game, so not saved.
        /// </summary>
        public static bool BurstAdmissionByDefault = false;

        /// <summary>Whether this traffic checks junction conflicts from the Burst job (<see cref="BurstAdmissionByDefault"/>; needs <see cref="BurstMovement"/>'s car table).</summary>
        public bool BurstAdmission { get; set; } = BurstAdmissionByDefault;

        /// <summary>Conflict checks answered from the job, and those asked the managed way (a tail the job could not tell, or a queue changed since), since this traffic was made.</summary>
        public long TailsFromJob { get; private set; }

        public long TailsLeftManaged { get; private set; }

        /// <summary>For tests (<see cref="CompareBurstWithManaged"/>): tails the job found still on a turn and the managed step agreed, so the runs had long vehicles in junctions to compare.</summary>
        public long TailsOnChecked { get; private set; }

        // What the job found for a turn.
        const byte TailNone = 0;    // no vehicle on the lane after it came off it: no tail
        const byte TailClear = 1;   // the last that came off it is clear of it
        const byte TailOn = 2;      // its tail is still on it
        const byte TailUnknown = 3; // the last that came off it is moved by events: asked the managed way

        /// <summary>Each turn's conflicting turns, flat: those of turn t are <c>m_ConflictList[m_ConflictStart[t] .. m_ConflictStart[t + 1]]</c>.</summary>
        int[] m_ConflictStart, m_ConflictList;

        /// <summary>Each turn's lane after it.</summary>
        int[] m_TurnToLane;

        /// <summary>By turn, what the job found (TailNone ...), valid while <see cref="m_DrawGeneration"/> is <see cref="m_TailsGeneration"/>.</summary>
        byte[] m_TurnTails;

        long m_TailsGeneration = -1;

        /// <summary>Makes the flat copies of the network's conflicts once (a road edit makes a new traffic).</summary>
        void FlattenConflicts()
        {
            IReadOnlyList<Turn> turns = m_Network.Turns;
            m_ConflictStart = new int[turns.Count + 1];
            m_TurnToLane = new int[turns.Count];
            m_TurnTails = new byte[turns.Count];
            var list = new List<int>();
            for (int t = 0; t < turns.Count; t++)
            {
                m_ConflictStart[t] = list.Count;
                m_TurnToLane[t] = turns[t].ToLane;
                list.AddRange(turns[t].Conflicts);
            }

            m_ConflictStart[turns.Count] = list.Count;
            m_ConflictList = list.ToArray();
        }

        /// <summary>At the start of admission: every turn's tail, from the car table, in the Burst job (TurnTailsJob).</summary>
        void TurnTailsForAdmission()
        {
            m_TailsGeneration = -1;
            if (!BurstAdmission || m_Cars == null)
            {
                return;
            }

            if (m_ConflictStart == null)
            {
                FlattenConflicts();
            }

            CarTable cars = m_Cars;
            int high = cars.High;
            var states = new NativeArray<CarState>(high, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var tails = new NativeArray<int>(cars.Tails, Allocator.TempJob);
            var lengths = new NativeArray<float>(m_LaneCount, Allocator.TempJob, NativeArrayOptions.UninitializedMemory); // lanes only
            var toLane = new NativeArray<int>(m_TurnToLane, Allocator.TempJob);
            var found = new NativeArray<byte>(m_TurnTails.Length, Allocator.TempJob, NativeArrayOptions.ClearMemory);
            try
            {
                if (high > 0)
                {
                    NativeArray<CarState>.Copy(cars.States, states, high);
                }

                NativeArray<float>.Copy(m_Lengths, lengths, m_LaneCount);

                var job = new TurnTailsJob
                {
                    Cars = states,
                    Tails = tails,
                    Lengths = lengths,
                    TurnToLane = toLane,
                    LaneCount = m_LaneCount,
                    Found = found,
                };

                if (RunCarJobAsManaged)
                {
                    for (int lane = 0; lane < m_LaneCount; lane++)
                    {
                        job.Execute(lane);
                    }
                }
                else
                {
                    job.Schedule(m_LaneCount, 32).Complete();
                }

                NativeArray<byte>.Copy(found, m_TurnTails, m_TurnTails.Length);
                m_TailsGeneration = m_DrawGeneration;
                EndPart(TrafficStepPart.AdmissionJob); // timing, for the benchmarks: TrafficSim.Parts.cs
            }
            finally
            {
                states.Dispose();
                tails.Dispose();
                lengths.Dispose();
                toLane.Dispose();
                found.Dispose();
            }
        }

        /// <summary>
        /// <see cref="CanGo"/>'s conflict check: whether a turn that crosses or merges with <paramref name="turn"/> is in
        /// use, or has a long vehicle's tail still on it. From the job's tails while no queue has changed since; else, and
        /// for a tail it could not tell, the managed way (<see cref="TailOnTurnInAdmission"/>).
        /// </summary>
        bool ConflictInUse(Turn turn)
        {
            if (m_TailsGeneration != m_DrawGeneration)
            {
                if (m_TailsGeneration >= 0)
                {
                    TailsLeftManaged++;
                }

                foreach (int other in turn.Conflicts)
                {
                    if (m_TurnUsers[other] > 0 || TailOnTurnInAdmission(other)) // in use, or a long vehicle's tail still on it (kept: TrafficSim.Flat.cs)
                    {
                        return true;
                    }
                }

                return false;
            }

            if (CompareBurstWithManaged && BurstMismatch == null)
            {
                CompareTails(turn);
            }

            int from = m_ConflictStart[turn.Id], to = m_ConflictStart[turn.Id + 1];
            bool unknown = false;
            for (int k = from; k < to; k++)
            {
                int other = m_ConflictList[k];
                byte tail = m_TurnTails[other];
                if (m_TurnUsers[other] > 0 || tail == TailOn)
                {
                    TailsFromJob++;
                    return true;
                }

                unknown |= tail == TailUnknown;
            }

            if (!unknown)
            {
                TailsFromJob++;
                return false;
            }

            TailsLeftManaged++;
            for (int k = from; k < to; k++)
            {
                int other = m_ConflictList[k];
                if (m_TurnTails[other] == TailUnknown && TailOnTurnInAdmission(other))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>For tests (<see cref="CompareBurstWithManaged"/>): every tail the job told for this turn's conflicts against <see cref="TailOnTurn"/>; keeps the first that differs.</summary>
        void CompareTails(Turn turn)
        {
            foreach (int other in turn.Conflicts)
            {
                byte tail = m_TurnTails[other];
                if (tail == TailUnknown)
                {
                    continue;
                }

                bool managed = TailOnTurn(other);
                TailsOnChecked += managed && tail == TailOn ? 1 : 0;
                if (managed != (tail == TailOn))
                {
                    BurstMismatch = $"tick {Tick}: the admission job found the tail on turn {other} {(tail == TailOn ? "on" : tail == TailClear ? "clear" : "not there")}, "
                        + $"the managed step {(managed ? "on" : "not on")} (checking turn {turn.Id} at junction {turn.Intersection})";
                    return;
                }
            }
        }

        /// <summary>
        /// <see cref="TailOnTurn"/> for every turn at once, from the car table: each lane's queue is walked from its back,
        /// and the first vehicle met that came off a turn into this lane decides that turn, as <see cref="TailOnTurn"/>
        /// does. Its sums are the managed step's, each rounded to a float; compiled with
        /// <see cref="FloatMode.Deterministic"/>, so nothing is fused.
        /// </summary>
        [BurstCompile(FloatMode = FloatMode.Deterministic, FloatPrecision = FloatPrecision.Standard, CompileSynchronously = true)]
        struct TurnTailsJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<CarState> Cars;
            [ReadOnly] public NativeArray<int> Tails;
            [ReadOnly] public NativeArray<float> Lengths;
            [ReadOnly] public NativeArray<int> TurnToLane;
            public int LaneCount;

            /// <summary>By turn: written only for turns into the lane at hand, so lanes never write the same place.</summary>
            [NativeDisableParallelForRestriction] public NativeArray<byte> Found;

            public void Execute(int lane)
            {
                float laneLength = Lengths[lane];
                for (int car = Tails[lane]; car >= 0;)
                {
                    CarState c = Cars[car];
                    car = c.Ahead;
                    int turn = c.Prev - LaneCount;
                    if (turn < 0 || TurnToLane[turn] != lane || Found[turn] != TailNone)
                    {
                        continue; // its step before was a lane, or none; or a turn into another lane; or decided by one behind
                    }

                    if ((c.Flags & CarFlags.Ticked) == 0 && (c.Flags & CarFlags.Spawned) != 0)
                    {
                        Found[turn] = TailUnknown; // moved by events: its place walks its queue (TrafficSim.CurrentDistance)
                        continue;
                    }

                    // TailOnTurn: still less than its length less the tolerance along, on a lane long enough for it.
                    bool on = c.Distance < (float)(c.Length - TailTolerance) && laneLength >= (float)(c.Length + c.MinGap);
                    Found[turn] = on ? TailOn : TailClear;
                }
            }
        }
    }
}
