using System.Collections.Generic;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads
{
    /// <summary>One strip of a road's cross-section, as the siting rules read it: its kind and width, left to right.</summary>
    public readonly struct SitingStrip
    {
        public readonly LaneType Type;
        public readonly float Width;

        public SitingStrip(LaneType type, float width)
        {
            Type = type;
            Width = width;
        }
    }

    /// <summary>
    /// Where street furniture stands across a road (issues #1132, #1152): lamp poles
    /// on the outermost walking strip, verge or shoulder of the segment's own cross-section,
    /// never in a strip vehicles use. Plain C# on the strips, so every preset can be tested
    /// without Unity, and the network audit checks the same rule (<c>furniture-in-lane</c>).
    /// Offsets are metres from the road's centre line, to the right looking from Start to End.
    /// </summary>
    public static class FurnitureSiting
    {
        /// <summary>How far in from the outer edge of its strip a pole's centre stands, metres.</summary>
        public const float Inset = 0.5f;

        /// <summary>How far outside the outermost traffic strip a pole stands when no strip of the road is left for it, metres.</summary>
        public const float Verge = 0.6f;

        /// <summary>A strip outside the traffic strips must be this wide for a pole to stand on it, metres.</summary>
        public const float LeastStrip = 0.8f;

        /// <summary>A road no wider than this (a path) has one row of poles, on one side, metres.</summary>
        public const float PathWidth = 3.5f;

        /// <summary>The clear space a pole's base needs round its centre, metres.</summary>
        public const float BaseMargin = 0.15f;

        /// <summary>Strips that vehicles, bicycles or parked cars use: furniture never stands in them.</summary>
        public static bool IsTrafficStrip(LaneType type) =>
            type == LaneType.Driving || type == LaneType.Bus || type == LaneType.Biking || type == LaneType.Parking ||
            type == LaneType.SharedLeftTurn || type == LaneType.Construction || type == LaneType.LightRail || type == LaneType.Rail;

        /// <summary>The road's width across, kerb to kerb, metres.</summary>
        public static float Total(IReadOnlyList<SitingStrip> strips)
        {
            float total = 0f;
            for (int i = 0; i < strips.Count; i++) total += strips[i].Width;
            return total;
        }

        /// <summary>Whether the road is a path: one row of poles on its right is enough.</summary>
        public static bool SingleRow(IReadOnlyList<SitingStrip> strips) => Total(strips) <= PathWidth;

        /// <summary>
        /// The side of a path its one row of poles stands on: the side with the wider strip free of traffic (the
        /// walk of a shared path, not its cycle lane), the right when they are alike.
        /// </summary>
        public static bool RowOnRight(IReadOnlyList<SitingStrip> strips) => FreeWidth(strips, true) >= FreeWidth(strips, false);

        /// <summary>How wide the strip beyond the outermost traffic strip is on one side, metres.</summary>
        static float FreeWidth(IReadOnlyList<SitingStrip> strips, bool right)
        {
            float half = Total(strips) * 0.5f;
            float traffic = 0f;
            float edge = -half;
            for (int i = 0; i < strips.Count; i++)
            {
                float lo = edge, hi = edge + strips[i].Width;
                edge = hi;
                if (!IsTrafficStrip(strips[i].Type)) continue;
                float reach = right ? hi : -lo;
                if (reach > traffic) traffic = reach;
            }

            return half - traffic;
        }

        /// <summary>
        /// How far from the centre line a pole stands on the right (<paramref name="right"/>) or left of the road: on the outermost
        /// strip beyond the traffic strips, <see cref="Inset"/> in from its outer edge, or, where none is wide enough,
        /// <see cref="Verge"/> outside the outermost traffic strip. Always a distance, positive.
        /// </summary>
        public static float PoleOffset(IReadOnlyList<SitingStrip> strips, bool right)
        {
            float half = Total(strips) * 0.5f;
            float free = FreeWidth(strips, right);
            return free >= LeastStrip ? half - Inset : half - free + Verge;
        }

        /// <summary>Whether a base at <paramref name="offset"/> (signed, right positive) is in a strip traffic uses, or within <paramref name="margin"/> of one.</summary>
        public static bool InTrafficStrip(IReadOnlyList<SitingStrip> strips, float offset, float margin = BaseMargin)
        {
            float edge = -Total(strips) * 0.5f;
            for (int i = 0; i < strips.Count; i++)
            {
                float lo = edge, hi = edge + strips[i].Width;
                edge = hi;
                if (IsTrafficStrip(strips[i].Type) && offset > lo - margin && offset < hi + margin) return true;
            }

            return false;
        }
    }
}
