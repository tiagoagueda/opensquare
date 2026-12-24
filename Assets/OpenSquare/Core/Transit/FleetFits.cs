using System.Collections.Generic;
using OpenSquare.Core.Rail;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Which vehicles can share a line's track, compared as the line tool compares a vehicle with track
    /// (<see cref="Traction.TramTrackFits"/>, <see cref="RailRules.GaugesWork"/>, #1344): no gauge given is standard gauge
    /// for a tram and the rules' gauge for a train, and gauges of one family work together.
    /// </summary>
    public static class FleetFits
    {
        /// <summary>
        /// Whether <paramref name="other"/> can run in one fleet with a line's own type <paramref name="own"/> (#190):
        /// the same mode, wires and ends, and a gauge that runs on the same track.
        /// </summary>
        public static bool Mixes(TransitVehicleType own, TransitVehicleType other) =>
            own != null && other != null && own.Mode == other.Mode && own.UsesWire == other.UsesWire && own.DoubleEnded == other.DoubleEnded && SameTrack(own, other);

        /// <summary>
        /// Whether <paramref name="other"/> runs on the track of <paramref name="own"/>'s gauge: by its own gauge, or a
        /// variable-gauge train by its second. True for two road vehicles.
        /// </summary>
        public static bool SameTrack(TransitVehicleType own, TransitVehicleType other)
        {
            if (own == null || other == null) return false;
            bool rail = OnTrack(own);
            if (rail != OnTrack(other)) return false;
            if (!rail) return true;
            RailRules rules = RailRules.Current;
            int gauge = TrainRoutes.GaugeOf(own, rules), theirs = TrainRoutes.GaugeOf(other, rules);
            bool guided = own.CentralRail || CentralRail.Is(gauge);
            if (guided != (other.CentralRail || CentralRail.Is(theirs))) return false;
            return guided || rules.GaugesWork(theirs, gauge) || (other.SecondGaugeMm > 0 && rules.GaugesWork(other.SecondGaugeMm, gauge));
        }

        static bool OnTrack(TransitVehicleType type) => TrainRoutes.KindOf(type.Mode) != null || TransitSystems.Of(type.Mode).StreetTrack;

        /// <summary>
        /// The builds that fit one of the lines whose vehicles are <paramref name="running"/> and are not in the catalog's own
        /// list (another gauge, #1315; coupled units, #933): what can be bought ahead for them besides
        /// <see cref="TransitVehicleCatalog.Types"/>. In the lines' order, then the catalog's, each once.
        /// </summary>
        public static List<TransitVehicleType> BuildsFor(IEnumerable<TransitVehicleType> running)
        {
            var builds = new List<TransitVehicleType>();
            var seen = new HashSet<string>();
            var lines = new HashSet<string>();
            foreach (TransitVehicleType t in TransitVehicleCatalog.Types) seen.Add(t.Id);
            foreach (TransitVehicleType own in running)
            {
                if (own == null || !lines.Add(own.Id)) continue;
                foreach (TransitVehicleType t in TransitVehicleCatalog.ChoicesForLine(own))
                {
                    if (SameTrack(own, t) && seen.Add(t.Id)) builds.Add(t);
                }
            }

            return builds;
        }
    }
}
