using System;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// The step's data, laid out to be read cheaply (#565, round 4; docs/PERFORMANCE.md, "Traffic
    /// step"). Nothing here works out a new number: each is a number the step already worked out,
    /// read from a flat array instead of through the network's objects, or kept from earlier in the
    /// same tick instead of worked out again from the same inputs. So the step gives the same floats,
    /// bit for bit, managed and with Burst car following alike.
    /// <list type="bullet">
    /// <item><b>Lengths:</b> every lane's and turn's length, copied from the network when the traffic
    /// is made (the network's geometry never changes under a traffic: a road edit makes a new one).</item>
    /// <item><b>Free speeds:</b> the free speed the car-following half of <see cref="MoveTicked"/> works
    /// out for each ticked vehicle, kept by its place in the active list for the moving half, which
    /// asked for the very same number again. Nothing between the two halves changes what it depends on
    /// (the lane's limit, water, snow and wear, the weather, emergency runs and signals), and it is used
    /// only while the vehicle is still on the traversable it was worked out for.</item>
    /// <item><b>Tails on turns:</b> in junction admission, whether a long vehicle's tail is still on a turn
    /// (<see cref="TailOnTurn"/>) is kept per turn until a queue changes, rather than walked again for every
    /// waiting vehicle whose turn crosses it.</item>
    /// </list>
    /// </summary>
    public sealed partial class TrafficSim
    {
        /// <summary>
        /// Whether the step reuses within a tick what it already worked out (free speeds, tails on turns)
        /// and skips the power for stopped vehicles and those at their free speed. On by default; tests
        /// turn it off to run the step as it was before round 4 and compare the two tick by tick. Either
        /// way gives the same floats, so it is not saved.
        /// </summary>
        public bool ReuseWithinTick { get; set; } = true;

        /// <summary>Lanes in the network: traversables from here on are turns.</summary>
        readonly int m_LaneCount;

        /// <summary>Every traversable's length (<see cref="TrafficNetwork.LengthOf"/>), by traversable.</summary>
        readonly float[] m_Lengths;

        /// <summary><see cref="TrafficNetwork.LengthOf"/>, from the flat copy.</summary>
        float LengthOf(int traversable) => m_Lengths[traversable];

        /// <summary>Every traversable's own speed limit (<see cref="TrafficNetwork.SpeedLimitOf(int)"/>), by traversable.</summary>
        readonly float[] m_SpeedLimits;

        /// <summary>Every lane's limit for heavy vehicles (<see cref="Lane.HeavySpeedLimit"/>, 0: none), and its time-gap factor (<see cref="Lane.HeadwayFactor"/>), by lane.</summary>
        readonly float[] m_HeavyLimits, m_HeadwayFactors;

        /// <summary>
        /// <see cref="TrafficNetwork.SpeedLimitOf(int, TravelMode, bool)"/> from the flat copies: the same steps,
        /// with the network asked only when there is water on the way (its depth changes as the game goes on).
        /// Limits and time gaps are fixed once a network is built (only its builder sets them).
        /// </summary>
        float SpeedLimitFor(int traversable, TravelMode mode, bool heavy)
        {
            float limit = m_Network.WaterOnTraversable(traversable) == 0 ? m_SpeedLimits[traversable] : m_Network.SpeedLimitOf(traversable, mode);
            if (heavy && traversable < m_LaneCount)
            {
                float h = m_HeavyLimits[traversable];
                if (h > 0f)
                {
                    limit = Math.Min(limit, h);
                }
            }

            return limit;
        }

        /// <summary><see cref="TrafficNetwork.HeadwayFactorOf"/> from the flat copy: a lane's own, 1 through junctions.</summary>
        float HeadwayFactorOf(int traversable) => (uint)traversable < (uint)m_LaneCount ? m_HeadwayFactors[traversable] : 1f;

        /// <summary>Copies what the step reads many times a tick out of the network's objects (from the constructor).</summary>
        static void Flatten(TrafficNetwork network, float[] lengths, float[] limits, float[] heavyLimits, float[] headways)
        {
            for (int t = 0; t < lengths.Length; t++)
            {
                lengths[t] = network.LengthOf(t);
                limits[t] = network.SpeedLimitOf(t);
            }

            for (int lane = 0; lane < heavyLimits.Length; lane++)
            {
                heavyLimits[lane] = network.Lanes[lane].HeavySpeedLimit;
                headways[lane] = network.HeadwayFactorOf(lane);
            }
        }

        /// <summary><see cref="TrafficNetwork.IsTurnTraversable"/>, without going through the network.</summary>
        bool IsTurn(int traversable) => traversable >= m_LaneCount;

        // ---------------------------------------------------------------- free speeds within a tick

        /// <summary>By place in the active list: the free speed kept this tick, and the traversable it is for (-1: none).</summary>
        float[] m_FreeSpeed = Array.Empty<float>();
        int[] m_FreeTrav = Array.Empty<int>();

        void GrowFreeSpeeds(int length)
        {
            if (m_FreeSpeed.Length < length)
            {
                m_FreeSpeed = new float[length];
                m_FreeTrav = new int[length];
            }
        }

        /// <summary>
        /// The car-following inputs of the ticked vehicle at <paramref name="place"/> in the active list, as
        /// <see cref="IdmInputOf"/> gives them, keeping its free speed for the moving half of the tick.
        /// </summary>
        IdmInput IdmInputAt(TrafficAgent agent, int place)
        {
            int trav = agent.CurrentStep.Traversable;
            float v0 = FreeSpeed(agent, trav);
            m_FreeSpeed[place] = v0;
            m_FreeTrav[place] = trav;
            return IdmInputOf(agent, trav, v0);
        }

        /// <summary>
        /// The car-following inputs of one ticked vehicle on <paramref name="trav"/> with free speed
        /// <paramref name="v0"/>: managed, the powers and roots the shared formula leaves out included.
        /// The managed step and the Burst job both take their inputs from here.
        /// </summary>
        IdmInput IdmInputOf(TrafficAgent agent, int trav, float v0)
        {
            AgentProfile p = agent.Profile;
            float v = agent.Speed;
            if (m_Filter.Allowed)
            {
                m_FilterCap = float.PositiveInfinity; // set again by the gap search, in a queue (#935)
                m_FollowsRider = false;
            }

            (float gap, float leaderSpeed, bool vehicle) = GapAhead(agent, trav); // trav is the agent's current step
            if (m_Filter.Allowed)
            {
                Filtered(agent, trav, ref gap, leaderSpeed, ref v0); // motorcycles between the queues: TrafficSim.Filtering.cs
            }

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
                Free = ReuseWithinTick ? IdmMath.Free(v, v0) : (float)(1f - math.pow((float)(v / v0), 4f)), // a power, not the same in Burst: worked out here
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

        // ---------------------------------------------------------------- tails on turns in admission

        /// <summary>
        /// Per turn: the admission pass and queue generation (<see cref="m_DrawGeneration"/>, which every
        /// change to a queue moves on) its kept <see cref="TailOnTurn"/> answer was worked out at.
        /// </summary>
        int[] m_TailPass;
        long[] m_TailGeneration;
        bool[] m_Tail;
        int m_AdmitPass;

        /// <summary>
        /// <see cref="TailOnTurn"/> for <see cref="CanGo"/>'s conflict check, kept within one admission
        /// pass while no queue changes. It reads the queue of the lane after the turn and where its vehicles
        /// are; within <see cref="AdmitAll"/> those change only when a vehicle moved by events is let
        /// through and moves on at once, which changes queues (and so the generation) as it goes.
        /// </summary>
        bool TailOnTurnInAdmission(int turn)
        {
            if (m_TailPass == null)
            {
                int turns = m_Network.Turns.Count;
                m_TailPass = new int[turns];
                m_TailGeneration = new long[turns];
                m_Tail = new bool[turns];
            }

            if (!ReuseWithinTick)
            {
                return TailOnTurn(turn);
            }

            if (m_TailPass[turn] == m_AdmitPass && m_TailGeneration[turn] == m_DrawGeneration)
            {
                return m_Tail[turn];
            }

            bool tail = TailOnTurn(turn);
            m_TailPass[turn] = m_AdmitPass;
            m_TailGeneration[turn] = m_DrawGeneration;
            m_Tail[turn] = tail;
            return tail;
        }
    }
}
