using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A motorway or trunk piece of the city import refused for a limit is adjusted, then built (#1238): a pier on it, a
    /// deck too low over a road, over water or over a channel, water with no bridge tag, a tunnel too steep, and a crossing
    /// at exactly its limit. In each case the same road drawn by the player is still refused. The decisions are tested
    /// without the engine in ImportLimitsTests.
    /// </summary>
    public class OsmImportLimitsTests
    {
        /// <summary>Ground at 1 m, with water <see cref="HalfWidth"/> metres each side of x = 0, its bed at -8 m.</summary>
        sealed class Water : IHeightSource
        {
            public float HalfWidth;

            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    float x = map.Min.x + gi * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = math.abs(x) < HalfWidth ? -8f : 1f;
                }
            }

            public void Dispose()
            {
            }
        }

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("OSM Import Limits Test World");
            Open(new FlatHeightSource(0f));
            ImportStreetsCommand.KeepRefusals = true;
        }

        [TearDown]
        public void TearDown()
        {
            ImportStreetsCommand.KeepRefusals = false;
            MapSession.Close();
            m_World.Dispose();
        }

        static void Open(IHeightSource ground)
        {
            MapSession.Close();
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), ground), "Limits");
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

        ImportStreetsCommand Import(OsmStreetPiece piece)
        {
            var command = new ImportStreetsCommand(new List<OsmStreetPiece> { piece });
            command.Apply(Em, 0);
            Assert.That(command.Refused, Is.Zero, command.Refusals.Count > 0 ? command.Refusals[0].First + " " + command.Refusals[0].FirstDetail : "");
            return command;
        }

        static void AssertToldOverLimit(ImportStreetsCommand command, RoadPlan.Problem limit, string words)
        {
            Assert.That(command.OverLimit.Count, Is.EqualTo(1));
            Assert.That(command.OverLimit[0].First, Is.EqualTo(limit));
            Assert.That(command.OverLimit[0].FirstDetail, Does.Contain(words));
        }

        /// <summary>A road as the player draws it: the piece's section, between its ends, standing so high at each.</summary>
        RoadPlan.Problem Player(OsmStreetPiece piece, RoadVerticalMode mode, float startUp = 0f, float endUp = 0f) =>
            RoadNetworkEditor.Plan(Em, Line(piece.A, piece.D), new OsmStreetSections().For(piece.Profile), mode, TerraformContext.ScenarioEditor,
                shape: new RoadShape(BridgeStyle.Auto, startUp, endUp)).Issue;

        static Bezier3 Line(NVector2 a, NVector2 d) => Bezier3.Line(new float3(a.X, 0f, a.Y), new float3(d.X, 0f, d.Y));

        /// <summary>A road built before the import's piece, along z at <paramref name="x"/>.</summary>
        void Built(float x, RoadVerticalMode mode, float up, float from = -100f, float to = 100f)
        {
            int made = RoadNetworkEditor.BuildRoad(Em, Line(new NVector2(x, from), new NVector2(x, to)), null, mode, TerraformContext.ScenarioEditor,
                out _, out _, shape: new RoadShape(BridgeStyle.Auto, up, up));
            Assume.That(made, Is.GreaterThan(0));
        }

        [Test]
        public void APierOnTheRoadIsMovedAlongItsBridge()
        {
            Built(0f, RoadVerticalMode.ConstantSlopeElevated, 10f);
            Entity bridge = RoadNetworkEditor.FindSegment(Em, default, 20f, out _);
            RoadSegment data = Em.GetComponentData<RoadSegment>(bridge);
            DynamicBuffer<RoadBridgeSpan> spans = Em.GetBuffer<RoadBridgeSpan>(bridge);
            Assume.That(spans.Length, Is.GreaterThan(1), "the bridge stands on piers");
            float pier = data.Curve.Position(spans[0].T1).z;   // the first pier in

            OsmStreetPiece road = Piece(Trunk(), new NVector2(-200, pier), new NVector2(200, pier));
            Assert.That(Player(road, RoadVerticalMode.FollowTerrain), Is.EqualTo(RoadPlan.Problem.Pier), "the player's road is refused");

            ImportStreetsCommand command = Import(road);
            Assert.That(command.Adjusted, Is.EqualTo(1));
            Assert.That(command.OverLimitBuilt, Is.Zero, "nothing is over its limit");
            spans = Em.GetBuffer<RoadBridgeSpan>(bridge);
            float half = new OsmStreetSections().For(road.Profile).HalfWidth;
            for (int i = 1; i < spans.Length; i++)
            {
                Assert.That(math.abs(data.Curve.Position(spans[i].T0).z - pier), Is.GreaterThan(half), "no pier on the road");
            }
        }

        [Test]
        public void ADeckTooLowOverARoadIsRaisedAtItsFreeEnd()
        {
            // One end on a viaduct 4.8 m up, the other free: in the middle it is under the 6 m the road there and its deck ask.
            Built(0f, RoadVerticalMode.FollowTerrain, 0f);
            Built(-60f, RoadVerticalMode.ConstantSlopeElevated, 4.8f, 0f, 200f);
            OsmStreetPiece bridge = Piece(Trunk("bridge", "yes", "layer", "1"), new NVector2(-60, 0), new NVector2(60, 0));
            bridge.EndLevel = bridge.EdgeEndLevel = 1;
            Assert.That(Player(bridge, RoadVerticalMode.ConstantSlopeElevated, 0f, 5f), Is.EqualTo(RoadPlan.Problem.CrossingHeight), "the player's bridge is refused");

            ImportStreetsCommand command = Import(bridge);
            Assert.That(command.Adjusted, Is.EqualTo(1));
            Assert.That(command.OverLimitBuilt, Is.Zero);
            Entity free = RoadNetworkEditor.FindNode(Em, new float3(60f, 0f, 0f), 0.5f), joined = RoadNetworkEditor.FindNode(Em, new float3(-60f, 0f, 0f), 0.5f);
            Assert.That(Em.GetComponentData<RoadNode>(joined).Position.y, Is.EqualTo(4.8f).Within(0.01f), "the joined end stays");
            Assert.That((4.8f + Em.GetComponentData<RoadNode>(free).Position.y) * 0.5f,
                Is.GreaterThanOrEqualTo(RoadEngineering.DefaultClearance + RoadEngineering.DeckDepth - ImportLimits.Rounding));
        }

        /// <summary>A bridge between the ends of two viaducts <paramref name="up"/> metres up, over a road on the ground.</summary>
        OsmStreetPiece BetweenViaducts(float up)
        {
            Built(0f, RoadVerticalMode.FollowTerrain, 0f);
            Built(-60f, RoadVerticalMode.ConstantSlopeElevated, up, 0f, 200f);
            Built(60f, RoadVerticalMode.ConstantSlopeElevated, up, 0f, 200f);
            return Piece(Trunk("bridge", "yes", "layer", "1"), new NVector2(-60, 0), new NVector2(60, 0));
        }

        [Test]
        public void ADeckBetweenBuiltEndsTooLowOverARoadIsBuiltWithAWarning()
        {
            OsmStreetPiece bridge = BetweenViaducts(5f);
            Assert.That(Player(bridge, RoadVerticalMode.ConstantSlopeElevated), Is.EqualTo(RoadPlan.Problem.CrossingHeight), "the player's bridge is refused");
            ImportStreetsCommand command = Import(bridge);
            Assert.That(command.OverLimitBuilt, Is.EqualTo(1));
            AssertToldOverLimit(command, RoadPlan.Problem.Bridge, "over Road");
        }

        [Test]
        public void ADeckThroughTheLanesUnderItIsStillRefused()
        {
            var command = new ImportStreetsCommand(new List<OsmStreetPiece> { BetweenViaducts(3.5f) });
            command.Apply(Em, 0);
            Assert.That(command.Refused, Is.EqualTo(1), "no car fits under a deck 2 m up");
            Assert.That(command.OverLimitBuilt, Is.Zero);
        }

        [Test]
        public void AStreamWithNoBridgeTagIsBridged()
        {
            Open(new Water { HalfWidth = 10f });
            OsmStreetPiece road = Piece(Trunk(), new NVector2(-300, 0), new NVector2(300, 0));
            Assert.That(Player(road, RoadVerticalMode.FollowTerrain), Is.EqualTo(RoadPlan.Problem.Water), "the player's road is refused");
            Import(road);
            Assert.That(MapSession.Current.IsWater(new float2(0f, 0f)), Is.True, "no dam: the stream still runs under it");
            Entity over = RoadNetworkEditor.FindSegment(Em, default, 5f, out _);
            Assert.That(over, Is.Not.EqualTo(Entity.Null), "no gap over the water");
            Assert.That(RoadNetworkEditor.BridgeSpans(Em, over).Count, Is.GreaterThan(0));
        }

        [Test]
        public void ABridgeTooLowForBigShipsIsBuiltWithAWarning()
        {
            // 600 m of water ask more headroom than a bridge is ever raised for boats.
            Open(new Water { HalfWidth = 300f });
            OsmStreetPiece bridge = Piece(Trunk("bridge", "yes", "layer", "1"), new NVector2(-340, 0), new NVector2(340, 0));
            Assert.That(Player(bridge, RoadVerticalMode.ConstantSlopeElevated, 8f, 8f), Is.EqualTo(RoadPlan.Problem.Bridge), "the player's bridge is refused");
            ImportStreetsCommand command = Import(bridge);
            Assert.That(command.OverLimitBuilt, Is.EqualTo(1));
            AssertToldOverLimit(command, RoadPlan.Problem.Bridge, "over Channel");
        }

        [Test]
        public void ATunnelTooSteepIsBuiltWithAWarning()
        {
            // Down 18 m over 250 m: 7.2 %, where a road tunnel may fall 5 %.
            OsmStreetPiece tunnel = Piece(Trunk("tunnel", "yes", "layer", "-1"), new NVector2(0, 0), new NVector2(250, 0));
            tunnel.EndLevel = tunnel.EdgeEndLevel = -2;
            Assume.That(Player(tunnel, RoadVerticalMode.ConstantSlopeTunnel, 0f, -18f), Is.Not.EqualTo(RoadPlan.Problem.None), "the player's tunnel is refused");
            ImportStreetsCommand command = Import(tunnel);
            Assert.That(command.OverLimitBuilt, Is.EqualTo(1));
            Assert.That(command.OverLimit[0].FirstDetail, Does.Contain("grade"));
        }

        [Test]
        public void ACrossingAtExactlyItsLimitIsNoRefusal()
        {
            // A rounding under the limit (398286338 on the 78 km map was refused "short by 0 m"): built, with no warning.
            float asked = RoadEngineering.MinClearance(RoadNetworkEditor.DefaultCrossSection().Class) + RoadEngineering.DeckDepth;
            OsmStreetPiece bridge = BetweenViaducts(asked - ImportLimits.Rounding * 0.6f);
            Assert.That(Player(bridge, RoadVerticalMode.ConstantSlopeElevated), Is.EqualTo(RoadPlan.Problem.CrossingHeight), "the player's bridge is refused");
            Assert.That(Import(bridge).OverLimitBuilt, Is.Zero);
        }

        [Test]
        public void ARoadOfAnotherClassKeepsEveryLimit()
        {
            Open(new Water { HalfWidth = 300f });
            var command = new ImportStreetsCommand(new List<OsmStreetPiece>
            {
                Piece(Street("highway", "residential", "bridge", "yes", "layer", "1"), new NVector2(-340, 0), new NVector2(340, 0)),
            });
            command.Apply(Em, 0);
            Assert.That(command.OverLimitBuilt, Is.Zero);
            Assert.That(command.Adjusted, Is.Zero);
        }

        [Test]
        public void ClashesAreStillRefused()
        {
            foreach (RoadPlan.Problem limit in new[] { RoadPlan.Problem.Pier, RoadPlan.Problem.Water, RoadPlan.Problem.Bridge, RoadPlan.Problem.CrossingHeight, RoadPlan.Problem.Tunnel })
            {
                Assert.That(ImportStreetsCommand.Adjustable(limit), Is.True, limit.ToString());
            }

            foreach (RoadPlan.Problem clash in new[] { RoadPlan.Problem.Duplicate, RoadPlan.Problem.OutsideMap, RoadPlan.Problem.StationPlatform, RoadPlan.Problem.None })
            {
                Assert.That(ImportStreetsCommand.Adjustable(clash), Is.False, clash.ToString());
            }
        }
    }
}
