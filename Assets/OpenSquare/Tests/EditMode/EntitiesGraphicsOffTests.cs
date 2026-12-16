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
    public class EntitiesGraphicsOffTests
    {
        [Test]
        public void TheDisabledSystemIsTakenOutAndAssetsAreCollectedWithoutAnException()
        {
            var world = new World("Entities Graphics off test");
            try
            {
                var presentation = world.GetOrCreateSystemManaged<PresentationSystemGroup>();
                presentation.AddSystemToUpdateList(world.GetOrCreateSystemManaged<EntitiesGraphicsSystem>());
                presentation.Update();

                bool off = !EntitiesGraphicsSystem.EntitiesGraphicsEnabled;
                Assert.That(EntitiesGraphicsOff.TakeOut(world), Is.EqualTo(off), "taken out only where Entities Graphics cannot run");
                Assert.That(world.GetExistingSystemManaged<EntitiesGraphicsSystem>() == null, Is.EqualTo(off));
                presentation.Update();   // the group no longer updates a destroyed system
                Assert.That(EntitiesGraphicsOff.TakeOut(world), Is.False, "nothing left to take out");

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
