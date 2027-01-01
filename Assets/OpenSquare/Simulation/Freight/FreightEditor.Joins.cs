using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Saving;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// A part drawn within reach of several terminals makes them one (#2123, <see cref="TerminalJoins"/>), and its undo takes
    /// them apart again. The oldest stays, with its number, name, hours and train; the others' parts, staff and goods, their trains
    /// and lorries, are its own from then on.
    /// </summary>
    public static partial class FreightEditor
    {
        /// <summary>
        /// Builds the trains' lines now and not with the next tick, for terminals whose trains run on under another terminal or
        /// number: a game saved or joined in a pause has only the lines there are, and would lose the trains of those gone. A command
        /// pays first: the lines may want vehicles, which the city buys from what is left.
        /// </summary>
        public static void RunNow(EntityManager em) => em.World?.GetExistingSystemManaged<TransportSystem>()?.RefreshWithRoads();

        static Entity Ran(EntityManager em, Entity part, byte[] joined)
        {
            if (joined != null) RunNow(em);
            return part;
        }

        /// <summary>
        /// Makes terminals one: the first stays, the others go. Where several sort wagons, the one that stays sorts for all, and has
        /// all their wagons and queues. Gives back what <see cref="TakeApart"/> needs; null when there is only one. Once the part
        /// that joins them stands too, <see cref="RunNow"/> follows.
        /// </summary>
        internal static byte[] Join(EntityManager em, List<Entity> terminals)
        {
            if (terminals.Count < 2) return null;
            Entity stays = terminals[0];
            FreightTerminal t = em.GetComponentData<FreightTerminal>(stays);
            var record = new TerminalJoinRecord { Stays = FreightRecords.OfTerminal(em, stays) };
            foreach (Entity part in PartsOf(em, stays)) record.Had.Add(PersistentIds.Of(em, part));
            long key = KeyOf(em, stays);
            var hand = new TerminalHandover(em.World);
            var keys = new List<long>();
            var yards = new List<Entity>();
            for (int i = 1; i < terminals.Count; i++)
            {
                Entity goes = terminals[i];
                FreightTerminal other = em.GetComponentData<FreightTerminal>(goes);
                var gone = new TerminalJoinRecord.Gone { Terminal = FreightRecords.OfTerminal(em, goes) };
                long its = KeyOf(em, goes);
                hand.ShipmentsAt(its, gone.Shipments);
                if (em.HasBuffer<FreightSortingChange>(goes))
                {
                    foreach (FreightSortingChange c in em.GetBuffer<FreightSortingChange>(goes, true)) gone.Switched.Add((c.CalendarMs, c.Before != 0));
                }

                gone.Ramp = hand.MoveRamp(other.Number, t.Number);
                foreach (Entity part in PartsOf(em, goes))
                {
                    gone.Parts.Add(PersistentIds.Of(em, part));
                    PutIn(em, part, stays);
                }

                // No track has two yards (TerminalJoins), so there is never another in the way.
                if (other.Yard != 0) (t.Yard, t.YardTrack, t.YardAt) = (1, other.YardTrack, other.YardAt);
                // One may sort without that: a goods terminal with arrival and departure tracks.
                t.Sorts |= other.Sorts;
                t.Connection = TerminalJoins.Better(t.Connection, other.Connection);
                t.LegacyAccess |= other.LegacyAccess;
                if (other.Facility != Entity.Null && t.Facility == Entity.Null)
                {
                    // Its trains go by the old yard, and its bookings name that gate.
                    (t.Facility, t.GateX, t.GateZ) = (other.Facility, other.GateX, other.GateZ);
                }
                else if (other.Facility != Entity.Null)
                {
                    TransportFacility f = em.GetComponentData<TransportFacility>(other.Facility);
                    (gone.YardType, gone.YardX, gone.YardY, gone.YardZ, gone.YardYaw, gone.YardLevels) = (f.Type.ToString(), f.Position.x, f.Position.y, f.Position.z, f.Yaw, f.Levels);
                    if (em.HasComponent<FreightYardTrack>(other.Facility))
                    {
                        FreightYardTrack track = em.GetComponentData<FreightYardTrack>(other.Facility);
                        (gone.TrackGaugeMm, gone.TrackWired, gone.TrackThirdRail) = (track.GaugeMm, track.Wired, track.ThirdRail);
                    }

                    if (em.HasComponent<FreightYardTrain>(other.Facility))
                    {
                        FreightYardTrain train = em.GetComponentData<FreightYardTrain>(other.Facility);
                        (gone.YardLocomotive, gone.YardWagons) = (train.Locomotive.ToString(), train.Wagons.ToString());
                    }

                    yards.Add(other.Facility);
                }

                gone.Staff = MoveStaff(gone.Terminal.Id, record.Stays.Id, null);
                record.Went.Add(gone);
                keys.Add(its);
                em.DestroyEntity(goes);
            }

            em.SetComponentData(stays, t);
            foreach (Entity yard in yards) TransportEditor.Remove(em, yard);
            long now = KeyOf(em, stays);
            hand.All(key, now);
            foreach (long its in keys) hand.All(its, now);
            FreightQueries.Changed();
            return record.ToBytes();
        }

        /// <summary>
        /// Takes terminals apart that <see cref="Join"/> made one, once the part that did it is gone. Each gets its number back, the parts
        /// it had that still stand, its settings as they were and the goods it had that are still there; what was drawn or booked since stays
        /// with the terminal that stayed. One without any part or yard left does not come back. The sorting goes back to the one
        /// that did it; where the one that stayed did too, or has got parts since, the wagons there and the queue stay with it.
        /// </summary>
        internal static void TakeApart(EntityManager em, byte[] kept)
        {
            TerminalJoinRecord record = TerminalJoinRecord.Of(kept);
            if (record == null) return;
            Entity stayed = FreightQueries.ById<FreightTerminal>(em, (long)record.Stays.Id);
            var hand = new TerminalHandover(em.World);
            // The one that sorted, by its own tracks before one that did by its switch alone; else the yard, for what was switched on since.
            TerminalJoinRecord.Gone sorter = record.Stays.Sorts ? null
                : record.Went.Find(g => g.Terminal.Yard && g.Terminal.Sorts) ?? record.Went.Find(g => g.Terminal.Sorts) ?? record.Went.Find(g => g.Terminal.Yard);
            // What was drawn or joined since may sort there too: then each has a switch of its own, and the wagons stay.
            if (sorter != null && stayed != Entity.Null && PartsOf(em, stayed).Exists(part => Since(em, record, part))) sorter = null;
            foreach (TerminalJoinRecord.Gone gone in record.Went) Apart(em, record, gone, stayed, gone == sorter, hand);
            if (stayed != Entity.Null && em.Exists(stayed))
            {
                FreightTerminal t = em.GetComponentData<FreightTerminal>(stayed);
                YardConnection joined = record.Stays.Connection;
                foreach (TerminalJoinRecord.Gone gone in record.Went) joined = TerminalJoins.Better(joined, gone.Terminal.Connection);
                // One the player has bought since is the player's, and a place beside a track drawn or joined since may have paid for it or need it.
                bool used = PartsOf(em, stayed).Exists(part => Since(em, record, part) && em.HasComponent<LoadingPlace>(part) && em.GetComponentData<LoadingPlace>(part).Host != LoadingHost.Ground);
                if (t.Connection == joined && !used) t.Connection = record.Stays.Connection;
                em.SetComponentData(stayed, t);
                Refresh(em, stayed);
            }

            FreightQueries.Changed();
            RunNow(em);
        }

        // Whether a part came to the terminal after that join.
        static bool Since(EntityManager em, TerminalJoinRecord record, Entity part)
        {
            ulong id = PersistentIds.Of(em, part);
            return !record.Had.Contains(id) && !record.Went.Exists(gone => gone.Parts.Contains(id));
        }

        static void Apart(EntityManager em, TerminalJoinRecord record, TerminalJoinRecord.Gone gone, Entity stayed, bool sorter, TerminalHandover hand)
        {
            var parts = new List<Entity>();
            Entity holder = stayed;
            var ids = new HashSet<ulong>(gone.Parts);
            foreach (Entity part in AllParts(em))
            {
                if (!ids.Contains(PersistentIds.Of(em, part))) continue;
                Entity at = FreightQueries.TerminalOf(em, part);
                // The one that stayed may itself have gone into another since; the parts are there now.
                if (stayed != Entity.Null && at != stayed) continue;
                holder = at;
                parts.Add(part);
            }

            if (holder == Entity.Null || !em.Exists(holder)) return;
            FreightTerminal from = em.GetComponentData<FreightTerminal>(holder);
            FreightTerminalState.Terminal was = gone.Terminal;
            bool yard = was.Yard && from.Yard != 0 && !record.Stays.Yard;
            // In one it was joined to later, nobody knows who sorts there but the yard with a track of its own: the wagons stay.
            if (holder != stayed) sorter = yard;
            Entity again = FreightQueries.ById<FreightTerminal>(em, (long)was.Id);
            if (again == holder || (parts.Count == 0 && !yard)) return;

            long key = KeyOf(em, holder);
            bool ownYard = was.Facility != 0 && from.Facility != Entity.Null && PersistentIds.Of(em, from.Facility) == was.Facility;
            bool anew = again == Entity.Null;
            if (sorter && anew) was.Sorts = from.Sorts != 0;
            if (ownYard)
            {
                // It is free for the one that had it.
                FreightTerminal without = from;
                without.Facility = Entity.Null;
                em.SetComponentData(holder, without);
            }

            if (anew)
            {
                var old = default(TransportFacility);
                if (!string.IsNullOrEmpty(gone.YardType))
                {
                    old.Type.CopyFromTruncated(gone.YardType);
                    (old.Position, old.Yaw, old.Levels) = (new float3(gone.YardX, gone.YardY, gone.YardZ), gone.YardYaw, gone.YardLevels);
                }

                // Its yard as it is found now; without one it is a terminal of parts alone.
                was.Yard = yard;
                was.YardTrack = yard ? PersistentIds.Of(em, from.YardTrack) : 0;
                (was.YardX, was.YardZ) = yard ? (from.YardAt.x, from.YardAt.y) : (0f, 0f);
                if (ownYard) was.LegacyAccess = from.LegacyAccess != 0;
                again = FreightRecords.Again(em, Entity.Null, was, old);
                if (!string.IsNullOrEmpty(gone.YardType)) SetUp(em, em.GetComponentData<FreightTerminal>(again).Facility, gone);
                foreach ((long ms, bool before) in gone.Switched) FreightBuilds.Note(em, again, new FreightSortingChange { CalendarMs = ms, Before = (byte)(before ? 1 : 0) });
            }

            if (yard) (from.Yard, from.YardTrack, from.YardAt) = (0, Entity.Null, float2.zero);
            if (sorter) from.Sorts = 0;
            if (ownYard) from.Facility = Entity.Null;
            if (ownYard || (was.LegacyAccess && !record.Stays.LegacyAccess)) from.LegacyAccess = 0;
            em.SetComponentData(holder, from);
            foreach (Entity part in parts) PutIn(em, part, again);

            long its = KeyOf(em, again), rest = KeyOf(em, holder);
            var had = new HashSet<long>(gone.Shipments);
            if (its != key)
            {
                hand.Some(key, its, had.Contains, sorter);
            }
            else
            {
                // The one that comes back has the key both had: the other goods and trains go.
                hand.Some(key, rest, shipment => !had.Contains(shipment), !sorter);
                hand.Lines(key, rest);
            }

            if (anew) MoveStaff(PersistentIds.Of(em, holder), was.Id, gone.Staff);
            // With a ramp drawn at the other since, nobody knows whose lorries they are: they stay.
            if (gone.Ramp && HasRamp(em, again) && !HasRamp(em, holder)) hand.MoveRamp(from.Number, was.Number);
            Refresh(em, holder);
            Refresh(em, again);
        }

        // The gauge, power and train the player gave an old yard, on that yard built again.
        static void SetUp(EntityManager em, Entity facility, TerminalJoinRecord.Gone gone)
        {
            if (facility == Entity.Null) return;
            if (gone.TrackGaugeMm > 0 && !em.HasComponent<FreightYardTrack>(facility))
            {
                em.AddComponentData(facility, new FreightYardTrack { GaugeMm = gone.TrackGaugeMm, Wired = gone.TrackWired, ThirdRail = gone.TrackThirdRail });
            }

            if (string.IsNullOrEmpty(gone.YardLocomotive) || em.HasComponent<FreightYardTrain>(facility)) return;
            var train = new FreightYardTrain();
            train.Locomotive.CopyFromTruncated(gone.YardLocomotive);
            train.Wagons.CopyFromTruncated(gone.YardWagons);
            em.AddComponentData(facility, train);
        }

        // The people at a terminal's posts work at another's from now on; how many, by skill.
        static int[] MoveStaff(ulong from, ulong to, int[] most) =>
            EconomySession.Current?.MovePublicStaff(TerminalBudget.PostId(from), TerminalBudget.PostId(to), most) ?? System.Array.Empty<int>();

        static bool HasRamp(EntityManager em, Entity terminal) =>
            FreightQueries.Of<LoadingPlace>(em, terminal).Exists(e => em.GetComponentData<LoadingPlace>(e).Kind == LoadingPlaceKind.RollingRoadRamp);

        /// <summary>The key goods and trains know a terminal by, as <see cref="TerminalModel.Key"/>.</summary>
        static long KeyOf(EntityManager em, Entity terminal)
        {
            ulong yard = PersistentIds.Of(em, em.GetComponentData<FreightTerminal>(terminal).Facility);
            return (long)(yard != 0 ? yard : PersistentIds.Of(em, terminal));
        }

        static List<Entity> AllParts(EntityManager em)
        {
            List<Entity> parts = FreightQueries.All<LoadingPlace>(em);
            parts.AddRange(FreightQueries.All<FreightStorage>(em));
            parts.AddRange(FreightQueries.All<TerminalPart>(em));
            return parts;
        }

        static List<Entity> PartsOf(EntityManager em, Entity terminal) => AllParts(em).FindAll(e => FreightQueries.TerminalOf(em, e) == terminal);

        static void PutIn(EntityManager em, Entity part, Entity terminal)
        {
            if (em.HasComponent<LoadingPlace>(part))
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(part);
                p.Terminal = terminal;
                em.SetComponentData(part, p);
            }
            else if (em.HasComponent<FreightStorage>(part))
            {
                FreightStorage s = em.GetComponentData<FreightStorage>(part);
                s.Terminal = terminal;
                em.SetComponentData(part, s);
            }
            else
            {
                TerminalPart g = em.GetComponentData<TerminalPart>(part);
                g.Terminal = terminal;
                em.SetComponentData(part, g);
            }
        }
    }

    /// <summary>Who else knows a terminal by its key or its number (#2123): the goods' book, the lorries, the trains and the lorries' trains. Nobody, in a world without traffic.</summary>
    readonly struct TerminalHandover
    {
        readonly TrafficFreightCarrier m_Carrier;
        readonly BusService m_Trains;
        readonly CarShuttleSystem m_Ramps;

        internal TerminalHandover(World world)
        {
            m_Carrier = world?.GetExistingSystemManaged<TrafficSystem>()?.Freight;
            m_Trains = world?.GetExistingSystemManaged<TransportSystem>()?.Buses;
            m_Ramps = world?.GetExistingSystemManaged<CarShuttleSystem>();
        }

        internal void ShipmentsAt(long key, List<long> into)
        {
            var found = new SortedSet<long>();
            m_Carrier?.ShipmentsAt(key, found);
            foreach (long shipment in found)
            {
                if (into.Count >= TerminalJoinRecord.MaxShipments) return;
                into.Add(shipment);
            }
        }

        internal void All(long from, long to)
        {
            if (from == to) return;
            m_Carrier?.Hand(from, to, null, yard: true);
            Lines(from, to);
        }

        internal void Some(long from, long to, System.Predicate<long> which, bool yard) => m_Carrier?.Hand(from, to, which, yard);

        internal void Lines(long from, long to) => m_Trains?.Hand(from, to);

        /// <summary>Gives the line of a terminal's lorry trains another's number, when that has none: who waits and rides keeps the place. False when nothing was moved.</summary>
        internal bool MoveRamp(int from, int to)
        {
            if (m_Ramps == null) return false;
            int line = FreightRouting.LineOf(from, TerminalServiceKind.RollingRoad), other = FreightRouting.LineOf(to, TerminalServiceKind.RollingRoad);
            return m_Ramps.Renumber(line, other);
        }
    }
}
