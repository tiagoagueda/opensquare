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

        [Test]
        public void AKindsRuleChoosesTheFamilyOverThePowerSystem()
        {
            Assert.AreEqual(CatenaryFamily.Dc3kV, CatenaryFamilies.For(PowerSystem.Dc3kV, null), "no rule: the power system's");
            Assert.AreEqual(CatenaryFamily.UsBridge, CatenaryFamilies.For(PowerSystem.Ac25kV50Hz, CatenaryFamily.UsBridge), "the US bridges only by a rule");
        }

        [Test]
        public void FamilyWordsReadBack()
        {
            foreach (CatenaryFamily f in System.Enum.GetValues(typeof(CatenaryFamily)))
            {
                Assert.IsTrue(CatenaryFamilies.TryParse(CatenaryFamilies.Word(f), out CatenaryFamily back));
                Assert.AreEqual(f, back);
            }

            Assert.IsTrue(CatenaryFamilies.TryParse("US-Bridge", out CatenaryFamily us));
            Assert.AreEqual(CatenaryFamily.UsBridge, us);
            Assert.IsFalse(CatenaryFamilies.TryParse("pantograph", out _));
        }

        [Test]
        public void BeamPortalFamiliesHangTwoTracksFromAPortal()
        {
            Assert.IsTrue(CatenaryFamilies.PrefersPortal(CatenaryFamily.Dc1500V));
            Assert.IsTrue(CatenaryFamilies.PrefersPortal(CatenaryFamily.UsBridge));
            Assert.IsFalse(CatenaryFamilies.PrefersPortal(CatenaryFamily.Ac50Hz));
            Assert.IsFalse(CatenaryFamilies.PrefersPortal(CatenaryFamily.Ac16Hz7));
        }

        [Test]
        public void AComposedPresetCarriesItsKindsFamily()
        {
            RailRules rules = RailRules.Default();
            RailCrossSection plain = RailPresets.Compose(RailKind.Commuter, 2, Electrification.Overhead, rules, power: PowerSystem.Dc3kV);
            Assert.AreEqual(CatenaryFamily.Dc3kV, plain.MastFamily);
            rules.Kind(RailKind.Commuter).Catenary = CatenaryFamily.UsBridge;
            RailCrossSection us = RailPresets.Compose(RailKind.Commuter, 2, Electrification.Overhead, rules, power: PowerSystem.Dc3kV);
            Assert.AreEqual(CatenaryFamily.UsBridge, us.MastFamily);
        }
    }
}
