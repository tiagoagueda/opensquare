using OpenSquare.Core.Undo;
using Unity.Entities;

namespace OpenSquare.Core.Networks
{
    /// <summary>
    /// When a utility line or facility, a stop, a depot or a car park was
    /// built and what the city paid for it (issue #902), as <c>RoadBuilt</c>
    /// for roads: undo (issue #484) takes back only what was built at the
    /// calendar millisecond it names and gives the price back. Put on by the
    /// player's build commands; what was built otherwise (an import, a
    /// landmark's pipe bridge, an old save) has none, or loads with
    /// <see cref="BuildRecords.Unknown"/>, and cannot be undone. Saved by
    /// utilities.networks and transport.facilities.
    /// </summary>
    public struct NetworkBuilt : IComponentData
    {
        /// <summary>Calendar time it was built, ms; <see cref="BuildRecords.Unknown"/> when not known.</summary>
        public long CalendarMs;

        /// <summary>What the city paid for it, cents (0 when the state, a concessionaire or the editor paid); <see cref="BuildRecords.Unknown"/> when not known.</summary>
        public long PaidCents;

        /// <summary>Not known: saved before the record was kept.</summary>
        public static NetworkBuilt Unknown => new NetworkBuilt { CalendarMs = BuildRecords.Unknown, PaidCents = BuildRecords.Unknown };

        /// <summary>The record of <paramref name="e"/>, or <see cref="Unknown"/>.</summary>
        public static NetworkBuilt Of(EntityManager em, Entity e) =>
            e != Entity.Null && em.Exists(e) && em.HasComponent<NetworkBuilt>(e) ? em.GetComponentData<NetworkBuilt>(e) : Unknown;

        /// <summary>Notes that <paramref name="e"/> was built now (the game's calendar) for <paramref name="paidCents"/>. Without a clock nothing is noted.</summary>
        public static void Stamp(EntityManager em, Entity e, long paidCents)
        {
            if (e == Entity.Null || !em.Exists(e))
            {
                return;
            }

            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            if (q.CalculateEntityCount() != 1)
            {
                return;
            }

            var record = new NetworkBuilt { CalendarMs = q.GetSingleton<SimClock>().CalendarMs, PaidCents = paidCents < 0 ? 0 : paidCents };
            if (em.HasComponent<NetworkBuilt>(e))
            {
                em.SetComponentData(e, record);
            }
            else
            {
                em.AddComponentData(e, record);
            }
        }

        /// <summary>Writes the record of <paramref name="e"/> (or Unknown) for a save section.</summary>
        public static void Write(System.IO.BinaryWriter o, EntityManager em, Entity e)
        {
            NetworkBuilt b = Of(em, e);
            o.Write(b.CalendarMs);
            o.Write(b.PaidCents);
        }

        /// <summary>Reads a record written by <see cref="Write"/> and puts it on <paramref name="e"/> when known.</summary>
        public static void Read(System.IO.BinaryReader i, EntityManager em, Entity e)
        {
            var b = new NetworkBuilt { CalendarMs = i.ReadInt64(), PaidCents = i.ReadInt64() };
            if (b.CalendarMs != BuildRecords.Unknown)
            {
                em.AddComponentData(e, b);
            }
        }
    }
}
