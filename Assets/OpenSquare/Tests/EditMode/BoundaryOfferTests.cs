using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.People;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>What a neighbour asking for land of the city's puts before the council (issue #1796).</summary>
    public class BoundaryOfferTests
    {
        [Test]
        public void TheCouncilHearsHowManyPeopleLiveOnTheLandAskedFor()
        {
            using var world = new World("boundary offers");
            EntityManager em = world.EntityManager;
            using var layer = new CategoryLayer("territory test", MapDefinition.Create(4000f, 2000f, 8f), 2, null);
            var cells = new List<int2> { new int2(3, 3), new int2(4, 3) };
            float2 inside = layer.CellPosition(0, 3, 3), beside = layer.CellPosition(0, 4, 3), outside = layer.CellPosition(0, 9, 9);
            Entity first = Family(em, 1, 5, inside, 3), second = Family(em, 2, 6, beside, 2);
            Family(em, 3, 7, outside, 4);
            Family(em, 4, -1, inside, 1); // homeless: moves nowhere with the land

            Assert.That(BoundaryOffers.HouseholdsOn(em, layer, new HashSet<int2>(cells), out int residents), Is.EqualTo(new[] { first, second }));
            Assert.That(residents, Is.EqualTo(5));

            ProposalRequest request = BoundaryOffers.CessionRequest(em, layer, cells, "Next Door", new CedeTerritoryCommand(3, inside, BoundaryOffers.Radius));
            Assert.That(request.TitleArgs[2], Is.EqualTo(5L), "not 0");
        }

        static Entity Family(EntityManager em, uint id, int home, float2 at, int people)
        {
            Entity e = em.CreateEntity(typeof(Household), typeof(Person));
            em.SetComponentData(e, new Household { Id = id, HomeId = home, HomePosition = new float3(at.x, 0f, at.y) });
            DynamicBuffer<Person> members = em.GetBuffer<Person>(e);
            for (int i = 0; i < people; i++) members.Add(default);
            return e;
        }
    }
}
