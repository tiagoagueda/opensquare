using System.Collections.Generic;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Utilities;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>What stands in the way of a wall or canal being drawn (issue #1808): a ring round each thing, beside the reason.</summary>
    static partial class PathToolsHud
    {
        static readonly List<InTheWay> s_InTheWay = new List<InTheWay>();

        /// <summary>Keeps what is in the way to be drawn, and gives the reason; null (and nothing drawn) when nothing is.</summary>
        static string InTheWay(StandingOnGround.Asked asked)
        {
            s_InTheWay.Clear();
            if (asked == null || asked.Verdict.Allowed) return null;
            s_InTheWay.AddRange(asked.Verdict.Things);
            return asked.Verdict.Reason;
        }

        static IReadOnlyList<(float2 a, float2 b)> InTheWayOutlines()
        {
            const int sides = 16;
            var lines = new List<(float2 a, float2 b)>(s_InTheWay.Count * sides);
            foreach (InTheWay thing in s_InTheWay)
            {
                float2 At(int k)
                {
                    float a = 2f * math.PI * k / sides;
                    return new float2(thing.X, thing.Z) + new float2(math.sin(a), math.cos(a)) * (thing.RadiusM + 4f);
                }

                for (int k = 0; k < sides; k++) lines.Add((At(k), At(k + 1)));
            }

            return lines;
        }
    }
}
