using System.Collections.Generic;
using OpenSquare.Core.Surfaces;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    public static partial class LaneNetworkBuilder
    {
        /// <summary>How far inside a hatched island a turn's path must run for the island to close it, metres: vehicles may brush its rim.</summary>
        const float HatchedInside = 0.6f;

        /// <summary>
        /// Turns without those whose path crosses a hatched island painted over the junction (issue #1406): vehicles
        /// keep off it. A lane that would be left with no way on keeps its turns, as a dead end would strand whoever
        /// is on it. Tracks are not closed by paint.
        /// </summary>
        static List<(NetTurn turn, int srcArm, int dstArm)> OffHatching(List<(NetTurn turn, int srcArm, int dstArm)> chosen, List<NetLane> lanes, List<float2[]> hatched)
        {
            if (hatched == null || hatched.Count == 0) return chosen;
            var open = new HashSet<int>();
            var crosses = new bool[chosen.Count];
            for (int i = 0; i < chosen.Count; i++)
            {
                NetTurn turn = chosen[i].turn;
                crosses[i] = !lanes[turn.From].Type.IsTrack() && CrossesHatching(turn.Curve, hatched);
                if (!crosses[i]) open.Add(turn.From);
            }

            var result = new List<(NetTurn turn, int srcArm, int dstArm)>(chosen.Count);
            for (int i = 0; i < chosen.Count; i++)
            {
                if (!crosses[i] || !open.Contains(chosen[i].turn.From)) result.Add(chosen[i]);
            }

            return result;
        }

        /// <summary>Whether a path runs through a hatched island, not only along its rim.</summary>
        static bool CrossesHatching(in Bezier3 path, List<float2[]> hatched)
        {
            const int Samples = 24;
            for (int s = 0; s <= Samples; s++)
            {
                float2 p = path.Position(s / (float)Samples).xz;
                foreach (float2[] island in hatched)
                {
                    if (!SurfaceGeometry.Contains(island, p)) continue;
                    SurfaceGeometry.NearestOn(island, true, p, out float rim);
                    if (rim >= HatchedInside) return true;
                }
            }

            return false;
        }
    }
}
