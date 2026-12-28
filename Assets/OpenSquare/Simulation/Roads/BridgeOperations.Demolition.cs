using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Terrain;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>Taking bridges down (#1765).</summary>
    public static partial class BridgeOperations
    {
        /// <summary>One segment's part of a bridge by itself; null when it is on none.</summary>
        public static Piece PieceOf(EntityManager em, Entity segment)
        {
            foreach (Piece p in Pieces(em, building: true))
            {
                if (p.Segment == segment) return p;
            }

            return null;
        }

        /// <summary>Whether a segment's bridge is being taken down.</summary>
        public static bool ComingDown(EntityManager em, Entity segment) =>
            em.HasComponent<RoadWorks>(segment) && em.GetComponentData<RoadWorks>(segment).Kind == RoadWorksKind.BridgeDemolition;

        /// <summary>Why a segment cannot be removed for its bridge, in English, or null: another deck stands on it, or it is being taken down already.</summary>
        public static string RemovalRefusal(EntityManager em, Entity segment)
        {
            if (segment == Entity.Null || !em.Exists(segment) || !IsBridged(em, segment)) return null;
            if (ComingDown(em, segment)) return Translations.Mark("This bridge is being taken down already.");
            foreach (Entity deck in DecksOn(em, segment))
            {
                if (!ComingDown(em, deck)) return Translations.Mark("This bridge carries another deck. Remove that deck first.");
            }

            return null;
        }

        /// <summary>The second decks a segment's structure carries, in persistent-id order.</summary>
        public static List<Entity> DecksOn(EntityManager em, Entity segment)
        {
            var on = new List<Entity>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<SharedStructure>());
            using NativeArray<Entity> decks = query.ToEntityArray(Allocator.Temp);
            foreach (Entity deck in decks)
            {
                if (em.GetComponentData<SharedStructure>(deck).Host == segment) on.Add(deck);
            }

            on.Sort((a, b) => RoadNetworkEditor.CompareOrder(em, a, b));
            return on;
        }

        /// <summary>
        /// Closes a segment and takes its bridge down over <paramref name="days"/>; the road goes when they are over
        /// (<see cref="TakeDown"/>). False, and nothing changes, when that takes no time.
        /// </summary>
        public static bool StartDemolition(EntityManager em, Entity segment, int days)
        {
            RoadWorksSystem.Schedule(em, TerraformContext.Game, days, out _, out int takes);
            if (takes <= 0) return false;
            if (em.HasComponent<RoadWorks>(segment)) em.RemoveComponent<RoadWorks>(segment); // whatever was being done to it stops
            RoadWorksSystem.Start(em, segment, RoadWorksKind.BridgeDemolition, takes, phased: false, TerraformContext.Game);
            if (!BridgeUpkeepSession.TryGet(segment, out BridgeCell c)) c = BridgeCell.New(Today(em));
            c.Works = BridgeWorksKind.Demolition;
            BridgeUpkeepSession.Put(segment, c);
            BridgeUpkeepSession.Version++;
            RoadNetworkEditor.Touch(em, em.GetComponentData<RoadSegment>(segment).Start);
            return true;
        }

        /// <summary>Removes the segments whose bridges are down, and any second deck coming down with them.</summary>
        public static void TakeDown(EntityManager em, List<Entity> segments, long nowMs)
        {
            float3? at = null;
            foreach (Entity e in segments)
            {
                if (!em.Exists(e)) continue; // it went with the deck under it
                at ??= em.GetComponentData<RoadSegment>(e).Curve.Position(0.5f);
                foreach (Entity deck in DecksOn(em, e)) RoadNetworkEditor.Bulldoze(em, deck);
                RoadNetworkEditor.Bulldoze(em, e);
            }

            if (at == null || nowMs <= 0) return;
            NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Info, Translations.T("Bridge taken down"),
                Translations.T("The works are done and the bridge is gone."), at);
        }

        /// <summary>Ends the works a second deck put on the bridge that carries it at <paramref name="startMs"/>, when that deck is undone.</summary>
        public static void EndDeckWorks(EntityManager em, Entity carrier, long startMs)
        {
            if (carrier == Entity.Null || !em.Exists(carrier) || !em.HasComponent<RoadWorks>(carrier)) return;
            RoadWorks works = em.GetComponentData<RoadWorks>(carrier);
            if (works.Kind != RoadWorksKind.BridgeWidening || works.StartMs != startMs) return;
            em.RemoveComponent<RoadWorks>(carrier);
            RoadNetworkEditor.Touch(em, em.GetComponentData<RoadSegment>(carrier).Start);
        }

        /// <summary>Forgets that a segment's deck was once built wider: the price of that came back (an undo).</summary>
        public static void ForgetWidth(Entity segment)
        {
            if (!BridgeUpkeepSession.TryGet(segment, out BridgeCell c) || c.BuiltWidth <= 0f) return;
            c.BuiltWidth = 0f;
            BridgeUpkeepSession.Put(segment, c);
        }
    }
}
