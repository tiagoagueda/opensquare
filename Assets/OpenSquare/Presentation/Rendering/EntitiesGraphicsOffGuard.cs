using Unity.Entities;
using Unity.Rendering;

namespace OpenSquare.Presentation.Rendering
{
    /// <summary>
    /// Takes a disabled <see cref="EntitiesGraphicsSystem"/> out of the world where Entities Graphics cannot run
    /// (no graphics device, <c>-nographics</c> as in CI, or no compute shaders) (issue #1173). There the system returns
    /// early from its creation without making its set of registered assets, yet stays in the world; whenever
    /// Unity collects unused assets the package's roots handler finds it and reads that set, and throws a
    /// NullReferenceException. With the system gone the handler finds nothing. Nothing of ours uses it, and the
    /// package's own users either turn themselves off in the same case or check for a missing system.
    /// It is first taken off <see cref="PresentationSystemGroup"/>'s update list, then destroyed on the next
    /// update, once the group has dropped it; with graphics this guard turns itself off at once.
    /// </summary>
    [UpdateInGroup(typeof(InitializationSystemGroup))]
    public partial class EntitiesGraphicsOffGuard : SystemBase
    {
        EntitiesGraphicsSystem m_Unlisted;

        protected override void OnCreate()
        {
            if (EntitiesGraphicsSystem.EntitiesGraphicsEnabled)
            {
                Enabled = false;
            }
        }

        protected override void OnUpdate()
        {
            if (m_Unlisted != null)
            {
                World.DestroySystemManaged(m_Unlisted);
                m_Unlisted = null;
                Enabled = false;
                return;
            }

            EntitiesGraphicsSystem egs = World.GetExistingSystemManaged<EntitiesGraphicsSystem>();
            if (egs == null)
            {
                Enabled = false;
                return;
            }

            World.GetExistingSystemManaged<PresentationSystemGroup>()?.RemoveSystemFromUpdateList(egs);
            m_Unlisted = egs;
        }
    }
}
