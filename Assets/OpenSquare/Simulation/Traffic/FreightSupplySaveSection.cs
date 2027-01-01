using System.IO;
using OpenSquare.Core.Saving;
using Unity.Entities;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// The lorries that carry several shipments off one train (issue #1694) in saved games: for each its traffic agent and the
    /// shipments besides its own. Since version 2 the vans and lorries straight by road that are not drawn too: how many were left
    /// out, and the loads on their way (TrafficEconomy.Reckoned.cs). Read after the traffic (520), whose lorries they are. A save without it has none.
    /// </summary>
    [SaveSection]
    public sealed class FreightSupplySaveSection : SaveSection
    {
        public override string Id => "freight.supply";
        public override int Version => TrafficFreightCarrier.SupplyVersion;

        /// <summary>After the traffic, the lines in motion, the ships and the air cargo.</summary>
        public override int Order => 535;

        static TrafficFreightCarrier Freight(EntityManager em) => em.World?.GetExistingSystemManaged<TrafficSystem>()?.Freight;

        public override void Write(SaveWriter w)
        {
            TrafficFreightCarrier freight = Freight(w.EntityManager);
            w.Out.Write(freight != null);
            freight?.WriteSupply(w.Out);
        }

        public override void Read(SaveReader r)
        {
            if (!r.In.ReadBoolean()) return;
            TrafficFreightCarrier freight = Freight(r.EntityManager) ?? throw new InvalidDataException("The save has shared lorries, but the game has no traffic.");
            freight.ReadSupply(r.In, r.Version);
        }

        public override void ReadMissing(SaveReader r) => Freight(r.EntityManager)?.ForgetSupply();
    }
}
