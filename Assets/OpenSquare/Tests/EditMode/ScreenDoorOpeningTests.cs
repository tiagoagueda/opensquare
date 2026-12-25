using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using Unity.Mathematics;

namespace OpenSquare.Tests.EditMode
{
    /// <summary>Platform screen doors open with the doors of the train at their edge (#1679).</summary>
    public class ScreenDoorOpeningTests
    {
        /// <summary>A 100 m train heading north on x = 0, 20 m below ground.</summary>
        static List<ScreenDoorOpening.Train> Northbound(float doors, sbyte side) => new List<ScreenDoorOpening.Train>
        {
            new ScreenDoorOpening.Train(new float3(0f, -20f, 100f), new float3(0f, -20f, 0f), doors, side),
        };

        [Test]
        public void ASectionBesideTheTrainOpensAsFarAsItsDoors()
        {
            Assert.AreEqual(0.6f, ScreenDoorOpening.Of(new float3(1.6f, -19f, 50f), Northbound(0.6f, 1)), 1e-5f);
            Assert.AreEqual(0f, ScreenDoorOpening.Of(new float3(1.6f, -19f, 50f), Northbound(0f, 1)));
            Assert.AreEqual(0f, ScreenDoorOpening.Of(new float3(1.6f, -19f, 50f), null));
        }

        [Test]
        public void OnlyTheSideTheTrainOpensAt()
        {
            Assert.AreEqual(0f, ScreenDoorOpening.Of(new float3(-1.6f, -19f, 50f), Northbound(1f, 1)));
            Assert.AreEqual(1f, ScreenDoorOpening.Of(new float3(-1.6f, -19f, 50f), Northbound(1f, -1)));
            Assert.AreEqual(1f, ScreenDoorOpening.Of(new float3(-1.6f, -19f, 50f), Northbound(1f, 0)));
        }

        [Test]
        public void TheSideAgreesWithTheVehicles()
        {
            // The same point must be on the same side for the train's own doors and for the screen doors.
            sbyte side = ModelMotion.SideOf(0f, 100f, 0f, 1f, 1.6f, 50f);
            Assert.AreEqual(1f, ScreenDoorOpening.Of(new float3(1.6f, -19f, 50f), Northbound(1f, side)));
        }

        [Test]
        public void BeyondTheTrainAtTheNextTrackAndOnAnotherLevelItStaysShut()
        {
            List<ScreenDoorOpening.Train> train = Northbound(1f, 0);
            Assert.AreEqual(0f, ScreenDoorOpening.Of(new float3(1.6f, -19f, 102f), train), "ahead of the train");
            Assert.AreEqual(0f, ScreenDoorOpening.Of(new float3(1.6f, -19f, -3f), train), "behind it");
            Assert.AreEqual(0f, ScreenDoorOpening.Of(new float3(1.6f, -19f, 99.5f), train), "the opening is only half covered");
            Assert.AreEqual(0f, ScreenDoorOpening.Of(new float3(8f, -19f, 50f), train), "the other edge of an island");
            Assert.AreEqual(0f, ScreenDoorOpening.Of(new float3(1.6f, -10f, 50f), train), "the platform above");
        }
    }
}
