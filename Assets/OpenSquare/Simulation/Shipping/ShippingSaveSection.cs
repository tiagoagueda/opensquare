using OpenSquare.Core.Saving;
using Unity.Entities;

namespace OpenSquare.Simulation.Shipping
{
    /// <summary>
    /// The water network's additions in the game and the boats on the water
    /// (issue #214, <see cref="ShippingSession"/>): the nodes and lanes
    /// facilities added (<see cref="Core.Shipping.WaterwayNetwork.WriteAdded"/>,
    /// as a length-prefixed block), then every boat with its route
    /// (<see cref="Core.Shipping.BoatTraffic.Write"/>); from version 2 (issue
    /// #842) the canal locks' state (<see cref="CanalLockSession.Write"/>);
    /// from version 3 the locks' entities for the damage model, with their
    /// persistent ids (<see cref="CanalLockSession.WriteSites"/>; an older
    /// save makes them anew, without damage records); from version 4 (issue
    /// #955) the ferry lines' vessels that are boats
    /// (<see cref="Core.Transit.FerryBoats.Write"/>; an older save puts them on
    /// the water where the timetable has them). Cargo ships' boats are boats
    /// like any (their fleet, freight.sea, keeps which is whose).
    /// The map's own network and the bridges over it are rebuilt, never
    /// saved. A save without this section opens with no boats.
    /// </summary>
    [SaveSection]
    public sealed class ShippingSaveSection : SaveSection
    {
        public override string Id => "shipping.boats";
        public override int Version => 4;

        /// <summary>After the roads (whose bridges boats pass under) and the transport facilities (160), so the ports reading after it find the boats.</summary>
        public override int Order => 175;

        /// <summary>The canal locks' entities (#842), so their damage records keep their ids.</summary>
        public override ComponentType[] OwnedComponents => new[] { ComponentType.ReadOnly<CanalLockSite>() };

        public override void Write(SaveWriter w)
        {
            ShippingSession.Write(w.Out);
            CanalLockSession.Write(w.Out);
            CanalLockSession.WriteSites(w);
            FleetBoats.Ferries.Write(w.Out);
        }

        public override void Read(SaveReader r)
        {
            // Ferries sail as boats of their own types (#955): known before the boats are read.
            Core.Transit.FerryBoats.RegisterTypes(Core.Transit.FerryCatalog.Types);
            ShippingSession.Read(r.In, out int dropped);
            if (r.Version >= 2) CanalLockSession.Read(r.In);
            else CanalLockSession.ReadNone();
            if (r.Version >= 3) CanalLockSession.ReadSites(r);
            if (r.Version >= 4) FleetBoats.Ferries.Read(r.In);
            else FleetBoats.Ferries.Clear();
            if (dropped > 0)
            {
                r.Warnings?.Add($"{dropped} boat(s) of types this game does not have were left out.");
            }
        }

        public override void ReadMissing(SaveReader r)
        {
            ShippingSession.Reset();
            CanalLockSession.ReadNone();
            FleetBoats.Ferries.Clear();
        }
    }
}
