using OpenSquare.Core.Traffic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// The car-following step in Burst (#565; docs/PERFORMANCE.md, "Traffic step"), behind a
    /// switch that is off by default. Each tick the ticked vehicles' inputs to the Intelligent
    /// Driver Model (speed, gap and the leader's speed, the profile's constants) are gathered into
    /// a native array; a Burst job works out every acceleration from them with the very formula
    /// the managed step uses (<see cref="IdmMath.Accel"/>, which rounds every operation to a float
    /// and leaves powers and square roots to the managed gather), compiled with
    /// <see cref="FloatMode.Deterministic"/>; the rest of the step stays managed. Saves, replays
    /// and multiplayer peers must all run the same way, so the switch is a build-wide default
    /// (<see cref="BurstMovementByDefault"/>), turned on only once <c>TrafficBurstTests</c> has
    /// shown, on the machines that matter, that both ways agree.
    /// </summary>
    public sealed partial class TrafficSim
    {
        /// <summary>
        /// Whether new traffic works out car following in Burst. Off: the managed step, the reference.
        /// The same for every machine of a game (a build setting, not a player's), so not saved.
        /// </summary>
        public static bool BurstMovementByDefault = false;

        /// <summary>Whether this traffic works out car following in Burst (<see cref="BurstMovementByDefault"/>; tests set it to compare).</summary>
        public bool BurstMovement { get; set; } = BurstMovementByDefault;

        /// <summary>
        /// For tests: with <see cref="BurstMovement"/> on, also work every acceleration out managed
        /// and keep the first that differs in <see cref="BurstMismatch"/>. Changes nothing in the step.
        /// </summary>
        public bool CompareBurstWithManaged { get; set; }

        /// <summary>The first acceleration the Burst job gave differently from the managed formula (tick, agent, inputs as bits), or null.</summary>
        public string BurstMismatch { get; private set; }

        /// <summary>The car-following inputs of one ticked vehicle (managed: the powers and roots the shared formula leaves out).</summary>
        IdmInput IdmInputOf(TrafficAgent agent)
        {
            AgentProfile p = agent.Profile;
            int trav = agent.CurrentStep.Traversable;
            float v = agent.Speed;
            float v0 = FreeSpeed(agent, trav);
            (float gap, float leaderSpeed, bool vehicle) = GapAhead(agent);
            var input = new IdmInput
            {
                Accel = p.Accel,
                Decel = p.Decel,
                MinGap = p.MinGap,
                Headway = p.Headway,
                HeadwayFactor = HeadwayOf(agent.Mode, trav),
                V = v,
                LeaderSpeed = leaderSpeed,
                Gap = gap,
                Free = (float)(1f - math.pow((float)(v / v0), 4f)), // math.pow is not the same in Burst: worked out here
                Braking = IdmMath.Braking(p.Accel, p.Decel), // a square root: worked out here too
                Desired = float.NaN,
            };

            if (!float.IsPositiveInfinity(gap) && vehicle && p.MovingBlockMargin > 0f)
            {
                // A metro train on moving blocks (#205): its desired gap comes from its braking, worked out here.
                input.Desired = Core.Rail.MovingBlock.DesiredGap(v, leaderSpeed, p.Accel, p.Decel, p.MovingBlockMargin);
            }

            return input;
        }

        /// <summary>
        /// <see cref="MoveTicked"/>'s first half in Burst: every ticked agent's acceleration, from
        /// everyone's positions at the start of the tick, into <c>m_Accel</c>.
        /// </summary>
        void AccelerationsInBurst(int count)
        {
            var inputs = new NativeArray<IdmInput>(count, Allocator.TempJob);
            var accels = new NativeArray<float>(count, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var vehicle = new NativeArray<bool>(count, Allocator.TempJob);
            try
            {
                for (int i = 0; i < count; i++)
                {
                    TrafficAgent agent = m_Agents[m_Active[i]];
                    if (agent.Ticked && !agent.Finished && agent.IsVehicle)
                    {
                        inputs[i] = IdmInputOf(agent);
                        vehicle[i] = true;
                    }
                }

                IdmAccelerationsInBurst(inputs, accels);

                for (int i = 0; i < count; i++)
                {
                    TrafficAgent agent = m_Agents[m_Active[i]];
                    if (agent.Ticked && !agent.Finished)
                    {
                        if (vehicle[i] && CompareBurstWithManaged && BurstMismatch == null)
                        {
                            NoteMismatch(agent, inputs[i], accels[i]);
                        }

                        m_Accel[i] = vehicle[i] ? math.min(accels[i], LetInAccel(agent)) : 0f; // LetInAccel: TrafficSim.LaneChanges.cs
                    }
                }
            }
            finally
            {
                inputs.Dispose();
                accels.Dispose();
                vehicle.Dispose();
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
