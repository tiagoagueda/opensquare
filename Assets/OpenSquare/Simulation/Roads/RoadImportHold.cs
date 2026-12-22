using OpenSquare.Core;
using Unity.Entities;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// A city import's streets are still coming (issue #1100): set by each
    /// <c>ImportStreetsCommand</c> batch that has more after it, until
    /// <see cref="UntilTick"/>, and taken away by the last one.
    /// </summary>
    public struct RoadImportHold : IComponentData
    {
        /// <summary>The last tick the hold lasts if no batch renews it.</summary>
        public ulong UntilTick;
    }

    /// <summary>
    /// Holds back the work that follows every road edit while a city import is
    /// laying its streets (issue #1100, docs/PERFORMANCE.md). Each batch of
    /// streets is a road edit, and after each one the lane network, the traffic
    /// network, the fire risk and heat island layers of the whole map, the land
    /// values along every road, the road upkeep and the presenters were all
    /// worked out again for the whole city: the import grew as the square of its
    /// streets, and a big map's layers cost seconds a batch from the first street.
    /// While <see cref="Holding"/>, those followers keep what they had and look
    /// again once the last batch is in, so they are worked out once.
    ///
    /// The roads themselves are built exactly as before: nothing the road editor
    /// reads is held. The hold is part of the world (a component set by commands
    /// and the tick it lasts to), so every machine holds over the same ticks. It
    /// ends by itself <see cref="HoldTicks"/> ticks after the last batch that set
    /// it, so an import that stops (its last batch never comes) cannot leave the
    /// city without lanes. It is not saved: a game loaded from a save made during
    /// the import (which does not resume it) has none.
    /// </summary>
    public static class RoadImport
    {
        /// <summary>Ticks a batch holds the followers for when no other batch comes: 30 s at 1x.</summary>
        public const ulong HoldTicks = 900;

        /// <summary>Whether a city import's streets are still coming, so the work that follows road edits waits.</summary>
        public static bool Holding(EntityManager em)
        {
            if (em.World == null || !em.World.IsCreated) return false;
            using EntityQuery holds = em.CreateEntityQuery(ComponentType.ReadOnly<RoadImportHold>());
            if (!holds.TryGetSingleton(out RoadImportHold hold)) return false;
            using EntityQuery clocks = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            return !clocks.TryGetSingleton(out SimClock clock) || clock.Tick <= hold.UntilTick;
        }

        // The world the last hold was set in, for followers that keep no world of their own (the landslide layer).
        static World s_HeldWorld;

        /// <summary>Whether the world the last hold was set in still exists and is held: for followers that keep a map but no world.</summary>
        public static bool HoldingInLastHeldWorld()
        {
            World world = s_HeldWorld;
            return world != null && world.IsCreated && Holding(world.EntityManager);
        }

        /// <summary>Holds the followers from <paramref name="tick"/> for <see cref="HoldTicks"/> more ticks (a batch with more to come).</summary>
        public static void Hold(EntityManager em, ulong tick)
        {
            using EntityQuery holds = em.CreateEntityQuery(ComponentType.ReadWrite<RoadImportHold>());
            var hold = new RoadImportHold { UntilTick = tick + HoldTicks };
            s_HeldWorld = em.World;
            if (holds.TryGetSingletonEntity<RoadImportHold>(out Entity entity))
            {
                em.SetComponentData(entity, hold);
                return;
            }

            entity = em.CreateEntity(typeof(RoadImportHold));
            em.SetName(entity, "RoadImportHold");
            em.SetComponentData(entity, hold);
        }

        /// <summary>Ends the hold (the last batch): the followers look again in this tick.</summary>
        public static void Release(EntityManager em)
        {
            if (s_HeldWorld == em.World) s_HeldWorld = null;
            using EntityQuery holds = em.CreateEntityQuery(ComponentType.ReadOnly<RoadImportHold>());
            if (!holds.IsEmpty) em.DestroyEntity(holds);
        }
    }
}
