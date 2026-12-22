using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Assets;

namespace OpenSquare.Tests
{
    /// <summary>Copies of placed groups, turned and mirrored (issue #706). Pure: runs in .NET too.</summary>
    public class PlacedGroupTests
    {
        static PlacedGroup Bench()
        {
            // A bench facing east 10 m east of a lamp, the pair around (100, 50).
            return PlacedGroup.Of(new List<(string, float, float, float)>
            {
                ("p/lamp", 95f, 50f, 0f),
                ("p/bench", 105f, 50f, 90f),
            });
        }

        [Test]
        public void TheGroupIsHeldAboutTheMiddleOfItsBounds()
        {
            PlacedGroup g = Bench();
            Assert.That(g.Count, Is.EqualTo(2));
            Assert.That(g.Items[0].Dx, Is.EqualTo(-5f));
            Assert.That(g.Items[1].Dx, Is.EqualTo(5f));
            var at = g.At(0f, 0f);
            Assert.That(at[1].x, Is.EqualTo(5f));
            Assert.That(at[1].yaw, Is.EqualTo(90f));
        }

        [Test]
        public void TurningMovesThePlacesAndTheHeadingsClockwise()
        {
            PlacedGroup g = Bench();
            g.Turn(90f);
            // East of the middle turns to south of it, and the bench faces south.
            Assert.That(g.Items[1].Dx, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(g.Items[1].Dz, Is.EqualTo(-5f).Within(1e-4f));
            Assert.That(g.Items[1].Yaw, Is.EqualTo(180f).Within(1e-4f));
            Assert.That(g.Turned, Is.EqualTo(90f));
            g.Turn(270f);
            Assert.That(g.Items[1].Dx, Is.EqualTo(5f).Within(1e-4f));
            Assert.That(g.Items[1].Yaw, Is.EqualTo(90f).Within(1e-3f));
            Assert.That(g.Turned, Is.EqualTo(0f));
        }

        [Test]
        public void MirroringSwapsEastAndWestAndTheHeadings()
        {
            PlacedGroup g = Bench();
            g.Mirror();
            Assert.That(g.Items[0].Dx, Is.EqualTo(5f));
            Assert.That(g.Items[1].Dx, Is.EqualTo(-5f));
            Assert.That(g.Items[1].Yaw, Is.EqualTo(270f), "the bench now faces west, towards where the lamp was");
            Assert.That(g.Mirrored, Is.True);
            g.Mirror();
            Assert.That(g.Items[1].Dx, Is.EqualTo(5f));
            Assert.That(g.Items[1].Yaw, Is.EqualTo(90f));
            Assert.That(g.Mirrored, Is.False);
        }

        [Test]
        public void CopiesGoDownOneBatchPerAsset()
        {
            PlacedGroup g = PlacedGroup.Of(new List<(string, float, float, float)>
            {
                ("p/tree", 0f, 0f, 0f), ("p/bench", 2f, 0f, 0f), ("p/tree", 4f, 0f, 30f),
            });
            var batches = g.Batches(10f, 10f);
            Assert.That(batches.Count, Is.EqualTo(2));
            Assert.That(batches[0].assetId, Is.EqualTo("p/tree"));
            Assert.That(batches[0].points.Count, Is.EqualTo(2));
            Assert.That(batches[0].points[1].x, Is.EqualTo(12f));
            Assert.That(batches[0].yaws[1], Is.EqualTo(30f));
            Assert.That(batches[1].assetId, Is.EqualTo("p/bench"));
        }

        [Test]
        public void AnEmptyPickHoldsNothing()
        {
            Assert.That(PlacedGroup.Of(null).Count, Is.EqualTo(0));
            Assert.That(PlacedGroup.Of(new List<(string, float, float, float)>()).Batches(0f, 0f), Is.Empty);
        }

        static PlacedGroup WithPieces()
        {
            // A road running east from (90, 50) to (110, 50) on the ground, a power line north of it, a school to its south, and a tree.
            return PlacedGroup.Of(
                new List<(string, float, float, float, float)> { ("p/tree", 100f, 50f, 0f, 1.1f) },
                new List<(float[], int, object)> { (new[] { 90f, 0f, 50f, 96f, 0f, 50f, 104f, 0f, 50f, 110f, 2f, 50f }, 0, "section") },
                new List<(string, float, float, float, float, float, float)> { ("power-lv", 95f, 8f, 60f, 105f, 8f, 60f) },
                new List<(string, float, float, float)> { ("p/school", 100f, 40f, 0f) });
        }

        [Test]
        public void ACopyHoldsTheRoadsLinesAndServicesAboutTheMiddleOfAllOfThem()
        {
            PlacedGroup g = WithPieces();
            Assert.That(g.Count, Is.EqualTo(1));
            Assert.That(g.PieceCount, Is.EqualTo(3));
            Assert.That(g.IsEmpty, Is.False);
            // Bounds 90..110 by 40..60: the middle is (100, 50).
            Assert.That(g.Roads[0].Points[0], Is.EqualTo(-10f));
            Assert.That(g.Roads[0].Points[10], Is.EqualTo(2f), "heights stay heights above the ground");
            Assert.That(g.Roads[0].Section, Is.EqualTo("section"));
            Assert.That(g.Wires[0].Az, Is.EqualTo(10f));
            Assert.That(g.Services[0].Dz, Is.EqualTo(-10f));
            Assert.That(g.Items[0].Size, Is.EqualTo(1.1f));
            float[] at = PlacedGroup.RoadAt(g.Roads[0], 0f, 0f);
            Assert.That(at[9], Is.EqualTo(10f));
            Assert.That(g.SizedBatches(0f, 0f)[0].sizes[0], Is.EqualTo(1.1f), "a painted tree keeps its size");
        }

        [Test]
        public void RoadsLinesAndServicesTurnAndMirrorWithTheProps()
        {
            PlacedGroup g = WithPieces();
            g.Turn(90f);
            // East turns to south: the road's far end, 10 m east, is now 10 m south; the school, south, is now west and faces west.
            Assert.That(g.Roads[0].Points[9], Is.EqualTo(0f).Within(1e-4f));
            Assert.That(g.Roads[0].Points[11], Is.EqualTo(-10f).Within(1e-4f));
            Assert.That(g.Roads[0].Points[10], Is.EqualTo(2f));
            Assert.That(g.Services[0].Dx, Is.EqualTo(-10f).Within(1e-4f));
            Assert.That(g.Services[0].Yaw, Is.EqualTo(90f).Within(1e-4f));
            Assert.That(g.Wires[0].Ax, Is.EqualTo(10f).Within(1e-4f), "the line's west end, north of the middle, is now east");
            Assert.That(g.Items[0].Size, Is.EqualTo(1.1f));
            g.Turn(-90f);
            g.Mirror();
            Assert.That(g.Roads[0].Points[0], Is.EqualTo(10f).Within(1e-4f), "the road now starts in the east");
            Assert.That(g.Roads[0].Points[9], Is.EqualTo(-10f).Within(1e-4f));
            Assert.That(g.Wires[0].Ax, Is.EqualTo(5f).Within(1e-4f));
            Assert.That(g.Services[0].Dz, Is.EqualTo(-10f).Within(1e-4f));
        }

        [Test]
        public void ACopyOfOnlyARoadIsNotEmptyAndBadPiecesAreLeftOut()
        {
            PlacedGroup road = PlacedGroup.Of(null, new List<(float[], int, object)> { (new float[12], 0, null), (new float[3], 0, null) }, null, null);
            Assert.That(road.IsEmpty, Is.False);
            Assert.That(road.Roads.Count, Is.EqualTo(1), "a curve of three numbers is not a road");
            Assert.That(PlacedGroup.Of(null, null, null, null).IsEmpty, Is.True);
            var many = new List<(string, float, float, float)>();
            for (int i = 0; i < PlacedGroup.MaxPieces + 10; i++) many.Add(("p/school", i, 0f, 0f));
            Assert.That(PlacedGroup.Of(null, null, null, many).PieceCount, Is.EqualTo(PlacedGroup.MaxPieces));
        }
    }
}
