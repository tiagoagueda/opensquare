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
        readonly List<double> m_Phases = new List<double>();

        /// <summary>Seconds a vehicle serving place <paramref name="index"/> is held beyond its dwell (at a terminus, beyond its layover); 0 when it need not wait.</summary>
        float BalancingHold(Line line, Run run, int index, ulong tick)
        {
            if (!HeadwayBalancing.Applies(line.Mode) || line.Freight || line.Runs.Count < 2 || index == line.OutsideIndex
                || index < 0 || index >= line.LegSeconds.Count)
            {
                return 0f;
            }

            m_Phases.Clear();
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
                }
            }

            double mine = HeadwayBalancing.PhaseSeconds(line.LegSeconds, index, 0f);
            return HeadwayBalancing.HoldSeconds(mine, m_Phases, HeadwayBalancing.CycleSeconds(line.LegSeconds));
        }
    }
}
