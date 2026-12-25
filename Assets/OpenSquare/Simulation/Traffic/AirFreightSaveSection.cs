using OpenSquare.Core.Saving;
using Unity.Entities;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// Air cargo in saved games (issue #1421): what each airport's sheds took
    /// today and did, the goods waiting for a plane, aboard each plane and just
    /// off one, and those on lorries to the truck docks
    /// (<see cref="Core.Transit.AirFreightBook.Write"/>). Read after the
    /// airports (164), the planes (170), the economy (400) and the traffic
    /// (520), whose vans and lorries the lorries are. A save without it opens
    /// with nothing in the air: its shipments by air are on the carrier's own
    /// list, by estimate, and arrive as they would have.
    /// </summary>
    [SaveSection]
    public sealed class AirFreightSaveSection : SaveSection
    {
        public override string Id => "freight.air";
        public override int Version => Core.Transit.AirFreightBook.SaveVersion;

        /// <summary>After the traffic, the lines in motion, the ships and the traffic holds.</summary>
        public override int Order => 534;

        public override void Write(SaveWriter w)
        {
            TrafficFreightCarrier freight = w.EntityManager.World?.GetExistingSystemManaged<TrafficSystem>()?.Freight;
            w.Out.Write(freight != null);
            freight?.WriteAir(w.Out);
        }

        public override void Read(SaveReader r)
        {
            TrafficSystem traffic = r.EntityManager.World?.GetExistingSystemManaged<TrafficSystem>();
            traffic?.PlugInAirCargo();
            if (!r.In.ReadBoolean()) return;
            if (traffic?.Freight != null) traffic.Freight.ReadAir(r.In);
            else new Core.Transit.AirFreightBook().Read(r.In);
        }

        /// <summary>An older save: nothing in the air, and the planes ask this city's book from the first tick on.</summary>
        public override void ReadMissing(SaveReader r)
        {
            TrafficSystem traffic = r.EntityManager.World?.GetExistingSystemManaged<TrafficSystem>();
            traffic?.Freight?.Air.Clear();
            traffic?.PlugInAirCargo();
        }
    }
}
