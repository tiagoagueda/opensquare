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
    /// No one-sided gore after a refusal (#1245): a piece refused for its grade at a gore is re-planned, then built
    /// as mapped over its limit with a warning; a piece refused for a clash leaves a gap that is reported.
    /// </summary>
    public class OsmImportGoreTests
    {
        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("OSM Import Gore Test World");
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(0f)), "Flat");
        }

        [TearDown]
        public void TearDown()
        {
            ImportStreetsCommand.KeepRefusals = false;
            MapSession.Close();
            m_World.Dispose();
        }

        static OsmStreetProfile Motorway() =>
            OsmStreetTags.Read(new Dictionary<string, string> { ["highway"] = "motorway", ["oneway"] = "yes", ["lanes"] = "2" });

        static OsmStreetProfile Link() =>
            OsmStreetTags.Read(new Dictionary<string, string> { ["highway"] = "motorway_link", ["oneway"] = "yes" });

        // The steep cases use a primary road and its link: a motorway's or trunk road's ends on the ground take the height
        // plan's pads (#1254, ImportHeights), which grade the ground up to the viaduct's end, so the link follows the ground
        // there and is never refused as too steep. A class without pads keeps the case the gore rules are for.
        static OsmStreetProfile Primary() =>
            OsmStreetTags.Read(new Dictionary<string, string> { ["highway"] = "primary", ["oneway"] = "yes", ["lanes"] = "2" });

        static OsmStreetProfile PrimaryLink() =>
            OsmStreetTags.Read(new Dictionary<string, string> { ["highway"] = "primary_link", ["oneway"] = "yes" });

        /// <summary>One straight piece from <paramref name="a"/> to <paramref name="d"/>, a street of its own.</summary>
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

        Entity NodeAt(float x, float z) => RoadNetworkEditor.FindNode(Em, new float3(x, 0f, z), 0.5f);

        int ArmsAt(float x, float z)
        {
            Entity node = NodeAt(x, z);
            Assert.That(node, Is.Not.EqualTo(Entity.Null), $"a node at ({x}, {z})");
            return Em.GetBuffer<NodeSegment>(node).Length;
        }

        /// <summary>A viaduct 6 m up on flat ground, from <paramref name="from"/> to its end at <paramref name="end"/>.</summary>
        void ViaductEndingAt(NVector2 from, NVector2 end, float height)
        {
            int created = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(from.X, 0, from.Y), new float3(end.X, 0, end.Y)), null,
                RoadVerticalMode.ConstantSlopeElevated, TerraformContext.ScenarioEditor, out _, out _, shape: new RoadShape(BridgeStyle.Auto, height, height));
            Assume.That(created, Is.GreaterThan(0));
        }

        [Test]
        public void ALinkClimbingSixMetresOverFortyAtADivergeIsBuiltOverItsLimit()
        {
            // A diverge at the origin: the road goes on north, its link leaves north-east and climbs 6 m over 40 m to the
            // end of a viaduct running east, 15 % where the link may climb 10 %. Both its ends were fixed: refused, the gore kept its
            // road in and its road on but lost the link, and every route off the motorway there was cut.
            var gore = new NVector2(0, 0);
            var top = new NVector2(20, 34.6f);
            ViaductEndingAt(new NVector2(400, 34.6f), top, 6f);
            OsmStreetProfile link = PrimaryLink();
            CrossSection linkSection = new OsmStreetSections().For(link);
            float grade = RoadEngineering.MaxGrade(linkSection.Class, linkSection.Link);
            Assume.That(6f / NVector2.Distance(gore, top), Is.GreaterThan(grade), "too steep for a link");

            var pieces = new List<OsmStreetPiece>
            {
                Piece(1, 0, Primary(), new NVector2(0, -300), gore),
                Piece(2, 1, Primary(), gore, new NVector2(0, 300)),
                Piece(3, 2, link, gore, top),
            };
            ImportStreetsCommand.KeepRefusals = true;
            var command = new ImportStreetsCommand(pieces);
            command.Apply(Em, 0);

            Assert.That(command.Refused, Is.Zero, command.Refusals.Count > 0 ? command.Refusals[0].First + " " + command.Refusals[0].FirstDetail : "");
            Assert.That(command.OverLimitBuilt, Is.EqualTo(1));
            Assert.That(command.OverLimit.Count, Is.EqualTo(1));
            Assert.That(command.OverLimit[0].WayId, Is.EqualTo(3L));
            Assert.That(command.OverLimit[0].First, Is.EqualTo(RoadPlan.Problem.TooSteep));
            Assert.That(command.OverLimit[0].FirstDetail, Does.Contain("grade"), "the grade and the limit, for the audit's warning");
            Assert.That(ArmsAt(0f, 0f), Is.EqualTo(3), "the gore keeps both its sides: the road in, the road on and the link");
            Assert.That(command.GoreGaps, Is.Zero);
            Assert.That(command.Gaps.Count, Is.Zero);
        }

        [Test]
        public void ALinkWithAFreeEndIsReplannedWithinItsGradeFromItsJoinedEnd()
        {
            // The same link with its far end free, leaving a viaduct 6 m up: within a level, so the steep-link rule (#1112)
            // stands its free end off the ground and nothing is over its limit.
            var gore = new NVector2(0, 0);
            ViaductEndingAt(new NVector2(0, -400), gore, 6f);
            OsmStreetProfile link = PrimaryLink();
            var pieces = new List<OsmStreetPiece> { Piece(3, 2, link, gore, new NVector2(12, 38)) };
            ImportStreetsCommand.KeepRefusals = true;
            var command = new ImportStreetsCommand(pieces);
            command.Apply(Em, 0);

            Assert.That(command.Refused, Is.Zero);
            Assert.That(command.OverLimitBuilt, Is.Zero, "re-planned within its grade, not over it");
            Assert.That(command.SteepLinks + command.Replanned, Is.EqualTo(1));
        }

        [Test]
        public void AMergeWhoseRoadOnIsRefusedForAClashIsReportedAsAGap()
        {
            // A merge near the map's edge: the motorway and its link arrive, and the motorway on runs off the map. That is
            // no engineering limit: it stays refused, and the node left with two arriving arms is reported, not hidden.
            MapSession.Close();   // the game's whole map, to its edge
            float edge = Core.SimConstants.MapHalfSize;
            var merge = new NVector2(edge - 100, 0);
            var pieces = new List<OsmStreetPiece>
            {
                Piece(1, 0, Motorway(), new NVector2(edge - 400, 0), merge),
                Piece(2, 1, Link(), new NVector2(edge - 400, 60), merge),
                Piece(3, 2, Motorway(), merge, new NVector2(edge + 30, 0)),
            };
            ImportStreetsCommand.KeepRefusals = true;
            var command = new ImportStreetsCommand(pieces);
            command.Apply(Em, 0);

            Assert.That(command.Refused, Is.EqualTo(1));
            Assert.That(command.OverLimitBuilt, Is.Zero, "a clash is never built over");
            Assert.That(command.GoreGaps, Is.EqualTo(1));
            Assert.That(command.Gaps.Count, Is.EqualTo(1));
            StreetRefusal gap = command.Gaps[0];
            Assert.That(gap.WayId, Is.EqualTo(3L));
            Assert.That(gap.AX, Is.EqualTo(merge.X).Within(0.01f), "at the node left one-sided");
            Assert.That(gap.First, Is.Not.EqualTo(RoadPlan.Problem.None));
            Assert.That(gap.FirstDetail, Does.Contain("arriving"));
        }

        [Test]
        public void OnlyGradesAndCurvesAreBuiltOver()
        {
            Assert.That(ImportStreetsCommand.Engineering(RoadPlan.Problem.TooSteep), Is.True);
            Assert.That(ImportStreetsCommand.Engineering(RoadPlan.Problem.TooTightCurve), Is.True);
            Assert.That(ImportStreetsCommand.Engineering(RoadPlan.Problem.Pier), Is.False);
            Assert.That(ImportStreetsCommand.Engineering(RoadPlan.Problem.Duplicate), Is.False);
            Assert.That(ImportStreetsCommand.Engineering(RoadPlan.Problem.OutsideMap), Is.False);
        }
    }
}
