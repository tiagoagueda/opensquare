using NUnit.Framework;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Where on its plot a building may take the place of another beside dangerous goods (<see cref="BuildingRoom"/>, #1728), Unity-free.</summary>
    public class BuildingRoomTests
    {
        const float MinSide = 5f;

        // The buildable part of a plot 20 m wide and 30 m deep, its street on the +z side.
        static readonly Rect2 s_Buildable = new Rect2(float2.zero, new float2(0f, 1f), new float2(10f, 15f));

        static Rect2 House(float x, float z, float width, float depth) => new Rect2(new float2(x, z), new float2(0f, 1f), new float2(width, depth) * 0.5f);

        // As FreightZones.BuildingRefusal judges it: outside the limit, or no nearer than the old one.
        static bool Allowed(Rect2 r, Rect2 tank, Rect2 stood)
        {
            float now = HazardZones.Distance(r, tank);
            return now >= FreightPlaceRules.Current.DangerousZone.Hard - 0.01f || now >= HazardZones.Distance(stood, tank) - 0.01f;
        }

        [TestCase(-24f, 6f, Description = "A tank 2 m behind the buildable ground, the house at the street")]
        [TestCase(-24f, -8f, Description = "The house at the back, inside the limit")]
        [TestCase(-20f, 0f, Description = "The tank over the plot's edge")]
        public void TheRoomIsNoNearerThanTheOldHouseOrOutsideTheLimit(float tankZ, float houseZ)
        {
            Rect2 tank = House(0f, tankZ, 14f, 14f), stood = House(0f, houseZ, 10f, 10f);
            Assert.That(Allowed(s_Buildable, tank, stood), Is.False, "the whole of it would be too near");
            Assert.That(BuildingRoom.Largest(s_Buildable, stood, MinSide, r => Allowed(r, tank, stood), out Rect2 room), Is.True);
            Assert.That(Allowed(room, tank, stood), Is.True);
            Assert.That(BuildingRoom.Holds(s_Buildable, room), Is.True, "inside the setbacks");
            Assert.That(BuildingRoom.Holds(room, stood), Is.True, "with the ground of the old one");
            Assert.That(room.Area, Is.GreaterThan(stood.Area * 1.5f), "and more");
        }

        [Test]
        public void WithNothingNearItIsAllOfTheBuildableGround()
        {
            Assert.That(BuildingRoom.Largest(s_Buildable, House(2f, 3f, 8f, 9f), MinSide, _ => true, out Rect2 room), Is.True);
            Assert.That(math.distance(room.Centre, s_Buildable.Centre) + math.distance(room.HalfSize, s_Buildable.HalfSize), Is.LessThan(0.001f));
        }

        [Test]
        public void AHouseOutsideTheSetbacksLeavesNoRoom()
        {
            Assert.That(BuildingRoom.Largest(s_Buildable, House(0f, 30f, 10f, 10f), MinSide, _ => true, out _), Is.False, "none of it inside");
            Assert.That(BuildingRoom.Largest(s_Buildable, House(0f, 0f, 4f, 10f), MinSide, r => r.HalfSize.x < 2.4f, out _), Is.False, "too narrow to build on");
        }

        [Test]
        public void ATurnedHouseCountsByItsBounds()
        {
            var turned = new Rect2(float2.zero, new float2(1f, 0f), new float2(3f, 6f));
            Assert.That(BuildingRoom.Common(s_Buildable, turned, out Rect2 common), Is.True);
            Assert.That(math.distance(common.HalfSize, new float2(6f, 3f)), Is.LessThan(0.001f));
            Assert.That(BuildingRoom.Common(s_Buildable, House(40f, 0f, 5f, 5f), out _), Is.False);
        }
    }
}
