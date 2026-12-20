using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>Road lorries' loads (#943, #944): the timber lorries logs go in, and how full a lorry is.</summary>
    public class LorryLoadsTests
    {
        [Test]
        public void LogsGoOnATimberLorryAndOtherGoodsDoNot()
        {
            Assert.That(LorryLoads.TimberAsset(DeliveryVehicle.RigidLorry, CargoClass.Timber), Is.EqualTo(LorryLoads.TimberRigidAsset));
            Assert.That(LorryLoads.TimberAsset(DeliveryVehicle.ArticulatedLorry, CargoClass.Timber), Is.EqualTo(LorryLoads.TimberArticulatedAsset));
            Assert.That(LorryLoads.TimberAsset(DeliveryVehicle.Van, CargoClass.Timber), Is.Null, "a van takes no logs' crane");
            Assert.That(LorryLoads.TimberAsset(DeliveryVehicle.RigidLorry, CargoClass.General), Is.Null);
            Assert.That(LorryLoads.TimberAsset(DeliveryVehicle.ArticulatedLorry, CargoClass.Bulk), Is.Null);
        }

        [Test]
        public void ALorryIsAsFullAsItsPayload()
        {
            long rigid = Deliveries.PayloadKg(DeliveryVehicle.RigidLorry);
            Assert.That(LorryLoads.Share(DeliveryVehicle.RigidLorry, rigid), Is.EqualTo(1f));
            Assert.That(LorryLoads.Share(DeliveryVehicle.RigidLorry, rigid / 2), Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(LorryLoads.Share(DeliveryVehicle.RigidLorry, 0), Is.EqualTo(0f));
            Assert.That(LorryLoads.Share(DeliveryVehicle.RigidLorry, -5), Is.EqualTo(0f));
            Assert.That(LorryLoads.Share(DeliveryVehicle.ArticulatedLorry, rigid * 10), Is.EqualTo(1f), "never more than full");
        }

        [Test]
        public void TheCraneUnfoldsWorksAndFoldsAgain()
        {
            Assert.That(LorryLoads.CraneWork(-0.5f), Is.EqualTo(0f), "before");
            Assert.That(LorryLoads.CraneWork(0f), Is.EqualTo(0f));
            Assert.That(LorryLoads.CraneWork(LorryLoads.CraneEase / 2f), Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(LorryLoads.CraneWork(0.5f), Is.EqualTo(1f));
            Assert.That(LorryLoads.CraneWork(1f - LorryLoads.CraneEase / 2f), Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(LorryLoads.CraneWork(1f), Is.EqualTo(0f), "folded again");
            Assert.That(LorryLoads.CraneWork(1.5f), Is.EqualTo(0f), "after");
        }

        [Test]
        public void TheLogsGoOnWhileTheCraneIsOutAndComeOffWhenUnloading()
        {
            Assert.That(LorryLoads.Handled(0f, false), Is.EqualTo(0f), "empty as the crane unfolds");
            Assert.That(LorryLoads.Handled(LorryLoads.CraneEase, false), Is.EqualTo(0f).Within(1e-5f));
            Assert.That(LorryLoads.Handled(0.5f, false), Is.EqualTo(0.5f).Within(1e-5f), "half way");
            Assert.That(LorryLoads.Handled(1f - LorryLoads.CraneEase, false), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(LorryLoads.Handled(1.5f, false), Is.EqualTo(1f), "full once loaded");
            Assert.That(LorryLoads.Handled(-0.5f, false), Is.EqualTo(0f), "empty before");
            Assert.That(LorryLoads.Handled(0f, true), Is.EqualTo(1f), "unloading: full to start with");
            Assert.That(LorryLoads.Handled(0.5f, true), Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(LorryLoads.Handled(1f, true), Is.EqualTo(0f), "and empty at the end");
            for (float p = 0.1f; p < 1f; p += 0.1f)
            {
                Assert.That(LorryLoads.Handled(p, false), Is.GreaterThanOrEqualTo(LorryLoads.Handled(p - 0.1f, false)), "never fewer logs as it loads");
            }
        }

        [Test]
        public void HowFarThroughTheHandlingItIs()
        {
            Assert.That(LorryLoads.Progress(50, 100, 200), Is.LessThan(0f), "not started");
            Assert.That(LorryLoads.Progress(100, 100, 200), Is.EqualTo(0f));
            Assert.That(LorryLoads.Progress(150, 100, 200), Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(LorryLoads.Progress(200, 100, 200), Is.GreaterThan(1f), "done");
            Assert.That(LorryLoads.Progress(100, 100, 100), Is.GreaterThan(1f), "nothing to do is done");
            Assert.That(LorryLoads.Progress(99, 100, 100), Is.LessThan(0f));
        }
    }
}
