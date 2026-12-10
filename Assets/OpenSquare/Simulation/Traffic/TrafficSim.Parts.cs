using System.Diagnostics;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>The parts of one traffic step, in the order <see cref="TrafficSim.Step"/> runs them (#565, round 4).</summary>
    public enum TrafficStepPart
    {
        /// <summary>Actuated and adaptive signals, emergency pre-emption, transit priority calls and queue jumps.</summary>
        Signals,

        /// <summary>Trips setting off, and the summed flows beyond the municipality moving on.</summary>
        Spawning,

        /// <summary>Vehicles moved by events: the ends of their free runs.</summary>
        Events,

        /// <summary>Crashes and stalls in flood water.</summary>
        Incidents,

        /// <summary>
        /// With Burst car following, before the job. From the car table (round 5): each ticked vehicle's free speed and
        /// power, managed. With round 4's gather: every ticked vehicle's inputs (the gaps, free speeds and powers).
        /// </summary>
        CarFollowingGather,

        /// <summary>With Burst car following: the Burst job working out every acceleration (round 5: with the gap search; and the copies in and out).</summary>
        CarFollowingJob,

        /// <summary>
        /// The first half of moving ticked vehicles: every acceleration, from the positions at the start of the tick.
        /// Managed, all of it (gather and formula); with Burst car following, what is left after the job (letting others in,
        /// the vehicles the job left to the managed step, the scatter).
        /// </summary>
        CarFollowing,

        /// <summary>The second half: every ticked agent moves, keeping clear of the one ahead, and crosses onto its next steps.</summary>
        Moving,

        /// <summary>Lane changes.</summary>
        LaneChanges,

        /// <summary>Front vehicles asking for their next turn (with any reroute round water or jams).</summary>
        Requests,

        /// <summary>With Burst admission (round 6): the Burst job finding every turn's tail, with its copies in and out.</summary>
        AdmissionJob,

        /// <summary>Junctions letting waiting agents through (with Burst admission, after the job).</summary>
        Admission,

        /// <summary>Once a second: gridlocks broken, stuck agents taken off.</summary>
        Gridlock,

        /// <summary>Finished agents taken off the active list and forgotten, congestion measured, the rest of the step.</summary>
        Rest,
    }

    /// <summary>
    /// Timing the parts of the step, for the benchmarks and the profile in docs/PERFORMANCE.md
    /// ("Traffic step", round 4). Off unless <see cref="MeasureParts"/> is set; when off each part
    /// costs one test of a null array. Measuring changes nothing in the simulation.
    /// </summary>
    public sealed partial class TrafficSim
    {
        long[] m_PartTicks;
        long m_PartStart;

        /// <summary>Whether <see cref="Step"/> adds up the time it spends in each <see cref="TrafficStepPart"/> (tests and benchmarks).</summary>
        public bool MeasureParts
        {
            get => m_PartTicks != null;
            set => m_PartTicks = value ? m_PartTicks ?? new long[(int)TrafficStepPart.Rest + 1] : null;
        }

        /// <summary>Milliseconds spent in a part of the step since <see cref="MeasureParts"/> was set or <see cref="ResetPartTimes"/> called.</summary>
        public double PartMilliseconds(TrafficStepPart part) =>
            m_PartTicks == null ? 0.0 : m_PartTicks[(int)part] * 1000.0 / Stopwatch.Frequency;

        /// <summary>Starts the sums again from zero.</summary>
        public void ResetPartTimes()
        {
            if (m_PartTicks != null)
            {
                System.Array.Clear(m_PartTicks, 0, m_PartTicks.Length);
            }
        }

        /// <summary>At the start of the step: the clock for the first part starts.</summary>
        void StartParts()
        {
            if (m_PartTicks != null)
            {
                m_PartStart = Stopwatch.GetTimestamp();
            }
        }

        /// <summary>The part just run ends here; the next starts.</summary>
        void EndPart(TrafficStepPart part)
        {
            if (m_PartTicks == null)
            {
                return;
            }

            long now = Stopwatch.GetTimestamp();
            m_PartTicks[(int)part] += now - m_PartStart;
            m_PartStart = now;
        }
    }
}
