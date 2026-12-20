using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Bridges built before the roads under them (issue #1246): the import builds lifted streets and
    /// bridges first, and their piers now keep off the streets still to come under them, so those
    /// streets are not refused for a pier. What each bridge carries is tested in OsmStreetsUnderBridgesTests.
    /// </summary>
    public class OsmImportPierTests
    {
        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("OSM Import Pier Test World");
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(0f)), "Flat");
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

        /// <summary>A flyover 300 m long on the X axis, its approaches, and ground roads across it at <paramref name="crossingsX"/>.</summary>
        static OsmStreetNetwork Flyover(bool bridgeFirst, params float[] crossingsX)
        {
            var positions = new Dictionary<long, NVector2>
            {
                [1] = new NVector2(-400, 0), [2] = new NVector2(-150, 0), [3] = new NVector2(150, 0), [4] = new NVector2(400, 0),
            };
            var ways = new List<(long, OsmStreetProfile, long[])>
            {
                (10, Street("highway", "trunk"), new long[] { 1, 2 }),
                (11, Street("highway", "trunk", "bridge", "yes", "layer", "1"), new long[] { 2, 3 }),
                (12, Street("highway", "trunk"), new long[] { 3, 4 }),
            };
            for (int i = 0; i < crossingsX.Length; i++)
            {
                long a = 100 + 2 * i, b = a + 1;
                positions[a] = new NVector2(crossingsX[i], -200);
                positions[b] = new NVector2(crossingsX[i], 200);
                var ground = (200L + i, Street("highway", "residential"), new[] { a, b });
                if (bridgeFirst) ways.Add(ground);
                else ways.Insert(0, ground);
            }

            return OsmStreetNetwork.FromWays(ways, positions, new NVector2(-1000, -1000), new NVector2(1000, 1000));
        }

        /// <summary>Where the flyover's piers stand, X metres: where one span of a bridge meets the next.</summary>
        List<float> PiersX()
        {
            var piers = new List<float>();
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                if (!Em.HasBuffer<RoadBridgeSpan>(e)) continue;
                RoadSegment s = Em.GetComponentData<RoadSegment>(e);
                DynamicBuffer<RoadBridgeSpan> spans = Em.GetBuffer<RoadBridgeSpan>(e);
                for (int i = 1; i < spans.Length; i++)
                {
                    if (math.abs(spans[i].T0 - spans[i - 1].T1) <= 1e-4f) piers.Add(s.Curve.Position(spans[i].T0).x);
                }
            }

            return piers;
        }

        void AssertNoPierOnTheRoadsAt(string what, params float[] crossingsX)
        {
            List<float> piers = PiersX();
            Assume.That(piers.Count, Is.GreaterThan(0), what + ": the flyover stands on piers");
            float clear = 3f + BridgeRules.Current.PierMargin;   // a residential street's half width, at least, and the margin
            foreach (float x in crossingsX)
            {
                foreach (float pier in piers)
                {
                    Assert.That(math.abs(pier - x), Is.GreaterThan(clear), $"{what}: a pier at x = {pier} on the road at x = {x}");
                }
            }
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void AFlyoverOverAGroundRoadLeavesItRoomInEitherOsmOrder()
        {
            // Wherever the road under it crosses, the flyover built first keeps its piers off it, and the road is built.
            foreach (bool bridgeFirst in new[] { true, false })
            {
                for (float x = -100f; x <= 100f; x += 12.5f)
                {
                    TearDown();
                    SetUp();
                    string what = $"{(bridgeFirst ? "bridge" : "ground road")} first in OSM, road at x = {x}";
                    OsmStreetNetwork network = Flyover(bridgeFirst, x);
                    Assume.That(network.Pieces.Single(p => p.WayId == 11).Under, Is.Not.Null, what);
                    ImportStreetsCommand.KeepRefusals = true;
                    var command = new ImportStreetsCommand(network);
                    command.Apply(Em, 0);
                    Assert.That(command.Refusals.Select(r => r.First), Has.No.Member(RoadPlan.Problem.Pier), what);
                    Assert.That(command.Refused, Is.Zero, what);
                    AssertNoPierOnTheRoadsAt(what, x);
                }
            }
        }

        [Test]
        public void ABridgeOverTwoRoadsLeavesBothRoom()
        {
            var command = new ImportStreetsCommand(Flyover(true, -37f, 41f));
            command.Apply(Em, 0);
            Assert.That(command.Refused, Is.Zero);
            AssertNoPierOnTheRoadsAt("two roads", -37f, 41f);
        }

        [Test]
        public void TheRoadsUnderABridgeMayComeInALaterBatch()
        {
            // The city import sends its pieces in batches, the bridges' first (issue #1100): the bridge still knows them.
            OsmStreetNetwork network = Flyover(true, 0f, 25f);
            var first = network.Pieces.Where(OsmStreetNetwork.OnPiers).ToList();
            var rest = network.Pieces.Where(p => !OsmStreetNetwork.OnPiers(p)).ToList();
            Assume.That(first.Count, Is.GreaterThan(0));
            new ImportStreetsCommand(first).Apply(Em, 0);
            var later = new ImportStreetsCommand(rest);
            later.Apply(Em, 1);
            Assert.That(later.Refused, Is.Zero);
            AssertNoPierOnTheRoadsAt("in a later batch", 0f, 25f);
        }
    }
}
