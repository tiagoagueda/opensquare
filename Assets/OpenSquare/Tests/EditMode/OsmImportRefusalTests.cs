using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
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
    }
}
