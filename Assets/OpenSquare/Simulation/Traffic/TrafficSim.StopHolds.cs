using System.Collections.Generic;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// Traffic waiting behind a tram at its stop (#1262), and behind a bus at a cape (#1611): at a kerbside stop people
    /// cross the lanes between the pavement and the track, and a boarding cape takes the lanes beside the
    /// track, so while a tram stands there with its doors open road vehicles in those lanes stop
    /// short of it, at the place held on their lane, and go on when it is let go. Set by
    /// <c>BusService</c> every tick from the vehicles standing at such stops, for the next traffic
    /// step; saved and kept over road edits (#1289, TrafficSim.HoldState.cs).
    /// <para>The hold is a stopped obstacle in car following (<see cref="GapAhead"/>), as a stop
    /// line is; it binds vehicles moved every tick (detailed lanes). A vehicle on a held lane, or
    /// heading into one within two steps, is left to the managed step (the Burst job's table knows
    /// nothing of holds), on every machine alike.</para>
    /// <para>A vehicle moved by events, away from every player's views, waits too (#1287): on a held lane
    /// its free run ends at the held place (<see cref="RunTarget"/>), where it queues, and when the lane is
    /// let go or held elsewhere every run on it starts again from where it is, so it loses the same
    /// wait as it would in view. All of it follows from the runs and the holds, both saved.</para>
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
            distance = System.Math.Max(0f, distance);
            if (m_StopHolds.TryGetValue(lane, out float was) && was == distance) return;
            ChangeStopHold(lane, distance);
        }

        /// <summary>Lets a lane's traffic go on.</summary>
        public void ReleaseStopHold(int lane)
        {
            if (m_StopHolds.ContainsKey(lane)) ChangeStopHold(lane, null);
        }

        readonly List<(TrafficAgent agent, float distance, bool held)> m_HoldRuns = new();

        /// <summary>
        /// Holds a lane at <paramref name="distance"/>, or lets it go (null). The vehicles on it moved by
        /// events run on from where they are now: those coming up to the place to it, those waiting there
        /// away from it, and those past it or queued at the junction as they were.
        /// </summary>
        void ChangeStopHold(int lane, float? distance)
        {
            // Where everyone is, before the change: front first, as CurrentDistance works it out.
            m_HoldRuns.Clear();
            float limit = float.PositiveInfinity;
            foreach (int id in m_Queues[lane])
            {
                TrafficAgent q = m_Agents[id];
                float d = q.Ticked ? q.Distance : math.max(q.EnterDistance, math.min(FreeDistance(q), limit));
                limit = d - q.Profile.Footprint;
                if (!q.Ticked) m_HoldRuns.Add((q, d, IsRunHeld(q, out _)));
            }

            if (distance.HasValue) m_StopHolds[lane] = distance.Value;
            else m_StopHolds.Remove(lane);
            foreach ((TrafficAgent agent, float at, bool was) in m_HoldRuns)
            {
                agent.EnterDistance = at;
                if (agent.Queued && !was)
                {
                    continue; // in the queue at the junction, or standing at the kerb: it stays there
                }

                StartFreeRun(agent, at);
            }
        }

        /// <summary>
        /// Whether a road vehicle moved by events runs up to, or waits at, the place held on its lane: not
        /// one past it already, nor one whose trip ends before it (<see cref="EndsBehind"/>) or that asks for its turn.
        /// </summary>
        bool IsRunHeld(TrafficAgent agent, out float place)
        {
            place = 0f;
            if (m_StopHolds.Count == 0 || !agent.Spawned || agent.Finished || agent.Ticked || agent.Standing || agent.RequestedTurn >= 0 ||
                agent.Mode != TravelMode.Car && agent.Mode != TravelMode.Bus && agent.Mode != TravelMode.Bike)
            {
                return false;
            }

            int trav = agent.CurrentStep.Traversable;
            if (IsTurn(trav) || !m_StopHolds.TryGetValue(trav, out float held)) return false;
            place = PlaceHeld(trav, held, agent.EnterDistance);
            return place < float.PositiveInfinity && Target(agent) > place && !EndsBehind(agent, place);
        }

        /// <summary>How far ahead of the place held the tail is that it is held for, metres (<c>BusService.KerbsideHoldBack</c>).</summary>
        public const float StopHoldRoom = 2f;

        /// <summary>
        /// Whether a vehicle's trip ends on its lane before, or at, the tail the lane is held for: it drives on to there, as a
        /// bus or tram that draws up in the next berth at a cape (#1611).
        /// </summary>
        static bool EndsBehind(TrafficAgent agent, float place) => agent.OnLastStep && agent.Route.EndOffset < place + StopHoldRoom;

        /// <summary>
        /// Moves the end of a trip along the lane it ends on (#1611), once the vehicle is on that lane: where a bus or tram
        /// stands at a stop depends on who stands there already. One moved by events runs on from where it is. False when
        /// it is not on it.
        /// </summary>
        public bool EndTripAt(int id, float distance)
        {
            if (id < 0 || id >= m_Agents.Count) return false;
            TrafficAgent agent = m_Agents[id];
            if (!agent.Spawned || agent.Finished || agent.Standing || !agent.OnLastStep || !agent.CurrentStep.Forward || IsTurn(agent.CurrentStep.Traversable)) return false;
            distance = math.clamp(distance, 0f, LengthOf(agent.CurrentStep.Traversable));
            float at = CurrentDistance(agent);
            agent.Route.EndOffset = distance;
            agent.EndDistance = distance;
            if (!agent.Ticked)
            {
                agent.EnterDistance = at;
                StartFreeRun(agent, at);
            }

            return true;
        }

        /// <summary>Beside the tail of a tram at a cape, no further back than this from the start of the shared stretch, metres.</summary>
        const float HoldToStretch = 60f;

        /// <summary>
        /// Where a vehicle <paramref name="distance"/> metres along a held lane stops: at the place held, or one past
        /// it but short of the stretch where its lane runs onto the track (#1286) at the start of that, as the tram
        /// stands on it. Infinity for one past both.
        /// </summary>
        float PlaceHeld(int lane, float held, float distance)
        {
            if (distance < held + StopHoldGrace) return held;
            if (!IsShared(lane)) return float.PositiveInfinity;
            foreach ((Core.Traffic.SharedStretch s, int place) in m_Shared[lane])
            {
                float from = s.From[place];
                if (distance <= from && from < held + HoldToStretch) return from;
            }

            return float.PositiveInfinity;
        }

        /// <summary>
        /// Whether a bus appearing with its front <paramref name="d"/> metres along a lane is one going on from its stop at a
        /// cape (#1611): it stood on the shared stretch, in the lane of the traffic held behind it.
        /// </summary>
        bool SetsOffFromCape(TrafficAgent agent, int lane, float d)
        {
            if (agent.Mode != TravelMode.Bus || !IsShared(lane) || !m_StopHolds.TryGetValue(lane, out float held) || d <= held + StopHoldGrace) return false;
            foreach ((Core.Traffic.SharedStretch s, int place) in m_Shared[lane])
            {
                float x = OnStretch(s, place, d);
                if (x >= 0f && x - agent.Profile.Length < StretchLength(s)) return true;
            }

            return false;
        }

        /// <summary>Where a free run ends: the place held on the lane, or the end of the step or trip (<see cref="Target"/>).</summary>
        float RunTarget(TrafficAgent agent) => IsRunHeld(agent, out float place) ? math.max(place, agent.EnterDistance) : Target(agent);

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
                float place = PlaceHeld(trav, here, agent.Distance);
                return EndsBehind(agent, place) ? float.PositiveInfinity : IdmMath.Plus(IdmMath.Minus(place, agent.Distance), agent.Profile.MinGap);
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
