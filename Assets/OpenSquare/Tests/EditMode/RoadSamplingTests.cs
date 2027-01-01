using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>Which loads by road are drawn, and for how many each is (#1694, #1949).</summary>
    public class RoadSamplingTests
    {
        static readonly DeliveryVehicle[] s_Kinds = { DeliveryVehicle.Van, DeliveryVehicle.RigidLorry, DeliveryVehicle.ArticulatedLorry, DeliveryVehicle.Motorcycle };

        static int Next(RoadSampling s, DeliveryVehicle kind, int realPerDrawn)
        {
            int standsFor = s.StandsFor(kind, realPerDrawn);
            s.Count(kind, standsFor);
            return standsFor;
        }

        [Test]
        public void WithAllDrivingEachIsDrawnForItself()
        {
            var s = new RoadSampling();
            foreach (DeliveryVehicle kind in s_Kinds)
            {
                for (int i = 0; i < 3; i++) Assert.That(Next(s, kind, 1), Is.EqualTo(1));
                Assert.That(s.Undrawn(kind), Is.Zero);
            }
        }

        [Test]
        public void EveryThirtiethIsDrawnForThirtyOfItsKind()
        {
            var s = new RoadSampling();
            for (int i = 1; i <= 90; i++)
            {
                Assert.That(Next(s, DeliveryVehicle.Van, 30), Is.EqualTo(i % 30 == 0 ? 30 : 0), $"van {i}");
                if (i == 45) Assert.That(Next(s, DeliveryVehicle.RigidLorry, 30), Is.Zero, "lorries have a sum of their own");
            }

            Assert.That(s.Undrawn(DeliveryVehicle.RigidLorry), Is.EqualTo(1));
        }

        [Test]
        public void TheDrawnStandForAllThereWereWhateverThePace()
        {
            var s = new RoadSampling();
            uint random = 7;
            var sent = new long[s_Kinds.Length];
            var stoodFor = new long[s_Kinds.Length];
            int[] paces = { 30, 1, 90, 7, 300, 10 };
            for (int i = 0; i < 10_000; i++)
            {
                random = unchecked(random * 1_103_515_245u + 12_345u);
                int k = (int)((random >> 16) % s_Kinds.Length);
                sent[k]++;
                stoodFor[k] += Next(s, s_Kinds[k], paces[i / 1_700]);
            }

            for (int k = 0; k < s_Kinds.Length; k++) Assert.That(stoodFor[k] + s.Undrawn(s_Kinds[k]), Is.EqualTo(sent[k]), $"{s_Kinds[k]}");
        }

        [Test]
        public void AfterASlowerPaceTheNextStandsForAllThatWait()
        {
            var s = new RoadSampling();
            for (int i = 0; i < 40; i++) Next(s, DeliveryVehicle.Van, 90);
            Assert.That(Next(s, DeliveryVehicle.Van, 1), Is.EqualTo(41));
            Assert.That(Next(s, DeliveryVehicle.Van, 1), Is.EqualTo(1));
        }

        [Test]
        public void OneThatCouldNotSetOffIsNotCounted()
        {
            var s = new RoadSampling();
            Next(s, DeliveryVehicle.Van, 3);
            Next(s, DeliveryVehicle.Van, 3);
            Assert.That(s.StandsFor(DeliveryVehicle.Van, 3), Is.EqualTo(3));
            Assert.That(s.StandsFor(DeliveryVehicle.Van, 3), Is.EqualTo(3), "asked again, it is the same one");
        }

        [Test]
        public void TheSumsAreSaved()
        {
            var s = new RoadSampling();
            for (int i = 0; i < 5; i++) Next(s, DeliveryVehicle.ArticulatedLorry, 30);
            var ms = new MemoryStream();
            s.Write(new BinaryWriter(ms));
            ms.Position = 0;
            var back = new RoadSampling();
            Next(back, DeliveryVehicle.Van, 30); // forgotten
            back.Read(new BinaryReader(ms));
            Assert.That(ms.Position, Is.EqualTo(ms.Length));
            Assert.That(back.Undrawn(DeliveryVehicle.ArticulatedLorry), Is.EqualTo(5));
            Assert.That(back.Undrawn(DeliveryVehicle.Van), Is.Zero);
        }
    }
}
