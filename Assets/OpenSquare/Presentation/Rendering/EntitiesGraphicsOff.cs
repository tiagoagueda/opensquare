using Unity.Entities;
using Unity.Rendering;
using UnityEngine;

namespace OpenSquare.Presentation.Rendering
{
    /// <summary>
    /// Takes a disabled <see cref="EntitiesGraphicsSystem"/> out of a world where Entities Graphics cannot run (no graphics
    /// device, <c>-nographics</c> as in CI, or no compute shaders) (issue #1173). There the system returns early from its
    /// creation without making its set of registered assets, yet stays in the world; whenever Unity collects unused assets
    /// the package's roots handler finds it, reads that set and throws a NullReferenceException. With the system gone the
    /// handler finds nothing. Nothing of ours uses it, and the package's own users either turn themselves off in the same
    /// case or check for a missing system.
    /// A system cannot be destroyed while its world is updating, so this runs between updates: once the default world
    /// exists after the first scene loads, and wherever a world is made again (<c>GameFlow.RecreateWorld</c>).
    /// </summary>
    public static class EntitiesGraphicsOff
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AfterFirstScene() => TakeOut(World.DefaultGameObjectInjectionWorld);

        /// <summary>
        /// Takes the system out of <paramref name="world"/> where Entities Graphics is disabled: off its group's update list,
        /// then destroyed. Does nothing with graphics or without the system. Call it between updates. Whether it took it out.
        /// </summary>
        public static bool TakeOut(World world)
        {
            if (EntitiesGraphicsSystem.EntitiesGraphicsEnabled || world == null || !world.IsCreated) return false;
            EntitiesGraphicsSystem egs = world.GetExistingSystemManaged<EntitiesGraphicsSystem>();
            if (egs == null) return false;
            PresentationSystemGroup group = world.GetExistingSystemManaged<PresentationSystemGroup>();
            if (group != null)
            {
                group.RemoveSystemFromUpdateList(egs);
                group.SortSystems();
            }

            world.DestroySystemManaged(egs);
            return true;
        }
    }
}
