using System.Collections.Generic;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Traffic
{
    // Tram signals (#1259; docs/design/TRAFFIC.md "Tram signals"): the points at facing tram switches,
    // set for each tram's route as it comes up to them (Core's TramPoints), for their indicators.
    // The tram stage and its detection are in TrafficSim.Signals.cs and TrafficSim.TransitPriority.cs.
    public sealed partial class TrafficSim
    {
        readonly TramPoints m_TramPoints = new TramPoints();

        /// <summary>Per tram lane ending at facing points (two or more tram turns out of it): its turns, and which way each goes.</summary>
        Dictionary<int, (int[] turns, PointsLie[] lies)> m_FacingPoints;

        /// <summary>The tram points and what their indicators show; keyed by the tram lane whose end they stand at.</summary>
        public TramPoints TramPoints => m_TramPoints;

        /// <summary>
        /// Tram lanes ending at facing points, with their turns and the way each goes, worked out once
        /// for this network (the indicators stand at these lanes' ends).
        /// </summary>
        public IReadOnlyDictionary<int, (int[] turns, PointsLie[] lies)> FacingTramPoints => m_FacingPoints ??= FindFacingPoints();

        Dictionary<int, (int[] turns, PointsLie[] lies)> FindFacingPoints()
        {
            var found = new Dictionary<int, (int[] turns, PointsLie[] lies)>();
            var turns = new List<int>();
            var headings = new List<(double x, double z)>();
            foreach (Lane lane in m_Network.Lanes)
            {
                if (lane.Kind != LaneKind.Tram || lane.TurnsAtEnd.Count < 2)
                {
                    continue;
                }

                turns.Clear();
                headings.Clear();
                foreach (int t in lane.TurnsAtEnd)
                {
                    Turn turn = m_Network.Turns[t];
                    if (turn.IsWalking || m_Network.Lanes[turn.ToLane].Kind != LaneKind.Tram) continue;
                    turns.Add(t);
                    float2 h = math.normalizesafe(turn.Path.EndHeading, new float2(0f, 1f));
                    headings.Add((h.x, h.y));
                }

                if (turns.Count < 2)
                {
                    continue;
                }

                float2 into = math.normalizesafe(lane.Path.EndHeading, new float2(0f, 1f));
                found[lane.Id] = (turns.ToArray(), TramPoints.LiesOf(into.x, into.y, headings));
            }

            return found;
        }

        /// <summary>
        /// Every tram coming up to facing points (within <see cref="TramSignals.DetectorMetres"/>) or on
        /// them asks them for its route, in id order. The indicator only: no tram is held for its points.
        /// </summary>
        void SetTramPoints()
        {
            IReadOnlyDictionary<int, (int[] turns, PointsLie[] lies)> facing = FacingTramPoints;
            if (facing.Count == 0)
            {
                return;
            }

            foreach (int id in m_Active)
            {
                TrafficAgent agent = m_Agents[id];
                if (agent.Mode != TravelMode.Tram || !agent.Spawned || agent.Finished)
                {
                    continue;
                }

                int trav = agent.CurrentStep.Traversable;
                int turn;
                if (IsTurn(trav))
                {
                    turn = m_Network.TurnOf(trav); // on the points: keeps them
                }
                else
                {
                    if (!facing.ContainsKey(trav) || LengthOf(trav) - CurrentDistance(agent) > TramSignals.DetectorMetres)
                    {
                        continue;
                    }

                    turn = agent.RequestedTurn >= 0 ? agent.RequestedTurn : NextTurn(agent, trav);
                }

                if (turn < 0)
                {
                    continue;
                }

                int from = m_Network.Turns[turn].FromLane;
                if (!facing.TryGetValue(from, out var points))
                {
                    continue;
                }

                int branch = System.Array.IndexOf(points.turns, turn);
                if (branch >= 0)
                {
                    m_TramPoints.Request(from, turn, points.lies[branch], id, Tick);
                }
            }
        }
    }
}
