using NUnit.Framework;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Tests
{
    /// <summary>The one check the placement commands make for a Career unlock (#914, decision 9).</summary>
    public class FeatureGateTests
    {
        [Test]
        public void EveryCareerTransportFeatureNamesTheFeatureItsEditorChecks()
        {
            Assert.That(Features.Ferry, Is.EqualTo(FerryEditor.Feature));
            Assert.That(Features.CableCar, Is.EqualTo(RopewayEditor.Feature));
            Assert.That(Features.Monorail, Is.EqualTo(MonorailEditor.Feature));
            foreach (string f in new[] { Features.Metro, Features.Monorail, Features.Airport, Features.Ferry, Features.CableCar, Features.Port })
            {
                Assert.That(CareerMilestones.PopulationFor(f), Is.GreaterThan(0), f);
            }
        }

        [Test]
        public void TheGateRefusesALockedFeatureWithItsReasonAndNeverInTheEditor()
        {
            using var world = new World("FeatureGateTests");
            EntityManager em = world.EntityManager;
            Entity e = RulesStateAccess.GetOrCreate(em);
            em.SetComponentData(e, new RulesState { Mode = UnlockMode.CareerUnlocks });
            foreach (string f in CareerMilestones.LockedAtStart())
            {
                em.GetBuffer<LockedFeature>(e).Add(new LockedFeature { Id = new FixedString64Bytes(f) });
            }

            Assert.That(FeatureGate.Refusal(em, Features.Airport, false), Does.Contain("residents"));
            Assert.That(FeatureGate.Refusal(em, Features.Port, true), Is.Null, "the scenario editor builds anything");
            Assert.That(FeatureGate.Refusal(em, Features.Water, false), Is.Null, "the basics are open");
            em.GetBuffer<UnlockedFeature>(e).Add(new UnlockedFeature { Id = new FixedString64Bytes(Features.Ferry) });
            Assert.That(FeatureGate.Refusal(em, Features.Ferry, false), Is.Null, "an opened step lets it through");
        }
    }
}
