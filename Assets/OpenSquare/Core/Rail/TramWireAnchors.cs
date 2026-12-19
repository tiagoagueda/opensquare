using System;

namespace OpenSquare.Core.Rail
{
    /// <summary>
    /// Where a street's span wire is fixed at its ends (#1264): to a pole on
    /// the pavement, or, where the pavement is too narrow for a pole and still
    /// leave room to walk past it, to a rosette on the building's front, as
    /// round Lisbon's tight tram corners. Unity-free; the overhead wire
    /// presenter asks it for each side of a street with tram wires.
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

        /// <summary>The width outside the kerb on one side: from a kerb offset (signed, from the centre line) to the street's half width.</summary>
        public static float Pavement(float halfWidth, float kerbOffset) => Math.Max(0f, halfWidth - Math.Abs(kerbOffset));
    }
}
