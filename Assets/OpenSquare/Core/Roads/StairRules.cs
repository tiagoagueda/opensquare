using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// Outdoor stairs (issue #701; docs/ROADS.md, "Stairs"): a footpath laid as steps
    /// (<see cref="Lanes.CrossSection.IsStairs"/>), so it may climb far steeper than a street, and is
    /// climbed slowly. Unity-free.
    /// </summary>
    public static class StairRules
    {
        /// <summary>The steepest stairs, as a fraction: 60 %, 17 cm steps 28 cm deep.</summary>
        public const float MaxGrade = 0.60f;

        /// <summary>How high one step is, metres; a little less or more so the steps come out even.</summary>
        public const float RiserMetres = 0.17f;

        /// <summary>How fast people gain height on stairs, metres of rise a second, and their pace on a level stretch, m/s (both as inside the stations).</summary>
        public const float ClimbSpeed = 0.3f, WalkSpeed = 1.3f;

        /// <summary>Height climbed and descended along a line, metres.</summary>
        public static float ClimbOf(in Bezier3 curve)
        {
            const int pieces = 16;
            float climb = 0f, last = curve.A.y;
            for (int i = 1; i <= pieces; i++)
            {
                float y = curve.Position(i / (float)pieces).y;
                climb += math.abs(y - last);
                last = y;
            }

            return climb;
        }

        /// <summary>The pace along stairs <paramref name="length"/> metres long that climb (or descend) <paramref name="climb"/> metres, m/s of their length: a level stretch's, or what the climb leaves.</summary>
        public static float PaceOn(float length, float climb) =>
            climb * WalkSpeed <= length * ClimbSpeed ? WalkSpeed : math.max(0.05f, length * ClimbSpeed / climb);

        /// <summary>
        /// Where the steps of a stretch lie: <paramref name="heights"/> are the ground's (or the deck's)
        /// at even distances along it. Returns the distance along at which each tread starts and its
        /// height, the first at 0; a tread runs level to the next one's start, and the last to the end.
        /// Level ground has one tread, the ground's own bumps under half a step make none.
        /// </summary>
        public static (float along, float height)[] Treads(float[] heights, float length)
        {
            if (heights == null || heights.Length == 0) return Array.Empty<(float, float)>();
            var treads = new List<(float along, float height)> { (0f, heights[0]) };
            float spacing = heights.Length > 1 ? length / (heights.Length - 1) : length;
            float at = heights[0];
            for (int i = 1; i < heights.Length; i++)
            {
                float from = heights[i - 1], to = heights[i];
                // Up: a step where the ground has risen half a step over the tread; down the same way.
                while (to - at > RiserMetres * 0.5f || at - to > RiserMetres * 0.5f)
                {
                    float sign = to > at ? 1f : -1f, edge = at + sign * RiserMetres * 0.5f;
                    float share = math.abs(to - from) < 1e-6f ? 1f : math.saturate((edge - from) / (to - from));
                    at += sign * RiserMetres;
                    float along = math.max(treads[treads.Count - 1].along, (i - 1 + share) * spacing);
                    treads.Add((along, at));
                }
            }

            return treads.ToArray();
        }
    }
}
