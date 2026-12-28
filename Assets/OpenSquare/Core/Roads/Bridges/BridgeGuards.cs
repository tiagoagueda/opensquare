using System;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>
    /// Where the guards that keep ships off a bridge's pier stand (#1765), for drawing them: four round cells filled with
    /// stone, two on each side of the bridge, as at the Delaware Memorial Bridge, whose price and time they have
    /// (<see cref="BridgeUpkeep.GuardDeckEquivalent"/>). Nothing in the simulation reads it.
    /// </summary>
    public static class BridgeGuards
    {
        public const int PerPier = 4;

        /// <summary>Half of 80 ft, metres: engineering press on the Delaware Memorial Bridge (docs/RULESETS.md).</summary>
        public const float Radius = 12.2f;

        /// <summary>Metres the cells stand out of the water. No source gives it: enough to be seen.</summary>
        public const float OverWater = 3f;

        /// <summary>Metres of water between a cell and the deck's edge, and between two cells, as a share of their radius.</summary>
        const float Gap = 0.15f;

        /// <summary>The radius of the cells at a pier: smaller where a short span beside it would be filled by them.</summary>
        public static float RadiusAt(float shorterSpan) => Math.Max(1f, Math.Min(Radius, shorterSpan / 8f));

        /// <summary>The middle of cell <paramref name="i"/> (0 to 3) from the pier's, metres along the bridge and across it.</summary>
        public static (float along, float across) At(int i, float radius, float halfWidth) =>
            ((i & 1) == 0 ? -radius * (1f + Gap) : radius * (1f + Gap), (i & 2) == 0 ? -(halfWidth + radius * (1f + Gap)) : halfWidth + radius * (1f + Gap));
    }
}
