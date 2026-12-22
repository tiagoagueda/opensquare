using NUnit.Framework;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Which of the world's buildings count as a front standing in a place (#1281, #1291).</summary>
    public class StandingFrontsTests
    {
        World m_World;

        [SetUp]
        public void SetUp() => m_World = new World("Standing fronts");

        [TearDown]
        public void TearDown() => m_World.Dispose();

        Entity House(float x)
        {
            EntityManager em = m_World.EntityManager;
            Entity e = em.CreateEntity(typeof(Building));
            em.SetComponentData(e, new Building
            {
                Footprint = new Rect2(new float2(x, 5f), new float2(0f, -1f), new float2(5f, 5f)), GroundLevel = 20f,
                Floors = 3, GroundFloorHeight = 4f, UpperFloorHeight = 3f,
            });
            return e;
        }

        [Test]
        public void OnlyFinishedBuildingsNearbyStand()
        {
            EntityManager em = m_World.EntityManager;
            House(0f);
            Entity site = House(20f), coming = House(40f);
            House(500f);
            em.AddComponentData(site, new UnderConstruction());
            em.AddComponentData(coming, new UnderDemolition());

            BuildingFronts fronts = StandingFronts.Near(em, new float4(-50f, -10f, 60f, 10f));
            Assert.That(fronts.Count, Is.EqualTo(1), "not a site, nor one coming down, nor one far off");
            var away = new float2(0f, 1f);
            Assert.That(fronts.FrontAt(float2.zero, away, 0.5f, 3f, 29f, out float at), Is.True, "up to its eaves, 10 m over its ground floor at 20 m");
            Assert.That(at, Is.EqualTo(0f).Within(1e-3f));
            Assert.That(fronts.FrontAt(float2.zero, away, 0.5f, 3f, 31f, out _), Is.False);

            em.RemoveComponent<UnderConstruction>(site);
            Assert.That(StandingFronts.Near(em, new float4(-50f, -10f, 60f, 10f)).Count, Is.EqualTo(2), "finished, it stands");
        }
    }
}
