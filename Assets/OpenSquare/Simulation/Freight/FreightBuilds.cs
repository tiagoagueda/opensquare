using OpenSquare.Core.Freight;
using OpenSquare.Core.Undo;
using Unity.Entities;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// A track's freight role before a change (#1363), kept for its undo: when (the calendar millisecond, as
    /// <see cref="Core.Networks.NetworkBuilt"/>) and what the change cost, on one of its tracks only. Newest last; a few
    /// at most. Not saved: undo lasts a minute and is forgotten on load.
    /// </summary>
    [InternalBufferCapacity(1)]
    public struct FreightRoleChange : IBufferElementData
    {
        public long CalendarMs;
        public long PaidCents;
        public FreightTrackRole Former;

        /// <summary>1: not a change but the yard brush laying the track, paid from the city's transport works: only such a track goes with the yard's undo.</summary>
        public byte Laid;
    }

    /// <summary>A loading place before a change of its size, with what the change cost; kept as <see cref="FreightRoleChange"/> is.</summary>
    [InternalBufferCapacity(0)]
    public struct FreightPlaceResize : IBufferElementData
    {
        public long CalendarMs;
        public long PaidCents;
        public LoadingPlace Before;
    }

    /// <summary>A loading place's or store's marks before its dangerous goods mark was changed (#1695); kept as <see cref="FreightRoleChange"/> is. It costs nothing.</summary>
    [InternalBufferCapacity(0)]
    public struct FreightMarkChange : IBufferElementData
    {
        public long CalendarMs;
        public PlaceFlags Before;
    }

    /// <summary>Whether a terminal sorted wagons before its switch was changed (#1364); kept as <see cref="FreightRoleChange"/> is. It costs nothing.</summary>
    [InternalBufferCapacity(0)]
    public struct FreightSortingChange : IBufferElementData
    {
        public long CalendarMs;
        public byte Before;
    }

    /// <summary>On ordinary track that a loading place made a loading track, and on every piece it is cut into: undoing the place undoes that too. Not saved.</summary>
    public struct FreightRoleFromPlace : IComponentData
    {
        /// <summary>The place's persistent id.</summary>
        public ulong Place;
    }

    /// <summary>On a loading place whose price had its terminal's connection to the line in it: undoing the place takes that back too, when nothing else uses it. Not saved.</summary>
    public struct FreightConnectionFromPlace : IComponentData
    {
        public YardConnection Connection;
    }

    /// <summary>Notes what the freight tools change, for undo.</summary>
    public static class FreightBuilds
    {
        /// <summary>The most changes kept on one track or place.</summary>
        public const int Kept = 8;

        /// <summary>The last change made at a calendar millisecond, or −1; <paramref name="laid"/>: the laying of a yard's track instead.</summary>
        public static int ChangeAt(EntityManager em, Entity segment, long builtMs, bool laid = false)
        {
            if (!em.HasBuffer<FreightRoleChange>(segment)) return -1;
            DynamicBuffer<FreightRoleChange> list = em.GetBuffer<FreightRoleChange>(segment, true);
            for (int i = list.Length - 1; i >= 0; i--)
            {
                if ((list[i].Laid != 0) == laid && BuildRecords.Undoable(list[i].CalendarMs, builtMs)) return i;
            }

            return -1;
        }

        public static int ResizeAt(EntityManager em, Entity place, long builtMs)
        {
            if (!em.HasBuffer<FreightPlaceResize>(place)) return -1;
            DynamicBuffer<FreightPlaceResize> list = em.GetBuffer<FreightPlaceResize>(place, true);
            for (int i = list.Length - 1; i >= 0; i--)
            {
                if (BuildRecords.Undoable(list[i].CalendarMs, builtMs)) return i;
            }

            return -1;
        }

        public static int MarkAt(EntityManager em, Entity part, long builtMs)
        {
            if (!em.HasBuffer<FreightMarkChange>(part)) return -1;
            DynamicBuffer<FreightMarkChange> list = em.GetBuffer<FreightMarkChange>(part, true);
            for (int i = list.Length - 1; i >= 0; i--)
            {
                if (BuildRecords.Undoable(list[i].CalendarMs, builtMs)) return i;
            }

            return -1;
        }

        public static int SortingAt(EntityManager em, Entity terminal, long builtMs)
        {
            if (!em.HasBuffer<FreightSortingChange>(terminal)) return -1;
            DynamicBuffer<FreightSortingChange> list = em.GetBuffer<FreightSortingChange>(terminal, true);
            for (int i = list.Length - 1; i >= 0; i--)
            {
                if (BuildRecords.Undoable(list[i].CalendarMs, builtMs)) return i;
            }

            return -1;
        }

        public static void Note(EntityManager em, Entity terminal, in FreightSortingChange change) => Add(em, terminal, change);

        public static void Note(EntityManager em, Entity part, in FreightMarkChange change) => Add(em, part, change);

        public static void Note(EntityManager em, Entity segment, in FreightRoleChange change) => Add(em, segment, change);

        public static void Note(EntityManager em, Entity place, in FreightPlaceResize resize) => Add(em, place, resize);

        static void Add<T>(EntityManager em, Entity e, in T change) where T : unmanaged, IBufferElementData
        {
            DynamicBuffer<T> list = em.HasBuffer<T>(e) ? em.GetBuffer<T>(e) : em.AddBuffer<T>(e);
            list.Add(change);
            while (list.Length > Kept) list.RemoveAt(0);
        }
    }
}
