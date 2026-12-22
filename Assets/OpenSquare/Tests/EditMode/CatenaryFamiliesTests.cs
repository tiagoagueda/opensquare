using NUnit.Framework;
using OpenSquare.Core.Rail;

namespace OpenSquare.Tests
{
    /// <summary>The catenary mast family a power system gets (#967).</summary>
    public class CatenaryFamiliesTests
    {
        [Test]
        public void FamilyFollowsThePowerSystem()
        {
            Assert.AreEqual(CatenaryFamily.Ac50Hz, CatenaryFamilies.Of(PowerSystem.Ac25kV50Hz));
            Assert.AreEqual(CatenaryFamily.Ac16Hz7, CatenaryFamilies.Of(PowerSystem.Ac15kV16Hz7));
            Assert.AreEqual(CatenaryFamily.Dc3kV, CatenaryFamilies.Of(PowerSystem.Dc3kV));
            Assert.AreEqual(CatenaryFamily.Dc1500V, CatenaryFamilies.Of(PowerSystem.Dc1500V));
            Assert.AreEqual(CatenaryFamily.Dc1500V, CatenaryFamilies.Of(PowerSystem.Dc750V));
            Assert.AreEqual(CatenaryFamily.Ac50Hz, CatenaryFamilies.Of(default), "no power system: the default family");
        }

        [Test]
        public void TheOriginalFamilyKeepsTheOriginalModelIds()
        {
            Assert.AreEqual("core.europe-catenary/rail-cantilever-mast", CatenaryFamilies.ModelId(CatenaryFamily.Ac50Hz, CatenaryPart.Cantilever));
            Assert.AreEqual("core.europe-catenary/dc-3kv-rail-tension-mast", CatenaryFamilies.ModelId(CatenaryFamily.Dc3kV, CatenaryPart.Tension));
        }

        [Test]
        public void AMissingFamilyModelFallsBackToTheOriginal()
        {
            Assert.AreEqual("core.europe-catenary/rail-portal-2-track", CatenaryFamilies.Resolve(CatenaryFamily.Dc3kV, CatenaryPart.Portal2, _ => false));
            Assert.AreEqual("core.europe-catenary/dc-3kv-rail-portal-2-track", CatenaryFamilies.Resolve(CatenaryFamily.Dc3kV, CatenaryPart.Portal2, id => id.Contains("dc-3kv")));
        }

        [Test]
        public void EveryFamilyAndPartHasADistinctModelId()
        {
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (CatenaryFamily f in System.Enum.GetValues(typeof(CatenaryFamily)))
                foreach (CatenaryPart p in System.Enum.GetValues(typeof(CatenaryPart)))
                    Assert.IsTrue(seen.Add(CatenaryFamilies.ModelId(f, p)));
        }
    }
}
