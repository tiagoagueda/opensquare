// Tram-trains (#1263): trams that run on from street track onto main-line railway and back. OpenSquare's own (MIT).

using System.Collections.Generic;
using OpenSquare.Core.Rail;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Where trams run on railway track (#1111, #1263). Every tram runs on from its
    /// street track onto light-rail track of its gauge (a tram line leaving the
    /// street for its own formation). A tram-train (<see cref="Assets.VehicleSpec.TramTrain"/>,
    /// as in Karlsruhe, Kassel, Mulhouse or the Cádiz Bay) also runs onto commuter and
    /// main-line track of its gauge and back, under the line's wire when that is of a
    /// power system it takes (a dual-system tram-train: 750 V DC in the street, 15 kV
    /// or 25 kV AC on the main line), or on a source of its own (a diesel or battery
    /// tram-train). Tram track joins main-line track only where the street track ends
    /// at the railway (a run-on, not a level crossing: where the tram line crosses the
    /// railway and runs on, the two stay apart).
    /// </summary>
    public static class TramTrains
    {
        /// <summary>Whether trams of some kind run on railway track of this kind: light rail for every tram, commuter and main lines for tram-trains.</summary>
        public static bool TakesTrams(RailKind kind) => kind == RailKind.LightRail || MainLine(kind);

        /// <summary>The main-line kinds only tram-trains run on: commuter and main lines (not high-speed, metro, rack or guideways).</summary>
        public static bool MainLine(RailKind kind) => kind == RailKind.Commuter || kind == RailKind.Heavy;

        /// <summary>
        /// Whether tram track runs on into railway track of <paramref name="kind"/> at a
        /// node: light-rail track wherever they meet (#1111); commuter and main-line track
        /// only where the tram track ends there (<paramref name="tramTrackEndsHere"/>: one
        /// arm of the node has tram track), so a tram line crossing a railway is not joined to it.
        /// </summary>
        public static bool TramTrackJoins(RailKind kind, bool tramTrackEndsHere) =>
            kind == RailKind.LightRail || (tramTrackEndsHere && MainLine(kind));

        /// <summary>
        /// Whether a tram may run on a lane (#1263): street track always; railway track
        /// (<paramref name="laneRailKind"/>: its kind + 1, 0 for street track) of light rail
        /// always, of commuter and main lines only when it is a tram-train, and under such
        /// a line's wire only of a system it takes (<paramref name="systems"/>, none listed:
        /// any; <paramref name="lanePower"/> none: any) unless it carries power of its own
        /// (<paramref name="ownPower"/>). Gauge, wire and grades are the tram's other checks.
        /// </summary>
        public static bool MayRun(bool tramTrain, byte laneRailKind, IReadOnlyCollection<PowerSystem> systems, PowerSystem lanePower, bool ownPower = false)
        {
            if (laneRailKind == 0) return true;
            var kind = (RailKind)(laneRailKind - 1);
            if (kind == RailKind.LightRail) return true;
            if (!tramTrain || !MainLine(kind)) return false;
            return ownPower || TrainRoutes.SystemFits(systems, lanePower);
        }
    }
}
