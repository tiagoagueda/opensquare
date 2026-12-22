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
    /// <summary>Every piece the city import refuses says why (issue #1114: "None then None", the audit's <c>import-refused-none</c>).</summary>
    public class OsmImportRefusalTests
    {
        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp() => m_World = new World("OSM Import Refusal Test World");

        [TearDown]
        public void TearDown()
        {
            ImportStreetsCommand.KeepRefusals = false;
            MapSession.Close();
            m_World.Dispose();
        }

        static OsmStreetPiece Piece(long way, int edge, OsmStreetProfile profile, NVector2 a, NVector2 d)
        {
            float length = NVector2.Distance(a, d);
            return new OsmStreetPiece
            {
                WayId = way, Edge = edge, Profile = profile,
                A = a, B = a + (d - a) / 3f, C = a + (d - a) * (2f / 3f), D = d, Points = new[] { a, d },
                EdgeStart = a, EdgeEnd = d, EdgeLength = length, EndAlong = length,
            };
        }

        /// <summary>The pieces of one street from <paramref name="points"/>[0] to the last, each between two points in turn.</summary>
        static List<OsmStreetPiece> Street(long way, int edge, OsmStreetProfile profile, params NVector2[] points)
        {
            var pieces = new List<OsmStreetPiece>();
            float total = 0f;
            for (int i = 1; i < points.Length; i++) total += NVector2.Distance(points[i - 1], points[i]);
            float along = 0f;
            for (int i = 1; i < points.Length; i++)
            {
                OsmStreetPiece p = Piece(way, edge, profile, points[i - 1], points[i]);
                p.Index = i - 1;
                p.EdgeStart = points[0];
                p.EdgeEnd = points[points.Length - 1];
                p.EdgeLength = total;
                p.StartAlong = along;
                along += NVector2.Distance(points[i - 1], points[i]);
                p.EndAlong = along;
                pieces.Add(p);
            }

            return pieces;
        }

        int Segments()
        {
            using var query = Em.CreateEntityQuery(typeof(Core.Roads.RoadSegment));
            return query.CalculateEntityCount();
        }

        [Test]
        public void AShortStubOfARefusedStreetIsDroppedWithIt()
        {
            // A street whose second piece runs off the map (#1112: a pier in its way, too steep): its first
            // piece, 30 m, was left ending in the open. It goes with the refused piece; a long one stays.
            OsmStreetProfile street = OsmStreetTags.Read(new Dictionary<string, string> { ["highway"] = "residential" });
            float edge = Core.SimConstants.MapHalfSize;
            var command = new ImportStreetsCommand(Street(1, 0, street, new NVector2(edge - 80, 0), new NVector2(edge - 50, 0), new NVector2(edge + 30, 0)));
            command.Apply(Em, 0);
            Assert.That(command.Refused, Is.EqualTo(1));
            Assert.That(command.StubsDropped, Is.EqualTo(1));
            Assert.That(Segments(), Is.Zero, "nothing left leading nowhere");

            var longer = new ImportStreetsCommand(Street(2, 1, street, new NVector2(edge - 200, 100), new NVector2(edge - 50, 100), new NVector2(edge + 30, 100)));
            longer.Apply(Em, 1);
            Assert.That(longer.StubsDropped, Is.Zero);
            Assert.That(Segments(), Is.EqualTo(1), "a street of 150 m is worth keeping as a dead end");
        }

        [Test]
        public void AStreetAlreadyBuiltIsRefusedAsADuplicate()
        {
            // Two OSM ways over each other, as pieces the network did not merge: the second finds the first built.
            OsmStreetProfile street = OsmStreetTags.Read(new Dictionary<string, string> { ["highway"] = "residential" });
            var a = new NVector2(-100, 0);
            var d = new NVector2(100, 0);
            var pieces = new List<OsmStreetPiece> { Piece(1, 0, street, a, d), Piece(2, 1, street, d, a) };
            ImportStreetsCommand.KeepRefusals = true;
            var command = new ImportStreetsCommand(pieces);
            command.Apply(Em, 0);

            Assert.That(command.Built, Is.EqualTo(1));
            Assert.That(command.Refused, Is.EqualTo(1));
            StreetRefusal refusal = command.Refusals[0];
            Assert.That(refusal.WayId, Is.EqualTo(2L));
            Assert.That(refusal.First, Is.EqualTo(RoadPlan.Problem.Duplicate));
            Assert.That(refusal.FirstDetail, Is.Not.Null.And.Not.Empty);
            Assert.That(refusal.Last, Is.Not.EqualTo(RoadPlan.Problem.None), "the audit's import-refused-none never comes up");
        }

        // ---------------------------------------------------------------- #1112: steep links

        /// <summary>A viaduct on flat ground at <paramref name="height"/> m, ending at the origin.</summary>
        void ViaductEndingAtTheOrigin(float height)
        {
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(0f)), "Flat");
            int created = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-400, 0, 0), new float3(0, 0, 0)), null,
                RoadVerticalMode.ConstantSlopeElevated, TerraformContext.ScenarioEditor, out _, out _, shape: new RoadShape(BridgeStyle.Auto, height, height));
            Assume.That(created, Is.EqualTo(1));
        }

        float NodeHeightAt(float x, float z)
        {
            Entity node = RoadNetworkEditor.FindNode(Em, new float3(x, 0f, z), 0.5f);
            Assert.That(node, Is.Not.EqualTo(Entity.Null));
            return Em.GetComponentData<RoadNode>(node).Position.y;
        }

        [Test]
        public void ALinkTooShortToComeDownFromAViaductStandsItsFreeEndOffTheGround()
        {
            // #1112: a slip road leaving a viaduct 8 m up, 40 m long: down to the ground it would be 20 % steep.
            // Its free end stands as high as its grade needs, and the street beyond comes down from there.
            ViaductEndingAtTheOrigin(8f);
            OsmStreetProfile link = OsmStreetTags.Read(new Dictionary<string, string> { ["highway"] = "primary_link", ["oneway"] = "yes" });
            float grade = RoadEngineering.MaxGrade(link.Class);
            Assume.That(8f / 40f, Is.GreaterThan(grade), "too steep down to the ground");
            ImportStreetsCommand.KeepRefusals = true;
            var command = new ImportStreetsCommand(Street(1, 0, link, new NVector2(0, 0), new NVector2(0, 40), new NVector2(0, 140)));
            command.Apply(Em, 0);

            Assert.That(command.Refused, Is.Zero, command.Refusals.Count > 0 ? command.Refusals[0].First + " " + command.Refusals[0].FirstDetail : "");
            Assert.That(command.SteepLinks, Is.EqualTo(1));
            float freeEnd = NodeHeightAt(0f, 40f);
            Assert.That(freeEnd, Is.EqualTo(8f - grade * ImportStreetsCommand.SteepMargin * 40f).Within(0.3f), "as low as the grade allows");
            Assert.That(NodeHeightAt(0f, 140f), Is.EqualTo(0f).Within(0.3f), "the street beyond comes down to the ground");
        }

        [Test]
        public void ALinkUpToAViaductIsBuiltFromTheViaductBack()
        {
            // #1211: a slip road of two pieces climbing to a viaduct 8 m up, its street ending at the viaduct's level.
            // Built first to last, its first piece stood its far end on the ground, and the piece beside the viaduct,
            // both its ends fixed, was refused as too steep: two dead ends where OSM joins the street. Built from
            // the viaduct back, that piece's far end is still free and stands as high as its grade needs.
            ViaductEndingAtTheOrigin(8f);
            OsmStreetProfile link = OsmStreetTags.Read(new Dictionary<string, string> { ["highway"] = "primary_link", ["oneway"] = "yes" });
            float grade = RoadEngineering.MaxGrade(link.Class);
            Assume.That(8f / 40f, Is.GreaterThan(grade), "too steep down to the ground");
            List<OsmStreetPiece> street = Street(1, 0, link, new NVector2(0, 140), new NVector2(0, 40), new NVector2(0, 0));
            foreach (OsmStreetPiece piece in street) piece.EdgeEndLevel = 1;   // the import's level where it meets the viaduct
            ImportStreetsCommand.KeepRefusals = true;
            var command = new ImportStreetsCommand(street);
            command.Apply(Em, 0);

            Assert.That(command.Refused, Is.Zero, command.Refusals.Count > 0 ? command.Refusals[0].First + " " + command.Refusals[0].FirstDetail : "");
            Assert.That(command.SteepLinks, Is.EqualTo(1));
            Assert.That(NodeHeightAt(0f, 40f), Is.EqualTo(8f - grade * ImportStreetsCommand.SteepMargin * 40f).Within(0.3f), "the joint as low as the grade allows");
            Assert.That(NodeHeightAt(0f, 140f), Is.EqualTo(0f).Within(0.3f), "the street's start on the ground");
        }

        [Test]
        public void ALinkJoinedFarTooHighStandsItsFreeEndWhereItsGradeReaches()
        {
            // A join 30 m up with 40 m to come down: more than a level, so no steep link (#1112). Refused, it cut the road
            // where it joins (#1245); now its free end is re-planned from the joined end, as low as its grade reaches.
            ViaductEndingAtTheOrigin(30f);
            OsmStreetProfile link = OsmStreetTags.Read(new Dictionary<string, string> { ["highway"] = "primary_link", ["oneway"] = "yes" });
            float grade = RoadEngineering.MaxGrade(link.Class);
            ImportStreetsCommand.KeepRefusals = true;
            var command = new ImportStreetsCommand(Street(1, 0, link, new NVector2(0, 0), new NVector2(0, 40)));
            command.Apply(Em, 0);

            Assert.That(command.Refused, Is.Zero, command.Refusals.Count > 0 ? command.Refusals[0].First + " " + command.Refusals[0].FirstDetail : "");
            Assert.That(command.SteepLinks, Is.Zero);
            Assert.That(command.Replanned, Is.EqualTo(1));
            Assert.That(command.OverLimitBuilt, Is.Zero, "within its grade");
            Assert.That(NodeHeightAt(0f, 40f), Is.EqualTo(30f - grade * ImportStreetsCommand.SteepMargin * 40f).Within(0.3f));
        }

        [Test]
        public void TheFreeEndOfASteepLinkStandsAsNearTheGroundAsItsGradeAllows()
        {
            Assert.That(ImportStreetsCommand.SteepEnd(8f, 0f, 40f, 0.1f, 7f, 7f, out float up), Is.True);
            Assert.That(up, Is.EqualTo(8f - 0.1f * ImportStreetsCommand.SteepMargin * 40f).Within(1e-4f));
            Assert.That(ImportStreetsCommand.SteepEnd(-6f, 0f, 40f, 0.1f, 7f, 7f, out float down), Is.True, "climbing out of a cutting");
            Assert.That(down, Is.EqualTo(-6f + 0.1f * ImportStreetsCommand.SteepMargin * 40f).Within(1e-4f));
            Assert.That(ImportStreetsCommand.SteepEnd(2f, 0f, 40f, 0.1f, 7f, 7f, out float none), Is.True);
            Assert.That(none, Is.Zero, "within its grade it stands on the ground");
            Assert.That(ImportStreetsCommand.SteepEnd(30f, 0f, 40f, 0.1f, 7f, 7f, out _), Is.False, "more than a level up");
        }

        [Test]
        public void StraightPiecesAreNotTriedForWhatTheirShapeCannotChange()
        {
            Assert.That(ImportStreetsCommand.StraightsMayHelp(RoadPlan.Problem.TooSteep), Is.False);
            Assert.That(ImportStreetsCommand.StraightsMayHelp(RoadPlan.Problem.Duplicate), Is.False);
            Assert.That(ImportStreetsCommand.StraightsMayHelp(RoadPlan.Problem.TooTightCurve), Is.True);
            Assert.That(ImportStreetsCommand.StraightsMayHelp(RoadPlan.Problem.CrossingHeight), Is.True);
        }
    }
}
