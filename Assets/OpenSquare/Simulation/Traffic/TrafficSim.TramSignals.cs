using System.Collections.Generic;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Traffic
{
    // Tram signals (#1259; docs/design/TRAFFIC.md "Tram signals"): the points at facing tram switches,
    // set for each tram's route as it comes up to them (Core's TramPoints), which holds it until they lie its way (#1295).
    // The tram stage and its detection are in TrafficSim.Signals.cs and TrafficSim.TransitPriority.cs.
    public sealed partial class TrafficSim
    {
        readonly TramPoints m_TramPoints = new TramPoints();

        /// <summary>Per tram lane ending at facing points (two or more track turns out of it, onto street or railway track): its turns, and which way each goes.</summary>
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
                    LaneKind onto = m_Network.Lanes[turn.ToLane].Kind;
                    if (turn.IsWalking || (onto != LaneKind.Tram && onto != LaneKind.Rail)) continue; // onto railway track too (#1324)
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

        /// <summary>How the facing points at the end of tram lane <paramref name="lane"/> lie now, for drawing the switch (#1284): its branches are the turns of <see cref="FacingTramPoints"/>.</summary>
        public PointsState TramPointsAt(int lane) => m_TramPoints.At(lane, Tick);

        readonly Dictionary<int, PointsCall> m_OverPoints = new();

        /// <summary>
        /// Every set of facing points, each tick before junctions admit (#1295): a tram whose front is past
        /// them and whose tail is not keeps them; otherwise the first tram on their track within
        /// <see cref="TramSignals.DetectorMetres"/> asks them for its route.
        /// </summary>
        void SetTramPoints()
        {
            IReadOnlyDictionary<int, (int[] turns, PointsLie[] lies)> facing = FacingTramPoints;
            if (facing.Count == 0)
            {
                return;
            }

            m_OverPoints.Clear();
            foreach (int id in m_Active) // in id order
            {
                TrafficAgent agent = m_Agents[id];
                if (agent.Mode == TravelMode.Tram && agent.Spawned && !agent.Finished && agent.Route != null)
                {
                    FindPointsUnder(agent, facing);
                }
            }

            foreach (KeyValuePair<int, (int[] turns, PointsLie[] lies)> points in facing) // each set by itself: their order does not matter
            {
                if (!m_OverPoints.TryGetValue(points.Key, out PointsCall over))
                {
                    over = PointsCall.None;
                }

                m_TramPoints.Serve(points.Key, over, NextAtPoints(points.Key), Tick);
            }
        }

        /// <summary>The facing points a tram stands over: those its front has passed, as far back along its route as its length reaches.</summary>
        void FindPointsUnder(TrafficAgent agent, IReadOnlyDictionary<int, (int[] turns, PointsLie[] lies)> facing)
        {
            List<RouteStep> steps = agent.Route.Steps;
            float behind = CurrentDistance(agent); // from its front back to the start of step i
            for (int i = System.Math.Min(agent.Step, steps.Count - 1); i >= 0 && behind < agent.Profile.Length; i--)
            {
                int trav = steps[i].Traversable;
                if (IsTurn(trav))
                {
                    int turn = m_Network.TurnOf(trav);
                    int from = m_Network.Turns[turn].FromLane;
                    if (facing.ContainsKey(from) && !m_OverPoints.ContainsKey(from))
                    {
                        PointsCall call = CallAt(from, turn, agent.Id);
                        if (call.Any) m_OverPoints[from] = call;
                    }
                }

                if (i > 0) behind += LengthOf(steps[i - 1].Traversable);
            }
        }

        /// <summary>The first tram on a lane ending at facing points, when it is near enough to ask and goes on over them.</summary>
        PointsCall NextAtPoints(int lane)
        {
            int trav = m_Network.LaneTraversable(lane);
            foreach (int id in m_Queues[trav]) // from the front
            {
                TrafficAgent agent = m_Agents[id];
                if (agent.Mode != TravelMode.Tram || agent.Finished) continue; // a car on the tram's lane
                if (LengthOf(trav) - CurrentDistance(agent) > TramSignals.DetectorMetres) return PointsCall.None;
                int turn = agent.RequestedTurn >= 0 ? agent.RequestedTurn : NextTurn(agent, trav);
                return turn >= 0 ? CallAt(lane, turn, id) : PointsCall.None;
            }

            return PointsCall.None;
        }

        PointsCall CallAt(int lane, int turn, int tram)
        {
            (int[] turns, PointsLie[] lies) = FacingTramPoints[lane];
            int branch = System.Array.IndexOf(turns, turn);
            return branch >= 0 ? new PointsCall(tram, turn, lies[branch]) : PointsCall.None;
        }

        /// <summary>Whether a tram waits at its stop line for the points beyond it to lie its way and stop moving (#1295; asked in <see cref="CanGo"/>).</summary>
        bool HeldAtPoints(TrafficAgent agent, Turn turn) =>
            agent.Mode == TravelMode.Tram && FacingTramPoints.ContainsKey(turn.FromLane) &&
            CallAt(turn.FromLane, turn.Id, agent.Id).Any && !m_TramPoints.MayPass(turn.FromLane, turn.Id, Tick);

        /// <summary>Reads saved points (<see cref="TramPointsSaveSection"/>); those this traffic no longer has, or with a branch it no longer has, go.</summary>
        internal void ReadTramPoints(System.IO.BinaryReader r, int version) =>
            m_TramPoints.Read(r, version, (points, branch) => FacingTramPoints.TryGetValue(points, out var at) && System.Array.IndexOf(at.turns, branch) >= 0);

        /// <summary>After a road edit (<see cref="Rebuild"/>): points whose track and branch are still there lie as they did.</summary>
        void CarryTramPointsFrom(TrafficSim old, Dictionary<long, int> byKey)
        {
            if (old.m_TramPoints.Count == 0 || FacingTramPoints.Count == 0) return;
            var points = new List<int>();
            old.m_TramPoints.PointsInto(points);
            foreach (int lane in points)
            {
                Lane before = old.m_Network.Lanes[lane];
                int branch = old.m_TramPoints.At(lane, old.Tick).Branch;
                if (!byKey.TryGetValue(before.RoadId, out int now) || !FacingTramPoints.TryGetValue(now, out var at) ||
                    !byKey.TryGetValue(old.m_Network.Lanes[old.m_Network.Turns[branch].ToLane].RoadId, out int to))
                {
                    continue;
                }

                foreach (int turn in at.turns)
                {
                    if (m_Network.Turns[turn].ToLane != to) continue;
                    m_TramPoints.Carry(old.m_TramPoints, lane, now, turn);
                    break;
                }
            }
        }

        // ---------------------------------------------------------------- the call lamp (#1294)

        /// <summary>
        /// Whether a tram on tram lane <paramref name="lane"/> has called at the signalled junction at its end and
        /// waits for its stage: the first tram on it is within the detectors' reach
        /// (<see cref="TramSignals.DetectorMetres"/>), goes on over the junction, and has not been let through yet.
        /// </summary>
        public bool TramCalled(int lane)
        {
            int trav = m_Network.LaneTraversable(lane);
            foreach (int id in m_Queues[trav]) // from the front
            {
                TrafficAgent agent = m_Agents[id];
                if (agent.Mode != TravelMode.Tram || agent.Finished || agent.Granted) continue; // let through: its call is answered
                return TramSignals.IsCalled(agent.RequestedTurn >= 0 || NextTurn(agent, trav) >= 0, LengthOf(trav) - CurrentDistance(agent));
            }

            return false;
        }
    }
}
