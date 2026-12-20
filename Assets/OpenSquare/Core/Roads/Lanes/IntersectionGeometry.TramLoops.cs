// Room where single tram track meets double track (#1279): the arms are cut back so each track's S fits. OpenSquare's own (MIT).

using System.Collections.Generic;
using OpenSquare.Core.Rail;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    public static partial class IntersectionGeometry
    {
        /// <summary>The curve the tracks take where single track opens into double, metres (#1279): a little over the 25 m of the small tram switch.</summary>
        public const float TramLoopRadius = 26f;

        /// <summary>
        /// Raises <paramref name="trims"/> where single tram track runs on, in line, into double track (#1279, the
        /// end of a passing loop): each track steps sideways to the single one, which it did at a point where
        /// the arms were not cut back at all. The S the lane network lays (a cubic whose sideways step is
        /// 3t² − 2t³) is no tighter than R when it is √(6 · step · R) long, as a crossover's diagonal
        /// (<see cref="RailSwitches.CrossoverLength"/>); half of what is missing comes off each arm, at most
        /// <see cref="MaxTrimShare"/> of it. Bends are <see cref="RaiseForTrams"/>'s.
        /// </summary>
        static void RaiseForTramLoops(IReadOnlyList<Arm> arms, float[] trims)
        {
            int a = -1, b = -1;
            for (int i = 0; i < arms.Count; i++)
            {
                if (arms[i].TramRadius <= 0f) continue;
                if (b >= 0) return; // three arms with tram track: a junction with switches of its own
                if (a < 0) a = i;
                else b = i;
            }

            if (b < 0 || TrackJunctionRoom.TurnDegrees(arms[a].Direction, arms[b].Direction) > TramCornerDegrees) return;
            bool singleA = arms[a].TramTracks.y - arms[a].TramTracks.x < 0.1f, singleB = arms[b].TramTracks.y - arms[b].TramTracks.x < 0.1f;
            if (singleA == singleB) return;

            // Where the tracks lie across arm a's line: arm b looks the other way, so its right is a's left.
            float2 right = new float2(arms[a].Direction.y, -arms[a].Direction.x);
            float node = math.dot(arms[b].Centre[0] - arms[a].Centre[0], right);
            float2 ofA = arms[a].TramTracks, ofB = node - arms[b].TramTracks.yx;
            float step = math.max(math.abs(ofA.x - ofB.x), math.abs(ofA.y - ofB.y));
            float radius = math.max(TramLoopRadius, math.max(arms[a].TramRadius, arms[b].TramRadius));
            float missing = RailSwitches.CrossoverLength(step, radius) - trims[a] - trims[b];
            if (missing <= 0f) return;
            trims[a] = math.max(trims[a], math.min(trims[a] + missing * 0.5f, arms[a].Length * MaxTrimShare));
            trims[b] = math.max(trims[b], math.min(trims[b] + missing * 0.5f, arms[b].Length * MaxTrimShare));
        }
    }
}
