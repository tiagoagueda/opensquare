using System.Collections.Generic;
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
    /// them apart again. The oldest stays, with its number, name, hours, train and staff; the others' parts and goods, their trains
    /// and lorries, are its own from then on.
    /// </summary>
    public static partial class FreightEditor
    {
        /// <summary>Makes terminals one: the first stays, the others go. Gives back what <see cref="TakeApart"/> needs; null when there is only one.</summary>
        internal static byte[] Join(EntityManager em, List<Entity> terminals)
        {
            if (terminals.Count < 2) return null;
            Entity stays = terminals[0];
            FreightTerminal t = em.GetComponentData<FreightTerminal>(stays);
            var record = new TerminalJoinRecord { Stays = FreightRecords.OfTerminal(em, stays) };
            long key = KeyOf(em, stays);
            var hand = new TerminalHandover(em.World);
            var keys = new List<(long key, bool yard)>();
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
                bool yard = other.Yard != 0;
                if (yard)
                {
                    (t.Yard, t.YardTrack, t.YardAt) = (1, other.YardTrack, other.YardAt);
                    t.Sorts |= other.Sorts;
                }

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
                    yards.Add(other.Facility);
                }

                record.Went.Add(gone);
                keys.Add((its, yard));
                em.DestroyEntity(goes);
            }

            em.SetComponentData(stays, t);
            foreach (Entity yard in yards) TransportEditor.Remove(em, yard);
            long now = KeyOf(em, stays);
            hand.All(key, now, record.Stays.Yard);
            foreach ((long its, bool yard) in keys) hand.All(its, now, yard);
            FreightQueries.Changed();
            return record.ToBytes();
        }

        /// <summary>
        /// Takes terminals apart that <see cref="Join"/> made one, once the part that did it is gone. Each gets its number back, the parts
        /// it had that still stand, its settings as they were and the goods it had that are still there; what was drawn or booked since stays
        /// with the terminal that stayed. One without any part or yard left does not come back.
        /// </summary>
        internal static void TakeApart(EntityManager em, byte[] kept)
        {
            TerminalJoinRecord record = TerminalJoinRecord.Of(kept);
            if (record == null) return;
            Entity stayed = FreightQueries.ById<FreightTerminal>(em, (long)record.Stays.Id);
            var hand = new TerminalHandover(em.World);
            foreach (TerminalJoinRecord.Gone gone in record.Went) Apart(em, record, gone, stayed, hand);
            if (stayed != Entity.Null && em.Exists(stayed))
            {
                FreightTerminal t = em.GetComponentData<FreightTerminal>(stayed);
                YardConnection joined = record.Stays.Connection;
                foreach (TerminalJoinRecord.Gone gone in record.Went) joined = TerminalJoins.Better(joined, gone.Terminal.Connection);
                // One the player has bought since is the player's.
                if (t.Connection == joined) t.Connection = record.Stays.Connection;
                em.SetComponentData(stayed, t);
                Refresh(em, stayed);
            }

            FreightQueries.Changed();
        }

        static void Apart(EntityManager em, TerminalJoinRecord record, TerminalJoinRecord.Gone gone, Entity stayed, TerminalHandover hand)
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
            Entity again = FreightQueries.ById<FreightTerminal>(em, (long)was.Id);
            if (again == holder || (parts.Count == 0 && !yard)) return;

            long key = KeyOf(em, holder);
            bool ownYard = was.Facility != 0 && from.Facility != Entity.Null && PersistentIds.Of(em, from.Facility) == was.Facility;
            if (again == Entity.Null)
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
                if (yard) was.Sorts = from.Sorts != 0;
                if (ownYard) was.LegacyAccess = from.LegacyAccess != 0;
                again = FreightRecords.Again(em, Entity.Null, was, old);
                foreach ((long ms, bool before) in gone.Switched) FreightBuilds.Note(em, again, new FreightSortingChange { CalendarMs = ms, Before = (byte)(before ? 1 : 0) });
            }

            if (yard)
            {
                (from.Yard, from.YardTrack, from.YardAt) = (0, Entity.Null, float2.zero);
                from.Sorts = (byte)(record.Stays.Sorts ? 1 : 0);
            }

            if (ownYard) from.Facility = Entity.Null;
            if (ownYard || (was.LegacyAccess && !record.Stays.LegacyAccess)) from.LegacyAccess = 0;
            em.SetComponentData(holder, from);
            foreach (Entity part in parts) PutIn(em, part, again);

            long its = KeyOf(em, again), rest = KeyOf(em, holder);
            var had = new HashSet<long>(gone.Shipments);
            if (its != key)
            {
                hand.Some(key, its, had.Contains, yard);
                hand.LinesBack(its, key);
            }
            else
            {
                // The one that comes back has the key both had: the other goods and trains go.
                hand.Some(key, rest, shipment => !had.Contains(shipment), from.Yard != 0);
                if (!hand.LinesBack(rest, key)) hand.Lines(key, rest);
            }

            if (gone.Ramp) hand.MoveRamp(from.Number, was.Number);
            Refresh(em, holder);
            Refresh(em, again);
        }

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

        internal void All(long from, long to, bool yard)
        {
            if (from == to) return;
            m_Carrier?.Hand(from, to, null, yard);
            Lines(from, to);
        }

        internal void Some(long from, long to, System.Predicate<long> which, bool yard) => m_Carrier?.Hand(from, to, which, yard);

        internal void Lines(long from, long to) => m_Trains?.Hand(from, to);

        /// <summary>The trains of two terminals joined while the game was paused are still their own; false when they run together by now.</summary>
        internal bool LinesBack(long from, long to) => m_Trains != null && m_Trains.Unhand(from, to);

        /// <summary>Gives the line of a terminal's lorry trains another's number, when that has none: who waits and rides keeps the place. False when nothing was moved.</summary>
        internal bool MoveRamp(int from, int to)
        {
            if (m_Ramps == null) return false;
            int line = FreightRouting.LineOf(from, TerminalServiceKind.RollingRoad), other = FreightRouting.LineOf(to, TerminalServiceKind.RollingRoad);
            return m_Ramps.Renumber(line, other);
        }
    }
}
