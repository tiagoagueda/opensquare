using System;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Core.Rail
{
    /// <summary>
    /// Where a street's span wire is fixed at its ends (#1264): to a pole on
    /// the pavement, or, where the pavement is too narrow for a pole and still
    /// leave room to walk past it, to a rosette on the building's front, as
    /// round Lisbon's tight tram corners. Unity-free; the overhead wire
    /// presenter asks it for each side of a street with tram wires. Where no
    /// front stands in reach, a pole after all (<see cref="FrontInReach"/>, #1281).
    /// </summary>
    public static class TramWireAnchors
    {
        /// <summary>How far outside the kerb a pole stands, metres (as the overhead wire presenter stands its masts).</summary>
        public const float PoleFromKerb = 0.6f;

        /// <summary>A pole's own width at its foot, metres.</summary>
        public const float PoleWidth = 0.3f;

        /// <summary>The clear width a pavement keeps beside a pole for people on foot and in wheelchairs, metres.</summary>
        public const float ClearWalk = 1.2f;

        /// <summary>The narrowest pavement a pole stands on: kerb gap, pole and a clear walk, metres (2.1 m).</summary>
        public const float MinPolePavement = PoleFromKerb + PoleWidth + ClearWalk;

        /// <summary>
        /// Whether a span wire is fixed to the building's front on one side of
        /// a street rather than to a pole: only where that side ends in a
        /// pavement (a frontage, not a verge or a railway's cess) narrower than
        /// <see cref="MinPolePavement"/>.
        /// </summary>
        /// <param name="pavement">Width from the kerb to the street's edge on that side, metres.</param>
        /// <param name="endsInPavement">Whether the outermost strip on that side is a pavement.</param>
        public static bool OnWall(float pavement, bool endsInPavement) =>
            endsInPavement && pavement > 0f && pavement < MinPolePavement;

        /// <summary>How far beyond the street's edge a building's front may stand for a wire to be fixed to it, metres (#1281).</summary>
        public const float WallReach = 3f;

        /// <summary>How far a front may stand out over the street's edge and still take the wire, metres.</summary>
        public const float WallOverEdge = 0.5f;

        /// <summary>The least wall above a rosette, metres: it is not fixed at the very eaves.</summary>
        public const float WallAbove = 0.3f;

        /// <summary>
        /// Whether a building's front stands where a wire would be fixed to it (#1281): asked only for a side that
        /// <see cref="OnWall"/> keeps clear of poles. Where none does, the wire hangs from a pole after all.
        /// </summary>
        /// <param name="fronts">The buildings standing there.</param>
        /// <param name="edge">The street's edge there, on the map (x, z).</param>
        /// <param name="outward">Away from the street.</param>
        /// <param name="height">How high the rosette goes, world Y.</param>
        /// <param name="distance">How far beyond the edge the wall stands, metres: the rosette goes there.</param>
        public static bool FrontInReach(BuildingFronts fronts, float2 edge, float2 outward, float height, out float distance)
        {
            distance = 0f;
            return fronts != null && fronts.FrontAt(edge, outward, WallOverEdge, WallReach, height + WallAbove, out distance);
        }

        /// <summary>The width outside the kerb on one side: from a kerb offset (signed, from the centre line) to the street's half width.</summary>
        public static float Pavement(float halfWidth, float kerbOffset) => Math.Max(0f, halfWidth - Math.Abs(kerbOffset));
    }
}
