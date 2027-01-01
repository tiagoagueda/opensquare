// Where the tracks of a line change sides (#1729). OpenSquare's own (MIT); not from A/B Street.

using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Setup;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    public static partial class LaneNetworkBuilder
    {
        /// <summary>A junction's arm with where its tracks run (#1729), when a segment there has sides of its own (<paramref name="ownSides"/>); else as it is.</summary>
        internal static IntersectionGeometry.Arm WithRunning(IntersectionGeometry.Arm arm, NetworkInput input, NetworkInput.Segment segment, bool atStart, bool ownSides)
        {
            if (!ownSides) return arm;
            bool tramsTurned = segment.Sides is TrafficSides own ? own.Tram != own.Road : input.TramSide != input.Side;
            return IntersectionGeometry.WithRunning(arm, atStart ? segment.Section : segment.Section.Reversed(), tramsTurned);
        }

        /// <summary>
        /// Marks a junction's turns that take a track across the one run the other way, where two segments keep to
        /// different sides (<see cref="NetTurn.ChangesOver"/>, #1729). They are laid level, as switches are, so taken no
        /// faster than their curve allows without cant, and no slower than the tightest switch. Trains hold each other off
        /// there as at any crossing of tracks: the turns conflict.
        /// </summary>
        static void MarkChangeOvers(NetworkInput input, List<ArmInfo> arms, List<NetLane> lanes, List<NetTurn> turns, int firstTurn)
        {
            if (!arms.Exists(a => input.Segments[a.Segment].Sides.HasValue)) return;
            var keepsTo = new Dictionary<int, int>();
            foreach (ArmInfo arm in arms) keepsTo[arm.Segment] = KeepsTo(arm, lanes);
            for (int t = firstTurn; t < turns.Count; t++)
            {
                NetTurn turn = turns[t];
                if (turn.Type.IsPedestrian() || turn.Type == TurnType.UTurn) continue;
                NetLane from = lanes[turn.From], to = lanes[turn.To];
                if (!from.Type.IsTrack() || !to.Type.IsTrack() || from.Direction == LaneDirection.Both || to.Direction == LaneDirection.Both) continue;
                if (keepsTo[from.Segment] * keepsTo[to.Segment] >= 0) continue;

                float level = RailRules.Current.LevelCurveSpeed(TrackKind(from), RailSections.MinRadius(turn.Curve, 16));
                float most = turn.SpeedLimit > 0f ? turn.SpeedLimit : math.min(from.SpeedLimit, to.SpeedLimit);
                turn.SpeedLimit = math.min(most, math.max(level, RailSwitches.Sizes[0].DivergingKmh / 3.6f));
                turn.ChangesOver = true;
                turns[t] = turn;
            }
        }

        /// <summary>The side the trains and trams of an arm keep to, as its lanes run: 1 right, -1 left, 0 for no double track.</summary>
        static int KeepsTo(ArmInfo arm, List<NetLane> lanes)
        {
            float leaving = 0f, arriving = 0f;
            int leave = 0, arrive = 0;
            var right = new float2(arm.Direction.y, -arm.Direction.x);
            foreach (int l in arm.LanesAway)
            {
                NetLane lane = lanes[l];
                if (!lane.Type.IsTrack() || lane.Direction == LaneDirection.Both) continue;
                bool away = lane.Direction == LaneDirection.Forward == arm.AtStart;
                float at = math.dot((away ? lane.Curve.A : lane.Curve.D).xz - arm.Centre.xz, right);
                if (away)
                {
                    leaving += at;
                    leave++;
                }
                else
                {
                    arriving += at;
                    arrive++;
                }
            }

            if (leave == 0 || arrive == 0) return 0;
            return leaving / leave > arriving / arrive ? 1 : -1;
        }
    }
}
