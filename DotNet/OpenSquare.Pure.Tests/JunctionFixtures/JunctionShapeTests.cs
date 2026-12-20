using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace OpenSquare.Tests.JunctionFixtures
{
    /// <summary>
    /// What each junction fixture is (issue #1242): the street network keeps the arms, lanes and curves that make it a
    /// cloverleaf, a trumpet, a stack, a lane drop, a lane gain, a weave or a four-arm split. OSM ids are from the
    /// clips in DotNet/OpenSquare.Pure.Tests/Fixtures/Osm (cut from the Portugal extract of 13 Dec 2026).
    /// </summary>
    [TestFixture]
    public class JunctionShapeTests
    {
        static string Arms(List<ImportedJunction.Arm> arms) =>
            string.Join(", ", arms.Select(a => (a.Arriving ? "in " : "out ") + a.Highway + " " + a.Lanes));

        static void AssertArms(string fixture, long osmNode, int[] lanesIn, int[] lanesOut)
        {
            List<ImportedJunction.Arm> arms = ImportedJunction.Of(fixture).ArmsAt(osmNode);
            Assert.That(arms, Is.Not.Empty, "a node stands at OSM node " + osmNode);
            Assert.That(arms.Where(a => a.Arriving).Select(a => a.Lanes).ToList(), Is.EquivalentTo(lanesIn), Arms(arms));
            Assert.That(arms.Where(a => !a.Arriving).Select(a => a.Lanes).ToList(), Is.EquivalentTo(lanesOut), Arms(arms));
        }

        [Test]
        public void LaneDropIsFourLanesInThreeOut() => AssertArms("lanedrop-a9-alverca", 26236467, new[] { 4 }, new[] { 3 });

        [Test]
        public void LaneGainIsThreeLanesInFourOut() => AssertArms("lanegain-a1-vila-franca", 4009623111, new[] { 3 }, new[] { 4 });

        [Test]
        public void WeaveMergesIntoAnAuxiliaryLaneAndDivergesFromIt()
        {
            // The A5 at Oeiras: three lanes and a one-lane on-ramp make four, then four split into three and a one-lane off-ramp.
            AssertArms("weave-a5-oeiras", 177205689, new[] { 3, 1 }, new[] { 4 });
            AssertArms("weave-a5-oeiras", 258179009, new[] { 4 }, new[] { 3, 1 });
        }

        [Test]
        public void SplitHasOneArmInAndThreeOut()
        {
            // The A1's toll plaza near Alverca: OSM's eleven lanes split into a ten-lane plaza and two two-lane carriageways.
            // The import keeps at most eight lanes a way (OsmStreetTags), so eight in and eight, two and two out.
            AssertArms("split4-a1-toll-alverca", 25391091, new[] { 8 }, new[] { 8, 2, 2 });
        }

        [TestCase(4817906L)]
        [TestCase(21645573L)]
        [TestCase(39229898L)]
        [TestCase(39229901L)]
        public void CloverleafLoopsTurnThreeQuarters(long loop)
        {
            // Each of the A16 and IC19 cloverleaf's four loop ramps turns right through about 270 degrees in OSM (217 to 236
            // between its first and last points); the fitted curves keep that.
            float turn = ImportedJunction.Of("cloverleaf-a16-ic19-sintra").TurnAlong(loop);
            Assert.That(turn, Is.LessThan(-200f).And.GreaterThan(-300f));
        }

        [Test]
        public void TrumpetHasOneLoop()
        {
            ImportedJunction j = ImportedJunction.Of("trumpet-a2-palmela");
            var loops = j.Streets.Pieces.Where(p => p.Profile.Highway == "motorway_link").Select(p => p.WayId).Distinct()
                .Where(w => System.Math.Abs(j.TurnAlong(w)) > 200f).ToList();
            Assert.That(loops, Is.EqualTo(new[] { 18954434L }));
        }

        [Test]
        public void StackHasRampsOnTwoLevelsAboveTheGround()
        {
            ImportedJunction j = ImportedJunction.Of("stack-a1-a10-carregado");
            Assert.That(j.Streets.Pieces.Any(p => p.StartLevel >= 2 || p.EndLevel >= 2), Is.True, "ramps on level 2");
            Assert.That(j.Streets.Pieces.Any(p => p.StartLevel == 1 || p.EndLevel == 1), Is.True, "ramps on level 1");
        }

        [Test]
        public void CollectorRoadsBranchBesideTheMotorway()
        {
            // The A2 and IC20 at Almada: the loops leave and join roads beside the A2, not the A2 itself, so slip roads
            // meet slip roads at several nodes with no motorway arm.
            ImportedJunction j = ImportedJunction.Of("collector-a2-ic20-almada");
            int linkOnly = 0;
            for (int n = 0; n < j.Input.Nodes.Count; n++)
            {
                if (j.NodeDegree[n] < 3) continue;
                bool allLinks = true;
                for (int s = 0; s < j.Input.Segments.Count && allLinks; s++)
                {
                    if (j.Input.Segments[s].Start != n && j.Input.Segments[s].End != n) continue;
                    allLinks = j.SegmentPiece[s].Profile.Highway.EndsWith("_link", System.StringComparison.Ordinal);
                }

                if (allLinks) linkOnly++;
            }

            Assert.That(linkOnly, Is.GreaterThanOrEqualTo(4));
        }
    }
}
