using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// Sorting yards (#1364): tracks that make one get a terminal of their own, so that it has a card, staff and a switch. A yard has no
    /// part: it is found by one of its tracks, and goes with the last of them.
    /// </summary>
    public static partial class FreightEditor
    {
        /// <summary>How far from where a yard's track was another of its tracks is looked for once it is gone, metres: across the widest yard laid in one drag.</summary>
        const float YardReach = 100f;

        /// <summary>
        /// After an edit of the tracks: each yard is found by a track that is still there, or goes; and tracks that make a yard
        /// of nobody (<see cref="YardTracks.NewYards"/>) get a terminal. It sorts from the start, but for the yards of a save from before (<see cref="FreightNumbers.OldYards"/>).
        /// </summary>
        public static void FollowYards(EntityManager em)
        {
            bool old = FreightNumbers.OldYards(em);
            if (old) FreightNumbers.Set(em, FreightNumbers.PeekNext(em), false);
            List<Entity> yards = FreightQueries.All<FreightTerminal>(em).FindAll(e => em.GetComponentData<FreightTerminal>(e).Yard != 0);
            List<Entity> tracks = FreightQueries.All<FreightTrack>(em);
            if (yards.Count == 0 && !tracks.Exists(e => em.GetComponentData<FreightTrack>(e).Role == FreightTrackRole.Arrival)) return;

            foreach (Entity yard in yards) FollowYard(em, yard, tracks);
            YardTracks all = FreightQueries.TracksFrom(em);
            foreach (long arrival in all.NewYards(FreightQueries.OwnTracks(em, all)))
            {
                Entity terminal = NewTerminal(em, 0);
                if (terminal == Entity.Null) return;
                FreightTerminal t = em.GetComponentData<FreightTerminal>(terminal);
                t.Yard = 1;
                t.Sorts = (byte)(old ? 0 : 1);
                em.SetComponentData(terminal, t);
                FindBy(em, terminal, FreightQueries.ById<FreightTrack>(em, arrival));
            }
        }

        /// <summary>Gives the yards of an old save their terminals before an edit, or the edit's own yard would count as one of them. Nothing in any other city.</summary>
        internal static void FollowOldYards(EntityManager em)
        {
            if (FreightNumbers.OldYards(em)) FollowYards(em);
        }

        static void FollowYard(EntityManager em, Entity yard, List<Entity> tracks)
        {
            FreightTerminal t = em.GetComponentData<FreightTerminal>(yard);
            if (YardTracks.IsSorting(FreightQueries.RoleOf(em, t.YardTrack)))
            {
                if (!math.all(MiddleOf(em, t.YardTrack) == t.YardAt)) FindBy(em, yard, t.YardTrack);
                return;
            }

            // Cut, joined, taken up or put to another use: the nearest of its other tracks, none that another terminal has.
            YardTracks all = FreightQueries.TracksFrom(em);
            var taken = new HashSet<long>();
            foreach (KeyValuePair<int, List<long>> own in FreightQueries.OwnTracks(em, all)) taken.UnionWith(own.Value);
            Entity nearest = Entity.Null;
            float least = YardReach;
            foreach (Entity e in tracks)
            {
                if (!YardTracks.IsSorting(FreightQueries.RoleOf(em, e)) || taken.Contains((long)PersistentIds.Of(em, e))) continue;
                Bezier3 curve = em.GetComponentData<RoadSegment>(e).Curve;
                float off = math.distance(curve.Position(curve.ClosestT(new float3(t.YardAt.x, 0f, t.YardAt.y))).xz, t.YardAt);
                if (off > least || (off == least && nearest != Entity.Null)) continue;
                least = off;
                nearest = e;
            }

            if (nearest != Entity.Null)
            {
                FindBy(em, yard, nearest);
                return;
            }

            t.Yard = 0;
            t.YardTrack = Entity.Null;
            t.YardAt = float2.zero;
            em.SetComponentData(yard, t);
            Refresh(em, yard);
        }

        static void FindBy(EntityManager em, Entity yard, Entity track)
        {
            FreightTerminal t = em.GetComponentData<FreightTerminal>(yard);
            t.YardTrack = track;
            t.YardAt = MiddleOf(em, track);
            em.SetComponentData(yard, t);
            Refresh(em, yard);
        }

        static float2 MiddleOf(EntityManager em, Entity track) => Round(em.GetComponentData<RoadSegment>(track).Curve.Position(0.5f).xz);

        /// <summary>
        /// Switches the sorting of wagons at a terminal on or off, and notes how it was for undo; false when nothing changed, with
        /// the reason when its tracks cannot sort. Off always works.
        /// </summary>
        public static bool SetSorting(EntityManager em, Entity terminal, bool sorts, out string reason)
        {
            reason = null;
            bool before = em.GetComponentData<FreightTerminal>(terminal).Sorts != 0;
            if (before == sorts) return false;
            if (sorts && (!FreightQueries.TryModel(em, terminal, out TerminalModel model) || !model.CanSort))
            {
                reason = TerminalModel.NoSorting;
                return false;
            }

            PutSorting(em, terminal, sorts);
            FreightBuilds.Note(em, terminal, new FreightSortingChange { CalendarMs = Stations.PlatformBuilds.CalendarMs(em), Before = (byte)(before ? 1 : 0) });
            return true;
        }

        /// <summary>The same, unchecked and not noted.</summary>
        internal static void PutSorting(EntityManager em, Entity terminal, bool sorts)
        {
            FreightTerminal t = em.GetComponentData<FreightTerminal>(terminal);
            t.Sorts = (byte)(sorts ? 1 : 0);
            em.SetComponentData(terminal, t);
            FreightQueries.Changed();
        }
    }
}
