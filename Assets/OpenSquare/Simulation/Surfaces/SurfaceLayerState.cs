using OpenSquare.Core.Surfaces;
using Unity.Entities;

namespace OpenSquare.Simulation.Surfaces
{
    /// <summary>The world's surface layer (issues #701 and #702; docs/SURFACES.md), on one entity nothing refers to.</summary>
    public sealed class SurfaceLayerState : IComponentData
    {
        public readonly SurfaceLayer Layer = new SurfaceLayer();

        /// <summary>This world's layer, made empty on first use (commands and loads).</summary>
        public static SurfaceLayer Of(EntityManager em)
        {
            SurfaceLayer there = Find(em);
            if (there != null) return there;
            Entity e = em.CreateEntity();
            em.SetName(e, "Surface layer"); // i18n-ignore: entity name for the debugger
            var state = new SurfaceLayerState();
            em.AddComponentData(e, state);
            return state.Layer;
        }

        /// <summary>This world's layer, or null before anything is painted (readers never make it).</summary>
        public static SurfaceLayer Find(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(typeof(SurfaceLayerState));
            return q.IsEmpty ? null : em.GetComponentData<SurfaceLayerState>(q.GetSingletonEntity()).Layer;
        }
    }
}
