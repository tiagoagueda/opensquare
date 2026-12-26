// Room where the tracks of a line change sides (#1729): the arms are cut back so each track's S across fits. OpenSquare's own (MIT).

using System.Collections.Generic;
using OpenSquare.Core.Rail;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    public static partial class IntersectionGeometry
    {
        /// <summary>The most two arms bend where their tracks still get room to change sides, degrees; in a sharper corner the curve's own room does (<see cref="RaiseForTrams"/>, <see cref="TrackJunctionRoom"/>).</summary>
        const float ChangeOverDegrees = 30f;

        /// <summary>
        /// An arm with where its tracks run towards the junction and away from it (#1729), from its cross-section seen
        /// looking away from the junction. Given only at junctions where a segment has sides of its own: without it no arm
        /// is cut back for a change of sides. <paramref name="tramsTurned"/>: tram tracks run the other way than their
        /// strips are laid, as where trams keep to another side than the road.
        /// </summary>
        public static Arm WithRunning(Arm arm, CrossSection away, bool tramsTurned = false)
        {
            if (away == null) return arm;
            var into = new float2(float.PositiveInfinity, float.NegativeInfinity);
            float2 from = into;
            for (int i = 0; i < away.Lanes.Count; i++)
            {
                LaneSpec lane = away.Lanes[i];
                if (!lane.Type.IsTrack()) continue;
                float at = away.LaneOffset(i);
                bool both = lane.Direction == LaneDirection.Both;
                bool leaves = lane.Direction == LaneDirection.Forward;
                if (tramsTurned && lane.Type == LaneType.LightRail) leaves = !leaves;
                if (both || !leaves) into = new float2(math.min(into.x, at), math.max(into.y, at));
                if (both || leaves) from = new float2(math.min(from.x, at), math.max(from.y, at));
            }

            arm.HasRunning = into.x <= into.y && from.x <= from.y;
            arm.TracksIn = into;
            arm.TracksOut = from;
            return arm;
        }

        /// <summary>The side an arm's trains leave the junction on: 1 right, -1 left, 0 on the track they come in by.</summary>
        static int RunningSide(in Arm arm)
        {
            float apart = arm.TracksOut.x + arm.TracksOut.y - arm.TracksIn.x - arm.TracksIn.y;
            return math.abs(apart) < 0.2f ? 0 : apart > 0f ? 1 : -1;
        }

        /// <summary>
        /// Raises <paramref name="trims"/> where double track kept to on one side runs on into double track kept to on the
        /// other (#1729): each track crosses to its place on the other side, over the track run the other way. The arms lie
        /// in line, so they were not cut back at all and the tracks jumped across in a point. The S is no tighter than the
        /// line's switches when it is <see cref="RailSwitches.CrossoverLength"/> long, as a crossover's; what is missing comes
        /// off both arms, at most <see cref="MaxTrimShare"/> of each. Single track runs on and needs none.
        /// </summary>
        static void RaiseForChangeOvers(IReadOnlyList<Arm> arms, float[] trims)
        {
            for (int a = 0; a < arms.Count; a++)
            {
                if (!arms[a].HasRunning) continue;
                for (int b = a + 1; b < arms.Count; b++)
                {
                    if (!arms[b].HasRunning || RunningSide(arms[a]) * RunningSide(arms[b]) >= 0) continue;
                    if (TrackJunctionRoom.TurnDegrees(arms[a].Direction, arms[b].Direction) > ChangeOverDegrees) continue;

                    // Where the tracks lie across arm a's line: arm b looks the other way, so its right is a's left.
                    float2 right = new float2(arms[a].Direction.y, -arms[a].Direction.x);
                    float node = math.dot(arms[b].Centre[0] - arms[a].Centre[0], right);
                    float2 over = math.abs(arms[a].TracksIn - (node - arms[b].TracksOut.yx));
                    float2 back = math.abs(arms[a].TracksOut - (node - arms[b].TracksIn.yx));
                    float step = math.max(math.max(over.x, over.y), math.max(back.x, back.y));
                    float radius = math.max(math.max(arms[a].LoopRadius, arms[b].LoopRadius), math.max(arms[a].SwitchRadius, arms[b].SwitchRadius));
                    float length = RailSwitches.CrossoverLength(step, math.max(radius, TramLoopRadius));

                    // Half off each arm, and what a short one cannot give off the other.
                    float mostA = math.max(trims[a], arms[a].Length * MaxTrimShare), mostB = math.max(trims[b], arms[b].Length * MaxTrimShare);
                    float missing = math.max(0f, length - trims[a] - trims[b]);
                    float ofB = math.min(missing * 0.5f, mostB - trims[b]);
                    float ofA = math.min(missing - ofB, mostA - trims[a]);
                    trims[a] += ofA;
                    trims[b] = math.min(mostB, trims[b] + missing - ofA);
                }
            }
        }
    }
}
