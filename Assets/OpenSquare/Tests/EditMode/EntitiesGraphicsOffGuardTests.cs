using NUnit.Framework;
using OpenSquare.Presentation.Rendering;
using Unity.Entities;
using Unity.Rendering;
using UnityEditor;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Without graphics (CI runs with <c>-nographics</c>) a disabled <see cref="EntitiesGraphicsSystem"/> is taken out of
    /// the world, so collecting unused assets no longer throws in the package's roots handler (issue #1173). With
    /// graphics it is left alone.
    /// </summary>
    public class EntitiesGraphicsOffGuardTests
    {
        [Test]
        public void TheDisabledSystemIsTakenOutAndAssetsAreCollectedWithoutAnException()
        {
            var world = new World("Entities Graphics guard test");
            try
            {
                var init = world.GetOrCreateSystemManaged<InitializationSystemGroup>();
                var presentation = world.GetOrCreateSystemManaged<PresentationSystemGroup>();
                presentation.AddSystemToUpdateList(world.GetOrCreateSystemManaged<EntitiesGraphicsSystem>());
                init.AddSystemToUpdateList(world.GetOrCreateSystemManaged<EntitiesGraphicsOffGuard>());

                for (int frame = 0; frame < 3; frame++)
                {
                    init.Update();
                    presentation.Update();
                }

                bool kept = world.GetExistingSystemManaged<EntitiesGraphicsSystem>() != null;
                Assert.That(kept, Is.EqualTo(EntitiesGraphicsSystem.EntitiesGraphicsEnabled),
                    "the system stays only where Entities Graphics runs");

                // The roots handler scans every world; with the disabled system gone this no longer throws.
                EditorUtility.UnloadUnusedAssetsImmediate();
            }
            finally
            {
                world.Dispose();
            }
        }
    }
}
