using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What a click on a road network picks (issues #411, #412): a junction
    /// within its own area, a road's dead end, never a bend between two roads.
    /// </summary>
    public class NetworkPiecePickTests
    {
        static void Road(EntityManager em, float3 a, float3 b) =>
            Assert.That(RoadNetworkEditor.BuildRoad(em, Bezier3.Line(a, b), RoadPresets.Get(RoadPresets.LocalStreet), TerraformContext.ScenarioEditor, out _),
                Is.GreaterThan(0));

        [Test]
        public void AClickInAJunctionPicksItAndAClickAlongARoadDoesNot()
        {
            using var world = new World("junction pick");
            EntityManager em = world.EntityManager;
            var centre = new float3(100f, 0f, 0f);
            Road(em, new float3(0f, 0f, 0f), centre);
            Road(em, centre, new float3(200f, 0f, 0f));
            Road(em, centre, new float3(100f, 0f, 200f));
            Entity node = RoadNetworkEditor.FindNode(em, centre, 1f);
            Assert.That(node, Is.Not.EqualTo(Entity.Null));

            Assert.That(RoadTool.NodeAt(em, centre, ends: false), Is.EqualTo(node));
            Assert.That(RoadTool.NodeAt(em, centre + new float3(1.5f, 0f, 1.5f), ends: false), Is.EqualTo(node), "anywhere in its own area");
            Assert.That(RoadTool.NodeAt(em, new float3(50f, 0f, 0f), ends: true), Is.EqualTo(Entity.Null), "the middle of a road is the road's");
        }

        [Test]
        public void ABendIsTheRoadsAndADeadEndIsPickedOnlyWhenAsked()
        {
            using var world = new World("bend pick");
            EntityManager em = world.EntityManager;
            var start = new float3(0f, 0f, 500f);
            var bend = new float3(100f, 0f, 500f);
            Road(em, start, bend);
            Road(em, bend, new float3(100f, 0f, 600f));

            Assert.That(RoadTool.NodeAt(em, bend, ends: true), Is.EqualTo(Entity.Null), "two roads meeting are one road bending");
            Entity end = RoadNetworkEditor.FindNode(em, start, 1f);
            Assert.That(RoadTool.NodeAt(em, start, ends: true), Is.EqualTo(end));
            Assert.That(RoadTool.NodeAt(em, start, ends: false), Is.EqualTo(Entity.Null), "the upgrade tool leaves a dead end to the road");
        }
    }
}
