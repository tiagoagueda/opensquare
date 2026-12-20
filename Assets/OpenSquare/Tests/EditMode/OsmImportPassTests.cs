using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Streets of the city import that cross on two levels (issues #1205, #1206): the road under a low deck is dug under it and
    /// a piece that ends under a deck is not joined to it. Which streets those are is tested without the engine in
    /// ImportPassTests and TwoLevelFixtureTests.
    /// </summary>
    public class OsmImportPassTests
    {
        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("OSM Import Pass Test World");
            MapSession.Close();
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(0f)), "Passes");
            ImportStreetsCommand.KeepRefusals = true;
        }

        [TearDown]
        public void TearDown()
        {
            ImportStreetsCommand.KeepRefusals = false;
            MapSession.Close();
            m_World.Dispose();
        }

        static OsmStreetProfile Street(params string[] tags)
        {
            var dictionary = new Dictionary<string, string>();
            for (int i = 0; i < tags.Length; i += 2) dictionary[tags[i]] = tags[i + 1];
            return OsmStreetTags.Read(dictionary);
        }

        static OsmStreetProfile Trunk(params string[] more)
        {
            var tags = new List<string> { "highway", "trunk", "oneway", "yes", "lanes", "2" };
            tags.AddRange(more);
            return Street(tags.ToArray());
        }

        static OsmStreetPiece Piece(OsmStreetProfile profile, NVector2 a, NVector2 d, int level = 0)
        {
            float length = NVector2.Distance(a, d);
            return new OsmStreetPiece
            {
                WayId = 7, Edge = 0, Profile = profile, Bridge = profile.Bridge, Tunnel = profile.Tunnel,
                A = a, B = a + (d - a) / 3f, C = a + (d - a) * (2f / 3f), D = d, Points = new[] { a, d },
                EdgeStart = a, EdgeEnd = d, EdgeLength = length, EndAlong = length,
                StartLevel = level, EndLevel = level, EdgeStartLevel = level, EdgeEndLevel = level,
            };
        }

        /// <summary>A trunk road on the ground along x that passes under what stands at x = 0.</summary>
        static OsmStreetPiece Under(NVector2 a, NVector2 d)
        {
            OsmStreetPiece piece = Piece(Trunk(), a, d);
            piece.Passes = new[] { new OsmStreetPass { At = default, Along = NVector2.UnitX, Other = NVector2.UnitY, Over = false } };
            return piece;
        }

        void Import(OsmStreetPiece piece)
        {
            var command = new ImportStreetsCommand(new List<OsmStreetPiece> { piece });
            command.Apply(Em, 0);
            Assert.That(command.Refused, Is.Zero, command.Refusals.Count > 0 ? command.Refusals[0].First + " " + command.Refusals[0].FirstDetail : "");
        }

        static Bezier3 Line(NVector2 a, NVector2 d) => Bezier3.Line(new float3(a.X, 0f, a.Y), new float3(d.X, 0f, d.Y));

        /// <summary>A road built before the import's piece, along z at <paramref name="x"/>.</summary>
        void Built(float x, RoadVerticalMode mode, float up, float from = -100f, float to = 100f)
        {
            int made = RoadNetworkEditor.BuildRoad(Em, Line(new NVector2(x, from), new NVector2(x, to)), null, mode, TerraformContext.ScenarioEditor,
                out _, out _, shape: new RoadShape(BridgeStyle.Auto, up, up));
            Assert.That(made, Is.GreaterThan(0), "the road built first");
        }

        [Test]
        public void ARoadUnderALowDeckIsDugUnderItAndNotJoined()
        {
            // The deck is 5 m over the ground: less than a viaduct's height, so by the heights alone this was a junction.
            Built(0f, RoadVerticalMode.ConstantSlopeElevated, 5f);
            Import(Under(new NVector2(-200, 0), new NVector2(200, 0)));
            Assert.That(RoadNetworkEditor.FindNode(Em, default, 2f), Is.EqualTo(Entity.Null), "no junction under the deck");
            float most = 5f - RoadEngineering.DeckDepth - ImportLimits.LeastHeadroom;
            Assert.That(MapSession.Current.HeightAt(new float2(0f, 0f)), Is.LessThan(most), "the ground is dug under the deck");
            Assert.That(MapSession.Current.HeightAt(new float2(-190f, 0f)), Is.EqualTo(0f).Within(0.05f), "and is as it was away from it");
        }

        [Test]
        public void APieceThatEndsUnderADeckIsNotJoinedToIt()
        {
            Built(0f, RoadVerticalMode.ConstantSlopeElevated, 9f);
            Import(Under(new NVector2(-200, 0), new NVector2(0, 0)));
            Entity end = RoadNetworkEditor.FindNode(Em, default, 0.5f);
            Assert.That(end, Is.Not.EqualTo(Entity.Null));
            Assert.That(Em.GetComponentData<RoadNode>(end).Position.y, Is.LessThan(1f), "it ends on the ground, not on the deck");
            Assert.That(Em.GetBuffer<NodeSegment>(end).Length, Is.EqualTo(1), "the deck is not cut there");

            // The next piece of the same road goes on from that end.
            Import(Under(new NVector2(0, 0), new NVector2(200, 0)));
            Assert.That(Em.GetBuffer<NodeSegment>(end).Length, Is.EqualTo(2), "its own road is joined");
        }

        /// <summary>A trunk road on the ground along x that passes over what is sunk at x = 0.</summary>
        static OsmStreetPiece OverASunkStreet()
        {
            OsmStreetPiece piece = Piece(Trunk(), new NVector2(-200, 0), new NVector2(200, 0));
            piece.Passes = new[] { new OsmStreetPass { At = default, Along = NVector2.UnitX, Other = NVector2.UnitY, Over = true, OtherSunk = -1f, OtherHalfWidth = 5f } };
            return piece;
        }

        [Test]
        public void ARoadOverACuttingIsCarriedOverItAndTheCuttingStaysOpen()
        {
            // Almada's slip roads: a tunnel too short to be as deep as its level, built as an open cutting.
            // Only a mode that tunnels starts below the ground (RoadShape.StartElevation).
            Built(0f, RoadVerticalMode.ConstantSlopeTunnel, -7f);
            float floor = MapSession.Current.HeightAt(new float2(0f, 0f));
            Assert.That(floor, Is.LessThan(-5f), "an open cutting");
            Import(OverASunkStreet());
            Assert.That(RoadNetworkEditor.FindNode(Em, default, 2f), Is.EqualTo(Entity.Null), "no junction over the cutting");
            Assert.That(MapSession.Current.HeightAt(new float2(0f, 0f)), Is.EqualTo(floor).Within(0.3f), "the cutting is not filled up");
            float over = float.MinValue;
            using Unity.Collections.NativeArray<RoadSegment> roads = Em.CreateEntityQuery(typeof(RoadSegment)).ToComponentDataArray<RoadSegment>(Unity.Collections.Allocator.Temp);
            foreach (RoadSegment road in roads)
            {
                float3 at = road.Curve.Position(road.Curve.ClosestT(default));
                if (math.length(at.xz) < 1f) over = math.max(over, at.y);
            }

            Assert.That(over, Is.EqualTo(0f).Within(1f), "the road stays at its own height");
        }

        [Test]
        public void TwoRoadsTooNearEachOtherAreBothBuiltAndNotJoined()
        {
            // 3 m: too little for a deck over the cutting. A refusal would cut the road for nothing.
            Built(0f, RoadVerticalMode.ConstantSlopeTunnel, -3f);
            Assert.That(MapSession.Current.HeightAt(new float2(0f, 0f)), Is.LessThan(-2f), "an open cutting");
            Import(OverASunkStreet());
            Assert.That(RoadNetworkEditor.FindNode(Em, default, 2f), Is.EqualTo(Entity.Null), "not joined");
            Assert.That(RoadNetworkEditor.FindNode(Em, new float3(-200f, 0f, 0f), 1f), Is.Not.EqualTo(Entity.Null));
            Assert.That(RoadNetworkEditor.FindNode(Em, new float3(200f, 0f, 0f), 1f), Is.Not.EqualTo(Entity.Null), "built to its end");
        }
    }
}
