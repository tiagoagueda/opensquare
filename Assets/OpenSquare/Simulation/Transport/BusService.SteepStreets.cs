using System.Collections.Generic;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>Streets too steep for a line's trams or trains (#1339): what cuts a leg of it, found by <see cref="SteepWays"/>.</summary>
    public sealed partial class BusService
    {
        /// <summary>The locator the last search used: the line tool tries many vehicles on one network.</summary>
        static LaneLocator s_SteepLocator;
        static int s_SteepLanes = -1;

        /// <summary>
        /// For a tram or rail line cut at a leg (<see cref="Reachable"/>): the stretches too steep for its vehicles that cut it, or
        /// null when something else does. Its stops are looked for with slopes ignored too: one on a steep street has no
        /// track beside it that they use.
        /// </summary>
        public static SteepStretch BlockingGrade(TrafficSim sim, BusLineInput input, long fromKey, long toKey)
        {
            TransitVehicleType type = TransitVehicleCatalog.Type(input.VehicleType);
            if (sim == null || type == null || type.MaxGradientPermille <= 0 ||
                (TrainRoutes.KindOf(type.Mode) == null && !TransitSystems.Of(type.Mode).StreetTrack)) return null;
            if (s_SteepLocator == null || s_SteepLocator.Network != sim.Network || s_SteepLanes != sim.Network.Lanes.Count)
            {
                s_SteepLocator = new LaneLocator(sim.Network);
                s_SteepLanes = sim.Network.Lanes.Count;
            }

            Line line = Build(s_SteepLocator, input, type.OnAnySlope());
            OpenAllTracks(input, line, s_SteepLocator);
            List<long> keys = line.Def.RoundStops();
            Point? Place(long key)
            {
                if (key == input.Depot.key) return line.Depot;
                int i = keys.IndexOf(key);
                return i >= 0 && i < line.Round.Count ? line.Round[i] : (Point?)null;
            }

            Point? from = Place(fromKey), to = Place(toKey);
            if (from == null || to == null) return null;
            return SteepWays.Find(sim.Pathfinder, sim.Network, type, line.Travel, line.Profile.MaxSpeed,
                from.Value.Candidates, to.Value.Candidates, line.Profile.BannedTurns, line.Profile.LaneFilter);
        }
    }
}
