using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Undo;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// What the undo kinds of utilities and transport share (issue #902): the
    /// pieces are named by where they stand and the calendar millisecond they
    /// were built (<see cref="NetworkBuilt"/>), and give back what the city
    /// paid for them, in full, whatever the demolition rules say.
    /// </summary>
    static class NetworkUndo
    {
        /// <summary>The places an undo acts at: its points on the ground.</summary>
        public static IEnumerable<float2> Places(UndoBuildCommand undo)
        {
            foreach (float3 p in undo.Points ?? System.Array.Empty<float3>()) yield return p.xz;
        }

        /// <summary>Whether <paramref name="e"/> was built at the undo's millisecond (an older save's or an import's never was).</summary>
        public static bool BuiltThen(EntityManager em, Entity e, UndoBuildCommand undo, out NetworkBuilt built)
        {
            built = NetworkBuilt.Of(em, e);
            return BuildRecords.Undoable(built.CalendarMs, undo.BuiltMs);
        }

        /// <summary>Gives the city back what it paid, on the budget line <paramref name="line"/>; returns the cents.</summary>
        public static long Refund(NetworkBuilt built, bool editor, string line)
        {
            long cents = BuildRecords.Refund(built.PaidCents, editor);
            if (cents > 0)
            {
                EconomySession.Current?.Budget?.Receive(line, cents);
            }

            return cents;
        }
    }

    /// <summary>Undo of a drawn utility line (<see cref="BuildUtilityLineCommand"/>): the line built then between its two ends, with the poles only it held.</summary>
    sealed class UtilityLineUndo : IUndoKind
    {
        public UndoKind Kind => UndoKind.UtilityLine;

        public UndoEntry<UndoBuildCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now) =>
            command is BuildUtilityLineCommand line && line.Built != Entity.Null && line.UndoPoints.Length == 2
                ? new UndoEntry<UndoBuildCommand>(UndoKind.UtilityLine, 1, now, line.CostCents,
                    UndoBuildCommand.ForPlaces(UndoKind.UtilityLine, builtMs, builtTick, line.UndoPoints))
                : null;

        /// <summary>The line built at the undo's millisecond with these two ends, or Entity.Null.</summary>
        static Entity Find(EntityManager em, UndoBuildCommand undo, out NetworkBuilt built)
        {
            built = NetworkBuilt.Unknown;
            if (undo.Points == null || undo.Points.Length != 2)
            {
                return Entity.Null;
            }

            float3 p = undo.Points[0], q = undo.Points[1];
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityLine>(), ComponentType.ReadOnly<NetworkBuilt>());
            using NativeArray<Entity> lines = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in lines)
            {
                if (!NetworkUndo.BuiltThen(em, e, undo, out NetworkBuilt b)) continue;
                UtilityLine l = em.GetComponentData<UtilityLine>(e);
                if (!em.Exists(l.A) || !em.Exists(l.B)) continue;
                float3 a = em.GetComponentData<UtilityPoint>(l.A).Position, c = em.GetComponentData<UtilityPoint>(l.B).Position;
                if (BuildRecords.SameEnds(a.x, a.z, c.x, c.z, p.x, p.z, q.x, q.z))
                {
                    built = b;
                    return e;
                }
            }

            return Entity.Null;
        }

        public IEnumerable<string> PermissionsIn(UndoBuildCommand undo, EntityManager em)
        {
            // Another level's line needs that level's permission, as a bulldozer there.
            Entity line = Find(em, undo, out _);
            LineType type = line == Entity.Null ? null : UtilityCatalog.Line(em.GetComponentData<UtilityLine>(line).Type.ToString());
            // A regional layer's line is the region's to undo while it is played (issue #1409).
            yield return Transmission.StateOwns(UtilityRules.Current, type) ? Permissions.StateGrid
                : RegionalNetworks.Route(Permissions.UtilitiesRemove, () => type != null && RegionalNetworks.IsRegional(type.Layer));
        }

        public IEnumerable<float2> PlacesIn(UndoBuildCommand undo, EntityManager em) => NetworkUndo.Places(undo);

        public UndoOutcome Apply(UndoBuildCommand undo, EntityManager em)
        {
            Entity line = Find(em, undo, out NetworkBuilt built);
            if (line == Entity.Null || !UtilityEditor.RemoveLine(em, line))
            {
                return default;
            }

            long refund = NetworkUndo.Refund(built, undo.Editor, "refund:utilities");
            GameSession.UtilitySpent -= refund / 100.0;
            return new UndoOutcome(1, refund);
        }
    }

    /// <summary>
    /// Undo of a utility facility (<see cref="PlaceUtilityFacilityCommand"/>):
    /// the facility built then where it stands, with its own points. Refused
    /// while lines join it: they were drawn since, so undo them (or remove
    /// them) first.
    /// </summary>
    sealed class UtilityFacilityUndo : IUndoKind
    {
        public UndoKind Kind => UndoKind.UtilityFacility;

        public UndoEntry<UndoBuildCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now) =>
            command is PlaceUtilityFacilityCommand place && place.Placed != Entity.Null && place.UndoPoints.Length == 1
                ? new UndoEntry<UndoBuildCommand>(UndoKind.UtilityFacility, 1, now, place.CostCents,
                    UndoBuildCommand.ForPlaces(UndoKind.UtilityFacility, builtMs, builtTick, place.UndoPoints))
                : null;

        static Entity Find(EntityManager em, UndoBuildCommand undo, out NetworkBuilt built)
        {
            built = NetworkBuilt.Unknown;
            if (undo.Points == null || undo.Points.Length != 1)
            {
                return Entity.Null;
            }

            float3 p = undo.Points[0];
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityFacility>(), ComponentType.ReadOnly<NetworkBuilt>());
            using NativeArray<Entity> facilities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in facilities)
            {
                if (!NetworkUndo.BuiltThen(em, e, undo, out NetworkBuilt b)) continue;
                float3 at = em.GetComponentData<UtilityFacility>(e).Position;
                if (BuildRecords.Near(at.x, at.z, p.x, p.z))
                {
                    built = b;
                    return e;
                }
            }

            return Entity.Null;
        }

        /// <summary>Whether any line ends at one of the facility's points.</summary>
        static bool LinesJoin(EntityManager em, in UtilityFacility f)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityLine>());
            using NativeArray<UtilityLine> lines = query.ToComponentDataArray<UtilityLine>(Allocator.Temp);
            foreach (UtilityLine l in lines)
            {
                if ((f.PointA != Entity.Null && (l.A == f.PointA || l.B == f.PointA)) || (f.PointB != Entity.Null && (l.A == f.PointB || l.B == f.PointB)))
                {
                    return true;
                }
            }

            return false;
        }

        public IEnumerable<string> PermissionsIn(UndoBuildCommand undo, EntityManager em)
        {
            Entity facility = Find(em, undo, out _);
            FacilityType type = facility == Entity.Null ? null : UtilityCatalog.Facility(em.GetComponentData<UtilityFacility>(facility).Type.ToString());
            yield return Transmission.StateOwns(UtilityRules.Current, type) ? Permissions.StateGrid
                : RegionalNetworks.Route(Permissions.UtilitiesRemove, () => type != null && RegionalNetworks.IsRegional(type.Layer));
        }

        public IEnumerable<float2> PlacesIn(UndoBuildCommand undo, EntityManager em) => NetworkUndo.Places(undo);

        public UndoOutcome Apply(UndoBuildCommand undo, EntityManager em)
        {
            Entity facility = Find(em, undo, out NetworkBuilt built);
            if (facility == Entity.Null)
            {
                return default;
            }

            UtilityFacility f = em.GetComponentData<UtilityFacility>(facility);
            if (LinesJoin(em, f))
            {
                return UndoOutcome.Refused(Translations.Mark("Lines join it now: undo or remove them first."));
            }

            // Removed as the bulldozer does, which takes the facility standing there: make sure it is this one.
            if (UtilityEditor.FindFacility(em, f.Position, 0f) != facility || UtilityEditor.Remove(em, f.Position, 0f, takeStateLines: false) == null)
            {
                return default;
            }

            long refund = NetworkUndo.Refund(built, undo.Editor, "refund:utilities");
            GameSession.UtilitySpent -= refund / 100.0;
            return new UndoOutcome(1, refund);
        }
    }

    /// <summary>
    /// Undo of a car park, depot or stop (<see cref="PlaceTransportFacilityCommand"/>):
    /// the one built then where it stands. Refused while a line runs from or
    /// through it: the line was opened since, so remove it first.
    /// </summary>
    sealed class TransportFacilityUndo : IUndoKind
    {
        public UndoKind Kind => UndoKind.TransportFacility;

        public UndoEntry<UndoBuildCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now) =>
            command is PlaceTransportFacilityCommand place && place.Placed != Entity.Null && place.UndoPoints.Length == 1
                ? new UndoEntry<UndoBuildCommand>(UndoKind.TransportFacility, 1, now, place.CostCents,
                    UndoBuildCommand.ForPlaces(UndoKind.TransportFacility, builtMs, builtTick, place.UndoPoints))
                : null;

        static Entity Find(EntityManager em, UndoBuildCommand undo, out NetworkBuilt built)
        {
            built = NetworkBuilt.Unknown;
            if (undo.Points == null || undo.Points.Length != 1)
            {
                return Entity.Null;
            }

            float3 p = undo.Points[0];
            foreach ((Entity e, TransportFacility f) in TransportEditor.Facilities(em))
            {
                if (NetworkUndo.BuiltThen(em, e, undo, out NetworkBuilt b) && BuildRecords.Near(f.Position.x, f.Position.z, p.x, p.z))
                {
                    built = b;
                    return e;
                }
            }

            return Entity.Null;
        }

        /// <summary>Whether a line starts from it (a depot) or stops at it, either way.</summary>
        internal static bool LinesUse(EntityManager em, Entity facility)
        {
            foreach ((Entity lineEntity, BusLine line) in TransportEditor.Lines(em))
            {
                if (line.Depot == facility) return true;
                if (!em.HasBuffer<BusLineStop>(lineEntity)) continue;
                DynamicBuffer<BusLineStop> stops = em.GetBuffer<BusLineStop>(lineEntity, true);
                for (int i = 0; i < stops.Length; i++)
                {
                    if (stops[i].Stop == facility) return true;
                }

                if (!em.HasBuffer<BusLineReturnStop>(lineEntity)) continue;
                DynamicBuffer<BusLineReturnStop> back = em.GetBuffer<BusLineReturnStop>(lineEntity, true);
                for (int i = 0; i < back.Length; i++)
                {
                    if (back[i].Stop == facility) return true;
                }
            }

            return false;
        }

        public IEnumerable<string> PermissionsIn(UndoBuildCommand undo, EntityManager em)
        {
            // A regional facility is the region's to undo while it is played (issue #1409).
            yield return RegionalNetworks.Route(Permissions.TransportRemove, () =>
            {
                Entity facility = Find(em, undo, out _);
                return facility != Entity.Null &&
                       RegionalNetworks.IsRegional(Core.Transport.TransportCatalog.Type(em.GetComponentData<TransportFacility>(facility).Type.ToString()));
            });
        }

        public IEnumerable<float2> PlacesIn(UndoBuildCommand undo, EntityManager em) => NetworkUndo.Places(undo);

        public UndoOutcome Apply(UndoBuildCommand undo, EntityManager em)
        {
            Entity facility = Find(em, undo, out NetworkBuilt built);
            if (facility == Entity.Null)
            {
                return default;
            }

            if (LinesUse(em, facility))
            {
                return UndoOutcome.Refused(Translations.Mark("A line uses it now: remove the line first."));
            }

            // No line uses it, so this is all the bulldozer would do (TransportEditor.Remove), for this very one.
            TransportEditor.UndoIslandAccess(em, facility); // a stop drawn since as an island: its new crossing too (#1402)
            em.DestroyEntity(facility);
            TransportEditor.Touch(em);
            return new UndoOutcome(1, NetworkUndo.Refund(built, undo.Editor, "refund:transport"));
        }
    }

    /// <summary>
    /// Undo of a transit line (<see cref="AddBusLineCommand"/>, issue #715):
    /// the line, then the stops it brought that no other line uses by now,
    /// with their price. Its vehicles stay in the fleet, idle, as when a line
    /// is closed. The line is known by its number, so the undo needs its
    /// builder's proof (<see cref="UndoLedger"/>).
    /// </summary>
    sealed class TransitLineUndo : IUndoKind
    {
        public UndoKind Kind => UndoKind.TransitLine;

        // A line politics approved, or the AI mayor's, is not taken back like this.
        public UndoEntry<UndoBuildCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now) =>
            command is AddBusLineCommand line && line.Line != Entity.Null && !line.Approved
                ? new UndoEntry<UndoBuildCommand>(UndoKind.TransitLine, 1, now, line.CostCents,
                    UndoBuildCommand.ForTransitLine(builtMs, builtTick, line.Number, line.PlacedStops))
                : null;

        public IEnumerable<string> PermissionsIn(UndoBuildCommand undo, EntityManager em)
        {
            // As the commands that close a line and pull a stop down: the region's on its networks (issue #1408).
            yield return RegionalNetworks.Route(Permissions.TransportLines, () => undo.Ids != null && undo.Ids.Length > 0 && RegionalNetworks.LineIsRegional(em, undo.Ids[0]));
            if (undo.Points != null && undo.Points.Length > 0) yield return RegionalNetworks.Route(Permissions.TransportRemove, () => RegionalNetworks.BusesAreRegional);
        }

        public IEnumerable<float2> PlacesIn(UndoBuildCommand undo, EntityManager em) => NetworkUndo.Places(undo);

        public UndoOutcome Apply(UndoBuildCommand undo, EntityManager em)
        {
            if (undo.Ids == null || undo.Ids.Length != 1 || !TransportEditor.RemoveLine(em, undo.Ids[0]))
            {
                return default;
            }

            long refund = 0;
            foreach (float3 p in undo.Points ?? System.Array.Empty<float3>())
            {
                foreach ((Entity e, TransportFacility f) in TransportEditor.Facilities(em))
                {
                    if (!NetworkUndo.BuiltThen(em, e, undo, out NetworkBuilt built) || !BuildRecords.Near(f.Position.x, f.Position.z, p.x, p.z)) continue;
                    if (TransportFacilityUndo.LinesUse(em, e)) break; // another line calls here since: the stop stays
                    em.DestroyEntity(e);
                    TransportEditor.Touch(em);
                    refund += NetworkUndo.Refund(built, undo.Editor, "refund:transport");
                    break;
                }
            }

            return new UndoOutcome(1, refund);
        }
    }
}
