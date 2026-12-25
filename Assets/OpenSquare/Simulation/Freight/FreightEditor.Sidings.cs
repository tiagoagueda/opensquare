using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Zoning;
using Unity.Entities;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>What happens to a firm's siding when the building it belongs to is gone (#1363).</summary>
    public static partial class FreightEditor
    {
        /// <summary>
        /// Sidings whose building is gone stay where they are, closed, until a building for firms with goods stands on a lot
        /// under at least half of a place again: then the place is that building's. Of a siding of several places each goes
        /// to the building it lies by, and those by none stay closed. In persistent-id order.
        /// </summary>
        internal static void FollowLots(EntityManager em)
        {
            var sidings = new List<Entity>();
            var ids = new HashSet<long>();
            foreach (Entity e in FreightQueries.All<FreightTerminal>(em))
            {
                long building = em.GetComponentData<FreightTerminal>(e).FirmBuilding;
                if (building == 0) continue;
                sidings.Add(e);
                ids.Add(building);
            }

            if (sidings.Count == 0) return;
            Dictionary<long, Entity> standing = FreightQueries.BuildingsById(em, ids);
            foreach (Entity e in sidings)
            {
                if (!standing.ContainsKey(em.GetComponentData<FreightTerminal>(e).FirmBuilding)) TakeOver(em, e);
            }
        }

        static void TakeOver(EntityManager em, Entity siding)
        {
            FreightTerminal t = em.GetComponentData<FreightTerminal>(siding);
            long gone = t.FirmBuilding, keeps = 0;
            var closed = new List<Entity>();
            var others = new List<(Entity place, long building)>();
            var ground = new List<Rect2>();
            foreach (Entity place in FreightQueries.Of<LoadingPlace>(em, siding))
            {
                ground.Clear();
                FreightQueries.Footprint(em, place, ground);
                long building = (long)PersistentIds.Of(em, FreightQueries.NextLotUnder(em, ground));
                if (building == 0) closed.Add(place);
                else if (building != keeps && (keeps != 0 || FirmsTerminal(em, building) != Entity.Null)) others.Add((place, building));
                else keeps = building;
            }

            if (keeps == 0 && others.Count == 0) return;
            if (keeps != 0)
            {
                // The first building found takes the siding as it is, with its number, its name and what is booked to it.
                t.FirmBuilding = keeps;
                em.SetComponentData(siding, t);
                foreach (Entity place in closed) MoveTo(em, place, gone, t);
            }

            foreach ((Entity place, long building) in others) MoveTo(em, place, building, t);
            Refresh(em, siding);
        }

        /// <summary>Puts a place in the siding of another building, which is made when it has none, with the points to the line and the hours the old one had. It stays where it is when there are too many terminals.</summary>
        static void MoveTo(EntityManager em, Entity place, long building, in FreightTerminal from)
        {
            Entity siding = FirmsTerminal(em, building);
            if (siding == Entity.Null)
            {
                siding = NewTerminal(em, building);
                if (siding == Entity.Null) return;
                FreightTerminal t = em.GetComponentData<FreightTerminal>(siding);
                t.Connection = from.Connection;
                t.OpenMinute = from.OpenMinute;
                t.CloseMinute = from.CloseMinute;
                t.Days = from.Days;
                em.SetComponentData(siding, t);
            }

            LoadingPlace p = em.GetComponentData<LoadingPlace>(place);
            p.Terminal = siding;
            em.SetComponentData(place, p);
            Refresh(em, siding);
        }
    }
}
