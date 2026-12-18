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
    }
}
