using System;

namespace OpenSquare.Core.Rail
{
    /// <summary>
    /// Home signals at railway junctions (#1148): where they stand, and what the speed
    /// indicator shows. A home signal stands on the approach, before the toe of the first
    /// switch (the end of the lane), facing the trains, at <see cref="ClearBack"/> metres;
    /// it shows the route set and, for a diverging route, its speed (the switch's size,
    /// #1147, through the turn's speed limit). The warning for it is the amber of the main
    /// signal before it (<c>RailSignalPresenter</c>), which stands a block or more back.
    /// The overlap past the signal is the lane the route leads into: a route is cleared only
    /// while that lane is free too.
    /// </summary>
    public static class HomeSignals
    {
        /// <summary>How far before the toe of the switch a home signal stands, metres: a train held at it stops at the end of its lane, the toe, so the head stands just short of where its front stops.</summary>
        public const float ClearBack = 3f;

        /// <summary>The shortest approach lane that gets its own home signal, metres: a shorter one is too short to stand a signal in (the signal before it covers it).</summary>
        public const float MinApproach = 12f;

        /// <summary>The speed one lamp of a speed indicator stands for, km/h.</summary>
        public const float KmhPerLamp = 20f;

        /// <summary>The most lamps a speed indicator has (a feather of six).</summary>
        public const int MaxLamps = 6;

        /// <summary>
        /// Whether the end of a railway lane is a junction its trains need a home signal for: the
        /// lane splits at points (two or more railway turns leave it), or a turn leaving it
        /// conflicts with a railway turn from another lane (a merge or a crossing).
        /// </summary>
        public static bool NeedsHome(int railTurnsAtEnd, bool turnConflicts, float laneMetres) =>
            laneMetres >= MinApproach && (railTurnsAtEnd >= 2 || turnConflicts);

        /// <summary>How far along an approach lane of this length (metres) its home signal stands.</summary>
        public static float PositionOn(float laneMetres) => Math.Max(0f, laneMetres - ClearBack);

        /// <summary>
        /// The lamps a speed indicator lights for a diverging route taken at <paramref name="divergingMetresPerSecond"/>:
        /// one per <see cref="KmhPerLamp"/>, at least one, at most <see cref="MaxLamps"/>. 0 for a straight route.
        /// </summary>
        public static int SpeedLamps(bool diverging, float divergingMetresPerSecond)
        {
            if (!diverging) return 0;
            int n = (int)Math.Round(divergingMetresPerSecond * 3.6f / KmhPerLamp);
            return Math.Max(1, Math.Min(MaxLamps, n));
        }

        /// <summary>The braking taken for placing a distant signal, m/s² (a service brake, the same one trains ask for routes by).</summary>
        public const float DistantBraking = 0.9f;

        /// <summary>The nearest a distant signal stands to its home signal, metres.</summary>
        public const float MinDistant = 100f;

        /// <summary>The farthest a distant signal stands from its home signal, metres.</summary>
        public const float MaxDistant = 2000f;

        /// <summary>
        /// How far before a home signal its distant signal stands, metres: the braking distance at
        /// <paramref name="lineMetresPerSecond"/>, so a driver told to expect a stop can make it, kept between
        /// <see cref="MinDistant"/> and <see cref="MaxDistant"/>.
        /// </summary>
        public static float DistantBack(float lineMetresPerSecond) =>
            Math.Min(MaxDistant, Math.Max(MinDistant, MovingBlock.BrakingDistance(lineMetresPerSecond, DistantBraking)));

        /// <summary>
        /// Whether a home signal needs a distant signal of its own: the main signal before it, which warns
        /// by its amber, stands <paramref name="metresToMainSignal"/> back; one nearer than the braking
        /// distance cannot warn in time. Metro track runs on moving blocks and has none.
        /// </summary>
        public static bool NeedsDistant(bool movingBlock, float lineMetresPerSecond, float metresToMainSignal) =>
            !movingBlock && metresToMainSignal < DistantBack(lineMetresPerSecond);

        /// <summary>The aspect of a distant signal: green when the home signal ahead is green, amber otherwise (never red: it only warns). 0 green, 1 amber.</summary>
        public static int DistantAspect(int homeAspect) => homeAspect == 0 ? 0 : 1;

        /// <summary>The aspect of a home signal: 0 green, 1 amber, 2 red.</summary>
        /// <param name="routeSet">A train has its route claimed from this lane.</param>
        /// <param name="blockedRoutes">How many of the lane's routes cannot be cleared (a conflicting route claimed, or the lane they lead into held).</param>
        /// <param name="routes">How many routes leave the lane.</param>
        public static int Aspect(bool routeSet, int blockedRoutes, int routes)
        {
            if (routeSet) return 0;
            if (routes > 0 && blockedRoutes >= routes) return 2;
            return blockedRoutes > 0 ? 1 : 0;
        }
    }
}
