using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Undo;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Undo of what the freight tools build (#1363), one of these for each of the eight kinds: a yard's tracks, track roles, a
    /// loading place drawn (one point) or reshaped (two), a store, a gate, a whole ready-made terminal, a terminal's dangerous goods marks (#1695) or its sorting of wagons (#1364). Named by where it stands and
    /// when it was built, never by entity ids.
    /// </summary>
    sealed class FreightUndo : IKeptUndoKind
    {
        const string RefundLine = "refund:transport";

        public UndoKind Kind { get; }

        public FreightUndo(UndoKind kind) => Kind = kind;

        public UndoEntry<UndoBuildCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now)
        {
            (UndoKind kind, float3[] points, long cents, int count) = command switch
            {
                LayYardCommand yard => (UndoKind.YardTracks, yard.UndoPoints, yard.CostCents, yard.UndoPoints.Length / 3),
                SetTrackRoleCommand roles => (UndoKind.TrackRole, roles.UndoPoints, roles.CostCents, roles.UndoPoints.Length / 3),
                DrawLoadingPlaceCommand place => (UndoKind.LoadingPlace, place.UndoPoints, place.CostCents, 1),
                ResizeLoadingPlaceCommand resize => (UndoKind.LoadingPlace, resize.UndoPoints, resize.CostCents, 1),
                PlaceFreightStorageCommand store => (UndoKind.FreightStorage, store.UndoPoints, store.CostCents, 1),
                PlaceTerminalPartCommand part => (UndoKind.TerminalPart, part.UndoPoints, part.CostCents, 1),
                PlaceTerminalPresetCommand preset => (UndoKind.TerminalPreset, preset.UndoPoints, preset.CostCents, preset.Pieces),
                SetDangerousGoodsCommand marks => (UndoKind.DangerousGoodsMark, marks.UndoPoints, 0L, marks.UndoPoints.Length),
                SetWagonSortingCommand sorting => (UndoKind.WagonSorting, sorting.UndoPoints, 0L, 1),
                _ => (default, null, 0L, 0),
            };
            return points == null || points.Length == 0 || kind != Kind ? null
                : new UndoEntry<UndoBuildCommand>(kind, count, now, cents, UndoBuildCommand.ForPlaces(kind, builtMs, builtTick, points));
        }

        /// <summary>A role or a mark given back or a reshape builds; everything else is taken away.</summary>
        public IEnumerable<string> PermissionsIn(UndoBuildCommand undo, EntityManager em)
        {
            bool changes = Kind == UndoKind.TrackRole || Kind == UndoKind.DangerousGoodsMark || Kind == UndoKind.WagonSorting || (Kind == UndoKind.LoadingPlace && undo.Points != null && undo.Points.Length == 2);
            yield return changes ? Permissions.TransportFacilities : Permissions.TransportRemove;
        }

        public IEnumerable<float2> PlacesIn(UndoBuildCommand undo, EntityManager em)
        {
            if (undo.Points == null) yield break;
            foreach (float3 p in undo.Points) yield return p.xz;
        }

        public UndoOutcome Apply(UndoBuildCommand undo, EntityManager em) => Apply(undo, em, null);

        /// <param name="kept">The terminals the part made one (#2123): they are taken apart again with it.</param>
        public UndoOutcome Apply(UndoBuildCommand undo, EntityManager em, byte[] kept)
        {
            UndoOutcome outcome = TakeBack(undo, em);
            if (outcome.Undone > 0 && kept != null) FreightEditor.TakeApart(em, kept);
            return outcome;
        }

        UndoOutcome TakeBack(UndoBuildCommand undo, EntityManager em)
        {
            if (undo.Points == null || undo.Points.Length == 0) return default;
            switch (Kind)
            {
                case UndoKind.YardTracks: return Yard(undo, em);
                case UndoKind.TrackRole: return Roles(undo, em);
                case UndoKind.LoadingPlace: return undo.Points.Length == 2 ? Resize(undo, em) : Place(undo, em);
                case UndoKind.FreightStorage: return Part<FreightStorage>(undo, em);
                case UndoKind.TerminalPart: return Part<TerminalPart>(undo, em);
                case UndoKind.TerminalPreset: return Preset(undo, em);
                case UndoKind.DangerousGoodsMark: return Marks(undo, em);
                case UndoKind.WagonSorting: return Sorting(undo, em);
                default: return default;
            }
        }

        // Its parts first: their track cannot go before them.
        static UndoOutcome Preset(UndoBuildCommand undo, EntityManager em)
        {
            int undone = 0;
            long refund = 0;
            void Take<T>(float3 at) where T : unmanaged, IComponentData
            {
                Entity part = Find<T>(em, at, e => NetworkUndo.BuiltThen(em, e, undo, out _));
                if (part == Entity.Null) return;
                NetworkUndo.BuiltThen(em, part, undo, out NetworkBuilt built);
                FreightEditor.Remove(em, part);
                undone++;
                refund += NetworkUndo.Refund(built, undo.Editor, RefundLine, FreightCharges.Tags);
            }

            foreach (float3 p in undo.Points)
            {
                Take<LoadingPlace>(p);
                Take<FreightStorage>(p);
                Take<TerminalPart>(p);
            }

            UndoOutcome tracks = Yard(undo, em);
            return new UndoOutcome(undone + tracks.Undone, refund + tracks.RefundCents, tracks.Reason);
        }

        static UndoOutcome Yard(UndoBuildCommand undo, EntityManager em)
        {
            int undone = 0;
            long refund = 0;
            string reason = null;
            foreach (float3 p in undo.Points)
            {
                Entity segment = RoadNetworkEditor.FindSegment(em, p, UndoBuildCommand.SearchRadius, out _);
                // Laid by a yard's command then: what the road tool built is the road tool's to undo, and its owner's money.
                if (segment == Entity.Null || FreightBuilds.ChangeAt(em, segment, undo.BuiltMs, laid: true) < 0) continue;
                if (!em.HasComponent<RoadBuilt>(segment) || em.GetComponentData<RoadBuilt>(segment).CalendarMs != undo.BuiltMs) continue;
                string refusal = undo.Editor ? null : Simulation.Utilities.UtilityEditor.RoadRemovalRefusal(SegmentCrossSection.Read(em, segment));
                refusal ??= PlatformGuard.RemovalRefusal(em, segment) ?? FreightGuard.RemovalRefusal(em, segment);
                if (refusal != null)
                {
                    reason ??= refusal;
                    continue;
                }

                long paid = RoadCharges.PaidCents(em, segment);
                if (!RoadNetworkEditor.Bulldoze(em, segment)) continue;
                undone++;
                refund += NetworkUndo.Refund(new NetworkBuilt { CalendarMs = undo.BuiltMs, PaidCents = paid }, undo.Editor, RefundLine, FreightCharges.Tags);
            }

            return new UndoOutcome(undone, refund, reason);
        }

        static UndoOutcome Roles(UndoBuildCommand undo, EntityManager em)
        {
            int undone = 0;
            long refund = 0;
            string reason = null;
            var seen = new HashSet<Entity>();
            foreach (float3 p in undo.Points)
            {
                Entity segment = PlatformBuilds.FindTrack(em, p, UndoBuildCommand.SearchRadius);
                if (segment == Entity.Null || !seen.Add(segment)) continue;
                int index = FreightBuilds.ChangeAt(em, segment, undo.BuiltMs);
                if (index < 0) continue;
                FreightRoleChange change = em.GetBuffer<FreightRoleChange>(segment, true)[index];
                if (!FreightEditor.RestoreRole(em, segment, change.Former, out string refusal))
                {
                    reason ??= refusal;
                    continue;
                }

                em.GetBuffer<FreightRoleChange>(segment).RemoveAt(index);
                undone++;
                refund += NetworkUndo.Refund(new NetworkBuilt { CalendarMs = change.CalendarMs, PaidCents = change.PaidCents }, undo.Editor, RefundLine, FreightCharges.Tags);
            }

            return new UndoOutcome(undone, refund, reason);
        }

        static UndoOutcome Place(UndoBuildCommand undo, EntityManager em)
        {
            Entity place = Find<LoadingPlace>(em, undo.Points[0], e => NetworkUndo.BuiltThen(em, e, undo, out _));
            if (place == Entity.Null) return default;
            NetworkUndo.BuiltThen(em, place, undo, out NetworkBuilt built);
            built.PaidCents = math.max(0L, built.PaidCents - FreightEditor.UndoPlace(em, place));
            return new UndoOutcome(1, NetworkUndo.Refund(built, undo.Editor, RefundLine, FreightCharges.Tags));
        }

        static UndoOutcome Resize(UndoBuildCommand undo, EntityManager em)
        {
            Entity place = Find<LoadingPlace>(em, undo.Points[0], e => FreightBuilds.ResizeAt(em, e, undo.BuiltMs) >= 0);
            if (place == Entity.Null) return default;
            int index = FreightBuilds.ResizeAt(em, place, undo.BuiltMs);
            FreightPlaceResize change = em.GetBuffer<FreightPlaceResize>(place, true)[index];
            if (FreightQueries.RestoreRefusal(em, place, change.Before) is string refusal) return UndoOutcome.Refused(refusal);
            em.GetBuffer<FreightPlaceResize>(place).RemoveAt(index);
            FreightEditor.RestoreSize(em, place, change.Before);
            return new UndoOutcome(1, NetworkUndo.Refund(new NetworkBuilt { CalendarMs = change.CalendarMs, PaidCents = change.PaidCents }, undo.Editor, RefundLine, FreightCharges.Tags));
        }

        // The marks as they were; one put back asks what was built near since.
        static UndoOutcome Marks(UndoBuildCommand undo, EntityManager em)
        {
            int undone = 0;
            string reason = null;
            foreach (float3 at in undo.Points)
            {
                bool Changed(Entity e) => FreightBuilds.MarkAt(em, e, undo.BuiltMs) >= 0;
                Entity part = Nearest(em, at, Find<LoadingPlace>(em, at, Changed), Find<FreightStorage>(em, at, Changed));
                if (part == Entity.Null) continue;
                int index = FreightBuilds.MarkAt(em, part, undo.BuiltMs);
                bool before = (em.GetBuffer<FreightMarkChange>(part, true)[index].Before & PlaceFlags.DangerousGoods) != 0;
                if (before && FreightQueries.MarkBackRefusal(em, part) is string refusal)
                {
                    reason ??= refusal;
                    continue;
                }

                em.GetBuffer<FreightMarkChange>(part).RemoveAt(index);
                FreightEditor.PutDangerousGoods(em, part, before);
                undone++;
            }

            return new UndoOutcome(undone, 0, reason);
        }

        // The terminal is the one changed then whose gate is nearest; of two as near the lower id.
        static UndoOutcome Sorting(UndoBuildCommand undo, EntityManager em)
        {
            Entity terminal = Entity.Null;
            float nearest = float.PositiveInfinity;
            foreach (Entity e in FreightQueries.All<FreightTerminal>(em))
            {
                if (FreightBuilds.SortingAt(em, e, undo.BuiltMs) < 0) continue;
                float off = math.distancesq(FreightQueries.GateOf(em, e).xz, undo.Points[0].xz);
                if (off >= nearest) continue;
                nearest = off;
                terminal = e;
            }

            if (terminal == Entity.Null) return default;
            int index = FreightBuilds.SortingAt(em, terminal, undo.BuiltMs);
            bool before = em.GetBuffer<FreightSortingChange>(terminal, true)[index].Before != 0;
            em.GetBuffer<FreightSortingChange>(terminal).RemoveAt(index);
            FreightEditor.PutSorting(em, terminal, before);
            return new UndoOutcome(1, 0);
        }

        // Of a place and a store that both reach a point, the one whose middle it is.
        static Entity Nearest(EntityManager em, float3 at, Entity place, Entity store) =>
            place == Entity.Null ? store : store == Entity.Null ? place
            : math.distancesq(FreightQueries.Middle(em, place).xz, at.xz) <= math.distancesq(FreightQueries.Middle(em, store).xz, at.xz) ? place : store;

        static UndoOutcome Part<T>(UndoBuildCommand undo, EntityManager em) where T : unmanaged, IComponentData
        {
            Entity part = Find<T>(em, undo.Points[0], e => NetworkUndo.BuiltThen(em, e, undo, out _));
            if (part == Entity.Null) return default;
            NetworkUndo.BuiltThen(em, part, undo, out NetworkBuilt built);
            FreightEditor.Remove(em, part);
            return new UndoOutcome(1, NetworkUndo.Refund(built, undo.Editor, RefundLine, FreightCharges.Tags));
        }

        /// <summary>What stands at a point and passes <paramref name="test"/>, the first in persistent-id order.</summary>
        static Entity Find<T>(EntityManager em, float3 at, System.Func<Entity, bool> test) where T : unmanaged, IComponentData
        {
            var ground = new List<Rect2>();
            foreach (Entity e in FreightQueries.All<T>(em))
            {
                if (!test(e)) continue;
                ground.Clear();
                FreightQueries.Footprint(em, e, ground);
                foreach (Rect2 r in ground)
                {
                    if (HazardZones.Distance(r, at.xz) <= BuildRecords.Reach) return e;
                }
            }

            return Entity.Null;
        }
    }
}
