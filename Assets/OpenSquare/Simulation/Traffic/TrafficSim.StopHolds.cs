using System.Collections.Generic;
using OpenSquare.Core.Traffic;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// Traffic waiting behind a tram at its stop (#1262): at a kerbside stop people cross the
    /// lanes between the pavement and the track, and a boarding cape takes the lanes beside the
    /// track, so while a tram stands there with its doors open road vehicles in those lanes stop
    /// short of it, at the place held on their lane, and go on when it is let go. Set by
    /// <c>BusService</c> every tick from the trams standing at such stops, for the next traffic
    /// step; saved and kept over road edits (#1289, TrafficSim.HoldState.cs).
    /// <para>The hold is a stopped obstacle in car following (<see cref="GapAhead"/>), as a stop
    /// line is; it binds vehicles moved every tick (detailed lanes). A vehicle on a held lane, or
    /// heading into one within two steps, is left to the managed step (the Burst job's table knows
    /// nothing of holds), on every machine alike. Vehicles moved by events, away from every
    /// player's views, are not held: they keep their free run.</para>
    /// </summary>
    public sealed partial class TrafficSim
    {
        /// <summary>Held lanes: the place along each that road vehicles stop at, metres.</summary>
        readonly Dictionary<int, float> m_StopHolds = new();

        /// <summary>A vehicle this far past the held place when the hold starts is alongside the tram already: it still stops.</summary>
        const float StopHoldGrace = 1f;

        /// <summary>Holds road vehicles on a lane short of <paramref name="distance"/> metres along it (a tram's doors open beside it).</summary>
        public void SetStopHold(int lane, float distance)
        {
            if (lane < 0 || lane >= m_LaneCount || float.IsNaN(distance)) return;
            m_StopHolds[lane] = System.Math.Max(0f, distance);
        }

        /// <summary>Lets a lane's traffic go on.</summary>
        public void ReleaseStopHold(int lane) => m_StopHolds.Remove(lane);

        /// <summary>Whether a lane is held, and where.</summary>
        public bool TryStopHold(int lane, out float distance) => m_StopHolds.TryGetValue(lane, out distance);

        /// <summary>Lanes held now.</summary>
        public int StopHoldCount => m_StopHolds.Count;

        /// <summary>Whether a traversable is a held lane (-1 is none).</summary>
        bool IsStopHeld(int traversable) => traversable >= 0 && m_StopHolds.Count > 0 && m_StopHolds.ContainsKey(traversable);

        /// <summary>
        /// Bumper gap to the place held on the agent's lane or a lane ahead within two steps, as a
        /// stopped vehicle there less the stopping gap (as a stop line counts); infinity when none
        /// binds it. Only road vehicles wait: trams, trains and people on foot do not.
        /// </summary>
        float StopHoldGap(TrafficAgent agent, int trav)
        {
            if (agent.Mode != TravelMode.Car && agent.Mode != TravelMode.Bus && agent.Mode != TravelMode.Bike)
            {
                return float.PositiveInfinity;
            }

            if (!IsTurn(trav) && m_StopHolds.TryGetValue(trav, out float here))
            {
                return agent.Distance < here + StopHoldGrace
                    ? IdmMath.Plus(IdmMath.Minus(here, agent.Distance), agent.Profile.MinGap)
                    : float.PositiveInfinity;
            }

            float ahead = IdmMath.Minus(LengthOf(trav), agent.Distance);
            for (int step = agent.Step + 1; step < agent.Route.Steps.Count && step <= agent.Step + 2; step++)
            {
                int next = agent.Route.Steps[step].Traversable;
                if (!IsTurn(next) && m_StopHolds.TryGetValue(next, out float there))
                {
                    return IdmMath.Plus(IdmMath.Plus(ahead, there), agent.Profile.MinGap);
                }

                ahead = IdmMath.Plus(ahead, LengthOf(next));
            }

            return float.PositiveInfinity;
        }
    }
}
