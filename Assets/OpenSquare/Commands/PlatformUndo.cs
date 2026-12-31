using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Stations;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Undo of the station tool's platforms (#1389, <see cref="UndoKind.Platform"/>): one per drag. A drawn platform
    /// (<see cref="DrawPlatformCommand"/>; one point, its deck's middle) built then goes, with what was paid back,
    /// unless parts stand on it or link to it now (placed since: remove them first), and the ground its cutting dug is
    /// put back (#1536, <see cref="PlatformCuttings.PutBack"/>). A reshape
    /// (<see cref="ResizePlatformCommand"/>; two points) puts the platform back as it was, with what the change cost.
    /// Named by where it stands and when (<see cref="NetworkBuilt"/>, <see cref="PlatformResize"/>), never by entity ids.
    /// </summary>
    sealed class PlatformUndo : IUndoKind
    {
        public UndoKind Kind => UndoKind.Platform;

        public UndoEntry<UndoBuildCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now)
        {
            switch (command)
            {
                case DrawPlatformCommand draw when draw.Platform != Entity.Null && draw.UndoPoints.Length == 1:
                    return new UndoEntry<UndoBuildCommand>(UndoKind.Platform, 1, now, draw.CostCents,
                        UndoBuildCommand.ForPlaces(UndoKind.Platform, builtMs, builtTick, draw.UndoPoints));
                case DrawIslandCommand island when island.Platform != Entity.Null && island.UndoPoints.Length == 1:
                    // #1397: undone as a drawn platform (its near face); the island goes whole, the track stays moved.
                    return new UndoEntry<UndoBuildCommand>(UndoKind.Platform, 1, now, island.CostCents,
                        UndoBuildCommand.ForPlaces(UndoKind.Platform, builtMs, builtTick, island.UndoPoints));
                case ResizePlatformCommand resize when resize.Platform != Entity.Null && resize.UndoPoints.Length == 2:
                    return new UndoEntry<UndoBuildCommand>(UndoKind.Platform, 1, now, resize.CostCents,
                        UndoBuildCommand.ForPlaces(UndoKind.Platform, builtMs, builtTick, resize.UndoPoints));
                default:
                    return null;
            }
        }

        public IEnumerable<string> PermissionsIn(UndoBuildCommand undo, EntityManager em)
        {
            yield return undo.Points != null && undo.Points.Length == 2 ? Permissions.TransportFacilities : Permissions.TransportRemove;
        }

        public IEnumerable<float2> PlacesIn(UndoBuildCommand undo, EntityManager em)
        {
            if (undo.Points != null && undo.Points.Length > 0) yield return undo.Points[0].xz;
        }

        public UndoOutcome Apply(UndoBuildCommand undo, EntityManager em)
        {
            if (undo.Points == null || undo.Points.Length < 1 || undo.Points.Length > 2) return default;
            return undo.Points.Length == 1 ? UndoDraw(undo, em) : UndoResize(undo, em);
        }

        static UndoOutcome UndoDraw(UndoBuildCommand undo, EntityManager em)
        {
            Entity platform = Find(em, undo.Points[0], e => NetworkUndo.BuiltThen(em, e, undo, out _));
            if (platform == Entity.Null) return default;
            if (PartsUse(em, platform) || PartsUse(em, IslandFaces.Other(em, platform))) return UndoOutcome.Refused(Translations.Mark("Parts stand on it now: remove them first."));
            if (LinePlatforms.RemovalRefusal(em, platform) is string lines) return UndoOutcome.Refused(lines);
            NetworkUndo.BuiltThen(em, platform, undo, out NetworkBuilt built);
            Entity otherFace = IslandFaces.Other(em, platform);
            if (otherFace != Entity.Null) PlatformCuttings.PutBack(em, otherFace, 0);   // #1609: an island's other face dug after this one
            PlatformCuttings.PutBack(em, platform, 0);   // #1536: before the platform goes, which keeps what it dug
            StationEditor.RemovePlatform(em, platform);
            return new UndoOutcome(1, NetworkUndo.Refund(built, undo.Editor, "refund:transport", ProjectTags.ForTransport(Core.Transport.TransportFacilityKind.RailStation)));
        }

        static UndoOutcome UndoResize(UndoBuildCommand undo, EntityManager em)
        {
            int index = -1;
            Entity platform = Find(em, undo.Points[0], e => (index = ResizeAt(em, e, undo.BuiltMs)) >= 0);
            if (platform == Entity.Null || index < 0) return default;
            DynamicBuffer<PlatformResize> list = em.GetBuffer<PlatformResize>(platform);
            PlatformResize before = list[index];
            list.RemoveAt(index);
            PlatformCuttings.PutBack(em, platform, before.Step, only: true);   // #1536: and what carried it then
            if (before.Carried) em.SetComponentData(platform, before.Structure);
            else em.RemoveComponent<PlatformStructure>(platform);
            StationEditor.Reshape(em, platform, before.From, before.To, before.Width, before.EndWidth);
            long refund = NetworkUndo.Refund(new NetworkBuilt { CalendarMs = before.CalendarMs, PaidCents = before.PaidCents }, undo.Editor, "refund:transport", ProjectTags.ForTransport(Core.Transport.TransportFacilityKind.RailStation));
            if (before.PaidCents > 0)
            {
                Platform p = em.GetComponentData<Platform>(platform);
                p.CostCents = math.max(0L, p.CostCents - before.PaidCents);
                em.SetComponentData(platform, p);
            }

            return new UndoOutcome(1, refund);
        }

        /// <summary>The newest resize of <paramref name="platform"/> made at <paramref name="builtMs"/>, or −1.</summary>
        static int ResizeAt(EntityManager em, Entity platform, long builtMs)
        {
            if (!em.HasBuffer<PlatformResize>(platform)) return -1;
            DynamicBuffer<PlatformResize> list = em.GetBuffer<PlatformResize>(platform, true);
            for (int i = list.Length - 1; i >= 0; i--)
            {
                if (BuildRecords.Undoable(list[i].CalendarMs, builtMs)) return i;
            }

            return -1;
        }

        /// <summary>The platform whose deck holds or nearly holds <paramref name="point"/> and passes <paramref name="test"/>, in persistent-id order.</summary>
        static Entity Find(EntityManager em, float3 point, System.Func<Entity, bool> test)
        {
            foreach (Entity p in StationQueries.Platforms(em))
            {
                List<float2> outline = StationQueries.Outline(em, p);
                if (outline.Count < 3) continue;
                bool near = Core.Transit.PlatformGeometry.Inside(outline, point.xz);
                for (int i = 0; !near && i < outline.Count; i++)
                {
                    near = Core.Transit.PlatformGeometry.PointSegment(point.xz, outline[i], outline[(i + 1) % outline.Count]) <= BuildRecords.Reach;
                }

                if (near && test(p)) return p;
            }

            return Entity.Null;
        }

        /// <summary>Whether a part stands on the platform or links to it.</summary>
        static bool PartsUse(EntityManager em, Entity platform)
        {
            if (platform == Entity.Null) return false;
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<StationPart>());
            using NativeArray<Entity> parts = q.ToEntityArray(Allocator.Temp);
            foreach (Entity part in parts)
            {
                if (em.GetComponentData<StationPart>(part).Platform == platform) return true;
                if (StationEditor.LinksOf(em, part).Contains(platform)) return true;
            }

            return false;
        }
    }
}
