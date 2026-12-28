using OpenSquare.Core.Air;
using OpenSquare.Core.Saving;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// The planes (issue #220): the air traffic's clock, counters and seed;
    /// each airport's runways (the way each is used, the last take-off and
    /// arrival, the noise of its take-offs and landings and what the noise
    /// layer last heard of it); and every plane with its type, airport,
    /// runway, stand, air route, phase, place and speed on the phase's path
    /// and time left parked; since version 5 the diversions, how each plane
    /// flies its approach and the runways' movement logs; since version 6 the
    /// freighters due, the night waves' logs and each plane's class and goods
    /// (<see cref="AirTraffic.Write"/>), then the curfew gate's counts of the
    /// hour (<see cref="CurfewGate.Write"/>). The paths are
    /// derived. A save without the section opens with no planes; airports
    /// then fill their stands as a new one does.
    /// </summary>
    [SaveSection]
    public sealed class AirTrafficSaveSection : SaveSection
    {
        public override string Id => "air.flights";
        public override int Version => AirTraffic.FormatVersion;

        /// <summary>After the transport facilities and the noise; it keeps no entities.</summary>
        public override int Order => 170;

        public override void Write(SaveWriter w)
        {
            AirTrafficSession.Traffic.Write(w.Out);
            AirportNoiseSession.Gate.Write(w.Out);
        }

        public override void Read(SaveReader r)
        {
            AirTrafficSession.Traffic.Read(r.In, r.Version);
            if (r.Version >= 5) AirportNoiseSession.Gate.Read(r.In);
            else AirportNoiseSession.Gate.Clear();
            AirTrafficSession.Loaded();
        }

        public override void ReadMissing(SaveReader r)
        {
            AirTrafficSession.Reset();
        }
    }
}
