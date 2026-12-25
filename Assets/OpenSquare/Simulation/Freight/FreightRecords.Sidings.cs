using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>Puts back a firm's siding the way things are now (#1363): the building, or the siding it was part of, may have changed since.</summary>
    public static partial class FreightRecords
    {
        /// <summary>The building whose siding a removed place is when it comes back: its own while that stands, else the one there now, whose the record becomes. Null for a public place, and when no building is there.</summary>
        static Entity LotFor(EntityManager em, in FreightTerminalState.Place p, ref FreightTerminalState.Terminal t)
        {
            if ((p.Flags & PlaceFlags.FirmOwned) == 0) return Entity.Null;
            Entity building = FreightQueries.BuildingById(em, (long)t.FirmBuilding);
            if (building != Entity.Null) return building;
            PlatformTrack track = TrackOf(em, p, out _);
            if (track == null) return Entity.Null;
            var ground = new List<Rect2>();
            FreightQueries.Strip(track, p.From, p.To, p.Side, p.Width, ground);
            building = FreightQueries.NextLotUnder(em, ground);
            if (building != Entity.Null) t.FirmBuilding = PersistentIds.Of(em, building);
            return building;
        }

        /// <summary>Adds the lots the firms' places of a record would take when they come back.</summary>
        static void AddLots(EntityManager em, FreightTerminalState record, List<float2> points)
        {
            foreach (FreightTerminalState.Place p in record.Places)
            {
                if ((p.Flags & PlaceFlags.FirmOwned) == 0) continue;
                foreach (FreightTerminalState.Terminal its in record.Terminals)
                {
                    if (its.Id != p.Terminal) continue;
                    FreightTerminalState.Terminal t = its;
                    Entity lot = LotFor(em, p, ref t);
                    if (lot != Entity.Null) points.AddRange(FreightQueries.PlacesOf(em.GetComponentData<Building>(lot).Plot));
                    break;
                }
            }
        }

        /// <summary>The siding of the record's building to put a place in; null when it has to be built again under its own number. A new one when the old was taken over by another building meanwhile.</summary>
        static Entity SidingFor(EntityManager em, Entity terminal, in FreightTerminalState.Terminal t)
        {
            long building = (long)t.FirmBuilding;
            if (terminal != Entity.Null && em.GetComponentData<FreightTerminal>(terminal).FirmBuilding == building) return terminal;
            Entity its = FreightEditor.FirmsTerminal(em, building);
            if (its != Entity.Null || terminal == Entity.Null) return its;
            its = FreightEditor.NewTerminal(em, building);
            return its != Entity.Null ? its : terminal;
        }
    }
}
