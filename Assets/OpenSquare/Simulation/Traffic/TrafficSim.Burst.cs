using OpenSquare.Core.Traffic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// The car-following step in Burst (#565; docs/PERFORMANCE.md, "Traffic step"), behind a
    /// switch that is off by default. Since round 5 the switch runs the car table and its job
    /// (TrafficSim.Cars.cs); what follows is round 4's way, kept behind <see cref="GatherForBurst"/>
    /// to compare against. Each tick the ticked vehicles' inputs to the Intelligent
    /// Driver Model (speed, gap and the leader's speed, the profile's constants) are gathered into
    /// a native array; a Burst job works out every acceleration from them with the very formula
    /// the managed step uses (<see cref="IdmMath.Accel"/>, which rounds every operation to a float
    /// and leaves powers and square roots to the managed gather), compiled with
    /// <see cref="FloatMode.Deterministic"/>; the rest of the step stays managed (the gather is
    /// shared with the managed step: <c>IdmInputAt</c> in TrafficSim.Flat.cs). Saves, replays
    /// and multiplayer peers must all run the same way, so the switch is a build-wide default
    /// (<see cref="BurstMovementByDefault"/>), turned on only once <c>TrafficBurstTests</c> has
    /// shown, on the machines that matter, that both ways agree.
    /// </summary>
    public sealed partial class TrafficSim
    {
        /// <summary>
        /// Whether new traffic works out car following in Burst (on since round 5 passed on pegasus, #565). Off: the managed step, the reference.
        /// The same for every machine of a game (a build setting, not a player's), so not saved.
        /// </summary>
        public static bool BurstMovementByDefault = true;

        bool m_BurstMovement = BurstMovementByDefault;
        bool m_GatherForBurst;

        /// <summary>
        /// Whether this traffic works out car following in Burst (<see cref="BurstMovementByDefault"/>; tests set it to compare):
        /// from the car table (round 5, TrafficSim.Cars.cs), or by round 4's gather with <see cref="GatherForBurst"/>.
        /// </summary>
        public bool BurstMovement
        {
            get => m_BurstMovement;
            set
            {
                m_BurstMovement = value;
                KeepCarTable();
            }
        }

        /// <summary>
        /// For the benchmarks and tests: with <see cref="BurstMovement"/> on, gather every vehicle's inputs each
        /// tick as round 4 did (<see cref="AccelerationsInBurst"/>) instead of keeping the car table.
        /// </summary>
        public bool GatherForBurst
        {
            get => m_GatherForBurst;
            set
            {
                m_GatherForBurst = value;
                KeepCarTable();
            }
        }

        /// <summary>Keeps the car table (TrafficSim.Cars.cs) while car following is in Burst from it, and only then.</summary>
        void KeepCarTable()
        {
            bool keep = m_BurstMovement && !m_GatherForBurst;
            if (keep && m_Cars == null && m_Queues != null)
            {
                BuildCars();
            }
            else if (!keep && m_Cars != null)
            {
                DropCars();
            }
        }

        /// <summary>
        /// For tests: with <see cref="BurstMovement"/> on, also work every acceleration out managed
        /// and keep the first that differs in <see cref="BurstMismatch"/>. Changes nothing in the step.
        /// </summary>
        public bool CompareBurstWithManaged { get; set; }

        /// <summary>The first acceleration the Burst job gave differently from the managed formula (tick, agent, inputs as bits), or null.</summary>
        public string BurstMismatch { get; private set; }

        /// <summary>
        /// <see cref="MoveTicked"/>'s first half in Burst as round 4 did it (<see cref="GatherForBurst"/>): every
        /// ticked agent's acceleration, from everyone's positions at the start of the tick, into <c>m_Accel</c>.
        /// </summary>
        void AccelerationsInBurst(int count)
        {
            // Every place a vehicle is ticked gets its inputs; the others' are left as they are, and their
            // results are not read (m_FreeTrav says which: TrafficSim.Flat.cs). So neither array is cleared first.
            var inputs = new NativeArray<IdmInput>(count, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var accels = new NativeArray<float>(count, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            try
            {
                for (int i = 0; i < count; i++)
                {
                    m_FreeTrav[i] = -1; // not a ticked vehicle (yet): no inputs, no free speed kept
                    TrafficAgent agent = m_Agents[m_Active[i]];
                    if (agent.Ticked && !agent.Finished && agent.IsVehicle)
                    {
                        inputs[i] = IdmInputAt(agent, i); // the managed gather, which sets m_FreeTrav[i]: TrafficSim.Flat.cs
                    }
                }

                EndPart(TrafficStepPart.CarFollowingGather); // timing, for the benchmarks: TrafficSim.Parts.cs
                IdmAccelerationsInBurst(inputs, accels);
                EndPart(TrafficStepPart.CarFollowingJob);

                for (int i = 0; i < count; i++)
                {
                    TrafficAgent agent = m_Agents[m_Active[i]];
                    if (agent.Ticked && !agent.Finished)
                    {
                        bool vehicle = m_FreeTrav[i] >= 0;
                        if (vehicle && CompareBurstWithManaged && BurstMismatch == null)
                        {
                            NoteMismatch(agent, inputs[i], accels[i]);
                        }

                        m_Accel[i] = vehicle ? math.min(accels[i], LetInAccel(agent)) : 0f; // LetInAccel: TrafficSim.LaneChanges.cs
                    }
                }
            }
            finally
            {
                inputs.Dispose();
                accels.Dispose();
            }
        }

        void NoteMismatch(TrafficAgent agent, IdmInput x, float burst)
        {
            float managed = IdmMath.Accel(x);
            if (Bits(managed) == Bits(burst))
            {
                return;
            }

            BurstMismatch = $"tick {Tick}, agent {agent.Id}: managed {managed:R} ({Bits(managed)}), Burst {burst:R} ({Bits(burst)}); inputs as bits: "
                + $"Accel {Bits(x.Accel)}, Decel {Bits(x.Decel)}, MinGap {Bits(x.MinGap)}, Headway {Bits(x.Headway)}, HeadwayFactor {Bits(x.HeadwayFactor)}, "
                + $"V {Bits(x.V)}, LeaderSpeed {Bits(x.LeaderSpeed)}, Gap {Bits(x.Gap)}, Free {Bits(x.Free)}, Braking {Bits(x.Braking)}, Desired {Bits(x.Desired)}";
        }

        static int Bits(float f) => System.BitConverter.SingleToInt32Bits(f);

        /// <summary>
        /// <see cref="IdmMath.Accel"/> of every input, in the Burst job (when the Burst compiler is
        /// off, the same job as managed code). Public for the equivalence tests.
        /// </summary>
        public static void IdmAccelerationsInBurst(NativeArray<IdmInput> inputs, NativeArray<float> accels)
        {
            new IdmJob { Inputs = inputs, Accel = accels }.Schedule(inputs.Length, 64).Complete();
        }

        // Deterministic: no fused multiply-add and no reassociation. The precision only matters
        // for library functions (sin, pow...), and the job calls none.
        [BurstCompile(FloatMode = FloatMode.Deterministic, FloatPrecision = FloatPrecision.Standard, CompileSynchronously = true)]
        struct IdmJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<IdmInput> Inputs;
            [WriteOnly] public NativeArray<float> Accel;

            public void Execute(int index) => Accel[index] = IdmMath.Accel(Inputs[index]);
        }
    }
}
