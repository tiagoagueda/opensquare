using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Junctions below ground (#1153): where tunnels meet at a node, one chamber
    /// encloses the junction and each tube stops inside it; a straight tunnel
    /// through a node has none; the junction is drawn at the tunnels' depth; and
    /// a road joining a tunnel below ground pays for the chamber.
    /// </summary>
    public class UndergroundJunctionTests
    {
        World m_World;
        EntityManager Em => m_World.EntityManager;
        static TerrainMap Map => MapSession.Current;

        /// <summary>Both ends 14 m under flat ground: in a tunnel end to end.</summary>
        static readonly RoadShape Deep = new RoadShape(Core.Roads.Bridges.BridgeStyle.Auto, -14f, -14f);

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Underground Junction Test World");
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(30f)), "Flat");
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            GroundModel.Current = null;
            RoadEngineering.Reset();
            m_World.Dispose();
        }

        void Tunnel(float3 a, float3 b)
        {
            int built = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(a, b), null, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.ScenarioEditor,
                out _, out _, shape: Deep);
            Assert.That(built, Is.GreaterThan(0), $"{RoadNetworkEditor.LastRefusal} {RoadNetworkEditor.LastRefusalDetail}");
        }

        Entity Origin()
        {
            Entity node = RoadNetworkEditor.FindNode(Em, float3.zero, 1f);
            Assert.That(node, Is.Not.EqualTo(Entity.Null), "the tunnels meet at the origin");
            return node;
        }

        static bool IsChamber(UndergroundVolume v) => v.Kind == UndergroundKind.Tunnel && TunnelJunctions.IsChamber(v.Owner.Detail, out _);

        static bool IsBore(UndergroundVolume v) => v.Kind == UndergroundKind.Tunnel && v.Owner.Detail < TunnelWorks.Detail;

        [Test]
        public void ABendBelowGroundIsEnclosedByAChamberWithTheTubesStoppingInsideIt()
        {
            Tunnel(new float3(-300f, 0f, 0f), float3.zero);
            Tunnel(float3.zero, new float3(0f, 0f, 300f));
            Entity node = Origin();

            var arms = new List<Entity>();
            JunctionChamber chamber = UndergroundTunnels.ChamberAt(Em, node, Map, arms);
            Assert.That(chamber.Exists, Is.True, "two tunnels meeting at right angles");
            Assert.That(arms.Count, Is.EqualTo(2));
            Assert.That(chamber.Covers(new System.Numerics.Vector2(0f, 0f)), Is.True, "round the node");
            float depth = Em.GetComponentData<RoadNode>(node).Position.y;
            Assert.That(chamber.Floor, Is.LessThan(depth), "its floor under the road");
            Assert.That(chamber.Roof, Is.LessThan(Map.HeightAt(float2.zero)), "below ground");

            List<UndergroundVolume> volumes = UndergroundIndex.Collect(Em);
            Assert.That(volumes.FindAll(IsChamber).Count, Is.EqualTo(1), "one chamber, in the underground index and view");
            float reach = math.min(chamber.Reach[0], chamber.Reach[1]);
            Assert.That(reach, Is.GreaterThan(1f));
            foreach (UndergroundVolume v in volumes.FindAll(IsBore))
            {
                // No tube runs into the junction past its chamber's edge: they stop where the tubes part.
                Assert.That(math.length(new float2(v.A.X, v.A.Z)), Is.GreaterThanOrEqualTo(reach - 0.05f), v.ToString());
                Assert.That(math.length(new float2(v.B.X, v.B.Z)), Is.GreaterThanOrEqualTo(reach - 0.05f), v.ToString());
            }
        }

        [Test]
        public void AStraightTunnelThroughANodeHasNoChamber()
        {
            Tunnel(new float3(-300f, 0f, 0f), float3.zero);
            Tunnel(float3.zero, new float3(300f, 0f, 0f));
            Entity node = Origin();
            Assert.That(UndergroundTunnels.ChamberAt(Em, node, Map).Exists, Is.False);
            Assert.That(UndergroundIndex.Collect(Em).FindAll(IsChamber), Is.Empty);
        }

        [Test]
        public void AJunctionBelowGroundIsDrawnAtTheTunnelsDepth()
        {
            Tunnel(new float3(-300f, 0f, 0f), float3.zero);
            Tunnel(float3.zero, new float3(0f, 0f, 300f));
            Entity node = Origin();
            Assert.That(UndergroundTunnels.NodeBelowGround(Em, node, Map.HeightAt(float2.zero)), Is.True,
                "its plate goes at the node's depth, not on the grass over it");

            // A junction on the ground is laid on the ground as before.
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(500f, 0f, 500f), new float3(700f, 0f, 500f)));
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(700f, 0f, 500f), new float3(700f, 0f, 700f)));
            Entity onGround = RoadNetworkEditor.FindNode(Em, new float3(700f, 0f, 500f), 1f);
            Assert.That(onGround, Is.Not.EqualTo(Entity.Null));
            Assert.That(UndergroundTunnels.NodeBelowGround(Em, onGround, Map.HeightAt(new float2(700f, 500f))), Is.False);
        }

        [Test]
        public void JoiningATunnelBelowGroundPaysForTheChamber()
        {
            Tunnel(new float3(-300f, 0f, 0f), float3.zero);

            RoadPlan bend = RoadNetworkEditor.Plan(Em, Bezier3.Line(float3.zero, new float3(0f, 0f, 300f)), null,
                RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.Game, shape: Deep);
            Assert.That(bend.Valid, Is.True, bend.Issue + " " + bend.Tunnel.Problem);
            Assert.That(bend.Tunnel.Chambers, Is.EqualTo(1), "a chamber where it turns off the tunnel");

            RoadPlan straight = RoadNetworkEditor.Plan(Em, Bezier3.Line(float3.zero, new float3(300f, 0f, 0f)), null,
                RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.Game, shape: Deep);
            Assert.That(straight.Valid, Is.True, straight.Issue + " " + straight.Tunnel.Problem);
            Assert.That(straight.Tunnel.Chambers, Is.EqualTo(0), "running straight on needs none");
            Assert.That(bend.Tunnel.Cost, Is.GreaterThan(straight.Tunnel.Cost), "the same length of tunnel and the chamber");
        }
    }
}
