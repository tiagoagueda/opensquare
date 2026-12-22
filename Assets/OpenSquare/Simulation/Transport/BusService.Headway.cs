using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Transit;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Headway balancing (issue #718, <see cref="HeadwayBalancing"/>): a vehicle that has
    /// caught up with the one ahead stands a little longer at its stop. The places of the
    /// line's other vehicles come from their saved state (the place they last left and the
    /// time since), so a game loaded on another machine holds the same.
    /// </summary>
    public sealed partial class BusService
    {
        /// <summary>
        /// Whether a vehicle standing at a place is one of those waiting for its departure there (#1332): its rest
        /// is over, and nothing but the headway keeps it. Not one held at a signal, waiting for a bay, or in the
        /// yard's sidings.
        /// </summary>
        static bool WaitsForDeparture(Run run, int at, ulong tick) =>
            run.Agent < 0 && run.At == at && !run.ShortLeg && !run.WaitingForBay && !run.InSiding &&
            run.RestedTick <= tick && run.WaitingSince == NotWaiting;

        /// <summary>
        /// At a terminus, whether another vehicle of the line came before this one and waits for its departure too:
        /// that one goes first (<see cref="TerminusQueue.Before"/>). It is asked again now if it was not due to ask yet.
        /// </summary>
        bool AnotherGoesFirst(Line line, Run run, ulong tick)
        {
            int me = line.Runs.IndexOf(run);
            Run first = null;
            for (int i = 0; i < line.Runs.Count; i++)
            {
                Run other = line.Runs[i];
                if (other == run || !WaitsForDeparture(other, run.At, tick)) continue;
                if (!TerminusQueue.Before(other.ArrivedTick, i, run.ArrivedTick, me)) continue;
                if (first == null || other.ArrivedTick < first.ArrivedTick) first = other;
            }

            if (first == null) return false;
            if (first.ReadyTick > tick) first.ReadyTick = tick;
            return true;
        }

        /// <summary>
        /// The headway of a line has changed (another hour, or measured leg times): those waiting for their
        /// departure ask again now, not at the time the old headway gave. At a fast calendar a night's or a
        /// Sunday's long headway would otherwise hold them for days (#1332).
        /// </summary>
        void AskAgainAtTermini(Line line, ulong tick)
        {
            foreach (Run run in line.Runs)
            {
                if (run.ReadyTick > tick && run.At >= 0 && line.IsTerminus(run.At) && WaitsForDeparture(run, run.At, tick)) run.ReadyTick = tick;
            }
        }

        readonly List<double> m_Phases = new List<double>();

        /// <summary>For each of <see cref="m_Phases"/>, whether that vehicle stands at a terminus.</summary>
        readonly List<bool> m_PhaseAtTerminus = new List<bool>();

        /// <summary>Seconds a vehicle serving place <paramref name="index"/> is held beyond its dwell (at a terminus, beyond its layover); 0 when it need not wait.</summary>
        float BalancingHold(Line line, Run run, int index, ulong tick)
        {
            if (line.HoldingOff || !HeadwayBalancing.Applies(line.Mode) || line.Freight || line.Runs.Count < 2 || index == line.OutsideIndex
                || index < 0 || index >= line.LegSeconds.Count)
            {
                return 0f;
            }

            m_Phases.Clear();
            m_PhaseAtTerminus.Clear();
            foreach (Run other in line.Runs)
            {
                if (other == run || other.At < 0 || other.InSiding || other.FromDepot || line.IsAway(other))
                {
                    continue;
                }

                // Standing: at the place it stands at; on its way: that far along its leg.
                float onLeg = other.Agent >= 0 ? (tick - other.LegStart) / (float)SimConstants.TicksPerSecond : 0f;
                double phase = HeadwayBalancing.PhaseSeconds(line.LegSeconds, other.At, onLeg);
                if (phase >= 0)
                {
                    m_Phases.Add(phase);
                    m_PhaseAtTerminus.Add(other.Agent < 0 && line.IsTerminus(other.At));
                }
            }

            double mine = HeadwayBalancing.PhaseSeconds(line.LegSeconds, index, 0f);
            double cycle = HeadwayBalancing.CycleSeconds(line.LegSeconds);

            // The one ahead stands at its terminus until its departure: waiting at every stop on the way there gains nothing (#1332).
            int next = line.IsTerminus(index) ? -1 : HeadwayBalancing.NextAhead(mine, m_Phases, cycle);
            if (next >= 0 && m_PhaseAtTerminus[next]) return 0f;
            return HeadwayBalancing.HoldSeconds(mine, m_Phases, cycle);
        }
    }
}
