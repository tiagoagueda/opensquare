using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Tests
{
    /// <summary>Pieces the import skipped without saying so (issue #1248): duplicates, partial builds, joins across levels.</summary>
    public class ImportSkipsTests
    {
        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp() => m_World = new World("Import Skips Test World");

        [TearDown]
        public void TearDown()
        {
            ImportStreetsCommand.KeepRefusals = false;
            MapSession.Close();
            m_World.Dispose();
        }

        static OsmStreetPiece Piece(long way, int edge, OsmStreetProfile profile, params NVector2[] points)
        {
            NVector2 a = points[0], d = points[points.Length - 1];
            float length = 0f;
            for (int i = 1; i < points.Length; i++) length += NVector2.Distance(points[i - 1], points[i]);
            return new OsmStreetPiece
            {
                WayId = way, Edge = edge, Profile = profile,
                A = a, B = a + (d - a) / 3f, C = a + (d - a) * (2f / 3f), D = d, Points = points,
                EdgeStart = a, EdgeEnd = d, EdgeLength = length, EndAlong = length,
            };
        }

        static OsmStreetProfile Motorway() =>
            OsmStreetTags.Read(new Dictionary<string, string> { ["highway"] = "motorway", ["oneway"] = "yes" });

        int Segments()
        {
            using var query = Em.CreateEntityQuery(typeof(Core.Roads.RoadSegment));
            return query.CalculateEntityCount();
        }

        [Test]
        public void TheOtherCarriagewayIsNotADuplicate()
        {
            // Two one-way pieces between the same two junctions running opposite ways (the carriageways of a motorway
            // met at the same nodes): the second was skipped as lying on the first. Both are built.
            var a = new NVector2(-100, 0);
            var d = new NVector2(100, 0);
            ImportStreetsCommand.KeepRefusals = true;
            var command = new ImportStreetsCommand(new List<OsmStreetPiece> { Piece(1, 0, Motorway(), a, d), Piece(2, 1, Motorway(), d, a) });
            command.Apply(Em, 0);

            Assert.That(command.Refused, Is.Zero, command.Refusals.Count > 0 ? command.Refusals[0].First + " " + command.Refusals[0].FirstDetail : "");
            Assert.That(command.Built, Is.EqualTo(2));
            Assert.That(Segments(), Is.EqualTo(2));
        }

        [Test]
        public void AOneWayPieceOverAnotherRunningTheSameWayIsStillADuplicate()
        {
            var a = new NVector2(-100, 0);
            var d = new NVector2(100, 0);
            ImportStreetsCommand.KeepRefusals = true;
            var command = new ImportStreetsCommand(new List<OsmStreetPiece> { Piece(1, 0, Motorway(), a, d), Piece(2, 1, Motorway(), a, d) });
            command.Apply(Em, 0);

            Assert.That(command.Built, Is.EqualTo(1));
            Assert.That(command.Refused, Is.EqualTo(1));
            Assert.That(command.Refusals[0].First, Is.EqualTo(RoadPlan.Problem.Duplicate));
            Assert.That(Segments(), Is.EqualTo(1));
        }

        [Test]
        public void APieceBuiltOnlyInPartCountsAsRefusedAndReportsItsGaps()
        {
            // A piece of two straights whose second runs off the map: the whole curve is refused, the first straight is
            // built, the second is a gap. It was counted as built, with nothing said about the gap.
            OsmStreetProfile street = OsmStreetTags.Read(new Dictionary<string, string> { ["highway"] = "residential" });
            float edge = Core.SimConstants.MapHalfSize;
            OsmStreetPiece piece = Piece(1, 0, street, new NVector2(edge - 200, 0), new NVector2(edge - 100, 0), new NVector2(edge + 100, 0));
            ImportStreetsCommand.KeepRefusals = true;
            var command = new ImportStreetsCommand(new List<OsmStreetPiece> { piece });
            command.Apply(Em, 0);

            Assert.That(command.Built, Is.Zero, "built in part is no built piece");
            Assert.That(command.Refused, Is.EqualTo(1));
            Assert.That(command.PartialBuilds, Is.EqualTo(1));
            Assert.That(Segments(), Is.EqualTo(1), "what was built stays");
            Assert.That(command.Refusals.Count, Is.EqualTo(1));
            StreetRefusal refusal = command.Refusals[0];
            Assert.That(refusal.Partial, Is.True);
            Assert.That(refusal.Straights, Is.EqualTo(2));
            Assert.That(refusal.Gaps, Is.EqualTo(1));
            Assert.That(refusal.GapLength, Is.EqualTo(200f).Within(0.5f));
            Assert.That(refusal.First, Is.Not.EqualTo(RoadPlan.Problem.None));
            Assert.That(refusal.FirstDetail, Does.Contain("built in part"));
        }

        [Test]
        public void ACrossingIsNotTiedIntoAJunctionAtAnotherLevel()
        {
            // A road crosses a ground road, then 12 m on a road carried 3 m up: the junction 12 m from the first was
            // taken for the first (within 16 m), tying the road into the wrong level. Two junctions, one at each height.
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(0f)), "Flat");
            Assume.That(RoadEngineering.ViaductFrom, Is.GreaterThan(3f), "3 m up is no viaduct");
            Assume.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-100, 0, 0), new float3(100, 0, 0)), null,
                RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor, out _, out _), Is.EqualTo(1));
            Assume.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-100, 0, 12), new float3(100, 0, 12)), null,
                RoadVerticalMode.ConstantSlopeElevated, TerraformContext.ScenarioEditor, out _, out _,
                shape: new Core.Roads.Bridges.RoadShape(Core.Roads.Bridges.BridgeStyle.Auto, 3f, 3f)), Is.EqualTo(1));

            int made = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0, 0, -60), new float3(0, 0, 60)), null,
                RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor, out _, out _);
            Assume.That(made, Is.GreaterThan(0), "the editor takes the crossing road");
            Entity low = RoadNetworkEditor.FindNode(Em, new float3(0, 0, 0), 1f);
            Entity high = RoadNetworkEditor.FindNode(Em, new float3(0, 3f, 12), 1f);
            Assert.That(low, Is.Not.EqualTo(Entity.Null), "a junction on the ground road");
            Assert.That(high, Is.Not.EqualTo(Entity.Null), "and another on the road 3 m up");
            Assert.That(low, Is.Not.EqualTo(high));
        }
    }
}
