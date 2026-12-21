using System;

namespace OpenSquare.Core.Setup
{
    /// <summary>
    /// The sides traffic keeps to in a game started from the command line (#1238 phase 4.2, the Kent boxes):
    /// <c>-osroadside left|right</c> sets the road's side and, with it, the tram's, light rail's and metro's, which
    /// run on the road's side in every country the game knows of; <c>-osrailside left|right</c> sets heavy rail's,
    /// which often keeps to its own (France and Portugal run on the left). Either may come alone; what neither says
    /// keeps the setup's (<see cref="TrafficSides.Default"/>: roads on the right, heavy rail on the left). Unity-free.
    /// </summary>
    public static class TrafficSideSwitches
    {
        /// <summary>Reads <c>left</c> or <c>right</c> (case and spaces ignored); false for anything else.</summary>
        public static bool TryParseSide(string text, out TrafficSide side)
        {
            side = TrafficSide.Right;
            switch (text?.Trim().ToLowerInvariant())
            {
                case "left":
                    side = TrafficSide.Left;
                    return true;
                case "right":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Puts the switches' sides into <paramref name="sides"/>: <paramref name="road"/> (<c>-osroadside</c>) for
        /// the road, tram, light rail and metro, <paramref name="rail"/> (<c>-osrailside</c>) for heavy rail; a
        /// switch left null changes nothing. False, with what is wrong and <paramref name="sides"/> unchanged, for a
        /// value that is neither <c>left</c> nor <c>right</c>.
        /// </summary>
        public static bool TryApply(string road, string rail, ref TrafficSides sides, out string error)
        {
            error = null;
            TrafficSide roadSide = TrafficSide.Right, railSide = TrafficSide.Right;
            if (road != null && !TryParseSide(road, out roadSide))
            {
                error = $"-osroadside: '{road}' is neither left nor right";
                return false;
            }

            if (rail != null && !TryParseSide(rail, out railSide))
            {
                error = $"-osrailside: '{rail}' is neither left nor right";
                return false;
            }

            if (road != null)
            {
                sides.Road = roadSide;
                sides.Tram = roadSide;
                sides.LightRail = roadSide;
                sides.Metro = roadSide;
            }

            if (rail != null) sides.HeavyRail = railSide;
            return true;
        }

        /// <summary>The sides in a log line: <c>road left, heavy rail left, light rail left, tram left, metro left</c>.</summary>
        public static string Describe(TrafficSides sides) =>
            $"road {Word(sides.Road)}, heavy rail {Word(sides.HeavyRail)}, light rail {Word(sides.LightRail)}, tram {Word(sides.Tram)}, metro {Word(sides.Metro)}";

        static string Word(TrafficSide side) => side == TrafficSide.Left ? "left" : "right";
    }
}
