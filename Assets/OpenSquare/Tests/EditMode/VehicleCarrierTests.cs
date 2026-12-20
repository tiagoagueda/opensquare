using System;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The Channel Tunnel's rolling stock (#1196): parts hinged across (<c>hinge-x±NN</c>) and
    /// along (<c>hinge-zNN</c>) a vehicle that turn while it loads, props that come down
    /// (<c>door-y</c>), and a passenger train's vehicle carriers showing the vehicles aboard by
    /// its occupancy, driven off and on carrier by carrier at a stop (<see cref="CarrierLoads"/>).
    /// </summary>
    public class VehicleCarrierTests
    {
        const float Eps = 1e-4f;

        [Test]
        public void HingesAreFoundByNameWithTheirAngle()
        {
            Assert.That(ModelMotion.FromNodeName("hinge-x+90"), Is.EqualTo(PartMotion.HingeX));
            Assert.That(ModelMotion.FromNodeName("hinge-x-75"), Is.EqualTo(PartMotion.HingeX));
            Assert.That(ModelMotion.FromNodeName("Hinge-X+90.001"), Is.EqualTo(PartMotion.HingeX), "case and Blender's duplicates");
            Assert.That(ModelMotion.FromNodeName("hinge-z90"), Is.EqualTo(PartMotion.HingeZ));
            Assert.That(ModelMotion.FromNodeName("hinge-z90_left"), Is.EqualTo(PartMotion.HingeZ));

            Assert.That(ModelMotion.HingeDegrees("hinge-x+90"), Is.EqualTo(90f));
            Assert.That(ModelMotion.HingeDegrees("hinge-x-75"), Is.EqualTo(-75f));
            Assert.That(ModelMotion.HingeDegrees("hinge-x75"), Is.EqualTo(75f), "no sign: positive");
            Assert.That(ModelMotion.HingeDegrees("hinge-x+90.001"), Is.EqualTo(90f), "the suffix is not a decimal");
            Assert.That(ModelMotion.HingeDegrees("hinge-x-75-2"), Is.EqualTo(-75f));
            Assert.That(ModelMotion.HingeDegrees(" hinge-z90 "), Is.EqualTo(90f));
            Assert.That(ModelMotion.HingeDegrees("hinge-z-120"), Is.EqualTo(-120f));
            Assert.That(ModelMotion.HingeDegrees("hinge-x+360"), Is.EqualTo(360f));
        }

        [TestCase("hinge-x")]
        [TestCase("hinge-x+")]
        [TestCase("hinge-x.001")]
        [TestCase("hinge-x+0")]
        [TestCase("hinge-x+361")]
        [TestCase("hinge-x+1000")]
        [TestCase("hinge-x+90deg")]
        [TestCase("hinge-y+90")]
        [TestCase("hinge")]
        [TestCase("hinge-z")]
        [TestCase("hinged-x+90")]
        public void AHingeWithNoGoodAngleDoesNotMove(string name)
        {
            Assert.That(ModelMotion.FromNodeName(name), Is.EqualTo(PartMotion.None), name);
            Assert.That(ModelMotion.HingeDegrees(name), Is.EqualTo(0f), name);
        }

        [Test]
        public void HingeX_TurnsWithTheDoorsWhicheverSideThePlatformIs()
        {
            Assert.That(ModelMotion.HingeTurn(PartMotion.HingeX, 90f, 1f, 0f, 0), Is.EqualTo(0f), "doors shut");
            Assert.That(ModelMotion.HingeTurn(PartMotion.HingeX, 90f, 1f, 0.5f, 0), Is.EqualTo(45f).Within(Eps));
            Assert.That(ModelMotion.HingeTurn(PartMotion.HingeX, 90f, 1f, 1f, 0), Is.EqualTo(90f).Within(Eps));
            Assert.That(ModelMotion.HingeTurn(PartMotion.HingeX, -75f, 1f, 0.5f, 0), Is.EqualTo(-37.5f).Within(Eps));
            Assert.That(ModelMotion.HingeTurn(PartMotion.HingeX, 90f, 1f, 1f, -1), Is.EqualTo(90f).Within(Eps), "the platform on the other side");
            Assert.That(ModelMotion.HingeTurn(PartMotion.HingeX, 90f, -1f, 1f, 1), Is.EqualTo(90f).Within(Eps));
            Assert.That(ModelMotion.HingeTurn(PartMotion.HingeX, 90f, 1f, 1.5f, 0), Is.EqualTo(90f).Within(Eps), "no further than fully open");

            // +90 lays a plate standing up (+Y) down along +Z: right-handed about +X.
            (float y, float z) = ModelMotion.TurnAboutX(1f, 0f, 0f, 0f, ModelMotion.HingeTurn(PartMotion.HingeX, 90f, 0f, 1f, 0));
            Assert.That(y, Is.EqualTo(0f).Within(Eps));
            Assert.That(z, Is.EqualTo(1f).Within(Eps));
        }

        [Test]
        public void HingeZ_SwingsOutwardOnThePlatformSideOnly()
        {
            // As the game draws it, +X is the vehicle's right.
            float right = ModelMotion.HingeTurn(PartMotion.HingeZ, 90f, 1.4f, 1f, 0);
            float left = ModelMotion.HingeTurn(PartMotion.HingeZ, 90f, -1.4f, 1f, 0);
            Assert.That(right, Is.EqualTo(-90f).Within(Eps));
            Assert.That(left, Is.EqualTo(90f).Within(Eps));
            // A plate standing up on its hinge lies down outward: its top goes to +X on the right, -X on the left.
            Assert.That(TurnAboutZ(0f, 1f, right).x, Is.EqualTo(1f).Within(Eps));
            Assert.That(TurnAboutZ(0f, 1f, left).x, Is.EqualTo(-1f).Within(Eps));
            Assert.That(TurnAboutZ(0f, 1f, right).y, Is.EqualTo(0f).Within(Eps));

            Assert.That(ModelMotion.HingeTurn(PartMotion.HingeZ, 90f, 1.4f, 0f, 0), Is.EqualTo(0f), "doors shut");
            Assert.That(ModelMotion.HingeTurn(PartMotion.HingeZ, 90f, 1.4f, 0.5f, 0), Is.EqualTo(-45f).Within(Eps));
            Assert.That(ModelMotion.HingeTurn(PartMotion.HingeZ, 90f, -1.4f, 0.5f, 0), Is.EqualTo(45f).Within(Eps));

            // Only on the platform side.
            Assert.That(ModelMotion.HingeTurn(PartMotion.HingeZ, 90f, 1.4f, 1f, 1), Is.EqualTo(-90f).Within(Eps));
            Assert.That(ModelMotion.HingeTurn(PartMotion.HingeZ, 90f, 1.4f, 1f, -1), Is.EqualTo(0f), "the platform on the left");
            Assert.That(ModelMotion.HingeTurn(PartMotion.HingeZ, 90f, -1.4f, 1f, -1), Is.EqualTo(90f).Within(Eps));
            Assert.That(ModelMotion.HingeTurn(PartMotion.HingeZ, 90f, -1.4f, 1f, 1), Is.EqualTo(0f), "the platform on the right");

            // A negative angle turns its top inward: a flap hanging down (-Y) swings out and up.
            float hanging = ModelMotion.HingeTurn(PartMotion.HingeZ, -90f, 1.4f, 1f, 0);
            Assert.That(TurnAboutZ(0f, -1f, hanging).x, Is.EqualTo(1f).Within(Eps));
        }

        [Test]
        public void DoorMinusY_LowersItsOwnHeightBothSides()
        {
            Assert.That(ModelMotion.FromNodeName("door-y"), Is.EqualTo(PartMotion.DoorMinusY));
            Assert.That(ModelMotion.FromNodeName("door-y.003"), Is.EqualTo(PartMotion.DoorMinusY));
            Assert.That(ModelMotion.FromNodeName("door+y"), Is.EqualTo(PartMotion.DoorPlusY), "the bay door is still a bay door");
            Assert.That(ModelMotion.FromNodeName("door-z"), Is.EqualTo(PartMotion.DoorMinusZ));

            Assert.That(ModelMotion.LiftBy(PartMotion.DoorMinusY, 0.6f, 0f), Is.EqualTo(0f));
            Assert.That(ModelMotion.LiftBy(PartMotion.DoorMinusY, 0.6f, 0.5f), Is.EqualTo(-0.3f).Within(Eps));
            Assert.That(ModelMotion.LiftBy(PartMotion.DoorMinusY, 0.6f, 1f), Is.EqualTo(-0.6f).Within(Eps));
            Assert.That(ModelMotion.LiftBy(PartMotion.DoorPlusY, 3f, 0.5f), Is.EqualTo(1.5f).Within(Eps), "the mirror of door+y");
            Assert.That(ModelMotion.LiftBy(PartMotion.HingeX, 3f, 1f), Is.EqualTo(0f));
        }

        [Test]
        public void NewMotionsAreAppendedAndLeanWithTheBody()
        {
            // Appended after the load parts, so the ranges of lamps, pantographs and limbs are as they were.
            Assert.That((byte)PartMotion.HingeX, Is.GreaterThan((byte)PartMotion.Load));
            Assert.That((byte)PartMotion.HingeZ, Is.GreaterThan((byte)PartMotion.Load));
            Assert.That((byte)PartMotion.DoorMinusY, Is.GreaterThan((byte)PartMotion.Load));
            foreach (PartMotion m in new[] { PartMotion.HingeX, PartMotion.HingeZ, PartMotion.DoorMinusY })
            {
                Assert.That(ModelMotion.IsLamp(m), Is.False, m.ToString());
                Assert.That(ModelMotion.IsPantograph(m), Is.False, m.ToString());
                Assert.That(ModelMotion.IsPantographArm(m), Is.False, m.ToString());
                Assert.That(ModelMotion.Swings(m), Is.False, m.ToString());
                Assert.That(ModelMotion.IsMirror(m), Is.False, m.ToString());
                Assert.That(ModelMotion.LeansWithBody(m), Is.True, "body parts lean with a tilting body: " + m);
            }
        }

        [Test]
        public void OccupancyIsPassengersOutOfCapacity()
        {
            Assert.That(CarrierLoads.Share(300, 600), Is.EqualTo(0.5f));
            Assert.That(CarrierLoads.Share(0, 600), Is.EqualTo(0f));
            Assert.That(CarrierLoads.Share(700, 600), Is.EqualTo(1f), "crush loaded: full");
            Assert.That(CarrierLoads.Share(10, 0), Is.EqualTo(0f), "no capacity");
        }

        [Test]
        public void RunningCarriersFillFromTheFront()
        {
            Assert.That(Loads(0.5f, 4, float.NaN), Is.EqualTo(new[] { 1f, 1f, 0f, 0f }));
            Assert.That(Loads(0.625f, 4, float.NaN), Is.EqualTo(new[] { 1f, 1f, 0.5f, 0f }).Within(Eps));
            Assert.That(Loads(1f, 4, float.NaN), Is.EqualTo(new[] { 1f, 1f, 1f, 1f }));
            Assert.That(Loads(0f, 4, float.NaN), Is.EqualTo(new[] { 0f, 0f, 0f, 0f }));
            Assert.That(CarrierLoads.Holding(0.625f, 4), Is.EqualTo(3));
            Assert.That(CarrierLoads.Holding(0.5f, 4), Is.EqualTo(2));
            Assert.That(CarrierLoads.Holding(0f, 4), Is.EqualTo(0));
        }

        [Test]
        public void AtAStopVehiclesDriveOffThenOnFrontFirst()
        {
            // Half full on four carriers: the first two hold vehicles.
            Assert.That(Loads(0.5f, 4, 0f), Is.EqualTo(new[] { 1f, 1f, 0f, 0f }), "as it pulls in");
            // First half: the front carrier empties first, each over its share of the half.
            Assert.That(Loads(0.5f, 4, 0.125f), Is.EqualTo(new[] { 0.5f, 1f, 0f, 0f }).Within(Eps));
            Assert.That(Loads(0.5f, 4, 0.25f), Is.EqualTo(new[] { 0f, 1f, 0f, 0f }).Within(Eps));
            Assert.That(Loads(0.5f, 4, 0.375f), Is.EqualTo(new[] { 0f, 0.5f, 0f, 0f }).Within(Eps));
            Assert.That(Loads(0.5f, 4, 0.5f), Is.EqualTo(new[] { 0f, 0f, 0f, 0f }).Within(Eps), "all off at half time");
            // Second half: the front carrier fills first, to the share aboard and no more.
            Assert.That(Loads(0.5f, 4, 0.625f), Is.EqualTo(new[] { 0.5f, 0f, 0f, 0f }).Within(Eps));
            Assert.That(Loads(0.5f, 4, 0.75f), Is.EqualTo(new[] { 1f, 0f, 0f, 0f }).Within(Eps));
            Assert.That(Loads(0.5f, 4, 0.875f), Is.EqualTo(new[] { 1f, 0.5f, 0f, 0f }).Within(Eps));
            Assert.That(Loads(0.5f, 4, 1f), Is.EqualTo(new[] { 1f, 1f, 0f, 0f }).Within(Eps), "as it leaves");

            // A part-filled last carrier fills only so far.
            Assert.That(CarrierLoads.AtStop(0.625f, 4, 2, 1f), Is.EqualTo(0.5f).Within(Eps));
            // Through the whole stop no carrier is ever fuller than it is running.
            for (float t = 0f; t <= 1f; t += 0.01f)
            {
                for (int c = 0; c < 4; c++)
                {
                    Assert.That(CarrierLoads.AtStop(0.625f, 4, c, t), Is.InRange(0f, CarrierLoads.Running(0.625f, 4, c) + Eps), $"carrier {c} at {t}");
                }
            }

            Assert.That(CarrierLoads.AtStop(0f, 4, 0, 0.7f), Is.EqualTo(0f), "an empty train stays empty");
        }

        [Test]
        public void StopProgressRunsFromArrivalToReady()
        {
            Assert.That(CarrierLoads.StopProgress(100, 100, 200), Is.EqualTo(0f));
            Assert.That(CarrierLoads.StopProgress(150, 100, 200), Is.EqualTo(0.5f).Within(Eps));
            Assert.That(float.IsNaN(CarrierLoads.StopProgress(99, 100, 200)), "before it pulls in");
            Assert.That(float.IsNaN(CarrierLoads.StopProgress(200, 100, 200)), "once it is ready to leave");
            Assert.That(float.IsNaN(CarrierLoads.StopProgress(150, 100, ulong.MaxValue)), "waiting for a bay, no time to leave yet");
            Assert.That(float.IsNaN(CarrierLoads.StopProgress(100, 100, 100)), "no stop at all");
        }

        [Test]
        public void OnlyCarriersCountTheRestHaveNoLoad()
        {
            // A shuttle: a locomotive, a loading wagon, three carriers, the club car, three carriers, a locomotive.
            bool[] carries = { false, false, true, true, true, false, true, true, true, false };
            float[] loads = new float[carries.Length];
            Assert.That(CarrierLoads.Fill(carries, carries.Length, 0.5f, float.NaN, loads), Is.EqualTo(6));
            Assert.That(float.IsNaN(loads[0]) && float.IsNaN(loads[1]) && float.IsNaN(loads[5]) && float.IsNaN(loads[9]), "no load known: drawn as modelled");
            Assert.That(new[] { loads[2], loads[3], loads[4], loads[6], loads[7], loads[8] }, Is.EqualTo(new[] { 1f, 1f, 1f, 0f, 0f, 0f }).Within(Eps),
                "half full: the three carriers before the club car");

            // At a stop, a quarter of the way through: of the three that hold vehicles, the first is empty and the second half way.
            CarrierLoads.Fill(carries, carries.Length, 0.5f, 0.25f, loads);
            Assert.That(new[] { loads[2], loads[3], loads[4], loads[6] }, Is.EqualTo(new[] { 0f, 0.5f, 1f, 0f }).Within(Eps));

            // A train with no carriers: nothing changes.
            float[] untouched = { 7f, 7f, 7f };
            Assert.That(CarrierLoads.Fill(new[] { false, false, false }, 3, 0.5f, float.NaN, untouched), Is.EqualTo(0));
            Assert.That(untouched, Is.EqualTo(new[] { 7f, 7f, 7f }));
        }

        /// <summary>Every carrier's load of a train of only carriers.</summary>
        static float[] Loads(float share, int carriers, float stop)
        {
            var loads = new float[carriers];
            for (int c = 0; c < carriers; c++) loads[c] = CarrierLoads.AtStop(share, carriers, c, stop);
            return loads;
        }

        /// <summary>A point (x, y) turned about Z by <paramref name="degrees"/>, as Unity turns it: +X towards +Y for a positive angle.</summary>
        static (float x, float y) TurnAboutZ(float x, float y, float degrees)
        {
            double r = degrees * Math.PI / 180.0, c = Math.Cos(r), s = Math.Sin(r);
            return ((float)(x * c - y * s), (float)(x * s + y * c));
        }
    }
}
