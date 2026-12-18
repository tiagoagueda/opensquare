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
    }
}
