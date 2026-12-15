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
